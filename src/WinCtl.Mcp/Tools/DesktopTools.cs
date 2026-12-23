using System.ComponentModel;
using System.Diagnostics;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tools;

internal static class DesktopTools
{
    private static readonly Lock Desktop = new();

    public static McpServerPrimitiveCollection<McpServerTool> All() =>
    [
        McpServerTool.Create(PressShortcut, new() { Name = "press_shortcut" }),
        McpServerTool.Create(OpenApp, new()
        {
            Name = "open_app",
            // Naming the language lets the client get the name right on the first call.
            Description = "Open an installed Windows app by its Start menu name, or a local .exe file by its full path. Waits briefly for its window. "
                + $"This PC lists app names in {Apps.DisplayLanguage}.",
        }),
        McpServerTool.Create(SwitchWindow, new() { Name = "switch_window" }),
        McpServerTool.Create(CloseWindow, new() { Name = "close_window", Destructive = true }),
    ];

    [Description("Press a keyboard shortcut in Windows, such as Ctrl+Shift+Space. It goes to the window in front, or to the given window after bringing it to the front.")]
    private static string PressShortcut(
        [Description("Modifiers (Ctrl, Shift, Alt, Win), then one key, joined by +. Examples: Ctrl+S, Alt+F4, Win+D, F5.")] string keys,
        [Description("Optional window title, process name or id. The keys are sent only if this window is in front.")] string? window = null) => Run(() =>
    {
        var shortcut = Shortcut.Parse(keys);
        if (!string.IsNullOrWhiteSpace(window)) Windows.Activate(Windows.Resolve(window.Trim()));

        var target = Windows.Foreground();
        if (target is not null && Windows.IsOutOfReach(target))
            throw new WinCtlException($"\"{target.Title}\" runs as administrator, so Windows blocks keys from this server.");
        Keyboard.Press(shortcut);
        return $"Pressed {shortcut.Display}" + (target is null ? "." : $" in {target.Process} \"{target.Title}\".");
    });

    private static string OpenApp(
        [Description("Examples: Notepad, Google Chrome, C:\\Tools\\app.exe. Arguments are not supported.")] string name) => Run(() =>
    {
        var before = Windows.List().Select(w => w.Handle).ToHashSet();
        var opened = Apps.Open(name);
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 5000)
        {
            if (Windows.List().Find(w => !before.Contains(w.Handle)) is { } window)
                return $"Opened {opened}. New window: {window}";
            Thread.Sleep(50);
        }
        return $"Opened {opened}. No new window appeared within 5 seconds; it may still be loading or may have reused an open window.";
    });

    [Description("Bring a window to the front, restoring it if minimized. Without a query, list the open windows.")]
    private static string SwitchWindow(
        [Description("Window title, process name (such as chrome) or id from the list. Part of a name is enough.")] string? query = null) => Run(() =>
    {
        if (string.IsNullOrWhiteSpace(query)) return Windows.Format(Windows.List());
        var window = Windows.Resolve(query.Trim());
        Windows.Activate(window);
        return $"Switched to {window.Process} \"{window.Title}\".";
    });

    [Description("Close one window, like clicking its X button. The app may still ask to save, and then the window stays open. Never ends a process by force.")]
    private static string CloseWindow(
        [Description("Window title, process name or id from switch_window. Must match exactly one window.")] string query) => Run(() =>
    {
        if (string.IsNullOrWhiteSpace(query)) throw new WinCtlException("Say which window to close.");
        var window = Windows.Resolve(query.Trim());
        Windows.Close(window);
        return $"Closed {window.Process} \"{window.Title}\".";
    });

    // One desktop, one keyboard: run calls one at a time. McpException messages reach the client.
    private static string Run(Func<string> action)
    {
        lock (Desktop)
        {
            try { return action(); }
            catch (WinCtlException e) { throw new McpException(e.Message); }
        }
    }
}
