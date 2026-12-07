using OpenHdt.Bits;

namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>
/// The frame layouts as the model reads them, written bit by bit and independently of the codecs of OpenHdt.Hdt, so that
/// the codecs are checked against a second implementation. The all-zero frame is NOP.
/// </summary>
internal static class ModelFrames
{
    public static ModelCommand Decode(ModelFrameFormat format, BitString frame, int cores)
    {
        if (IsZero(frame))
            return ModelCommand.Nop;

        return format switch
        {
            ModelFrameFormat.Frame38 => Decode38(frame),
            ModelFrameFormat.Frame74 => Decode74(frame),
            ModelFrameFormat.Frame78 => Decode78(frame, cores),
            ModelFrameFormat.Frame80 => Decode80(frame, cores),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    public static BitString EncodeReady(ModelFrameFormat format, ulong data)
    {
        var frame = new BitStringBuilder((int)format);
        if (format == ModelFrameFormat.Frame38)
        {
            Set(frame, 0, 6, 0x01);
            Set(frame, 6, 32, data);

            return frame.ToBitString();
        }

        Set(frame, 0, 1, 1);
        Set(frame, ServiceBits(format), 64, data);

        return frame.ToBitString();
    }

    /// <summary>The answer of a CPU still busy with the last command: 0x62 in the first byte for K7 [H], bit 0 = 0 for the others.</summary>
    public static BitString EncodeBusy(ModelFrameFormat format)
    {
        var frame = new BitStringBuilder((int)format);
        if (format == ModelFrameFormat.Frame38)
            Set(frame, 0, 8, 0x62);

        return frame.ToBitString();
    }

    private static ModelCommand Decode38(BitString frame)
    {
        if (Get(frame, 0, 2) != 0b10)
            return ModelCommand.Malformed($"marker 0b{Convert.ToString((int)Get(frame, 0, 2), 2)} instead of 0b10");

        return new ModelCommand(false, (byte)Get(frame, 2, 4), Get(frame, 6, 32), 1);
    }

    private static ModelCommand Decode74(BitString frame)
    {
        if (CheckValid(frame) is { } problem)
            return ModelCommand.Malformed(problem);

        if (Get(frame, 8, 2) != 0)
            return ModelCommand.Malformed("bit 8 or 9 of a 74-bit frame is set: bit 8 is probably a flag, the debugger must not send it");

        return new ModelCommand(false, (byte)Get(frame, 2, 6), Get(frame, 10, 64), 1);
    }

    private static ModelCommand Decode78(BitString frame, int cores)
    {
        if ((CheckValid(frame) ?? CheckAtomic(frame)) is { } problem)
            return ModelCommand.Malformed(problem);

        uint field = (uint)Get(frame, 10, 4);
        uint mask = field == 0xF ? AllCores(cores) : field;

        return new ModelCommand(false, (byte)Get(frame, 2, 7), Get(frame, 14, 64), mask);
    }

    private static ModelCommand Decode80(BitString frame, int cores)
    {
        if ((CheckValid(frame) ?? CheckAtomic(frame)) is { } problem)
            return ModelCommand.Malformed(problem);

        bool broadcast = Get(frame, 15, 1) != 0;
        uint mask = broadcast ? AllCores(cores) : 1u << (int)Get(frame, 10, 5);

        return new ModelCommand(false, (byte)Get(frame, 2, 7), Get(frame, 16, 64), mask);
    }

    private static string? CheckValid(BitString frame)
    {
        if (Get(frame, 1, 1) != 1)
            return "a non-zero frame without the valid bit (bit 1)";

        if (Get(frame, 0, 1) != 0)
            return "bit 0 of the command frame is set: the marker is 0b10";

        return null;
    }

    private static string? CheckAtomic(BitString frame) =>
        Get(frame, 9, 1) != 0 ? "atomic is set: what it does is unknown, the debugger must not send it" : null;

    private static uint AllCores(int cores) => cores >= 32 ? uint.MaxValue : (1u << cores) - 1;

    private static int ServiceBits(ModelFrameFormat format) => format switch
    {
        ModelFrameFormat.Frame74 => 10,
        ModelFrameFormat.Frame78 => 14,
        ModelFrameFormat.Frame80 => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    private static bool IsZero(BitString frame) => frame == BitString.AllZeros(frame.Length);

    private static ulong Get(BitString frame, int first, int count) => frame.Slice(first, count).ToUInt64();

    private static void Set(BitStringBuilder frame, int first, int count, ulong value)
    {
        for (int k = 0; k < count; k++)
            frame[first + k] = (value >> k & 1) != 0;
    }
}
