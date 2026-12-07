namespace OpenHdt.Hdt.Operations;

/// <summary>
/// The operand of MISC, every code. A method takes only its own, by an enum of its own that turns into this code:
/// <see cref="HdtResumeKind"/>, <see cref="HdtResetKind"/>, <see cref="HdtMiscKind"/>; SINGLE_STEP is the step's.
/// </summary>
public enum HdtMiscCode
{
    /// <summary>RESUME_IP: runs from the architectural CS:rIP. Only after writing architectural context; after MSR and
    /// debug registers use <see cref="Resume"/>, or the state of a live BIOS gets spoiled [H].</summary>
    ResumeIp = 0,

    /// <summary>RESUME_RESET: the hardware reset microcode; DBRDY rises after 0.1 ms [H]. Not a real reset: MSRs and
    /// MTRRs keep their values, the chipset is not reset [H].</summary>
    ResumeReset = 1,

    /// <summary>RESUME_INIT: a soft reset, caches and MSRs stay; DBRDY rises after 10 ms [H].</summary>
    ResumeInit = 2,

    /// <summary>SMI. Early in POST, before the BIOS has a handler, it takes the CPU into SMM at zeros [H].</summary>
    ResumeSmi = 3,

    /// <summary>RSM. Outside SMM it loads garbage and breaks the board [H]; the SMM service of the session refuses it
    /// there.</summary>
    ResumeRsm = 4,

    /// <summary>SINGLE_STEP: one instruction, then halted again.</summary>
    SingleStep = 5,

    /// <summary>RESUME: runs from the saved internal state [H].</summary>
    Resume = 6,

    /// <summary>A step of the breakpoint arming sequence of HDT 7 [H].</summary>
    IcBkptSetup = 7,

    FlushTlb = 8,

    /// <summary>Busy first (0x62), then ready; a command before ready is lost [H].</summary>
    Wbinvd = 9,

    /// <summary>Does nothing [H].</summary>
    ExitWait = 10,
}
