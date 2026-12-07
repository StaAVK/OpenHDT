namespace OpenHdt.Hdt.Pipeline;

/// <summary>
/// A look at the debug ready of the CPU (DBRDY on the board) at its place in an <see cref="HdtBatch"/>; readable after the
/// batch has run.
/// </summary>
public sealed class HdtReadDebugReady : IHdtBatchItem
{
    private bool? _level;

    internal HdtReadDebugReady()
    {
    }

    /// <summary>True = the CPU is halted in HDT.</summary>
    public bool Level => _level ?? throw new InvalidOperationException("the batch has not run, or failed before this read");

    /// <summary>Executor side: the link sets the level it read.</summary>
    public void SetLevel(bool level) => _level = level;
}
