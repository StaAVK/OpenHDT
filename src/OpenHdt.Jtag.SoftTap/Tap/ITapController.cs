using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.SoftTap.Tap;

/// <summary>
/// Turns TAP commands into primitive calls and keeps track of the state. It does no I/O of its own, so it can be tested
/// with a fake that records the calls, and replaced without touching the adapter.
/// </summary>
public interface ITapController
{
    /// <summary>The current state; <c>null</c> before the first reset and after <see cref="Forget"/>.</summary>
    TapState? State { get; }

    /// <summary>The state is no longer known (after an error): the next command starts with a reset.</summary>
    void Forget();

    void Reset(ITapPrimitives io);

    void MoveTo(TapState target, ITapPrimitives io);

    /// <summary>Clocks in the current state; refused unless it is Run-Test/Idle, Pause-DR or Pause-IR.</summary>
    void Idle(int clocks, ITapPrimitives io);

    void Scan(ScanCommand scan, ITapPrimitives io);
}
