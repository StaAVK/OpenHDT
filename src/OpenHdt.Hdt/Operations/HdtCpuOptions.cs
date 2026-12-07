namespace OpenHdt.Hdt.Operations;

public sealed record HdtCpuOptions
{
    /// <summary>How long DBRDY may take to rise after DBREQ#.</summary>
    public TimeSpan HaltTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long DBRDY may take to rise after SINGLE_STEP.</summary>
    public TimeSpan StepTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long DBRDY may take to rise after a reset by MISC: 0.1 ms (RESET) and 10 ms (INIT) on the bench [H].
    /// </summary>
    public TimeSpan CpuResetTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long the system reset of the board is held: about a press of the reset button [H].</summary>
    public TimeSpan BoardResetHold { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>How long DBRDY may take to rise after the system reset is released: the board starts up first [H].</summary>
    public TimeSpan BoardResetTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long DBRDY is watched for the fall after a resume. A breakpoint microseconds ahead stops the CPU before any
    /// read sees it run [H]; then DBRDY stays high and the resume reports the CPU halted again.
    /// </summary>
    public TimeSpan ResumeConfirmTimeout { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// Reads DBRDY before every operation on a CPU taken for halted, so that no command goes to a CPU that left HDT by
    /// itself. Costs one transfer per operation; off only for speed measurements.
    /// </summary>
    public bool CheckReady { get; init; } = true;

    /// <summary>
    /// The first look at DBRDY after SINGLE_STEP, in the transfer of the command. On the board a step keeps DBRDY low
    /// for 1.5 to 3 µs [H].
    /// </summary>
    public double StepSettleMicroseconds { get; init; } = 5;

    /// <summary>Dwords of memory per batch.</summary>
    public int MemoryDwordsPerBatch { get; init; } = 64;
}
