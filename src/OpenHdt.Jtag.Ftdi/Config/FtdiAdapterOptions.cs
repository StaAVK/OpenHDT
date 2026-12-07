using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Ftdi.Config;

/// <summary>
/// Settings of an FT232H adapter. The pin map refers to lines of other layers (HDT, board), which this library does not
/// know, so the application builds it at its composition root.
/// </summary>
public sealed record FtdiAdapterOptions
{
    public FtdiDeviceSelector Device { get; init; }

    public FtdiPortOptions Port { get; init; } = new();

    /// <summary>
    /// TCK in Hz. Through the level shifters of the bench 10 MHz and below ran without errors, 15 MHz failed (2026-10-27).
    /// </summary>
    public int TckHz { get; init; } = 10_000_000;

    /// <summary>Which pin carries each logical line, with its polarity.</summary>
    public IReadOnlyDictionary<LineId, PinAssignment> Lines { get; init; } = new Dictionary<LineId, PinAssignment>();

    /// <summary>
    /// Output enable of the level translators: adapter hardware, invisible above. Switched on last when the adapter opens
    /// and off last when it closes, so that no line floats while the translators drive the target.
    /// </summary>
    public PinAssignment? OutputEnable { get; init; }

    /// <summary>
    /// When the chip is still in MPSSE mode from a killed process, put its pins into the resting state through that
    /// session before the chip is reset: a reset would let the pins float while the translators still drive the target.
    /// </summary>
    public bool AdoptOrphanedSession { get; init; } = true;

    /// <summary>
    /// How long opening waits for another OpenHDT process to give the adapter up: short calls of an MCP server
    /// and a Python script take turns without errors.
    /// </summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Answer bytes per USB transfer.
    /// </summary>
    public int AnswerBytesPerTransfer { get; init; } = 384;

    /// <summary>
    /// Command bytes per USB transfer.
    /// </summary>
    public int CommandBytesPerTransfer { get; init; } = 4096;
}
