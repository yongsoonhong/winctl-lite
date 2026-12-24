using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

internal static class Mouse
{
    /// <summary>Moves the pointer to a screen position and clicks, all in one SendInput call.</summary>
    public static unsafe void Click(int x, int y, bool right, int times)
    {
        // Absolute positions run from 0 to 65535 across all monitors together.
        int left = Win32.GetSystemMetrics(76), top = Win32.GetSystemMetrics(77);
        int width = Win32.GetSystemMetrics(78), height = Win32.GetSystemMetrics(79);
        const uint move = 0x0001 | 0x4000 | 0x8000; // move, across the virtual desktop, absolute

        // Windows swaps the buttons after injection for people who use the mouse left-handed.
        if (Win32.GetSystemMetrics(23) != 0) right = !right;
        var (down, up) = right ? (0x0008u, 0x0010u) : (0x0002u, 0x0004u);

        var inputs = new Win32.Input[1 + times * 2];
        inputs[0] = new() { Data = new() { Mouse = new() { X = Absolute(x - left, width), Y = Absolute(y - top, height), Flags = move } } };
        for (var i = 1; i < inputs.Length; i++)
            inputs[i] = new() { Data = new() { Mouse = new() { Flags = i % 2 == 1 ? down : up } } };

        uint sent;
        fixed (Win32.Input* p = inputs)
        {
            sent = Win32.SendInput((uint)inputs.Length, p, sizeof(Win32.Input));
            if (sent > 1 && sent < inputs.Length && sent % 2 == 0) Win32.SendInput(1, p + inputs.Length - 1, sizeof(Win32.Input));
        }
        if (sent != inputs.Length) throw new WinCtlException("Windows blocked the click. The screen may be locked.");
    }

    /// <summary>Moves the pointer to a screen position and turns the wheel there. Positive is up, or right when sideways.</summary>
    public static unsafe void Scroll(int x, int y, int notches, bool sideways = false)
    {
        int left = Win32.GetSystemMetrics(76), top = Win32.GetSystemMetrics(77);
        var move = new Win32.Input { Data = new() { Mouse = new() { X = Absolute(x - left, Win32.GetSystemMetrics(78)), Y = Absolute(y - top, Win32.GetSystemMetrics(79)), Flags = 0x0001 | 0x4000 | 0x8000 } } };
        if (Win32.SendInput(1, &move, sizeof(Win32.Input)) != 1) throw new WinCtlException("Windows blocked the scrolling. The screen may be locked.");
        // One notch at a time, like a real wheel: some apps ignore the size of a larger step.
        for (var i = 0; i < Math.Abs(notches); i++)
        {
            var turn = new Win32.Input { Data = new() { Mouse = new() { Data = unchecked((uint)(120 * Math.Sign(notches))), Flags = sideways ? 0x1000u : 0x0800u } } };
            Win32.SendInput(1, &turn, sizeof(Win32.Input));
            Thread.Sleep(15);
        }
    }

    /// <summary>Runs something that moves the pointer, and then puts it back, unless the user has moved it in the meantime.</summary>
    public static void AndBack(Action action)
    {
        var known = Win32.GetCursorPos(out var before);
        action();
        if (!known || !Win32.GetCursorPos(out var clicked)) return;
        Thread.Sleep(80); // The app may still ask where the pointer is.
        if (Win32.GetCursorPos(out var now) && now.X == clicked.X && now.Y == clicked.Y) Win32.SetCursorPos(before.X, before.Y);
    }

    private static int Absolute(int offset, int size) => (int)(((long)offset * 65536 + size - 1) / size);
}
