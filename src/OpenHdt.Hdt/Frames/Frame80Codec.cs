using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The 80-bit frame of Fam10h and later [S]. Command: marker <c>0b10</c> in [1:0] (bit 1 is <c>valid</c>), 7-bit command
/// in [8:2], <c>atomic</c> = 0 in [9], core number in [14:10], broadcast in [15], 64-bit value in [79:16]. Response:
/// ready in [0], data in [79:16].
/// </summary>
public sealed class Frame80Codec : IHdtFrameCodec
{
    private const int ServiceBits = 16;
    private const uint Marker = 0b10;

    public string Name => "80";

    public int Bits => 80;

    public int MaxCores => 32;

    public bool CanEncode(byte command) => command <= 0x7F;

    public bool CanAddress(CoreSelection cores) => cores.IsAll || cores.IsSingle;

    public BitString Pack(byte command, ulong value, CoreSelection cores)
    {
        FrameChecks.Validate(this, command, cores);

        // atomic, bit 9, stays 0 like in the new HDT version: what it does to the CPU is unknown
        uint core = cores.IsAll ? 0u : (uint)cores.Core;
        var frame = new BitStringBuilder(Bits);
        frame.Write(0, Marker, 2);
        frame.Write(2, command, 7);
        frame.Write(10, core, 5);
        frame[15] = cores.IsAll;
        frame.Write(ServiceBits, value, 64);

        return frame.ToBitString();
    }

    public HdtResponse Unpack(BitString response) => Frame64Response.Unpack(FrameChecks.Read(this, response), ServiceBits);
}
