using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Session.Memory;

namespace OpenHdt.Mcp.Memory;

/// <summary>Linear and physical memory, page walk, flushes as tools.</summary>
[McpServerToolType]
internal sealed class MemoryTools(SessionHost host)
{
    private const int MaxLength = 65536;

    private const ulong FourGiB = 1UL << 32;

    private const string DestHelp = "omitted with cache: by the memory map; dram: the memory controller by the address " +
        "map; io: the I/O side, the firmware ROM under its shadow at F0000, devices";

    private const string CacheHelp = "omitted with dest: by the memory map; cache mode: wb, uc, wc, cd, wt, wp, uc-";

    private const string PhysTypeHelp = "Without dest and cache memory goes by the memory map, page by page, where the " +
        "CPU itself reads (MTRRs, IORRs, SMM, APIC, TOP_MEM): DRAM write-back, the ROM and devices over I/O uncached, " +
        "everything over I/O while the MTRRs are off early in POST. dest and cache together make a PHYS_TYPE of your own " +
        "for the whole range: dram+wb sees and writes what the CPU sees, its cache included; uc reads DRAM itself, past " +
        "the caches. Some values hang the CPU until a board reset: io+cd, a write with dram+uc-, a cacheable (wb, wt, " +
        "wp) read of the firmware ROM or of devices; use uc for them.";

    [McpServerTool(Name = "read_memory")]
    [Description("Read memory of a halted CPU: a hex dump. Addresses are linear by default (in real mode " +
        "segment*16+offset, through the page tables when paging is on; 32 bits, in long mode 64 bits canonical); " +
        "space=physical for physical ones. " + PhysTypeHelp)]
    public Task<string> ReadAsync([Description("address, hex string")] string address,
        [Description("bytes, 1..65536")] int length,
        [Description("linear (default) or physical")] string space = "linear",
        [Description(DestHelp)] string? dest = null,
        [Description(CacheHelp)] string? cache = null,
        [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        if (length is < 1 or > MaxLength)
            throw new McpException($"length: {length} is out of 1..{MaxLength}");

        var (start, linear) = Address(address, space);
        var physType = PhysType(dest, cache);

        return host.RunAsync(async (session, c) =>
        {
            var cores = CoreArgument.Parse(core);
            var data = (linear, physType) switch
            {
                (true, { } type) => await session.Memory.ReadLinearAsync(type, start, length, cores, c),
                (true, null) => await session.Memory.ReadLinearAsync(start, length, cores, c),
                (false, { } type) => await session.Memory.ReadPhysicalAsync(type, start, length, cores, c),
                (false, null) => await session.Memory.ReadPhysicalAsync(start, length, cores, c),
            };

            return HexDump.Format(start, data);
        }, ct);
    }

    [McpServerTool(Name = "write_memory")]
    [Description("Write bytes to memory of a halted CPU (address, dest and cache as read_memory); the TLB is not " +
        "flushed: after writing page tables call flush_tlb. " + PhysTypeHelp)]
    public Task<string> WriteAsync([Description("address, hex string")] string address,
        [Description("bytes in memory order as hex, e.g. \"90cc\"")] string data,
        [Description("linear (default) or physical")] string space = "linear",
        [Description(DestHelp)] string? dest = null,
        [Description(CacheHelp)] string? cache = null, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        var (start, linear) = Address(address, space);
        var physType = PhysType(dest, cache);
        var bytes = Hex.ParseBytes(data);

        return host.RunAsync(async (session, c) =>
        {
            var cores = CoreArgument.Parse(core);
            switch (linear, physType)
            {
                case (true, { } type):
                    await session.Memory.WriteLinearAsync(type, start, bytes, cores, c);
                    break;
                case (true, null):
                    await session.Memory.WriteLinearAsync(start, bytes, cores, c);
                    break;
                case (false, { } type):
                    await session.Memory.WritePhysicalAsync(type, start, bytes, cores, c);
                    break;
                default:
                    await session.Memory.WritePhysicalAsync(start, bytes, cores, c);
                    break;
            }

            return $"{bytes.Length} byte(s) written at {Hex.Address(start)}";
        }, ct);
    }

    [McpServerTool(Name = "translate")]
    [Description("A linear address to the physical one by the page tables of the halted CPU. The tables are read " +
        "by the memory map, from DRAM write-back, as the CPU sees them.")]
    public Task<string> TranslateAsync([Description("linear address, hex string")] string address, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        ulong linear = Hex.Parse(address, "address");

        return host.RunAsync(async (session, c) =>
        {
            var page = await session.Memory.TranslateAsync(linear, CoreArgument.Parse(core), c);

            // with paging off the service gives the whole 4 GiB as one page: no page of x86 is that big
            return page.PageSize == FourGiB
                ? $"linear {Hex.Address(linear)} -> physical {Hex.Address(page.Physical)}, paging off"
                : $"linear {Hex.Address(linear)} -> physical {Hex.Address(page.Physical)}, page of {page.PageSize / 1024} KiB";
        }, ct);
    }

    [McpServerTool(Name = "flush_caches")]
    [Description("Write back and invalidate the caches of the halted CPU (WBINVD), so that DRAM itself holds what the " +
        "CPU wrote (read_memory with cache=uc reads DRAM past the caches). Not in cache-as-RAM early in POST: it throws " +
        "the BIOS stack away.")]
    public Task<string> FlushCachesAsync([Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default) => host.RunAsync(async (session, c) =>
    {
        await session.Memory.FlushCachesAsync(CoreArgument.Parse(core), c);

        return "caches flushed";
    }, ct);

    [McpServerTool(Name = "flush_tlb")]
    [Description("Flush the TLB of the halted CPU.")]
    public Task<string> FlushTlbAsync([Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default) => host.RunAsync(async (session, c) =>
    {
        await session.Memory.FlushTlbAsync(CoreArgument.Parse(core), c);

        return "TLB flushed";
    }, ct);

    private static (ulong Start, bool Linear) Address(string address, string space)
    {
        bool linear = Choice.Parse(space, "space", ("linear", true), ("physical", false));

        // a linear address may be 64 bits: the memory service knows whether long mode allows it
        return (Hex.Parse(address, "address"), linear);
    }

    // null: by the memory map
    private static HdtPhysType? PhysType(string? dest, string? cache)
    {
        if (dest is null && cache is null)
            return null;

        if (dest is null || cache is null)
            throw new McpException("dest and cache go together: both for a PHYS_TYPE of your own, neither for the memory map");

        return new HdtPhysType(
            Choice.Parse(dest, "dest", ("dram", HdtMemoryDestination.Dram), ("io", HdtMemoryDestination.Io)),
            Choice.Parse(cache, "cache", ("uc", HdtCacheMode.Uc), ("wc", HdtCacheMode.Wc), ("cd", HdtCacheMode.Cd),
                ("wt", HdtCacheMode.Wt), ("wp", HdtCacheMode.Wp), ("wb", HdtCacheMode.Wb), ("uc-", HdtCacheMode.UcMinus)));
    }
}
