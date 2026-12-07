namespace OpenHdt.Hdt.Operations;

/// <summary>The I/O ports, as a halted CPU sees them.</summary>
public interface IHdtIo
{
    ValueTask<uint> ReadIoAsync(ushort port, HdtIoWidth width, CancellationToken ct = default);

    ValueTask WriteIoAsync(ushort port, HdtIoWidth width, uint value, CancellationToken ct = default);
}
