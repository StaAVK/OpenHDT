namespace OpenHdt.Hdt.Pipeline;

/// <summary>
/// The system reset of the board (SYS_RST# on the bench) set or released at its place in an <see cref="HdtBatch"/>.
/// Only a link with <see cref="Link.IHdtLink.CanResetSystem"/> runs it.
/// </summary>
public sealed class HdtSystemReset : IHdtBatchItem
{
    internal HdtSystemReset(bool asserted) => Asserted = asserted;

    public bool Asserted { get; }
}
