namespace WinCtl.Mcp.Tests;

public class ProtocolTests(Server server) : IClassFixture<Server>
{
    [Fact]
    public async Task Lists_its_tools()
    {
        var tools = await server.Client.ListToolsAsync();
        Assert.Equal(["arrange_window", "brightness", "click", "close_window", "fill_text", "media", "open_app", "press_shortcut", "read_script", "read_text", "replay_script", "scroll", "send_message", "sound", "switch_display", "switch_window", "type_text", "write_message"], tools.Select(t => t.Name).Order());
        Assert.All(tools, t => Assert.False(string.IsNullOrEmpty(t.Description)));
    }

    [Fact]
    public void Tells_the_client_how_to_use_it() => Assert.Contains("before computer use", server.Client.ServerInstructions);

    [Fact]
    public async Task A_script_with_a_mistake_runs_nothing()
    {
        var file = Path.Combine(Server.Scripts, "broken-7f3a.txt");
        File.WriteAllText(file, "open \"no-such-app-7f3a\"\nwindow \"x\"\njump \"y\"\n");
        try
        {
            Assert.Contains("Line 3", (await server.Call("read_script", ("name", "broken-7f3a"))).Text);
            var version = Core.Script.Version(File.ReadAllText(file));
            Assert.Contains("Line 3", (await server.Call("replay_script", ("name", "broken-7f3a"), ("version", version))).Text);
            Assert.Contains("current version", (await server.Call("replay_script", ("name", "broken-7f3a"), ("version", "x"))).Text);
        }
        finally { File.Delete(file); }
    }

    /// <summary>An AI's command line has no terminal window, so it cannot record what the user types.</summary>
    [Fact]
    public void Recording_refuses_to_run_without_a_terminal()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Server.Exe, "record hidden-7f3a")
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true })!;
        Assert.Contains("person at a terminal", process.StandardError.ReadToEnd());
        Assert.True(process.WaitForExit(5000));
        Assert.Equal(1, process.ExitCode);
    }

    [Theory]
    [InlineData("press_shortcut", "keys", "Ctrl+Banana", "Unknown key 'Banana'")]
    [InlineData("switch_window", "query", "no-such-window-7f3a", "No open window matches")]
    [InlineData("close_window", "query", "no-such-window-7f3a", "No open window matches")]
    [InlineData("click", "button", "middle", "left, right or double")]
    [InlineData("click", "x", 5, "both x and y")]
    [InlineData("write_message", "text", " ", "text is empty")]
    [InlineData("send_message", "user_said", " ", "not agreed yet")]
    [InlineData("send_message", "code", "7F3A00", "No message is waiting")]
    [InlineData("scroll", "direction", "sideways", "down, up, left or right")]
    [InlineData("read_text", "from", -1, "0 or more")]
    [InlineData("read_text", "window", "no-such-window-7f3a", "No open window matches")]
    [InlineData("arrange_window", "window", " ", "Say which window")]
    [InlineData("arrange_window", "window", "no-such-window-7f3a", "No open window matches")]
    [InlineData("fill_text", "window", " ", "Say which window")]
    [InlineData("type_text", "text", "", "text is empty")]
    [InlineData("type_text", "text", "a\u001bb", "control characters")]
    [InlineData("close_window", "query", " ", "Say which window")]
    [InlineData("switch_display", "mode", "third", "first, second, extend or duplicate")]
    [InlineData("media", "action", "dance", "play, pause, next or previous")]
    [InlineData("sound", "volume", 101, "0 to 100")]
    [InlineData("brightness", "percent", -1, "0 to 100")]
    [InlineData("read_script", "name", "no-such-script-7f3a", "no script named")]
    [InlineData("read_script", "name", "..\\..\\x", "script name")]
    [InlineData("open_app", "name", "no-such-app-7f3a", "No installed app matches")]
    [InlineData("open_app", "name", @"C:\Windows\win.ini", "Only .exe files")]
    [InlineData("open_app", "name", @"\\server\share\app.exe", "local .exe")]
    [InlineData("open_app", "name", @"tools\app.exe", "full path")]
    public async Task Failures_reach_the_client_with_a_reason(string tool, string argument, object value, string reason)
    {
        // Arguments that a tool requires, for the rows that are about another one.
        (string, object)[] others = tool switch
        {
            "write_message" => [("window", "no-such-window-7f3a")],
            "fill_text" => [("text", "x")],
            "send_message" => argument == "code" ? [("user_said", "yes")] : [("code", "7F3A00")],
            _ => [],
        };
        var (error, text) = await server.Call(tool, [(argument, value), .. others]);
        Assert.True(error);
        Assert.Contains(reason, text);
    }
}
