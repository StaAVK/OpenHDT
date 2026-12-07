namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// The MSRs of the memory map of one core, as read after a stop. The general ones always; the fixed MTRRs only for an
/// address below 1 MiB, the variable MTRRs, the IORRs and TOP_MEM only for one that gets that far: the groups are
/// read when first needed.
/// </summary>
internal sealed class MapRegisters(ulong defType, ulong sysCfg, ulong apicBase, ulong smmAddr, ulong smmMask, bool inSmm)
{
    public ulong DefType { get; } = defType;

    public ulong SysCfg { get; } = sysCfg;

    public ulong ApicBase { get; } = apicBase;

    public ulong SmmAddr { get; } = smmAddr;

    public ulong SmmMask { get; } = smmMask;

    public bool InSmm { get; } = inSmm;

    /// <summary>The 11 fixed MTRRs in the order of <see cref="MemoryMapNames.Fixed"/>; null until read.</summary>
    public ulong[]? Fixed { get; set; }

    /// <summary>The variable MTRRs, the IORRs, TOP_MEM and TOP_MEM2; null until read.</summary>
    public UpperRegisters? Upper { get; set; }
}
