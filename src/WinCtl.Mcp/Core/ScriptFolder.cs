namespace WinCtl.Mcp.Core;

/// <summary>Where recorded scripts live: text files that the user can read, edit and delete.</summary>
public static class ScriptFolder
{
    public static string Location => Environment.GetEnvironmentVariable("WINCTL_SCRIPTS") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".winctl-lite", "scripts");

    /// <summary>The file for a script name. Names cannot point outside the folder.</summary>
    public static string PathOf(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 60 || !name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_'))
            throw new WinCtlException("A script name can have up to 60 letters, digits, spaces, - and _.");
        return Path.Combine(Location, name + ".txt");
    }

    public static IReadOnlyList<string> Names() => Directory.Exists(Location)
        ? [.. Directory.EnumerateFiles(Location, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()]
        : [];

    public static string Read(string name)
    {
        var path = PathOf(name);
        if (File.Exists(path)) return File.ReadAllText(path);
        var names = Names();
        throw new WinCtlException($"There is no script named '{name.Trim()}'. " + (names.Count == 0 ? HowToRecord : "Scripts: " + string.Join(" | ", names)));
    }

    public const string HowToRecord = "Only the user can record one, by running this in a terminal: winctl-lite record <name>";
}
