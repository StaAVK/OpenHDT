using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The 38-bit frame of K7, seen on the board [H]. Command: marker <c>0b10</c> in [1:0], command in [5:2], 32-bit value in
/// [37:6]. Response: status in [5:0], 0x01 means ready; data in [37:6].
/// </summary>
public sealed class Frame38Codec : IHdtFrameCodec
{
    private const int StatusBits = 6;
    private const int DataBits = 32;
    private const uint ReadyStatus = 0x01;
    private const uint Marker = 0b10;

    public string Name => "38";

    public int Bits => 38;

    public int MaxCores => 1;

    public bool CanEncode(byte command) => command <= 0xF;

    public bool CanAddress(CoreSelection cores) => cores.IsAll || cores == CoreSelection.Single(0);

    public BitString Pack(byte command, ulong value, CoreSelection cores)
    {
        FrameChecks.Validate(this, command, cores);
        if (value > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), $"value 0x{value:X} does not fit the 32-bit data of a 38-bit frame");

        var frame = new BitStringBuilder(Bits);
        frame.Write(0, Marker, 2);
        frame.Write(2, command, 4);
        frame.Write(StatusBits, value, DataBits);

        return frame.ToBitString();
    }

    public HdtResponse Unpack(BitString response)
    {
        var frame = FrameChecks.Read(this, response);
        uint status = frame.Slice(0, StatusBits).ToUInt32();
        ulong data = frame.Slice(StatusBits, DataBits).ToUInt64();

        return new HdtResponse(status == ReadyStatus, data, status);
    }
}
