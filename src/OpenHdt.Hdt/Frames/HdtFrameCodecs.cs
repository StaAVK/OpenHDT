namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The codec of a frame width. A register database stores the width, not a class name: it knows the format,
/// not the code of the library.
/// </summary>
public static class HdtFrameCodecs
{
    private static readonly IHdtFrameCodec Frame38 = new Frame38Codec();
    private static readonly IHdtFrameCodec Frame74 = new Frame74Codec();
    private static readonly IHdtFrameCodec Frame78 = new Frame78Codec();
    private static readonly IHdtFrameCodec Frame80 = new Frame80Codec();

    /// <exception cref="ArgumentOutOfRangeException">No codec has this width.</exception>
    public static IHdtFrameCodec ForBits(int bits) => bits switch
    {
        38 => Frame38,
        74 => Frame74,
        78 => Frame78,
        80 => Frame80,
        _ => throw new ArgumentOutOfRangeException(nameof(bits), bits, "no HDT frame codec has this width"),
    };
}
