namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// What a debug register catches: an instruction before it runs, or a trap after a data or port access; or an INT3 the
/// session writes over an instruction.
/// </summary>
public enum BreakpointKind
{
    Execute,
    Write,

    /// <summary>A read or a write: x86 cannot catch reads only.</summary>
    Access,

    /// <summary>A port; needs CR4.DE, which the session sets while such a breakpoint is armed.</summary>
    Io,

    /// <summary>
    /// INT3 written over the instruction while the CPU runs: with HDT_CFG.HDT_DBG it halts the CPU in HDT before it
    /// executes, rIP at it (K8 DH_E6, 2026-11-26) [H]. No debug register, so no limit of four.
    /// </summary>
    Software,
}
