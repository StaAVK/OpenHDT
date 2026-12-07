using OpenHdt.Bits;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Ftdi.Tests.Fakes;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Jtag.Ftdi.Tests.Adapter;

/// <summary>What only the FT232H adapter does: pin order, orphaned sessions, transfers, TMS level.</summary>
public sealed class FtdiAdapterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OpeningSetsLevelsFirstThenDirectionsAndTheTranslatorsLast()
    {
        var port = BenchRig.Port();
        var adapter = BenchRig.Adapter(port);

        await adapter.OpenAsync(Ct);

        var states = GpioReplay.States(port.Events.SkipWhile(e => e != "configure"));
        int enabled = states.FindIndex(s => GpioReplay.Level(BenchRig.OutputEnable.Pin, s.Low, s.High));
        Assert.True(enabled > 0, "the translators were never enabled");
        Assert.Equal(enabled, states.Count - 1);                     // nothing changes after they come on
        foreach (var s in states.Take(enabled))
            Assert.False(GpioReplay.Level(BenchRig.OutputEnable.Pin, s.Low, s.High));
        var before = states[enabled - 1];
        foreach (var (line, pin) in BenchRig.Options.Lines.Where(l => l.Key.Direction == LineDirection.Output))
        {
            Assert.True(port.IsOutput(pin.Pin), $"{line} is not an output");
            Assert.False(pin.Logical(GpioReplay.Level(pin.Pin, before.Low, before.High)), $"{line} is asserted");
        }
    }

    [Fact]
    public async Task AnOrphanedSessionIsSettledBeforeTheChipReset()
    {
        var port = BenchRig.Port();
        port.LeaveInMpsse(lowValue: 0x08, lowDirection: 0x3B, highValue: 0x03, highDirection: 0x03);   // DBREQ#, TRST#, SYS_RST# asserted, OE on

        await BenchRig.Adapter(port).OpenAsync(Ct);

        Assert.Equal(["lock", "open", "gpio-low 38 3B", "gpio-high 00 03", "configure"], port.Events.Take(5));
    }

    [Fact]
    public async Task AnIdleChipIsNotTouchedBeforeTheReset()
    {
        var port = BenchRig.Port();

        await BenchRig.Adapter(port).OpenAsync(Ct);

        Assert.Equal(["lock", "open", "configure"], port.Events.Take(3));
    }

    [Fact]
    public async Task AFailedOpenClosesThePort()
    {
        var port = BenchRig.Port();
        port.AnswerLimit = 0;                                         // the synchronisation echo never comes back
        var adapter = BenchRig.Adapter(port);

        await Assert.ThrowsAsync<JtagAdapterException>(() => adapter.OpenAsync(Ct).AsTask());

        Assert.False(adapter.IsOpen);
        Assert.False(port.IsOpen);
        Assert.Equal("unlock", port.Events[^1]);                      // the next process may have the adapter
    }

    [Fact]
    public async Task ABusyLockLeavesTheDeviceAlone()
    {
        var port = BenchRig.Port();
        var adapterLock = new FakeAdapterLock(port.Events) { Busy = true };
        var adapter = new FtdiAdapter(BenchRig.Options, port, adapterLock: adapterLock);

        var e = await Assert.ThrowsAsync<JtagAdapterException>(() => adapter.OpenAsync(Ct).AsTask());

        Assert.Equal(JtagAdapterError.Busy, e.Error);
        Assert.Empty(port.Events);                                    // FT_Open is never tried
        Assert.False(adapter.IsOpen);
    }

    [Fact]
    public async Task TheLockIsTakenOnceAndGivenBackOnEveryClose()
    {
        var port = BenchRig.Port();
        var adapterLock = new FakeAdapterLock(port.Events);
        var adapter = new FtdiAdapter(BenchRig.Options, port, adapterLock: adapterLock);

        await adapter.OpenAsync(Ct);
        await adapter.OpenAsync(Ct);
        await adapter.CloseAsync(Ct);
        Assert.False(adapterLock.IsHeld);

        await adapter.OpenAsync(Ct);
        await adapter.DisposeAsync();

        Assert.Equal(2, adapterLock.Acquisitions);
        Assert.False(adapterLock.IsHeld);
    }

    [Fact]
    public async Task ASmallQueueIsOneTransfer()
    {
        var (adapter, port) = await OpenAsync();
        int before = port.Writes.Count;
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.ScanIr(BitString.FromUInt128(0x2, 5));                                      // IDCODE
        var id = queue.ScanDr(BitString.AllZeros(32), readTdo: true);
        queue.SetLine(BenchRig.DebugRequest, true);
        queue.ReadLine(BenchRig.DebugReady);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(before + 1, port.Writes.Count);
        Assert.Equal(BenchRig.Idcode, id.Tdo.ToUInt32());
    }

    [Fact]
    public async Task ALongQueueIsSplitWithinTheAnswerBudget()
    {
        var (adapter, port) = await OpenAsync();
        port.AnswerLimit = 438;                                       // the real chip answers nothing past this
        int before = port.Writes.Count;
        var queue = new JtagQueue();
        queue.ResetTap();
        var scans = Enumerable.Range(0, 200).Select(_ => queue.ScanDr(BitString.AllZeros(32), readTdo: true)).ToList();

        await adapter.ExecuteAsync(queue, Ct);

        Assert.All(scans, s => Assert.Equal(BenchRig.Idcode, s.Tdo.ToUInt32()));
        Assert.True(port.Writes.Count - before >= 3);                 // 200 scans × 5 answer bytes need at least three transfers
    }

    [Fact]
    public async Task ALongScanIsSplitIntoChunks()
    {
        var (adapter, port) = await OpenAsync();
        port.AnswerLimit = 438;
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.ScanIr(BitString.FromUInt128(0x1F, 5));                                      // BYPASS: the data comes back one bit late
        var data = BitString.FromBytes(Enumerable.Range(0, 1000).Select(i => (byte)i).ToArray(), 8000);
        var scan = queue.ScanDr(data, readTdo: true);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(data.Slice(0, 7999), scan.Tdo.Slice(1, 7999));
    }

    [Fact]
    public async Task ALineWrittenBeforeIdleClocksDoesNotMoveTheTap()
    {
        // the TMS trap of GPIO writes through the whole adapter: SetLine between the move and the idle clocks
        var (adapter, port) = await OpenAsync();
        var queue = new JtagQueue();
        queue.MoveTo(TapState.RunTestIdle);
        queue.SetLine(BenchRig.DebugRequest, true);
        queue.Idle(1000);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(TapState.RunTestIdle, port.Chain.State);
    }

    [Fact]
    public async Task ClosingReleasesOutputsByReleaseOrderAndSwitchesTheTranslatorsOffLast()
    {
        var (adapter, port) = await OpenAsync();
        var queue = new JtagQueue();
        queue.SetLine(StandardLines.Srst, true);
        queue.SetLine(StandardLines.Trst, true);
        queue.SetLine(BenchRig.DebugRequest, true);
        await adapter.ExecuteAsync(queue, Ct);
        int closing = port.Events.Count;

        await adapter.CloseAsync(Ct);

        var released = GpioReplay.Releases(port.Events, BenchRig.Options);
        Assert.Equal(BenchRig.DebugRequest, released[0]);              // the line that halts the CPU goes first
        // levels are rebuilt from the whole history, then only the writes made while closing are looked at
        int earlier = GpioReplay.States(port.Events.Take(closing)).Count;
        var states = GpioReplay.States(port.Events).Skip(earlier).ToList();
        Assert.All(states.SkipLast(1), s => Assert.True(GpioReplay.Level(BenchRig.OutputEnable.Pin, s.Low, s.High)));
        Assert.False(GpioReplay.Level(BenchRig.OutputEnable.Pin, states[^1].Low, states[^1].High));
        Assert.Equal(["close", "unlock"], port.Events.TakeLast(2));
    }

    [Fact]
    public async Task ADiscardedQueueLeavesTheLinesAsTheyWere()
    {
        var (adapter, port) = await OpenAsync();
        var bad = new JtagQueue();
        bad.ResetTap();
        bad.SetLine(BenchRig.DebugRequest, true);
        bad.Idle(1);                                                  // refused in Test-Logic-Reset: nothing is sent
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(bad, Ct).AsTask());

        var next = new JtagQueue();
        next.SetLine(StandardLines.Srst, true);                       // writes the whole GPIO byte pair again
        await adapter.ExecuteAsync(next, Ct);

        var dbreq = BenchRig.Options.Lines[BenchRig.DebugRequest];
        Assert.False(dbreq.Logical(port.PinLevel(dbreq.Pin)));
    }

    [Fact]
    public async Task ClockIsNeverAboveTheRequest()
    {
        var (adapter, port) = await OpenAsync();

        int hz = await adapter.SetClockAsync(12_000_000, Ct);

        Assert.Equal(10_000_000, hz);
        Assert.Equal(10_000_000, adapter.ClockHz);
        Assert.Equal(2, port.Divisor);
    }

    [Fact]
    public async Task TheConfiguredTckIsSetWhenOpening()
    {
        var (adapter, port) = await OpenAsync();

        Assert.Equal(10_000_000, adapter.ClockHz);
        Assert.Equal(2, port.Divisor);
    }

    [Fact]
    public void LinesOnJtagPinsOrSharedPinsAreRefused()
    {
        var onTms = BenchRig.Options with { Lines = new Dictionary<LineId, PinAssignment> { [StandardLines.Trst] = new(FtdiPin.AdBus3, true) } };
        var shared = BenchRig.Options with { OutputEnable = new PinAssignment(FtdiPin.AdBus4, false) };

        Assert.Throws<ArgumentException>(() => new FtdiAdapter(onTms, BenchRig.Port(), adapterLock: new FakeAdapterLock()));
        Assert.Throws<ArgumentException>(() => new FtdiAdapter(shared, BenchRig.Port(), adapterLock: new FakeAdapterLock()));
    }

    private static async Task<(FtdiAdapter Adapter, FakeFtdiPort Port)> OpenAsync()
    {
        var port = BenchRig.Port();
        var adapter = BenchRig.Adapter(port);
        await adapter.OpenAsync(Ct);
        return (adapter, port);
    }
}
