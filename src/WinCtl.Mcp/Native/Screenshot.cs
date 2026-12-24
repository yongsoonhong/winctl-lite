using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>A picture of one window, only for the user to check a message before it is sent.</summary>
internal static unsafe class Screenshot
{
    private const int LongestSide = 1600;
    private static readonly Guid Png = new("557cf406-1a04-11d3-9a73-0000f81ef32e");

    /// <summary>Always the same file, so that no pile of private pictures builds up.</summary>
    public static string Location => Path.Combine(Path.GetTempPath(), "winctl-lite", "before-sending.png");

    /// <summary>Takes the window as it is on screen now. It has to be in front.</summary>
    public static byte[] Take(WindowInfo window)
    {
        GhostPointer.Hide();
        var area = Arranger.Visible(window);
        var scale = Math.Min(1.0, (double)LongestSide / Math.Max(area.Width, area.Height));
        int width = Math.Max(1, (int)(area.Width * scale)), height = Math.Max(1, (int)(area.Height * scale));

        Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
        File.Delete(Location);
        nint screen = Win32.GetDC(0), memory = 0, bitmap = 0, before = 0;
        try
        {
            memory = Win32.CreateCompatibleDC(screen);
            bitmap = Win32.CreateCompatibleBitmap(screen, width, height);
            before = Win32.SelectObject(memory, bitmap);
            Win32.SetStretchBltMode(memory, 4 /* HALFTONE: smooth, so that text stays readable */);
            var copied = Win32.StretchBlt(memory, 0, 0, width, height, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020 /* SRCCOPY */);
            Win32.SelectObject(memory, before);
            if (!copied) throw Failed();
            Save(bitmap, Location);
        }
        finally
        {
            if (bitmap != 0) Win32.DeleteObject(bitmap);
            if (memory != 0) Win32.DeleteDC(memory);
            _ = Win32.ReleaseDC(0, screen);
        }
        return File.Exists(Location) ? File.ReadAllBytes(Location) : throw Failed();
    }

    private static void Save(nint bitmap, string path)
    {
        var input = new Win32.GdiplusInput { Version = 1 };
        if (Win32.GdiplusStartup(out var token, &input, 0) != 0) throw Failed();
        try
        {
            if (Win32.GdipCreateBitmapFromHBITMAP(bitmap, 0, out var image) != 0) throw Failed();
            try { if (Win32.GdipSaveImageToFile(image, path, Png, 0) != 0) throw Failed(); }
            finally { _ = Win32.GdipDisposeImage(image); }
        }
        finally { Win32.GdiplusShutdown(token); }
    }

    private static WinCtlException Failed() => new("Windows did not allow a screenshot. The screen may be locked.");
}
