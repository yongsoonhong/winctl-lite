namespace WinCtl.Mcp.Core;

/// <summary>A named thing on screen, such as a button. On is for switches and checkboxes. The position is its center, measured from the window's top-left corner.</summary>
public sealed record ScreenItem(string Kind, string Name, string AutomationId, int X, int Y, bool? On = null, int Height = 0)
{
    public override string ToString() => $"{Kind} \"{(Name.Length <= 80 ? Name : Name[..79] + "…")}\"{(On is { } on ? on ? " (on)" : " (off)" : "")} at {X},{Y}";

    /// <summary>
    /// For replays: only the exact label counts, because a similar one may be a different button. If several have it,
    /// the one that is still where it was recorded.
    /// </summary>
    public static IReadOnlyList<ScreenItem> FindExact(IReadOnlyList<ScreenItem> items, string label, (int X, int Y)? near)
    {
        List<ScreenItem> hits = [.. items.Where(i => i.Name.Equals(label, StringComparison.OrdinalIgnoreCase))];
        if (hits.Exists(i => i.Kind != "text")) hits.RemoveAll(i => i.Kind == "text");
        if (hits.Count < 2 || near is not { } at) return hits;
        List<ScreenItem> close = [.. hits.Where(i => Math.Abs(i.X - at.X) <= 12 && Math.Abs(i.Y - at.Y) <= 12)];
        return close.Count == 1 ? close : hits;
    }

    /// <summary>Finds items by label, then by automation id. Plain text counts only when no control matches.</summary>
    public static IReadOnlyList<ScreenItem> Find(IReadOnlyList<ScreenItem> items, string name)
    {
        var hits = NameMatcher.Find([.. items.Where(i => i.Kind != "text")], name, i => i.Name, i => i.AutomationId);
        return hits.Count > 0 ? hits : NameMatcher.Find(items, name, i => i.Name);
    }
}
