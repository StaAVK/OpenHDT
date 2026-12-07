using OpenHdt.Database.Repositories;
using OpenHdt.Hdt.Operations;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Session.Memory;

namespace OpenHdt.Session;

/// <summary>
/// What a front-end gives the session. The session knows no adapter type, no board and no database file, so a
/// test builds it on a fake adapter and a <see cref="RegisterRepository"/> of a set made in code.
/// </summary>
public sealed record HdtSessionOptions
{
    /// <summary>A new adapter for every lease: the front-end makes it from the bench settings.</summary>
    public required Func<IJtagAdapter> Adapter { get; init; }

    /// <summary>The CPU record (name, frame, IR length, family) and the register set by IDCODE, held in memory.</summary>
    public required IRegisterRepository Database { get; init; }

    /// <summary>Timeouts, CheckReady, dwords per batch; the defaults are those of K7.</summary>
    public HdtCpuOptions CpuOptions { get; init; } = new();

    /// <summary>
    /// The access each destination of PHYS_TYPE keeps up with. DRAM keeps up with a block; the BIOS ROM over the I/O side
    /// answers only one dword per transfer (K7 of the bench, 2026-11-15) [H].
    /// </summary>
    public IReadOnlyDictionary<HdtMemoryDestination, HdtMemoryAccess> MemoryAccess { get; init; } =
        new Dictionary<HdtMemoryDestination, HdtMemoryAccess>
        {
            [HdtMemoryDestination.Dram] = HdtMemoryAccess.Block,
            [HdtMemoryDestination.Io] = HdtMemoryAccess.Single,
        };

    /// <summary>
    /// How often DBRDY of a CPU let run is read. Every poll takes the adapter for one USB exchange; 5 ms keeps a skipped stop
    /// of a condition short and leaves the adapter mostly free.
    /// </summary>
    public TimeSpan StopPollInterval { get; init; } = TimeSpan.FromMilliseconds(5);
}
