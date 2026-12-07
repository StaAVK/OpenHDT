using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Context;
using OpenHdt.Session.Memory.Map;

namespace OpenHdt.Session.Memory;

/// <summary>
/// Linear to physical by walking the page tables in memory: 32-bit tables with 4 KiB pages and, with PSE, 4 MiB pages;
/// PAE with 4 KiB and 2 MiB pages; long mode with four levels, 4 KiB and 2 MiB pages. The tables are read by the memory
/// map of the core: they are in DRAM, write-back. A table or a page beyond the physical address bits HDT of the CPU
/// reaches is refused.
/// </summary>
internal sealed class PageWalker(CacheModeSwitcher memory, MemoryMap map, int physicalAddressBits)
{
    private const ulong FourGiB = 1UL << 32;
    private const ulong FourMiB = 1UL << 22;
    private const ulong TwoMiB = 1UL << 21;
    private const ulong FourKiB = 1UL << 12;

    // the address in an entry of PAE: bits 35:12 on K7, 39:12 on K8 (AMD64); K7 is refused above 32 bits anyway
    private readonly ulong _paeAddress = ((1UL << Math.Max(physicalAddressBits, 36)) - 1) & ~(FourKiB - 1);
    private readonly ulong _paeTwoMiBAddress = ((1UL << Math.Max(physicalAddressBits, 36)) - 1) & ~(TwoMiB - 1);

    // the address in an entry of long mode: bits 51:12; bit 63 is NX, no address
    private const ulong LongAddress = 0x000F_FFFF_FFFF_F000;
    private const ulong LongTwoMiBAddress = 0x000F_FFFF_FFE0_0000;

    /// <param name="linear">32 bits outside long mode, canonical in it: the caller checks.</param>
    public async ValueTask<PageTranslation> TranslateAsync(PagingState state, ulong linear, CancellationToken ct)
    {
        if (!state.Paging)
            return new PageTranslation(linear, FourGiB);

        if (state.LongMode)
            return await LongModeAsync(state, linear, ct);

        return state.Pae
            ? await PaeAsync(state, (uint)linear, ct)
            : await LegacyAsync(state, (uint)linear, ct);
    }

    private async ValueTask<PageTranslation> LegacyAsync(PagingState state, uint linear, CancellationToken ct)
    {
        ulong pde = await DwordAsync(state, (state.Cr3 & 0xFFFF_F000) + (linear >> 22) * 4, ct);
        Present(pde, linear, "PDE");

        if (state.Pse && Bit(pde, X86Bits.PageSize))
            return new PageTranslation((pde & 0xFFC0_0000) | (linear & 0x3F_FFFF), FourMiB);

        ulong pte = await DwordAsync(state, (pde & 0xFFFF_F000) + ((linear >> 12) & 0x3FF) * 4, ct);
        Present(pte, linear, "PTE");

        return new PageTranslation((pte & 0xFFFF_F000) | (linear & 0xFFF), FourKiB);
    }

    private async ValueTask<PageTranslation> PaeAsync(PagingState state, uint linear, CancellationToken ct)
    {
        ulong pdpte = await QwordAsync(state, (state.Cr3 & 0xFFFF_FFE0) + (linear >> 30) * 8, ct);
        Present(pdpte, linear, "PDPTE");

        ulong pde = await QwordAsync(state, (pdpte & _paeAddress) + ((linear >> 21) & 0x1FF) * 8, ct);
        Present(pde, linear, "PDE");

        if (Bit(pde, X86Bits.PageSize))
            return new PageTranslation(Reached((pde & _paeTwoMiBAddress) | (linear & 0x1F_FFFF)), TwoMiB);

        ulong pte = await QwordAsync(state, (pde & _paeAddress) + ((linear >> 12) & 0x1FF) * 8, ct);
        Present(pte, linear, "PTE");

        return new PageTranslation(Reached((pte & _paeAddress) | (linear & 0xFFF)), FourKiB);
    }

    private async ValueTask<PageTranslation> LongModeAsync(PagingState state, ulong linear, CancellationToken ct)
    {
        ulong pml4e = await QwordAsync(state, (state.Cr3 & LongAddress) + ((linear >> 39) & 0x1FF) * 8, ct);
        Present(pml4e, linear, "PML4E");

        ulong pdpte = await QwordAsync(state, (pml4e & LongAddress) + ((linear >> 30) & 0x1FF) * 8, ct);
        Present(pdpte, linear, "PDPTE");

        // K8 has no 1 GiB pages; a later CPU that has them would need a walk of its own
        if (Bit(pdpte, X86Bits.PageSize))
            throw new NotSupportedException($"PDPTE of linear address {linear:X16} maps a page of 1 GiB");

        ulong pde = await QwordAsync(state, (pdpte & LongAddress) + ((linear >> 21) & 0x1FF) * 8, ct);
        Present(pde, linear, "PDE");

        if (Bit(pde, X86Bits.PageSize))
            return new PageTranslation(Reached((pde & LongTwoMiBAddress) | (linear & 0x1F_FFFF)), TwoMiB);

        ulong pte = await QwordAsync(state, (pde & LongAddress) + ((linear >> 12) & 0x1FF) * 8, ct);
        Present(pte, linear, "PTE");

        return new PageTranslation(Reached((pte & LongAddress) | (linear & 0xFFF)), FourKiB);
    }

    private async ValueTask<ulong> QwordAsync(PagingState state, ulong address, CancellationToken ct) =>
        BitConverter.ToUInt64(await ReadTableAsync(state, address, 8, ct));

    private async ValueTask<ulong> DwordAsync(PagingState state, ulong address, CancellationToken ct) =>
        BitConverter.ToUInt32(await ReadTableAsync(state, address, 4, ct));

    private async ValueTask<byte[]> ReadTableAsync(PagingState state, ulong address, int length, CancellationToken ct)
    {
        Reached(address + (ulong)length - 1);

        var region = await map.RegionAsync(state.Core, address, ct);

        return await memory.ReadAsync(state.Core, region.PhysType, address, length, ct);
    }

    private static void Present(ulong entry, ulong linear, string level)
    {
        if (!Bit(entry, X86Bits.PagePresent))
            throw new PageNotPresentException(linear, level);
    }

    private static bool Bit(ulong value, int bit) => (value >> bit & 1) != 0;

    private ulong Reached(ulong physical) => physical >> physicalAddressBits == 0
        ? physical
        : throw new NotSupportedException($"physical address {physical:X} is beyond the {physicalAddressBits} address bits HDT of this CPU reaches");
}
