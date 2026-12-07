using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Hdt.Jtag.Link;

/// <summary>
/// A CPU in a chain node: its frame codec and its debug lines. Several nodes may share a line.
/// </summary>
public sealed record JtagHdtNode(IHdtFrameCodec Codec, LineId DebugRequest, LineId DebugReady)
{
    /// <summary>A node with the default lines <see cref="HdtLines.DebugRequest"/> and <see cref="HdtLines.DebugReady"/>.</summary>
    public JtagHdtNode(IHdtFrameCodec codec)
        : this(codec, HdtLines.DebugRequest, HdtLines.DebugReady)
    {
    }
}
