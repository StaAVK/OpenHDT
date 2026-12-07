using OpenHdt.Bits;

namespace OpenHdt.Python.Values;

/// <summary>
/// Values wider than 64 bits cross to Python as hex strings in the format of MCP: as many digits as the
/// value has bits, the first digit high. Python makes an <c>int</c> of them.
/// </summary>
internal static class HexBits
{
    public static string Format(BitString value)
    {
        if (value.Length == 0)
            return "";

        var bytes = value.AsBytes().ToArray();
        Array.Reverse(bytes);

        return Convert.ToHexString(bytes)[^((value.Length + 3) / 4)..];
    }

    /// <summary>4 bits per digit, the first digit high; <see cref="Fit"/> brings it to the width of the register.</summary>
    /// <exception cref="FormatException">Not hex digits.</exception>
    public static BitString Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var digits = text.Trim().Replace("_", "");
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            digits = digits[2..];

        if (digits.Length == 0 || !digits.All(char.IsAsciiHexDigit))
            throw new FormatException($"'{text}' is not a hex string");

        var bytes = Convert.FromHexString(digits.Length % 2 == 0 ? digits : "0" + digits);
        Array.Reverse(bytes);

        return BitString.FromBytes(bytes, 4 * digits.Length);
    }

    /// <summary>Exactly <paramref name="bits"/> wide: zeros added above, zero high bits dropped.</summary>
    /// <exception cref="ArgumentException">A one would be lost.</exception>
    public static BitString Fit(BitString value, int bits)
    {
        if (value.Length < bits)
            return BitString.Concat(value, BitString.AllZeros(bits - value.Length));

        var high = value.Slice(bits, value.Length - bits);
        if (high != BitString.AllZeros(high.Length))
            throw new ArgumentException($"the value does not fit {bits} bits");

        return value.Slice(0, bits);
    }

    /// <summary>The value without the zero bits above its highest one bit, at least one bit long.</summary>
    public static BitString Shortest(BitString value)
    {
        int bits = value.Length;
        while (bits > 1 && !value[bits - 1])
            bits--;

        return bits == value.Length ? value : value.Slice(0, bits);
    }
}
