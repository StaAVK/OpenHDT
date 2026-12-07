using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Probe;
using OpenHdt.Session.Generations;

namespace OpenHdt.Session.Lease;

/// <summary>
/// The adapter, the link and the protocol CPU for the time of one lease. A call while the adapter is
/// released takes it again; only <see cref="ReleaseAsync"/> lets it go.
/// </summary>
internal sealed class AdapterLease(
    HdtSessionOptions options, IHdtGeneration generation, IHdtFrameCodec codec, int irBits, uint idcode, ShortState state)
{
    private readonly Dictionary<uint, IHdtCpu> _byMask = [];
    private IJtagAdapter? _adapter;
    private IHdtCpu? _cpu;

    public bool IsHeld => _adapter is not null;

    /// <summary>The CPU of the current lease, every core of it, or null when the adapter is released.</summary>
    public IHdtCpu? Current => _cpu;

    /// <summary>
    /// The protocol CPU of a mask in the current lease, over the same link: the state of HDT is the link's, one for the
    /// package.
    /// </summary>
    /// <exception cref="InvalidOperationException">The adapter is released.</exception>
    public IHdtCpu For(CoreSelection cores)
    {
        var all = _cpu ?? throw new InvalidOperationException("the adapter is released");
        if (cores.IsAll)
            return all;

        if (!_byMask.TryGetValue(cores.Mask, out var cpu))
        {
            // DBRDY is high while any core is in HDT [H]: for some cores of a package it tells nothing about those, so a
            // resume of them does not wait to see it fall
            cpu = generation.CreateCpu(all.Link, cores, options.CpuOptions with { ResumeConfirmTimeout = TimeSpan.Zero });
            _byMask[cores.Mask] = cpu;
        }

        return cpu;
    }

    /// <summary>Takes the adapter when it is released, opened again and checked first; the CPU of the current lease.</summary>
    /// <exception cref="InvalidOperationException">The adapter now reaches a board with another IDCODE.</exception>
    public async ValueTask<IHdtCpu> AcquireAsync(CancellationToken ct)
    {
        if (_cpu is not null)
            return _cpu;

        var adapter = options.Adapter();
        try
        {
            await adapter.OpenAsync(ct);
            uint found = await adapter.ReadIdcodeAfterTapResetAsync(ct);
            if (found != idcode)
                throw new InvalidOperationException($"another board: IDCODE {found:X8}, the session was opened on {idcode:X8}; open a new session");

            await AttachAsync(adapter, ct);
        }
        catch
        {
            await adapter.DisposeAsync();

            throw;
        }

        return _cpu!;
    }

    /// <summary>
    /// Takes an open adapter: the link, the CPU, and <c>IsHaltedAsync</c>, which the core does not check against DBRDY, so that "taken
    /// for halted" of the link is the truth again. The CPU is left as it is, halted or running.
    /// </summary>
    public async ValueTask AttachAsync(IJtagAdapter adapter, CancellationToken ct)
    {
        var link = new JtagHdtLink(adapter, irBits, new JtagHdtNode(codec));
        var cpu = generation.CreateCpu(link, CoreSelection.All, options.CpuOptions);
        await cpu.IsHaltedAsync(ct);

        state.Forget();
        _byMask.Clear();
        _adapter = adapter;
        _cpu = cpu;
    }

    /// <summary>Closes the adapter, which lets the adapter mutex go; the CPU stays as it is.</summary>
    public async ValueTask ReleaseAsync()
    {
        var adapter = _adapter;
        _adapter = null;
        _cpu = null;
        _byMask.Clear();
        state.Forget();

        if (adapter is not null)
            await adapter.DisposeAsync();
    }
}
