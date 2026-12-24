using ModelContextProtocol.Server;
using WinCtl.Mcp.Tools;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("WinCtl.Mcp.Tests")]

// Real pixels on every monitor, so that positions from UI Automation and the mouse agree.
WinCtl.Mcp.Native.Win32.SetProcessDpiAwarenessContext(-4 /* per monitor, v2 */);

// For people, in a terminal. Without arguments, this is an MCP server.
if (args is ["record", ..]) return RecordCommand.Run(args);
if (args.Length > 0)
{
    Console.Error.WriteLine("winctl-lite is an MCP server: connect it to your AI client. To record a script yourself: winctl-lite record <name>");
    return 1;
}

var options = new McpServerOptions
{
    ServerInfo = new() { Name = "winctl-lite", Version = "0.4.0" },
    // Sent to every client, so it stays short. skills/winctl/SKILL.md is the full version.
    ServerInstructions = "Use these tools first for tasks in Windows desktop apps, before computer use or screenshots. "
        + "First decide whether they can do the task and list the steps, such as open or switch, click or type, then check. "
        + "Pass the window id to every step. Call click with only a window to see its controls and labels, and read_text for what is written in it; use them to check results. Click, scroll and fill_text leave the user's mouse and keyboard alone; type_text, press_shortcut and real_mouse do not, so prefer the first three. For a chat or mail message, use write_message, show the user its screenshot, and call send_message only after they then say yes. "
        + "If a window runs with higher privileges, Windows blocks input: do not retry, and give the user the text or another way.",
    ToolCollection = DesktopTools.All(),
};

await using var transport = new StdioServerTransport("winctl-lite");
await using var server = McpServer.Create(transport, options);
await server.RunAsync();
return 0;
