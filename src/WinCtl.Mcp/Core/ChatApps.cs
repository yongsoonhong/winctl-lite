namespace WinCtl.Mcp.Core;

/// <summary>Knows the common chat and mail apps, where Enter can send a message that nobody has checked.</summary>
public static class ChatApps
{
    // As process names; matched on whole words, so Teams also finds ms-teams.
    private static readonly string[] Processes =
        ["WhatsApp", "Telegram", "Teams", "Slack", "Discord", "WeChat", "Weixin", "WXWork", "QQ", "TIM", "DingTalk", "Feishu", "Lark", "LINE", "Signal", "Messenger", "Skype", "Zoom",
         "Viber", "KakaoTalk", "Element", "Outlook", "olk", "Thunderbird", "Claude", "ChatGPT", "Copilot"];

    // As titles of browser tabs, and of store apps, whose process has a name of its own. Only names that are rarely ordinary words.
    private static readonly string[] Titles =
        ["WhatsApp", "Telegram", "Microsoft Teams", "Slack", "Discord", "WeChat", "Messenger", "Google Chat", "Instagram", "Gmail", "Outlook", "Claude", "ChatGPT", "Gemini", "Copilot", "Grok", "DeepSeek",
         "微信", "飞书", "钉钉", "企业微信", "豆包"];

    private static readonly string[] Hosts = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "ApplicationFrameHost"];
    private static readonly string[] SendWords = ["send", "发送", "發送", "傳送", "寄出"];
    private static readonly string[] SearchWords = ["search", "find", "address", "搜索", "搜尋", "查找", "地址"];

    /// <summary>More process names that the user has set, separated by commas.</summary>
    private static string[] Own => (Environment.GetEnvironmentVariable("WINCTL_CHAT_APPS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool IsChat(string process, string title) =>
        Has(process, Processes) || Has(process, Own) || (Hosts.Contains(process, StringComparer.OrdinalIgnoreCase) && Has(title, Titles));

    /// <summary>True for the label of a button that sends, such as "Send message".</summary>
    public static bool IsSend(string label) => Has(label, SendWords);

    /// <summary>True for a box to look something up in, where Enter sends nothing to anyone.</summary>
    public static bool IsSearch(string label) => Has(label, SearchWords);

    /// <summary>Enter in any combination, except Shift+Enter, which starts a new line; and Alt+S, which sends in Outlook.</summary>
    public static bool Sends(Shortcut shortcut) =>
        (shortcut.Keys[^1] == 0x0D && !shortcut.Keys.SequenceEqual(new ushort[] { 0x10, 0x0D })) || shortcut.Keys.SequenceEqual(new ushort[] { 0x12, 'S' });

    /// <summary>Only the letters and digits, to compare a message with what the app made of it: apps change spaces, line breaks and emoji.</summary>
    public static string Essence(string text) => NameMatcher.Words(text).Replace(" ", "") is { Length: > 0 } words ? words : string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>A window title without the parts that change by themselves, such as the number of unread messages.</summary>
    public static string SteadyTitle(string title) => string.Concat(title.Where(char.IsLetter));

    private static bool Has(string text, string[] names)
    {
        var words = " " + NameMatcher.Words(text) + " ";
        // Chinese has no spaces between words.
        return Array.Exists(names, n => NameMatcher.Words(n) is { Length: > 0 } w && words.Contains(w[0] >= 0x2E80 ? w : $" {w} ", StringComparison.Ordinal));
    }
}
