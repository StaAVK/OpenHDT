using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.SoftTap.Primitives;

/// <summary>Side-band lines of an adapter that only shifts bits. Like <see cref="ITapPrimitives"/>, these only record work.</summary>
public interface ILinePrimitives
{
    /// <summary>Drives an output to the asserted or released level (the adapter knows the polarity).</summary>
    void SetLine(LineId line, bool asserted);

    /// <summary>Reads a line at this point of the work; the level goes to <paramref name="target"/> when the adapter flushes.</summary>
    void ReadLine(ReadLineCommand target);
}
