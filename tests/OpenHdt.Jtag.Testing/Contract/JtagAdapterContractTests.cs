using OpenHdt.Bits;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;
using Xunit;

namespace OpenHdt.Jtag.Testing.Contract;

/// <summary>
/// What every <see cref="IJtagAdapter"/> must do, so that adapters can replace each other unnoticed by the layers above.
/// Each implementation gets a short subclass. The chain must have a single node.
/// </summary>
public abstract class JtagAdapterContractTests
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The chain behind the adapter (a model in unit tests, the real target on hardware).</summary>
    protected abstract ChainDescription Chain { get; }

    /// <summary>A new adapter, not yet opened.</summary>
    protected abstract IJtagAdapter CreateAdapter();

    /// <summary>An output that is safe to toggle and can be read back, or null to skip those tests.</summary>
    protected virtual LineId? SafeOutput => null;

    /// <summary>
    /// The outputs in the order the adapter released them (asserted → released), or null when that cannot be observed.
    /// When it can, the release test asserts every output before closing, so it must never run on real hardware.
    /// </summary>
    protected virtual IReadOnlyList<LineId>? ReleasedOnClose(IJtagAdapter adapter) => null;

    protected virtual bool CanObserveRelease => false;

    private ChainNodeDescription Node => Chain.Nodes[0];

    [Fact]
    public async Task ReadsIdcode()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        SelectIdcode(queue);
        var id = queue.ScanDr(BitString.AllZeros(32), readTdo: true);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(Node.Idcode, id.Tdo.ToUInt32());
    }

    [Fact]
    public async Task BypassDelaysDataByOneBit()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.ScanIr(BitString.AllOnes(Node.IrBits));
        var data = queue.ScanDr(BitString.FromUInt128(0xA5, 9), readTdo: true);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(BitString.FromUInt128(0xA5 << 1, 9), data.Tdo);
    }

    [Fact]
    public async Task ScanThroughPauseIsOneScan()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        SelectIdcode(queue);
        var low = queue.ScanDr(BitString.AllZeros(16), readTdo: true, end: TapState.PauseDr);
        var high = queue.ScanDr(BitString.AllZeros(16), readTdo: true);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(Node.Idcode, BitString.Concat(low.Tdo, high.Tdo).ToUInt32());
    }

    [Fact]
    public async Task IdleIsRefusedInAShiftState()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.MoveTo(TapState.ShiftDr);
        queue.Idle(1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
        Assert.False(queue.IsExecuted);
    }

    [Fact]
    public async Task AfterAnErrorTheNextQueueStartsWithAReset()
    {
        await using var adapter = await OpenAsync();
        var bad = new JtagQueue();
        bad.MoveTo(TapState.ShiftDr);
        bad.Idle(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(bad, Ct).AsTask());

        // no explicit reset: the adapter must do it, or the IR scan starts from a state the TAP is not in
        var next = new JtagQueue();
        SelectIdcode(next);
        var id = next.ScanDr(BitString.AllZeros(32), readTdo: true);
        await adapter.ExecuteAsync(next, Ct);

        Assert.Equal(Node.Idcode, id.Tdo.ToUInt32());
    }

    [Fact]
    public async Task ALineTheAdapterDoesNotHaveIsRefused()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.SetLine(new LineId("NO-SUCH-LINE", LineDirection.Output), true);

        await Assert.ThrowsAsync<ArgumentException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
    }

    [Fact]
    public async Task AnOutputReadsBackWhatWasSet()
    {
        if (SafeOutput is not { } line) { Assert.Skip("no output that is safe to toggle"); return; }
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.SetLine(line, true);
        var on = queue.ReadLine(line);
        queue.SetLine(line, false);
        var off = queue.ReadLine(line);

        await adapter.ExecuteAsync(queue, Ct);

        Assert.True(on.Level);
        Assert.False(off.Level);
    }

    [Fact]
    public async Task OutputsAreReleasedInReleaseOrder()
    {
        if (!CanObserveRelease) { Assert.Skip("the release order cannot be observed"); return; }
        var adapter = await OpenAsync();
        var outputs = adapter.Lines.Where(l => l.Direction == LineDirection.Output).ToList();
        var queue = new JtagQueue();
        foreach (var line in outputs) queue.SetLine(line, true);
        await adapter.ExecuteAsync(queue, Ct);

        await adapter.CloseAsync(Ct);

        Assert.Equal(outputs.OrderBy(l => l.ReleaseOrder).ToList(), ReleasedOnClose(adapter));
    }

    [Fact]
    public async Task AClosedAdapterRefusesToExecute()
    {
        var adapter = CreateAdapter();
        var queue = new JtagQueue();
        queue.ResetTap();

        var e = await Assert.ThrowsAsync<JtagAdapterException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
        Assert.Equal(JtagAdapterError.NotOpen, e.Error);
    }

    [Fact]
    public async Task AQueueRunsOnlyOnce()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        await adapter.ExecuteAsync(queue, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.ExecuteAsync(queue, Ct).AsTask());
    }

    [Fact]
    public async Task ACancelledQueueIsNotExecuted()
    {
        await using var adapter = await OpenAsync();
        var queue = new JtagQueue();
        queue.ResetTap();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.ExecuteAsync(queue, cts.Token).AsTask());
        Assert.False(queue.IsExecuted);
    }

    private async Task<IJtagAdapter> OpenAsync()
    {
        var adapter = CreateAdapter();
        await adapter.OpenAsync(Ct);
        return adapter;
    }

    // IDCODE is loaded explicitly rather than trusted to be the instruction after reset: it is always
    // loaded on K7, and whether K7 selects it by itself after Test-Logic-Reset has not been checked
    private void SelectIdcode(JtagQueue queue) =>
        queue.ScanIr(BitString.FromUInt128(Node.IdcodeInstruction, Node.IrBits));
}
