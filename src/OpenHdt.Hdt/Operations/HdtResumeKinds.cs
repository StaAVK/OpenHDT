namespace OpenHdt.Hdt.Operations;

/// <summary>The MISC code of each <see cref="HdtResumeKind"/>.</summary>
public static class HdtResumeKinds
{
    public static HdtMiscCode ToMiscCode(this HdtResumeKind kind) => kind switch
    {
        HdtResumeKind.ResumeIp => HdtMiscCode.ResumeIp,
        HdtResumeKind.ResumeSmi => HdtMiscCode.ResumeSmi,
        HdtResumeKind.ResumeRsm => HdtMiscCode.ResumeRsm,
        HdtResumeKind.Resume => HdtMiscCode.Resume,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a resume"),
    };
}
