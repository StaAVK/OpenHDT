using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>The argument checks every codec makes.</summary>
internal static class FrameChecks
{
    public static void Validate(IHdtFrameCodec codec, byte command, CoreSelection cores)
    {
        if (!codec.CanEncode(command))
            throw new ArgumentOutOfRangeException(nameof(command), $"command 0x{command:X2} is not encodable in a {codec.Name}-bit frame");

        if (!codec.CanAddress(cores))
            throw new ArgumentException($"{cores} is not addressable in a {codec.Name}-bit frame", nameof(cores));
    }

    /// <summary>The response as is, after checking that it is a frame of this codec.</summary>
    public static BitString Read(IHdtFrameCodec codec, BitString response) => response.Length == codec.Bits
        ? response
        : throw new ArgumentException($"a {codec.Name}-bit frame was expected, got {response.Length} bits", nameof(response));
}
