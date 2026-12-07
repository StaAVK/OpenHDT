namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// Where the CPU reads at a physical address, by the MSRs of AMD64 that decide it, the first rule that holds wins:
/// MTRRs off, the APIC page, ASEG, TSEG, the fixed MTRRs below 1 MiB, MtrrVarDramEn, the IORRs, TOP_MEM and TOP_MEM2.
/// The type comes from the MTRRs; PAT and the bits of the page are not looked at. The destination is the one of a read
/// (RdDram, RdMem) for a write too: the debugger writes where the CPU reads, so what it wrote is seen, and a shadow the
/// BIOS closed for writes can still be patched.
/// </summary>
internal static class MemoryMapRules
{
    public const ulong PageSize = 0x1000;
    public const ulong OneMiB = 0x10_0000;

    private const ulong FourGiB = 1UL << 32;
    private const ulong AsegStart = 0xA_0000;
    private const ulong AsegEnd = 0xC_0000;

    // the physical address bits of K7 and K8 in these MSRs: 39:12
    private const ulong PageBits = 0xFF_FFFF_F000;

    // MTRRdefType
    private const int DefTypeFixedEnable = 10;
    private const int DefTypeEnable = 11;

    // SYS_CFG
    private const int MtrrFixDramEn = 18;

    /// <summary>SYS_CFG.MtrrFixDramModEn: while it is clear, RdDram and WrDram of the fixed MTRRs read as 0.</summary>
    public const int MtrrFixDramModEn = 19;
    private const int MtrrVarDramEn = 20;
    private const int MtrrTom2En = 21;

    // APIC_BASE
    private const int ApicEnable = 11;

    // SMM_MASK: valid bits, I/O as WC outside SMM, the DRAM type in SMM; the mask of TSEG in 39:17, as SMM_ADDR its base
    private const int AsegValid = 0;
    private const int TsegValid = 1;
    private const int AsegIoWc = 4;
    private const int TsegIoWc = 5;
    private const int AsegDramType = 8;
    private const int TsegDramType = 12;
    private const ulong TsegBits = 0xFF_FFFE_0000;

    // a byte of a fixed MTRR: the type in 2:0, RdDram in 4; an IORR base: RdMem in 4; the valid bit of a mask: 11
    private const int FixedRdDram = 4;
    private const int IorrRdMem = 4;
    private const int MaskValid = 11;

    // TOP_MEM and TOP_MEM2: bits 39:23
    private const ulong TopBits = 0xFF_FF80_0000;

    private static readonly HdtPhysType IoUc = new(HdtMemoryDestination.Io, HdtCacheMode.Uc);
    private static readonly HdtPhysType DramUc = new(HdtMemoryDestination.Dram, HdtCacheMode.Uc);

    /// <summary>The groups beyond the general MSRs that <see cref="Decide"/> needs for the address.</summary>
    public static MapGroups Needs(MapRegisters registers, ulong physical)
    {
        if (!Bit(registers.DefType, DefTypeEnable) || Special(registers, physical) is not null)
            return MapGroups.None;

        if (physical < OneMiB && Bit(registers.DefType, DefTypeFixedEnable))
            return MapGroups.Fixed;

        return MapGroups.Upper;
    }

    /// <summary>The region of the page of the address.</summary>
    /// <exception cref="InvalidOperationException">A group of <see cref="Needs"/> was not read.</exception>
    public static MemoryRegion Decide(MapRegisters registers, ulong physical)
    {
        ulong start = physical & ~(PageSize - 1);
        ulong end = start + PageSize;

        if (!Bit(registers.DefType, DefTypeEnable))
            return Region(start, end, MemoryRule.MtrrOff, HdtMemoryDestination.Io, MemoryType.Uc);

        if (Special(registers, physical) is { } special)
            return Region(start, end, special.Rule, special.Destination, special.Type);

        if (physical < OneMiB && Bit(registers.DefType, DefTypeFixedEnable))
            return Fixed(registers, physical, start, end);

        var upper = registers.Upper ?? throw new InvalidOperationException("the variable MTRRs are not read");
        var type = VariableType(registers.DefType, upper, physical);

        if (!Bit(registers.SysCfg, MtrrVarDramEn))
            return Region(start, end, MemoryRule.VarDramOff, HdtMemoryDestination.Io, type);

        for (int i = 0; i < upper.IorrBase.Count; i++)
        {
            ulong mask = upper.IorrMask[i];
            if (Bit(mask, MaskValid) && Matches(upper.IorrBase[i], mask, physical))
                return Region(start, end, MemoryRule.Iorr, Bit(upper.IorrBase[i], IorrRdMem) ? HdtMemoryDestination.Dram : HdtMemoryDestination.Io, type);
        }

        if (physical < (upper.TopMem & TopBits))
            return Region(start, end, MemoryRule.BelowTopMem, HdtMemoryDestination.Dram, type);

        if (physical >= FourGiB && Bit(registers.SysCfg, MtrrTom2En) && physical < (upper.TopMem2 & TopBits))
            return Region(start, end, MemoryRule.BelowTopMem2, HdtMemoryDestination.Dram, type);

        return Region(start, end, MemoryRule.AboveTopMem, HdtMemoryDestination.Io, type);
    }

