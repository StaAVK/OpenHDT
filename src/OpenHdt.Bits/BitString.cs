using System.Globalization;

namespace OpenHdt.Bits;

/// <summary>
/// An immutable string of bits in shift order: bit 0 is shifted first. Stored LSB first, bit <c>k</c> in bit
/// <c>k mod 8</c> of byte <c>k div 8</c>; the unused high bits of the last byte are always 0. <c>default</c> is the empty
/// string.
/// </summary>
public readonly struct BitString : IEquatable<BitString>
{
    // null only in default; the array never leaves the struct, which is what keeps the string immutable
    private readonly byte[]? _bytes;

    private BitString(byte[] bytes, int lengthInBits)
    {
        _bytes = bytes;
        Length = lengthInBits;
    }

    public static BitString Empty => default;

    public int Length { get; }

    public bool this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);

            return (_bytes![index >> 3] >> (index & 7) & 1) != 0;
        }
    }

    public static BitString AllZeros(int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);

        return new BitString(new byte[BitCopy.ByteCount(lengthInBits)], lengthInBits);
    }

    public static BitString AllOnes(int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);

        var bytes = new byte[BitCopy.ByteCount(lengthInBits)];
        bytes.AsSpan().Fill(0xFF);
        BitCopy.ClearTail(bytes, lengthInBits);

        return new BitString(bytes, lengthInBits);
    }

    public static BitString FromUInt128(UInt128 value, int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lengthInBits, 128);
        // a shift by 128 would be a shift by 0, so the full-width case is left out of the check
        if (lengthInBits < 128 && value >> lengthInBits != 0)
            throw new ArgumentException($"0x{value:X} does not fit {lengthInBits} bits", nameof(value));

        var bytes = new byte[BitCopy.ByteCount(lengthInBits)];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)(value >> (8 * i));

        return new BitString(bytes, lengthInBits);
    }

    /// <summary>Copies <c>ceil(lengthInBits / 8)</c> bytes; bits above <paramref name="lengthInBits"/> are dropped.</summary>
    public static BitString FromBytes(ReadOnlySpan<byte> bytes, int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);
        int count = BitCopy.ByteCount(lengthInBits);
        if (bytes.Length < count)
            throw new ArgumentException($"{lengthInBits} bits need {count} bytes, got {bytes.Length}", nameof(bytes));

        var copy = bytes[..count].ToArray();
        BitCopy.ClearTail(copy, lengthInBits);

        return new BitString(copy, lengthInBits);
    }

    public uint ToUInt32() => (uint)ToNumber(32);

    public ulong ToUInt64() => (ulong)ToNumber(64);

    public UInt128 ToUInt128() => ToNumber(128);

    /// <summary>The bits as <c>ceil(Length / 8)</c> bytes, LSB first, without copying.</summary>
    public ReadOnlySpan<byte> AsBytes() => _bytes;

    /// <summary>A copy of the same length with bit <paramref name="index"/> set to <paramref name="value"/>.</summary>
    public BitString WithBit(int index, bool value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);

        var bytes = _bytes!.ToArray();
        byte mask = (byte)(1 << (index & 7));
        if (value)
            bytes[index >> 3] |= mask;
        else
            bytes[index >> 3] &= (byte)~mask;

        return new BitString(bytes, Length);
    }

    public BitString Slice(int start, int lengthInBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(lengthInBits);
        if (start > Length - lengthInBits)
            throw new ArgumentOutOfRangeException(nameof(lengthInBits), $"bits {start}..{start + lengthInBits - 1} are outside a string of {Length}");

        var bytes = new byte[BitCopy.ByteCount(lengthInBits)];
        BitCopy.Copy(AsBytes(), start, bytes, 0, lengthInBits);

        return new BitString(bytes, lengthInBits);
    }

    /// <summary>Joins the parts; <c>parts[0]</c> takes the low bits, so it is shifted first.</summary>
    public static BitString Concat(params ReadOnlySpan<BitString> parts)
    {
        int lengthInBits = 0;
        foreach (var part in parts)
            lengthInBits += part.Length;

        var bytes = new byte[BitCopy.ByteCount(lengthInBits)];
        int at = 0;
        foreach (var part in parts)
        {
            BitCopy.Copy(part.AsBytes(), 0, bytes, at, part.Length);
            at += part.Length;
        }

        return new BitString(bytes, lengthInBits);
    }

    public bool Equals(BitString other) => Length == other.Length && AsBytes().SequenceEqual(other.AsBytes());

    public override bool Equals(object? obj) => obj is BitString other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Length);
        hash.AddBytes(AsBytes());

        return hash.ToHashCode();
    }

    public static bool operator ==(BitString left, BitString right) => left.Equals(right);

    public static bool operator !=(BitString left, BitString right) => !left.Equals(right);

    /// <summary>The length, a colon and the bytes in transfer order: <c>"38: 0A 00 00 00 00"</c>; empty is <c>"0:"</c>.</summary>
    public override string ToString()
    {
        var bytes = AsBytes();
        if (bytes.IsEmpty)
            return $"{Length}:";

        return $"{Length}: {string.Join(" ", bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)))}";
    }

    /// <summary>Reads what <see cref="ToString"/> writes.</summary>
    /// <exception cref="FormatException">No length, a byte count that does not fit the length, or bits above the length.</exception>
    public static BitString Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int colon = text.IndexOf(':');
        if (colon < 0 || !int.TryParse(text.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out int lengthInBits))
            throw new FormatException($"'{text}' does not start with a length and a colon");

        var bytes = Convert.FromHexString(text[(colon + 1)..].Replace(" ", ""));
        if (bytes.Length != BitCopy.ByteCount(lengthInBits))
            throw new FormatException($"'{text}': {lengthInBits} bits take {BitCopy.ByteCount(lengthInBits)} bytes, not {bytes.Length}");

        var value = FromBytes(bytes, lengthInBits);
        if (!value.AsBytes().SequenceEqual(bytes))
            throw new FormatException($"'{text}' has bits above its length");

        return value;
    }

    private UInt128 ToNumber(int width)
    {
        if (Length > width)
            throw new InvalidOperationException($"a string of {Length} bits does not fit {width} bits");

        UInt128 value = 0;
        var bytes = AsBytes();
        for (int i = 0; i < bytes.Length; i++)
            value |= (UInt128)bytes[i] << (8 * i);

        return value;
    }
}
