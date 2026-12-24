using WinCtl.Mcp.Core;
using Shortcut = WinCtl.Mcp.Core.Shortcut;

namespace WinCtl.Mcp.Tests;

public class ChatAppsTests
{
    [Theory]
    [InlineData("ms-teams", "Chat | Microsoft Teams", true)]
    [InlineData("WhatsApp", "", true)]
    [InlineData("chrome", "(3) WhatsApp - Google Chrome", true)]
    [InlineData("ApplicationFrameHost", "微信", true)]
    [InlineData("notepad", "WhatsApp notes.txt - Notepad", false)]
    [InlineData("chrome", "Command line basics - Google Chrome", false)]
    public void Knows_chat_apps(string process, string title, bool expected) => Assert.Equal(expected, ChatApps.IsChat(process, title));

    [Theory]
    [InlineData("Enter", true)]
    [InlineData("Ctrl+Enter", true)]
    [InlineData("Ctrl+Shift+Enter", true)]
    [InlineData("Alt+S", true)]
    [InlineData("Shift+Enter", false)]
    [InlineData("Ctrl+S", false)]
    [InlineData("Ctrl+V", false)]
    public void Knows_shortcuts_that_send(string keys, bool expected) => Assert.Equal(expected, ChatApps.Sends(Shortcut.Parse(keys)));

    [Theory]
    [InlineData("Send", true)]
    [InlineData("Send message", true)]
    [InlineData("发送(S)", true)]
    [InlineData("Sender details", false)]
    [InlineData("Attach", false)]
    public void Knows_buttons_that_send(string label, bool expected) => Assert.Equal(expected, ChatApps.IsSend(label));

    [Theory]
    [InlineData("Search or start a new chat", true)]
    [InlineData("搜索", true)]
    [InlineData("Research", false)]
    [InlineData("Type a message", false)]
    public void Knows_search_boxes(string label, bool expected) => Assert.Equal(expected, ChatApps.IsSearch(label));

    [Fact]
    public void Compares_messages_by_what_they_say()
    {
        Assert.Equal(ChatApps.Essence("Hi, 你好 👋\r\n\r\nsee you"), ChatApps.Essence("Hi, 你好\nsee  you\n"));
        Assert.NotEqual(ChatApps.Essence("see you at 5"), ChatApps.Essence("see you at 6"));
        // A message of only emoji must not pass for an empty box.
        Assert.NotEqual(ChatApps.Essence(""), ChatApps.Essence("👍"));
    }

    [Fact]
    public void Titles_stay_the_same_until_another_chat_opens()
    {
        Assert.Equal(ChatApps.SteadyTitle("(3) Ana - WhatsApp"), ChatApps.SteadyTitle("(12) Ana - WhatsApp"));
        Assert.NotEqual(ChatApps.SteadyTitle("Ana - WhatsApp"), ChatApps.SteadyTitle("Ben - WhatsApp"));
    }
}
