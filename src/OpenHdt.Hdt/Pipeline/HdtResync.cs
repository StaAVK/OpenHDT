namespace OpenHdt.Hdt.Pipeline;

/// <summary>
/// Brings the delivery into a known state at this place of an <see cref="HdtBatch"/>; what that means is the link's
/// business (a JTAG link resets the TAP).
/// </summary>
public sealed class HdtResync : IHdtBatchItem
{
    internal HdtResync()
    {
    }
}
