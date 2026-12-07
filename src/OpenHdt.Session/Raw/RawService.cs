using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.Raw;

/// <summary>Through the CPU of the lease, which also marks writes of the architectural context.</summary>
internal sealed class RawService(Func<CoreSelection, IHdtCpu> cpus, CoreRoster roster) : IRawService
{
    public async ValueTask<ulong> ReadGprAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await ReaderAsync(cores, ct)).ReadGprByNumberAsync(number, ct);

    public async ValueTask WriteGprAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await WriterAsync(cores, ct)).WriteGprByNumberAsync(number, value, ct);

    public async ValueTask<ulong> ReadSrbAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await ReaderAsync(cores, ct)).ReadSrbAsync(number, ct);

    public async ValueTask WriteSrbAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await WriterAsync(cores, ct)).WriteSrbAsync(number, value, ct);

    public async ValueTask<ulong> ReadMsrAsync(uint number, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await ReaderAsync(cores, ct)).ReadMsrAsync(number, ct);

    public async ValueTask WriteMsrAsync(uint number, ulong value, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await WriterAsync(cores, ct)).WriteMsrAsync(number, value, ct);

    public async ValueTask<uint> ReadIoAsync(ushort port, int bytes, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await ReaderAsync(cores, ct)).ReadIoAsync(port, HdtIoWidths.FromBytes(bytes), ct);

    public async ValueTask WriteIoAsync(ushort port, int bytes, uint value, CoreSelection? cores = null, CancellationToken ct = default) =>
        await (await WriterAsync(cores, ct)).WriteIoAsync(port, HdtIoWidths.FromBytes(bytes), value, ct);

    private async ValueTask<IHdtCpu> ReaderAsync(CoreSelection? cores, CancellationToken ct) => cpus(await roster.OneAsync(cores, ct));

    private async ValueTask<IHdtCpu> WriterAsync(CoreSelection? cores, CancellationToken ct) => cpus(await roster.OneOrAllAsync(cores, ct));
}
