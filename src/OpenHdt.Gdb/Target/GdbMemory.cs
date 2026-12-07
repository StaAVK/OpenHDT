using OpenHdt.Session;
using OpenHdt.Session.Memory;

namespace OpenHdt.Gdb.Target;

/// <summary>
/// Memory by linear address for GDB, which reads it unasked (the code at the PC, the stack), ROM too. In
/// <see cref="GdbMemoryMode.Auto"/> the memory map of the session decides, page by page, where the CPU itself reads: a
/// cached read of ROM hangs K8 until a board reset (K8 DH_E6, 2026-11-24) [H], and so does a read of DRAM early in POST
/// (2026-11-27) [H]. The other modes take one PHYS_TYPE for everything. Through the core of the current thread: its page
/// tables, its cache, its map.
/// </summary>
internal sealed class GdbMemory(IHdtSession session, GdbThreads threads)
{
    private static readonly HdtPhysType Uncached = new(HdtMemoryDestination.Dram, HdtCacheMode.Uc);

    private static readonly HdtPhysType IoSide = new(HdtMemoryDestination.Io, HdtCacheMode.Uc);

    public GdbMemoryMode Mode { get; set; } = GdbMemoryMode.Auto;

    public async ValueTask<byte[]> ReadAsync(ulong linear, int length, CancellationToken ct) =>
        Mode == GdbMemoryMode.Auto
            ? await session.Memory.ReadLinearAsync(linear, length, threads.Core, ct)
            : await session.Memory.ReadLinearAsync(Manual, linear, length, threads.Core, ct);

    public async ValueTask WriteAsync(ulong linear, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (Mode == GdbMemoryMode.Auto)
            await session.Memory.WriteLinearAsync(linear, data, threads.Core, ct);
        else
            await session.Memory.WriteLinearAsync(Manual, linear, data, threads.Core, ct);
    }

    private HdtPhysType Manual => Mode switch
    {
        GdbMemoryMode.Wb => HdtPhysType.Default,
        GdbMemoryMode.Uc => Uncached,
        _ => IoSide,
    };
}
