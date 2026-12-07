using System.Net;
using OpenHdt.Adapters.Settings;
using OpenHdt.Database.Repositories;
using OpenHdt.Gdb.Hosting;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Target;
using OpenHdt.Session;

// The GDB server of OpenHDT: RSP over TCP, by default on 127.0.0.1:3333, so that no other machine reaches the bench
// unless asked. The register database (OPENHDT_DB, otherwise the one next to the server) and the adapter settings
// (openhdt.json next to the server) are read at the start, so that a broken one shows before the first client.
// Usage: openhdt-gdb [--listen host:port] [--pc-mode linear|raw] [--arch auto|i386|x86-64] [--trace]
const string Usage = "usage: openhdt-gdb [--listen host:port] [--pc-mode linear|raw] [--arch auto|i386|x86-64] [--trace]";
var endpoint = new IPEndPoint(IPAddress.Loopback, 3333);
var pcMode = GdbPcMode.Linear;
var architecture = GdbArchitecture.Auto;
bool trace = false;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--listen" when i + 1 < args.Length && IPEndPoint.TryParse(args[i + 1], out var parsed):
            endpoint = parsed;
            i++;

            break;
        case "--pc-mode" when i + 1 < args.Length && args[i + 1] is "linear" or "raw":
            pcMode = args[i + 1] == "raw" ? GdbPcMode.Raw : GdbPcMode.Linear;
            i++;

            break;
        case "--arch" when i + 1 < args.Length && args[i + 1] is "auto" or "i386" or "x86-64":
            architecture = args[i + 1] switch
            {
                "i386" => GdbArchitecture.I386,
                "x86-64" => GdbArchitecture.X64,
                _ => GdbArchitecture.Auto,
            };
            i++;

            break;
        case "--trace":
            trace = true;

            break;
        default:
            Console.Error.WriteLine($"openhdt-gdb: unknown argument '{args[i]}'; {Usage}");

            return 2;
    }
}

var path = RegisterRepository.DefaultPath;
if (!File.Exists(path))
{
    Console.Error.WriteLine($"openhdt-gdb: register database '{path}' does not exist");

    return 1;
}

var options = new HdtSessionOptions { Adapter = AdapterSettings.LoadAdapter(), Database = RegisterRepository.Open(path) };

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

var server = new GdbServer(options, endpoint, trace, line => Console.Error.WriteLine($"openhdt-gdb: {line}"), pcMode,
    architecture);
try
{
    server.Start();
}
catch (System.Net.Sockets.SocketException e)
{
    // another server on the port, most likely an openhdt-gdb left running
    Console.Error.WriteLine($"openhdt-gdb: cannot listen on {endpoint}: {e.Message}");

    return 1;
}
await server.RunAsync(stop.Token);

return 0;
