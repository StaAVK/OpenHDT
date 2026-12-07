using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Queue;

/// <summary>Reads a line at this point of the queue (logical level: true = asserted).</summary>
public sealed class ReadLineCommand : JtagCommand
{
    private bool _level;

    internal ReadLineCommand(LineId line) => Line = line;

    public LineId Line { get; }

    /// <summary>The level read. Readable after execution.</summary>
    public bool Level
    {
        get
        {
            RequireExecuted();
            return _level;
        }
    }

    /// <summary>Executor side: stores the level read.</summary>
    public void SetLevel(bool asserted) => _level = asserted;
}
