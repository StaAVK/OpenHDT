using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Jtag.Ftdi.Tests.Fakes;

/// <summary>An FT232H adapter wired like the bench on top of the FT232H and chain models.</summary>
internal static class BenchRig
{
    public const uint Idcode = 0x006A_0003;

    // the HDT lines belong to the HDT layer; these stand-ins have the same wiring
    public static readonly LineId DebugRequest = new("DBREQ#", LineDirection.Output, ReleaseOrder: 0);
    public static readonly LineId DebugReady = new("DBRDY", LineDirection.Input);

    public static readonly PinAssignment OutputEnable = new(FtdiPin.AcBus1, ActiveLow: false);

    public static FtdiAdapterOptions Options => new()
    {
        Lines = new Dictionary<LineId, PinAssignment>
        {
            [StandardLines.Trst] = new(FtdiPin.AdBus4, ActiveLow: true),
            [DebugRequest] = new(FtdiPin.AdBus5, ActiveLow: true),
            [DebugReady] = new(FtdiPin.AdBus6, ActiveLow: false),
            [StandardLines.Srst] = new(FtdiPin.AcBus0, ActiveLow: false),
        },
        OutputEnable = OutputEnable,
    };

    // like K7: IR of 5 bits, IDCODE selected by instruction 0x02
    public static ChainDescription Chain => ChainDescription.SingleNode(5, Idcode, idcodeInstruction: 0x02);

    public static FakeFtdiPort Port() => new(new TapChainModel(Chain));

    // a lock of its own: a test never takes or waits for the lock of the real adapter
    public static FtdiAdapter Adapter(FakeFtdiPort port, FtdiAdapterOptions? options = null) =>
        new(options ?? Options, port, adapterLock: new FakeAdapterLock(port.Events));
}
