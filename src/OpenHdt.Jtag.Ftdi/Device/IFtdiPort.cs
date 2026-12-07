namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>
/// Raw byte pipe to an FT232H. Synchronous because the D2XX driver blocks; the adapter boundary above it is the
/// asynchronous one. Tests plug in a software model. Failures are <c>JtagAdapterException</c>s.
/// </summary>
public interface IFtdiPort : IDisposable
{
    bool IsOpen { get; }

    void Open(FtdiDeviceSelector device);

    /// <summary>
    /// True when the chip is still in MPSSE mode, as a killed process leaves it: the GPIO bytes are asked for without
    /// resetting anything, and only an MPSSE engine answers. Call it after <see cref="Open"/> and before <see cref="Configure"/>.
    /// </summary>
    bool IsMpsseActive();

    /// <summary>Chip reset, USB parameters, latency timer, MPSSE mode, purge. The pins float until they are set again.</summary>
    void Configure(FtdiPortOptions options);

    /// <summary>Drops whatever is in the chip's buffers in both directions.</summary>
    void Purge();

    /// <summary>Leaves MPSSE mode (all pins become inputs) and closes the handle. Safe to call twice.</summary>
    void Close();

    void Write(ReadOnlySpan<byte> data);

    /// <summary>Reads up to <c>buffer.Length</c> bytes; returns fewer only when <paramref name="timeout"/> expires.</summary>
    int Read(Span<byte> buffer, TimeSpan timeout);
}
