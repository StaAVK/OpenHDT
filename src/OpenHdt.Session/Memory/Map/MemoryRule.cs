namespace OpenHdt.Session.Memory.Map;

/// <summary>Which rule of the memory map decided where an address goes; the rules are tried in this order.</summary>
public enum MemoryRule
{
    /// <summary>MTRRdefType.E is clear, early in POST: every address goes to I/O.</summary>
    MtrrOff,

    /// <summary>The page of the local APIC.</summary>
    Apic,

    /// <summary>A0000-BFFFF with ASEG valid: DRAM in SMM, I/O outside it.</summary>
    Aseg,

    /// <summary>The TSEG range: DRAM in SMM, I/O outside it.</summary>
    Tseg,

    /// <summary>Below 1 MiB with the fixed MTRRs on: RdDram of the byte of the address.</summary>
    FixedMtrr,

    /// <summary>SYS_CFG.MtrrVarDramEn is clear: TOP_MEM and the IORRs are off, the rest goes to I/O.</summary>
    VarDramOff,

    /// <summary>A valid IORR: its RdMem.</summary>
    Iorr,

    /// <summary>Below TOP_MEM: DRAM.</summary>
    BelowTopMem,

    /// <summary>From 4 GiB below TOP_MEM2, with SYS_CFG.MtrrTom2En: DRAM.</summary>
    BelowTopMem2,

    /// <summary>Anything else: ROM, devices.</summary>
    AboveTopMem,
}
