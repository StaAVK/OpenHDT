using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.Memory;

/// <summary>
/// Sets the cache mode of a memory access for the time of the exchange and puts the previous one back: the whole SRB
/// PHYS_TYPE, the destination with it, which also picks the access (block or single). Nothing is kept between calls:
/// what a raw write of the SRB left stays the caller's business. Each core has its PHYS_TYPE: the access goes through
/// the cores of the mask, which the caller has checked.
/// </summary>
internal sealed class CacheModeSwitcher(Func<CoreSelection, IHdtCpu> cpus, uint physTypeSrb,
    IReadOnlyDictionary<HdtMemoryDestination, HdtMemoryAccess> access)
{
    public async ValueTask<byte[]> ReadAsync(CoreSelection core, HdtPhysType physType, ulong address, int length, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var mode = Access(physType.Destination);
        var cpu = cpus(core);

        return await InPhysTypeAsync(cpu, physType, () => cpu.ReadMemoryAsync(address, length, mode, ct), ct);
    }

    public async ValueTask WriteAsync(CoreSelection cores, HdtPhysType physType, ulong address, ReadOnlyMemory<byte> data,
        CancellationToken ct = default)
    {
        var mode = Access(physType.Destination);
        var cpu = cpus(cores);
        await InPhysTypeAsync(cpu, physType, async () =>
        {
            await cpu.WriteMemoryAsync(address, data, mode, ct);

            return true;
        }, ct);
    }

    private HdtMemoryAccess Access(HdtMemoryDestination destination) =>
        access.TryGetValue(destination, out var mode)
            ? mode
            : throw new ArgumentException($"no memory access configured for {destination}", nameof(destination));

    // a write to every core reads the saved value of core 0 and puts it back into all: what the debugger left there,
    // the same in each
    private async ValueTask<T> InPhysTypeAsync<T>(IHdtCpu cpu, HdtPhysType physType, Func<ValueTask<T>> operation, CancellationToken ct)
    {
        ulong saved = await (cpu.Cores.IsAll ? cpus(CoreSelection.Single(0)) : cpu).ReadSrbAsync(physTypeSrb, ct);
        if (saved == physType.Value)
            return await operation();

        await cpu.WriteSrbAsync(physTypeSrb, physType.Value, ct);
        try
        {
            return await operation();
        }
        finally
        {
            // put back even after a failure or a cancel, as long as the CPU still takes frames
            if (cpu.IsInHdt)
                await cpu.WriteSrbAsync(physTypeSrb, saved, CancellationToken.None);
        }
    }
}
