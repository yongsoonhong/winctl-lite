using System.Diagnostics;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;
using WinCtl.Mcp.Tools;

namespace WinCtl.Mcp.Native;

/// <summary>
/// Works controls without the mouse: Windows has only one pointer, so instead of moving it, this asks the app itself to press the
/// button, the way a screen reader does. The window can stay in the background. Not every control offers this.
/// </summary>
internal static unsafe class OwnPointer
{
    private const int CurrentPattern = 16, CurrentWindow = 36, CachedValue = 12, CachedBox = 75; // IUIAutomationElement
    private const int Invoke = 10000, ScrollPart = 10004, ExpandCollapse = 10005, SelectionItem = 10010, Toggle = 10015, Legacy = 10018;
    private const int CanScroll = 30034;
    private const int Action = 3; // Invoke, Toggle, Expand and Select all come first in their method tables.
    private const int NotSupported = unchecked((int)0x80040204), InvalidOperation = unchecked((int)0x80131509), NotImplemented = unchecked((int)0x80004001);

    /// <summary>Done says what happened. If it is null, nothing happened and only the real mouse can do it, for the reason in Why.</summary>
    internal readonly record struct Result(string? Done, string Why = "");

    private sealed record Control(nint Element, ScreenItem Item);

    /// <summary>The window as it is, without bringing it to the front. A minimized one is restored behind the others.</summary>
    public static WindowInfo Reveal(WindowInfo window)
    {
        if (!window.Minimized) return window;
        Win32.ShowWindowAsync(window.Handle, 4 /* SW_SHOWNOACTIVATE */);
        for (var clock = Stopwatch.StartNew(); Win32.IsIconic(window.Handle) && clock.ElapsedMilliseconds < 1000;) Thread.Sleep(10);
        return window with { Minimized = false };
    }

    public static Result Click(WindowInfo window, string? name, int? x, int? y, string button)
    {
        if (button == "right") return new(null, "A right click needs the real mouse");
        var controls = new List<Control>();
        try
        {
            if (Pick(window, name, x, y, controls) is not { } hit) return new(null, "No labelled control has its center at this position");
            var item = hit.Item;
            if (ChatApps.IsChat(window.Process, window.Title) && (ChatApps.IsSend(item.Name) || ChatApps.IsSend(item.AutomationId))) throw Messages.Refused(window);

            if (item.Kind == "text box") return new(null, "Putting the cursor in a text box brings the window to the front. To write in it without that, use fill_text");
            if (item.Kind is "button" or "radio button" && button == "left" && ClassicButton(hit.Element) is var handle and not 0)
            {
                Show(window, hit.Element);
                if (!Win32.PostMessage(handle, 0xF5 /* BM_CLICK */, 0, 0)) return new(null, "Windows did not pass the click on");
                Thread.Sleep(50);
                return Done("Clicked", item, window);
            }

            var (pattern, method, verb) = Choose(window, hit, button == "double");
            if (pattern == 0)
                return new(null, $"The app does not let other programs {(button == "double" ? "open" : "press")} this {item.Kind} directly");
            try
            {
                Show(window, hit.Element);
                switch (Ask(pattern, method))
                {
                    case null:
                        pattern = 0; // Still in use, so it must not be freed.
                        controls.Remove(hit);
                        return new($"{verb} {item} in {window.Process} \"{window.Title}\" without the mouse. The app is still busy with it, which is normal when it opens a dialog. Look at the window before doing anything else, and do not click again.");
                    case NotSupported or InvalidOperation or NotImplemented:
                        return new(null, "The app refused to be operated directly");
                    case < 0 and var error:
                        throw new WinCtlException($"{window.Process} answered with an error (0x{error:X8}) when asked to press {item}. It may or may not have reacted, so look at the window before trying again.");
                }
                return verb != "Selected" || IsSelected(pattern) ? Done(verb, item, window) : new(null, "The app did not select it when asked directly");
            }
            finally { ScreenReader.Free(pattern); }
        }
        finally { foreach (var control in controls) ScreenReader.Free(control.Element); }
    }

