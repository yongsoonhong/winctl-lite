using System.Runtime.InteropServices;

namespace WinCtl.Mcp.Native;

internal static unsafe partial class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardInput { public ushort Vk; public ushort Scan; public uint Flags; public uint Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput { public int X; public int Y; public uint Data; public uint Flags; public uint Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X; public int Y; }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input { public uint Type; public InputUnion Data; }

    internal const uint InputMouse = 0, InputKeyboard = 1;
    internal const uint KeyExtended = 1, KeyUp = 2, KeyUnicode = 4;

    [LibraryImport("user32", SetLastError = true)]
    internal static partial uint SendInput(uint count, Input* inputs, int size);
    [LibraryImport("user32")]
    internal static partial int GetSystemMetrics(int index);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetProcessDpiAwarenessContext(nint context);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetWindowRect(nint window, out Rect rect);
    [LibraryImport("user32")]
    internal static partial nint WindowFromPoint(Point point);
    [LibraryImport("user32", EntryPoint = "MapVirtualKeyW")]
    internal static partial uint MapVirtualKey(uint code, uint mapType);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint param);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsIconic(nint window);
    [LibraryImport("user32", EntryPoint = "GetWindowTextW")]
    internal static partial int GetWindowText(nint window, char* text, int max);
    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")]
    internal static partial nint GetWindowLongPtr(nint window, int index);
    [LibraryImport("user32")]
    internal static partial nint GetWindow(nint window, uint command);
    [LibraryImport("user32")]
    internal static partial nint GetAncestor(nint window, uint flags);
    [LibraryImport("user32")]
    internal static partial nint GetLastActivePopup(nint window);
    [LibraryImport("user32")]
    internal static partial nint GetForegroundWindow();
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindowAsync(nint window, int command);
    [LibraryImport("user32")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindow(nint window);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowEnabled(nint window);
    [LibraryImport("user32", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);
    [LibraryImport("dwmapi")]
    internal static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    internal const uint ProcessQueryLimitedInformation = 0x1000, TokenQuery = 8;
    internal const int ErrorAccessDenied = 5;

    [LibraryImport("kernel32", SetLastError = true)]
    internal static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);
    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);
    [LibraryImport("advapi32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenProcessToken(nint process, uint access, out nint token);
    [LibraryImport("advapi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetTokenInformation(nint token, int kind, void* value, int size, out int needed);
    [LibraryImport("advapi32")]
    internal static partial byte* GetSidSubAuthorityCount(nint sid);
    [LibraryImport("advapi32")]
    internal static partial uint* GetSidSubAuthority(nint sid, uint index);
    [LibraryImport("kernel32")]
    internal static partial nint GetCurrentProcess();

    [LibraryImport("kernel32")]
    internal static partial ushort GetUserDefaultUILanguage();
    [LibraryImport("kernel32")]
    internal static partial int LCIDToLocaleName(uint locale, char* name, int size, uint flags);

    [LibraryImport("shell32")]
    internal static partial int SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid iid, out IShellItem item);
}
