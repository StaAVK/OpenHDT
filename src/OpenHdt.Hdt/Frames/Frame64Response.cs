using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The response of the 74, 78 and 80-bit frames by the new HDT version [S]: the service part as long as the command
/// part, bit 0 is ready, then 64 bits of data.
/// </summary>
internal static class Frame64Response
{
    private const int DataBits = 64;

    public static HdtResponse Unpack(BitString frame, int serviceBits)
    {
        uint status = frame.Slice(0, serviceBits).ToUInt32();
        ulong data = frame.Slice(serviceBits, DataBits).ToUInt64();

        return new HdtResponse(frame[0], data, status);
    }
}
