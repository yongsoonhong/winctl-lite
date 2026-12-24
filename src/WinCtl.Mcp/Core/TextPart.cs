namespace WinCtl.Mcp.Core;

/// <summary>Cuts long text into pieces that an AI can ask for one by one.</summary>
public static class TextPart
{
    /// <summary>At most this many characters, and never half of an emoji. Next is where the following piece starts, or null at the end.</summary>
    public static (string Text, int? Next) Cut(string text, int from, int max)
    {
        if (from > 0 && from < text.Length && char.IsLowSurrogate(text[from])) from--;
        if (from >= text.Length) return ("", null);
        var end = Math.Min(text.Length, from + max);
        if (end < text.Length && char.IsLowSurrogate(text[end])) end--;
        return (text[from..end], end < text.Length ? end : null);
    }
}
