using WinCtl.Mcp.Core;
using WinCtl.Mcp.Native;
using Shortcut = WinCtl.Mcp.Core.Shortcut;

namespace WinCtl.Mcp.Tests;

public class ScriptTests
{
    [Theory]
    [InlineData("open \"C:\\\\Tools\\\\a b.exe\"")]
    [InlineData("window \"Untitled - Notepad\" (Notepad)")]
    [InlineData("window \"计算器\"")]
    [InlineData("click \"Save \\\"all\\\"\" at 120,-4")]
    [InlineData("right-click \"File\"")]
    [InlineData("double-click 10,20 of 800x600")]
    [InlineData("press Ctrl+Shift+S")]
    [InlineData("press Down x12")]
    [InlineData("type \"你好\\n\\tC:\\\\new 👋\" in \"Subject\"")]
    [InlineData("scroll down 3 at 200,300")]
    [InlineData("wait 1.5")]
    [InlineData("ask \"Type the password.\"")]
    public void A_line_reads_back_as_it_was_written(string line)
    {
        var step = Script.Parse("window \"w\"\n" + line)[1];
        Assert.Equal(line, step.ToString());
        Assert.Equal(2, step.Line);
    }

    [Theory]
    [InlineData("run \"cmd\"", "Line 3")]
    [InlineData("click Save", "double quotes")]
    [InlineData("click \"\"", "label is empty")]
    [InlineData("press Ctrl+Banana", "Unknown key")]
    [InlineData("press A x0", "presses nothing")]
    [InlineData("type \"\"", "text is empty")]
    [InlineData("type \"a\\qb\"", "\\q is not known")]
    [InlineData("type \"a\" b\"", "double quotes")]
    public void A_wrong_line_is_reported_before_anything_runs(string line, string reason) =>
        Assert.Contains(reason, Assert.Throws<WinCtlException>(() => Script.Parse("# note\nwindow \"w\"\n" + line)).Message);

    [Fact]
    public void Input_needs_a_window_first() =>
        Assert.Contains("needs a window line", Assert.Throws<WinCtlException>(() => Script.Parse("open \"Notepad\"\npress Enter")).Message);

    [Theory]
    [InlineData("", "你好", false, "你好")]
    [InlineData("Dear ,", "Dear Ming,", false, "Ming")]
    [InlineData("aa", "aaa", false, "a")]
    [InlineData("old", "new", true, "new")]
    [InlineData("old text", "old", true, "old")]
    [InlineData("👋", "👌👋", true, "👌👋")]
    public void Typed_text_is_what_the_box_gained(string before, string after, bool replaceAll, string text) =>
        Assert.Equal((replaceAll, text), Script.Typed(before, after));

    [Fact]
    public void Nothing_typed_gives_nothing() => Assert.Null(Script.Typed("same", "same"));

    [Theory]
    [InlineData("..\\evil")]
    [InlineData("C:evil")]
    [InlineData("a/b")]
    [InlineData(" ")]
    public void Script_names_stay_in_their_folder(string name) => Assert.Throws<WinCtlException>(() => ScriptFolder.PathOf(name));

    [Fact]
    public void Replays_only_accept_the_exact_label()
    {
        List<ScreenItem> items = [new("button", "Save as", "", 10, 10), new("text", "Twin", "", 0, 0), new("button", "Twin", "", 50, 10), new("button", "Twin", "", 90, 10)];
        Assert.Empty(ScreenItem.FindExact(items, "Save", null));
        Assert.Single(ScreenItem.FindExact(items, "save AS", (500, 500)));
        Assert.Equal(90, Assert.Single(ScreenItem.FindExact(items, "Twin", (92, 11))).X);
        Assert.Equal(2, ScreenItem.FindExact(items, "Twin", (300, 300)).Count);
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("输入密码", true)]
    [InlineData("PIN", true)]
    [InlineData("txtPassword", true)]
    [InlineData("Shipping address", false)]
    [InlineData("Opinion", false)]
    public void Boxes_that_sound_secret_are_skipped(string label, bool secret) => Assert.Equal(secret, UiProbe.SoundsSecret(label));

    [Fact]
    public void Every_key_name_can_be_read_back()
    {
        for (ushort vk = 1; vk < 256; vk++)
            if (Shortcut.NameOf(vk) is { } name) Assert.Equal(vk, Shortcut.Parse("Ctrl+" + name).Keys[^1]);
    }
}
