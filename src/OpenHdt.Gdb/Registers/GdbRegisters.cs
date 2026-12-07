using OpenHdt.Database.Model;

namespace OpenHdt.Gdb.Registers;

/// <summary>
/// The registers of one target description, in its order: the numbers of <c>p</c> and <c>P</c> are the indexes here.
/// i386: <c>org.gnu.gdb.i386.core</c> in the order of GDB's i386, the low 32 bits, reported as the architecture i8086
/// so that <c>set architecture</c> switches the disassembler between 16 and 32 bits. x86-64: the same feature in the
/// order of GDB's amd64, 64 bits, then <c>org.gnu.gdb.i386.segments</c> (FS and GS base, by which GDB finds the per-CPU
/// data of Linux). Both end with <c>org.openhdt.x86.segments</c>. The names of the session are the same in the K7 and
/// K8 sets of the database; R8-R15 are in the K8 sets only.
/// </summary>
internal sealed class GdbRegisters
{
    public const string Core = "org.gnu.gdb.i386.core";

    /// <summary>FS and GS base of x86-64, read only.</summary>
    public const string Bases = "org.gnu.gdb.i386.segments";

    /// <summary>CR0 and the hidden part of CS, read only: the code size for the disassembler comes from CS.D.</summary>
    public const string Segments = "org.openhdt.x86.segments";

    private GdbRegisters(GdbArchitecture architecture, string name, IReadOnlyList<GdbRegister> all, int pc)
    {
        Architecture = architecture;
        Name = name;
        All = all;
        Pc = all[pc];
        Xml = TargetDescription.Build(this);
    }

    public static GdbRegisters I386 { get; } = BuildI386();

    public static GdbRegisters X64 { get; } = BuildX64();

    public GdbArchitecture Architecture { get; }

    /// <summary>The architecture of <c>target.xml</c>.</summary>
    public string Name { get; }

    public IReadOnlyList<GdbRegister> All { get; }

    /// <summary>eip or rip: the program counter, linear or raw by the mode of the server.</summary>
    public GdbRegister Pc { get; }

    /// <summary>The value of <c>--arch</c> that names it.</summary>
    public string Option => Is64 ? "x86-64" : "i386";

    /// <summary>rip and the GPRs are 64 bits.</summary>
    public bool Is64 => Architecture == GdbArchitecture.X64;

    public string Xml { get; }

    /// <summary>The set of a chosen description, not <see cref="GdbArchitecture.Auto"/>.</summary>
    public static GdbRegisters Of(GdbArchitecture architecture) => architecture switch
    {
        GdbArchitecture.I386 => I386,
        GdbArchitecture.X64 => X64,
        _ => throw new ArgumentOutOfRangeException(nameof(architecture), architecture, "auto is chosen at the connection"),
    };

    private static GdbRegisters BuildI386()
    {
        var all = new List<GdbRegister>
        {
            Gpr("eax", "rAX", 32),
            Gpr("ecx", "rCX", 32),
            Gpr("edx", "rDX", 32),
            Gpr("ebx", "rBX", 32),
            Gpr("esp", "rSP", 32, "data_ptr"),
            Gpr("ebp", "rBP", 32, "data_ptr"),
            Gpr("esi", "rSI", 32),
            Gpr("edi", "rDI", 32),
            Gpr("eip", "rIP", 32, "code_ptr"),
            Gpr("eflags", "rFLAG", 32),
        };
        AddSelectorsAndFpu(all);
        AddSegments(all);

        // GDB takes an architecture the user sets only when it is not narrower than the reported one: under i386 a set
        // architecture i8086 is shown but still disassembles 32-bit code, under i8086 both ways work
        // (GDB 18.1 on the board, 2026-12-02)
        return new GdbRegisters(GdbArchitecture.I386, "i8086", [.. all], 8);
    }

    private static GdbRegisters BuildX64()
    {
        var all = new List<GdbRegister>
        {
            Gpr("rax", "rAX", 64),
            Gpr("rbx", "rBX", 64),
            Gpr("rcx", "rCX", 64),
            Gpr("rdx", "rDX", 64),
            Gpr("rsi", "rSI", 64),
            Gpr("rdi", "rDI", 64),
            Gpr("rbp", "rBP", 64, "data_ptr"),
            Gpr("rsp", "rSP", 64, "data_ptr"),
        };
        for (int n = 8; n <= 15; n++)
            all.Add(Gpr($"r{n}", $"R{n}", 64));

        int pc = all.Count;
        all.Add(Gpr("rip", "rIP", 64, "code_ptr"));
        // GDB takes eflags as 32 bits; the high half of rFLAGS is zero
        all.Add(Gpr("eflags", "rFLAG", 32));
        AddSelectorsAndFpu(all);
        all.Add(new GdbRegister("fs_base", 64, "int64", null, RegisterSpace.Srb, "FS Base", Bases, ReadOnly: true));
        all.Add(new GdbRegister("gs_base", 64, "int64", null, RegisterSpace.Srb, "GS Base", Bases, ReadOnly: true));
        AddSegments(all);

        return new GdbRegisters(GdbArchitecture.X64, "i386:x86-64", [.. all], pc);
    }

    private static void AddSelectorsAndFpu(List<GdbRegister> all)
    {
        foreach (string segment in (string[])["cs", "ss", "ds", "es", "fs", "gs"])
            all.Add(new GdbRegister(segment, 32, "int32", null, RegisterSpace.Srb, $"{segment.ToUpperInvariant()} Sel", Core));

        // the FPU parts of the database have not been read on the board in this layout yet: unavailable for now
        for (int n = 0; n < 8; n++)
            all.Add(new GdbRegister($"st{n}", 80, "i387_ext", null, RegisterSpace.Gpr, null, Core));

        foreach (string control in (string[])["fctrl", "fstat", "ftag", "fiseg", "fioff", "foseg", "fooff", "fop"])
            all.Add(new GdbRegister(control, 32, "int", "float", RegisterSpace.Gpr, null, Core));
    }

    private static void AddSegments(List<GdbRegister> all)
    {
        all.Add(Segment("cr0", 32, "SR CR0"));
        all.Add(Segment("cs_base", 32, "CS Base"));
        all.Add(Segment("cs_limit", 32, "CS Limit"));
        all.Add(Segment("cs_attr", 16, "CS Attr."));
    }

    private static GdbRegister Gpr(string name, string sessionName, int bits, string? type = null) =>
        new(name, bits, type ?? (bits == 64 ? "int64" : "int32"), null, RegisterSpace.Gpr, sessionName, Core);

    private static GdbRegister Segment(string name, int bits, string sessionName) =>
        new(name, bits, bits == 16 ? "uint16" : "uint32", "system", RegisterSpace.Srb, sessionName, Segments, ReadOnly: true);
}
