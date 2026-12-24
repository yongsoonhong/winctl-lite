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
    [LibraryImport("user32", EntryPoint = "GetClassNameW")]
    internal static partial int GetClassName(nint window, char* name, int max);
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
    [LibraryImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")]
    internal static partial int DwmGetWindowRect(nint window, uint attribute, out Rect value, int size);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsZoomed(nint window);
    [LibraryImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32")]
    internal static partial nint MonitorFromWindow(nint window, uint fallback);

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardHook { public uint Vk; public uint Scan; public uint Flags; public uint Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseHook { public int X; public int Y; public uint Data; public uint Flags; public uint Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Message { public nint Window; public uint Id; public nint WParam; public nint LParam; public uint Time; public Point Point; public uint Private; }

    [LibraryImport("user32", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static partial nint SetWindowsHookEx(int kind, delegate* unmanaged[Stdcall]<int, nint, nint, nint> callback, nint module, uint thread);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32")]
    internal static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "GetMessageW")]
    internal static partial int GetMessage(Message* message, nint window, uint min, uint max);
    [LibraryImport("user32", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostThreadMessage(uint thread, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")]
    internal static partial short GetAsyncKeyState(int vk);
    [LibraryImport("user32")]
    internal static partial uint GetDoubleClickTime();
    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW")]
    internal static partial nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeoutMs, out nint result);
    [StructLayout(LayoutKind.Sequential)]
    internal struct GuiThreadInfo { public uint Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public Rect CaretArea; }
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [LibraryImport("imm32")]
    internal static partial nint ImmGetDefaultIMEWnd(nint window);
    [LibraryImport("kernel32")]
    internal static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint GetModuleHandle(string? name);
    [LibraryImport("kernel32")]
    internal static partial int GetApplicationUserModelId(nint process, ref uint length, char* id);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct DisplayTarget { public long Adapter; public uint Id; public uint Mode; public uint Technology; public uint Rotation; public uint Scaling; public ulong Refresh; public uint ScanLine; public int Available; public uint Status; }
    /// <summary>DISPLAYCONFIG_PATH_INFO: one possible link from the graphics card to a display.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    internal struct DisplayPath { [FieldOffset(0)] public long SourceAdapter; [FieldOffset(8)] public uint SourceId; [FieldOffset(20)] public DisplayTarget Target; [FieldOffset(68)] public uint Flags; }
    /// <summary>DISPLAYCONFIG_TARGET_DEVICE_NAME</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct DisplayName { public uint Type; public uint Size; public long Adapter; public uint Id; public uint Flags; public uint Technology; public uint Edid; public uint Connector; public fixed char Friendly[64]; public fixed char Device[128]; }

    /// <summary>DISPLAYCONFIG_SOURCE_DEVICE_NAME: the desktop area, such as \\.\DISPLAY1.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct ScreenName { public uint Type; public uint Size; public long Adapter; public uint Id; public fixed char Device[32]; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo { public uint Size; public Rect Monitor; public Rect Work; public uint Flags; public fixed char Device[32]; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct PhysicalMonitor { public nint Handle; public fixed char Description[128]; }

    [LibraryImport("user32", EntryPoint = "DisplayConfigGetDeviceInfo")]
    internal static partial int DisplayConfigGetScreenName(ScreenName* name);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> callback, nint param);
    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetMonitorInfo(nint monitor, MonitorInfo* info);
    [LibraryImport("dxva2")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [LibraryImport("dxva2")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, PhysicalMonitor* monitors);
    [LibraryImport("dxva2")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyPhysicalMonitors(uint count, PhysicalMonitor* monitors);
    [LibraryImport("dxva2")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetMonitorBrightness(nint monitor, out uint min, out uint now, out uint max);
    [LibraryImport("dxva2")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetMonitorBrightness(nint monitor, uint value);

    [LibraryImport("user32")]
    internal static partial int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [LibraryImport("user32")]
    internal static partial int QueryDisplayConfig(uint flags, ref uint pathCount, DisplayPath* paths, ref uint modeCount, byte* modes, uint* topology);
    [LibraryImport("user32")]
    internal static partial int SetDisplayConfig(uint pathCount, DisplayPath* paths, uint modeCount, byte* modes, uint flags);
    [LibraryImport("user32")]
    internal static partial int DisplayConfigGetDeviceInfo(DisplayName* name);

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

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenClipboard(nint owner);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseClipboard();
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EmptyClipboard();
    [LibraryImport("user32")]
    internal static partial int CountClipboardFormats();
    [LibraryImport("user32")]
    internal static partial nint GetClipboardData(uint format);
    [LibraryImport("user32")]
    internal static partial nint SetClipboardData(uint format, nint data);
    [LibraryImport("user32", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint RegisterClipboardFormat(string name);
    [LibraryImport("kernel32")]
    internal static partial nint GlobalAlloc(uint flags, nuint size);
    [LibraryImport("kernel32")]
    internal static partial nint GlobalFree(nint memory);
    [LibraryImport("kernel32")]
    internal static partial nint GlobalLock(nint memory);
    [LibraryImport("kernel32")]
    internal static partial int GlobalUnlock(nint memory);

    [LibraryImport("user32")]
    internal static partial nint GetDC(nint window);
    [LibraryImport("user32")]
    internal static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("gdi32")]
    internal static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")]
    internal static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32")]
    internal static partial nint CreateCompatibleBitmap(nint dc, int width, int height);
    [LibraryImport("gdi32")]
    internal static partial nint SelectObject(nint dc, nint item);
    [LibraryImport("gdi32")]
    internal static partial int DeleteObject(nint item);
    [LibraryImport("gdi32")]
    internal static partial int SetStretchBltMode(nint dc, int mode);
    [LibraryImport("gdi32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool StretchBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, int fromWidth, int fromHeight, uint operation);

    [StructLayout(LayoutKind.Sequential)]
    internal struct GdiplusInput { public uint Version; public nint DebugCallback; public int NoBackgroundThread; public int NoExternalCodecs; }
    [LibraryImport("gdiplus")]
    internal static partial int GdiplusStartup(out nint token, GdiplusInput* input, nint output);
    [LibraryImport("gdiplus")]
    internal static partial void GdiplusShutdown(nint token);
    [LibraryImport("gdiplus")]
    internal static partial int GdipCreateBitmapFromHBITMAP(nint bitmap, nint palette, out nint image);
    [LibraryImport("gdiplus", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int GdipSaveImageToFile(nint image, string path, in Guid encoder, nint parameters);
    [LibraryImport("gdiplus")]
    internal static partial int GdipDisposeImage(nint image);

    [LibraryImport("user32")]
    internal static partial uint GetClipboardSequenceNumber();
    [LibraryImport("user32")]
    internal static partial nint GetClipboardOwner();

    [LibraryImport("shell32")]
    internal static partial int SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid iid, out IShellItem item);
}
