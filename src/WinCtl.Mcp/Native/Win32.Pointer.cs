using System.Runtime.InteropServices;

namespace WinCtl.Mcp.Native;

/// <summary>What the AI's own pointer needs from Windows.</summary>
internal static unsafe partial class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Size { public int Width; public int Height; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Blend { public byte Operation; public byte Flags; public byte Alpha; public byte Format; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapHeader { public uint Size; public int Width; public int Height; public ushort Planes; public ushort Bits; public uint Compression, ImageSize; public int PerMeterX, PerMeterY; public uint Used, Important; }

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCursorPos(out Point point);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetCursorPos(int x, int y);
    [LibraryImport("user32")]
    internal static partial uint GetDpiForWindow(nint window);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateWindowEx(uint exStyle, string type, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint param);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyWindow(nint window);
    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UpdateLayeredWindow(nint window, nint screen, Point* position, Size* size, nint source, Point* from, uint key, Blend* blend, uint flags);
    [LibraryImport("user32", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PeekMessage(Message* message, nint window, uint min, uint max, uint remove);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    internal static partial nint DispatchMessage(Message* message);
    [LibraryImport("gdi32")]
    internal static partial nint CreateDIBSection(nint dc, BitmapHeader* header, uint usage, out nint pixels, nint section, uint offset);
    [LibraryImport("dwmapi")]
    internal static partial int DwmFlush();
}
