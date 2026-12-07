using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The 78-bit frame of K8 and later by the new HDT version [S]. Command: marker <c>0b10</c> in [1:0] (bit 1 is
/// <c>valid</c>), 7-bit command in [8:2], <c>atomic</c> = 0 in [9], core mask in [13:10] (<c>1 &lt;&lt; core</c>, or 0xF
/// for all), 64-bit value in [77:14]. Response: ready in [0], data in [77:14].
/// </summary>
public sealed class Frame78Codec : IHdtFrameCodec
{
    private const int ServiceBits = 14;
    private const uint Marker = 0b10;
    private const uint AllCoresMask = 0xF;

    public string Name => "78";

    public int Bits => 78;

    public int MaxCores => 4;

    public bool CanEncode(byte command) => command <= 0x7F;

    public bool CanAddress(CoreSelection cores) => cores.IsAll || (cores.IsSingle && cores.Core < MaxCores);

    public BitString Pack(byte command, ulong value, CoreSelection cores)
    {
        FrameChecks.Validate(this, command, cores);

        // atomic, bit 9, stays 0 like in the new HDT version: what it does to the CPU is unknown
        uint coreMask = cores.IsAll ? AllCoresMask : 1u << cores.Core;
        var frame = new BitStringBuilder(Bits);
        frame.Write(0, Marker, 2);
        frame.Write(2, command, 7);
        frame.Write(10, coreMask, 4);
        frame.Write(ServiceBits, value, 64);

        return frame.ToBitString();
    }

    public HdtResponse Unpack(BitString response) => Frame64Response.Unpack(FrameChecks.Read(this, response), ServiceBits);
}
