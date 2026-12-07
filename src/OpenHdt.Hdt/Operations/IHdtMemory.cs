namespace OpenHdt.Hdt.Operations;

/// <summary>
/// Physical memory with what the SRB PHYS_TYPE holds now (where the request goes, its cache mode): the layers above set
/// it. The access is the caller's.
/// </summary>
public interface IHdtMemory
{
    ValueTask<byte[]> ReadMemoryAsync(ulong address, int length, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default);

    ValueTask WriteMemoryAsync(ulong address, ReadOnlyMemory<byte> data, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default);
}
