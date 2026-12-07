namespace OpenHdt.Session.Pci;

/// <summary>
/// PCI configuration space through ports CF8/CFC of the halted CPU, mechanism #1: bytes 0..FF of a function. CF8 is read
/// at the start of a call, checked after the first address is written and put back at the end, so a live BIOS halted
/// between its own OUT CF8 and IN CFC goes on with its register. Nothing written is refused: a bridge I/O window over
/// CF8/CFC breaks the access until a board reset, and the call says so.
/// </summary>
public interface IPciService
{
    /// <summary>Bytes <paramref name="start"/> .. <paramref name="start"/> + <paramref name="length"/> - 1, any of
    /// 0..FF: the covering dwords are read and cut, a read of the configuration space changes nothing.</summary>
    /// <exception cref="InvalidOperationException">CF8 does not take the address.</exception>
    ValueTask<byte[]> ReadAsync(PciAddress function, int start, int length, CancellationToken ct = default);

    /// <summary>
    /// The bytes of <paramref name="data"/> from <paramref name="start"/> on, in aligned accesses of 4, 2 and 1 bytes: no
    /// byte outside is written, a write of one back would clear its write-one-to-clear bits (Status, +06).
    /// </summary>
    /// <exception cref="InvalidOperationException">CF8 does not take the address, or no longer does after the write.</exception>
    ValueTask WriteAsync(PciAddress function, int start, ReadOnlyMemory<byte> data, CancellationToken ct = default);
}
