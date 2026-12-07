namespace OpenHdt.Hdt.Operations;

/// <summary>
/// The MISC codes that reset the CPU and leave it halted at the reset vector with DBREQ# held;
/// <see cref="HdtResetKinds.ToMiscCode"/> gives the code.
/// </summary>
public enum HdtResetKind
{
    /// <summary>RESUME_RESET: the hardware reset microcode; DBRDY rises after 0.1 ms [H]. Not a real reset: MSRs and
    /// MTRRs keep their values, the chipset is not reset [H].</summary>
    ResumeReset,

    /// <summary>RESUME_INIT: a soft reset, caches and MSRs stay; DBRDY rises after 10 ms [H].</summary>
    ResumeInit,
}
