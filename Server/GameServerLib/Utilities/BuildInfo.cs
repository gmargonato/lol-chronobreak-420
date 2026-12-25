using System;
using System.IO;
using System.Reflection;

namespace Chronobreak.GameServer;

public static class BuildInfo
{
    public static string ServerName { get; } = "LoL 4.20 Server";

    public static string ExecutingDirectory => Path.GetDirectoryName(
        Assembly.GetExecutingAssembly().Location
    );

    public static string DisplayTitle => BuildLabel is { Length: > 0 } label
        ? $"{ServerName} ({label})"
        : ServerName;

    public static string BuildLabel => ReadBuildInfo();

    private static string ReadBuildInfo()
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "build-info.txt");
            if (File.Exists(path))
            {
                return File.ReadAllText(path).Trim();
            }
        }
        catch
        {
            // Ignore unreadable build metadata and fall back to ServerName.
        }
        return string.Empty;
    }
}

[AttributeUsage(AttributeTargets.Assembly)]
public class BuildDateTimeAttribute : Attribute
{
    public string Date { get; private set; }
    public BuildDateTimeAttribute(string date)
    {
        Date = date;
    }
}