    private static bool IsSelected(nint pattern)
    {
        var selected = 1; // Apps that do not tell get the benefit of the doubt.
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 300; Thread.Sleep(20))
            if (ScreenReader.Get(pattern, 6 /* CurrentIsSelected */, &selected) < 0 || selected != 0) return true;
        return false;
    }

    private static Result Done(string verb, ScreenItem item, WindowInfo window) =>
        new($"{verb} {item with { On = null }} in {window.Process} \"{window.Title}\" without the mouse, and without bringing the window to the front. If a check shows that nothing changed, the app needs real_mouse.");

    /// <summary>
    /// The window of a classic Windows button, or 0. These get a message instead, which does not wait for the app: if the button opens
    /// a dialog, a waiting call would keep that dialog from being read until somebody closes it.
    /// </summary>
    private static nint ClassicButton(nint element)
    {
        nint handle = 0;
        return ScreenReader.Get(element, CurrentWindow, &handle) >= 0 && handle != 0
            && Windows.ClassName(handle).Contains("BUTTON", StringComparison.OrdinalIgnoreCase) ? handle : 0;
    }

    /// <summary>The control with this label, or whose center is at this position. Null when there is none at the position.</summary>
    private static Control? Pick(WindowInfo window, string? name, int? x, int? y, List<Control> controls)
    {
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(100))
        {
            foreach (var control in controls) ScreenReader.Free(control.Element);
            controls.Clear();
            var (left, top) = Windows.Origin(window);
            // A window that waits for its dialog takes no clicks from people either.
            var windows = Windows.WithPopups(window).Where(Win32.IsWindowEnabled).ToList();
            ScreenReader.Visit(windows, [], element =>
            {
                // An open menu can be listed twice: as a window of its own, and inside the window that it belongs to.
                if (ScreenReader.Describe(element, left, top) is not { } item || controls.Exists(c => c.Item == item)) return false;
                controls.Add(new(element, item));
                return true;
            });

            List<ScreenItem> items = [.. controls.Select(c => c.Item)];
            var hits = name is not null ? ScreenItem.Find(items, name)
                : [.. items.Where(i => i.Kind != "text" && Math.Abs(i.X - x!.Value) <= 1 && Math.Abs(i.Y - y!.Value) <= 1)];
            if (hits.Count == 1) return controls.Find(c => c.Item == hits[0]);
            if (name is null) return null;
            if (hits.Count > 1) throw new WinCtlException($"'{name}' matches {hits.Count} controls. Nothing was done. Use x and y:\n{string.Join('\n', hits.Take(20))}");
            if (clock.ElapsedMilliseconds > 1500)
                throw new WinCtlException($"Nothing in \"{window.Title}\" is labelled '{name}'. Nothing was done. Some apps do not publish their labels. This is what it shows:\n{DesktopTools.Show(items, 60)}");
        }
    }

    /// <summary>What a click means for this kind of control, among the things that the app offers. The pattern has to be freed.</summary>
    private static (nint Pattern, int Method, string Verb) Choose(WindowInfo window, Control control, bool twice)
    {
        var element = control.Element;
        // One click on a file selects it, and two open it.
        var selectable = control.Item.Kind is "list item" or "tree item" or "row";
        if (twice) return selectable && Pattern(element, Invoke) is var open and not 0 ? (open, Action, "Opened") : default;
        if (control.Item.Kind is "text" or "slider") return default;

        int[] order = control.Item.Kind switch
        {
            "checkbox" => [Toggle, Invoke],
            "combo box" => [ExpandCollapse],
            "menu item" => [ExpandCollapse, Invoke, Toggle],
            "radio button" or "tab" => [SelectionItem, Invoke],
            _ when selectable => [SelectionItem, Invoke],
            _ => [Invoke, Toggle, ExpandCollapse, SelectionItem],
        };
        foreach (var id in order)
        {
            var pattern = Pattern(element, id);
            if (pattern == 0) continue;
            if (id != ExpandCollapse) return (pattern, Action, id == SelectionItem ? "Selected" : "Clicked");
            int state;
            if (ScreenReader.Get(pattern, 5 /* CurrentExpandCollapseState */, &state) >= 0 && state != 3 /* nothing to expand */)
                return state == 1 ? (pattern, 4 /* Collapse */, "Closed") : (pattern, Action, "Opened");
            ScreenReader.Free(pattern);
        }
        // Web pages offer this also for things that only a script makes clickable. For old Windows controls it would move the real mouse.
        return !selectable && IsBrowser(window) && Pattern(element, Legacy) is var web and not 0 ? (web, 4 /* DoDefaultAction */, "Clicked") : default;
    }

    private static bool IsBrowser(WindowInfo window) =>
        Windows.ClassName(window.Handle) is var type && (type.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || type.StartsWith("Mozilla", StringComparison.Ordinal));

    /// <summary>Scrolls the innermost part around a position, measured from the window's corner.</summary>
    public static Result Scroll(WindowInfo window, string? name, int? x, int? y, string direction, int steps)
    {
        var controls = new List<Control>();
        var label = x is null ? "the middle" : $"{x},{y}";
        try
        {
            if (name is not null)
            {
                var item = Pick(window, name, null, null, controls)!.Item;
                (x, y, label) = (item.X, item.Y, item.ToString());
            }
        }
        finally { foreach (var control in controls) ScreenReader.Free(control.Element); }
        if (x is null) (x, y) = Windows.Middle(window);

        var (left, top) = Windows.Origin(window);
        var (atX, atY) = (left + x.Value, top + y!.Value);
        var sideways = direction is "left" or "right";
        nint part = 0;
        var smallest = long.MaxValue;
        try
        {
            ScreenReader.Visit(Windows.WithPopups(window).Where(Win32.IsWindowEnabled).ToList(), [CanScroll], element =>
            {
                Win32.Rect box;
                if (!CachedFlag(element, CanScroll) || ScreenReader.Get(element, CachedBox, &box) < 0) return false;
                if (atX < box.Left || atX >= box.Right || atY < box.Top || atY >= box.Bottom) return false;
                var size = (long)(box.Right - box.Left) * (box.Bottom - box.Top);
                if (size > smallest) return false;
                var pattern = Pattern(element, ScrollPart);
                int able = 0;
                if (pattern == 0) return false;
                if (ScreenReader.Get(pattern, sideways ? 9 : 10 /* CurrentHorizontallyScrollable, CurrentVerticallyScrollable */, &able) < 0 || able == 0)
                {
                    ScreenReader.Free(pattern);
                    return false;
                }
                ScreenReader.Free(part);
                (part, smallest) = (pattern, size);
                return false;
            });
            if (part == 0) return new(null, "The app does not let other programs scroll this part directly");

            ShowAt(window, atX, atY);
            var forward = direction is "down" or "right";
            var before = Percent(part, sideways);
            if (before >= 0 && (forward ? before >= 99.99 : before <= 0.01)) return new($"Did not scroll: {label} in {window.Process} \"{window.Title}\" is already at its end in this direction.");
            var lines = steps * 3; // A step of the wheel is three lines.
            double view;
            if (IsBrowser(window) && before >= 0 && ScreenReader.Get(part, sideways ? 7 : 8 /* the visible share, in percent */, &view) >= 0 && view is > 0 and < 100)
            {
                // A line is only a few pixels in a browser, so go by its height: about eight steps of a wheel turn a whole page.
                var goal = Math.Clamp(before + (forward ? 1 : -1) * steps * view / 8 / (100 - view) * 100, 0, 100);
                _ = ((delegate* unmanaged<nint, double, double, int>)ScreenReader.Method(part, 4 /* SetScrollPercent */))(part, sideways ? goal : -1, sideways ? -1 : goal);
                lines = 0;
            }
            var amount = forward ? 4 : 1; // SmallIncrement, SmallDecrement: one line.
            for (var i = 0; i < lines; i++)
                if (((delegate* unmanaged<nint, int, int, int>)ScreenReader.Method(part, Action))(part, sideways ? amount : 2, sideways ? 2 : amount) < 0) break;
            // Browsers tell the new place late, and many apps glide there: wait until it has changed and then stays.
            double after = before, last;
            var clock = Stopwatch.StartNew();
            do
            {
                last = after;
                Thread.Sleep(100);
                after = Percent(part, sideways);
            } while ((after == before || after != last) && clock.ElapsedMilliseconds < 1000);
            if (after == before) return new(null, "The app did not react to being scrolled directly");
            return new($"Scrolled {steps} {(steps == 1 ? "step" : "steps")} {direction} at {label} in {window.Process} \"{window.Title}\" without the mouse. It is now at {after:0}%.");
        }
        finally { ScreenReader.Free(part); }
    }

    private static double Percent(nint part, bool sideways)
    {
        double percent;
        return ScreenReader.Get(part, sideways ? 5 : 6, &percent) >= 0 ? percent : -1;
    }

    private static bool CachedFlag(nint element, int property)
    {
        var value = stackalloc long[3]; // VARIANT
        value[0] = value[1] = value[2] = 0;
        if (((delegate* unmanaged<nint, int, long*, int>)ScreenReader.Method(element, CachedValue))(element, property, value) < 0) return false;
        if ((ushort)value[0] == 13) ScreenReader.Free((nint)value[1]);
        return (ushort)value[0] == 11 && (short)value[1] != 0;
    }

    /// <summary>Shows the AI's pointer in the middle of a control.</summary>
    internal static void Show(WindowInfo window, nint element)
    {
        Win32.Rect box;
        if (ScreenReader.Get(element, CachedBox, &box) >= 0 && box.Right > box.Left && box.Bottom > box.Top) ShowAt(window, (box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
    }

    private static void ShowAt(WindowInfo window, int x, int y) => GhostPointer.Show(window, x, y);

    internal static nint Pattern(nint element, int id)
    {
        nint pattern = 0;
        return ((delegate* unmanaged<nint, int, nint*, int>)ScreenReader.Method(element, CurrentPattern))(element, id, &pattern) >= 0 ? pattern : 0;
    }

    /// <summary>Calls a method without arguments. Null when the app has not answered in time, because it may be showing a dialog.</summary>
    private static int? Ask(nint pattern, int method) => Within(() => ((delegate* unmanaged<nint, int>)ScreenReader.Method(pattern, method))(pattern));

    internal static int? Within(Func<int> call)
    {
        var answer = Task.Factory.StartNew(call, TaskCreationOptions.LongRunning);
        return answer.Wait(3000) ? answer.Result : null;
    }
}
