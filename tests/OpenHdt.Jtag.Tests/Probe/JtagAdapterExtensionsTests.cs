using OpenHdt.Bits;
using OpenHdt.Jtag.Probe;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Tests.Fakes;

namespace OpenHdt.Jtag.Tests.Probe;

public sealed class JtagAdapterExtensionsTests
{
    private static readonly LineId Ready = new("READY", LineDirection.Input);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ShiftDrQueuesOneScanThatReadsTdoAndReturnsIt()
    {
        var adapter = new RecordingAdapter
        {
            OnExecute = q => ((ScanCommand)q.Commands[0]).TdoBuffer!.Write(0, [0x3C], 8),
        };

        var tdo = await adapter.ShiftDrAsync(BitString.FromUInt128(0xC3, 8), TapState.PauseDr, Ct);

        var scan = Assert.IsType<ScanCommand>(Assert.Single(Assert.Single(adapter.Executed).Commands));
        Assert.Equal(ScanRegister.Dr, scan.Register);
        Assert.True(scan.ReadTdo);
        Assert.Equal(TapState.PauseDr, scan.EndState);
        Assert.Equal(BitString.FromUInt128(0xC3, 8), scan.Tdi);
        Assert.Equal(BitString.FromUInt128(0x3C, 8), tdo);
    }

    [Fact]
    public async Task ShiftIrReturnsTheCapturedBits()
    {
        var adapter = new RecordingAdapter
        {
            OnExecute = q => ((ScanCommand)q.Commands[0]).TdoBuffer![0] = true,
        };

        var tdo = await adapter.ShiftIrAsync(BitString.FromUInt128(0x06, 6), ct: Ct);

        var scan = Assert.IsType<ScanCommand>(Assert.Single(Assert.Single(adapter.Executed).Commands));
        Assert.Equal(ScanRegister.Ir, scan.Register);
        Assert.Equal(BitString.FromUInt128(0x01, 6), tdo);
    }

    [Fact]
    public async Task ReadIdcodeLoadsTheInstructionAndReadsTheIdcode()
    {
        // a model like K7: IR 5 bits, IDCODE by 0x02
        var model = new TapChainModel(ChainDescription.SingleNode(irBits: 5, idcode: 0x006A_0003, idcodeInstruction: 0x02));
        await using var adapter = new FakeJtagAdapter(model, []);
        await adapter.OpenAsync(Ct);

        Assert.Equal(0x006A_0003u, await adapter.ReadIdcodeAsync(irBits: 5, instruction: 0x02, Ct));
    }

    [Fact]
    public async Task ReadIdcodeAfterTapResetNeedsNoIrLength()
    {
        // IR of 8 bits holding BYPASS: the reset alone brings IDCODE back
        var model = new TapChainModel(ChainDescription.SingleNode(irBits: 8, idcode: 0x402F_2003, idcodeInstruction: 0x02));
        await using var adapter = new FakeJtagAdapter(model, []);
        await adapter.OpenAsync(Ct);
        await adapter.ShiftIrAsync(BitString.AllOnes(8), ct: Ct);

        Assert.Equal(0x402F_2003u, await adapter.ReadIdcodeAfterTapResetAsync(Ct));
    }

    [Fact]
    public async Task ReadIdcodeAfterTapResetQueuesTheResetThenTheDrScanInOneQueue()
    {
        var adapter = new RecordingAdapter();

        await adapter.ReadIdcodeAfterTapResetAsync(Ct);

        var commands = Assert.Single(adapter.Executed).Commands;
        Assert.Equal(2, commands.Count);
        Assert.IsType<ResetTapCommand>(commands[0]);
        var dr = Assert.IsType<ScanCommand>(commands[1]);
        Assert.Equal(ScanRegister.Dr, dr.Register);
        Assert.Equal(BitString.AllZeros(32), dr.Tdi);
        Assert.True(dr.ReadTdo);
        Assert.Equal(TapState.RunTestIdle, dr.EndState);
    }

    [Fact]
    public async Task ReadIdcodeQueuesTheIrScanThenTheDrScanInOneQueue()
    {
        var adapter = new RecordingAdapter();

        await adapter.ReadIdcodeAsync(irBits: 5, instruction: 0x02, Ct);

        var commands = Assert.Single(adapter.Executed).Commands;
        Assert.Equal(2, commands.Count);
        var ir = Assert.IsType<ScanCommand>(commands[0]);
        var dr = Assert.IsType<ScanCommand>(commands[1]);
        Assert.Equal(ScanRegister.Ir, ir.Register);
        Assert.Equal(BitString.FromUInt128(0x02, 5), ir.Tdi);
        Assert.Equal(TapState.RunTestIdle, ir.EndState);
        Assert.Equal(ScanRegister.Dr, dr.Register);
        Assert.Equal(32, dr.Tdi.Length);
        Assert.True(dr.ReadTdo);
        Assert.Equal(TapState.RunTestIdle, dr.EndState);
    }

