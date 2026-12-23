using ModelContextProtocol.Server;
using WinCtl.Mcp.Tools;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("WinCtl.Mcp.Tests")]

var options = new McpServerOptions
{
    ServerInfo = new() { Name = "winctl-mcp", Version = "0.1.0" },
    ToolCollection = DesktopTools.All(),
};

await using var transport = new StdioServerTransport("winctl-mcp");
await using var server = McpServer.Create(transport, options);
await server.RunAsync();
