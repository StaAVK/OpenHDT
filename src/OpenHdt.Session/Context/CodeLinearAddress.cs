using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Context;

/// <summary>
/// The linear address of the instruction of a core, as x86 forms it: in 64-bit code of long mode (EFER.LMA and CS.L) the
/// base of CS is not used and it is rIP; otherwise CS base + EIP, modulo 4 GiB. A breakpoint is matched against it.
/// </summary>
internal sealed class CodeLinearAddress(IRegisterService registers, RegisterSetContent set)
{
    private readonly int _code64 = set.Find(RegisterSpace.Srb, ContextNames.CsAttributes).Field(ContextNames.Code64).Lo;

    public async ValueTask<ulong> ReadAsync(int core, CancellationToken ct)
    {
        var mask = CoreSelection.Single(core);
        ulong ip = (await registers.ReadGprAsync(ContextNames.Ip, mask, ct)).ToUInt64();
        if ((await registers.ReadMsrAsync(ContextNames.Efer, mask, ct))[X86Bits.EferLma]
            && (await registers.ReadSrbAsync(ContextNames.CsAttributes, mask, ct))[_code64])
            return ip;

        ulong csBase = (await registers.ReadSrbAsync(ContextNames.CsBase, mask, ct)).ToUInt64();

        return (csBase + ip) & uint.MaxValue;
    }
}
