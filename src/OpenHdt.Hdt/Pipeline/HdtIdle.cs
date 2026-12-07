namespace OpenHdt.Hdt.Pipeline;

/// <summary>A pause at its place in an <see cref="HdtBatch"/>; the link turns it into its own units (TCK clocks).</summary>
public sealed class HdtIdle : IHdtBatchItem
{
    internal HdtIdle(TimeSpan duration) => Duration = duration;

    public TimeSpan Duration { get; }
}
