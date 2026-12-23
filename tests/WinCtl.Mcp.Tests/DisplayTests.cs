using System.Text.RegularExpressions;

namespace WinCtl.Mcp.Tests;

/// <summary>Really switches the displays of this PC and puts them back. With one display it checks the refusal instead.</summary>
[Trait("Category", "Desktop")]
[Trait("Displays", "Switch")]
[Collection("One desktop")]
public sealed class DisplayTests(Server server) : IClassFixture<Server>
{
    private static string Mode(string text) => Regex.Match(text, @"^Mode: (\w+)", RegexOptions.Multiline).Groups[1].Value;
    private static int On(string text) => Regex.Count(text, "^on ", RegexOptions.Multiline);

    [Fact]
    public async Task Switches_through_the_modes_and_back()
    {
        var before = (await server.Call("switch_display")).Text;
        var original = Mode(before);
        Assert.NotEqual("", original);
        if (Regex.Count(before, "^(on |off)  ", RegexOptions.Multiline) < 2)
        {
            Assert.Contains("only one display", (await server.Call("switch_display", ("mode", "second"))).Text);
            return;
        }
        // Only the four known modes can be put back exactly.
        Assert.NotEqual("custom", original);
        try
        {
            var single = new List<string>();
            foreach (var (mode, on) in new[] { ("extend", 2), ("first", 1), ("second", 1), ("duplicate", 2) })
            {
                var (error, text) = await server.Call("switch_display", ("mode", mode));
                Assert.False(error, text);
                Assert.Equal(mode, Mode(text));
                Assert.Equal(on, On(text));
                if (on == 1) single.Add(Regex.Match(text, "^on  .*$", RegexOptions.Multiline).Value);
            }
            Assert.Equal(2, single.Distinct().Count());
        }
        finally
        {
            var (error, text) = await server.Call("switch_display", ("mode", original));
            Assert.False(error, text);
            Assert.Equal(original, Mode(text));
        }
    }
}
