using OpenHdt.Bits;

namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>A data register that captures what its last Update-DR wrote, up to 64 bits (<see cref="ChainNodeDescription.DataRegisters"/>).</summary>
internal sealed class LatchRegister(int bits) : IModelDataRegister
{
    public int Bits { get; } = bits is >= 1 and <= 64
        ? bits
        : throw new ArgumentOutOfRangeException(nameof(bits), "a latch register is 1..64 bits");

    public ulong Value { get; private set; }

    public BitString Capture() => BitString.FromUInt128(Value, Bits);

    public void Update(BitString value) => Value = value.ToUInt64();
}
