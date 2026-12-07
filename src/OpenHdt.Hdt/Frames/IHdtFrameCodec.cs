using OpenHdt.Bits;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The rules of one HDT data register format: packing a command frame and decoding a response frame. Frames are LSB
/// bit strings of exactly <see cref="Bits"/> bits, bit 0 shifted first. Implementations are pure and stateless.
/// </summary>
public interface IHdtFrameCodec
{
    /// <summary>A short name for logs: "38", "78" …</summary>
    string Name { get; }

    /// <summary>The frame length in bits: 38, 74, 78 or 80.</summary>
    int Bits { get; }

    /// <summary>How many cores of one node the frame can address.</summary>
    int MaxCores { get; }

    bool CanEncode(byte command);

    bool CanAddress(CoreSelection cores);

    /// <summary>Packs a command into a frame of exactly <see cref="Bits"/> bits.</summary>
    /// <exception cref="ArgumentException">The command, the cores or the value do not fit the format.</exception>
    BitString Pack(byte command, ulong value, CoreSelection cores);

    /// <exception cref="ArgumentException">The response is not <see cref="Bits"/> bits long.</exception>
    HdtResponse Unpack(BitString response);
}
