using System.Diagnostics;
using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>Reads what is written in text boxes and documents, including the part that is scrolled out of view.</summary>
internal static unsafe class TextBoxes
{
    private const int CurrentPattern = 16, CachedHasFocus = 58, CachedIsOffscreen = 70, CachedIsPassword = 67; // IUIAutomationElement
    private const int ValuePattern = 10002, CurrentValue = 4, TextPattern = 10014, DocumentRange = 7, RangeText = 12;
    private const int Edit = 50004, Document = 50030;
    private const int PieceLength = 10000, PreviewLength = 1000, MaxBoxes = 20;

    private sealed record Box(nint Element, bool IsDocument, string Name, string Id, bool HasCursor, bool Offscreen, bool Secret)
    {
        public string Label => $"{(IsDocument ? "document" : "text box")} {(Name.Length > 0 ? $"\"{(Name.Length <= 80 ? Name : Name[..79] + "…")}\"" : "(no label)")}{(HasCursor ? " (has the cursor)" : "")}";
    }

    public static string Read(WindowInfo window, string? name, int from)
    {
        var boxes = new List<Box>();
        try
        {
            // Browsers publish a page only after the first request, and until then show just their address bar.
            var browser = Windows.ClassName(window.Handle) is var type && (type.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || type.StartsWith("Mozilla", StringComparison.Ordinal));
            for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(100))
            {
                Release(boxes);
                Find(window, boxes);
                var ready = name is not null ? Matching(boxes, name).Count > 0
                    : browser ? boxes.Exists(b => b.IsDocument && Content(b.Element, true, 1) is { Length: > 0 })
                    : boxes.Count > 0;
                if (ready || clock.ElapsedMilliseconds > 1500) break;
            }

            var shown = name is null ? boxes.FindAll(b => !b.Offscreen) : [.. Matching(boxes, name)];
            if (shown.Count == 0)
                throw new WinCtlException(name is null
                    ? $"\"{window.Title}\" publishes no text boxes or documents. Call click with only this window for its labels and other text."
                    : $"No text box or document in \"{window.Title}\" is labelled '{name}'.{(boxes.Count == 0 ? "" : " There are:\n" + string.Join('\n', boxes.Take(MaxBoxes).Select(b => b.Label)))}");
            if (shown.Count == 1) return $"{window}\n{Show(shown[0], from, PieceLength)}";
            if (from > 0) throw new WinCtlException($"There are {shown.Count} boxes. Say with name which one to continue:\n{string.Join('\n', shown.Take(MaxBoxes).Select(b => b.Label))}");
            return $"{window}\n" + string.Join("\n\n", shown.Take(MaxBoxes).Select(b => Show(b, 0, PreviewLength)))
                + (shown.Count > MaxBoxes ? $"\n\n... and {shown.Count - MaxBoxes} more; read them by name" : "");
        }
        finally { Release(boxes); }
    }

    private static string Show(Box box, int from, int max)
    {
        if (box.Secret) return $"{box.Label}: a password box, so it was not read.";
        // One more than needed, to know whether something follows.
        if (Content(box.Element, box.IsDocument, from + max + 2) is not { } all) return $"{box.Label}: the app does not publish what is in it.";
        if (all.Length == 0) return $"{box.Label}: empty.";
        if (from >= all.Length) return $"{box.Label}: nothing from character {from} on; the text ends at {all.Length}.";
        var (text, next) = TextPart.Cut(all, from, max);
        return $"{box.Label}:\n{text.ReplaceLineEndings("\n")}" + (next is { } n ? $"\n... goes on; continue with {(box.Name.Length > 0 ? "name and " : "")}from {n}" : "");
    }

    private static IReadOnlyList<Box> Matching(List<Box> boxes, string name) => NameMatcher.Find(boxes, name, b => b.Name, b => b.Id);

    private static void Find(WindowInfo window, List<Box> boxes) =>
        ScreenReader.Visit(Windows.WithPopups(window), [30008 /* HasKeyboardFocus */, 30019 /* IsPassword */], element =>
        {
            int type, focus = 0, offscreen = 0, password = 0;
            if (ScreenReader.Get(element, ScreenReader.CachedControlType, &type) < 0 || type is not (Edit or Document)) return false;
            var name = ScreenReader.Text(element, ScreenReader.CachedName);
            var id = ScreenReader.Text(element, ScreenReader.CachedAutomationId);
            _ = ScreenReader.Get(element, CachedHasFocus, &focus);
            _ = ScreenReader.Get(element, CachedIsOffscreen, &offscreen);
            // If Windows cannot say whether it is a password box, treat it as one. A document may well be about passwords.
            var secret = ScreenReader.Get(element, CachedIsPassword, &password) < 0 || password != 0
                || (type == Edit && (UiProbe.SoundsSecret(name) || UiProbe.SoundsSecret(id)));
            boxes.Add(new(element, type == Document, name, id, focus != 0, offscreen != 0, secret));
            return true;
        });

    private static void Release(List<Box> boxes)
    {
        foreach (var box in boxes) ScreenReader.Free(box.Element);
        boxes.Clear();
    }

    /// <summary>
    /// The text in a control, or null when the app does not publish it. May stop after max characters.
    /// The caller has to rule out password boxes first.
    /// </summary>
    internal static string? Content(nint element, bool isDocument, int max) =>
        // The value of a web page is its address, not its text.
        isDocument ? InDocument(element, max) : Value(element) ?? InDocument(element, max);

    private static string? Value(nint element)
    {
        var value = Pattern(element, ValuePattern);
        if (value == 0) return null;
        try { nint text = 0; return ScreenReader.Get(value, CurrentValue, &text) >= 0 ? Take(text) : null; }
        finally { ScreenReader.Free(value); }
    }

    private static string? InDocument(nint element, int max)
    {
        var document = Pattern(element, TextPattern);
        if (document == 0) return null;
        nint range = 0, text = 0;
        try
        {
            return ScreenReader.Get(document, DocumentRange, &range) >= 0 && range != 0
                && ((delegate* unmanaged<nint, int, nint*, int>)ScreenReader.Method(range, RangeText))(range, max, &text) >= 0 ? Take(text) : null;
        }
        finally { ScreenReader.Free(range); ScreenReader.Free(document); }
    }

    private static nint Pattern(nint element, int id)
    {
        nint pattern = 0;
        return ((delegate* unmanaged<nint, int, nint*, int>)ScreenReader.Method(element, CurrentPattern))(element, id, &pattern) >= 0 ? pattern : 0;
    }

    private static string Take(nint text)
    {
        if (text == 0) return "";
        try { return Marshal.PtrToStringBSTR(text); }
        finally { Marshal.FreeBSTR(text); }
    }
}
