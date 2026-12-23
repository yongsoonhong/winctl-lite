namespace WinCtl.Mcp.Core;

/// <summary>A parsed shortcut: virtual-key codes in the order they are pressed.</summary>
public sealed record Shortcut(IReadOnlyList<ushort> Keys, string Display)
{
    private static readonly Dictionary<string, (ushort Vk, string Name)> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = (0x11, "Ctrl"), ["control"] = (0x11, "Ctrl"),
        ["shift"] = (0x10, "Shift"),
        ["alt"] = (0x12, "Alt"),
        ["win"] = (0x5B, "Win"), ["windows"] = (0x5B, "Win"), ["super"] = (0x5B, "Win"), ["meta"] = (0x5B, "Win"),
    };

    private static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["space"] = 0x20, ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09,
        ["esc"] = 0x1B, ["escape"] = 0x1B, ["backspace"] = 0x08,
        ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["ins"] = 0x2D,
        ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pgup"] = 0x21, ["pagedown"] = 0x22, ["pgdn"] = 0x22,
        ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["printscreen"] = 0x2C, ["prtsc"] = 0x2C, ["pause"] = 0x13, ["capslock"] = 0x14, ["menu"] = 0x5D,
        ["volumemute"] = 0xAD, ["volumedown"] = 0xAE, ["volumeup"] = 0xAF,
        ["medianext"] = 0xB0, ["mediaprevious"] = 0xB1, ["mediastop"] = 0xB2, ["mediaplaypause"] = 0xB3,
        // Punctuation uses the positions of the US layout.
        [";"] = 0xBA, ["="] = 0xBB, ["plus"] = 0xBB, ["+"] = 0xBB, [","] = 0xBC, ["-"] = 0xBD, ["minus"] = 0xBD,
        ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0, ["["] = 0xDB, ["\\"] = 0xDC, ["]"] = 0xDD, ["'"] = 0xDE,
    };

    /// <summary>The name that Parse reads for a key, or null for a key that shortcuts cannot use.</summary>
    public static string? NameOf(ushort vk)
    {
        if (vk is >= '0' and <= '9' or >= 'A' and <= 'Z') return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x87) return $"F{vk - 0x70 + 1}";
        var name = Named.FirstOrDefault(n => n.Value == vk).Key;
        return name is null ? null : char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static Shortcut Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new WinCtlException("The shortcut is empty. Example: Ctrl+Shift+Space.");

        var parts = Split(text.Trim());
        var keys = new List<ushort>();
        var names = new List<string>();

        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Length == 0)
                throw new WinCtlException($"'{text}' has an empty key. Example: Ctrl+Shift+Space.");

            var isLast = i == parts.Count - 1;
            if (Modifiers.TryGetValue(part, out var modifier))
            {
                if (keys.Contains(modifier.Vk))
                    throw new WinCtlException($"'{text}' repeats {modifier.Name}.");
                keys.Add(modifier.Vk);
                names.Add(modifier.Name);
            }
            else if (!isLast)
            {
                throw new WinCtlException($"'{part}' must come last: use modifiers (Ctrl, Shift, Alt, Win), then one key.");
            }
            else
            {
                keys.Add(KeyCode(part));
                names.Add(part.Length == 1 ? part.ToUpperInvariant() : char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant());
            }
        }

        RejectReserved(keys);
        return new Shortcut(keys, string.Join('+', names));
    }

    // "Ctrl++" means Ctrl and the plus key.
    private static List<string> Split(string text)
    {
        if (text == "+") return ["+"];
        if (!text.EndsWith("++", StringComparison.Ordinal))
            return [.. text.Split('+').Select(p => p.Trim())];
        return [.. text[..^2].Split('+').Select(p => p.Trim()), "+"];
    }

    private static ushort KeyCode(string key)
    {
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
            return char.ToUpperInvariant(key[0]);
        if (key.Length is 2 or 3 && key[0] is 'f' or 'F'
            && int.TryParse(key.AsSpan(1), System.Globalization.NumberStyles.None, null, out var n) && n is >= 1 and <= 24)
            return (ushort)(0x70 + n - 1);
        if (Named.TryGetValue(key, out var vk))
            return vk;
        throw new WinCtlException($"Unknown key '{key}'. Use A-Z, 0-9, F1-F24, or a name such as Space, Enter, Tab, Esc, Delete, Left, PageUp.");
    }

    private static void RejectReserved(List<ushort> keys)
    {
        if (keys.Contains(0x11) && keys.Contains(0x12) && keys[^1] == 0x2E)
            throw new WinCtlException("Windows does not let programs send Ctrl+Alt+Delete.");
        if (keys.Count == 2 && keys[0] == 0x5B && keys[1] == 'L')
            throw new WinCtlException("Windows does not let programs send Win+L.");
    }
}
