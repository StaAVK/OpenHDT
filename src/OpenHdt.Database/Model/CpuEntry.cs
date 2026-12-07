namespace OpenHdt.Database.Model;

/// <summary>
/// A CPU: it matches an IDCODE when <c>(IDCODE &amp; IdcodeMask) == Idcode</c>. <see cref="FrameBits"/> is the HDT frame
/// width computed by the converter, <see cref="IrBits"/> the IR length of its TAP, <see cref="Family"/> the AMD family
/// (7 for K7, 8 for K8).
/// </summary>
public sealed class CpuEntry
{
    public CpuEntry(uint idcode, uint idcodeMask, string name, int frameBits, int irBits, int family, RegisterSetContent set)
    {
        Idcode = idcode;
        IdcodeMask = idcodeMask;
        Name = name;
        FrameBits = frameBits;
        IrBits = irBits;
        Family = family;
        Set = set;
    }

    // for EF Core when it materializes a row
    private CpuEntry()
    {
    }

    public uint Idcode { get; private set; }

    public uint IdcodeMask { get; private set; }

    public string Name { get; private set; } = "";

    public int FrameBits { get; private set; }

    public int IrBits { get; private set; }

    public int Family { get; private set; }

    public RegisterSetContent Set { get; private set; } = null!;
}
