using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Hdt.Testing.Map;

/// <summary>
/// The MSRs of the memory map with their names, as every set of K7 and K8 has them, for the made-up sets of the rigs,
/// and the values of a set-up board: MTRRs on, WB by default, DRAM below 1 GiB, the rest above TOP_MEM.
/// </summary>
public static class MemoryMapModel
{
    public const uint DefType = 0x2FF;
    public const uint SysCfg = 0xC001_0010;
    public const uint ApicBase = 0x1B;
    public const uint SmmAddr = 0xC001_0112;
    public const uint SmmMask = 0xC001_0113;
    public const uint TopMem = 0xC001_001A;
    public const uint TopMem2 = 0xC001_001D;
    public const uint IorrBase0 = 0xC001_0016;

    /// <summary>MTRRdefType: MTRRs on (E), the fixed ones off, WB by default.</summary>
    public const ulong DefTypeOnWb = 0x806;

    /// <summary>SYS_CFG: MtrrVarDramEn, so TOP_MEM holds.</summary>
    public const ulong SysCfgVarDram = 1UL << 20;

    /// <summary>TOP_MEM: 1 GiB of DRAM.</summary>
    public const ulong TopOfMemory = 0x4000_0000;

    /// <summary>The fixed MTRRs in the order of addresses: 250, 258, 259, 268..26F.</summary>
    public static readonly IReadOnlyList<uint> FixedMtrrs = [0x250, 0x258, 0x259, .. Enumerable.Range(0x268, 8).Select(n => (uint)n)];

    /// <summary>Every MSR of the map but SYS_CFG, which the rigs have with fields of their own: number, name, bits.</summary>
    public static IReadOnlyList<(uint Address, string Name, int Bits)> Msrs { get; } = Build();

    /// <summary>MTRRphysBase n; its mask is the next MSR.</summary>
    public static uint VariableBase(int n) => 0x200 + 2 * (uint)n;

    /// <summary>The map of a set-up board in a core of the model.</summary>
    public static void MapAsDram(FakeHdtCore core)
    {
        core.Msr[DefType] = DefTypeOnWb;
        core.Msr[SysCfg] = SysCfgVarDram;
        core.Msr[TopMem] = TopOfMemory;
    }

    private static List<(uint, string, int)> Build()
    {
        var msrs = new List<(uint, string, int)>
        {
            (DefType, "MTRRdefType", 32),
            (ApicBase, "APICBASE", 64),
            (SmmAddr, "SMMADDRH/L", 64),
            (SmmMask, "SMMMASKH/L", 64),
            (TopMem, "TOP_MEM", 64),
            (TopMem2, "TOP_MEM2", 64),
        };
        string[] fixedNames =
        [
            "MTRRfix64k_0000", "MTRRfix16k_80000", "MTRRfix16k_A0000", "MTRRFIX4k_C0000", "MTRRFIX4k_C8000", "MTRRfix4k_D0000",
            "MTRRfix4k_D8000", "MTRRfix4k_E0000", "MTRRfix4k_E8000", "MTRRfix4k_F0000", "MTRRfix4k_F8000",
        ];
        for (int i = 0; i < fixedNames.Length; i++)
            msrs.Add((FixedMtrrs[i], fixedNames[i], 64));

        for (int n = 0; n < 8; n++)
        {
            msrs.Add((VariableBase(n), $"MTRRphysBase{n}", 64));
            msrs.Add((VariableBase(n) + 1, $"MTRRphysMask{n}", 64));
        }

        for (int n = 0; n < 2; n++)
        {
            msrs.Add((IorrBase0 + 2 * (uint)n, $"IORR_BASE{n}", 64));
            msrs.Add((IorrBase0 + 2 * (uint)n + 1, $"IORR_MASK{n}", 64));
        }

        return msrs;
    }
}
