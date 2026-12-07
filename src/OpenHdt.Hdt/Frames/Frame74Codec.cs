using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The 74-bit frame of K8 by the old HDT version [S]. Command: marker <c>0b10</c> in [1:0] (bit 1 is <c>valid</c>), 6-bit
/// command in [7:2], [8] = 0, [9] = 0, 64-bit value in [73:10]. Response: ready in [0], data in [73:10].
/// </summary>
public sealed class Frame74Codec : IHdtFrameCodec
{
    private const int ServiceBits = 10;
    private const uint Marker = 0b10;

    public string Name => "74";

    public int Bits => 74;

    public int MaxCores => 1;

    public bool CanEncode(byte command) => command <= 0x3F;

    public bool CanAddress(CoreSelection cores) => cores.IsAll || cores == CoreSelection.Single(0);

    public BitString Pack(byte command, ulong value, CoreSelection cores)
    {
        FrameChecks.Validate(this, command, cores);

        // Both HDT versions put cmd[7] into bit 8 and drop cmd[6]. All command codes are below 0x40, so bit 8 has always
        // been 0; it is probably a flag like atomic in the 78-bit frame, and we keep it 0 the same way [?]. Without it
        // the command bits run in a row from bit 2.
        var frame = new BitStringBuilder(Bits);
        frame.Write(0, Marker, 2);
        frame.Write(2, command, 6);
        frame.Write(ServiceBits, value, 64);

        return frame.ToBitString();
    }

    public HdtResponse Unpack(BitString response) => Frame64Response.Unpack(FrameChecks.Read(this, response), ServiceBits);
}
