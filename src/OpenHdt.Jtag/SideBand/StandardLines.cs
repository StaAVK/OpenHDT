namespace OpenHdt.Jtag.SideBand;

/// <summary>The lines every JTAG target may have. Protocol and board lines are declared by their own layers.</summary>
public static class StandardLines
{
    /// <summary>TRST#: asynchronous reset of the TAP controller.</summary>
    public static readonly LineId Trst = new("TRST#", LineDirection.Output);

    /// <summary>SRST#: system reset of the target (on the bench this is SYS_RST#, the motherboard reset).</summary>
    public static readonly LineId Srst = new("SRST#", LineDirection.Output);
}
