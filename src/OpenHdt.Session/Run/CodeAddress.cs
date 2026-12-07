using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Run;

/// <summary>
/// The CS selector and the instruction pointer; 64 bits in the contract of MCP and Python. The linear address
/// costs a read of CS Base per step, so group D adds it if breakpoints need it.
/// </summary>
public readonly record struct CodeAddress(ushort Cs, ulong Ip)
{
    /// <summary>CS:IP of a halted core (null: core 0), by the register names every set has.</summary>
    public static async ValueTask<CodeAddress> ReadAsync(IRegisterService registers, CoreSelection? cores = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(registers);

        var cs = await registers.ReadSrbAsync(ContextNames.CsSelector, cores, ct);
        var ip = await registers.ReadGprAsync(ContextNames.Ip, cores, ct);

        return new CodeAddress((ushort)cs.ToUInt32(), ip.ToUInt64());
    }

    public override string ToString() => $"{Cs:X4}:{Ip:X8}";
}
