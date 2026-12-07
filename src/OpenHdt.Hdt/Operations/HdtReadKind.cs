namespace OpenHdt.Hdt.Operations;

/// <summary>The operand of READ: what is read at the address of the last LOAD_ADDRESS.</summary>
public enum HdtReadKind
{
    Mem8 = 0,
    Mem16 = 1,
    Mem32 = 2,
    Io8 = 3,
    Io16 = 4,
    Io32 = 5,
}
