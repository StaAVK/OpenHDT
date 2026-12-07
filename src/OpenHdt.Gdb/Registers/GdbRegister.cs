using OpenHdt.Database.Model;

namespace OpenHdt.Gdb.Registers;

/// <summary>
/// A register of the target description: its name for GDB, its width in the <c>g</c> packet, its feature and the
/// register of the session it shows; <see cref="SessionName"/> null for one the server does not read (reported
/// unavailable). A read-only one refuses a write of another value.
/// </summary>
internal sealed record GdbRegister(string Name, int Bits, string Type, string? Group, RegisterSpace Space, string? SessionName,
    string Feature, bool ReadOnly = false)
{
    public int Bytes => Bits / 8;

    public bool IsAvailable => SessionName is not null;
}
