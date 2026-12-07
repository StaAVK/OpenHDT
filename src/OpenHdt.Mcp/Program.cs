using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenHdt.Adapters.Settings;
using OpenHdt.Database.Repositories;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Session;

// The MCP server of OpenHDT on stdio: only protocol messages go to stdout, the log goes to stderr. The
// register database (OPENHDT_DB, otherwise the one next to the server) and the adapter settings (openhdt.json next to
// the server) are both read at the start, so that a broken one shows before the first tool. The adapter is taken by
// the first tool.
var path = RegisterRepository.DefaultPath;
if (!File.Exists(path))
{
    Console.Error.WriteLine($"openhdt-mcp: register database '{path}' does not exist");

    return 1;
}

var adapter = AdapterSettings.LoadAdapter();
var database = RegisterRepository.Open(path);

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton(_ => new SessionHost(new HdtSessionOptions { Adapter = adapter, Database = database }));
builder.Services.AddMcpServer(o => o.ServerInstructions = ServerInstructions.Text).WithStdioServerTransport().WithToolsFromAssembly();

await builder.Build().RunAsync();

return 0;
