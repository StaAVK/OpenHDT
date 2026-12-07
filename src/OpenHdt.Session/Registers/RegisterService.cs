using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.Registers;

/// <summary>
/// Registers by the names of the database over <see cref="IHdtCpu"/>. A GPR or an SRB goes in one operation when the
/// frame carries it whole; an SRB of Emem wider than 32 bits is the pair n / n+4 on every generation; anything else wider
/// than the data of the frame is refused before the CPU is touched.
/// </summary>
internal sealed class RegisterService : IRegisterService
{
    // Emem: SRB 0x200 and up hold 64 bits as n and n+4; on K7 the base follows from MSR high at SRB 0x24C = base + 0x4C
    // [H]; on K8 SRB 0x350 kept only the low 32 bits of a 64-bit write (2026-11-21) [H]
    private const uint EmemBase = 0x200;

    private readonly Func<CoreSelection, IHdtCpu> _cpu;
    private readonly RegisterSetContent _set;
    private readonly int _frameDataBits;
    private readonly CoreRoster _cores;

    /// <param name="cpu">The protocol CPU of a mask of cores.</param>
    /// <param name="frameDataBits">The data bits of the frame of the generation: 32 on K7, 64 on K8.</param>
    public RegisterService(Func<CoreSelection, IHdtCpu> cpu, RegisterSetContent set, int frameDataBits, CoreRoster cores)
    {
        ArgumentNullException.ThrowIfNull(cpu);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(cores);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameDataBits, 32);

