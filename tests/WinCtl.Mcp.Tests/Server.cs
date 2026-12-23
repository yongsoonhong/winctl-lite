using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace WinCtl.Mcp.Tests;

/// <summary>The real server executable, driven over stdio. Set WINCTL_EXE to test a published build.</summary>
public sealed class Server : IAsyncLifetime
{
    public McpClient Client { get; private set; } = null!;

    public async Task InitializeAsync() => Client = await McpClient.CreateAsync(new StdioClientTransport(new()
    {
        Name = "winctl-lite",
        Command = Environment.GetEnvironmentVariable("WINCTL_EXE") ?? Path.Combine(AppContext.BaseDirectory, "winctl-lite.exe"),
    }));

    public async Task DisposeAsync() => await Client.DisposeAsync();

    public async Task<(bool Error, string Text)> Call(string tool, params (string Name, object Value)[] arguments)
    {
        var result = await Client.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => (object?)a.Value));
        return (result.IsError == true, string.Join('\n', result.Content.OfType<TextContentBlock>().Select(t => t.Text)));
    }
}
