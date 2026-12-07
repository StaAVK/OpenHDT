using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Queue;

/// <summary>Asserts or releases an output line (logical level, the adapter knows the polarity).</summary>
public sealed class SetLineCommand : JtagCommand
{
    internal SetLineCommand(LineId line, bool asserted)
    {
        Line = line;
        Asserted = asserted;
    }

    public LineId Line { get; }

    public bool Asserted { get; }
}