        _cpu = cpu;
        _set = set;
        _frameDataBits = frameDataBits;
        _cores = cores;
    }

    // ---- GPR

    /// <exception cref="NotSupportedException">The GPR is wider than the data of the frame.</exception>
    public async ValueTask<BitString> ReadGprAsync(string name, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var register = Readable(_set.Find(RegisterSpace.Gpr, name));

        return await ReadGprAsync(await ReaderAsync(cores, ct), register, ct);
    }

    /// <exception cref="NotSupportedException">The GPR is wider than the data of the frame.</exception>
    public async ValueTask WriteGprAsync(string name, BitString value, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var register = _set.Find(RegisterSpace.Gpr, name);

        await WriteGprAsync(await WriterAsync(cores, ct), register, Writable(register, value), ct);
    }

    // ---- SRB

    /// <exception cref="NotSupportedException">An SRB below Emem wider than the data of the frame.</exception>
    public async ValueTask<BitString> ReadSrbAsync(string name, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var register = Readable(_set.Find(RegisterSpace.Srb, name));

        return await ReadSrbAsync(await ReaderAsync(cores, ct), register, ct);
    }

    /// <exception cref="NotSupportedException">An SRB below Emem wider than the data of the frame.</exception>
    /// <exception cref="ArgumentException">Every copy: the value does not fit a narrower copy; nothing is written
    /// then.</exception>
    /// <exception cref="InvalidOperationException">Every copy: the MISC code of the compound is not one that keeps the
    /// CPU halted; nothing is written then.</exception>
    public async ValueTask WriteSrbAsync(string name, BitString value, bool allCopies = false, CoreSelection? cores = null,
        CancellationToken ct = default)
    {
        var register = _set.Find(RegisterSpace.Srb, name);
        value = Writable(register, value);
        var cpu = await WriterAsync(cores, ct);
        if (!allCopies || _set.CompoundOf(register) is not { } compound)
        {
            await WriteSrbAsync(cpu, register, value, ct);

            return;
        }

        // every copy and the MISC code are checked before the first write: a value that does not fit one of them
        // writes nothing
        var values = compound.Writes.Select(copy => Resize(value, copy.Bits, $"{register} written to {copy.Name}")).ToList();
        foreach (var copy in compound.Writes)
        {
            // every copy in the 13 sets of the database is an SRB (2026-11-25)
            if (copy.Space != RegisterSpace.Srb)
                throw new NotSupportedException($"{register}: its copy {copy.Space}:{copy.Name} is not an SRB");

            RequireSrbReachable(copy);
        }

        // a MISC code of the database that would let the CPU run must not follow a write silently
        HdtMiscKind? misc = null;
        if (compound.Misc is { } code)
        {
            if (!HdtMiscKinds.TryFromMiscCode((HdtMiscCode)code, out var kind))
                throw new InvalidOperationException($"{register}: MISC {code} of the database does not keep the CPU halted");

            misc = kind;
        }

        for (int i = 0; i < values.Count; i++)
            await WriteSrbAsync(cpu, compound.Writes[i], values[i], ct);

        if (misc is { } then)
            await cpu.MiscAsync(then, ct);
    }

    // ---- MSR

    public async ValueTask<BitString> ReadMsrAsync(string name, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var register = Readable(_set.Find(RegisterSpace.Msr, name));

        return await ReadMsrAsync(await ReaderAsync(cores, ct), register, ct);
    }

    public async ValueTask WriteMsrAsync(string name, BitString value, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var register = _set.Find(RegisterSpace.Msr, name);

        await WriteMsrAsync(await WriterAsync(cores, ct), register, Writable(register, value), ct);
    }

    // ---- cores

    private async ValueTask<IHdtCpu> ReaderAsync(CoreSelection? cores, CancellationToken ct) => _cpu(await _cores.OneAsync(cores, ct));

    private async ValueTask<IHdtCpu> WriterAsync(CoreSelection? cores, CancellationToken ct) => _cpu(await _cores.OneOrAllAsync(cores, ct));

    // ---- one kind each, over the entry of the database

    // a GPR wider than the frame would need GPR 0x0A for its high half: on K7 a write and a read of 0x0A and RESUME left
    // the CPU unable to enter HDT until the board was reset (2026-11-18) [H]
    private async ValueTask<BitString> ReadGprAsync(IHdtCpu cpu, RegisterEntry gpr, CancellationToken ct)
    {
        RequireWithinFrame(gpr);

        return Value(await cpu.ReadGprByNumberAsync(RegisterChecks.Number(gpr), ct), gpr.Bits);
    }

    private ValueTask WriteGprAsync(IHdtCpu cpu, RegisterEntry gpr, BitString value, CancellationToken ct)
    {
        RequireWithinFrame(gpr);

        return cpu.WriteGprByNumberAsync(RegisterChecks.Number(gpr), value.ToUInt64(), ct);
    }

    private async ValueTask<BitString> ReadSrbAsync(IHdtCpu cpu, RegisterEntry srb, CancellationToken ct)
    {
        RequireSrbReachable(srb);
        uint number = RegisterChecks.Number(srb);
        ulong raw = IsEmemPair(srb) ? await EmemSrbPair.ReadAsync(cpu, number, ct) : await cpu.ReadSrbAsync(number, ct);

        return Value(raw, srb.Bits);
    }

    private ValueTask WriteSrbAsync(IHdtCpu cpu, RegisterEntry srb, BitString value, CancellationToken ct)
    {
        RequireSrbReachable(srb);
        uint number = RegisterChecks.Number(srb);

        return IsEmemPair(srb)
            ? EmemSrbPair.WriteAsync(cpu, number, value.ToUInt64(), ct)
            : cpu.WriteSrbAsync(number, value.ToUInt64(), ct);
    }

    private async ValueTask<BitString> ReadMsrAsync(IHdtCpu cpu, RegisterEntry msr, CancellationToken ct)
    {
        RegisterChecks.RequireWidthInRange(msr);

        return Value(await cpu.ReadMsrAsync(RegisterChecks.Number(msr), ct), msr.Bits);
    }

    private ValueTask WriteMsrAsync(IHdtCpu cpu, RegisterEntry msr, BitString value, CancellationToken ct)
    {
        RegisterChecks.RequireWidthInRange(msr);

        return cpu.WriteMsrAsync(RegisterChecks.Number(msr), value.ToUInt64(), ct);
    }

    // ---- checks

    private static bool IsEmemPair(RegisterEntry srb) => srb.Bits > 32 && srb.Address >= EmemBase;

    private void RequireSrbReachable(RegisterEntry srb)
    {
        if (!IsEmemPair(srb))
            RequireWithinFrame(srb);
    }

    /// <exception cref="NotSupportedException">The register is wider than the data of the frame.</exception>
    private void RequireWithinFrame(RegisterEntry register)
    {
        RegisterChecks.RequireWidthInRange(register);
        if (register.Bits > _frameDataBits)
            throw new NotSupportedException($"{register.Space}:{register.Name}: {register.Bits} bits, the frame carries {_frameDataBits}");
    }

    private static RegisterEntry Readable(RegisterEntry register)
    {
        if (register.Access == RegisterAccess.WriteOnly)
            throw new InvalidOperationException($"{register} is write-only");

        return register;
    }

    /// <summary>The value at the width of the register: zeros added above a narrower one.</summary>
    private static BitString Writable(RegisterEntry register, BitString value)
    {
        if (register.Access == RegisterAccess.ReadOnly)
            throw new InvalidOperationException($"{register} is read-only");

        if (value.Length > register.Bits)
            throw new ArgumentException($"{register} is {register.Bits} bits, the value {value.Length}", nameof(value));

        return value.Length == register.Bits ? value : BitString.Concat(value, BitString.AllZeros(register.Bits - value.Length));
    }

    // ---- values

    // the answer may be wider than a narrow register: its own bits are the low ones
    private static BitString Value(ulong raw, int bits)
    {
        ulong mask = bits == 64 ? ulong.MaxValue : (1UL << bits) - 1;

        return BitString.FromUInt128(raw & mask, bits);
    }

    /// <summary>
    /// The value at the width of a copy: zeros added above, or the high bits dropped when they are zeros. Bits are never
    /// lost silently.
    /// </summary>
    private static BitString Resize(BitString value, int bits, string what)
    {
        if (value.Length == bits)
            return value;

        if (value.Length < bits)
            return BitString.Concat(value, BitString.AllZeros(bits - value.Length));

        var high = value.Slice(bits, value.Length - bits);
        if (high != BitString.AllZeros(high.Length))
            throw new ArgumentException($"{what}: the value does not fit {bits} bits", nameof(value));

        return value.Slice(0, bits);
    }
}
