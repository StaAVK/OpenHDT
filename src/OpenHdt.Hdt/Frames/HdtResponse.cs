namespace OpenHdt.Hdt.Frames;

/// <summary>
/// A decoded response frame. <see cref="Status"/> is the service part of the frame as is, without interpretation: bits
/// [5:0] of the 38-bit frame, the bits below the data of the others.
/// </summary>
public readonly record struct HdtResponse(bool Ready, ulong Data, uint Status);
