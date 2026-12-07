namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>A command the CPU received, NOP excluded, and whether it was executed.</summary>
public readonly record struct ModelCommandRecord(byte Code, ulong Value, uint CoreMask, bool Executed)
{
    public override string ToString() => $"{Code:X2} {Value:X} cores 0x{CoreMask:X}{(Executed ? "" : " (not executed)")}";
}
