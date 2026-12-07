namespace OpenHdt.Hdt.Jtag.Link;

public sealed record JtagHdtLinkOptions
{
    /// <summary>
    /// Run-Test/Idle clocks between DR scans. 4 is 0.4 µs at 10 MHz: without the pause the K7 did not keep up at that
    /// clock [H].
    /// </summary>
    public int ScanGapClocks { get; init; } = 4;

    /// <summary>NOP polls, one transfer each, for a command that waits until ready.</summary>
    public int ReadyPolls { get; init; } = 100;
}
