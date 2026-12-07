namespace OpenHdt.Hdt.Operations;

/// <summary>The MISC codes that let the CPU run; <see cref="HdtResumeKinds.ToMiscCode"/> gives the code.</summary>
public enum HdtResumeKind
{
    /// <summary>RESUME_IP: runs from the architectural CS:rIP. Only after writing architectural context; after MSR and
    /// debug registers use <see cref="Resume"/>, or the state of a live BIOS gets spoiled [H].</summary>
    ResumeIp,

    /// <summary>SMI. Early in POST, before the BIOS has a handler, it takes the CPU into SMM at zeros [H].</summary>
    ResumeSmi,

    /// <summary>RSM. Outside SMM it loads garbage and breaks the board [H]; the SMM service of the session refuses it
    /// there.</summary>
    ResumeRsm,

    /// <summary>RESUME: runs from the saved internal state [H].</summary>
    Resume,
}
