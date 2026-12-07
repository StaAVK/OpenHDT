using System.Globalization;
using ModelContextProtocol;
using OpenHdt.Bits;

namespace OpenHdt.Mcp.Values;

/// <summary>
/// Addresses, numbers and values as hexadecimal strings: <c>"DC000"</c>, <c>"0xDC000"</c>,
/// <c>"FFFF_FFF0"</c>; <c>"1000"</c> is 0x1000.
/// </summary>
internal static class Hex
{
    public static ulong Parse(string? text, string name)
    {
        var digits = Digits(text, name);
        if (digits.Length > 16 || !ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong value))
            throw new McpException($"{name}: '{text}' is not a hex number of up to 64 bits");

        return value;
    }

    public static uint ParseUInt32(string? text, string name)
    {
        ulong value = Parse(text, name);
        if (value > uint.MaxValue)
            throw new McpException($"{name}: {value:X} does not fit 32 bits");

        return (uint)value;
    }

    public static ushort ParsePort(string? text, string name = "port")
    {
        ulong value = Parse(text, name);
        if (value > ushort.MaxValue)
            throw new McpException($"{name}: {value:X} is above FFFF");

        return (ushort)value;
    }

    /// <summary>
    /// A register value: 4 bits per digit, the first digit high; <see cref="Fit"/> brings it to the width of the register.
    /// </summary>
    public static BitString ParseBits(string? text, string name = "value")
    {
        var digits = Digits(text, name);
        var bytes = Bytes(digits.Length % 2 == 0 ? digits : "0" + digits, text, name);
        Array.Reverse(bytes);

        return BitString.FromBytes(bytes, 4 * digits.Length);
    }

    /// <summary>
    /// Exactly <paramref name="bits"/> wide: hex digits come in fours, so zeros are added above or zero high bits dropped;
    /// a one is never lost. The session takes a value exactly as wide as the register.
    /// </summary>
    public static BitString Fit(BitString value, int bits, string name = "value")
    {
        if (value.Length < bits)
            return BitString.Concat(value, BitString.AllZeros(bits - value.Length));

        var high = value.Slice(bits, value.Length - bits);
        if (high != BitString.AllZeros(high.Length))
            throw new McpException($"{name}: does not fit {bits} bits");

        return value.Slice(0, bits);
    }

    /// <summary>Bytes in memory order, two digits each: <c>"90cc"</c>, <c>"90 CC"</c>.</summary>
    public static byte[] ParseBytes(string? text, string name = "data")
    {
        var digits = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));
        if (digits.Length == 0 || digits.Length % 2 != 0)
            throw new McpException($"{name}: an even number of hex digits, two per byte");

        return Bytes(digits, text, name);
    }

    /// <summary>As many digits as the value has bits, rounded up to a whole digit.</summary>
    public static string Format(BitString value)
    {
        if (value.Length == 0)
            return "";

        var bytes = value.AsBytes().ToArray();
        Array.Reverse(bytes);
        var all = Convert.ToHexString(bytes);

        return all[^((value.Length + 3) / 4)..];
    }

    public static string Format(ulong value, int digits) => value.ToString("X" + digits, CultureInfo.InvariantCulture);

    /// <summary>8 digits for a 32-bit address, 16 above.</summary>
    public static string Address(ulong address) => Format(address, address > uint.MaxValue ? 16 : 8);

    private static string Digits(string? text, string name)
    {
        var digits = (text ?? "").Trim().Replace("_", "");
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            digits = digits[2..];

        if (digits.Length == 0 || !digits.All(char.IsAsciiHexDigit))
            throw new McpException($"{name}: '{text}' is not a hex string like \"DC000\" or \"0xDC000\"");

        return digits;
    }

    private static byte[] Bytes(string digits, string? text, string name)
    {
        try
        {
            return Convert.FromHexString(digits);
        }
        catch (FormatException)
        {
            throw new McpException($"{name}: '{text}' is not hex");
        }
    }
}
