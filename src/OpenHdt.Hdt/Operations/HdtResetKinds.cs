namespace OpenHdt.Hdt.Operations;

/// <summary>The MISC code of each <see cref="HdtResetKind"/>.</summary>
public static class HdtResetKinds
{
    public static HdtMiscCode ToMiscCode(this HdtResetKind kind) => kind switch
    {
        HdtResetKind.ResumeReset => HdtMiscCode.ResumeReset,
        HdtResetKind.ResumeInit => HdtMiscCode.ResumeInit,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a CPU reset"),
    };
}
