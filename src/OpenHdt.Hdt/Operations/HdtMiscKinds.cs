namespace OpenHdt.Hdt.Operations;

/// <summary>The MISC code of each <see cref="HdtMiscKind"/>, and back for a code that comes as a number.</summary>
public static class HdtMiscKinds
{
    public static HdtMiscCode ToMiscCode(this HdtMiscKind kind) => kind switch
    {
        HdtMiscKind.IcBkptSetup => HdtMiscCode.IcBkptSetup,
        HdtMiscKind.FlushTlb => HdtMiscCode.FlushTlb,
        HdtMiscKind.Wbinvd => HdtMiscCode.Wbinvd,
        HdtMiscKind.ExitWait => HdtMiscCode.ExitWait,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a MISC code that keeps the CPU halted"),
    };

    /// <summary>False for a code that lets the CPU run, resets it, steps it, or is no MISC code at all.</summary>
    public static bool TryFromMiscCode(HdtMiscCode code, out HdtMiscKind kind)
    {
        foreach (var candidate in Enum.GetValues<HdtMiscKind>())
        {
            if (candidate.ToMiscCode() == code)
            {
                kind = candidate;

                return true;
            }
        }

        kind = default;

        return false;
    }
}
