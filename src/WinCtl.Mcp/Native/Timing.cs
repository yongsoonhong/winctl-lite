using System.Diagnostics;

namespace WinCtl.Mcp.Native;

/// <summary>Shows on stderr how long the steps take, if WINCTL_TIMING is 1. Only names of steps and window classes, never what is on screen.</summary>
internal static class Timing
{
    public static readonly bool On = Environment.GetEnvironmentVariable("WINCTL_TIMING") == "1";

    public static long Start() => On ? Stopwatch.GetTimestamp() : 0;

    public static void Log(string step, long start, nint window = 0, int? count = null)
    {
        if (!On) return;
        var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Write(FormattableString.Invariant($"{step} {time:F1} ms") + (window == 0 ? "" : " " + Windows.ClassName(window)) + (count is { } n ? $" ({n})" : ""));
    }

    public static void Write(string line)
    {
        if (On) Console.Error.WriteLine("timing " + line);
    }
}
