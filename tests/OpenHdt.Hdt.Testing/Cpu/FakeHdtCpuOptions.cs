namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>How a <see cref="FakeHdtCpu"/> behaves. Time is counted in reads of DBRDY.</summary>
public sealed record FakeHdtCpuOptions
{
    public ModelFrameFormat Format { get; init; } = ModelFrameFormat.Frame38;

    /// <summary>Cores of the node, each with its own state. More than one only for the 78 (up to 4) and 80-bit (up to 32) frames.</summary>
    public int Cores { get; init; } = 1;

    /// <summary>The CPU is halted from the start, as if a test had already stopped it.</summary>
    public bool StartHalted { get; init; }

    /// <summary>DBRDY becomes 1 on this read after DBREQ# is asserted on a running CPU; 0 halts at once.</summary>
    public int HaltReads { get; init; } = 2;

    /// <summary>
    /// Update-IR with the HDT instruction halts a running CPU at once, before any DR scan: a K7 Barton does
    /// (2026-12-05) [H], a K8 DH_E6 does not (2026-11-23) [H].
    /// </summary>
    public bool HaltsOnHdtInstruction { get; init; }

    /// <summary>After SINGLE_STEP, DBRDY reads 0 this many times, then the CPU is halted again.</summary>
    public int StepReads { get; init; } = 1;

    /// <summary>
    /// Answers that are not ready after a READ before the ready one. A read over the I/O bus (BIOS ROM, port 0x64) was not
    /// ready at the first NOP on the board [H]; DRAM was.
    /// </summary>
    public int ReadBusyAnswers { get; init; }

    /// <summary>Busy answers after WBINVD before the ready one: one on the board [H].</summary>
    public int WbinvdBusyAnswers { get; init; } = 1;
}
