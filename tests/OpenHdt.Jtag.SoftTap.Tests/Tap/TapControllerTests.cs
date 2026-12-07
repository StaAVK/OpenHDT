using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SoftTap.Tap;
using OpenHdt.Jtag.SoftTap.Tests.Fakes;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.SoftTap.Tests.Tap;

/// <summary>The exact primitive calls the controller makes.</summary>
public sealed class TapControllerTests
{
    [Fact]
    public void AnUnknownStateIsResetBeforeTheFirstMove()
    {
        var tap = new TapController();
        var io = new RecordingPrimitives();

        tap.MoveTo(TapState.RunTestIdle, io);

        Assert.Equal(["tms 11111 tdi=0", "tms 0 tdi=0"], io.Calls);
        Assert.Equal(TapState.RunTestIdle, tap.State);
    }

    [Fact]
    public void MovingToTheCurrentStateClocksNothing()
    {
        var tap = Idle(out var io);

        tap.MoveTo(TapState.RunTestIdle, io);

        Assert.Empty(io.Calls);
    }

    [Fact]
    public void ScanSendsTheLastBitWithTheExitClock()
    {
        var tap = Idle(out var io);
        var scan = new JtagQueue().ScanDr(BitString.FromUInt128(0x80, 8), readTdo: true);

        tap.Scan(scan, io);

        Assert.Equal(
        [
            "tms 100 tdi=0",                // Run-Test/Idle → Select-DR → Capture-DR → Shift-DR
            "shift 7 tdo@0",
            "tms 110 tdi=1 tdo@7",          // bit 7 of 0x80 leaves Shift-DR, then Update-DR → Run-Test/Idle
        ], io.Calls);
        Assert.Equal(TapState.RunTestIdle, tap.State);
    }

    [Fact]
    public void OneBitScanHasNoShiftBeforeTheExit()
    {
        var tap = Idle(out var io);

        tap.Scan(new JtagQueue().ScanDr(BitString.FromUInt128(0x1, 1)), io);

        Assert.Equal(["tms 100 tdi=0", "tms 110 tdi=1"], io.Calls);
    }

    [Fact]
    public void ScanEndingInShiftShiftsEveryBitAndStays()
    {
        var tap = Idle(out var io);

        tap.Scan(new JtagQueue().ScanIr(BitString.FromUInt128(0x6, 6), end: TapState.ShiftIr), io);

        Assert.Equal(["tms 1100 tdi=0", "shift 6"], io.Calls);
        Assert.Equal(TapState.ShiftIr, tap.State);
    }

    [Fact]
    public void ScanEndingInPauseTakesTheShortExit()
    {
        var tap = Idle(out var io);

        tap.Scan(new JtagQueue().ScanDr(BitString.FromUInt128(0xF, 4), end: TapState.PauseDr), io);

        Assert.Equal(["tms 100 tdi=0", "shift 3", "tms 10 tdi=1"], io.Calls);
        Assert.Equal(TapState.PauseDr, tap.State);
    }

    [Theory]
    [InlineData(TapState.RunTestIdle)]
    [InlineData(TapState.PauseDr)]
    [InlineData(TapState.PauseIr)]
    public void IdleIsAllowedWhereClocksDoNotMoveTheTap(TapState state)
    {
        var tap = Idle(out var io);
        tap.MoveTo(state, io);
        io.Calls.Clear();

        tap.Idle(100, io);

        Assert.Equal(["idle 100"], io.Calls);
    }

    [Theory]
    [InlineData(TapState.ShiftDr)]
    [InlineData(TapState.ShiftIr)]
    [InlineData(TapState.TestLogicReset)]
    public void IdleIsRefusedElsewhere(TapState state)
    {
        var tap = Idle(out var io);
        tap.MoveTo(state, io);

        Assert.Throws<InvalidOperationException>(() => tap.Idle(1, io));
    }

    [Fact]
    public void ForgetMakesTheNextCommandStartWithAReset()
    {
        var tap = Idle(out var io);

        tap.Forget();
        Assert.Null(tap.State);

        tap.MoveTo(TapState.RunTestIdle, io);

        Assert.Equal("tms 11111 tdi=0", io.Calls[0]);
    }

    // a controller known to be in Run-Test/Idle, with the setup calls cleared
    private static TapController Idle(out RecordingPrimitives io)
    {
        var tap = new TapController();
        io = new RecordingPrimitives();
        tap.MoveTo(TapState.RunTestIdle, io);
        io.Calls.Clear();
        return tap;
    }
}
