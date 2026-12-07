using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.Registers;

/// <summary>
/// A 64-bit SRB of Emem as two 32-bit SRBs: the low half in n, the high half in n+4. JTAGLib of HDT 7 reaches K7 so [S];
/// on K8 SRB 0x350 kept only the low 32 bits of a 64-bit write, 0x350 and 0x354 being cells of 32 bits each
/// (2026-11-21) [H].
/// </summary>
internal static class EmemSrbPair
{
    private const uint HighOffset = 4;

    public static async ValueTask<ulong> ReadAsync(IHdtCpu cpu, uint number, CancellationToken ct)
    {
        ulong low = await cpu.ReadSrbAsync(number, ct);
        ulong high = await cpu.ReadSrbAsync(number + HighOffset, ct);

        return (high & uint.MaxValue) << 32 | (low & uint.MaxValue);
    }

    /// <summary>WRITE_SRB n with the low half, then WRITE_SRB n+4 with the high half, the order of HDT 7 [S].</summary>
    public static async ValueTask WriteAsync(IHdtCpu cpu, uint number, ulong value, CancellationToken ct)
    {
        await cpu.WriteSrbAsync(number, value & uint.MaxValue, ct);
        await cpu.WriteSrbAsync(number + HighOffset, value >> 32, ct);
    }
}
