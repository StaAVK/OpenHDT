using OpenHdt.Bits;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Tests.Fakes;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.SoftTap.Tests.Adapter;

public sealed class SoftTapAdapterTests
{
    private const uint Idcode = 0x0BAD_C0DF;
    private static readonly LineId Ready = new("READY", LineDirection.Input);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AWholeQueueIsOneFlushAndThenExecuted()
    {
        var adapter = await OpenAsync();
        var queue = new JtagQueue();
        var id = queue.ScanDr(BitString.AllZeros(32), readTdo: true);
        queue.SetLine(StandardLines.Trst, true);
        var ready = queue.ReadLine(Ready);
        adapter.Levels[Ready] = true;

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(1, adapter.Flushes);
        Assert.True(queue.IsExecuted);
        Assert.Equal(Idcode, id.Tdo.ToUInt32());
        Assert.True(adapter.Levels[StandardLines.Trst]);
        Assert.True(ready.Level);
    }

    [Fact]
    public async Task NothingReachesTheTargetBeforeTheFlush()
    {
        var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.Idle(5);
        queue.ScanIr(BitString.FromUInt128(0x1F, 5), end: TapState.ShiftIr);      // the Idle comes first and is refused at Reset state

        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());

        Assert.Equal(0, adapter.Chain.Clocks);
        Assert.Equal(0, adapter.Pending);
        Assert.False(queue.IsExecuted);
    }

    [Fact]
    public async Task AFailedQueueMakesTheNextOneStartWithAReset()
    {
        var adapter = await OpenAsync();
        var shift = new JtagQueue();
        shift.MoveTo(TapState.ShiftDr);
        await adapter.ExecuteAsync(shift, Ct);

        var bad = new JtagQueue();
        bad.Idle(1);                                            // refused in Shift-DR
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(bad, Ct).AsTask());

        var next = new JtagQueue();
        var id = next.ScanDr(BitString.AllZeros(32), readTdo: true);
        await adapter.ExecuteAsync(next, Ct);

        // without the reset the scan would start inside Shift-DR and read garbage
        Assert.Equal(Idcode, id.Tdo.ToUInt32());
    }

    [Fact]
    public async Task ALineTheAdapterDoesNotHaveIsRefused()
    {
        var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.SetLine(StandardLines.Srst, true);

        await Assert.ThrowsAsync<ArgumentException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
    }

    [Fact]
    public async Task AClosedAdapterRefusesToExecute()
    {
        var adapter = new SimSoftTapAdapter(Chain());
        var queue = new JtagQueue();
        queue.ResetTap();

        var e = await Assert.ThrowsAsync<JtagAdapterException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
        Assert.Equal(JtagAdapterError.NotOpen, e.Error);
    }

    [Fact]
    public async Task AQueueRunsOnlyOnce()
    {
        var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        await adapter.ExecuteAsync(queue, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
    }

    [Fact]
    public async Task CancellationLeavesNothingBehind()
    {
        var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.ExecuteAsync(queue, cts.Token).AsTask());

        Assert.Equal(0, adapter.Pending);
        Assert.False(queue.IsExecuted);
    }

    private static TapChainModel Chain() => new(ChainDescription.SingleNode(5, Idcode));

    private static async Task<SimSoftTapAdapter> OpenAsync()
    {
        var adapter = new SimSoftTapAdapter(Chain(), [StandardLines.Trst, Ready]);
        await adapter.OpenAsync(TestContext.Current.CancellationToken);
        return adapter;
    }
}
