using OpenHdt.Bits;

namespace OpenHdt.Jtag.SoftTap.Primitives;

/// <summary>
/// Where captured TDO bits go: bit <c>i</c> of a primitive lands at bit <see cref="BitOffset"/> + <c>i</c> of
/// <see cref="Buffer"/>. A scan that is split over several primitives hands each one the same buffer with
/// a different offset, so its result is assembled in place.
/// </summary>
public readonly record struct BitTarget(BitStringBuilder Buffer, int BitOffset)
{
    /// <summary>The same buffer, <paramref name="bits"/> further on.</summary>
    public BitTarget Skip(int bits) => this with { BitOffset = BitOffset + bits };

    /// <summary>Writes captured bit <paramref name="index"/> (relative to <see cref="BitOffset"/>).</summary>
    public void Set(int index, bool bit) => Buffer[BitOffset + index] = bit;
}
