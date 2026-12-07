using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Hdt.Tests.Operations;

/// <summary>
/// One modelled CPU (5-bit IR, IDCODE at 0x02) behind one of the two adapters and a <see cref="JtagHdtLink"/>, with the
/// default HDT lines and SYS_RST# wired as on the bench. The CPU is not in HDT at the start: a test halts first.
/// </summary>
internal sealed class CpuRig
{
    private const int IrBits = 5;

    private static readonly PinAssignment RequestPin = new(FtdiPin.AdBus5, ActiveLow: true);
    private static readonly PinAssignment ReadyPin = new(FtdiPin.AdBus6, ActiveLow: false);
    private static readonly PinAssignment ResetPin = new(FtdiPin.AcBus0, ActiveLow: false);

    private CpuRig(FakeHdtCpu model, IJtagAdapter adapter, JtagHdtLink link)
    {
        Model = model;
        Adapter = adapter;
        Link = link;
    }

    public FakeHdtCpu Model { get; }

    public IJtagAdapter Adapter { get; }

    public JtagHdtLink Link { get; }

    public static TheoryData<ModelFrameFormat, AdapterKind> EveryFormatAndAdapter
    {
        get
        {
            var data = new TheoryData<ModelFrameFormat, AdapterKind>();
            foreach (var format in Enum.GetValues<ModelFrameFormat>())
            {
                foreach (var kind in Enum.GetValues<AdapterKind>())
                    data.Add(format, kind);
            }

            return data;
        }
    }

    /// <summary>A new <see cref="PdmHdtCpu"/> over the one link of the rig: CPUs of the same rig share the HDT state.</summary>
    public PdmHdtCpu Cpu(CoreSelection? cores = null, HdtCpuOptions? options = null) => new(Link, cores, options);

    /// <summary>The CPU, halted from the start, and a <see cref="PdmHdtCpu"/> already in HDT.</summary>
    public static async Task<(CpuRig Rig, PdmHdtCpu Cpu, FakeHdtCpu Model)> HaltedAsync(ModelFrameFormat format, AdapterKind kind)
    {
        var rig = await OpenAsync(kind, new FakeHdtCpuOptions { Format = format, StartHalted = true });
        var cpu = rig.Cpu();
        await cpu.HaltAsync(TestContext.Current.CancellationToken);

        return (rig, cpu, rig.Model);
    }

    /// <param name="systemReset">The adapter has SYS_RST#; without it the board cannot be reset.</param>
    public static async Task<CpuRig> OpenAsync(AdapterKind kind, FakeHdtCpuOptions options, bool systemReset = true)
    {
        var cpu = new FakeHdtCpu(options);
        var model = new TapChainModel(new ChainDescription([new ChainNodeDescription(IrBits, 0x006A_0003, 0x02)]));
        cpu.AttachTo(model, 0);

        FakeHdtCpu[] wired = [cpu];
        IJtagAdapter adapter;
        if (kind == AdapterKind.Fake)
        {
            LineId[] lines = systemReset
                ? [HdtLines.DebugRequest, HdtLines.DebugReady, StandardLines.Srst]
                : [HdtLines.DebugRequest, HdtLines.DebugReady];
            var fake = new FakeJtagAdapter(model, lines);
            HdtModelLines.Connect(fake, HdtLines.DebugRequest, HdtLines.DebugReady, wired);
            HdtModelLines.ConnectSystemReset(fake, StandardLines.Srst, wired);
            adapter = fake;
        }
        else
        {
            var port = new FakeFtdiPort(model);
            HdtModelLines.Connect(port, RequestPin, ReadyPin, wired);
            HdtModelLines.ConnectSystemReset(port, ResetPin, wired);
            var lines = new Dictionary<LineId, PinAssignment>
            {
                [HdtLines.DebugRequest] = RequestPin,
                [HdtLines.DebugReady] = ReadyPin,
            };
            if (systemReset)
                lines[StandardLines.Srst] = ResetPin;

            adapter = new FtdiAdapter(new FtdiAdapterOptions { Lines = lines }, port, adapterLock: new FakeAdapterLock());
        }

        await adapter.OpenAsync(TestContext.Current.CancellationToken);

        var link = new JtagHdtLink(adapter, IrBits, new JtagHdtNode(Codec(options.Format)));

        return new CpuRig(cpu, adapter, link);
    }

    private static IHdtFrameCodec Codec(ModelFrameFormat format) => format switch
    {
        ModelFrameFormat.Frame38 => new Frame38Codec(),
        ModelFrameFormat.Frame74 => new Frame74Codec(),
        ModelFrameFormat.Frame78 => new Frame78Codec(),
        _ => new Frame80Codec(),
    };
}
