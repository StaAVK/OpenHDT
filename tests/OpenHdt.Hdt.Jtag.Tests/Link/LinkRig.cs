using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Pipeline;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Hdt.Jtag.Tests.Link;

/// <summary>
/// One modelled CPU behind <see cref="FakeJtagAdapter"/> (a 5-bit IR, IDCODE at 0x02, the default HDT lines) and a
/// <see cref="JtagHdtLink"/> over it, the CPU in HDT at the start.
/// </summary>
internal sealed class LinkRig
{
    private const int IrBits = 5;

    private LinkRig(FakeHdtCpuOptions cpu, JtagHdtLinkOptions? options, bool systemReset)
    {
        Cpu = new FakeHdtCpu(cpu);
        Model = new TapChainModel(new ChainDescription([new ChainNodeDescription(IrBits, 0x006A_0003, 0x02)]));
        Cpu.AttachTo(Model, 0);

        LineId[] lines = systemReset
            ? [HdtLines.DebugRequest, HdtLines.DebugReady, StandardLines.Srst]
            : [HdtLines.DebugRequest, HdtLines.DebugReady];
        var fake = new FakeJtagAdapter(Model, lines);
        HdtModelLines.Connect(fake, HdtLines.DebugRequest, HdtLines.DebugReady, [Cpu]);
        Adapter = new RecordingAdapter(fake);
        Link = new JtagHdtLink(Adapter, IrBits, new JtagHdtNode(Codec(cpu.Format)), options);
    }

    public FakeHdtCpu Cpu { get; }

    public TapChainModel Model { get; }

    public RecordingAdapter Adapter { get; }

    public JtagHdtLink Link { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HdtBatch NewBatch() => new(Link.Codec);

    public static Task<LinkRig> OpenAsync(FakeHdtCpuOptions cpu) => OpenAsync(null, cpu);

    /// <param name="systemReset">The adapter has SRST#.</param>
    public static async Task<LinkRig> OpenAsync(JtagHdtLinkOptions? options, FakeHdtCpuOptions cpu, bool systemReset = false)
    {
        var rig = new LinkRig(cpu, options, systemReset);
        await rig.Adapter.OpenAsync(Ct);

        // entering HDT sends nothing; the IR is selected by the first transfer with commands
        var enter = rig.NewBatch();
        enter.Enter();
        await rig.Link.ExecuteAsync(enter, Ct);
        rig.Adapter.Transfers.Clear();

        return rig;
    }

    /// <summary>Takes the CPU out of HDT and forgets the transfer that did it.</summary>
    public async Task LeaveAsync()
    {
        var leave = NewBatch();
        leave.Leave();
        await Link.ExecuteAsync(leave, Ct);
        Adapter.Transfers.Clear();
    }

    public static FakeHdtCpuOptions Halted(ModelFrameFormat format = ModelFrameFormat.Frame38, int cores = 1) =>
        new() { Format = format, Cores = cores, StartHalted = true };

    public static IHdtFrameCodec Codec(ModelFrameFormat format) => format switch
    {
        ModelFrameFormat.Frame38 => new Frame38Codec(),
        ModelFrameFormat.Frame74 => new Frame74Codec(),
        ModelFrameFormat.Frame78 => new Frame78Codec(),
        _ => new Frame80Codec(),
    };
}
