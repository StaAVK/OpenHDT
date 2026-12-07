namespace OpenHdt.Hdt.Pipeline;

/// <summary>How the answer of a command is taken.</summary>
public enum HdtAnswer
{
    /// <summary>From the next scan, and it must be ready: reads and writes are ready on the first NOP [H].</summary>
    Pipelined,

    /// <summary>NOP is repeated until ready, in transfers of its own (WBINVD is busy first [H]); the batch goes on after.</summary>
    WaitReady,

    /// <summary>No answer: the command lets the CPU run (RESUME, SINGLE_STEP); no NOP follows it.</summary>
    None,
}
