namespace OpenHdt.Hdt.Operations;

/// <summary>Stopping, starting and resetting the CPU over HDT. Most other operations need it halted.</summary>
public interface IHdtRunControl
{
    /// <summary>Halted as far as this layer knows: the CPU takes HDT frames.</summary>
    bool IsInHdt { get; }

    /// <summary>Halts the CPU; a CPU already halted is only taken into HDT.</summary>
    ValueTask HaltAsync(CancellationToken ct = default);

    /// <summary>Asks the CPU; one that stopped by itself (a breakpoint) counts as halted and is taken into HDT.</summary>
    ValueTask<bool> IsHaltedAsync(CancellationToken ct = default);

    /// <summary>Lets the CPU run with a MISC code that does.</summary>
    /// <returns>false when the CPU stopped again before it could be seen running; it stays in HDT then.</returns>
    ValueTask<bool> ResumeAsync(HdtResumeKind kind = HdtResumeKind.Resume, CancellationToken ct = default);

    /// <summary>Executes one instruction and halts again.</summary>
    ValueTask StepAsync(CancellationToken ct = default);

    /// <summary>A MISC code after which the CPU stays halted.</summary>
    ValueTask MiscAsync(HdtMiscKind kind, CancellationToken ct = default);

    /// <summary>Resets the halted CPU by a MISC code; it is halted at the reset vector afterwards.</summary>
    ValueTask ResetCpuAsync(HdtResetKind kind, CancellationToken ct = default);

    /// <summary>Resets the whole board, the CPU running or halted; the CPU is halted at the reset vector afterwards.</summary>
    /// <exception cref="NotSupportedException">The link has no system reset line.</exception>
    ValueTask ResetBoardAsync(CancellationToken ct = default);
}
