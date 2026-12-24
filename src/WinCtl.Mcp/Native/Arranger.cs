using System.Diagnostics;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>Moves and sizes windows.</summary>
internal static unsafe class Arranger
{
    private const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10, Async = 0x4000; // SetWindowPos
    private const int Maximize = 3, Minimize = 6, Restore = 9; // ShowWindow

    /// <summary>Where the window is now, in words.</summary>
    public static string Describe(WindowInfo window)
    {
        if (Win32.IsIconic(window.Handle)) return "minimized";
        var display = DisplayOf(window, Displays.Areas());
        return (Win32.IsZoomed(window.Handle) ? "maximized" : Visible(window).ToString()) + (display is null ? "" : $" on display {display}");
    }

    public static void Hide(WindowInfo window)
    {
        Win32.ShowWindowAsync(window.Handle, Minimize);
        if (!WaitUntil(() => Win32.IsIconic(window.Handle))) throw new WinCtlException($"\"{window.Title}\" did not minimize.");
    }

    /// <summary>Puts the window in front at a position. Without a position it keeps its size, and stays maximized if it was.</summary>
    public static string Place(WindowInfo window, string? position, string? displayName)
    {
        // Everything that can be wrong with the request is checked before anything moves.
        var displays = Displays.Areas();
        var wanted = string.IsNullOrWhiteSpace(displayName) ? null : Find(displays, displayName.Trim());

        Windows.Activate(window);
        WaitUntil(() => !Win32.IsIconic(window.Handle));
        var current = DisplayOf(window, displays) ?? throw new WinCtlException("Windows did not tell which display the window is on. Nothing was moved.");
        var display = wanted ?? current;
        var maximize = position == "maximize" || (position is null && Win32.IsZoomed(window.Handle));

        if (Win32.IsZoomed(window.Handle) && (!maximize || display != current)) Unmaximize(window);
        if (!maximize || display != current)
        {
            // Without WS_THICKFRAME, people cannot resize the window either, and its content would not follow.
            var fixedSize = (Win32.GetWindowLongPtr(window.Handle, -16) & 0x40000) == 0;
            var now = Visible(window);
            var target = position is null or "maximize" or "restore"
                ? display == current ? now.Inside(display.Work) : now.MovedFrom(current.Work, display.Work)
                : display.Work.Part(position);
            if (position == "restore" && display == current) target = now;
            if (fixedSize) target = (target with { Width = now.Width, Height = now.Height }).Inside(display.Work);
            Move(window, target, fixedSize);
        }
        if (maximize && !Win32.IsZoomed(window.Handle))
        {
            Win32.ShowWindowAsync(window.Handle, Maximize);
            if (!WaitUntil(() => Win32.IsZoomed(window.Handle))) throw new WinCtlException($"\"{window.Title}\" did not maximize. It is now {Describe(window)}.");
        }

        if (DisplayOf(window, displays) != display) throw new WinCtlException($"\"{window.Title}\" did not go to display {display}. It is now {Describe(window)}.");
        return Describe(window);
    }

    private static void Unmaximize(WindowInfo window)
    {
        Win32.ShowWindowAsync(window.Handle, Restore);
        if (!WaitUntil(() => !Win32.IsZoomed(window.Handle))) throw new WinCtlException($"\"{window.Title}\" stays maximized. Nothing was moved.");
        Thread.Sleep(100); // The window takes its earlier size a moment later.
    }

    private static void Move(WindowInfo window, Area target, bool fixedSize)
    {
        // On a display with another scale, the window resizes itself after the first move, and its border changes too.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var visible = Visible(window);
            if (visible.IsNear(target, 1)) return;
            // Windows 10 and 11 count an invisible border as part of the window. Leave it out, or there would be gaps.
            if (!Win32.GetWindowRect(window.Handle, out var full)) throw Closed(window);
            int left = visible.X - full.Left, top = visible.Y - full.Top;
            int right = full.Right - visible.X - visible.Width, bottom = full.Bottom - visible.Y - visible.Height;
            // Async, so that an app that hangs does not hang this server too.
            if (!Win32.SetWindowPos(window.Handle, 0, target.X - left, target.Y - top, target.Width + left + right, target.Height + top + bottom,
                NoZOrder | NoActivate | Async | (fixedSize ? NoSize : 0)))
                throw new WinCtlException($"Windows refused to move \"{window.Title}\".");
            WaitUntil(() => Visible(window).IsNear(target, 1), 300);
        }
    }

    /// <summary>The window as people see it, without the invisible border.</summary>
    internal static Area Visible(WindowInfo window)
    {
        if (Win32.DwmGetWindowRect(window.Handle, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var rect, sizeof(Win32.Rect)) != 0
            && !Win32.GetWindowRect(window.Handle, out rect)) throw Closed(window);
        return new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    private static WinCtlException Closed(WindowInfo window) => new($"\"{window.Title}\" has just closed.");

    private static DisplayArea? DisplayOf(WindowInfo window, List<DisplayArea> displays)
    {
        var screen = Win32.MonitorFromWindow(window.Handle, 2 /* the nearest one */);
        return displays.Find(d => d.Screen == screen);
    }

    private static DisplayArea Find(List<DisplayArea> displays, string name)
    {
        var hits = int.TryParse(name, out var number) ? displays.FindAll(d => d.Number == number) : NameMatcher.Find(displays, name, d => d.Name);
        return hits.Count == 1 ? hits[0] : throw new WinCtlException(
            $"{(hits.Count == 0 ? $"No display in use matches '{name}'" : $"'{name}' matches {hits.Count} displays; use the number")}. Nothing was moved. Displays, from left to right:\n{string.Join('\n', displays)}");
    }

    private static bool WaitUntil(Func<bool> done, int timeoutMs = 1500)
    {
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(20))
        {
            if (done()) return true;
            if (clock.ElapsedMilliseconds > timeoutMs) return false;
        }
    }
}
