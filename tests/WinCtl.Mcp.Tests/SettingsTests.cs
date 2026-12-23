using System.Text.RegularExpressions;

namespace WinCtl.Mcp.Tests;

/// <summary>Really changes the sound and brightness of this PC for a moment, and puts them back.</summary>
[Trait("Category", "Desktop")]
[Collection("One desktop")]
public sealed class SettingsTests(Server server) : IClassFixture<Server>
{
    private async Task<string> Do(string tool, params (string, object)[] arguments)
    {
        var (error, text) = await server.Call(tool, arguments);
        Assert.False(error, text);
        return text;
    }

    private static (int Volume, bool Muted) Level(string text)
    {
        var match = Regex.Match(text, @"^Volume: (\d+)%( \(muted\))?");
        Assert.True(match.Success, text);
        return (int.Parse(match.Groups[1].Value), match.Groups[2].Success);
    }

    private static List<string> Outputs(string text) => [.. text.Split('\n').Skip(2)];

    [Fact]
    public async Task Sets_volume_and_mute_and_switches_the_output()
    {
        var before = await Do("sound");
        var (volume, muted) = Level(before);
        try
        {
            // Quiet values only: this is somebody's PC.
            var quiet = volume == 7 ? 8 : 7;
            Assert.Equal((quiet, true), Level(await Do("sound", ("muted", true), ("volume", quiet))));
            Assert.Equal((quiet, false), Level(await Do("sound", ("muted", false))));
        }
        finally { Assert.Equal((volume, muted), Level(await Do("sound", ("volume", volume), ("muted", muted)))); }

        var (failed, message) = await server.Call("sound", ("output", "no-such-output-7f3a"));
        Assert.True(failed);
        Assert.Contains("No output matches", message);

        var current = Outputs(before).Single(o => o.StartsWith("in use  "))[8..];
        var others = Outputs(before).Select(o => o[8..]).Where(o => o != current).ToList();
        // Two outputs can have the same name, and then neither can be named exactly.
        if (others.Find(o => others.Count(x => x == o) == 1) is not { } other || others.Contains(current)) return;
        try { Assert.Contains($"in use  {other}", Outputs(await Do("sound", ("output", other)))); }
        finally { Assert.Equal(before, await Do("sound", ("output", current))); }
    }

    [Fact]
    public async Task Sets_the_brightness_or_says_that_it_cannot()
    {
        foreach (Match display in Regex.Matches(await Do("brightness"), "^(.+): (?:(\\d+)%|does not support)", RegexOptions.Multiline))
        {
            var name = ("display", (object)display.Groups[1].Value);
            if (!display.Groups[2].Success)
            {
                Assert.True((await server.Call("brightness", name, ("percent", 50))).Error);
                continue;
            }
            var original = int.Parse(display.Groups[2].Value);
            var wanted = original >= 50 ? original - 20 : original + 20;
            try { Assert.InRange(Percent(await Do("brightness", name, ("percent", wanted))), wanted - 2, wanted + 2); }
            finally { Assert.InRange(Percent(await Do("brightness", name, ("percent", original))), original - 1, original + 1); }
        }

        static int Percent(string text) => int.Parse(Regex.Match(text, @"(\d+)%").Groups[1].Value);
    }
}
