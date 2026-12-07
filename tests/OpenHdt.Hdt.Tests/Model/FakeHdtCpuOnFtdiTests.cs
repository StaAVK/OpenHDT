using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Probe;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Hdt.Tests.Model;

/// <summary>The CPU model behind the whole FT232H stack: MPSSE stream, GPIO pins with their polarity, the chain model.</summary>
public sealed class FakeHdtCpuOnFtdiTests
{
    private static readonly PinAssignment RequestPin = new(FtdiPin.AdBus5, ActiveLow: true);
    private static readonly PinAssignment ReadyPin = new(FtdiPin.AdBus6, ActiveLow: false);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task HaltsThroughPins_AndReadsRip()
    {
        var cpu = new FakeHdtCpu(new FakeHdtCpuOptions { HaltReads = 2 });
        cpu.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE858;
        var chain = new TapChainModel(ChainDescription.SingleNode(5, 0x006A_0003, 0x02));
        cpu.AttachTo(chain, 0);
        var port = new FakeFtdiPort(chain);
        HdtModelLines.Connect(port, RequestPin, ReadyPin, cpu);
        var options = new FtdiAdapterOptions
        {
            Lines = new Dictionary<LineId, PinAssignment>
            {
                [ModelRig.Request] = RequestPin,
                [ModelRig.Ready] = ReadyPin,
            },
        };
        await using var adapter = new FtdiAdapter(options, port, adapterLock: new FakeAdapterLock());
        await adapter.OpenAsync(Ct);

        Assert.False(cpu.DebugRequest);

        await adapter.SetLineAsync(ModelRig.Request, true, Ct);
        bool first = await adapter.ReadLineAsync(ModelRig.Ready, Ct);
        bool second = await adapter.ReadLineAsync(ModelRig.Ready, Ct);

        Assert.True(cpu.DebugRequest);
        Assert.False(first);
        Assert.True(second);

        var codec = new Frame38Codec();
        var frame = codec.Pack(0x2, FakeHdtCore.Rip, CoreSelection.All);
        var queue = new JtagQueue();
        queue.ScanIr(BitString.FromUInt128(FakeHdtCpu.Instruction, 5));
        queue.ScanDr(frame);
        var answer = queue.ScanDr(BitString.AllZeros(38), readTdo: true);
        await adapter.ExecuteAsync(queue, Ct);

        Assert.Equal(new HdtResponse(true, 0xE858, 0x01), codec.Unpack(answer.Tdo));
        Assert.Empty(cpu.Violations);
    }
}