    [Theory]
    [InlineData(0, 0u)]
    [InlineData(33, 1u)]
    [InlineData(5, 0x20u)]
    public async Task ReadIdcodeRefusesAnIrThatDoesNotFit(int irBits, uint instruction)
    {
        var adapter = new RecordingAdapter();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await adapter.ReadIdcodeAsync(irBits, instruction, Ct));

        Assert.Empty(adapter.Executed);
    }

    [Theory]
    [InlineData(5)]                             // K7, K8 rev A-E
    [InlineData(8)]                             // K8 F/G
    [InlineData(2)]
    [InlineData(32)]
    public async Task MeasureIrLengthFindsTheLengthAndLeavesBypass(int irBits)
    {
        var model = new TapChainModel(ChainDescription.SingleNode(irBits, idcode: 0x006A_0003, idcodeInstruction: 0x02));
        await using var adapter = new FakeJtagAdapter(model, []);
        await adapter.OpenAsync(Ct);

        var ir = await adapter.MeasureIrLengthAsync(ct: Ct);

        Assert.Equal(new IrMeasurement(irBits, 0b01), ir);
        Assert.Equal(irBits == 32 ? uint.MaxValue : (1u << irBits) - 1, model.Instruction(0));
        Assert.Equal(TapState.RunTestIdle, model.State);
    }

    [Fact]
    public async Task MeasureIrLengthQueuesOneIrScanThatEndsInOnes()
    {
        var adapter = new RecordingAdapter
        {
            // a 5-bit IR: the capture 00001, then the ones, the zero at 32 + 5
            OnExecute = q =>
            {
                var tdo = ((ScanCommand)q.Commands[0]).TdoBuffer!;
                for (int i = 5; i < 65; i++)
                    tdo[i] = i != 37;

                tdo[0] = true;
            },
        };

        var ir = await adapter.MeasureIrLengthAsync(ct: Ct);

        var scan = Assert.IsType<ScanCommand>(Assert.Single(Assert.Single(adapter.Executed).Commands));
        Assert.Equal(ScanRegister.Ir, scan.Register);
        Assert.Equal(BitString.Concat(BitString.AllOnes(32), BitString.AllZeros(1), BitString.AllOnes(32)), scan.Tdi);
        Assert.Equal(TapState.RunTestIdle, scan.EndState);
        Assert.Equal(new IrMeasurement(5, 0b01), ir);
    }

    [Theory]
    [InlineData(false)]                         // stuck at 0: the zero comes out at once
    [InlineData(true)]                          // stuck at 1: no zero at all
    public async Task MeasureIrLengthRefusesAStuckTdo(bool level)
    {
        var adapter = new RecordingAdapter
        {
            OnExecute = q =>
            {
                var tdo = ((ScanCommand)q.Commands[0]).TdoBuffer!;
                for (int i = 0; i < 65; i++)
                    tdo[i] = level;
            },
        };

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await adapter.MeasureIrLengthAsync(ct: Ct));
    }

    [Fact]
    public async Task MeasureIrLengthRefusesACaptureThatIsNotZeroOne()
    {
        // 5 bits capturing 00011: bit 1 is not 0
        var adapter = new RecordingAdapter
        {
            OnExecute = q =>
            {
                var tdo = ((ScanCommand)q.Commands[0]).TdoBuffer!;
                for (int i = 0; i < 65; i++)
                    tdo[i] = i is not (2 or 3 or 4 or 37);
            },
        };

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await adapter.MeasureIrLengthAsync(ct: Ct));
    }

    [Theory]
    [InlineData(5, 38)]                         // K7
    [InlineData(5, 78)]                         // K8 rev E
    [InlineData(8, 80)]
    [InlineData(5, 1)]
    public async Task MeasureDrLengthFindsTheLengthLeavesZerosAndBypass(int irBits, int bits)
    {
        var model = new TapChainModel(ChainDescription.SingleNode(irBits, idcode: 0x006A_0003, idcodeInstruction: 0x02));
        var register = new Register(bits);
        model.Attach(0, 0x06, register);
        await using var adapter = new FakeJtagAdapter(model, []);
        await adapter.OpenAsync(Ct);

        Assert.Equal(bits, await adapter.MeasureDrLengthAsync(irBits, 0x06, ct: Ct));
        Assert.Equal(BitString.AllZeros(bits), Assert.Single(register.Updates));
        Assert.Equal((1u << irBits) - 1, model.Instruction(0));
    }

    [Fact]
    public async Task MeasureDrLengthQueuesTheInstructionTheScanAndBypass()
    {
        var adapter = new RecordingAdapter
        {
            OnExecute = q => ((ScanCommand)q.Commands[1]).TdoBuffer![128 + 38] = true,
        };

        Assert.Equal(38, await adapter.MeasureDrLengthAsync(irBits: 5, instruction: 0x06, ct: Ct));

        var commands = Assert.Single(adapter.Executed).Commands;
        Assert.Equal(3, commands.Count);
        var select = Assert.IsType<ScanCommand>(commands[0]);
        var dr = Assert.IsType<ScanCommand>(commands[1]);
        var bypass = Assert.IsType<ScanCommand>(commands[2]);
        Assert.Equal(BitString.FromUInt128(0x06, 5), select.Tdi);
        Assert.Equal(ScanRegister.Dr, dr.Register);
        Assert.Equal(BitString.Concat(BitString.AllZeros(128), BitString.AllOnes(1), BitString.AllZeros(128)), dr.Tdi);
        Assert.Equal(ScanRegister.Ir, bypass.Register);
        Assert.Equal(BitString.AllOnes(5), bypass.Tdi);
        Assert.Equal(TapState.RunTestIdle, bypass.EndState);
    }

    [Fact]
    public async Task MeasureDrLengthRefusesWhenTheOneDoesNotComeOut()
    {
        var adapter = new RecordingAdapter();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await adapter.MeasureDrLengthAsync(irBits: 5, instruction: 0x06, ct: Ct));
    }

    [Theory]
    [InlineData(0, 0u, 128)]
    [InlineData(33, 1u, 128)]
    [InlineData(5, 0x20u, 128)]
    [InlineData(5, 0x06u, 0)]
    [InlineData(5, 0x06u, 1025)]
    public async Task MeasureDrLengthRefusesBadArguments(int irBits, uint instruction, int maxBits)
    {
        var adapter = new RecordingAdapter();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await adapter.MeasureDrLengthAsync(irBits, instruction, maxBits, Ct));

        Assert.Empty(adapter.Executed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(33)]
    public async Task MeasureIrLengthRefusesBadMaxBits(int maxBits)
    {
        var adapter = new RecordingAdapter();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await adapter.MeasureIrLengthAsync(maxBits, Ct));

        Assert.Empty(adapter.Executed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadLineReturnsTheLevel(bool level)
    {
        var adapter = new RecordingAdapter
        {
            OnExecute = q => ((ReadLineCommand)q.Commands[0]).SetLevel(level),
        };

        Assert.Equal(level, await adapter.ReadLineAsync(Ready, Ct));
    }

    [Fact]
    public async Task SetLineQueuesOneCommand()
    {
        var adapter = new RecordingAdapter();

        await adapter.SetLineAsync(StandardLines.Srst, true, Ct);

        var set = Assert.IsType<SetLineCommand>(Assert.Single(Assert.Single(adapter.Executed).Commands));
        Assert.Equal(StandardLines.Srst, set.Line);
        Assert.True(set.Asserted);
    }

    [Fact]
    public async Task ResetTapAndMoveToQueueOneCommandEach()
    {
        var adapter = new RecordingAdapter();

        await adapter.ResetTapAsync(Ct);
        await adapter.MoveToAsync(TapState.RunTestIdle, Ct);

        Assert.Collection(adapter.Executed,
            q => Assert.IsType<ResetTapCommand>(Assert.Single(q.Commands)),
            q => Assert.Equal(TapState.RunTestIdle, Assert.IsType<MoveCommand>(Assert.Single(q.Commands)).Target));
    }

    // a register of any length that captures a one in bit 0 and records what Update-DR wrote: the one shows that the
    // measurement does not mistake a captured bit for its marker
    private sealed class Register(int bits) : IModelDataRegister
    {
        public int Bits => bits;

        public List<BitString> Updates { get; } = [];

        public BitString Capture() => BitString.Concat(BitString.AllOnes(1), BitString.AllZeros(bits - 1));

        public void Update(BitString value) => Updates.Add(value);
    }
}
