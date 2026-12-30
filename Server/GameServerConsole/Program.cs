using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using GameServerConsole.Properties;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Logging;
using Chronobreak.GameServerConsole.Logic;
using Chronobreak.GameServerConsole.Utility;
using log4net;

namespace Chronobreak.GameServerConsole
{
    /// <summary>
    /// Class representing the program piece, or commandline piece of the server; where everything starts (GameServerConsole -> GameServer, etc).
    /// </summary>
    internal class Program
    {
        private static readonly ILog _logger = LoggerProvider.GetLogger();
        private static ArgsOptions _parsedArgs;
        private static Config _config;
        private static Game _game;
        private static ClientLogTailer _clientLogTailer;
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        private static void Main(string[] args)
        {
            HouseKeeping(args);
            Banner();
            Launch();
        }

        private static void HouseKeeping(string[] args)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !Console.IsOutputRedirected && GetConsoleWindow() != IntPtr.Zero)
            {
                Console.SetWindowSize((int)(Console.LargestWindowWidth * 0.75f), Console.WindowHeight);
            }

            var eEventHandler = new UnhandledExceptionEventHandler((sender, eventArgs) =>
            {
                _logger.Fatal(null, (Exception)eventArgs.ExceptionObject);
            });
            AppDomain.CurrentDomain.UnhandledException += eEventHandler;

            // Culture can cause interference in reading numbers and dates
            var culture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;

