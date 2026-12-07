namespace OpenHdt.Jtag.Queue;

/// <summary>
/// <see cref="Clocks"/> TCK clocks in the current state. The executor refuses it unless the TAP is in Run-Test/Idle,
/// Pause-DR or Pause-IR: in a Shift state the clocks would shift data. This is the only way to get a guaranteed
/// pause between commands.
/// </summary>
public sealed class IdleCommand : JtagCommand
{
    internal IdleCommand(int clocks) => Clocks = clocks;

    public int Clocks { get; }
}
