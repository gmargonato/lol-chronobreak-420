using log4net.Appender;
using log4net.Core;

namespace ChampionLab;

/// <summary>The lab's output, and everything the engine logs as a warning or worse.</summary>
internal static class Log
{
    public static Func<float> Clock = () => 0;
    public static TextWriter Out = Console.Out;
    public static readonly Dictionary<string, int> Exceptions = [];
    public static readonly Dictionary<string, int> Problems = [];
    /// <summary>While the match loads, only exceptions matter: the map logs its own missing files on every run.</summary>
    public static bool Loading = true;

    public static void Event(string text) => Out.WriteLine($"[{Clock(),8:0.000}] {text}");
    public static void Plain(string text) => Out.WriteLine(text);

    public static void Exception(string context, Exception e)
    {
        var trace = (e.StackTrace ?? "").Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
        string key = $"{e.GetType().Name}: {e.Message.Split('\n')[0].Trim()} {trace.FirstOrDefault()}";
        if (Exceptions.TryGetValue(key, out int n)) { Exceptions[key] = n + 1; return; }
        Exceptions[key] = 1;
        Event($"EXCEPTION {context}{e.GetType().Name}: {e.Message}");
        // Script frames first: they say which ability broke.
        foreach (var frame in trace.Where(f => f.Contains("Spells.") || f.Contains("Buffs.") || f.Contains("CharScripts.")
                     || f.Contains("ItemPassives.")).Concat(trace.Take(4)).Distinct().Take(6))
            Plain($"             {frame}");
    }

    public static void Problem(string level, string message)
    {
        if (Loading && (level == "WARN" || message.Contains("sru_", StringComparison.OrdinalIgnoreCase))) return;
        // Map 11's level script logs these two on every match, about ten seconds in.
        if (message.EndsWith("global variable \"orderTurret\"") || message.EndsWith("global variable \"chaosTurret\"")) return;
        string key = $"{level} {message.Split('\n')[0].Trim()}";
        if (Problems.TryGetValue(key, out int n)) { Problems[key] = n + 1; return; }
        Problems[key] = 1;
        Event(key);
    }

    public sealed class Appender : AppenderSkeleton
    {
        /// <summary>LAB_TRACE=1 prints the bots' own trace.</summary>
        internal static readonly bool ShowTrace = Environment.GetEnvironmentVariable("LAB_TRACE") == "1";

        protected override void Append(LoggingEvent e)
        {
            if (ShowTrace && e.LoggerName.EndsWith("BotTrace")) { Console.WriteLine("    . " + e.RenderedMessage); return; }
            if (e.Level < Level.Warn) return;
            var exception = e.ExceptionObject ?? e.MessageObject as Exception;
            if (exception != null) Exception("", exception);
            else Problem(e.Level >= Level.Error ? "ERROR" : "WARN", e.RenderedMessage ?? "");
        }
    }
}

/// <summary>Spell casts are async void: without this, an exception in one would kill the process from a thread pool thread.</summary>
internal sealed class InlineContext : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object state)
    {
        try { d(state); }
        catch (Exception e) { Log.Exception("in an async spell: ", e); }
    }
    public override void Send(SendOrPostCallback d, object state) => Post(d, state);
}
