using OpenHdt.Database.Model;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Context;

/// <summary>
/// The names of the database the generic code of the session reads and writes; every set, K7 and K8 alike, has them.
/// A register with several copies is read from the copy HDT 7 reads (<c>compound.read_register_id</c>) and written by
/// the same name with every copy, so the database writes the other copies and the MISC after them: <c>SR DRn</c> goes to
/// <c>Emem DRn</c>, <c>SR DRn</c>, <c>IC_DRn</c>, then MISC 7; <c>SR DR7</c> to itself, then MISC 7; <c>Emem DR6</c> to
/// itself and <c>DR6_MSTR</c>; <c>SR CR4</c> to its Emem copy and itself, then MISC 8.
/// </summary>
internal static class ContextNames
{
    // GPRs
    public const string Ip = "rIP";
    public const string Flags = "rFLAG";

    // SRBs, the copies read; the debug registers and CR4 are written with every copy
    public const string CsSelector = "CS Sel";
    public const string CsAttributes = "CS Attr.";
    public const string CsBase = "CS Base";
    public const string Cr0 = "SR CR0";
    public const string Cr4 = "SR CR4";
    /// <summary>The page directory base, for the walk of the memory service (SRB 0x10A).</summary>
    public const string Cr3 = "BU_CR3";
    /// <summary>The status of the stop, as HDT keeps it.</summary>
    public const string Dr6 = "Emem DR6";
    public const string Dr7 = "SR DR7";
    public static readonly IReadOnlyList<string> DrAddresses = ["SR DR0", "SR DR1", "SR DR2", "SR DR3"];

    // MSRs
    /// <summary>EFER, whose LMA tells long mode.</summary>
    public const string Efer = "EFER";
    /// <summary>The debug status of HDT, not an x86 register: it tells SMM.</summary>
    public const string DebugStatus = "DebugStatus";
    /// <summary>HDT_CFG of HDT, not an x86 register: HDT_DBG sends #DB into HDT.</summary>
    public const string HdtConfig = "HDT_CFG";

    // fields whose place only the database knows: layouts of HDT, not of x86
    /// <summary>D of the hidden CS descriptor of HDT (<see cref="CsAttributes"/>): bit 10, not the bit of an x86 descriptor.</summary>
    public const string Code32 = "D";
    /// <summary>L of the hidden CS descriptor of HDT, next to D; it means 64-bit code in long mode only.</summary>
    public const string Code64 = "L";
    /// <summary>DS_SMM of <see cref="DebugStatus"/> [H].</summary>
    public const string InSmm = "Sys Manage Mode Active";
    /// <summary>HDT_DBG of <see cref="HdtConfig"/>: #DB goes into HDT, so breakpoints halt the CPU [H].</summary>
    public const string HdtDebug = "HDT_DBG";

    /// <summary>PHYS_TYPE, SRB 0x1C: where a memory command of HDT goes and its cache mode; named so in HDT 7.</summary>
    public const string PhysType = "Upper 4 bits Phys Addr";

    /// <summary>
    /// Finds every name and field above in the set, so that a set without one is refused when the session opens, not
    /// in the middle of a step. The services read the fields as single bits; the registers written with every copy
    /// must have copies, or the write would not reach HDT.
    /// </summary>
    /// <exception cref="KeyNotFoundException">A register or a field is not in the set.</exception>
    /// <exception cref="InvalidOperationException">A field is wider than one bit, or a register written with every
    /// copy has none.</exception>
    public static void Require(RegisterSetContent set)
    {
        foreach (string name in (string[])[Ip, Flags])
            set.Find(RegisterSpace.Gpr, name);

        foreach (string name in (string[])[CsSelector, CsBase, Cr0, Cr3, Cr4, Dr6, Dr7])
            set.Find(RegisterSpace.Srb, name);

        foreach (string name in (string[])[Cr4, Dr6, Dr7, .. DrAddresses])
        {
            var register = set.Find(RegisterSpace.Srb, name);
            if (set.CompoundOf(register) is null)
                throw new InvalidOperationException($"{register} has no copies in the database");
        }

        set.Find(RegisterSpace.Msr, Efer);

        var csAttributes = set.Find(RegisterSpace.Srb, CsAttributes);
        RequireBit(csAttributes, Code32);
        RequireBit(csAttributes, Code64);
        RequireBit(set.Find(RegisterSpace.Msr, DebugStatus), InSmm);
        RequireBit(set.Find(RegisterSpace.Msr, HdtConfig), HdtDebug);
    }

    private static void RequireBit(RegisterEntry register, string name)
    {
        var field = register.Field(name);
        if (field.Hi != field.Lo)
            throw new InvalidOperationException($"{register} field {name} is bits {field.Lo}..{field.Hi}, not one bit");
    }
}
