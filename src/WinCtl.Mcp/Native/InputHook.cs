using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WinCtl.Mcp.Native;

internal enum InputKind { Key, ButtonDown, ButtonUp, Wheel, Stop }

internal sealed class InputEvent
{
    public InputKind Kind;
    public ushort Vk;
    public bool Ctrl, Alt, Shift, Win, Right;
    public int X, Y, Wheel;
    public uint Time;
    public nint Front;
    public readonly ManualResetEventSlim Done = new();
    /// <summary>The app already has the input, so what is on screen may no longer be what the user acted on.</summary>
    public volatile bool Released;
}

/// <summary>
/// Watches the keyboard and mouse while the user records a script, and only then. Each input is held back for a moment,
/// so that the recorder can see the screen as it was before the app reacts.
/// </summary>
internal static unsafe class InputHook
{
    private const int HoldMs = 250; // Windows drops a hook that takes about a second.
    private const ushort StopKey = 0x7B; // F12, with Ctrl and Shift
    public const string StopShortcut = "Ctrl+Shift+F12";

    private static BlockingCollection<InputEvent>? events;
    private static InputEvent? late;
    private static bool stopping;

    /// <summary>Reports input to the queue until disposed.</summary>
    public static IDisposable Start(BlockingCollection<InputEvent> queue)
    {
        events = queue;
        late = null;
        stopping = false;
        var ready = new TaskCompletionSource<uint>();
        var thread = new Thread(() =>
        {
            var module = Win32.GetModuleHandle(null);
            var keyboard = Win32.SetWindowsHookEx(13, &OnKey, module, 0);
            var mouse = Win32.SetWindowsHookEx(14, &OnMouse, module, 0);
            if (keyboard == 0 || mouse == 0) ready.SetException(new Core.WinCtlException("Windows did not allow recording. Security software may be blocking it."));
            else
            {
                ready.SetResult(Win32.GetCurrentThreadId());
                Win32.Message message;
                while (Win32.GetMessage(&message, 0, 0, 0) > 0) { }
            }
            if (keyboard != 0) Win32.UnhookWindowsHookEx(keyboard);
            if (mouse != 0) Win32.UnhookWindowsHookEx(mouse);
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        thread.Start();
        return new Running(ready.Task.GetAwaiter().GetResult(), thread);
    }

    private sealed class Running(uint threadId, Thread thread) : IDisposable
    {
        public void Dispose()
        {
            Win32.PostThreadMessage(threadId, 0x12 /* WM_QUIT */, 0, 0);
            thread.Join(2000);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnKey(int code, nint message, nint data)
    {
        if (code == 0)
        {
            var vk = (ushort)((Win32.KeyboardHook*)data)->Vk;
            var down = message is 0x100 or 0x104;
            var input = new InputEvent { Kind = InputKind.Key, Vk = vk, Time = ((Win32.KeyboardHook*)data)->Time, Ctrl = Down(0x11), Alt = Down(0x12), Shift = Down(0x10), Win = Down(0x5B) || Down(0x5C) };
            if (vk == StopKey && (stopping || (down && input.Ctrl && input.Shift && !input.Alt)))
            {
                // Kept from the apps, both down and up.
                if (!stopping) { stopping = true; input.Kind = InputKind.Stop; Send(input); }
                return 1;
            }
            var isModifier = vk is >= 0xA0 and <= 0xA5 or 0x10 or 0x11 or 0x12 or 0x5B or 0x5C;
            if (down && !isModifier && !stopping)
            {
                // AltGr arrives as Ctrl and right Alt, and types a character.
                if (Down(0xA5) && Down(0xA2) && !input.Win) input.Ctrl = input.Alt = false;
                Send(input);
            }
        }
        return Win32.CallNextHookEx(0, code, message, data);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnMouse(int code, nint message, nint data)
    {
        if (code == 0 && !stopping && message is 0x201 or 0x202 or 0x204 or 0x205 or 0x20A)
        {
            var mouse = (Win32.MouseHook*)data;
            Send(new()
            {
                Kind = message == 0x20A ? InputKind.Wheel : message is 0x201 or 0x204 ? InputKind.ButtonDown : InputKind.ButtonUp,
                Right = message is 0x204 or 0x205,
                X = mouse->X, Y = mouse->Y, Wheel = (short)(mouse->Data >> 16), Time = mouse->Time,
            });
        }
        return Win32.CallNextHookEx(0, code, message, data);
    }

    private static bool Down(int vk) => Win32.GetAsyncKeyState(vk) < 0;

    private static void Send(InputEvent input)
    {
        input.Front = Win32.GetForegroundWindow();
        events!.Add(input);
        // Still busy with an input that took too long: do not make the user wait again.
        var wait = input.Kind is InputKind.Key or InputKind.ButtonDown && (late is null || late.Done.IsSet);
        if (wait && input.Done.Wait(HoldMs)) return;
        input.Released = true;
        if (wait) late = input;
    }
}
