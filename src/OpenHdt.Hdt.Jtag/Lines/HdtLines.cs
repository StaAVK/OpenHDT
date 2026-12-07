using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Hdt.Jtag.Lines;

/// <summary>The HDT side-band lines of a CPU; the adapter configuration maps them to pins.</summary>
public static class HdtLines
{
    /// <summary>DBREQ# (also DBREQ_L): asserted, it halts the CPU. Released first when the adapter closes.</summary>
    public static readonly LineId DebugRequest = new("DBREQ#", LineDirection.Output, ReleaseOrder: 0);

    /// <summary>DBRDY: asserted while the CPU is halted in HDT mode.</summary>
    public static readonly LineId DebugReady = new("DBRDY", LineDirection.Input);
}
