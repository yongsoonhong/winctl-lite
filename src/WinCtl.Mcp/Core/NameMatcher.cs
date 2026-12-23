using System.Text;

namespace WinCtl.Mcp.Core;

public static class NameMatcher
{
    /// <summary>
    /// Returns the matches from the strongest tier that has any: equal, equal without spaces and punctuation,
    /// same start, then same start of any word. Each tier tries the names in order.
    /// More than one result means "ambiguous". Text inside a word never matches: "word" is not "DragonSword".
    /// </summary>
    public static IReadOnlyList<T> Find<T>(IReadOnlyList<T> items, string query, params Func<T, string>[] names)
    {
        query = query.Trim();
        var words = Words(query);
        if (words.Length == 0) return [];
        var compact = words.Replace(" ", "");
        // Chinese, Japanese and similar text has no spaces, so any position can start a word.
        var anywhere = words[0] >= 0x2E80;

        Func<string, bool>[] tests =
        [
            s => s.Equals(query, StringComparison.OrdinalIgnoreCase),
            s => Words(s).Replace(" ", "") == compact,
            s => Words(s).StartsWith(words, StringComparison.Ordinal),
            s => (" " + Words(s)).Contains(anywhere ? words : " " + words, StringComparison.Ordinal),
        ];

        foreach (var test in tests)
            foreach (var name in names)
            {
                var hits = items.Where(i => test(name(i))).ToList();
                if (hits.Count > 0) return hits;
            }
        return [];
    }

    /// <summary>Lower-case words with single spaces. Apostrophes and symbols such as ™ vanish; + and # stay (Notepad++, C#).</summary>
    internal static string Words(string text)
    {
        var result = new StringBuilder(text.Length);
        var gap = false;
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c) || c is '+' or '#')
            {
                if (gap && result.Length > 0) result.Append(' ');
                gap = false;
                result.Append(char.ToLowerInvariant(c));
            }
            else if (c is not ('\'' or '’' or '™' or '®' or '©'))
            {
                gap = true;
            }
        }
        return result.ToString();
    }
}
