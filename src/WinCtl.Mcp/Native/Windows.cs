using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

internal sealed record WindowInfo(nint Handle, string Title, string Process, bool Minimized, bool Blocked)
{
    public string Id => $"0x{Handle:X}";
    public override string ToString() => $"{Id}  {Process}  \"{Title}\"{(Minimized ? "  (minimized)" : "")}{(Blocked ? "  (higher privileges: Windows blocks all input from this server)" : "")}";
}

internal static unsafe class Windows
{
    public static List<WindowInfo> List() => [.. All().Where(IsSwitchable).Select(Describe)];

    /// <summary>The window with its open menus and dialogs, which are separate windows to Windows.</summary>
    public static List<nint> WithPopups(WindowInfo window)
    {
        var root = Win32.GetAncestor(window.Handle, 3 /* GA_ROOTOWNER */);
        Win32.GetWindowThreadProcessId(window.Handle, out var process);
        return [window.Handle, .. All().Where(w =>
        {
            if (w == window.Handle || !Win32.IsWindowVisible(w)) return false;
            if (Win32.GetAncestor(w, 3) == root || Owners(w).Contains(window.Handle)) return true;
            Win32.GetWindowThreadProcessId(w, out var owner);
            return owner == process && !IsSwitchable(w) && !BelongsElsewhere(w);
        })];
    }