    /// <summary>
    /// The PHYS_TYPE of an access: I/O always UC, as a cached read of ROM and CD to I/O hang K8 (2026-11-24) [H]; DRAM of a
    /// cacheable type WB, which sees what the CPU sees and writes code the CPU runs without WBINVD (K8 DH_E6, 2026-11-24)
    /// [H], and keeps cache-as-RAM early in POST in the cache; other DRAM UC.
    /// </summary>
    public static HdtPhysType PhysTypeOf(HdtMemoryDestination destination, MemoryType type) =>
        destination == HdtMemoryDestination.Io ? IoUc
            : type is MemoryType.Wb or MemoryType.Wt or MemoryType.Wp ? HdtPhysType.Default
            : DramUc;

    // the rules before the MTRRs: the APIC page, ASEG, TSEG
    private static (MemoryRule Rule, HdtMemoryDestination Destination, MemoryType Type)? Special(MapRegisters registers, ulong physical)
    {
        if (Bit(registers.ApicBase, ApicEnable) && (physical & PageBits) == (registers.ApicBase & PageBits))
            return (MemoryRule.Apic, HdtMemoryDestination.Io, MemoryType.Uc);

        ulong smmMask = registers.SmmMask;
        if (Bit(smmMask, AsegValid) && physical >= AsegStart && physical < AsegEnd)
            return Smm(MemoryRule.Aseg, registers.InSmm, smmMask, AsegDramType, AsegIoWc);

        if (Bit(smmMask, TsegValid) && (physical & smmMask & TsegBits) == (registers.SmmAddr & smmMask & TsegBits))
            return Smm(MemoryRule.Tseg, registers.InSmm, smmMask, TsegDramType, TsegIoWc);

        return null;
    }

    // the close bits are not looked at: in SMM the debugger reads SMRAM, as the CPU fetches its code there
    private static (MemoryRule, HdtMemoryDestination, MemoryType) Smm(MemoryRule rule, bool inSmm, ulong smmMask, int dramType, int ioWc) =>
        inSmm
            ? (rule, HdtMemoryDestination.Dram, TypeOf(smmMask >> dramType))
            : (rule, HdtMemoryDestination.Io, Bit(smmMask, ioWc) ? MemoryType.Wc : MemoryType.Uc);

    private static MemoryRegion Fixed(MapRegisters registers, ulong physical, ulong start, ulong end)
    {
        // where the CPU goes while RdDram and WrDram are off is not known [?]: I/O, which does not hang it
        if (!Bit(registers.SysCfg, MtrrFixDramEn))
            return Region(start, end, MemoryRule.FixedMtrr, HdtMemoryDestination.Io, MemoryType.Uc);

        var fixedMtrrs = registers.Fixed ?? throw new InvalidOperationException("the fixed MTRRs are not read");
        var (index, shift) = FixedByte(physical);
        ulong entry = fixedMtrrs[index] >> shift;
        var destination = Bit(entry, FixedRdDram) ? HdtMemoryDestination.Dram : HdtMemoryDestination.Io;

        return Region(start, end, MemoryRule.FixedMtrr, destination, TypeOf(entry));
    }

    /// <summary>The fixed MTRR of an address below 1 MiB and the shift of its byte.</summary>
    private static (int Index, int Shift) FixedByte(ulong physical) => physical switch
    {
        < 0x8_0000 => (0, (int)(physical >> 16) * 8),
        < 0xA_0000 => (1, (int)((physical - 0x8_0000) >> 14) * 8),
        < 0xC_0000 => (2, (int)((physical - 0xA_0000) >> 14) * 8),
        _ => (3 + (int)((physical - 0xC_0000) >> 15), (int)((physical >> 12) & 7) * 8),
    };

    // AMD64: no match is the default type; UC wins over anything; WT and WB together are WT; other mixes are undefined, UC
    private static MemoryType VariableType(ulong defType, UpperRegisters upper, ulong physical)
    {
        MemoryType? found = null;
        for (int i = 0; i < upper.VariableBase.Count; i++)
        {
            ulong mask = upper.VariableMask[i];
            if (!Bit(mask, MaskValid) || !Matches(upper.VariableBase[i], mask, physical))
                continue;

            var type = TypeOf(upper.VariableBase[i]);
            found = found is not { } before || before == type ? type
                : before == MemoryType.Uc || type == MemoryType.Uc ? MemoryType.Uc
                : (before, type) is (MemoryType.Wt, MemoryType.Wb) or (MemoryType.Wb, MemoryType.Wt) ? MemoryType.Wt
                : MemoryType.Uc;
        }

        return found ?? TypeOf(defType);
    }

    private static bool Matches(ulong @base, ulong mask, ulong physical) =>
        (physical & mask & PageBits) == (@base & mask & PageBits);

    private static MemoryType TypeOf(ulong value) => (value & 7) switch
    {
        1 => MemoryType.Wc,
        4 => MemoryType.Wt,
        5 => MemoryType.Wp,
        6 => MemoryType.Wb,
        _ => MemoryType.Uc,
    };

    private static MemoryRegion Region(ulong start, ulong end, MemoryRule rule, HdtMemoryDestination destination, MemoryType type) =>
        new(start, end, rule, destination, type, PhysTypeOf(destination, type));

    private static bool Bit(ulong value, int bit) => (value >> bit & 1) != 0;
}
