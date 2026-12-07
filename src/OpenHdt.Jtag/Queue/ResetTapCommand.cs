namespace OpenHdt.Jtag.Queue;

/// <summary>Brings the TAP to Test-Logic-Reset from any state (five clocks with TMS = 1 or the TRST# line, the executor decides).</summary>
public sealed class ResetTapCommand : JtagCommand
{
    internal ResetTapCommand()
    {
    }
}
