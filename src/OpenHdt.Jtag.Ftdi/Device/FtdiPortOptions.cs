namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>USB settings of the FTDI port.</summary>
public sealed record FtdiPortOptions
{
    /// <summary>Latency timer in ms: how long the chip waits before sending a partly filled answer packet.</summary>
    public int LatencyMs { get; init; } = 1;

    /// <summary>How long a read or write may take before it counts as failed.</summary>
    public TimeSpan IoTimeout { get; init; } = TimeSpan.FromSeconds(1);
}
