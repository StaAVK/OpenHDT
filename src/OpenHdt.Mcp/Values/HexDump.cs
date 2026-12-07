using System.Text;

namespace OpenHdt.Mcp.Values;

/// <summary>A memory dump, 16 bytes a line: address, bytes, printable ASCII.</summary>
internal static class HexDump
{
    private const int LineBytes = 16;

    /// <param name="addressDigits">Digits of the address column; by default those of <see cref="Hex.Address"/>.</param>
    public static string Format(ulong start, ReadOnlySpan<byte> data, int? addressDigits = null)
    {
        var text = new StringBuilder();
        for (int offset = 0; offset < data.Length; offset += LineBytes)
        {
            var line = data.Slice(offset, Math.Min(LineBytes, data.Length - offset));
            ulong address = start + (ulong)offset;
            text.Append(addressDigits is { } digits ? Hex.Format(address, digits) : Hex.Address(address)).Append("  ");
            for (int i = 0; i < LineBytes; i++)
                text.Append(i < line.Length ? $"{line[i]:X2} " : "   ");

            text.Append(' ');
            foreach (byte b in line)
                text.Append(b is >= 0x20 and < 0x7F ? (char)b : '.');

            text.Append('\n');
        }

        return text.ToString();
    }
}
