using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Raw;

/// <summary>
/// HDT by numbers: registers and ports, reads and writes only. Stopping, running, stepping, resets and SMM go
/// through the run and SMM services, where their rules are; memory and the flushes are the memory service's.
/// <c>cores</c>: null is core 0; a read goes to one core, a write to one or to all.
/// </summary>
public interface IRawService
{
    ValueTask<ulong> ReadGprAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WriteGprAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask<ulong> ReadSrbAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WriteSrbAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask<ulong> ReadMsrAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask WriteMsrAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default);

    ValueTask<uint> ReadIoAsync(ushort port, int bytes, CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>Ports CF8-CFF are written as given: PCI has no guard.</summary>
    ValueTask WriteIoAsync(ushort port, int bytes, uint value, CoreSelection? cores = null, CancellationToken ct = default);
}
