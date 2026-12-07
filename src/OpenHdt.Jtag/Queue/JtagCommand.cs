namespace OpenHdt.Jtag.Queue;

/// <summary>
/// One command of a <see cref="JtagQueue"/>. Commands are created only by the queue, so that every command has been
/// validated once, in one place. Commands with a result expose it only after the queue has been executed.
/// </summary>
public abstract class JtagCommand
{
    private protected JtagCommand()
    {
    }

    /// <summary>Set by <see cref="JtagQueue.MarkExecuted"/>; results may be read from then on.</summary>
    public bool IsExecuted { get; private set; }

    internal void MarkExecuted()
    {
        OnExecuted();
        IsExecuted = true;
    }

    /// <summary>Called once, when the queue has run: a command turns what the executor wrote into its result.</summary>
    private protected virtual void OnExecuted()
    {
    }

    private protected void RequireExecuted()
    {
        if (!IsExecuted)
            throw new InvalidOperationException("the result is available only after the queue has been executed");
    }
}
