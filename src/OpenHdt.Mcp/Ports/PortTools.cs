using System.ComponentModel;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;

namespace OpenHdt.Mcp.Ports;

/// <summary>MSRs and I/O ports by number (the Raw service) as tools.</summary>
[McpServerToolType]
internal sealed class PortTools(SessionHost host)
{
    [McpServerTool(Name = "read_msr")]
    [Description("Read an MSR of the halted CPU (64 bits).")]
    public Task<string> ReadMsrAsync([Description("MSR number, hex string")] string msr, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        uint number = Hex.ParseUInt32(msr, "msr");

        return host.RunAsync(async (session, c) =>
            $"MSR {number:X8} = {Hex.Format(await session.Raw.ReadMsrAsync(number, CoreArgument.Parse(core), c), 16)}", ct);
    }

    [McpServerTool(Name = "write_msr")]
    [Description("Write an MSR of the halted CPU (64 bits).")]
    public Task<string> WriteMsrAsync([Description("MSR number, hex string")] string msr, [Description("value, hex string")] string value,
        [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        uint number = Hex.ParseUInt32(msr, "msr");
        ulong data = Hex.Parse(value, "value");

        return host.RunAsync(async (session, c) =>
        {
            await session.Raw.WriteMsrAsync(number, data, CoreArgument.Parse(core), c);

            return $"MSR {number:X8} = {Hex.Format(data, 16)}";
        }, ct);
    }

    [McpServerTool(Name = "read_io")]
    [Description("Read an I/O port of the halted CPU: 1, 2 or 4 bytes.")]
    public Task<string> ReadIoAsync([Description("port, hex string")] string port, [Description("bytes: 1, 2 or 4")] int size = 1,
        [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        ushort number = Hex.ParsePort(port);

        return host.RunAsync(async (session, c) =>
            $"port {number:X4} = {Hex.Format(await session.Raw.ReadIoAsync(number, size, CoreArgument.Parse(core), c), 2 * size)}", ct);
    }

    [McpServerTool(Name = "write_io")]
    [Description("Write an I/O port of the halted CPU: 1, 2 or 4 bytes.")]
    public Task<string> WriteIoAsync([Description("port, hex string")] string port, [Description("value, hex string")] string value,
        [Description("bytes: 1, 2 or 4")] int size = 1, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        ushort number = Hex.ParsePort(port);
        uint data = Hex.ParseUInt32(value, "value");

        return host.RunAsync(async (session, c) =>
        {
            await session.Raw.WriteIoAsync(number, size, data, CoreArgument.Parse(core), c);

            return $"port {number:X4} = {Hex.Format(data, 2 * size)}";
        }, ct);
    }
}
