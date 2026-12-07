using ModelContextProtocol;
using OpenHdt.Mcp.CacheArrays;

namespace OpenHdt.Mcp.Tests.CacheArrays;

/// <summary>Cache arrays as tools over a model of the arrays behind MSRs.</summary>
public sealed class CacheArrayToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_TheShapeOfEachArray()
    {
        await using var rig = new McpRig();

        Assert.Equal("DCache Tag B Array  id 1  ways 2  indexes 512  banks 1  data 64 bit  keep_check_bits\n",
            await new CacheArrayTools(rig.Host).ListAsync(Ct));
    }

    [Fact]
    public async Task WriteThenRead_ByFields()
    {
        await using var rig = new McpRig();
        var tools = new CacheArrayTools(rig.Host);

        var written = await tools.WriteAsync(McpRig.TagArray, 1, 0x1A5, "F_DC00_0004", ct: Ct);
        var read = await tools.ReadAsync(McpRig.TagArray, 0x1A5, way: 1, ct: Ct);

        Assert.Equal("way 1 index 421 bank 0\nwritten    0000000FDC000004\nread back  0000000FDC000004  V=1 Tag=FDC000", written);
        Assert.Equal("way 1 index 421 bank 0  0000000FDC000004  V=1 Tag=FDC000\n", read);
    }

    [Fact]
    public async Task Read_AllWaysOfEachIndex_AtMost4096Elements()
    {
        await using var rig = new McpRig();
        var tools = new CacheArrayTools(rig.Host);

        Assert.Equal(4, (await tools.ReadAsync(McpRig.TagArray, 0, 2, ct: Ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        await Assert.ThrowsAsync<McpException>(() => tools.ReadAsync(McpRig.TagArray, 0, 2049, ct: Ct));
    }

    [Fact]
    public async Task AnUnknownArray_IsAToolError()
    {
        await using var rig = new McpRig();

        var error = await Assert.ThrowsAsync<McpException>(() => new CacheArrayTools(rig.Host).ReadAsync("L2 Data", ct: Ct));

        Assert.Equal("no cache array L2 Data", error.Message);
    }
}
