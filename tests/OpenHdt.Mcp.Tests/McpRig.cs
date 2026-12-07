using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Session;

namespace OpenHdt.Mcp.Tests;

/// <summary>
/// The host of the server over a real session: a modelled K7 (38-bit frame), a new fake adapter for every lease, PCI and
/// one cache array behind the ports and MSRs of the model, and a made-up set with the names the session reads (as the
/// rig of the session tests): no data of AMD.
/// </summary>
internal sealed class McpRig : IAsyncDisposable
{
    public const uint K7Idcode = 0x006A_0003;
    public const uint Eax = 0x00;
    public const uint SysCfg = 0xC001_0010;
    public const uint TagSelect = 0xC001_21A0;
    public const uint TagLow = 0xC001_21A2;
    public const uint TagHigh = 0xC001_21A3;
    public const string TagArray = "DCache Tag B Array";

    private const int IrBits = 5;
    private const uint CsSelector = 0x0E1;
    private const uint CsSelectorCopy = 0x204;
    private const uint CsAttributes = 0x0C1;
    private const uint Cr0 = 0x000;
    private const uint Cr4 = 0x001;
    private const uint Cr3 = 0x10A;
    private const uint Dr7 = 0x006;
    private const uint Eflag = 0x08;
    private const uint CsBase = 0x0A1;
    private const uint Dr6 = 0x248;
    private const uint Dr6Master = 0x18A;
    private const uint HdtCfg = 0xC001_100A;
    private const uint DebugStatus = 0xC001_1006;

    private readonly TapChainModel _chain;

    public McpRig(bool startHalted = true)
    {
        Model = new FakeHdtCpu(new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame38, StartHalted = startHalted });
        _chain = new TapChainModel(new ChainDescription([new ChainNodeDescription(IrBits, K7Idcode, 0x02)]));
        Model.AttachTo(_chain, 0);
        MemoryMapModel.MapAsDram(Model.Cores[0]);
        Pci = new PciModel(Model, 0x8000_0000);
        Arrays = new CacheArrayModel(Model);
        Arrays.Add(TagSelect, [TagHigh, TagLow], 22);

