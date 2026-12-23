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
        McpServerTool.Create(TypeText, new() { Name = "type_text" }),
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
        var target = Target(window);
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

    [Description("Type text, in any language, where the cursor is: in the window in front, or in the given window after bringing it to the front. It does not choose a text box; use a shortcut to focus one if needed.")]
    private static string TypeText(
        [Description("The text. A line break presses Enter, which sends the message in many chat apps.")] string text,
        [Description("Optional window title, process name or id. Nothing is typed unless this window is in front.")] string? window = null,
        [Description("Press Enter after the text.")] bool enter = false) => Run(() =>
    {
        text = text.ReplaceLineEndings("\n");
        if (text.Length == 0) throw new WinCtlException("The text is empty.");
        if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\t'))) throw new WinCtlException("The text contains control characters. Use press_shortcut for keys.");
        if (enter) text += "\n";

        var target = Target(window) ?? throw new WinCtlException("No window is in front, so there is nowhere to type.");
        var typed = Keyboard.Type(text, () => Windows.IsForeground(target));
        if (typed < text.Length)
            throw new WinCtlException($"Stopped after {typed} of {text.Length} characters, because \"{target.Title}\" was no longer in front or Windows blocked the input.");
        return $"Typed {text.Length - (enter ? 1 : 0)} characters{(enter ? " and pressed Enter" : "")} in {target.Process} \"{target.Title}\".";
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

    /// <summary>The window that input will go to, once it is in front and we are allowed to reach it.</summary>
    private static WindowInfo? Target(string? window)
    {
        if (!string.IsNullOrWhiteSpace(window)) Windows.Activate(Windows.Resolve(window.Trim()));
        var target = Windows.Foreground();
        if (target is not null) Windows.RequireReach(target);
        return target;
    }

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
