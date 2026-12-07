using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.SoftTap.Tap;

/// <summary>The default TAP controller: shortest TMS paths, the last bit of a scan on the exit clock.</summary>
public sealed class TapController : ITapController
{
    public TapState? State { get; private set; }

    public void Forget() => State = null;

    public void Reset(ITapPrimitives io)
    {
        // five clocks with TMS = 1 reach Test-Logic-Reset from any state
        io.ClockTms(0b1_1111, 5, tdi: false);
        State = TapState.TestLogicReset;
    }

    public void MoveTo(TapState target, ITapPrimitives io)
    {
        var from = KnownState(io);
        var path = TapGraph.ShortestPath(from, target);
        if (path.Length > 0) io.ClockTms(path.Bits, path.Length, tdi: false);
        State = target;
    }

    public void Idle(int clocks, ITapPrimitives io)
    {
        var state = KnownState(io);
        // in a Shift state TMS = 0 clocks would shift data; elsewhere they would move the TAP
        if (state is not (TapState.RunTestIdle or TapState.PauseDr or TapState.PauseIr))
            throw new InvalidOperationException($"idle clocks are not allowed in {state}");
        io.Idle(clocks);
    }

    public void Scan(ScanCommand scan, ITapPrimitives io)
    {
        bool ir = scan.Register == ScanRegister.Ir;
        var shift = ir ? TapState.ShiftIr : TapState.ShiftDr;
        var exit1 = ir ? TapState.Exit1Ir : TapState.Exit1Dr;
        var tdi = scan.Tdi;
        BitTarget? tdo = scan.TdoBuffer is { } buffer ? new BitTarget(buffer, 0) : null;

        MoveTo(shift, io);

        if (scan.EndState == shift)
        {
            // the scan goes on with the next command: every bit is shifted with TMS = 0
            io.ShiftBits(tdi, tdo);

            return;
        }

        // all bits but the last with TMS = 0; the last one travels with the first TMS = 1 clock, which leaves Shift
        int last = tdi.Length - 1;
        if (last > 0)
            io.ShiftBits(tdi.Slice(0, last), tdo);

        var rest = TapGraph.ShortestPath(exit1, scan.EndState);
        io.ClockTms(1u | rest.Bits << 1, 1 + rest.Length, tdi[last], tdo?.Skip(last));
        State = scan.EndState;
    }

    private TapState KnownState(ITapPrimitives io)
    {
        if (State is not { } state)
        {
            Reset(io);
            state = TapState.TestLogicReset;
        }
        return state;
    }
}
