namespace OpenHdt.Session.Memory.Map;

/// <summary>The memory type of an MTRR, as x86 encodes it; a reserved encoding is taken for UC.</summary>
public enum MemoryType
{
    Uc = 0,
    Wc = 1,
    Wt = 4,
    Wp = 5,
    Wb = 6,
}
