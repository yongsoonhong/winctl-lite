using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WinCtl.Mcp.Core;

/// <summary>One action of a script. ToString gives the line that Script.Parse reads.</summary>
public abstract record Step
{
    public int Line { get; init; }
}

public sealed record OpenStep(string App) : Step
{
    public override string ToString() => $"open {Script.Quote(App)}";
}

/// <summary>The window that the next actions belong to.</summary>
public sealed record WindowStep(string Title, string? Process) : Step
{
    public override string ToString() => $"window {Script.Quote(Title)}{(Process is null ? "" : $" ({Process})")}";
}

/// <summary>A click by label, or by position when there is no label. The size is that of the window when it was recorded.</summary>
public sealed record ClickStep(string Button, string? Label, (int X, int Y)? At, (int Width, int Height)? Of) : Step
{
    public override string ToString() => (Button == "left" ? "click" : Button + "-click")
        + (Label is null ? "" : " " + Script.Quote(Label))
        + (At is not { } at ? "" : (Label is null ? " " : " at ") + $"{at.X},{at.Y}")
        + (Of is not { } of ? "" : $" of {of.Width}x{of.Height}");
}

public sealed record PressStep(Shortcut Keys, int Times) : Step
{
    public override string ToString() => $"press {Keys.Display}{(Times == 1 ? "" : $" x{Times}")}";
}

/// <summary>Text for the box that has the cursor. With a box name, nothing is typed unless that box has it.</summary>
public sealed record TypeStep(string Text, string? Box) : Step
{
    public override string ToString() => $"type {Script.Quote(Text)}{(Box is null ? "" : $" in {Script.Quote(Box)}")}";
}

public sealed record ScrollStep(bool Down, int Notches, int X, int Y) : Step
{
    public override string ToString() => $"scroll {(Down ? "down" : "up")} {Notches} at {X},{Y}";
}

public sealed record WaitStep(double Seconds) : Step
{
    public override string ToString() => $"wait {Seconds.ToString(CultureInfo.InvariantCulture)}";
}

/// <summary>Something that only the user should do, such as typing a password. The replay stops here.</summary>
public sealed record AskStep(string Message) : Step
{
    public override string ToString() => $"ask {Script.Quote(Message)}";
}

/// <summary>A recorded script: plain text, one action per line. Lines that start with # are notes.</summary>
public static partial class Script
{
    private const string Text = "\"((?:[^\"\\\\]|\\\\.)*)\"";

    [GeneratedRegex("^open " + Text + "$")] private static partial Regex Open { get; }
    [GeneratedRegex("^window " + Text + @"(?: \((.+)\))?$")] private static partial Regex Window { get; }
    [GeneratedRegex("^(?:(right|double)-)?click " + Text + @"(?: at (-?\d{1,5}),(-?\d{1,5}))?$")] private static partial Regex ClickLabel { get; }
    [GeneratedRegex(@"^(?:(right|double)-)?click (-?\d{1,5}),(-?\d{1,5})(?: of (\d{1,5})x(\d{1,5}))?$")] private static partial Regex ClickPosition { get; }
    [GeneratedRegex(@"^press (.+?)(?: x(\d{1,3}))?$")] private static partial Regex Press { get; }
    [GeneratedRegex("^type " + Text + "(?: in " + Text + ")?$")] private static partial Regex TypeText { get; }
    [GeneratedRegex(@"^scroll (up|down) (\d{1,3}) at (-?\d{1,5}),(-?\d{1,5})$")] private static partial Regex Scroll { get; }
    [GeneratedRegex(@"^wait (\d{1,2}(?:\.\d{1,2})?)$")] private static partial Regex Wait { get; }
    [GeneratedRegex("^ask " + Text + "$")] private static partial Regex Ask { get; }

