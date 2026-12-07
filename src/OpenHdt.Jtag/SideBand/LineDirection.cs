namespace OpenHdt.Jtag.SideBand;

/// <summary>Direction of a side-band line as seen from the adapter.</summary>
public enum LineDirection
{
    /// <summary>The adapter reads the line (for example DBRDY).</summary>
    Input,

    /// <summary>The adapter drives the line (for example TRST#, DBREQ#).</summary>
    Output,
}
