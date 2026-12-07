namespace OpenHdt.Hdt.Pipeline;

/// <summary>The CPU leaves HDT at this place of an <see cref="HdtBatch"/>: from here on it takes no frames.</summary>
public sealed class HdtLeave : IHdtBatchItem
{
    internal HdtLeave()
    {
    }
}
