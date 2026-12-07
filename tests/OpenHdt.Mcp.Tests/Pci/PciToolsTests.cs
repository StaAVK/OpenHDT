using ModelContextProtocol;
using OpenHdt.Mcp.Pci;
using OpenHdt.Session.Pci;

namespace OpenHdt.Mcp.Tests.Pci;

/// <summary>The PCI configuration space as tools.</summary>
public sealed class PciToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("0:1.1", 0, 1, 1)]
    [InlineData("1.1", 0, 1, 1)]
    [InlineData("2:1F.7", 2, 0x1F, 7)]
    public void Functions_BusMayBeLeftOut(string text, int bus, int device, int function)
    {
        Assert.Equal(new PciAddress(bus, device, function), PciFunctions.Parse(text));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0:1:1.1")]
    [InlineData("0:x.1")]
    public void NotAFunction_IsAToolError(string text)
    {
        Assert.Throws<McpException>(() => PciFunctions.Parse(text));
    }

    [Fact]
    public async Task List_FunctionsBehindAMultiFunctionDeviceOnly()
    {
        await using var rig = new McpRig();
        Identify(rig.Pci.Add(0, 0, 0), 0x1022, 0x700C, 0x06_0000, multi: false);
        Identify(rig.Pci.Add(0, 0, 1), 0x1022, 0x700D, 0x06_0400, multi: false);
        Identify(rig.Pci.Add(0, 7, 0), 0x1022, 0x7410, 0x06_0100, multi: true);
        Identify(rig.Pci.Add(0, 7, 3), 0x1022, 0x7413, 0x06_8000, multi: false);

        var list = await new PciTools(rig.Host).ListAsync(ct: Ct);

        Assert.Equal("00:00.0 1022:700C class 060000\n00:07.0 1022:7410 class 060100\n00:07.3 1022:7413 class 068000\n", list);
    }

    [Fact]
    public async Task Read_ARange_OrTheWholeSpace()
    {
        await using var rig = new McpRig();
        var bytes = rig.Pci.Add(0, 1, 0);
        var tools = new PciTools(rig.Host);

        Assert.StartsWith($"00:01.0\n04  {bytes[4]:X2} {bytes[5]:X2} ", await tools.ReadAsync("1.0", "4", 2, Ct));

        var dump = (await tools.ReadAsync("1.0", ct: Ct)).Split('\n');
        Assert.Equal("00:01.0", dump[0]);
        Assert.StartsWith($"00  {bytes[0]:X2} {bytes[1]:X2}", dump[1]);
        Assert.StartsWith("F0  ", dump[16]);
    }

    [Fact]
    public async Task Write_BytesInTheOrderOfTheSpace()
    {
        await using var rig = new McpRig();
        var bytes = rig.Pci.Add(0, 1, 0);

        Assert.Equal("00:01.0 +04: 2 byte(s) written", await new PciTools(rig.Host).WriteAsync("1.0", "4", "0701", Ct));

        Assert.Equal(0x0107, BitConverter.ToUInt16(bytes, 0x04));
    }

    private static void Identify(byte[] config, ushort vendor, ushort device, uint @class, bool multi)
    {
        BitConverter.GetBytes(vendor).CopyTo(config, 0);
        BitConverter.GetBytes(device).CopyTo(config, 2);
        BitConverter.GetBytes(@class << 8).CopyTo(config, 8);
        config[0x0E] = (byte)(multi ? 0x80 : 0);
    }
}
