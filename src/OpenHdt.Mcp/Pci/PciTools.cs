using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Session;
using OpenHdt.Session.Pci;

namespace OpenHdt.Mcp.Pci;

/// <summary>The PCI configuration space through CF8/CFC as tools.</summary>
[McpServerToolType]
internal sealed class PciTools(SessionHost host)
{
    private const int Devices = 32;
    private const int Functions = 8;
    private const int ConfigBytes = 256;
    private const int HeaderType = 0x0E;
    private const int MultiFunction = 0x80;
    private const uint NoFunction = 0xFFFF;

    [McpServerTool(Name = "pci_read")]
    [Description("Read bytes of the PCI configuration space through ports CF8/CFC (halted CPU; CF8 is put back), any " +
        "range of 0..FF; by default the 256 bytes of the header, as lspci -xxx.")]
    public Task<string> ReadAsync([Description("function: b:d.f or d.f, hex (\"0:1.1\")")] string address,
        [Description("first byte, hex string")] string start = "0",
        [Description("bytes, 1..256")] int length = ConfigBytes, CancellationToken ct = default)
    {
        var function = PciFunctions.Parse(address);
        int from = (int)Hex.ParseUInt32(start, "start");

        return host.RunAsync(async (session, c) =>
            $"{function}\n{HexDump.Format((ulong)from, await session.Pci.ReadAsync(function, from, length, c), 2)}", ct);
    }

    [McpServerTool(Name = "pci_write")]
    [Description("Write bytes of the PCI configuration space (halted CPU), in aligned accesses of 4, 2 and 1 bytes; no " +
        "other byte is touched. It changes the board. Do not write the I/O base/limit (+1C) of a PCI bridge without need: " +
        "a window on ports 0..FFF swallows CF8/CFC, PCI stops working (CF8 does not take the write), and only " +
        "reset_halt kind=board helps.")]
    public Task<string> WriteAsync([Description("function: b:d.f or d.f, hex")] string address,
        [Description("first byte, hex string")] string start,
        [Description("bytes in configuration space order as hex, e.g. \"0701\" for 0107 at a 16-bit register")] string data,
        CancellationToken ct = default)
    {
        var function = PciFunctions.Parse(address);
        int from = (int)Hex.ParseUInt32(start, "start");
        var bytes = Hex.ParseBytes(data);

        return host.RunAsync(async (session, c) =>
        {
            await session.Pci.WriteAsync(function, from, bytes, c);

            return $"{function} +{from:X2}: {bytes.Length} byte(s) written";
        }, ct);
    }

    [McpServerTool(Name = "pci_list")]
    [Description("The functions on a PCI bus (halted CPU): vendor:device and class.")]
    public Task<string> ListAsync([Description("bus, 0..255")] int bus = 0, CancellationToken ct = default)
    {
        if (bus is < 0 or > 255)
            throw new McpException($"bus: {bus} is out of 0..255");

        return host.RunAsync(async (session, c) =>
        {
            var text = new StringBuilder();
            for (int device = 0; device < Devices; device++)
            {
                var first = new PciAddress(bus, device, 0);
                if (!await AppendAsync(session, first, text, c))
                    continue;

                // functions 1..7 only behind a multi-function device
                if (((await session.Pci.ReadAsync(first, HeaderType, 1, c))[0] & MultiFunction) == 0)
                    continue;

                for (int function = 1; function < Functions; function++)
                    await AppendAsync(session, new PciAddress(bus, device, function), text, c);
            }

            return text.Length == 0 ? $"no functions on bus {bus:X2}" : text.ToString();
        }, ct);
    }

    /// <summary>A line for the function; false when nothing answers there (vendor FFFF).</summary>
    private static async ValueTask<bool> AppendAsync(IHdtSession session, PciAddress at, StringBuilder text, CancellationToken ct)
    {
        // vendor and device at 0, revision and class at 8
        var header = await session.Pci.ReadAsync(at, 0, 12, ct);
        ushort vendor = BitConverter.ToUInt16(header, 0);
        if (vendor == NoFunction)
            return false;

        uint revision = BitConverter.ToUInt32(header, 8);
        text.Append($"{at} {vendor:X4}:{BitConverter.ToUInt16(header, 2):X4} class {revision >> 8:X6}\n");

        return true;
    }
}
