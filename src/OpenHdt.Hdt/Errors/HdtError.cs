namespace OpenHdt.Hdt.Errors;

/// <summary>What went wrong in the HDT protocol.</summary>
public enum HdtError
{
    /// <summary>An answer was not ready: in the middle of a batch, or after every poll of a command that waits.</summary>
    NotReady,

    /// <summary>A command went to a node that is not in HDT mode.</summary>
    NotInHdt,

    /// <summary>DBRDY did not rise in time after DBREQ#.</summary>
    HaltTimeout,

    /// <summary>DBRDY did not rise in time after SINGLE_STEP.</summary>
    StepTimeout,

    /// <summary>The CPU taken for halted left HDT by itself: a reset from outside, CF9, power.</summary>
    LeftHdt,
}
