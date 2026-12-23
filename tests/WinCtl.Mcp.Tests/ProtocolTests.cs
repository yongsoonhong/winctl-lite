namespace WinCtl.Mcp.Tests;

public class ProtocolTests(Server server) : IClassFixture<Server>
{
    [Fact]
    public async Task Lists_its_tools()
    {
        var tools = await server.Client.ListToolsAsync();
        Assert.Equal(["click", "close_window", "open_app", "press_shortcut", "switch_window", "type_text"], tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.False(string.IsNullOrEmpty(t.Description)));
    }

    [Fact]
    public void Tells_the_client_how_to_use_it() => Assert.Contains("before computer use", server.Client.ServerInstructions);

    [Theory]
    [InlineData("press_shortcut", "keys", "Ctrl+Banana", "Unknown key 'Banana'")]
    [InlineData("switch_window", "query", "no-such-window-7f3a", "No open window matches")]
    [InlineData("close_window", "query", "no-such-window-7f3a", "No open window matches")]
    [InlineData("click", "button", "middle", "left, right or double")]
    [InlineData("click", "x", 5, "both x and y")]
    [InlineData("type_text", "text", "", "text is empty")]
    [InlineData("type_text", "text", "a\u001bb", "control characters")]
    [InlineData("close_window", "query", " ", "Say which window")]
    [InlineData("open_app", "name", "no-such-app-7f3a", "No installed app matches")]
    [InlineData("open_app", "name", @"C:\Windows\win.ini", "Only .exe files")]
    [InlineData("open_app", "name", @"\\server\share\app.exe", "local .exe")]
    [InlineData("open_app", "name", @"tools\app.exe", "full path")]
    public async Task Failures_reach_the_client_with_a_reason(string tool, string argument, object value, string reason)
    {
        var (error, text) = await server.Call(tool, (argument, value));
        Assert.True(error);
        Assert.Contains(reason, text);
    }
}
