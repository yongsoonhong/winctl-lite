namespace WinCtl.Mcp.Core;

/// <summary>A named thing on screen, such as a button. The position is its center, measured from the window's top-left corner.</summary>
public sealed record ScreenItem(string Kind, string Name, string AutomationId, int X, int Y)
{
    public override string ToString() => $"{Kind} \"{(Name.Length <= 80 ? Name : Name[..79] + "…")}\" at {X},{Y}";

    /// <summary>Finds items by label, then by automation id. Plain text counts only when no control matches.</summary>
    public static IReadOnlyList<ScreenItem> Find(IReadOnlyList<ScreenItem> items, string name)
    {
        var hits = NameMatcher.Find([.. items.Where(i => i.Kind != "text")], name, i => i.Name, i => i.AutomationId);
        return hits.Count > 0 ? hits : NameMatcher.Find(items, name, i => i.Name);
    }
}
