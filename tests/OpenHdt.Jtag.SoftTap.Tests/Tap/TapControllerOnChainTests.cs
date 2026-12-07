using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SoftTap.Tap;
using OpenHdt.Jtag.SoftTap.Tests.Fakes;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.SoftTap.Tests.Tap;

/// <summary>The controller driving the independent chain model: the bits must come out as the standard says.</summary>
public sealed class TapControllerOnChainTests
{
    private const uint Idcode = 0x1234_5679;

    [Fact]
    public void FirstDrScanAfterResetReadsIdcode()
    {
        var (tap, io, chain) = Rig();

        var scan = Execute(tap, io, q => q.ScanDr(BitString.AllZeros(32), readTdo: true));

        Assert.Equal(Idcode, scan.Tdo.ToUInt32());
        Assert.Equal(TapState.RunTestIdle, chain.State);
    }

    [Fact]
    public void IrScanCapturesZeroOneInTheLowBits()
    {
        var (tap, io, _) = Rig();

        var scan = Execute(tap, io, q => q.ScanIr(BitString.FromUInt128(0x1F, 5), readTdo: true));

        Assert.Equal(0b01u, scan.Tdo.Slice(0, 2).ToUInt32());
    }

    [Fact]
    public void BypassDelaysDataByOneBit()
    {
        var (tap, io, chain) = Rig();
        Execute(tap, io, q => q.ScanIr(BitString.FromUInt128(0x1F, 5)));             // all ones: BYPASS
        Assert.Equal(0x1Fu, chain.Instruction(0));

        var scan = Execute(tap, io, q => q.ScanDr(BitString.FromUInt128(0xA5, 9), readTdo: true));

        // the bypass bit captured 0 comes first, then the data delayed by one clock
        Assert.Equal(BitString.FromUInt128(0xA5 << 1, 9), scan.Tdo);
    }

    [Fact]
    public void LongScansKeepEveryBit()
    {
        var chain = new TapChainModel(new ChainDescription(
            [new ChainNodeDescription(4, Idcode, 1, new Dictionary<uint, int> { [3] = 64 })]));
        var (tap, io) = (new TapController(), new SimPrimitives(chain));
        var value = BitString.FromUInt128(0xEFCDAB8967452301, 64);

        Execute(tap, io, q => q.ScanIr(BitString.FromUInt128(0x3, 4)));
        Execute(tap, io, q => q.ScanDr(value));
        Assert.Equal(value.ToUInt64(), chain.DataRegister(0, 3));

        // the read-back scan writes zeros on its own Update-DR, so the register is checked before it
        var readBack = Execute(tap, io, q => q.ScanDr(BitString.AllZeros(64), readTdo: true));

        Assert.Equal(value, readBack.Tdo);
    }

    [Fact]
    public void ScanThroughPauseIsOneScan()
    {
        var (tap, io, chain) = Rig();

        var first = Execute(tap, io, q => q.ScanDr(BitString.AllZeros(16), readTdo: true, end: TapState.PauseDr));
        Assert.Equal(TapState.PauseDr, chain.State);
        var second = Execute(tap, io, q => q.ScanDr(BitString.AllZeros(16), readTdo: true));

        Assert.Equal(Idcode, BitString.Concat(first.Tdo, second.Tdo).ToUInt32());
    }

    [Fact]
    public void ControllerAndModelAgreeOnTheState()
    {
        var (tap, io, chain) = Rig();

        foreach (var state in new[] { TapState.PauseIr, TapState.ShiftDr, TapState.TestLogicReset, TapState.PauseDr, TapState.RunTestIdle })
        {
            tap.MoveTo(state, io);
            Assert.Equal(state, chain.State);
        }
    }

    private static (TapController Tap, SimPrimitives Io, TapChainModel Chain) Rig()
    {
        var chain = new TapChainModel(ChainDescription.SingleNode(5, Idcode));
        return (new TapController(), new SimPrimitives(chain), chain);
    }

    // queues one command, runs it through the controller and marks it executed, as an adapter would
    private static TCommand Execute<TCommand>(TapController tap, SimPrimitives io, Func<JtagQueue, TCommand> build)
        where TCommand : JtagCommand
    {
        var queue = new JtagQueue();
        var command = build(queue);
        tap.Scan((ScanCommand)(JtagCommand)command, io);
        queue.MarkExecuted();
        return command;
    }

    private static void Execute(TapController tap, SimPrimitives io, Action<JtagQueue> build) =>
        Execute(tap, io, q => { build(q); return (ScanCommand)q.Commands[0]; });
}