        var set = Set();
        Host = new SessionHost(new HdtSessionOptions
        {
            Adapter = NewAdapter,
            Database = new RegisterRepository([new CpuEntry(K7Idcode, 0xFFFF_FFFF, "Made-up K7", 38, IrBits, 7, set)]),
        });
    }

    public FakeHdtCpu Model { get; }

    public FakeHdtCore Core => Model.Cores[0];

    public PciModel Pci { get; }

    public CacheArrayModel Arrays { get; }

    public SessionHost Host { get; }

    /// <summary>How many adapters the session asked for: one per lease.</summary>
    public int Adapters { get; private set; }

    public ValueTask DisposeAsync() => Host.DisposeAsync();

    private IJtagAdapter NewAdapter()
    {
        Adapters++;
        var adapter = new FakeJtagAdapter(_chain, [HdtLines.DebugRequest, HdtLines.DebugReady, StandardLines.Srst]);
        HdtModelLines.Connect(adapter, HdtLines.DebugRequest, HdtLines.DebugReady, Model);
        HdtModelLines.ConnectSystemReset(adapter, StandardLines.Srst, Model);

        return adapter;
    }

    private static RegisterSetContent Set()
    {
        var fieldSets = new List<FieldSetEntry>();
        var registers = new List<RegisterEntry>();

        RegisterEntry Add(RegisterSpace space, ulong address, string name, int bits, string? description = null, params (string Name, int Lo, int Hi, string? Description)[] fields)
        {
            FieldSetEntry? set = null;
            if (fields.Length > 0)
            {
                set = new FieldSetEntry([.. fields.Select(f => new FieldEntry(f.Name, f.Lo, f.Hi, RegisterAccess.ReadWrite, f.Description, []))]);
                fieldSets.Add(set);
            }

            var entry = new RegisterEntry(space, address, name, bits, RegisterAccess.ReadWrite, description, set);
            registers.Add(entry);

            return entry;
        }

        Add(RegisterSpace.Gpr, Eax, "rAX", 32);
        Add(RegisterSpace.Gpr, FakeHdtCore.Rip, "rIP", 32);
        Add(RegisterSpace.Gpr, Eflag, "rFLAG", 32, null, ("TrapFlag", 8, 8, null), ("ResumeFlag", 16, 16, null));
        var csBase = Add(RegisterSpace.Srb, CsBase, "CS Base", 32);
        Add(RegisterSpace.Srb, 0x01C, "Upper 4 bits Phys Addr", 32);
        var cs = Add(RegisterSpace.Srb, CsSelector, "CS Sel", 16);
        var csCopy = Add(RegisterSpace.Srb, CsSelectorCopy, "Emem CS Sel", 16);
        var csAttributes = Add(RegisterSpace.Srb, CsAttributes, "CS Attr.", 16, null, ("L", 9, 9, null), ("D", 10, 10, null));
        var cr0 = Add(RegisterSpace.Srb, Cr0, "SR CR0", 32, null, ("CR0_PE", 0, 0, null), ("CR0_PG", 31, 31, null));
        var cr4 = Add(RegisterSpace.Srb, Cr4, "SR CR4", 32, null, ("Physical Addr Exts", 5, 5, null));
        var cr3 = Add(RegisterSpace.Srb, Cr3, "BU_CR3", 32);
        var dr7 = Add(RegisterSpace.Srb, Dr7, "SR DR7", 32);
        var drs = Enumerable.Range(0, 4)
            .Select(n => (Sr: Add(RegisterSpace.Srb, 2 + (uint)n, $"SR DR{n}", 32), Emem: Add(RegisterSpace.Srb, 0x350 + 4 * (uint)n, $"Emem DR{n}", 32),
                Ic: Add(RegisterSpace.Srb, 0x1B0 + (uint)n, $"IC_DR{n}", 32)))
            .ToArray();
        var dr6 = Add(RegisterSpace.Srb, Dr6, "Emem DR6", 32, null, ("B0", 0, 0, null), ("B1", 1, 1, null), ("B2", 2, 2, null), ("B3", 3, 3, null));
        var dr6Master = Add(RegisterSpace.Srb, Dr6Master, "DR6_MSTR", 32);
        Add(RegisterSpace.Msr, HdtCfg, "HDT_CFG", 32, null, ("HDT_DBG", 0, 0, null));
        Add(RegisterSpace.Msr, DebugStatus, "DebugStatus", 32, null, ("Sys Manage Mode Active", 2, 2, null));
        Add(RegisterSpace.Msr, 0xC000_0080, "EFER", 64, null, ("LMA", 10, 10, null));
        Add(RegisterSpace.Msr, SysCfg, "SYS_CFG", 64, "system configuration", ("MtrrVarDramEn", 20, 20, "MTRR variable DRAM enable"));
        Add(RegisterSpace.Srb, 0x111, "SYS_CFG", 32);
        foreach (var (address, name, bits) in MemoryMapModel.Msrs)
            Add(RegisterSpace.Msr, address, name, bits);

        var tagSelect = Add(RegisterSpace.Msr, TagSelect, "SRB 1A0", 32);
        var tagLow = Add(RegisterSpace.Msr, TagLow, "SRB 1A2", 32);
        var tagHigh = Add(RegisterSpace.Msr, TagHigh, "SRB 1A3", 32);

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
            Compound($"DR{n}", 32, drs[n].Sr, 7, drs[n].Emem, drs[n].Sr, drs[n].Ic);

        Compound("DR6", 32, dr6, null, dr6, dr6Master);

        CombinationEntry Combination(string name, int bits, (string Name, int Lo, int Hi)[] fields, params RegisterEntry[] parts)
        {
            var set = new FieldSetEntry([.. fields.Select(f => new FieldEntry(f.Name, f.Lo, f.Hi, RegisterAccess.ReadWrite, null, []))]);
            fieldSets.Add(set);

            return new CombinationEntry(name, bits, RegisterAccess.ReadWrite, null, set, parts);
        }

        var tagAddress = Combination("DCacheTagArrayAddr", 32,
            [("Index", 6, 14), ("SP", 22, 22), ("ArrayID", 24, 27), ("WAY", 28, 28), ("W", 31, 31)], tagSelect);
        var tagData = Combination("DCacheTagArrayData", 64, [("V", 2, 2), ("Tag", 12, 35)], tagHigh, tagLow);

        return new RegisterSetContent(registers, fieldSets, [tagAddress, tagData], compounds, [new(TagArray, 1, tagAddress, tagData)]);
    }
}
