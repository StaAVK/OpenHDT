namespace OpenHdt.Session.Run;

public enum RunState
{
    Running,
    Halted,

    /// <summary>
    /// Taken for halted in this lease, but DBRDY is low: a reset from outside, CF9, power. Not seen across
    /// leases: a CPU another process let run is plain <see cref="Running"/> after the next acquire.
    /// </summary>
    LeftHdt,
}
