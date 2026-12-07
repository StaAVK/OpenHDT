using ModelContextProtocol;
using OpenHdt.Mcp.Memory;
using OpenHdt.Mcp.Ports;

namespace OpenHdt.Mcp.Tests.Memory;

/// <summary>Memory, MSRs and ports as tools.</summary>
public sealed class MemoryToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadMemory_LinearInRealModeIsPhysical_ADump()
    {
        await using var rig = new McpRig();
        rig.Model.WriteMemory(0x1000, "OK"u8);

        var dump = await new MemoryTools(rig.Host).ReadAsync("0x1000", 2, ct: Ct);

        Assert.Equal("00001000  4F 4B" + new string(' ', 3 * 14 + 2) + "OK\n", dump);
    }

    [Fact]
    public async Task Translate_PagingOff_SaysSo()
    {
        await using var rig = new McpRig();

        var answer = await new MemoryTools(rig.Host).TranslateAsync("2000", ct: Ct);

        Assert.Equal("linear 00002000 -> physical 00002000, paging off", answer);
    }

    [Fact]
    public async Task WriteMemory_Physical_LandsInMemory()
    {
        await using var rig = new McpRig();

        var answer = await new MemoryTools(rig.Host).WriteAsync("2000", "90 cc", "physical", ct: Ct);

        Assert.Equal("2 byte(s) written at 00002000", answer);
        Assert.Equal(0xCC90UL, rig.Model.ReadMemory(0x2000, 2));
    }

    [Fact]
    public async Task DestWithoutCache_OrCacheWithoutDest_AreToolErrors()
    {
        await using var rig = new McpRig();
        var tools = new MemoryTools(rig.Host);

        await Assert.ThrowsAsync<McpException>(() => tools.ReadAsync("1000", 1, dest: "dram", ct: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.WriteAsync("1000", "90", cache: "wb", ct: Ct));
        Assert.Equal(0, rig.Adapters);
    }

    [Fact]
    public async Task ReadMemory_WithoutDestAndCache_TheRomByTheMap()
    {
        await using var rig = new McpRig();
        rig.Model.WriteMemory(0xFFFF_FFF0, [0xEA, 0x5B]);

        var dump = await new MemoryTools(rig.Host).ReadAsync("FFFFFFF0", 2, "physical", ct: Ct);

        Assert.StartsWith("FFFFFFF0  EA 5B", dump, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BadSpaceLengthOrAddress_AreToolErrors()
    {
        await using var rig = new McpRig();
        var tools = new MemoryTools(rig.Host);

        await Assert.ThrowsAsync<McpException>(() => tools.ReadAsync("0", 0, ct: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.ReadAsync("0", 1, "virtual", ct: Ct));
        Assert.Equal(0, rig.Adapters);
    }

    [Fact]
    public async Task ALinearAddressAbove32Bits_OutsideLongMode_IsAToolError()
    {
        // only the CPU tells whether long mode allows 64 bits, so the refusal comes after CR0, CR4 are read
        await using var rig = new McpRig();

        await Assert.ThrowsAsync<McpException>(() => new MemoryTools(rig.Host).ReadAsync("1_0000_0000", 1, ct: Ct));
    }

    [Fact]
    public async Task Msr_WriteThenRead_SixteenDigits()
    {
        await using var rig = new McpRig();
        var tools = new PortTools(rig.Host);

        Assert.Equal("MSR C0010010 = 0000000000060600", await tools.WriteMsrAsync("C0010010", "60600", ct: Ct));
        Assert.Equal("MSR C0010010 = 0000000000060600", await tools.ReadMsrAsync("0xC001_0010", ct: Ct));
    }

    [Fact]
    public async Task Io_DigitsOfTheSize()
    {
        await using var rig = new McpRig();
        rig.Model.IoRead = (port, bytes) => port == 0x80 ? 0x5AUL : 0xFFFFUL;

        Assert.Equal("port 0080 = 5A", await new PortTools(rig.Host).ReadIoAsync("80", ct: Ct));
        Assert.Equal("port 0070 = FFFF", await new PortTools(rig.Host).ReadIoAsync("70", 2, ct: Ct));
    }
}