            // If the command line interface was ran with additional parameters (perhaps via a shortcut or just via another command line)
            // Refer to ArgsOptions for all possible launch parameters
            _parsedArgs = ArgsOptions.Parse(args);
            _parsedArgs.GameInfoJson = LoadConfig(_parsedArgs.GameInfoJsonPath, _parsedArgs.GameInfoJson, Encoding.UTF8.GetString(Resources.GameInfo));
        }

        private static void Banner()
        {
            string title = BuildInfo.DisplayTitle;
            Console.Title = title;
            Console.WriteLine(title);
            _logger.Debug(title);
        }

        private static void Launch()
        {
            try
            {
                if (_parsedArgs.MapOverride < 0)
                {
                    throw new ArgumentException($"Invalid --map value: {_parsedArgs.MapOverride}. Expected a positive map id.");
                }
                if (_parsedArgs.MapOverride > 0 || !string.IsNullOrWhiteSpace(_parsedArgs.ContentPathOverride))
                {
                    var gameInfo = Newtonsoft.Json.Linq.JObject.Parse(_parsedArgs.GameInfoJson);
                    if (_parsedArgs.MapOverride > 0)
                    {
                        if (gameInfo["game"] is not Newtonsoft.Json.Linq.JObject game)
                        {
                            game = new Newtonsoft.Json.Linq.JObject();
                            gameInfo["game"] = game;
                        }
                        int configuredMap = (int?)game["map"] ?? 11;
                        game["map"] = _parsedArgs.MapOverride;
                        if (_parsedArgs.MapOverride != configuredMap)
                        {
                            _logger.Info($"Map: {_parsedArgs.MapOverride} (override)");
                        }
                        else
                        {
                            _logger.Info($"Map: {_parsedArgs.MapOverride}");
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(_parsedArgs.ContentPathOverride))
                    {
                        if (gameInfo["gameInfo"] is not Newtonsoft.Json.Linq.JObject info)
                        {
                            info = new Newtonsoft.Json.Linq.JObject();
                            gameInfo["gameInfo"] = info;
                        }
                        info["CONTENT_PATH"] = _parsedArgs.ContentPathOverride;
                        _logger.Info($"Content: {_parsedArgs.ContentPathOverride} (override)");
                    }
                    _parsedArgs.GameInfoJson = gameInfo.ToString();
                }
                int effectiveMap = (int?)Newtonsoft.Json.Linq.JObject.Parse(_parsedArgs.GameInfoJson)["game"]?["map"] ?? 11;
                if (effectiveMap == 1)
                {
                    // Map 1 (old Summoner's Rift) is retired/disabled; Map 11 is the supported default.
                    throw new ArgumentException("Map 1 (old Summoner's Rift) is disabled. Use Map 11.");
                }
                _config = new Config(_parsedArgs.GameInfoJson);
            }
            catch (Exception ex)
            {
                _logger.Error($"{ex.GetType()}: {ex.Message}");
                Console.ReadKey();
                return;
            }
            //TODO: Unhardcode these assembly names and move them to the Game's config, so users can easily load their own custom dlls
            _game = new Game(_config, _parsedArgs.ServerPort);
            _logger.Info($"Port: {_parsedArgs.ServerPort}");

            var unknownChampions = _game.GetUnknownChampions();
            if (unknownChampions.Count > 0)
            {
                _logger.Error($"Unknown champion(s): {string.Join(", ", unknownChampions)}. Their character data (.ini) was not found in the content folder. Pick another champion in GameInfo.json.");
                Environment.ExitCode = 1;
                return;
            }

            if (_parsedArgs.HeadlessSeconds > 0)
            {
                _game.RunHeadless(_parsedArgs.HeadlessSeconds);
                LogManager.Shutdown();
                Environment.Exit(0);
            }

#if DEBUG
            // When debugging, optionally the game client can be launched automatically given the path (placed in GameServerSettings.json) to the folder containing the League executable.
            var configGameServerSettings = new GameServerConfig();
            configGameServerSettings.Load(_parsedArgs.GameServerSettingsJson, _parsedArgs.GameServerSettingsJsonPath);

            if (configGameServerSettings.AutoStartClient)
            {
                if (configGameServerSettings.SyncDravenHud)
                {
                    try
                    {
                        DravenHud.Sync(configGameServerSettings.ClientLocation, _config.UseWickedBlades);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        _logger.Warn("Could not sync Draven's HUD. " + ex.Message);
                    }
                }
                if (_config.BotBuffs.Enabled)
                {
                    try
                    {
                        // Lets the client draw the bots' handicap buff icon and tooltip.
                        BotBuffHud.Sync(configGameServerSettings.ClientLocation, _config.BotBuffs);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        _logger.Warn("Could not install the bot buff icon in the client. " + ex.Message);
                    }
                }
                try
                {
                    // Lets the client show the bots' names and real summoner spells in the loading screen.
                    BotClientFiles.Sync(configGameServerSettings.ClientLocation, _config.Players);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not install the bots' names and summoner spells in the client. " + ex.Message);
                }
                try
                {
                    // Lets the client show Olaf's second Q spell.
                    OlafClientFiles.Sync(configGameServerSettings.ClientLocation, _config.Players);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not install Olaf's recall spell in the client. " + ex.Message);
                }
                try
                {
                    // Switches Ashe's E indicator to a global line skillshot.
                    AsheClientFiles.Sync(configGameServerSettings.ClientLocation);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not update Ashe's E indicator in the client. " + ex.Message);
                }
                try
                {
                    // Fixes Blue and Red buff floor ring sizes and removes per-champion scaling.
                    BuffVisualClientFiles.Sync(configGameServerSettings.ClientLocation);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not sync buff floor visuals in the client. " + ex.Message);
                }
                try
                {
                    // Unifies all buffs, counters, passives and debuffs into two centered left-to-right rows.
                    BuffHudLayoutClientFiles.Sync(configGameServerSettings.ClientLocation);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not sync unified buff HUD layout in the client. " + ex.Message);
                }
                try
                {
                    // Lux's E recast and range ring, Amumu's Q charges and Katarina's W daggers.
                    ChampionClientFiles.Sync(configGameServerSettings.ClientLocation);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    _logger.Warn("Could not update Lux's, Amumu's and Katarina's spells in the client. " + ex.Message);
                }
                LaunchClient(_parsedArgs, configGameServerSettings.ClientLocation);
            }
            else
            {
                _logger.Info("Server ready. Waiting for clients...");
            }
#endif
            // This is where the actual GameServer starts.
#if !DEBUG
            try
            {
#endif
            _game.Start();
#if !DEBUG
            }
            catch (Exception e)
            {
                _logger.Error(null, e);
            }
#endif
        }

        /// <summary>
        /// Used to parse any of the configuration files used for the GameServer, ex: GameInfo.json or GameServerSettings.json. 
        /// </summary>
        /// <param name="filePath">Full path to the configuration file.</param>
        /// <param name="currentJsonString">String representing the content of the configuration file. Usually empty.</param>
        /// <param name="defaultJsonString">String representing the default content of the configuration file. Usually what is already defined in the respective configuration file.</param>
        /// <returns>The string defined in the configuration file or defined via launch arguments.</returns>
        private static string LoadConfig(string filePath, string currentJsonString, string defaultJsonString)
        {
            if (!string.IsNullOrEmpty(currentJsonString))
            {
                return currentJsonString;
            }

            try
            {
                if (File.Exists(filePath))
                {
                    return File.ReadAllText(filePath);
                }

                var settingsDirectory = Path.GetDirectoryName(filePath);
                if (string.IsNullOrEmpty(settingsDirectory))
                {
                    throw new Exception($"Creating Config File failed. Invalid Path: {filePath}");
                }
                Directory.CreateDirectory(settingsDirectory);
                File.WriteAllText(filePath, defaultJsonString);
            }
            catch (Exception e)
            {
                _logger.Error(null, e);
            }

            return defaultJsonString;
        }

        private static void LaunchClient(ArgsOptions args, string clientLocation)
        {
            //List<Process> processes = new(); ??
            var leaguePath = clientLocation;
            if (Directory.Exists(leaguePath))
            {
                leaguePath = Path.Combine(leaguePath, "League of Legends.exe");
            }
            if (!File.Exists(leaguePath) || string.IsNullOrEmpty(leaguePath))
            {
                _logger.Warn("Unable to find League of Legends.exe. Check the GameServerSettings.json settings and your League location.");
                return;
            }

            // Players are in lane order, so the human can be anywhere in the list.
            var human = _config.Players.Find(p => !p.IsBot) ?? _config.Players[0];
            string arguments = $"\"8394\" \"LoLLauncher.exe\" \"\" \"127.0.0.1 {args.ServerPort} {human.BlowfishKey} {human.PlayerID} NA\"";
            string workingDirectory = Path.GetDirectoryName(leaguePath);
            ProcessStartInfo startInfo = new(leaguePath)
            {
                Arguments = arguments,
                WorkingDirectory = workingDirectory
            };

            Process leagueProcess = new()
            {
                StartInfo = startInfo,
            };

            //processes.Add(leagueProcess); ??

            _logger.Info("Launching League of Legends...");

            var launchTime = DateTime.Now;
            leagueProcess.Start();

            try
            {
                var logsDir = ClientLogTailer.FindLogsDirectory(leaguePath);
                if (logsDir != null)
                {
                    _clientLogTailer = new ClientLogTailer(logsDir, launchTime, leagueProcess);
                    _clientLogTailer.Start();
                    Game.OnMatchStarted += () => _clientLogTailer?.StopAfterDelay(TimeSpan.FromSeconds(2));
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => _clientLogTailer?.Dispose();
                }
                else
                {
                    _logger.Warn("Could not locate Client Logs\\Game - R3d Logs folder; live client loading output is disabled.");
                }
            }
            catch (Exception ex)
            {
                _logger.Warn($"Could not start client log tailer: {ex.Message}");
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                WindowsConsoleCloseDetection.SetCloseHandler((_) =>
                {
                    _clientLogTailer?.Stop();
                    if (!leagueProcess.HasExited)
                    {
                        leagueProcess.Kill();
                    }
                    return true;
                });
            }
        }
    }
}
