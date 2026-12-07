using System.Buffers.Binary;

namespace OpenHdt.Bits;

/// <summary>
/// A mutable bit string of fixed length, the counterpart of <see cref="BitString"/> as StringBuilder is of string:
/// adapters assemble captured TDO in it piece by piece.
/// </summary>
public sealed class BitStringBuilder
{
    private readonly byte[] _bytes;

    public BitStringBuilder(int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);
        Length = lengthInBits;
        _bytes = new byte[BitCopy.ByteCount(lengthInBits)];
    }

    public int Length { get; }

    public bool this[int index]
    {
        get
        {
            CheckIndex(index);

            return (_bytes[index >> 3] >> (index & 7) & 1) != 0;
        }
        set
        {
            CheckIndex(index);
            if (value)
                _bytes[index >> 3] |= (byte)(1 << (index & 7));
            else
                _bytes[index >> 3] &= (byte)~(1 << (index & 7));
        }
    }

    /// <summary>Writes <paramref name="bits"/> bits of <paramref name="bytes"/> (LSB first) from bit <paramref name="offset"/> on.</summary>
    public void Write(int offset, ReadOnlySpan<byte> bytes, int bits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        if (offset > Length - bits)
            throw new ArgumentOutOfRangeException(nameof(bits), $"bits {offset}..{offset + bits - 1} are outside a string of {Length}");

        if (bytes.Length < BitCopy.ByteCount(bits))
            throw new ArgumentException($"{bits} bits need {BitCopy.ByteCount(bits)} bytes, got {bytes.Length}", nameof(bytes));

        BitCopy.Copy(bytes, 0, _bytes, offset, bits);
    }

    /// <summary>
    /// Writes <paramref name="value"/> into the <paramref name="bits"/>-bit field from bit <paramref name="offset"/> on,
    /// the low bit of the value first; the counterpart of <c>Slice(offset, bits).ToUInt64()</c>.
    /// </summary>
    public void Write(int offset, ulong value, int bits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(bits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, 64);
        if (offset > Length - bits)
            throw new ArgumentOutOfRangeException(nameof(bits), $"bits {offset}..{offset + bits - 1} are outside a string of {Length}");

        // a shift by 64 would be a shift by 0, so the full-width case is left out of the check
        if (bits < 64 && value >> bits != 0)
            throw new ArgumentException($"0x{value:X} does not fit {bits} bits", nameof(value));

        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        BitCopy.Copy(bytes, 0, _bytes, offset, bits);
    }

    /// <summary>A copy of the current bits; the builder stays usable.</summary>
    public BitString ToBitString() => BitString.FromBytes(_bytes, Length);

    private void CheckIndex(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
    }
}
