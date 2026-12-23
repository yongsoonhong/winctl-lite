using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Tests;

public class AppCatalogTests
{
    private static readonly AppCatalog English = new(
    [
        new("Calculator", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
        new("Command Prompt", @"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe"),
        new("Git CMD", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Git\git-cmd.exe"),
        new("DragonSword  Awakening", "steam://rungameid/1"),
        new("Notepad", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"),
        new("Notepad++", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\notepad++.exe"),
        new("腾讯视频", @"C:\Tencent\QQLive.exe"),
        new("卸载腾讯视频", @"C:\Tencent\uninst.exe"),
    ]);

    private static string[] Open(AppCatalog catalog, string name)
    {
        var hits = catalog.FindExact(name);
        return [.. (hits.Count > 0 ? hits : catalog.Find(name)).Select(a => a.Name)];
    }

    [Theory]
    [InlineData("计算器", "Calculator")]
    [InlineData("記事本", "Notepad")]
    [InlineData("命令提示符", "Command Prompt")]
    [InlineData("cmd", "Command Prompt")]
    [InlineData("CMD.exe", "Command Prompt")]
    [InlineData("notepad", "Notepad")]
    [InlineData("notepad++", "Notepad++")]
    [InlineData("腾讯", "腾讯视频")]
    public void Finds_one_app(string name, string expected) => Assert.Equal([expected], Open(English, name));

    [Fact]
    public void English_names_work_on_a_chinese_pc() =>
        Assert.Equal(["计算器"], Open(new([new("计算器", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App")]), "calculator"));

    [Fact]
    public void A_match_inside_a_word_is_suggested_but_not_opened()
    {
        Assert.Empty(Open(English, "word"));
        Assert.Equal(["DragonSword  Awakening"], English.Suggest("word"));
    }
}
