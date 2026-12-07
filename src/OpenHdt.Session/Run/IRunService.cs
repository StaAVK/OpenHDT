using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.Run;

/// <summary>
/// Stopping, running, stepping and resets, one thing each. A CPU let run is watched in the background: stops of a
/// condition that does not hold are let run on, the first stop to report is kept in <see cref="LastStop"/>. All cores
/// stand or all run: DBREQ# halts the package, a resume lets every core go, a stop of one core halts the others.
/// </summary>
public interface IRunService
{
    ValueTask<RunState> ReadStateAsync(CancellationToken ct = default);

    /// <summary>
    /// Halts the CPU, every core, by DBREQ#. A CPU found halted, or one core of it, stopped by itself: the stop goes to
    /// <see cref="LastStop"/> with its breakpoint; the condition is not checked again.
    /// </summary>
    /// <returns>The state the CPU was found in.</returns>
    ValueTask<RunState> HaltAsync(CancellationToken ct = default);

    /// <summary>
    /// RESUME_IP when the architectural context was written in this lease, RESUME otherwise [H]; with an execute breakpoint
    /// armed RF is set first. Returns at once; the stops come to <see cref="WaitStoppedAsync"/> and <see cref="LastStop"/>.
    /// </summary>
    ValueTask ResumeAsync(CancellationToken ct = default);

    /// <summary>
    /// One instruction of one core <paramref name="count"/> times, 1..10000; null is core 0, the others stay halted.
    /// Breakpoints that would hold the step or hang it are off for the step [H].
    /// </summary>
    /// <exception cref="ArgumentException">The mask is not one core.</exception>
    ValueTask StepAsync(int count = 1, CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>
    /// The stop of a running CPU within <paramref name="timeout"/>, at once when it is halted; null when it still runs.
    /// Stops of a condition that does not hold are skipped.
    /// </summary>
    /// <exception cref="Exception">The error that ended the background watch.</exception>
    ValueTask<StopResult?> WaitStoppedAsync(TimeSpan timeout, CancellationToken ct = default);

    /// <summary>The last stop to report; null after a resume, a step or a reset, and while none came.</summary>
    StopResult? LastStop { get; }

    /// <summary>
    /// RESUME_RESET or RESUME_INIT on a halted CPU: on K7 not a real reset, MSRs keep their values; on K8 MSRs and the
    /// TSC start over too [H]. The breakpoints are forgotten: the reset cleared the debug registers. A generation whose
    /// CPU halts before its context is loaded gets one step to the reset vector.
    /// </summary>
    /// <exception cref="InvalidOperationException">After that step the CPU is not at F000:FFF0.</exception>
    ValueTask ResetCpuAsync(HdtResetKind kind, CancellationToken ct = default);

    /// <summary>
    /// SYS_RST# with DBREQ# held: the whole board, the CPU halted at the reset vector (after one step where the generation
    /// needs it, as <see cref="ResetCpuAsync"/>); the breakpoints are forgotten.
    /// </summary>
    /// <exception cref="InvalidOperationException">After that step the CPU is not at F000:FFF0.</exception>
    ValueTask ResetBoardAsync(CancellationToken ct = default);
}
