using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Tests;

public class AreaTests
{
    // Left of the main display, so with negative positions, and with odd sizes.
    private static readonly Area Screen = new(-1921, 11, 1921, 1041);

    [Fact]
    public void Halves_and_quarters_fill_the_screen_without_gaps()
    {
        int Size(params string[] parts) => parts.Sum(p => Screen.Part(p) is var a ? a.Width * a.Height : 0);
        var all = Screen.Width * Screen.Height;
        Assert.Equal(all, Size("left", "right"));
        Assert.Equal(all, Size("top", "bottom"));
        Assert.Equal(all, Size("top-left", "top-right", "bottom-left", "bottom-right"));
        Assert.Equal(new(-1921, 11, 960, 1041), Screen.Part("left"));
        Assert.Equal(new(-961, 531, 961, 521), Screen.Part("bottom-right"));
        Assert.All(Area.Positions, p => Assert.Equal(Screen.Part(p), Screen.Part(p).Inside(Screen)));
    }

    [Fact]
    public void Keeps_its_place_and_share_on_another_display()
    {
        var other = new Area(0, 0, 3842, 2082);
        Assert.Equal(new(0, 0, 1920, 2082), Screen.Part("left").MovedFrom(Screen, other));
        // Hangs over the edge before, but not after.
        var moved = new Area(-100, 900, 800, 600).MovedFrom(Screen, other);
        Assert.Equal(moved, moved.Inside(other));
        Assert.True(moved.X + moved.Width <= 3842 && moved.Y + moved.Height <= 2082);
    }

    [Fact]
    public void A_window_that_is_too_large_shows_its_top_left_corner() =>
        Assert.Equal(new(-1921, 11, 3000, 2000), new Area(50, 50, 3000, 2000).Inside(Screen));

    [Fact]
    public void Text_is_cut_into_pieces_that_fit_together_and_split_no_emoji()
    {
        const string text = "ab👋cd👀你好";
        for (var max = 2; max < 13; max++)
        {
            var (all, from) = ("", (int?)0);
            while (from is { } start)
            {
                (var piece, from) = TextPart.Cut(text, start, max);
                Assert.InRange(piece.Length, 1, max);
                Assert.False(char.IsLowSurrogate(piece[0]) || char.IsHighSurrogate(piece[^1]));
                all += piece;
            }
            Assert.Equal(text, all);
        }
        Assert.Equal(("", null), TextPart.Cut(text, 99, 5));
    }
}
