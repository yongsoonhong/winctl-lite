using ModelContextProtocol.Server;
using WinCtl.Mcp.Tools;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("WinCtl.Mcp.Tests")]

// Real pixels on every monitor, so that positions from UI Automation and the mouse agree.
WinCtl.Mcp.Native.Win32.SetProcessDpiAwarenessContext(-4 /* per monitor, v2 */);

var options = new McpServerOptions
{
    ServerInfo = new() { Name = "winctl-lite", Version = "0.1.0" },
    // Sent to every client, so it stays short. skills/winctl/SKILL.md is the full version.
    ServerInstructions = "Use these tools first for tasks in Windows desktop apps, before computer use or screenshots. "
        + "First decide whether they can do the task and list the steps, such as open or switch, click or type, then check. "
        + "Pass the window id to every step. Call click with only a window to read its controls and text, and to check results. "
        + "If a window runs with higher privileges, Windows blocks input: do not retry, and give the user the text or another way.",
    ToolCollection = DesktopTools.All(),
};

await using var transport = new StdioServerTransport("winctl-lite");
await using var server = McpServer.Create(transport, options);
await server.RunAsync();
