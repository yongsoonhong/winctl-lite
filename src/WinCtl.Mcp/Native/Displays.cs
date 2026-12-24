using System.Diagnostics;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>Number counts from left to right, because two displays of the same model also have the same name.</summary>
internal sealed record DisplayArea(nint Screen, int Number, string Name, Area Work)
{
    public override string ToString() => $"{Number} \"{Name}\"";
}

internal sealed record Display(string Name, string Device, bool On);

/// <summary>Reads and changes which displays are in use, like the Win+P menu but through the Windows display API.</summary>
internal static unsafe class Displays
{
    // The four choices of Win+P, with the numbers that Windows gives them.
    private static readonly Dictionary<string, uint> Modes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["first"] = 1, ["duplicate"] = 2, ["extend"] = 4, ["second"] = 8,
    };

    private const uint AllPaths = 1, CurrentMode = 4, Apply = 0x80;
    private const int PathActive = 1;

    /// <summary>The current mode, or "custom" when it is none of the four.</summary>
    public static string Mode()
    {
        Query(CurrentMode, out var mode);
        return Modes.FirstOrDefault(m => m.Value == mode).Key ?? "custom";
    }

    /// <summary>The connected displays, each one once.</summary>
    public static List<Display> Connected()
    {
        var displays = new Dictionary<string, Display>();
        foreach (var path in Query(AllPaths, out _))
        {
            if (path.Target.Available == 0) continue;
            if (NameOf(path) is not var (name, device)) continue;
            // The same display is listed once for every output of the graphics card that could drive it.
            var on = (path.Flags & PathActive) != 0 || (displays.TryGetValue(device, out var seen) && seen.On);
            displays[device] = new(name, device, on);
        }
        return [.. displays.Values];
    }

    /// <summary>Every part of the desktop with the names of the displays that show it.</summary>
    public static List<(nint Screen, List<string> Names)> Screens()
    {
        var names = new Dictionary<string, List<string>>();
        foreach (var path in Query(CurrentMode, out _))
        {
            var source = new Win32.ScreenName { Type = 1, Size = (uint)sizeof(Win32.ScreenName), Adapter = path.SourceAdapter, Id = path.SourceId };
            if (Win32.DisplayConfigGetScreenName(&source) != 0 || NameOf(path) is not var (name, _)) continue;
            var screen = new string(source.Device);
            if (!names.TryGetValue(screen, out var list)) names[screen] = list = [];
            list.Add(name);
        }

        var handles = new List<nint>();
        var pin = GCHandle.Alloc(handles);
        try { Win32.EnumDisplayMonitors(0, 0, &Collect, GCHandle.ToIntPtr(pin)); }
        finally { pin.Free(); }
        return [.. handles.Select(h =>
        {
            var info = new Win32.MonitorInfo { Size = (uint)sizeof(Win32.MonitorInfo) };
            return (h, Win32.GetMonitorInfo(h, &info) && names.TryGetValue(new string(info.Device), out var found) ? found : []);
        })];
    }

    /// <summary>The displays as places for windows, from left to right. Work is the part without the taskbar.</summary>
    public static List<DisplayArea> Areas()
    {
        var areas = new List<(nint Screen, string Name, Win32.Rect Work)>();
        foreach (var (screen, names) in Screens())
        {
            var info = new Win32.MonitorInfo { Size = (uint)sizeof(Win32.MonitorInfo) };
            if (Win32.GetMonitorInfo(screen, &info)) areas.Add((screen, names.Count > 0 ? string.Join(" + ", names) : "Unnamed display", info.Work));
        }
        return [.. areas.OrderBy(a => a.Work.Left).ThenBy(a => a.Work.Top)
            .Select((a, i) => new DisplayArea(a.Screen, i + 1, a.Name, new(a.Work.Left, a.Work.Top, a.Work.Right - a.Work.Left, a.Work.Bottom - a.Work.Top)))];
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint monitor, nint dc, nint area, nint param)
    {
        ((List<nint>)GCHandle.FromIntPtr(param).Target!).Add(monitor);
        return 1;
    }

    private static (string Name, string Device)? NameOf(Win32.DisplayPath path)
    {
        var info = new Win32.DisplayName { Type = 2, Size = (uint)sizeof(Win32.DisplayName), Adapter = path.Target.Adapter, Id = path.Target.Id };
        if (Win32.DisplayConfigGetDeviceInfo(&info) != 0) return null;
        var name = new string(info.Friendly);
        return (name.Length > 0 ? name : "Built-in or unnamed display", new string(info.Device));
    }

    public static string Describe() =>
        $"Mode: {Mode()}\n" + string.Join('\n', Connected().Select(d => $"{(d.On ? "on " : "off")}  {d.Name}"));

    public static void Switch(string mode)
    {
        if (!Modes.TryGetValue(mode.Trim(), out var wanted)) throw new WinCtlException("The mode must be first, second, extend or duplicate.");
        if (Mode().Equals(mode.Trim(), StringComparison.OrdinalIgnoreCase)) return;
        if (wanted != 1 && Connected().Count < 2) throw new WinCtlException("Windows sees only one display, so nothing was changed. The other one may be off or unplugged.");

        var error = Win32.SetDisplayConfig(0, null, 0, null, Apply | wanted);
        if (error != 0) throw new WinCtlException($"Windows refused to change the displays (error {error}). The mode is still {Mode()}.");

        var clock = Stopwatch.StartNew();
        while (!Mode().Equals(mode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            if (clock.ElapsedMilliseconds > 5000) throw new WinCtlException($"Windows accepted the change, but the mode is now {Mode()}.\n{Describe()}");
            Thread.Sleep(100);
        }
        Thread.Sleep(1000); // Windows moves the open windows a moment later.
    }

    private static Win32.DisplayPath[] Query(uint flags, out uint mode)
    {
        // The displays can change between the two calls.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            uint current = 0;
            mode = 0;
            if (Win32.GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount) != 0) break;
            var paths = new Win32.DisplayPath[pathCount];
            var details = new byte[modeCount * 64]; // DISPLAYCONFIG_MODE_INFO, not used here
            int error;
            fixed (Win32.DisplayPath* p = paths)
            fixed (byte* d = details)
                error = Win32.QueryDisplayConfig(flags, ref pathCount, p, ref modeCount, d, flags == CurrentMode ? &current : null);
            if (error == 122 /* buffer too small */) { Thread.Sleep(50); continue; }
            if (error != 0) break;
            mode = current;
            return paths[..(int)pathCount];
        }
        throw new WinCtlException("Windows did not tell which displays are connected.");
    }
}
