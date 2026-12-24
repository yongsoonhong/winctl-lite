using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>Text on the Windows clipboard.</summary>
internal static unsafe class Clipboard
{
    private const uint UnicodeText = 13, Moveable = 2;

    /// <summary>The text on it, or null when it is empty or holds something else, such as a picture.</summary>
    public static (string? Text, bool Other) Read()
    {
        Open();
        try
        {
            var handle = Win32.GetClipboardData(UnicodeText);
            if (handle == 0) return (null, Win32.CountClipboardFormats() > 0);
            var text = Win32.GlobalLock(handle);
            if (text == 0) return (null, true);
            try { return (Marshal.PtrToStringUni(text), false); }
            finally { Win32.GlobalUnlock(handle); }
        }
        finally { Win32.CloseClipboard(); }
    }

    /// <summary>
    /// Reading and emptying the clipboard can wait for the program that filled it. If that one hangs, Windows would keep the clipboard
    /// blocked for everybody, so this asks first whether it still answers.
    /// </summary>
    public static void RequireOwnerAnswers()
    {
        var owner = Win32.GetClipboardOwner();
        if (owner == 0 || Win32.SendMessageTimeout(owner, 0 /* WM_NULL */, 0, 0, 0, 1500, out _) != 0 || !Win32.IsWindow(owner)) return;
        throw new WinCtlException($"{Windows.Describe(owner).Process} was the last to copy something and does not respond, which blocks the clipboard. Nothing was pasted. Try again once it responds.");
    }

    /// <summary>Replaces what is on the clipboard; null empties it. The text stays out of the clipboard history and other devices.</summary>
    public static void Write(string? text)
    {
        Open();
        try
        {
            if (!Win32.EmptyClipboard()) throw new WinCtlException("Windows did not let the clipboard be changed.");
            if (text is null) return;
            Put(UnicodeText, text + '\0');
            Put(Win32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), "\0");
        }
        finally { Win32.CloseClipboard(); }
    }

    private static void Put(uint format, string data)
    {
        var handle = Win32.GlobalAlloc(Moveable, (nuint)data.Length * sizeof(char));
        var target = handle == 0 ? 0 : Win32.GlobalLock(handle);
        if (target == 0) throw new WinCtlException("There is not enough memory for the text.");
        data.CopyTo(new Span<char>((void*)target, data.Length));
        Win32.GlobalUnlock(handle);
        // Once Windows has taken it, the memory belongs to Windows.
        if (Win32.SetClipboardData(format, handle) != 0) return;
        Win32.GlobalFree(handle);
        throw new WinCtlException("Windows did not take the text on the clipboard.");
    }

    private static void Open()
    {
        // Another program may be using it at this moment.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (Win32.OpenClipboard(0)) return;
            Thread.Sleep(25);
        }
        throw new WinCtlException("Another program is keeping the clipboard busy.");
    }
}
