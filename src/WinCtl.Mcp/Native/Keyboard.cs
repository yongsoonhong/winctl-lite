using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

internal static class Keyboard
{
    // Keys on the extended part of the keyboard; without the flag they act as numpad keys.
    private static readonly HashSet<ushort> Extended =
        [0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E, 0x5B, 0x5D, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3];

    public static unsafe void Press(Shortcut shortcut)
    {
        var keys = shortcut.Keys;
        var inputs = new Win32.Input[keys.Count * 2];
        for (var i = 0; i < keys.Count; i++)
        {
            inputs[i] = Key(keys[i], up: false);
            inputs[^(i + 1)] = Key(keys[i], up: true);
        }

        // One SendInput call, so real typing cannot land in the middle of the shortcut.
        uint sent;
        fixed (Win32.Input* p = inputs)
        {
            sent = Win32.SendInput((uint)inputs.Length, p, sizeof(Win32.Input));
            if (sent == inputs.Length) return;
            // Partly sent: release everything so no modifier stays down.
            if (sent > 0) Win32.SendInput((uint)keys.Count, p + keys.Count, sizeof(Win32.Input));
        }
        throw new WinCtlException($"Windows blocked the input ({sent} of {inputs.Length} events were sent). The screen may be locked.");
    }

    /// <summary>Types text as characters, so it does not depend on the keyboard layout or an input method.</summary>
    /// <param name="mayContinue">Checked between chunks: typing stops when it turns false.</param>
    /// <returns>How many characters were typed.</returns>
    public static unsafe int Type(string text, Func<bool> mayContinue)
    {
        for (var start = 0; start < text.Length;)
        {
            if (!mayContinue()) return start;
            if (SlowBox() is var box and not 0)
            {
                var typed = TypeInto(box, text.AsSpan(start, Math.Min(40, text.Length - start)));
                if (typed == 0) return start;
                start += typed;
                continue;
            }
            var end = Math.Min(start + 40, text.Length);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1])) end--;

            var inputs = new List<Win32.Input>();
            foreach (var c in text.AsSpan(start, end - start))
            {
                ushort key = c switch { '\n' => 0x0D, '\t' => 0x09, _ => 0 };
                inputs.Add(key != 0 ? Key(key, up: false) : Character(c, up: false));
                inputs.Add(key != 0 ? Key(key, up: true) : Character(c, up: true));
            }

            uint sent;
            fixed (Win32.Input* p = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(inputs))
                sent = Win32.SendInput((uint)inputs.Count, p, sizeof(Win32.Input));
            if (sent != inputs.Count) return start + (int)sent / 2;
            start = end;
            Thread.Sleep(5); // Lets slower apps keep up.
        }
        return text.Length;
    }

    /// <summary>
    /// The text box of the Windows 11 Notepad if it has the cursor, or 0. It looks up a typed character only after newer ones have
    /// arrived, and then writes the newest one several times. Pauses only make that rarer.
    /// </summary>
    private static unsafe nint SlowBox()
    {
        var info = new Win32.GuiThreadInfo { Size = (uint)sizeof(Win32.GuiThreadInfo) };
        return Win32.GetGUIThreadInfo(Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _), ref info) && info.Focus != 0
            && Windows.ClassName(info.Focus).Contains("RichEditD2DPT", StringComparison.OrdinalIgnoreCase) ? info.Focus : 0;
    }

    /// <summary>Hands over each character with its own message, which returns once the box has taken it.</summary>
    /// <returns>How many characters were typed.</returns>
    private static int TypeInto(nint box, ReadOnlySpan<char> text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            // Enter as a real key press would sometimes get lost between the characters.
            var taken = text[i] == '\n'
                ? Send(box, 0x100 /* WM_KEYDOWN */, 0x0D, 0x1C0001) && Send(box, 0x101 /* WM_KEYUP */, 0x0D, unchecked((int)0xC01C0001))
                : Send(box, 0x102 /* WM_CHAR */, text[i], 1);
            if (!taken) return i;
        }
        return text.Length;
    }

    private static bool Send(nint box, uint message, nint wParam, nint lParam) =>
        Win32.SendMessageTimeout(box, message, wParam, lParam, 2 /* give up if it hangs */, 2000, out _) != 0;

    private static Win32.Input Character(char c, bool up) => new()
    {
        Type = Win32.InputKeyboard,
        Data = new() { Keyboard = new() { Scan = c, Flags = Win32.KeyUnicode | (up ? Win32.KeyUp : 0) } },
    };

    private static Win32.Input Key(ushort vk, bool up) => new()
    {
        Type = Win32.InputKeyboard,
        Data = new()
        {
            Keyboard = new()
            {
                Vk = vk,
                Scan = (ushort)Win32.MapVirtualKey(vk, 0),
                Flags = (up ? Win32.KeyUp : 0) | (Extended.Contains(vk) ? Win32.KeyExtended : 0),
            },
        },
    };
}
