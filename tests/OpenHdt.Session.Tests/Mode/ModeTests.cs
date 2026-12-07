using OpenHdt.Session.Mode;

namespace OpenHdt.Session.Tests.Mode;

/// <summary>The mode from CR0, CR4 and EFER by x86 bits, CS.D, CS.L and DS_SMM by fields of the database.</summary>
public sealed class ModeTests
{
    private const CpuOperatingMode Real = CpuOperatingMode.Real;
    private const CpuOperatingMode Protected = CpuOperatingMode.Protected;
    private const CpuOperatingMode Long = CpuOperatingMode.Long;
    private const CodeWidth Bits16 = CodeWidth.Bits16;
    private const CodeWidth Bits32 = CodeWidth.Bits32;
    private const CodeWidth Bits64 = CodeWidth.Bits64;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // CR0, EFER, CS Attr. (L bit 9, D bit 10), CR4, DebugStatus, then the mode
    public static TheoryData<ulong, ulong, ulong, ulong, ulong, CpuMode> Cases => new()
    {
        { 0x0000_0010, 0x000, 0x0000, 0x00, 0x0, new CpuMode(Real, Bits16, false, false, false, false) },
        { 0x0000_0011, 0x000, 0x0000, 0x00, 0x0, new CpuMode(Protected, Bits16, false, false, false, false) },
        { 0x0000_0011, 0x000, 0x0400, 0x00, 0x0, new CpuMode(Protected, Bits32, false, false, false, false) },
        { 0x8000_0011, 0x000, 0x0400, 0x00, 0x0, new CpuMode(Protected, Bits32, true, false, false, false) },
        { 0x8000_0011, 0x000, 0x0400, 0x10, 0x0, new CpuMode(Protected, Bits32, true, true, false, false) },
        { 0x8000_0011, 0x000, 0x0400, 0x20, 0x0, new CpuMode(Protected, Bits32, true, false, true, false) },
        { 0x8000_0010, 0x000, 0x0000, 0x00, 0x0, new CpuMode(Real, Bits16, false, false, false, false) },      // PG without PE is no paging
        { 0x0000_0010, 0x000, 0x0000, 0x00, 0x4, new CpuMode(Real, Bits16, false, false, false, true) },       // SMM
        // compatibility mode as on the K8 board: EFER 500, CS Attr 0C9B (2026-11-22)
        { 0x8000_0011, 0x500, 0x0C9B, 0x20, 0x0, new CpuMode(Long, Bits32, true, false, true, false) },
        { 0x8000_0011, 0x500, 0x0000, 0x20, 0x0, new CpuMode(Long, Bits16, true, false, true, false) },
        { 0x8000_0011, 0x500, 0x0200, 0x20, 0x0, new CpuMode(Long, Bits64, true, false, true, false) },        // 64-bit code
        { 0x0000_0011, 0x000, 0x0600, 0x00, 0x0, new CpuMode(Protected, Bits32, false, false, false, false) }, // L outside long mode means nothing
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Mode_FromTheRegisters(ulong cr0, ulong efer, ulong csAttributes, ulong cr4, ulong status, CpuMode expected)
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.Cr0] = cr0;
        rig.Core.Msr[SessionRig.Efer] = efer;
        rig.Core.Srb[SessionRig.CsAttributes] = csAttributes;
        rig.Core.Srb[SessionRig.Cr4] = cr4;
        rig.Core.Msr[SessionRig.DebugStatus] = status;

        Assert.Equal(expected, await rig.Session.Mode.ReadAsync(ct: Ct));
        Assert.Empty(rig.Model.Violations);
    }
}
