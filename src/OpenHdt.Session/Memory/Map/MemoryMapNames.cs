using OpenHdt.Database.Model;

namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// The MSRs of the memory map by their names in the database, the same in every set of K7 and K8; TOP_MEM2 is missing
/// in the first K7 sets. The bits in them are those of x86 and AMD64, so the map decodes them itself.
/// </summary>
internal static class MemoryMapNames
{
    public const string DefType = "MTRRdefType";
    public const string SysCfg = "SYS_CFG";
    public const string ApicBase = "APICBASE";
    public const string SmmAddr = "SMMADDRH/L";
    public const string SmmMask = "SMMMASKH/L";
    public const string TopMem = "TOP_MEM";
    public const string TopMem2 = "TOP_MEM2";

    /// <summary>The fixed MTRRs from address 0 up: one of 64 KiB ranges, two of 16 KiB, eight of 4 KiB.</summary>
    public static readonly IReadOnlyList<string> Fixed =
    [
        "MTRRfix64k_0000", "MTRRfix16k_80000", "MTRRfix16k_A0000",
        "MTRRFIX4k_C0000", "MTRRFIX4k_C8000", "MTRRfix4k_D0000", "MTRRfix4k_D8000",
        "MTRRfix4k_E0000", "MTRRfix4k_E8000", "MTRRfix4k_F0000", "MTRRfix4k_F8000",
    ];

    public static readonly IReadOnlyList<string> VariableBase = [.. Enumerable.Range(0, 8).Select(n => $"MTRRphysBase{n}")];

    public static readonly IReadOnlyList<string> VariableMask = [.. Enumerable.Range(0, 8).Select(n => $"MTRRphysMask{n}")];

    public static readonly IReadOnlyList<string> IorrBase = ["IORR_BASE0", "IORR_BASE1"];

    public static readonly IReadOnlyList<string> IorrMask = ["IORR_MASK0", "IORR_MASK1"];

    /// <summary>Finds every MSR of the map in the set, so that a set without one is refused when the session opens.</summary>
    /// <returns>Whether the set has TOP_MEM2.</returns>
    /// <exception cref="KeyNotFoundException">A register is not in the set.</exception>
    public static bool Require(RegisterSetContent set)
    {
        foreach (string name in (string[])[DefType, SysCfg, ApicBase, SmmAddr, SmmMask, TopMem, .. Fixed, .. VariableBase,
            .. VariableMask, .. IorrBase, .. IorrMask])
            set.Find(RegisterSpace.Msr, name);

        return set.FindOrDefault(RegisterSpace.Msr, TopMem2) is not null;
    }
}
