namespace OpenHdt.Hdt.Pipeline;

/// <summary>The debug request of the CPU (DBREQ# on the board) set or released at its place in an <see cref="HdtBatch"/>.</summary>
public sealed class HdtDebugRequest : IHdtBatchItem
{
    internal HdtDebugRequest(bool asserted) => Asserted = asserted;

    public bool Asserted { get; }
}
