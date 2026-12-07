namespace OpenHdt.Hdt.Operations;

/// <summary>The MISC codes after which the CPU stays in HDT; <see cref="HdtMiscKinds.ToMiscCode"/> gives the code.</summary>
public enum HdtMiscKind
{
    /// <summary>A step of the breakpoint arming sequence of HDT 7 [H].</summary>
    IcBkptSetup,

    FlushTlb,

    /// <summary>Busy first (0x62), then ready; a command before ready is lost [H].</summary>
    Wbinvd,

    /// <summary>Does nothing [H].</summary>
    ExitWait,
}
