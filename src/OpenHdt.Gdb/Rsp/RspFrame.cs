using System.Text;

namespace OpenHdt.Gdb.Rsp;

/// <summary>
/// A packet of the GDB Remote Serial Protocol on the wire: <c>$payload#cs</c>, the checksum the sum of the payload
/// bytes modulo 256 in two hex digits. <c>#</c>, <c>$</c>, <c>}</c> and <c>*</c> in a payload go as <c>}</c> and the byte
/// XOR 0x20.
/// </summary>
internal static class RspFrame
{
    public const byte Start = (byte)'$';
    public const byte End = (byte)'#';
    public const byte Escape = (byte)'}';
    public const byte Interrupt = 0x03;
    public const byte Ack = (byte)'+';
    public const byte Nack = (byte)'-';

    public static byte Checksum(ReadOnlySpan<byte> payload)
    {
        int sum = 0;
        foreach (byte b in payload)
            sum += b;

        return (byte)sum;
    }

    /// <summary>The frame of <paramref name="payload"/>, escaped.</summary>
    public static byte[] Encode(ReadOnlySpan<byte> payload)
    {
        var escaped = new List<byte>(payload.Length + 4);
        foreach (byte b in payload)
        {
            if (b is End or Start or Escape or (byte)'*')
            {
                escaped.Add(Escape);
                escaped.Add((byte)(b ^ 0x20));
            }
            else
            {
                escaped.Add(b);
            }
        }

        byte sum = Checksum(escaped.ToArray());
        var frame = new List<byte>(escaped.Count + 4) { Start };
        frame.AddRange(escaped);
        frame.Add(End);
        frame.AddRange(Encoding.ASCII.GetBytes(sum.ToString("x2")));

        return [.. frame];
    }

    public static byte[] Encode(string payload) => Encode(Encoding.Latin1.GetBytes(payload));

    /// <summary>The payload as sent, with <c>}x</c> back to the byte; the checksum covers the escaped form.</summary>
    public static byte[] Unescape(ReadOnlySpan<byte> escaped)
    {
        var result = new List<byte>(escaped.Length);
        for (int i = 0; i < escaped.Length; i++)
        {
            if (escaped[i] == Escape && i + 1 < escaped.Length)
                result.Add((byte)(escaped[++i] ^ 0x20));
            else
                result.Add(escaped[i]);
        }

        return [.. result];
    }
}