    /// <summary>Reads the whole script, or reports the first line that is wrong. Nothing runs before this succeeds.</summary>
    public static List<Step> Parse(string script)
    {
        var steps = new List<Step>();
        var lines = script.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            Step step;
            try { step = ParseLine(line); }
            catch (WinCtlException e) { throw new WinCtlException($"Line {i + 1} of the script is wrong: {e.Message}\n{line}"); }
            if (step is not (OpenStep or WindowStep or WaitStep or AskStep) && !steps.Exists(s => s is WindowStep))
                throw new WinCtlException($"Line {i + 1} of the script needs a window line before it, such as: window \"Untitled - Notepad\" (Notepad)");
            steps.Add(step with { Line = i + 1 });
        }
        return steps;
    }

    private static Step ParseLine(string line)
    {
        if (Open.Match(line) is { Success: true } open) return new OpenStep(Unquote(open.Groups[1].Value));
        if (Window.Match(line) is { Success: true } window)
        {
            var title = Unquote(window.Groups[1].Value);
            if (string.IsNullOrWhiteSpace(title)) throw new WinCtlException("the window title is empty.");
            return new WindowStep(title, window.Groups[2].Success ? window.Groups[2].Value : null);
        }
        if (ClickLabel.Match(line) is { Success: true } named)
        {
            var label = Unquote(named.Groups[2].Value);
            if (string.IsNullOrWhiteSpace(label)) throw new WinCtlException("the label is empty.");
            return new ClickStep(Button(named), label, named.Groups[3].Success ? (Int(named, 3), Int(named, 4)) : null, null);
        }
        if (ClickPosition.Match(line) is { Success: true } at)
            return new ClickStep(Button(at), null, (Int(at, 2), Int(at, 3)), at.Groups[4].Success ? (Int(at, 4), Int(at, 5)) : null);
        if (TypeText.Match(line) is { Success: true } type)
        {
            var text = Unquote(type.Groups[1].Value);
            if (text.Length == 0 || text.Any(c => char.IsControl(c) && c is not ('\n' or '\t'))) throw new WinCtlException("the text is empty or has control characters.");
            return new TypeStep(text, type.Groups[2].Success ? Unquote(type.Groups[2].Value) : null);
        }
        if (Scroll.Match(line) is { Success: true } scroll) return new ScrollStep(scroll.Groups[1].Value == "down", Int(scroll, 2), Int(scroll, 3), Int(scroll, 4));
        if (Wait.Match(line) is { Success: true } wait) return new WaitStep(double.Parse(wait.Groups[1].Value, CultureInfo.InvariantCulture));
        if (Ask.Match(line) is { Success: true } ask) return new AskStep(Unquote(ask.Groups[1].Value));
        if (Press.Match(line) is { Success: true } press)
        {
            var times = press.Groups[2].Success ? Int(press, 2) : 1;
            if (times == 0) throw new WinCtlException("x0 presses nothing.");
            return new PressStep(Shortcut.Parse(press.Groups[1].Value), times);
        }
        throw new WinCtlException("use open, window, click, right-click, double-click, type, press, scroll, wait or ask, with names and text in double quotes.");

        static int Int(Match match, int group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
        static string Button(Match match) => match.Groups[1].Success ? match.Groups[1].Value : "left";
    }

    public static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

    private static string Unquote(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\\') { result.Append(text[i]); continue; }
            result.Append(text[++i] switch
            {
                'n' => '\n', 't' => '\t', '"' => '"', '\\' => '\\',
                var c => throw new WinCtlException($"\\{c} is not known. In quotes, write \\\\ for a backslash, \\\" for a quote, \\n for a line break."),
            });
        }
        return result.ToString();
    }

    /// <summary>Changes whenever the script does, so a replay runs exactly what was read before.</summary>
    public static string Version(string script) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(script)))[..12];

    /// <summary>
    /// What was typed into a box, from its content before and after. If something was replaced or deleted, the new
    /// content is typed over all of the old one. Null when nothing changed.
    /// </summary>
    public static (bool ReplaceAll, string Text)? Typed(string before, string after)
    {
        if (before == after) return null;
        var start = 0;
        while (start < before.Length && start < after.Length && before[start] == after[start]) start++;
        var end = 0;
        while (end < before.Length - start && end < after.Length - start && before[^(end + 1)] == after[^(end + 1)]) end++;
        if (start + end < before.Length) return (true, after);
        // Do not cut an emoji in half.
        if (start > 0 && char.IsHighSurrogate(after[start - 1])) return (true, after);
        return (false, after[start..^end]);
    }
}
