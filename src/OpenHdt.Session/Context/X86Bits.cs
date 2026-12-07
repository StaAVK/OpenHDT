namespace OpenHdt.Session.Context;

/// <summary>Bits of architectural registers, as x86 defines them.</summary>
internal static class X86Bits
{
    public const int Cr0Pe = 0;
    public const int Cr0Pg = 31;
    public const int Cr4Pse = 4;
    public const int Cr4Pae = 5;
    public const int Cr4De = 3;
    /// <summary>LMA of EFER: long mode is active.</summary>
    public const int EferLma = 10;
    public const int RflagsTf = 8;

    public const int RflagsRf = 16;

    /// <summary>BS of DR6: the stop is a single step by TF.</summary>
    public const int Dr6Bs = 14;

    /// <summary>Bit 10 of DR7 reads as 1; HDT 7 writes it so [H].</summary>
    public const int Dr7Reserved = 10;

    // bits of the entries of page tables
    public const int PagePresent = 0;
    public const int PageSize = 7;
}
