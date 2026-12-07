namespace OpenHdt.Hdt.Pipeline;

/// <summary>The HDT command codes, K7 [H], K8 and later [S].</summary>
public enum HdtCommandCode : byte
{
    LoadAddress = 0x1,
    ReadGpr = 0x2,
    WriteGpr = 0x3,
    ReadSrb = 0x4,
    WriteSrb = 0x5,
    ReadMsr = 0x6,
    WriteMsr = 0x7,
    WriteMem8 = 0x8,
    WriteMem16 = 0x9,
    WriteMem32 = 0xA,
    WriteIo8 = 0xB,
    WriteIo16 = 0xC,
    WriteIo32 = 0xD,

    /// <summary>READ, the operand says what is read: memory or a port of 8, 16 or 32 bits.</summary>
    Read = 0xE,

    /// <summary>MISC, the operand is a code: resume, reset, step, flush and the like.</summary>
    Misc = 0xF,
}
