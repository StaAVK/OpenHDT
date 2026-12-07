using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Session;

namespace OpenHdt.Gdb.Tests;

/// <summary>
/// The packets of the server over a real session: a modelled K7 (38-bit frame), or a dual core K8 (78-bit frame, its
/// northbridge reporting the cores by CmpCap of F3xE8), a new fake adapter for every lease, and a made-up set with the
/// names the session and the server read (the six selectors, the MSRs of the memory map): no data of AMD. The K8 has
/// 64-bit GPRs, R8-R15, 64-bit FS and GS bases and debug address registers (Emem DRn 8 apart), as the K8 sets of the
/// database.
/// </summary>
internal sealed class GdbRig : IAsyncDisposable
{
    public const uint K7Idcode = 0x006A_0003;
    public const uint PhysType = 0x01C;
    public const uint TopMem = MemoryMapModel.TopMem;
    public const uint CsSelector = 0x0E1;
    public const uint SsSelector = 0x0E2;
    public const uint Dr6 = 0x248;
    public const uint HdtCfg = 0xC001_100A;
    public const uint CsBase = 0x0A1;
    public const uint CsLimit = 0x081;
    public const uint CsAttributes = 0x0C1;
    public const uint Cr0 = 0x000;
    public const uint FsBase = 0x0A4;
    public const uint GsBase = 0x0A5;
    public const uint Efer = 0xC000_0080;

    /// <summary>The GPR number of R8; R9-R15 follow.</summary>
    public const int R8 = 0x0B;

    private const int IrBits = 5;

    // CF8 of the northbridge: bus 0, device 18h, function 3, register E8
    private const ulong Capabilities = 0x8000_0000 | 0x18 << 11 | 3 << 8 | 0xE8;

    private readonly TapChainModel _chain;
    private ulong _cf8;

    /// <param name="cores">2: a K8 of two cores instead of the K7.</param>
    public GdbRig(bool startHalted = true, int cores = 1)
    {
        bool k8 = cores > 1;
        Model = new FakeHdtCpu(new FakeHdtCpuOptions
        {
            Format = k8 ? ModelFrameFormat.Frame78 : ModelFrameFormat.Frame38, StartHalted = startHalted, Cores = cores,
        });
        _chain = new TapChainModel(new ChainDescription([new ChainNodeDescription(IrBits, K7Idcode, 0x02)]));
        Model.AttachTo(_chain, 0);
        // a flat code segment of protected mode, as the BIOS and coreboot run: base 0, limit 4 GiB
        foreach (var core in Model.Cores)
        {
            MemoryMapModel.MapAsDram(core);
            core.Srb[CsLimit] = 0xFFFF_FFFF;
            core.Srb[CsAttributes] = 1 << 10;
        }

        if (k8)
        {
            Model.IoWrite = (port, _, value) => _cf8 = port == 0xCF8 ? value : _cf8;
            Model.IoRead = (port, _) => port == 0xCF8 ? _cf8 : _cf8 == Capabilities ? (ulong)(cores - 1) << 12 : uint.MaxValue;
        }

        Options = new HdtSessionOptions
        {
            Adapter = NewAdapter,
            Database = new RegisterRepository(
                [new CpuEntry(K7Idcode, 0xFFFF_FFFF, k8 ? "Made-up K8" : "Made-up K7", k8 ? 78 : 38, IrBits, k8 ? 8 : 7, Set(k8))]),
        };
    }

    public FakeHdtCpu Model { get; }

    public FakeHdtCore Core => Model.Cores[0];

    public HdtSessionOptions Options { get; }

    public List<string> Log { get; } = [];

    /// <summary>How many adapters were asked for, and how many of them are open now.</summary>
    public int Adapters { get; private set; }

    public HdtSession? Session { get; private set; }

    public GdbMemory? Memory { get; private set; }

    public GdbTarget? Target { get; private set; }

    public GdbProgramCounter? Pc { get; private set; }

    public GdbThreads? Threads { get; private set; }

