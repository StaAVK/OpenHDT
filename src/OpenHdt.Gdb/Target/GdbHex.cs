using System.Globalization;
using System.Text;

namespace OpenHdt.Gdb.Target;

/// <summary>The hex of RSP: lowercase pairs, register values little-endian, <c>x</c> for an unavailable byte.</summary>
internal static class GdbHex
{
    public static string Of(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(bytes);

    public static string Of(string text) => Of(Encoding.Latin1.GetBytes(text));

    /// <exception cref="FormatException">Not pairs of hex digits.</exception>
    public static byte[] Bytes(string hex) => Convert.FromHexString(hex);

    /// <exception cref="FormatException">Not a hex number.</exception>
    public static ulong Number(string hex) =>
        ulong.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong value)
            ? value
            : throw new FormatException($"'{hex}' is not a hex number");

    /// <summary><paramref name="bytes"/> bytes of the value, lowest first.</summary>
    public static string Register(ulong value, int bytes)
    {
        var text = new StringBuilder(bytes * 2);
        for (int i = 0; i < bytes; i++)
            text.Append(((byte)(i < 8 ? value >> 8 * i : 0)).ToString("x2", CultureInfo.InvariantCulture));

        return text.ToString();
    }

    public static string Unavailable(int bytes) => new('x', bytes * 2);

    /// <summary>The value of little-endian hex; null when GDB sends it as unavailable.</summary>
    /// <exception cref="FormatException">Neither hex nor x.</exception>
    public static ulong? RegisterValue(string hex)
    {
        if (hex.Contains('x', StringComparison.Ordinal))
            return null;

        var bytes = Bytes(hex);
        ulong value = 0;
        for (int i = 0; i < Math.Min(bytes.Length, 8); i++)
            value |= (ulong)bytes[i] << 8 * i;

        return value;
    }
}
