using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Mode;

/// <summary>
/// CR0, CR4 and EFER by the bits of x86, CS.D, CS.L and DS_SMM by the fields of the database; each register read once.
/// </summary>
internal sealed class ModeService(IRegisterService registers, RegisterSetContent set) : IModeService
{
    public async ValueTask<CpuMode> ReadAsync(CoreSelection? cores = null, CancellationToken ct = default)
    {
        var cr0 = await registers.ReadSrbAsync(ContextNames.Cr0, cores, ct);
        var efer = await registers.ReadMsrAsync(ContextNames.Efer, cores, ct);
        var cs = await registers.ReadSrbAsync(ContextNames.CsAttributes, cores, ct);
        var cr4 = await registers.ReadSrbAsync(ContextNames.Cr4, cores, ct);
        var status = await registers.ReadMsrAsync(ContextNames.DebugStatus, cores, ct);

        var csAttributes = set.Find(RegisterSpace.Srb, ContextNames.CsAttributes);
        bool protectedMode = cr0[X86Bits.Cr0Pe];
        var mode = efer[X86Bits.EferLma] ? CpuOperatingMode.Long
            : protectedMode ? CpuOperatingMode.Protected
            : CpuOperatingMode.Real;

        // L means nothing outside long mode
        var code = mode == CpuOperatingMode.Long && cs[csAttributes.Field(ContextNames.Code64).Lo] ? CodeWidth.Bits64
            : cs[csAttributes.Field(ContextNames.Code32).Lo] ? CodeWidth.Bits32
            : CodeWidth.Bits16;

        return new CpuMode(
            mode,
            code,
            protectedMode && cr0[X86Bits.Cr0Pg],
            cr4[X86Bits.Cr4Pse],
            cr4[X86Bits.Cr4Pae],
            status[set.Find(RegisterSpace.Msr, ContextNames.DebugStatus).Field(ContextNames.InSmm).Lo]);
    }
}
