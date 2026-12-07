using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Probe;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Hdt.Tests.Model;

/// <summary>One modelled CPU on a K7-like node (IR of 5 bits, IDCODE at 0x02) behind <see cref="FakeJtagAdapter"/>.</summary>
internal sealed class ModelRig
{
    public static readonly LineId Request = HdtLines.DebugRequest;
    public static readonly LineId Ready = HdtLines.DebugReady;

    private const int IrBits = 5;

    public ModelRig(FakeHdtCpuOptions options, uint idcode = 0x006A_0003)
    {
        Cpu = new FakeHdtCpu(options);
        Chain = new TapChainModel(ChainDescription.SingleNode(IrBits, idcode, 0x02));
        Cpu.AttachTo(Chain, 0);
        Adapter = new FakeJtagAdapter(Chain, [Request, Ready]);
        HdtModelLines.Connect(Adapter, Request, Ready, Cpu);
        Codec = options.Format switch
        {
            ModelFrameFormat.Frame38 => new Frame38Codec(),
            ModelFrameFormat.Frame74 => new Frame74Codec(),
            ModelFrameFormat.Frame78 => new Frame78Codec(),
            _ => new Frame80Codec(),
        };
    }

    public FakeHdtCpu Cpu { get; }

    public TapChainModel Chain { get; }

    public FakeJtagAdapter Adapter { get; }

    public IHdtFrameCodec Codec { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<ModelRig> OpenAsync(FakeHdtCpuOptions options)
    {
        var rig = new ModelRig(options);
        await rig.Adapter.OpenAsync(Ct);
        await rig.SelectAsync(FakeHdtCpu.Instruction);

        return rig;
    }

    public async Task SelectAsync(uint instruction)
    {
        var queue = new JtagQueue();
        queue.ScanIr(BitString.FromUInt128(instruction, IrBits));
        await Adapter.ExecuteAsync(queue, Ct);
    }

    public BitString Frame(byte command, ulong value, CoreSelection? cores = null) =>
        Codec.Pack(command, value, cores ?? CoreSelection.All);

    public BitString Nop() => BitString.AllZeros(Codec.Bits);

    /// <summary>Shifts the frames in one queue and returns what came back for each.</summary>
    public async Task<BitString[]> ScanAsync(params BitString[] frames)
    {
        var queue = new JtagQueue();
        var scans = frames.Select(f => queue.ScanDr(f, readTdo: true)).ToArray();
        await Adapter.ExecuteAsync(queue, Ct);

        return [.. scans.Select(s => s.Tdo)];
    }

    /// <summary>A command and the NOP after it: the decoded answer to the command.</summary>
    public async Task<HdtResponse> CommandAsync(byte command, ulong value, CoreSelection? cores = null)
    {
        var answers = await ScanAsync(Frame(command, value, cores), Nop());

        return Codec.Unpack(answers[1]);
    }

    public ValueTask SetRequestAsync(bool asserted) => Adapter.SetLineAsync(Request, asserted, Ct);

    public ValueTask<bool> ReadReadyAsync() => Adapter.ReadLineAsync(Ready, Ct);
}
