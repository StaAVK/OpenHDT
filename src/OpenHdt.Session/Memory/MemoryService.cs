using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Memory.Map;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Memory;

/// <summary>
/// Through the CPU of the lease; the paging state by CR0, CR3, CR4, EFER of one core and the bits of x86.
/// </summary>
internal sealed class MemoryService(Func<CoreSelection, IHdtCpu> cpus, IRegisterService registers, CacheModeSwitcher memory,
    MemoryMap map, CoreRoster roster, int physicalAddressBits) : IMemoryService
{
    private const ulong FourGiB = 1UL << 32;

    private readonly PageWalker _walker = new(memory, map, physicalAddressBits);

    public async ValueTask<MemoryRegion> MapAsync(ulong physical, CoreSelection? cores = null, CancellationToken ct = default) =>
        await map.RegionAsync(await roster.OneAsync(cores, ct), physical, ct);

    public async ValueTask<byte[]> ReadLinearAsync(ulong linear, int length, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var core = await roster.OneAsync(cores, ct);

        return await ReadPiecesAsync(core, await ByMapAsync(core, await ResolveAsync(core, linear, length, ct), ct), length, ct);
    }

    public async ValueTask WriteLinearAsync(ulong linear, ReadOnlyMemory<byte> data, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var core = await roster.OneAsync(cores, ct);
        await WritePiecesAsync(core, await ByMapAsync(core, await ResolveAsync(core, linear, data.Length, ct), ct), data, ct);
    }

    public async ValueTask<byte[]> ReadPhysicalAsync(ulong physical, int length, CoreSelection? cores = null, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var core = await roster.OneAsync(cores, ct);

        return await ReadPiecesAsync(core, await ByMapAsync(core, [(physical, length)], ct), length, ct);
    }

    public async ValueTask WritePhysicalAsync(ulong physical, ReadOnlyMemory<byte> data, CoreSelection? cores = null,
        CancellationToken ct = default)
    {
        var target = await roster.OneOrAllAsync(cores, ct);
        // every core shares the memory; the map of core 0 stands for them
        var mapCore = target.IsAll ? CoreSelection.Single(0) : target;
        await WritePiecesAsync(target, await ByMapAsync(mapCore, [(physical, data.Length)], ct), data, ct);
    }

    public async ValueTask<byte[]> ReadLinearAsync(HdtPhysType physType, ulong linear, int length, CoreSelection? cores = null,
        CancellationToken ct = default)
    {
        var core = await roster.OneAsync(cores, ct);
        var runs = await ResolveAsync(core, linear, length, ct);
        var result = new byte[length];
        int done = 0;

        foreach (var (physical, count) in runs)
        {
            var part = await memory.ReadAsync(core, physType, physical, count, ct);
            part.CopyTo(result, done);
            done += count;
        }

        return result;
    }

    public async ValueTask WriteLinearAsync(HdtPhysType physType, ulong linear, ReadOnlyMemory<byte> data, CoreSelection? cores = null,
        CancellationToken ct = default)
    {
        var core = await roster.OneAsync(cores, ct);
        var runs = await ResolveAsync(core, linear, data.Length, ct);
        int done = 0;

        foreach (var (physical, count) in runs)
        {
            await memory.WriteAsync(core, physType, physical, data.Slice(done, count), ct);
            done += count;
        }
    }

    public async ValueTask<byte[]> ReadPhysicalAsync(HdtPhysType physType, ulong physical, int length, CoreSelection? cores = null,
        CancellationToken ct = default) =>
        await memory.ReadAsync(await roster.OneAsync(cores, ct), physType, physical, length, ct);

    public async ValueTask WritePhysicalAsync(HdtPhysType physType, ulong physical, ReadOnlyMemory<byte> data,
        CoreSelection? cores = null, CancellationToken ct = default) =>
        await memory.WriteAsync(await roster.OneOrAllAsync(cores, ct), physType, physical, data, ct);

    public async ValueTask<PageTranslation> TranslateAsync(ulong linear, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var state = await PagingAsync(await roster.OneAsync(cores, ct), ct);
        CheckRange(state, linear, 1);

        return await _walker.TranslateAsync(state, linear, ct);
    }

    public async ValueTask FlushCachesAsync(CoreSelection? cores = null, CancellationToken ct = default) =>
        await cpus(await roster.OneOrAllAsync(cores, ct)).MiscAsync(HdtMiscKind.Wbinvd, ct);

    public async ValueTask FlushTlbAsync(CoreSelection? cores = null, CancellationToken ct = default) =>
        await cpus(await roster.OneOrAllAsync(cores, ct)).MiscAsync(HdtMiscKind.FlushTlb, ct);

    // every piece of a page of 4 KiB with its PHYS_TYPE by the map, the neighbours of one PHYS_TYPE joined; the whole range
    // is mapped before any exchange
    private async ValueTask<List<(ulong Physical, int Count, HdtPhysType Type)>> ByMapAsync(CoreSelection core,
        IEnumerable<(ulong Physical, int Count)> runs, CancellationToken ct)
    {
        var pieces = new List<(ulong Physical, int Count, HdtPhysType Type)>();
        foreach (var (physical, count) in runs)
        {
            ulong at = physical;
            ulong end = physical + (ulong)count;
            while (at < end)
            {
                var region = await map.RegionAsync(core, at, ct);
                int part = (int)(Math.Min(region.End, end) - at);
                if (pieces.Count > 0 && pieces[^1] is var last && last.Type == region.PhysType
                    && last.Physical + (ulong)last.Count == at)
                    pieces[^1] = (last.Physical, last.Count + part, last.Type);
                else
                    pieces.Add((at, part, region.PhysType));

                at += (ulong)part;
            }
        }

        return pieces;
    }

    private async ValueTask<byte[]> ReadPiecesAsync(CoreSelection core, List<(ulong Physical, int Count, HdtPhysType Type)> pieces,
        int length, CancellationToken ct)
    {
        var result = new byte[length];
        int done = 0;
        foreach (var (physical, count, type) in pieces)
        {
            var part = await memory.ReadAsync(core, type, physical, count, ct);
            part.CopyTo(result, done);
            done += count;
        }

        return result;
    }

    private async ValueTask WritePiecesAsync(CoreSelection cores, List<(ulong Physical, int Count, HdtPhysType Type)> pieces,
        ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        int done = 0;
        foreach (var (physical, count, type) in pieces)
        {
            await memory.WriteAsync(cores, type, physical, data.Slice(done, count), ct);
            done += count;
        }
    }

    // the whole range is translated before any exchange with memory: a page not present anywhere refuses the call
    private async ValueTask<List<(ulong Physical, int Count)>> ResolveAsync(CoreSelection core, ulong linear, int length, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        var state = await PagingAsync(core, ct);
        CheckRange(state, linear, length);
        var runs = new List<(ulong, int)>();
        ulong at = linear;
        ulong end = linear + (ulong)length;

        while (at < end)
        {
            var page = await _walker.TranslateAsync(state, at, ct);
            ulong room = page.PageSize - (at & (page.PageSize - 1));
            int count = (int)Math.Min(room, end - at);
            runs.Add((page.Physical, count));
            at += (ulong)count;
        }

        return runs;
    }

    private async ValueTask<PagingState> PagingAsync(CoreSelection core, CancellationToken ct)
    {
        var cr0 = await registers.ReadSrbAsync(ContextNames.Cr0, core, ct);
        var cr4 = await registers.ReadSrbAsync(ContextNames.Cr4, core, ct);
        bool paging = cr0[X86Bits.Cr0Pe] && cr0[X86Bits.Cr0Pg];
        bool pae = cr4[X86Bits.Cr4Pae];
        ulong cr3 = paging ? (await registers.ReadSrbAsync(ContextNames.Cr3, core, ct)).ToUInt64() : 0;

        // long mode needs paging and PAE, so EFER is read only then
        bool longMode = paging && pae && (await registers.ReadMsrAsync(ContextNames.Efer, core, ct))[X86Bits.EferLma];

        return new PagingState(core, paging, cr4[X86Bits.Cr4Pse], pae, longMode, cr3);
    }

    /// <summary>32 bits outside long mode; in it the first and the last byte canonical, bits 63:47 equal.</summary>
    private static void CheckRange(PagingState state, ulong linear, int length)
    {
        ulong last = linear + (ulong)Math.Max(length, 1) - 1;
        if (state.LongMode)
        {
            if (last < linear || !Canonical(linear) || !Canonical(last))
                throw new ArgumentOutOfRangeException(nameof(linear), $"{Bytes(length)} from {linear:X16} {(length == 1 ? "is" : "are")} not canonical");

            return;
        }

        if (linear + (ulong)length > FourGiB || linear >= FourGiB)
            throw new ArgumentOutOfRangeException(nameof(linear), $"{Bytes(length)} from {linear:X} {(length == 1 ? "goes" : "go")} beyond 32 bits outside long mode");
    }

    private static bool Canonical(ulong linear) => (long)linear >> 47 is 0 or -1;

    private static string Bytes(int length) => length == 1 ? "1 byte" : $"{length} bytes";
}
