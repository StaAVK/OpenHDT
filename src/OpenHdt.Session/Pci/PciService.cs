using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.Pci;

/// <summary>Through the ports of the CPU of the lease.</summary>
internal sealed class PciService(IHdtCpu cpu) : IPciService
{
    private const ushort AddressPort = 0xCF8;
    private const ushort DataPort = 0xCFC;
    private const int ConfigBytes = 256;

    public async ValueTask<byte[]> ReadAsync(PciAddress function, int start, int length, CancellationToken ct = default)
    {
        Check(function, start, length);

        // the dwords that cover the range
        int first = start & ~3;
        int end = (start + length + 3) & ~3;
        var dwords = new byte[end - first];

        uint saved = await cpu.ReadIoAsync(AddressPort, HdtIoWidth.Dword, ct);
        try
        {
            for (int offset = first; offset < end; offset += 4)
            {
                // CF8 can only have been lost to a write before this call, so only the first address is checked
                await SelectAsync(ConfigAddress(function, offset), check: offset == first, ct);
                uint dword = await cpu.ReadIoAsync(DataPort, HdtIoWidth.Dword, ct);
                BitConverter.TryWriteBytes(dwords.AsSpan(offset - first, 4), dword);
            }
        }
        finally
        {
            await cpu.WriteIoAsync(AddressPort, HdtIoWidth.Dword, saved, CancellationToken.None);
        }

        return dwords.AsSpan(start - first, length).ToArray();
    }

    public async ValueTask WriteAsync(PciAddress function, int start, ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        Check(function, start, data.Length);

        var written = new HashSet<uint>();
        uint saved = await cpu.ReadIoAsync(AddressPort, HdtIoWidth.Dword, ct);
        try
        {
            int offset = start;
            while (offset < start + data.Length)
            {
                // the widest access aligned at the offset that stays inside the data
                int left = start + data.Length - offset;
                int size = offset % 4 == 0 && left >= 4 ? 4 : offset % 2 == 0 && left >= 2 ? 2 : 1;
                var bytes = data.Span.Slice(offset - start, size);
                uint value = size switch
                {
                    4 => BitConverter.ToUInt32(bytes),
                    2 => BitConverter.ToUInt16(bytes),
                    _ => bytes[0],
                };

                uint address = ConfigAddress(function, offset);
                await SelectAsync(address, check: offset == start, ct);
                await cpu.WriteIoAsync((ushort)(DataPort + (offset & 3)), HdtIoWidths.FromBytes(size), value, ct);
                written.Add(address);
                offset += size;
            }
        }
        finally
        {
            await cpu.WriteIoAsync(AddressPort, HdtIoWidth.Dword, saved, CancellationToken.None);
        }

        // the write itself may have opened a bridge window over CF8; CF8 holds the address of the write, so only a different
        // value put back shows it (2026-11-08) [H]
        if (!written.Contains(saved) && await cpu.ReadIoAsync(AddressPort, HdtIoWidth.Dword, CancellationToken.None) != saved)
        {
            throw new InvalidOperationException(
                $"the write to {function} +{start:X2} was made, but CF8 does not take writes any more: a PCI bridge I/O window "
                + "probably covers CF8/CFC now; only a board reset brings the configuration access back");
        }
    }

    // a write to CF8 that does not take is no error for the CPU, and CFC then answers for the old address (2026-11-08) [H]
    private async ValueTask SelectAsync(uint address, bool check, CancellationToken ct)
    {
        await cpu.WriteIoAsync(AddressPort, HdtIoWidth.Dword, address, ct);
        if (!check)
            return;

        uint back = await cpu.ReadIoAsync(AddressPort, HdtIoWidth.Dword, ct);
        if (back != address)
        {
            throw new InvalidOperationException(
                $"CF8 does not take the address {address:X8} (reads back {back:X8}): a PCI bridge I/O window probably covers "
                + "CF8/CFC; only a board reset brings the configuration access back");
        }
    }

    private static uint ConfigAddress(PciAddress function, int offset) =>
        0x8000_0000u | (uint)(function.Bus << 16 | function.Device << 11 | function.Function << 8 | offset & 0xFC);

    private static void Check(PciAddress function, int start, int length)
    {
        if (function.Bus is < 0 or > 255 || function.Device is < 0 or > 31 || function.Function is < 0 or > 7)
            throw new ArgumentOutOfRangeException(nameof(function), $"{function}: bus 0..FF, device 0..1F, function 0..7");

        if (start is < 0 or >= ConfigBytes)
            throw new ArgumentOutOfRangeException(nameof(start), $"{start:X}: 0..FF");

        if (length < 1 || start + length > ConfigBytes)
            throw new ArgumentOutOfRangeException(nameof(length), $"{length}: 1 byte or more, up to byte FF from {start:X2}");
    }
}
