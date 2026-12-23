using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Tests;

public class NameMatcherTests
{
    private static readonly (string Title, string Process)[] Items =
        [("Notes - Notepad", "notepad"), ("Notepad", "other"), ("记事本", "store"), ("Mail - Chrome", "chrome"), ("Docs - Chrome", "chrome")];

    private static string[] Find(string query) =>
        [.. NameMatcher.Find(Items, query, i => i.Title, i => i.Process).Select(i => i.Title)];

    [Fact] public void Exact_title_wins_over_a_partial_one() => Assert.Equal(["Notepad"], Find("notepad"));
    [Fact] public void Process_name_can_match_several() => Assert.Equal(["Mail - Chrome", "Docs - Chrome"], Find("chrome"));
    [Fact] public void Part_of_a_title_matches() => Assert.Equal(["Mail - Chrome"], Find("mail"));
    [Fact] public void Non_ascii_titles_match() => Assert.Equal(["记事本"], Find("记事"));
    [Theory, InlineData("nothing"), InlineData("  ")] public void No_match_is_empty(string query) => Assert.Empty(Find(query));

    [Theory]
    [InlineData("word", "DragonSword  Awakening", false)]
    [InlineData("dragonsword awakening", "DragonSword  Awakening", true)]
    [InlineData("marvel's spider man", "Marvel’s Spider-Man Remastered", true)]
    [InlineData("last of us", "The Last of Us™ Part I", true)]
    [InlineData("spiderman", "Spider-Man", true)]
    [InlineData("notepad++", "Notepad", false)]
    [InlineData("视频", "腾讯视频", true)]
    public void Matches_words_and_ignores_punctuation(string query, string name, bool expected) =>
        Assert.Equal(expected, NameMatcher.Find([name], query, n => n).Count == 1);
}
