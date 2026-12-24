using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace GameLauncher;

public enum GameState { Stopped, Starting, Running }
public enum ServerTarget { Main, Sandbox }

/// <summary>
/// Watches the match by looking at the real processes: the server is whoever holds the game's UDP port, the client is
/// League of Legends.exe from the configured folder. It therefore also sees matches started with run.bat directly.
/// </summary>
public sealed class GameProcess(string root, string clientFolder)
{
    public const int ServerPort = 5119;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan ClientGrace = TimeSpan.FromSeconds(3);

    private DateTime? _startedAt;
    private DateTime? _clientGoneAt;
    private bool _ours, _sawServer, _sawClient;

    public GameState State { get; private set; }
    /// <summary>Why the last match started here never opened, or null.</summary>
    public string? StartError { get; private set; }

    public string SandboxRoot => Path.Combine(
        Directory.GetParent(Path.GetFullPath(root).TrimEnd('\\', '/'))!.FullName,
        "Game-Sandbox");

    public bool HasSandboxBuild => File.Exists(ServerDll(ServerTarget.Sandbox));

    public string ServerDll(ServerTarget target) =>
        Path.Combine(target == ServerTarget.Sandbox ? SandboxRoot : root, "Runtime", "Server", "GameServerConsole.dll");

    public string? BuildInfo(ServerTarget target)
    {
        string path = Path.Combine(Path.GetDirectoryName(ServerDll(target))!, "build-info.txt");
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    public int? SandboxMapOverride()
    {
        string path = Path.Combine(root, "Settings", "Sandbox.json");
        if (!File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("map", out var v) && v.TryGetInt32(out int map) && map > 0) return map;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            // Ignore malformed optional override.
        }
        return null;
    }

    public void Start(ServerTarget target = ServerTarget.Main)
    {
        if (target == ServerTarget.Main)
        {
            // Explorer opens the file outside the launcher's process tree, so closing or restarting the launcher
            // (launcher.bat does it on every code change) never takes the match down with it.
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.Combine(root, "run.bat")}\"") { UseShellExecute = false })?.Dispose();
        }
        else
        {
            string dll = ServerDll(ServerTarget.Sandbox);
            string workDir = Path.Combine(SandboxRoot, "Server", "GameServerConsole", "bin", "Debug", "net8.0");
            Directory.CreateDirectory(workDir);
            string gameInfo = Path.Combine(root, "Settings", "GameInfo.json");
            string serverSettings = Path.Combine(root, "Settings", "GameServerSettings.json");
            string mapArg = SandboxMapOverride() is { } map ? $" --map {map}" : "";
            string command = $"/c \"\"C:\\Program Files\\dotnet\\dotnet.exe\" \"{dll}\" --config \"{gameInfo}\" --config-gameserver \"{serverSettings}\"{mapArg} || pause\"";
            Process.Start(new ProcessStartInfo("cmd.exe", command) { WorkingDirectory = workDir, UseShellExecute = true })?.Dispose();
        }
        _startedAt = DateTime.UtcNow;
        _clientGoneAt = null;
        _ours = true;
        _sawServer = _sawClient = false;
        State = GameState.Starting;
        StartError = null;
    }

    /// <summary>Updates <see cref="State"/>. Called about once a second.</summary>
    public void Refresh()
    {
        using var server = FindServer();
        using var client = FindClient();
        var now = DateTime.UtcNow;
        _sawServer |= server != null;
        _sawClient |= client != null;

        if (server == null && client == null)
        {
            if (State == GameState.Starting && !_sawServer && now - _startedAt < StartTimeout) return;
            if (_ours && !_sawClient) StartError = "The game did not start. Check the server console for the reason.";
            Reset();
            return;
        }

        // The server is up before the client opens; a server without a client for long is still a running server.
        if (client == null && State == GameState.Starting && now - _startedAt < StartTimeout) return;

        StartError = null;
        State = GameState.Running;

        // Closing the game window ends a match started here; one started by hand keeps its server.
        if (client != null || !_ours || !_sawClient) _clientGoneAt = null;
        else if (now - (_clientGoneAt ??= now) >= ClientGrace) Stop();
    }

    public void Stop()
    {
        using (var client = FindClient()) Kill(client);
        using (var server = FindServer()) Kill(server);
        Reset();
    }

    private void Reset()
    {
        State = GameState.Stopped;
        _startedAt = _clientGoneAt = null;
        _ours = _sawServer = _sawClient = false;
    }

    private static void Kill(Process? process)
    {
        if (process == null) return;
        try
        {
            process.Kill();
            process.WaitForExit(3000);
        }
        catch (InvalidOperationException)
        {
            // Already closed.
        }
    }

    private Process? FindClient()
    {
        Process? found = null;
        foreach (var process in Process.GetProcessesByName("League of Legends"))
        {
            if (found == null && IsInClientFolder(process)) found = process;
            else process.Dispose();
        }
        return found;
    }

    private bool IsInClientFolder(Process process)
    {
        try
        {
            string? folder = Path.GetDirectoryName(process.MainModule?.FileName);
            return folder != null && Path.GetFullPath(folder).Equals(Path.GetFullPath(clientFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The .NET process that holds the server port, if any.</summary>
    private static Process? FindServer()
    {
        int id = UdpPortOwner(ServerPort);
        if (id <= 0) return null;
        try
        {
            var process = Process.GetProcessById(id);
            if (process.ProcessName is "dotnet" or "GameServerConsole") return process;
            process.Dispose();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // It closed in the meantime.
        }
        return null;
    }

    /// <summary>Id of the process listening on a UDP port (IPv4 or IPv6), or 0.</summary>
    public static int UdpPortOwner(int port)
    {
        // Rows are: address, port, pid (IPv4), or 16-byte address, scope, port, pid (IPv6).
        foreach (var (family, portOffset, rowSize) in new[] { (2, 4, 12), (23, 20, 28) })
        {
            int size = 0;
            _ = GetExtendedUdpTable(0, ref size, false, family, 1, 0);
            nint table = Marshal.AllocHGlobal(size += 4096);
            try
            {
                if (GetExtendedUdpTable(table, ref size, false, family, 1, 0) != 0) continue;
                int count = Marshal.ReadInt32(table);
                for (int row = 4; count-- > 0; row += rowSize)
                {
                    int found = (Marshal.ReadByte(table, row + portOffset) << 8) | Marshal.ReadByte(table, row + portOffset + 1);
                    if (found == port) return Marshal.ReadInt32(table, row + portOffset + 4);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }
        }
        return 0;
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedUdpTable(nint table, ref int size, bool sorted, int family, int tableClass, uint reserved);
}
