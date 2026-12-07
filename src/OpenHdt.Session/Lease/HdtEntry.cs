namespace OpenHdt.Session.Lease;

/// <summary>How the CPU came into HDT the last time.</summary>
internal enum HdtEntry
{
    /// <summary>By a halt of the session (DBREQ#), a reset by the session, or a SINGLE_STEP after one of them.</summary>
    Halt,

    /// <summary>
    /// By #DB: a breakpoint, a step by TF; also when nothing is known (a new lease), since a step by TF works after it
    /// [H].
    /// </summary>
    Debug,
}
