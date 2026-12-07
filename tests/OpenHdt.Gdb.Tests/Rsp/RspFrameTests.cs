using System.Text;
using OpenHdt.Gdb.Rsp;

namespace OpenHdt.Gdb.Tests.Rsp;

/// <summary>The frame of a packet: checksum and escaping.</summary>
public sealed class RspFrameTests
{
    [Fact]
    public void Encode_ChecksumIsTheSumModulo256()
    {
        // the example of the GDB manual: $OK#9a
        Assert.Equal("$OK#9a", Encoding.ASCII.GetString(RspFrame.Encode("OK")));
        Assert.Equal("$#00", Encoding.ASCII.GetString(RspFrame.Encode("")));
    }

    [Fact]
    public void Encode_EscapesTheFourSpecialBytes()
    {
        var frame = RspFrame.Encode(new byte[] { (byte)'#', (byte)'$', (byte)'}', (byte)'*', (byte)'a' });

        Assert.Equal(new byte[] { (byte)'}', 0x03, (byte)'}', 0x04, (byte)'}', 0x5D, (byte)'}', 0x0A, (byte)'a' }, frame[1..^3]);
    }

    [Fact]
    public void Unescape_TakesBackWhatEncodeDid()
    {
        var payload = new byte[] { 0, (byte)'#', (byte)'}', 0x7F, (byte)'*', 0xFF };
        var frame = RspFrame.Encode(payload);

        Assert.Equal(payload, RspFrame.Unescape(frame.AsSpan(1, frame.Length - 4)));
    }
}
