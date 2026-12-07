using System.IO.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;

namespace OpenHdt.Mcp.Tests.Protocol;

/// <summary>
/// The tools of the assembly behind the SDK's server over in-memory pipes, as Program.cs builds them: the
/// tool set, the instructions, and errors as tool results.
/// </summary>
public sealed class ProtocolTests
{
    private static readonly string[] Expected =
    [
        "acquire_adapter", "release_adapter", "cpu_info", "halt", "resume", "step", "wait_stopped", "reset_halt",
        "enter_smm", "leave_smm", "read_registers", "write_register", "search_registers", "read_memory", "write_memory",
        "translate", "flush_caches", "flush_tlb", "read_msr", "write_msr", "read_io", "write_io", "set_breakpoint",
        "clear_breakpoint", "list_breakpoints", "pci_read", "pci_write", "pci_list", "cache_array_list",
        "cache_array_read", "cache_array_write",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheToolsAreThoseOfTheAdr_EachWithADescription()
    {
        await using var server = await ServerAsync(new McpRig());

        var tools = await server.Client.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(Expected.Order(StringComparer.Ordinal), tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description), t.Name));
        Assert.Contains("swallows CF8/CFC", tools.Single(t => t.Name == "pci_write").Description);
        Assert.Contains("halt first", server.Client.ServerInstructions);
    }

    [Fact]
    public async Task AToolAnswersText()
    {
        await using var server = await ServerAsync(new McpRig());

        var result = await server.Client.CallToolAsync("read_registers", new Dictionary<string, object?> { ["names"] = new[] { "rAX" } },
            cancellationToken: Ct);

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("Gpr:rAX = 00000000\n", Text(result));
    }

    [Fact]
    public async Task ASessionErrorIsAToolErrorWithItsMessage()
    {
        await using var server = await ServerAsync(new McpRig());

        var result = await server.Client.CallToolAsync("read_registers", new Dictionary<string, object?> { ["names"] = new[] { "SYS_CFG" } },
            cancellationToken: Ct);

        Assert.True(result.IsError);
        Assert.Contains("SYS_CFG is in several kinds", Text(result));
    }

    [Fact]
    public async Task AJsonNumberWhereHexIsExpected_IsRefused()
    {
        await using var server = await ServerAsync(new McpRig());

        var result = await server.Client.CallToolAsync("read_msr", new Dictionary<string, object?> { ["msr"] = 16 }, cancellationToken: Ct);

        Assert.True(result.IsError);
    }

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

    private static async Task<Server> ServerAsync(McpRig rig)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
        services.AddSingleton(rig.Host);
        services.AddMcpServer(o => o.ServerInstructions = ServerInstructions.Text)
            .WithStreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream())
            .WithToolsFromAssembly(typeof(SessionHost).Assembly);

        var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<McpServer>().RunAsync(Ct);
        var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), cancellationToken: Ct);

        return new Server(rig, client, provider);
    }

    private sealed record Server(McpRig Rig, McpClient Client, ServiceProvider Provider) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await Provider.DisposeAsync();
            await Rig.DisposeAsync();
        }
    }
}
