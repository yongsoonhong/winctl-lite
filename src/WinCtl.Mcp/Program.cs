using ModelContextProtocol.Server;
using WinCtl.Mcp.Tools;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("WinCtl.Mcp.Tests")]

// Real pixels on every monitor, so that positions from UI Automation and the mouse agree.
WinCtl.Mcp.Native.Win32.SetProcessDpiAwarenessContext(-4 /* per monitor, v2 */);

var options = new McpServerOptions
{
    ServerInfo = new() { Name = "winctl-mcp", Version = "0.1.0" },
    ToolCollection = DesktopTools.All(),
};

await using var transport = new StdioServerTransport("winctl-mcp");
await using var server = McpServer.Create(transport, options);
await server.RunAsync();
