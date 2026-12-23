namespace WinCtl.Mcp.Core;

public static class NameMatcher
{
    /// <summary>
    /// Returns the matches from the strongest tier that has any: tiers run through the names in order,
    /// first for equality, then for a prefix, then for a substring. More than one result means "ambiguous".
    /// </summary>
    public static IReadOnlyList<T> Find<T>(IReadOnlyList<T> items, string query, params Func<T, string>[] names)
    {
        query = query.Trim();
        if (query.Length == 0) return [];

        Func<string, bool>[] tests =
        [
            s => s.Equals(query, StringComparison.OrdinalIgnoreCase),
            s => s.StartsWith(query, StringComparison.OrdinalIgnoreCase),
            s => s.Contains(query, StringComparison.OrdinalIgnoreCase),
        ];

        foreach (var test in tests)
            foreach (var name in names)
            {
                var hits = items.Where(i => test(name(i))).ToList();
                if (hits.Count > 0) return hits;
            }
        return [];
    }
}
