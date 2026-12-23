using WinCtl.Mcp.Core;
using Shortcut = WinCtl.Mcp.Core.Shortcut;

namespace WinCtl.Mcp.Tests;

public class ShortcutTests
{
    [Theory]
    [InlineData("Ctrl+Shift+Space", new ushort[] { 0x11, 0x10, 0x20 }, "Ctrl+Shift+Space")]
    [InlineData(" control + s ", new ushort[] { 0x11, 0x53 }, "Ctrl+S")]
    [InlineData("F5", new ushort[] { 0x74 }, "F5")]
    [InlineData("alt+f24", new ushort[] { 0x12, 0x87 }, "Alt+F24")]
    [InlineData("Win", new ushort[] { 0x5B }, "Win")]
    [InlineData("Ctrl++", new ushort[] { 0x11, 0xBB }, "Ctrl++")]
    [InlineData("Ctrl+-", new ushort[] { 0x11, 0xBD }, "Ctrl+-")]
    public void Parses(string text, ushort[] keys, string display)
    {
        var shortcut = Shortcut.Parse(text);
        Assert.Equal(keys, shortcut.Keys);
        Assert.Equal(display, shortcut.Display);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("Ctrl+", "empty key")]
    [InlineData("+Ctrl", "empty key")]
    [InlineData("Ctrl+Ctrl+A", "repeats Ctrl")]
    [InlineData("A+B", "'A' must come last")]
    [InlineData("Ctrl+Banana", "Unknown key 'Banana'")]
    [InlineData("F25", "Unknown key")]
    [InlineData("F0", "Unknown key")]
    [InlineData("Ctrl+Alt+Del", "Ctrl+Alt+Delete")]
    [InlineData("Win+L", "Win+L")]
    public void Rejects(string text, string reason) =>
        Assert.Contains(reason, Assert.Throws<WinCtlException>(() => Shortcut.Parse(text)).Message);
}
