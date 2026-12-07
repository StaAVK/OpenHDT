using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.Lease;

/// <summary>
/// The protocol CPU through the lease: every call gets the CPU of the current lease, taking the adapter again
/// when it is released, so the services hold one object across leases. A write of any GPR or SRB marks the short state,
/// so the next resume is RESUME_IP: RESUME does not take what was written. MSR writes do not mark it. Whatever may let the
/// CPU run (a halt of a running CPU too) and any MSR write forget the memory map of the short state. The object of the
/// session goes to every core; <see cref="On"/> gives one for a mask, under the same gate.
/// </summary>
internal sealed class LeasedCpu : IHdtCpu
{
    private readonly AdapterLease _lease;
    private readonly ShortState _state;
    private readonly CoreSelection _cores;
    private readonly SemaphoreSlim _gate;

    public LeasedCpu(AdapterLease lease, ShortState state)
        : this(lease, state, CoreSelection.All, new SemaphoreSlim(1, 1))
    {
    }

    private LeasedCpu(AdapterLease lease, ShortState state, CoreSelection cores, SemaphoreSlim gate)
    {
        _lease = lease;
        _state = state;
        _cores = cores;
        _gate = gate;
    }

    /// <summary>The same CPU for the cores of <paramref name="cores"/>.</summary>
    public LeasedCpu On(CoreSelection cores) => cores == _cores ? this : new LeasedCpu(_lease, _state, cores, _gate);

    /// <exception cref="InvalidOperationException">The adapter is released.</exception>
    public IHdtLink Link => (_lease.Current ?? throw new InvalidOperationException("the adapter is released")).Link;

    public CoreSelection Cores => _cores;

    /// <summary>False while the adapter is released: nothing is known about the CPU then.</summary>
    public bool IsInHdt => _lease.Current?.IsInHdt ?? false;

    public ValueTask HaltAsync(CancellationToken ct = default) =>
        ForgettingMapAsync(cpu => cpu.HaltAsync(ct), ct);

    public ValueTask<bool> IsHaltedAsync(CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.IsHaltedAsync(ct), ct);

    public async ValueTask<bool> ResumeAsync(HdtResumeKind kind = HdtResumeKind.Resume, CancellationToken ct = default)
    {
        _state.ForgetMemoryMap();

        return await GatedAsync(cpu => cpu.ResumeAsync(kind, ct), ct);
    }

    public ValueTask StepAsync(CancellationToken ct = default) =>
        ForgettingMapAsync(cpu => cpu.StepAsync(ct), ct);

    public ValueTask MiscAsync(HdtMiscKind kind, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.MiscAsync(kind, ct), ct);

    public ValueTask ResetCpuAsync(HdtResetKind kind, CancellationToken ct = default) =>
        ForgettingMapAsync(cpu => cpu.ResetCpuAsync(kind, ct), ct);

    public ValueTask ResetBoardAsync(CancellationToken ct = default) =>
        ForgettingMapAsync(cpu => cpu.ResetBoardAsync(ct), ct);

    public ValueTask<ulong> ReadGprByNumberAsync(uint number, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.ReadGprByNumberAsync(number, ct), ct);

    public async ValueTask WriteGprByNumberAsync(uint number, ulong value, CancellationToken ct = default)
    {
        await GatedAsync(cpu => cpu.WriteGprByNumberAsync(number, value, ct), ct);
        _state.MarkWritten(_cores);
    }

    public ValueTask<ulong> ReadSrbAsync(uint number, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.ReadSrbAsync(number, ct), ct);

    public async ValueTask WriteSrbAsync(uint number, ulong value, CancellationToken ct = default)
    {
        await GatedAsync(cpu => cpu.WriteSrbAsync(number, value, ct), ct);
        _state.MarkWritten(_cores);
    }

    public ValueTask<ulong> ReadMsrAsync(uint number, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.ReadMsrAsync(number, ct), ct);

    public ValueTask WriteMsrAsync(uint number, ulong value, CancellationToken ct = default) =>
        ForgettingMapAsync(cpu => cpu.WriteMsrAsync(number, value, ct), ct);

    public ValueTask<byte[]> ReadMemoryAsync(ulong address, int length, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.ReadMemoryAsync(address, length, access, ct), ct);

    public ValueTask WriteMemoryAsync(ulong address, ReadOnlyMemory<byte> data, HdtMemoryAccess access = HdtMemoryAccess.Block,
        CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.WriteMemoryAsync(address, data, access, ct), ct);

    public ValueTask<uint> ReadIoAsync(ushort port, HdtIoWidth width, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.ReadIoAsync(port, width, ct), ct);

    public ValueTask WriteIoAsync(ushort port, HdtIoWidth width, uint value, CancellationToken ct = default) =>
        GatedAsync(cpu => cpu.WriteIoAsync(port, width, value, ct), ct);

    // forgotten before the command: one that fails half way may still have changed the CPU
    private ValueTask ForgettingMapAsync(Func<IHdtCpu, ValueTask> operation, CancellationToken ct)
    {
        _state.ForgetMemoryMap();

        return GatedAsync(operation, ct);
    }

    // one operation of the core at a time: the stop watcher polls DBRDY while other services make their calls, and two
    // transfers on one adapter must not interleave
    private async ValueTask<T> GatedAsync<T>(Func<IHdtCpu, ValueTask<T>> operation, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await _lease.AcquireAsync(ct);

            return await operation(_lease.For(_cores));
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask GatedAsync(Func<IHdtCpu, ValueTask> operation, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await _lease.AcquireAsync(ct);
            await operation(_lease.For(_cores));
        }
        finally
        {
            _gate.Release();
        }
    }
}
