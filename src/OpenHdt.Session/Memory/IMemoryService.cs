using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Memory.Map;

namespace OpenHdt.Session.Memory;

/// <summary>
/// Memory by linear and by physical address. Without a PHYS_TYPE an access goes by the memory map of the core
/// (<see cref="MapAsync"/>): where the CPU itself reads, by its MTRRs, IORRs, SMM, APIC, TOP_MEM; each page of 4 KiB of
/// the range with its own PHYS_TYPE. With one, the PHYS_TYPE is the caller's, the same for the whole call, and nothing
/// is refused. The page tables are read by the map. Nothing is flushed before an access: DRAM goes write-back, which sees
/// what the CPU holds in its cache (K8 DH_E6, 2026-11-24) [H]. A write flushes nothing either, and no cache mode reaches
/// the TLB, so after writing page tables the caller flushes it with <see cref="FlushTlbAsync"/>, as software does with
/// INVLPG.
/// A linear address is 32 bits outside long mode and canonical in it (bits 63:47 equal), for the first and the last byte
/// of a range alike; otherwise <see cref="ArgumentOutOfRangeException"/>.
/// <c>cores</c>: null is core 0. A linear address goes by the page tables and the map of one core, and every access
/// through the cache of one core; a physical write and the flushes may go to all cores, a write by the map to all cores
/// goes by the map of core 0.
/// </summary>
public interface IMemoryService
{
    /// <summary>Where the CPU itself reads at a physical address, and the PHYS_TYPE an access by the map takes there.</summary>
    ValueTask<MemoryRegion> MapAsync(ulong physical, CoreSelection? cores = null, CancellationToken ct = default);

    /// <exception cref="PageNotPresentException">A page of the range is not present; nothing is read.</exception>
    ValueTask<byte[]> ReadLinearAsync(ulong linear, int length, CoreSelection? cores = null, CancellationToken ct = default);

    /// <exception cref="PageNotPresentException">A page of the range is not present; nothing is written.</exception>
    ValueTask WriteLinearAsync(ulong linear, ReadOnlyMemory<byte> data, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask<byte[]> ReadPhysicalAsync(ulong physical, int length, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WritePhysicalAsync(ulong physical, ReadOnlyMemory<byte> data, CoreSelection? cores = null, CancellationToken ct = default);

    /// <exception cref="PageNotPresentException">A page of the range is not present; nothing is read.</exception>
    ValueTask<byte[]> ReadLinearAsync(HdtPhysType physType, ulong linear, int length, CoreSelection? cores = null,
        CancellationToken ct = default);

    /// <exception cref="PageNotPresentException">A page of the range is not present; nothing is written.</exception>
    ValueTask WriteLinearAsync(HdtPhysType physType, ulong linear, ReadOnlyMemory<byte> data, CoreSelection? cores = null,
        CancellationToken ct = default);

    ValueTask<byte[]> ReadPhysicalAsync(HdtPhysType physType, ulong physical, int length, CoreSelection? cores = null,
        CancellationToken ct = default);

    ValueTask WritePhysicalAsync(HdtPhysType physType, ulong physical, ReadOnlyMemory<byte> data, CoreSelection? cores = null,
        CancellationToken ct = default);

    /// <summary>With paging off the linear address is the physical one, in a page of 4 GiB; A20 is not considered.</summary>
    /// <exception cref="PageNotPresentException">An entry on the way has P clear.</exception>
    /// <exception cref="NotSupportedException">A table or the page is beyond the physical address bits HDT of the CPU
    /// reaches (32 on K7, 40 on K8), or a page of 1 GiB in long mode.</exception>
    ValueTask<PageTranslation> TranslateAsync(ulong linear, CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>WBINVD: busy first, then ready, waited for by the core [H]. It throws away what the BIOS keeps in
    /// cache-as-RAM early in POST.</summary>
    ValueTask FlushCachesAsync(CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask FlushTlbAsync(CoreSelection? cores = null, CancellationToken ct = default);
}
