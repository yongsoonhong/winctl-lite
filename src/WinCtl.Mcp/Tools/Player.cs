using System.Diagnostics;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;

namespace WinCtl.Mcp.Tools;

/// <summary>Replays a script. Every action first checks that its window is in front and its control is there; if not, the replay stops.</summary>
internal static class Player
{
    private const int WindowPatienceMs = 10_000, ControlPatienceMs = 10_000, FocusPatienceMs = 2_000, GapMs = 150;

    public static string Replay(string name, string script, int fromLine, CancellationToken cancelled)
    {
        var all = Script.Parse(script);
        var steps = all.Where(s => s.Line >= fromLine).ToList();
        if (steps.Count == 0) throw new WinCtlException(all.Count == 0 ? $"The script '{name}' has no actions." : $"The script '{name}' has no action from line {fromLine} on.");

        WindowInfo? window = null;
        nint opened = 0;
        using var probe = new UiProbe();
        // Continuing in the middle: go back to the window that these lines belong to.
        if (steps[0] is not (OpenStep or WindowStep) && all.LastOrDefault(s => s.Line < fromLine && s is WindowStep) is WindowStep earlier)
            Do(earlier, () => window = Find(earlier, 0, cancelled));

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step is AskStep ask)
                return $"Paused at line {step.Line}. The user has to do this: {ask.Message}\n"
                    + (i == steps.Count - 1 ? "It is the last line of the script." : $"Ask them, wait for their answer, then call replay_script again with from_line {steps[i + 1].Line}.");
            Do(step, () =>
            {
                switch (step)
                {
                    case OpenStep open:
                        opened = DesktopTools.Open(open.App).Window?.Handle ?? 0;
                        window = null;
                        break;
                    case WindowStep next:
                        window = Find(next, opened, cancelled);
                        opened = 0;
                        break;
                    case WaitStep wait:
                        cancelled.WaitHandle.WaitOne(TimeSpan.FromSeconds(wait.Seconds));
                        break;
                    case ClickStep click: Click(click, InFront(window), cancelled); break;
                    case TypeStep type: Type(type, InFront(window), probe); break;
                    case PressStep press:
                        for (var n = 0; n < press.Times; n++)
                        {
                            InFront(window);
                            cancelled.ThrowIfCancellationRequested();
                            Keyboard.Press(press.Keys);
                            if (press.Times > 1) Thread.Sleep(20);
                        }
                        break;
                    case ScrollStep scroll:
                        var target = InFront(window);
                        var (left, top) = Windows.Origin(target);
                        RequireOwned(target, left + scroll.X, top + scroll.Y);
                        Mouse.Scroll(left + scroll.X, top + scroll.Y, scroll.Down ? -scroll.Notches : scroll.Notches);
                        break;
                }
            });
            Thread.Sleep(GapMs);
        }
        return $"Replayed '{name}', lines {steps[0].Line} to {steps[^1].Line}. This means that the input was sent; check the result with click and only a window."
            + (Windows.Foreground() is { } front ? $"\nIn front now: {front}" : "");

        void Do(Step step, Action action)
        {
            try
            {
                cancelled.ThrowIfCancellationRequested();
                action();
            }
            catch (OperationCanceledException) { throw new WinCtlException($"The replay was cancelled before or at line {step.Line}."); }
            catch (WinCtlException e)
            {
                throw new WinCtlException($"Stopped at line {step.Line}: {step}\n{e.Message}\nThe lines before it were done, and none after it. Do not start again from the top without asking the user; "
                    + $"once the problem is solved, continue with from_line {step.Line}.");
            }
        }
    }

    private static WindowInfo Find(WindowStep step, nint opened, CancellationToken cancelled)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            cancelled.ThrowIfCancellationRequested();
            var windows = Windows.List().Where(w => step.Process is null || w.Process.Equals(step.Process, StringComparison.OrdinalIgnoreCase)).ToList();
            var hits = windows.Where(w => w.Title.Equals(step.Title, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0) hits = [.. windows.Where(w => w.Title.Contains(step.Title, StringComparison.OrdinalIgnoreCase))];
            // The script has just opened this one itself, so after a while its title may differ.
            var candidates = hits.Count > 0 || clock.ElapsedMilliseconds < 3000 ? hits : windows;
            var ours = opened == 0 ? null : candidates.Find(w => w.Handle == opened);
            if ((ours ?? (hits.Count == 1 ? hits[0] : null)) is { } found)
            {
                Windows.RequireReach(found);
                Windows.Activate(found);
                return found;
            }
            if (hits.Count > 1) throw new WinCtlException($"{hits.Count} windows match, so it is not clear which one is meant:\n{Windows.Format(hits)}");
            if (clock.ElapsedMilliseconds > WindowPatienceMs)
                throw new WinCtlException($"There is no such window. If only its title is different, the user can shorten the title in the script to the part that stays the same. Open windows:\n{Windows.Format(Windows.List())}");
            Thread.Sleep(100);
        }
    }

    /// <summary>Never takes the front back: if the user clicks another window, the replay stops.</summary>
    private static WindowInfo InFront(WindowInfo? window)
    {
        if (window is null) throw new WinCtlException("After an open line, a window line has to say which window comes next.");
        var clock = Stopwatch.StartNew();
        while (!Windows.IsForeground(window))
        {
            if (!Win32.IsWindow(window.Handle)) throw new WinCtlException($"\"{window.Title}\" has been closed.");
            if (clock.ElapsedMilliseconds > FocusPatienceMs)
                throw new WinCtlException($"\"{window.Title}\" is no longer in front{(Windows.Foreground() is { } other ? $"; {other.Process} \"{other.Title}\" is" : "")}. The user may be using the PC.");
            Thread.Sleep(20);
        }
        return window;
    }

    private static void Click(ClickStep click, WindowInfo window, CancellationToken cancelled)
    {
        int x, y;
        if (click.Label is { } label)
        {
            var items = DesktopTools.Read(window, found => cancelled.IsCancellationRequested || ScreenItem.FindExact(found, label, click.At).Count > 0, ControlPatienceMs);
            cancelled.ThrowIfCancellationRequested();
            var hits = ScreenItem.FindExact(items, label, click.At);
            if (hits.Count == 0) throw new WinCtlException($"Nothing in \"{window.Title}\" is labelled exactly '{label}'. Nothing was clicked. This is what it shows:\n{DesktopTools.Show(items, 40)}");
            if (hits.Count > 1) throw new WinCtlException($"{hits.Count} controls have this label, and none is where it was recorded. Nothing was clicked:\n{string.Join('\n', hits.Take(20))}");
            (x, y) = (hits[0].X, hits[0].Y);
            InFront(window);
        }
        else
        {
            (x, y) = click.At!.Value;
            Win32.GetWindowRect(window.Handle, out var rect);
            var size = (Width: rect.Right - rect.Left, Height: rect.Bottom - rect.Top);
            if (click.Of is { } of && of != size)
                throw new WinCtlException($"This click has only a position, and the window is now {size.Width}x{size.Height}, so the position may be wrong. Nothing was clicked. The user can resize the window, or remove \"of {of.Width}x{of.Height}\" from the line.");
        }
        var (left, top) = Windows.Origin(window);
        RequireOwned(window, left + x, top + y);
        Mouse.Click(left + x, top + y, click.Button == "right", click.Button == "double" ? 2 : 1);
    }

    private static void RequireOwned(WindowInfo window, int x, int y)
    {
        if (!Windows.Owns(window, x, y)) throw new WinCtlException($"The position is outside \"{window.Title}\" or covered by another window.");
    }

    private static void Type(TypeStep type, WindowInfo window, UiProbe probe)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            using var box = probe.WithCursor();
            if (box is { Secret: true }) throw new WinCtlException("The cursor is in a password box. Nothing was typed.");
            if (type.Box is null || box?.Name.Equals(type.Box, StringComparison.OrdinalIgnoreCase) == true) break;
            if (clock.ElapsedMilliseconds > FocusPatienceMs)
                throw new WinCtlException($"The cursor is not in the box '{type.Box}'{(string.IsNullOrEmpty(box?.Name) ? "" : $" but in '{box.Name}'")}. Nothing was typed.");
            Thread.Sleep(50);
        }
        var typed = Keyboard.Type(type.Text, () => Windows.IsForeground(window));
        if (typed < type.Text.Length) throw new WinCtlException($"Stopped after {typed} of {type.Text.Length} characters, because \"{window.Title}\" was no longer in front.");
    }
}
