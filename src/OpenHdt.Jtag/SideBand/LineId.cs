namespace OpenHdt.Jtag.SideBand;

/// <summary>
/// A logical side-band line. The layer that needs the line declares it once as a static field (TRST# and SRST# in
/// <see cref="StandardLines"/>, the HDT lines in the HDT layer); the adapter configuration maps it to a pin and a polarity.
/// Levels are always logical: <c>true</c> means asserted, whatever the pin polarity.
/// </summary>
/// <param name="Name">Name as on the schematic, for messages and configuration.</param>
/// <param name="Direction">Whether the adapter drives or reads the line.</param>
/// <param name="ReleaseOrder">
/// Outputs are released in ascending order when the adapter closes. The line that halts the CPU (DBREQ#) goes first,
/// so that the target is never left half way through a debug request.
/// </param>
public readonly record struct LineId(string Name, LineDirection Direction, int ReleaseOrder = 100)
{
    public override string ToString() => Name;
}
