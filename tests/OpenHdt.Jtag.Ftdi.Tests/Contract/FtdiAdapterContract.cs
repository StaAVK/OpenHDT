using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Ftdi.Tests.Fakes;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Contract;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Jtag.Ftdi.Tests.Contract;

/// <summary>The FT232H adapter on the FT232H model against the common contract.</summary>
public sealed class FtdiAdapterContract : JtagAdapterContractTests
{
    private readonly Dictionary<IJtagAdapter, FakeFtdiPort> _ports = [];

    protected override ChainDescription Chain => BenchRig.Chain;

    protected override LineId? SafeOutput => BenchRig.DebugRequest;

    protected override IJtagAdapter CreateAdapter()
    {
        var port = BenchRig.Port();
        var adapter = BenchRig.Adapter(port);
        _ports[adapter] = port;
        return adapter;
    }

    protected override bool CanObserveRelease => true;

    protected override IReadOnlyList<LineId>? ReleasedOnClose(IJtagAdapter adapter) =>
        GpioReplay.Releases(_ports[adapter].Events, BenchRig.Options);
}