    // Many menus have no owner, so being of the same process has to do for them. But Explorer also runs the desktop and the
    // taskbar, and reading the desktop icons can take seconds.
    private static readonly HashSet<string> Shell = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>True for a window of the same process that is no menu or dialog of the window in question.</summary>
    private static bool BelongsElsewhere(nint window)
    {
        if (Win32.DwmGetWindowAttribute(window, 14 /* cloaked */, out var cloaked, 4) == 0 && cloaked != 0) return true;
        if (!Win32.GetWindowRect(window, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top) return true;
        if (Shell.Contains(ClassName(window))) return true;
        // A dialog of another open window, such as a second document.
        return Owners(window).Any(IsSwitchable);
    }

    /// <summary>The window that owns this one, the owner of that one, and so on. GA_ROOTOWNER misses the owner of dialogs without the popup style.</summary>
    private static IEnumerable<nint> Owners(nint window)
    {
        for (var depth = 0; depth < 16 && (window = Win32.GetWindow(window, 4 /* GW_OWNER */)) != 0; depth++) yield return window;
    }

    public static (int X, int Y) Origin(WindowInfo window) =>
        Win32.GetWindowRect(window.Handle, out var rect) ? (rect.Left, rect.Top) : throw new WinCtlException($"\"{window.Title}\" has just closed.");

    /// <summary>The middle of the window, measured from its top-left corner.</summary>
    public static (int X, int Y) Middle(WindowInfo window) =>
        Win32.GetWindowRect(window.Handle, out var rect) ? ((rect.Right - rect.Left) / 2, (rect.Bottom - rect.Top) / 2) : throw new WinCtlException($"\"{window.Title}\" has just closed.");

    /// <summary>True when a click at this screen position lands on the window or one of its popups.</summary>
    public static bool Owns(WindowInfo window, int x, int y)
    {
        var hit = Win32.GetAncestor(Win32.WindowFromPoint(new() { X = x, Y = y }), 2 /* GA_ROOT */);
        return hit != 0 && WithPopups(window).Contains(hit);
    }

    private static List<nint> All()
    {
        var handles = new List<nint>();
        var pin = GCHandle.Alloc(handles);
        try { Win32.EnumWindows(&Collect, GCHandle.ToIntPtr(pin)); }
        finally { pin.Free(); }
        return handles;
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint window, nint param)
    {
        ((List<nint>)GCHandle.FromIntPtr(param).Target!).Add(window);
        return 1;
    }

    /// <summary>Finds exactly one window by id, title or process name, or explains why it cannot.</summary>
    public static WindowInfo Resolve(string query)
    {
        var all = List();
        if (query.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && nint.TryParse(query.AsSpan(2), NumberStyles.HexNumber, null, out var handle))
            return all.Find(w => w.Handle == handle) ?? throw new WinCtlException($"No open window has the id {query}.");

        var hits = NameMatcher.Find(all, query, w => w.Title, w => w.Process);
        return hits.Count switch
        {
            1 => hits[0],
            0 => throw new WinCtlException($"No open window matches '{query}'. Open windows:\n{Format(all)}"),
            _ => throw new WinCtlException($"'{query}' matches {hits.Count} windows. Call again with one of these ids:\n{Format(hits)}"),
        };
    }

    public static string Format(IEnumerable<WindowInfo> windows)
    {
        var text = string.Join('\n', windows);
        return text.Length == 0 ? "(none)" : text;
    }

    public static void Activate(WindowInfo window)
    {
        // Already there: leave it alone, so that an open menu stays open.
        if (!window.Minimized && IsForeground(window)) return;
        if (window.Minimized) Win32.ShowWindowAsync(window.Handle, 9 /* SW_RESTORE */);

        var target = Win32.GetLastActivePopup(window.Handle);
        if (target == 0) target = window.Handle;

        Win32.SetForegroundWindow(target);
        if (WaitForForeground(window.Handle, 150)) return;

        // Windows only lets the process behind the latest input take the foreground.
        // An empty mouse event makes that us, without moving the pointer or pressing anything.
        var nudge = new Win32.Input { Type = Win32.InputMouse };
        Win32.SendInput(1, &nudge, sizeof(Win32.Input));
        Win32.SetForegroundWindow(target);
        if (!WaitForForeground(window.Handle, 500))
            throw new WinCtlException($"Windows refused to bring \"{window.Title}\" to the front.");
    }

    /// <summary>Asks the window to close, like its X button. Never ends the process, so save prompts still appear.</summary>
    public static void Close(WindowInfo window)
    {
        RequireReach(window);
        if (!Win32.IsWindowEnabled(window.Handle))
            throw new WinCtlException($"\"{window.Title}\" is waiting for an answer in one of its dialogs. Nothing was closed.");
        if (!Win32.PostMessage(window.Handle, 0x10 /* WM_CLOSE */, 0, 0) && Win32.IsWindow(window.Handle))
            throw new WinCtlException($"Windows refused to close \"{window.Title}\".");

        var clock = Stopwatch.StartNew();
        while (Win32.IsWindow(window.Handle) && Win32.IsWindowVisible(window.Handle))
        {
            if (clock.ElapsedMilliseconds > 3000)
                throw new WinCtlException($"\"{window.Title}\" was asked to close but is still open. It may be asking whether to save; let the user decide.");
            Thread.Sleep(10);
        }
    }

    private static bool WaitForForeground(nint window, int timeoutMs)
    {
        var root = Win32.GetAncestor(window, 3 /* GA_ROOTOWNER */);
        var clock = Stopwatch.StartNew();
        do
        {
            var current = Win32.GetForegroundWindow();
            if (current != 0 && (current == window || Win32.GetAncestor(current, 3) == root || Owners(current).Contains(window))) return true;
            Thread.Sleep(5);
        } while (clock.ElapsedMilliseconds < timeoutMs);
        return false;
    }

    public static bool IsForeground(WindowInfo window) => WaitForForeground(window.Handle, 0);

    public static WindowInfo? Foreground()
    {
        var handle = Win32.GetForegroundWindow();
        return handle == 0 ? null : Describe(handle);
    }

    public static void RequireReach(WindowInfo window)
    {
        if (window.Blocked)
            throw new WinCtlException($"{window.Process} \"{window.Title}\" runs with higher privileges than this server, so Windows blocks keys, text, clicks and closing, also from other tools without those privileges. Nothing was sent; the user has to do this step.");
    }

    /// <summary>
    /// True when the window's process has a higher integrity level than this one: administrator apps, and apps with
    /// UIAccess such as some assistants. Windows (UIPI) then drops our input without telling us.
    /// </summary>
    private static bool IsOutOfReach(nint window)
    {
        Win32.GetWindowThreadProcessId(window, out var pid);
        var process = Win32.OpenProcess(Win32.ProcessQueryLimitedInformation, false, pid);
        if (process == 0) return Marshal.GetLastPInvokeError() == Win32.ErrorAccessDenied;
        try { return IntegrityLevel(process) > IntegrityLevel(Win32.GetCurrentProcess()); }
        finally { Win32.CloseHandle(process); }
    }

    private static uint IntegrityLevel(nint process)
    {
        if (!Win32.OpenProcessToken(process, Win32.TokenQuery, out var token))
            return Marshal.GetLastPInvokeError() == Win32.ErrorAccessDenied ? uint.MaxValue : 0;
        try
        {
            // TOKEN_MANDATORY_LABEL: a pointer to a SID whose last part is the level, followed by the SID itself.
            var buffer = stackalloc nint[16];
            if (!Win32.GetTokenInformation(token, 25 /* TokenIntegrityLevel */, buffer, 16 * sizeof(nint), out _)) return 0;
            return *Win32.GetSidSubAuthority(buffer[0], (uint)(*Win32.GetSidSubAuthorityCount(buffer[0]) - 1));
        }
        finally { Win32.CloseHandle(token); }
    }

    // The windows that Alt+Tab shows on the current desktop, plus bars that never take focus by themselves.
    internal static bool IsSwitchable(nint window)
    {
        if (!Win32.IsWindowVisible(window) || Title(window).Length == 0) return false;
        var style = Win32.GetWindowLongPtr(window, -20 /* GWL_EXSTYLE */);
        var isAppWindow = (style & 0x40000) != 0;
        if ((style & 0x80) != 0 /* tool window */) return false;
        if (Win32.GetWindow(window, 4 /* GW_OWNER */) != 0 && !isAppWindow) return false;
        // Cloaked: suspended store apps and other virtual desktops.
        return Win32.DwmGetWindowAttribute(window, 14, out var cloaked, 4) != 0 || cloaked == 0;
    }

    internal static WindowInfo Describe(nint window) =>
        new(window, Title(window), ProcessName(window), Win32.IsIconic(window), IsOutOfReach(window));

    private static string Title(nint window)
    {
        var buffer = stackalloc char[512];
        return new string(buffer, 0, Win32.GetWindowText(window, buffer, 512));
    }

    internal static string ClassName(nint window)
    {
        var buffer = stackalloc char[256];
        return new string(buffer, 0, Win32.GetClassName(window, buffer, 256));
    }

    /// <summary>The program file of a window, and the app id if it is a packaged (store) app.</summary>
    internal static (string Path, string AppId) Program(nint window)
    {
        Win32.GetWindowThreadProcessId(window, out var pid);
        var process = Win32.OpenProcess(Win32.ProcessQueryLimitedInformation, false, pid);
        if (process == 0) return ("", "");
        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            var path = Win32.QueryFullProcessImageName(process, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : "";
            uint length = 1024;
            return (path, Win32.GetApplicationUserModelId(process, ref length, buffer) == 0 && length > 1 ? new string(buffer, 0, (int)length - 1) : "");
        }
        finally { Win32.CloseHandle(process); }
    }

    private static string ProcessName(nint window)
    {
        Win32.GetWindowThreadProcessId(window, out var pid);
        var process = Win32.OpenProcess(Win32.ProcessQueryLimitedInformation, false, pid);
        if (process == 0) return "unknown";
        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            return Win32.QueryFullProcessImageName(process, 0, buffer, ref size)
                ? Path.GetFileNameWithoutExtension(new string(buffer, 0, (int)size))
                : "unknown";
        }
        finally { Win32.CloseHandle(process); }
    }
}
