using OpenHdt.Database.Model;

namespace OpenHdt.Session.Registers;

/// <summary>Checks shared by the register service and the widths of the generations.</summary>
internal static class RegisterChecks
{
    public static void RequireWidthInRange(RegisterEntry register)
    {
        if (register.Bits is < 1 or > 64)
            throw new InvalidOperationException($"{register.Space}:{register.Name}: a register of {register.Bits} bits");
    }

    public static uint Number(RegisterEntry register) => checked((uint)register.Address);
}
