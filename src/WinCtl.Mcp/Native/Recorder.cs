using System.Collections.Concurrent;
using System.Diagnostics;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>
/// Turns what the user does into script lines. Typed text is not taken from the keys: it is read from the text box when
/// the user moves on. That gets Chinese and other input methods right, and passwords never pass through here.
/// </summary>
internal sealed class Recorder : IDisposable
{
    private sealed record Note(string Text) : Step { public override string ToString() => "# " + Text; }

    private enum Typing { Readable, Unreadable, Secret }

    private sealed class Session(nint front, UiProbe.Box? box, Typing kind, string before)
    {
        public nint Front => front;
        public UiProbe.Box? Box => box;
        public Typing Kind => kind;
        public string Before => before;
        public bool Composing;
    }

    private static readonly HashSet<string> LauncherProcesses = new(StringComparer.OrdinalIgnoreCase) { "StartMenuExperienceHost", "SearchHost", "SearchApp", "ShellExperienceHost" };
    private static readonly HashSet<string> LauncherClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "TaskListThumbnailWnd", "MultitaskingViewFrame", "Progman", "WorkerW"];

    private readonly nint own;
    private readonly UiProbe probe = new();
    private readonly InstalledApps apps = Apps.Catalog();
    private readonly List<Step> steps = [];
    private HashSet<nint> known = [.. Windows.List().Select(w => w.Handle)];
    private bool launching;
    private nint current;
    private Session? session;
    private (InputEvent Input, bool Ignored)? press;
    private int wheel;

    /// <param name="own">The window that the recorder runs in. What happens there is not recorded.</param>
    public Recorder(nint own) => this.own = own;

    public IReadOnlyList<Step> Steps => steps;
    public int Actions => steps.Count(s => s is not (Note or WindowStep));

    /// <summary>Handles input until the user presses the stop shortcut or the time is over. Returns false on timeout.</summary>
    public bool Run(BlockingCollection<InputEvent> queue, TimeSpan limit)
    {
        var end = DateTime.UtcNow + limit;
        while (true)
        {
            var left = end - DateTime.UtcNow;
            if (left <= TimeSpan.Zero || !queue.TryTake(out var input, left))
            {
                Finish(new() { Front = Win32.GetForegroundWindow() });
                return false;
            }
            try
            {
                if (input.Kind == InputKind.Stop) { Finish(input); return true; }
                Handle(input);
            }
            catch (Exception e) when (e is WinCtlException or System.Runtime.InteropServices.COMException)
            {
                Add(new Note("Something here could not be recorded."));
            }
            finally { input.Done.Set(); }
        }
    }

    private void Finish(InputEvent input)
    {
        EndTyping(input);
        // The last action may have been opening or switching to a window.
        if (!IsOwn(input.Front) && !IsLauncher(input.Front) && Owner(input.Front) is var window and not 0) Enter(window);
    }

    private void Handle(InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.Key: OnKey(input); break;
            case InputKind.ButtonDown: OnClick(input); break;
            case InputKind.ButtonUp: OnButtonUp(input); break;
            case InputKind.Wheel: OnWheel(input); break;
        }
    }

    // --- keyboard ---------------------------------------------------------

    private void OnKey(InputEvent input)
    {
        var plain = !input.Ctrl && !input.Alt && !input.Win;
        var isText = plain && IsTextKey(input.Vk);
        if (session is { } open && open.Front == input.Front && plain)
        {
            // While an input method is composing, Enter and the arrows choose a word; they are not keys for the app.
            var composing = open.Composing;
            if (isText) open.Composing = input.Vk is >= 'A' and <= 'Z' ? InputMethodIsOn(input.Front) : composing && input.Vk is 0x08 or 0xBB or 0xBD;
            else if (composing && input.Vk is 0x0D or 0x1B) open.Composing = false;
            if (isText || (composing && input.Vk is 0x0D or 0x1B or >= 0x21 and <= 0x28)) return;
        }

        if (IsOwn(input.Front)) { EndTyping(input); return; }
        if (IsLauncher(input.Front)) { EndTyping(input); Launching(); return; }
        // Switching windows and keyboard languages shows in the next window line, or does not matter for a replay.
        if ((input.Alt && input.Vk is 0x09 or 0x1B) || (input.Win && input.Vk is 0x20 or 0x09) || input.Vk is 0x14 or 0x90 or 0x91) { EndTyping(input); return; }

        EndTyping(input);
        var window = Owner(input.Front);
        if (window == 0) { Unknown(input.Front); return; }
        Enter(window);

        if (isText)
        {
            var box = probe.WithCursor();
            if (box is { TakesNoText: true, Secret: false }) box.Dispose();
            else
            {
                var before = box?.Content();
                var kind = box is { Secret: true } ? Typing.Secret : before is null || input.Released ? Typing.Unreadable : Typing.Readable;
                session = new(input.Front, box, kind, before ?? "") { Composing = input.Vk is >= 'A' and <= 'Z' && InputMethodIsOn(input.Front) };
                return;
            }
        }
        Press(input);
    }

    private void Press(InputEvent input)
    {
        var (vk, shift) = input.Vk switch
        {
            >= 0x60 and <= 0x69 => ((ushort)(input.Vk - 0x60 + '0'), input.Shift),
            0x6A => ((ushort)'8', true), 0x6B => ((ushort)0xBB, true), 0x6D => ((ushort)0xBD, false),
            0x6E => ((ushort)0xBE, false), 0x6F => ((ushort)0xBF, false),
            _ => (input.Vk, input.Shift),
        };
        if (Shortcut.NameOf(vk) is not { } name) return;
        Shortcut keys;
        try { keys = Shortcut.Parse((input.Ctrl ? "Ctrl+" : "") + (input.Alt ? "Alt+" : "") + (shift ? "Shift+" : "") + (input.Win ? "Win+" : "") + name); }
        catch (WinCtlException) { return; } // Reserved by Windows.

        if (steps.Count > 0 && steps[^1] is PressStep last && last.Keys.Display == keys.Display && last.Times < 999) { steps[^1] = last with { Times = last.Times + 1 }; return; }
        if (keys.Display is "Ctrl+V" or "Shift+Insert") Add(new Note("The next line pastes whatever is in the clipboard at that moment."));
        Add(new PressStep(keys, 1));
    }

    private static bool IsTextKey(ushort vk) => vk is 0x20 or 0x08 or 0x2E or >= '0' and <= '9' or >= 'A' and <= 'Z'
        or >= 0x60 and <= 0x6B or >= 0x6D and <= 0x6F or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2 or 0xE5 or 0xE7;

    private static bool InputMethodIsOn(nint front)
    {
        var ime = Win32.ImmGetDefaultIMEWnd(front);
        if (ime == 0) return false;
        return Win32.SendMessageTimeout(ime, 0x283 /* WM_IME_CONTROL */, 5 /* open? */, 0, 2, 50, out var on) != 0 && on != 0
            && Win32.SendMessageTimeout(ime, 0x283, 1 /* conversion mode */, 0, 2, 50, out var mode) != 0 && (mode & 1) != 0;
    }

    /// <summary>The user has moved on from a text box, so it now holds the final text.</summary>
    private void EndTyping(InputEvent input)
    {
        if (session is not { } done) return;
        session = null;
        using var box = done.Box;
        var where = $"in {(string.IsNullOrEmpty(box?.Name) || box.Name.Length > 60 ? "the text box" : $"'{box.Name}'")} of \"{Title(current)}\"";

        var after = done.Kind == Typing.Readable ? Settled(box!, done.Before) : null;
        if (done.Kind == Typing.Secret) Add(new AskStep($"Type the password or code {where}."));
        else if (after is null || input.Released) Add(new AskStep($"Type your text {where}. It could not be recorded."));
        else if (Script.Typed(done.Before, after) is { } typed)
        {
            var text = string.Concat(typed.Text.Where(c => c != '\uFFFC' && (!char.IsControl(c) || c is '\n' or '\t')));
            if (typed.ReplaceAll) Add(new PressStep(Shortcut.Parse("Ctrl+A"), 1));
            // Some boxes are named after their content, which will be different at the next run.
            var name = box!.Name is { Length: > 0 and <= 60 } n && !after.Contains(n, StringComparison.Ordinal) ? n : null;
            Add(text.Length == 0 ? new PressStep(Shortcut.Parse("Delete"), 1) : new TypeStep(text, name));
        }

        // Some pages move on to the password box by themselves.
        if (done.Kind != Typing.Secret && done.Front == input.Front)
        {
            using var now = probe.WithCursor();
            if (now is { Secret: true, TakesNoText: false }) Add(new AskStep($"Type the password or code in \"{Title(current)}\", if it is still empty."));
        }
    }

    /// <summary>
    /// The text once the app has caught up: browsers publish it a moment after the last key. Null if it never changed,
    /// so that the script asks for the text instead of silently leaving it out.
    /// </summary>
    private static string? Settled(UiProbe.Box box, string before)
    {
        var clock = Stopwatch.StartNew();
        var text = box.Content();
        while (clock.ElapsedMilliseconds < 180)
        {
            Thread.Sleep(40);
            var next = box.Content();
            if (next == text && next != before) return next;
            text = next;
        }
        return null;
    }

    // --- mouse ------------------------------------------------------------

    private void OnClick(InputEvent input)
    {
        var root = Win32.GetAncestor(Win32.WindowFromPoint(new() { X = input.X, Y = input.Y }), 2 /* GA_ROOT */);
        var previous = press;
        press = (input, true);
        if (IsOwn(root)) { EndTyping(input); return; }
        if (IsLauncher(root)) { EndTyping(input); Launching(); return; }
        var window = Owner(root);
        if (window == 0)
        {
            // While typing, this is most likely the word list of an input method.
            if (session is null) Unknown(root);
            return;
        }
        EndTyping(input);
        Enter(window);
        press = (input, false);

        if (!input.Right && previous is { Ignored: false, Input: { Right: false } first } && steps.Count > 0 && steps[^1] is ClickStep { Button: not "right" } last
            && input.Time - first.Time <= Win32.GetDoubleClickTime() && Math.Abs(input.X - first.X) <= 4 && Math.Abs(input.Y - first.Y) <= 4)
        {
            steps[^1] = last with { Button = "double" };
            return;
        }

        if (!Win32.GetWindowRect(window, out var rect)) return;
        var item = probe.At(input.X, input.Y, rect.Left, rect.Top);
        if (input.Released) item = null; // The app may have changed already.
        var button = input.Right ? "right" : "left";
        Add(item is not null
            ? new ClickStep(button, item.Name, (item.X, item.Y), null)
            : new ClickStep(button, null, (input.X - rect.Left, input.Y - rect.Top), (rect.Right - rect.Left, rect.Bottom - rect.Top)));
    }

    private void OnButtonUp(InputEvent input)
    {
        if (press is not { Ignored: false, Input: var down } || down.Right != input.Right) return;
        if (Math.Abs(input.X - down.X) <= 10 && Math.Abs(input.Y - down.Y) <= 10) return;
        if (steps.Count > 0 && steps[^1] is ClickStep) steps[^1] = new Note("You dragged something here. Dragging is not recorded.");
        press = (down, true);
    }

    private void OnWheel(InputEvent input)
    {
        var root = Win32.GetAncestor(Win32.WindowFromPoint(new() { X = input.X, Y = input.Y }), 2);
        if (input.Wheel == 0 || IsOwn(root) || IsLauncher(root) || Owner(root) is not (var window and not 0)) return;
        EndTyping(input);
        Enter(window);
        if (!Win32.GetWindowRect(window, out var rect)) return;
        var again = steps.Count > 0 && steps[^1] is ScrollStep last && last.Down == input.Wheel < 0;
        // Touchpads send many small steps.
        wheel = (again ? wheel : 0) + Math.Abs(input.Wheel);
        var step = new ScrollStep(input.Wheel < 0, Math.Clamp((wheel + 60) / 120, 1, 999), input.X - rect.Left, input.Y - rect.Top);
        if (again) steps[^1] = step;
        else Add(step);
    }

    // --- windows ----------------------------------------------------------

    private void Launching()
    {
        // Win+S and the like only opened the search box; the open line replaces them.
        if (!launching && steps.Count > 0 && steps[^1] is PressStep { Keys.Keys: [0x5B, ..] }) steps.RemoveAt(steps.Count - 1);
        launching = true;
        known = [.. Windows.List().Select(w => w.Handle)];
    }

    /// <summary>Adds a line when the user has moved to another window, and one before it if they have just opened its app.</summary>
    private void Enter(nint handle)
    {
        if (handle == current) return;
        var window = Windows.Describe(handle);
        if (launching && !known.Contains(handle))
            Add(apps.NameOf(window) is { } name ? new OpenStep(name) : new AskStep($"Open the window \"{window.Title}\"."));
        launching = false;
        current = handle;
        Add(new WindowStep(window.Title, window.Process == "unknown" ? null : window.Process));
    }

    /// <summary>The window that a script can name for this one: itself, or the one that a menu or dialog belongs to. 0 if none.</summary>
    private nint Owner(nint handle)
    {
        if (handle == 0) return 0;
        var root = Win32.GetAncestor(handle, 2);
        var owner = Win32.GetAncestor(handle, 3 /* GA_ROOTOWNER */);
        if (Windows.IsSwitchable(owner)) return owner;
        if (Windows.IsSwitchable(root)) return root;
        Win32.GetWindowThreadProcessId(root, out var process);
        Win32.GetWindowThreadProcessId(current, out var expected);
        return current != 0 && process == expected ? current : 0;
    }

    private bool IsOwn(nint handle) => handle != 0 && Win32.GetAncestor(handle, 3) == own;

    private static bool IsLauncher(nint handle)
    {
        if (handle == 0) return false;
        var root = Win32.GetAncestor(handle, 2);
        return LauncherClasses.Contains(Windows.ClassName(root)) || LauncherProcesses.Contains(Windows.Describe(root).Process);
    }

    private void Unknown(nint handle)
    {
        var process = handle == 0 ? "unknown" : Windows.Describe(handle).Process;
        var note = new Note($"Something was done in a window that a script cannot name ({process}).");
        if (steps.Count == 0 || steps[^1] != note) Add(note);
    }

    private static string Title(nint handle) => Windows.Describe(handle).Title;

    private void Add(Step step) => steps.Add(step);

    public void Dispose()
    {
        session?.Box?.Dispose();
        probe.Dispose();
    }
}
