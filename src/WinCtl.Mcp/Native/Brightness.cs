using System.Diagnostics;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>The backlight of external monitors, set over the display cable (DDC/CI).</summary>
internal static unsafe class Brightness
{
    /// <summary>The brightness in percent of every display in use; null where the monitor does not answer.</summary>
    public static List<(string Name, int? Percent)> Read() => ForEach((name, monitor) => (name, Get(monitor)?.Percent));

    /// <summary>Sets the displays that match, and returns what each of them reports afterwards.</summary>
    public static List<(string Name, int? Percent)> Set(int percent, IReadOnlyCollection<string> names) => [.. ForEach((name, monitor) =>
    {
        if (!names.Contains(name)) return (name, (int?)-1);
        if (Get(monitor) is not { } range) return (name, null);
        var value = range.Min + (uint)Math.Round((range.Max - range.Min) * percent / 100.0);
        int? now = null;
        // A monitor can also drop the command itself, so look whether it arrived.
        for (var i = 0; i < 3 && (now is null || Math.Abs(now.Value - percent) > 1); i++)
        {
            if (!Retry(() => Win32.SetMonitorBrightness(monitor, value))) return (name, null);
            Thread.Sleep(100); // Monitors need a moment before they answer again.
            now = Get(monitor)?.Percent;
        }
        return (name, now);
    }).Where(d => d.Item2 != -1)];

    private static (uint Min, uint Max, int Percent)? Get(nint monitor)
    {
        uint min = 0, now = 0, max = 0;
        return Retry(() => Win32.GetMonitorBrightness(monitor, out min, out now, out max)) && max > min
            ? (min, max, (int)Math.Round((now - min) * 100.0 / (max - min)))
            : null;
    }

    // The cable protocol is slow, and some monitors leave every second question unanswered.
    private static bool Retry(Func<bool> action)
    {
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(60))
        {
            if (action()) return true;
            if (clock.ElapsedMilliseconds > 2000) return false;
        }
    }

    private static List<T> ForEach<T>(Func<string, nint, T> action)
    {
        var results = new List<T>();
        foreach (var (screen, names) in Displays.Screens())
        {
            if (!Win32.GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out var count) || count == 0) continue;
            var monitors = new Win32.PhysicalMonitor[count];
            fixed (Win32.PhysicalMonitor* p = monitors)
            {
                if (!Win32.GetPhysicalMonitorsFromHMONITOR(screen, count, p)) continue;
                try
                {
                    // When displays show the same picture, Windows groups them; their order is the same in both lists.
                    for (var i = 0; i < count; i++) results.Add(action(i < names.Count ? names[i] : $"Display {results.Count + 1}", p[i].Handle));
                }
                finally { Win32.DestroyPhysicalMonitors(count, p); }
            }
        }
        return results;
    }
}
