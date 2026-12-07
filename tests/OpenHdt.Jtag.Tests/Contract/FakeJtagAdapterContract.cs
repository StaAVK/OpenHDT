using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Contract;

namespace OpenHdt.Jtag.Tests.Contract;

/// <summary>The adapter with a built-in TAP against the common contract.</summary>
public sealed class FakeJtagAdapterContract : JtagAdapterContractTests
{
    private static readonly LineId Request = new("REQ#", LineDirection.Output, ReleaseOrder: 0);
    private static readonly LineId Ready = new("RDY", LineDirection.Input);

    protected override ChainDescription Chain { get; } = ChainDescription.SingleNode(5, 0x1234_5679, idcodeInstruction: 0x02);

    protected override LineId? SafeOutput => Request;

    protected override IJtagAdapter CreateAdapter() =>
        new FakeJtagAdapter(new TapChainModel(Chain), [StandardLines.Trst, StandardLines.Srst, Request, Ready]);

    protected override bool CanObserveRelease => true;

    protected override IReadOnlyList<LineId>? ReleasedOnClose(IJtagAdapter adapter) => ((FakeJtagAdapter)adapter).ReleaseLog;
}
