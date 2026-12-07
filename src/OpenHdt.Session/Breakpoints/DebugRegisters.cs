using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// DR7, DR0..DR3 and DR6 of one core read from their SRB copies and written by the same names with every copy: the
/// database writes the copies HDT needs and MISC 7 (IC_BKPT_SETUP) after them; without it nothing reaches the running
/// CPU [H]. Each core has its own debug registers (BH_E4/E9, 2026-11-28) [H].
/// </summary>
internal sealed class DebugRegisters(IRegisterService registers, BreakpointTable table)
{
    // what HDT 7 writes to clear the status after a stop [H]
    private const ulong StatusClear = 0xFFFF_0FF0;

    /// <summary>
    /// DR7 of a core from the breakpoints of the table armed in it, the ones <paramref name="enabled"/> lets on: Gn only,
    /// as HDT 7 writes it, bit 10 set, the bits of no slot as they were.
    /// </summary>
    public async ValueTask WriteDr7Async(int core, Func<Breakpoint, bool> enabled, CancellationToken ct)
    {
        ulong dr7 = (await registers.ReadSrbAsync(ContextNames.Dr7, Core(core), ct)).ToUInt64();
        for (int n = 0; n < BreakpointTable.Count; n++)
        {
            dr7 &= ~(3UL << 2 * n | 0xFUL << 16 + 4 * n);
            if (table.InSlot(core, n) is { } breakpoint && enabled(breakpoint))
                dr7 |= 2UL << 2 * n | ReadWrite(breakpoint.Kind) << 16 + 4 * n | Length(breakpoint) << 18 + 4 * n;
        }

        await WriteAllCopiesAsync(core, ContextNames.Dr7, dr7 | 1UL << X86Bits.Dr7Reserved, ct);
    }

    // a 64-bit address of long mode only on K8, whose DRn are 64 bits; a 32-bit one as before, K7 included
    public ValueTask WriteAddressAsync(int core, int slot, ulong address, CancellationToken ct) =>
        registers.WriteSrbAsync(ContextNames.DrAddresses[slot], BitString.FromUInt128(address, address > uint.MaxValue ? 64 : 32),
            allCopies: true, Core(core), ct);

    public ValueTask ClearStatusAsync(int core, CancellationToken ct) => WriteAllCopiesAsync(core, ContextNames.Dr6, StatusClear, ct);

    public ValueTask<BitString> ReadStatusAsync(int core, CancellationToken ct) => registers.ReadSrbAsync(ContextNames.Dr6, Core(core), ct);

    /// <summary>The breakpoint of a core whose Bn is set in <paramref name="dr6"/>; null when none of the set ones is.</summary>
    public Breakpoint? HitOf(int core, BitString dr6) => table.HardwareOn(core).FirstOrDefault(b => dr6[b.Slot!.Value]);

    private static CoreSelection Core(int core) => CoreSelection.Single(core);

    // DR7 and the status clear are 32-bit numbers, not values read and changed; the service adds zeros up to the 64-bit
    // registers of K8
    private ValueTask WriteAllCopiesAsync(int core, string name, ulong value, CancellationToken ct) =>
        registers.WriteSrbAsync(name, BitString.FromUInt128(value, 32), allCopies: true, Core(core), ct);

    // RWn: 00 execute, 01 write, 10 port, 11 read or write
    private static ulong ReadWrite(BreakpointKind kind) => kind switch
    {
        BreakpointKind.Write => 1,
        BreakpointKind.Io => 2,
        BreakpointKind.Access => 3,
        _ => 0,
    };

    // LENn: 00 one byte (and every execute breakpoint), 01 two, 11 four
    private static ulong Length(Breakpoint breakpoint) => breakpoint.Kind == BreakpointKind.Execute
        ? 0
        : breakpoint.Length switch { 2 => 1UL, 4 => 3UL, _ => 0UL };
}
