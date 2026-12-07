using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Queue;

/// <summary>Moves the TAP to a stable state along whatever path the executor chooses.</summary>
public sealed class MoveCommand : JtagCommand
{
    internal MoveCommand(TapState target) => Target = target;

    public TapState Target { get; }
}
