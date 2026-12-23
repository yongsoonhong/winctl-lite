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