    public GdbRegisters? Registers { get; private set; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A session as the server opens it, and the target over it; D is bit 10 and L bit 9 of CS Attr.</summary>
    public async Task<GdbTarget> OpenTargetAsync(GdbPcMode mode = GdbPcMode.Linear, GdbArchitecture architecture = GdbArchitecture.I386)
    {
        Session = await HdtSession.OpenAsync(Options, Ct);
        Registers = GdbRegisters.Of(architecture);
        Threads = new GdbThreads(Session);
        Memory = new GdbMemory(Session, Threads);
        Pc = new GdbProgramCounter(Session, Threads, 10, 9, mode, Registers.Is64);
        Target = new GdbTarget(Session, Registers, Memory, Pc, new GdbMonitor(Session, Registers, Memory, Pc, Threads), Threads, Log.Add);

        return Target;
    }

    /// <summary>The CPU in real mode at <paramref name="segment"/>:<paramref name="ip"/>: base segment*16, limit FFFF, D = 0.</summary>
    public void RealMode(ushort segment, ulong ip)
    {
        Core.Srb[CsSelector] = segment;
        Core.Srb[CsBase] = (ulong)segment << 4;
        Core.Srb[CsLimit] = 0xFFFF;
        Core.Srb[CsAttributes] = 0;
        Core.Gpr[FakeHdtCore.Rip] = ip;
    }

    /// <summary>64-bit code of long mode on a core: EFER.LMA and CS.L, a flat CS with the base <paramref name="csBase"/>.</summary>
    public void LongMode(ulong rip, ulong csBase = 0, int core = 0)
    {
        var target = Model.Cores[core];
        target.Msr[Efer] = 1 << 10;
        target.Srb[CsSelector] = 0x10;
        target.Srb[CsBase] = csBase;
        target.Srb[CsAttributes] = 1 << 9;
        target.Gpr[FakeHdtCore.Rip] = rip;
    }

    /// <summary>Sends one packet to the target and takes its replies.</summary>
    public async Task<GdbAction> SendAsync(string packet) =>
        await Target!.HandleAsync(System.Text.Encoding.Latin1.GetBytes(packet), Ct);

    /// <summary>The single reply of a packet.</summary>
    public async Task<string> AskAsync(string packet) => Assert.Single((await SendAsync(packet)).Replies);

    /// <summary>The values PHYS_TYPE got, in order.</summary>
    public IEnumerable<ulong> PhysTypeWrites()
    {
        var commands = Model.Commands;
        for (int i = 1; i < commands.Count; i++)
        {
            if (commands[i].Code == 0x5 && commands[i - 1].Code == 0x1 && commands[i - 1].Value == PhysType)
                yield return commands[i].Value;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Session is not null)
            await Session.DisposeAsync();
    }

    private IJtagAdapter NewAdapter()
    {
        Adapters++;
        var adapter = new FakeJtagAdapter(_chain, [HdtLines.DebugRequest, HdtLines.DebugReady, StandardLines.Srst]);
        HdtModelLines.Connect(adapter, HdtLines.DebugRequest, HdtLines.DebugReady, Model);
        HdtModelLines.ConnectSystemReset(adapter, StandardLines.Srst, Model);

        return adapter;
    }

    private static RegisterSetContent Set(bool k8)
    {
        var fieldSets = new List<FieldSetEntry>();
        var registers = new List<RegisterEntry>();

        RegisterEntry Add(RegisterSpace space, ulong address, string name, int bits, params (string Name, int Bit)[] fields)
        {
            FieldSetEntry? set = null;
            if (fields.Length > 0)
            {
                set = new FieldSetEntry([.. fields.Select(f => new FieldEntry(f.Name, f.Bit, f.Bit, RegisterAccess.ReadWrite, null, []))]);
                fieldSets.Add(set);
            }

            var entry = new RegisterEntry(space, address, name, bits, RegisterAccess.ReadWrite, null, set);
            registers.Add(entry);

            return entry;
        }

        int gprBits = k8 ? 64 : 32;
        string[] gprs = ["rAX", "rCX", "rDX", "rBX", "rSP", "rBP", "rSI", "rDI"];
        for (int n = 0; n < gprs.Length; n++)
            Add(RegisterSpace.Gpr, (ulong)n, gprs[n], gprBits);

        Add(RegisterSpace.Gpr, FakeHdtCore.Rflags, "rFLAG", gprBits, ("TrapFlag", 8), ("ResumeFlag", 16));
        Add(RegisterSpace.Gpr, FakeHdtCore.Rip, "rIP", gprBits);
        if (k8)
        {
            for (int n = 8; n <= 15; n++)
                Add(RegisterSpace.Gpr, (ulong)(R8 + n - 8), $"R{n}", 64);
        }

        Add(RegisterSpace.Srb, FsBase, "FS Base", gprBits);
        Add(RegisterSpace.Srb, GsBase, "GS Base", gprBits);
        var csBase = Add(RegisterSpace.Srb, CsBase, "CS Base", 32);
        Add(RegisterSpace.Srb, CsLimit, "CS Limit", 32);
        Add(RegisterSpace.Srb, PhysType, "Upper 4 bits Phys Addr", 32);
        var cs = Add(RegisterSpace.Srb, CsSelector, "CS Sel", 16);
        var csCopy = Add(RegisterSpace.Srb, 0x204, "Emem CS Sel", 16);
        Add(RegisterSpace.Srb, SsSelector, "SS Sel", 16);
        Add(RegisterSpace.Srb, 0x0E3, "DS Sel", 16);
        Add(RegisterSpace.Srb, 0x0E0, "ES Sel", 16);
        Add(RegisterSpace.Srb, 0x0E4, "FS Sel", 16);
        Add(RegisterSpace.Srb, 0x0E5, "GS Sel", 16);
        var csAttributes = Add(RegisterSpace.Srb, CsAttributes, "CS Attr.", 16, ("L", 9), ("D", 10));
        var cr0 = Add(RegisterSpace.Srb, Cr0, "SR CR0", 32, ("CR0_PE", 0), ("CR0_PG", 31));
        var cr4 = Add(RegisterSpace.Srb, 0x001, "SR CR4", 32, ("Physical Addr Exts", 5));
        var cr3 = Add(RegisterSpace.Srb, 0x10A, "BU_CR3", 32);
        var dr7 = Add(RegisterSpace.Srb, 0x006, "SR DR7", 32);
        var drs = Enumerable.Range(0, 4)
            .Select(n => (Sr: Add(RegisterSpace.Srb, 2 + (uint)n, $"SR DR{n}", gprBits),
                Emem: Add(RegisterSpace.Srb, 0x350 + (uint)(gprBits / 8 * n), $"Emem DR{n}", gprBits),
                Ic: Add(RegisterSpace.Srb, 0x1B0 + (uint)n, $"IC_DR{n}", gprBits)))
            .ToArray();
        var dr6 = Add(RegisterSpace.Srb, Dr6, "Emem DR6", 32, ("B0", 0), ("B1", 1), ("B2", 2), ("B3", 3));
        var dr6Master = Add(RegisterSpace.Srb, 0x18A, "DR6_MSTR", 32);
        Add(RegisterSpace.Msr, HdtCfg, "HDT_CFG", 32, ("HDT_DBG", 0));
        Add(RegisterSpace.Msr, 0xC001_1006, "DebugStatus", 32, ("Sys Manage Mode Active", 2));
        Add(RegisterSpace.Msr, Efer, "EFER", 64, ("LMA", 10));
        Add(RegisterSpace.Msr, MemoryMapModel.SysCfg, "SYS_CFG", 64);
        foreach (var (address, name, bits) in MemoryMapModel.Msrs)
            Add(RegisterSpace.Msr, address, name, bits);

        var compounds = new List<CompoundEntry>();
        void Compound(string name, int bits, RegisterEntry read, int? misc, params RegisterEntry[] writes) =>
            compounds.Add(new CompoundEntry(name, bits, RegisterAccess.ReadWrite, null, null, read, writes, misc));

        Compound("CS Sel", 16, cs, null, csCopy, cs);
        Compound("CS Attr", 16, csAttributes, null, csAttributes);
        Compound("CR0", 32, cr0, null, cr0);
        Compound("CR4", 32, cr4, 8, cr4);
        Compound("CR3", 32, cr3, 8, cr3);
        Compound("DR7", 32, dr7, 7, dr7);
        Compound("CS Base", 32, csBase, null, csBase);
        for (int n = 0; n < drs.Length; n++)
            Compound($"DR{n}", gprBits, drs[n].Sr, 7, drs[n].Emem, drs[n].Sr, drs[n].Ic);

        Compound("DR6", 32, dr6, null, dr6, dr6Master);

        return new RegisterSetContent(registers, fieldSets, [], compounds, []);
    }
}
