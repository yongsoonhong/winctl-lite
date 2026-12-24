using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>Looks at single controls through UI Automation: the one under the pointer and the one with the cursor.</summary>
internal sealed unsafe class UiProbe : IDisposable
{
    private const int FromPoint = 11, Focused = 12, ControlViewWalker = 14; // IUIAutomation
    private const int Parent = 9; // IUIAutomationTreeWalker
    private const int CachedIsPassword = 67; // IUIAutomationElement
    private const int MaxText = 20000;

    // Controls that take no text, so letters pressed there are commands, such as the digits in Calculator.
    private static readonly HashSet<int> TakesNoText =
        [50000, 50002, 50005, 50007, 50008, 50009, 50010, 50011, 50013, 50015, 50018, 50019, 50020, 50021, 50023, 50024, 50026, 50032];

    private static readonly string[] SecretWords = ["password", "passwd", "passcode", "passphrase", "pwd", "secret", "cvv", "cvc", "otp", "pin", "密码", "密碼", "口令", "验证码", "驗證碼"];

    private nint automation, cache, walker;

    public UiProbe()
    {
        automation = ScreenReader.CreateAutomation();
        cache = ScreenReader.CreateCache(automation, 30019 /* IsPassword */);
        nint found = 0;
        Marshal.ThrowExceptionForHR(ScreenReader.Get(automation, ControlViewWalker, &found));
        walker = found;
    }

    /// <summary>The labelled control at a screen position, in the way that a replay will look it up. Null when there is none.</summary>
    public ScreenItem? At(int x, int y, int originX, int originY)
    {
        nint element = 0;
        var point = new Win32.Point { X = x, Y = y };
        if (((delegate* unmanaged<nint, Win32.Point, nint, nint*, int>)ScreenReader.Method(automation, FromPoint))(automation, point, cache, &element) < 0) return null;
        ScreenItem? text = null;
        // The deepest element is often a text or picture inside the button that is meant.
        for (var depth = 0; depth < 6 && element != 0; depth++)
        {
            var item = ScreenReader.Describe(element, originX, originY);
            if (item is { Kind: "slider" } || (item is not null && !IsLabel(item.Name, item.AutomationId))) item = null;
            if (item is { Kind: not "text" }) { ScreenReader.Free(element); return item; }
            text ??= item;
            nint parent = 0;
            var ok = ((delegate* unmanaged<nint, nint, nint, nint*, int>)ScreenReader.Method(walker, Parent))(walker, element, cache, &parent) >= 0;
            ScreenReader.Free(element);
            element = ok ? parent : 0;
        }
        ScreenReader.Free(element);
        return text;
    }

    /// <summary>True when this text box, or something in it such as a line of its text, is what a click at the position reaches.</summary>
    public bool Reaches(ScreenItem box, int x, int y)
    {
        nint element = 0;
        var point = new Win32.Point { X = x, Y = y };
        if (((delegate* unmanaged<nint, Win32.Point, nint, nint*, int>)ScreenReader.Method(automation, FromPoint))(automation, point, cache, &element) < 0) return false;
        for (var depth = 0; depth < 12 && element != 0; depth++)
        {
            var there = ScreenReader.Describe(element, 0, 0);
            nint parent = 0;
            var found = there is { Kind: "text box" } && there.Name == box.Name && there.AutomationId == box.AutomationId;
            var ok = !found && ((delegate* unmanaged<nint, nint, nint, nint*, int>)ScreenReader.Method(walker, Parent))(walker, element, cache, &parent) >= 0;
            ScreenReader.Free(element);
            if (found) return true;
            element = ok ? parent : 0;
        }
        ScreenReader.Free(element);
        return false;
    }

    // Some frameworks use a number that changes on every start as the id of an unnamed control.
    private static bool IsLabel(string name, string id) => name != id || id.Any(char.IsLetter);

    /// <summary>The control that has the cursor, or null when Windows does not tell.</summary>
    public Box? WithCursor()
    {
        nint element = 0;
        if (((delegate* unmanaged<nint, nint, nint*, int>)ScreenReader.Method(automation, Focused))(automation, cache, &element) < 0 || element == 0) return null;
        int type = 0, password = 0;
        // If Windows cannot say whether it is a password box, treat it as one.
        var known = ScreenReader.Get(element, ScreenReader.CachedControlType, &type) >= 0
            && ScreenReader.Get(element, CachedIsPassword, &password) >= 0;
        var name = ScreenReader.Text(element, ScreenReader.CachedName);
        var id = ScreenReader.Text(element, ScreenReader.CachedAutomationId);
        return new Box(element, name, !known || password != 0 || SoundsSecret(name) || SoundsSecret(id), TakesNoText.Contains(type));
    }

    internal static bool SoundsSecret(string label)
    {
        var words = NameMatcher.Words(label);
        return Array.Exists(SecretWords, s => s[0] >= 0x2E80 || s.Length > 4 ? words.Contains(s, StringComparison.Ordinal) : (" " + words + " ").Contains(" " + s + " ", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        ScreenReader.Free(walker);
        ScreenReader.Free(cache);
        ScreenReader.Free(automation);
        walker = cache = automation = 0;
    }

    internal sealed class Box(nint element, string name, bool secret, bool takesNoText) : IDisposable
    {
        public string Name => name;
        public bool Secret => secret;
        public bool TakesNoText => takesNoText;

        /// <summary>The text in the box, or null when the app does not publish it. Never read for secret boxes.</summary>
        public string? Content()
        {
            if (secret || element == 0) return null;
            return TextBoxes.Content(element, isDocument: false, MaxText + 1) is { Length: <= MaxText } text ? text.ReplaceLineEndings("\n") : null;
        }

        public void Dispose()
        {
            ScreenReader.Free(element);
            element = 0;
        }
    }
}
