using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Tails the League of Legends 4.20 client's live r3dlog file and prints
    /// simplified, color-coded lines to the server console while loading.
    /// </summary>
    internal sealed class ClientLogTailer : IDisposable
    {
        private static readonly object ConsoleLock = new();
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(75);

        private readonly string _logsDirectory;
        private readonly DateTime _launchTime;
        private readonly Process _clientProcess;
        private readonly CancellationTokenSource _cts = new();

        private Task _worker;
        private string _logFilePath;
        private long _offset;
        private string _partial = string.Empty;
        private string _lastLevel = "ALWAYS";
        private int _stopScheduled;

        public ClientLogTailer(string logsDirectory, DateTime launchTime, Process clientProcess)
        {
            _logsDirectory = logsDirectory;
            _launchTime = launchTime;
            _clientProcess = clientProcess;
        }

        public static string FindLogsDirectory(string leagueExecutablePath)
        {
            if (string.IsNullOrWhiteSpace(leagueExecutablePath))
            {
                return null;
            }

            var dir = Path.GetDirectoryName(leagueExecutablePath);
            while (!string.IsNullOrEmpty(dir))
            {
                var candidate = Path.Combine(dir, "Logs", "Game - R3d Logs");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }

            return null;
        }

        public void Start()
        {
            _worker = Task.Run(RunAsync);
        }

        public void StopAfterDelay(TimeSpan delay)
        {
            if (Interlocked.Exchange(ref _stopScheduled, 1) != 0)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, _cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                _cts.Cancel();
            });
        }

        public void Stop()
        {
            _cts.Cancel();
        }

        public void Dispose()
        {
            _cts.Cancel();
            try
            {
                _worker?.Wait(TimeSpan.FromMilliseconds(500));
            }
            catch (AggregateException)
            {
            }
            _cts.Dispose();
        }

        private async Task RunAsync()
        {
            var token = _cts.Token;
            var cutoff = _launchTime.AddSeconds(-1);

            while (!token.IsCancellationRequested)
            {
                if (_logFilePath == null)
                {
                    _logFilePath = FindLatestLogSince(cutoff);
                }

                if (_logFilePath != null)
                {
                    DrainNewLines();
                }

                if (IsClientExited())
                {
                    // One final pass to flush anything written right before exit/crash.
                    if (_logFilePath == null)
                    {
                        _logFilePath = FindLatestLogSince(cutoff);
                    }
                    if (_logFilePath != null)
                    {
                        DrainNewLines(flushPartial: true);
                    }
                    return;
                }

                try
                {
                    await Task.Delay(PollInterval, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            if (_logFilePath != null)
            {
                DrainNewLines(flushPartial: true);
            }
        }

        private bool IsClientExited()
        {
            try
            {
                return _clientProcess != null && _clientProcess.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        private string FindLatestLogSince(DateTime cutoff)
        {
            try
            {
                return new DirectoryInfo(_logsDirectory)
                    .EnumerateFiles("*_r3dlog.txt")
                    .Where(f => f.CreationTime >= cutoff || f.LastWriteTime >= cutoff)
                    .OrderByDescending(f => f.CreationTime)
                    .FirstOrDefault()
                    ?.FullName;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void DrainNewLines(bool flushPartial = false)
        {
            string chunk;
            try
            {
                using var stream = new FileStream(_logFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length <= _offset)
                {
                    if (flushPartial && !string.IsNullOrWhiteSpace(_partial))
                    {
                        WriteClientLine(_partial);
                        _partial = string.Empty;
                    }
                    return;
                }

                stream.Seek(_offset, SeekOrigin.Begin);
                int toRead = (int)Math.Min(stream.Length - _offset, 256 * 1024);
                var buffer = new byte[toRead];
                int read = stream.Read(buffer, 0, toRead);
                if (read <= 0)
                {
                    return;
                }

                _offset += read;
                chunk = Encoding.UTF8.GetString(buffer, 0, read);
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }

            var combined = _partial + chunk;
            int lineStart = 0;

            for (int i = 0; i < combined.Length; i++)
            {
                if (combined[i] == '\n')
                {
                    var line = combined.Substring(lineStart, i - lineStart).TrimEnd('\r');
                    WriteClientLine(line);
                    lineStart = i + 1;
                }
            }

            _partial = lineStart < combined.Length ? combined.Substring(lineStart) : string.Empty;

            if (flushPartial && !string.IsNullOrWhiteSpace(_partial))
            {
                WriteClientLine(_partial);
                _partial = string.Empty;
            }
        }

        private void WriteClientLine(string rawLine)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                return;
            }

            string level;
            string message;

            var parts = rawLine.Split('|', 5);
            if (parts.Length == 5)
            {
                level = parts[3].Trim().ToUpperInvariant();
                message = parts[4].Trim();
                _lastLevel = level;
            }
            else
            {
                level = _lastLevel;
                message = rawLine.Trim();
            }

            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            var time = DateTime.Now.ToString("HH:mm:ss");
            ConsoleColor color;
            string text;

            if (level is "ERROR" or "FATAL")
            {
                color = ConsoleColor.Red;
                text = parts.Length == 5
                    ? $"[{time}]   ERROR - {message}"
                    : $"[{time}]   {message}";
            }
            else if (level == "WARN")
            {
                color = ConsoleColor.Yellow;
                text = parts.Length == 5
                    ? $"[{time}]   WARN - {message}"
                    : $"[{time}]   {message}";
            }
            else
            {
                color = ConsoleColor.Gray;
                text = $"[{time}]   {message}";
            }

            WriteColoredLine(text, color);
        }

        private static void WriteColoredLine(string text, ConsoleColor color)
        {
            lock (ConsoleLock)
            {
                if (Console.IsOutputRedirected)
                {
                    Console.WriteLine(text);
                    return;
                }

                var previousColor = Console.ForegroundColor;
                try
                {
                    Console.ForegroundColor = color;
                    Console.WriteLine(text);
                }
                finally
                {
                    Console.ForegroundColor = previousColor;
                }
            }
        }
    }
}
