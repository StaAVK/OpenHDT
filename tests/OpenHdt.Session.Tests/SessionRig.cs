using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Session.Memory;

using OpenHdt.Session.Tests.Pci;

namespace OpenHdt.Session.Tests;

/// <summary>
/// A modelled K7 (38-bit frame) on a chain model, a new fake adapter for every lease, and a made-up set with the names
/// the session reads: no data of AMD. The board can be swapped for one with another IDCODE between leases.
/// </summary>
internal sealed class SessionRig
{
    public const uint K7Idcode = 0x006A_0003;
    public const uint DebugStatus = 0xC001_1006;
    public const uint SysCfg = 0xC001_0010;
    public const uint CsSelector = 0x0E1;
    public const uint CsSelectorCopy = 0x204;
    public const uint CsAttributes = 0x0C1;
    public const uint Cr0 = 0x000;
    public const uint Cr4 = 0x001;
    public const uint Cr3 = 0x10A;
    public const uint Dr7 = 0x006;
    public const uint Eax = 0x00;
    public const uint Eflag = 0x08;
    public const uint CsBase = 0x0A1;
    public const uint PhysType = 0x01C;
    public const uint Dr6 = 0x248;
    public const uint Dr6Master = 0x18A;
    public const uint HdtCfg = 0xC001_100A;
    public const uint Efer = 0xC000_0080;

    private const int IrBits = 5;

    private int _irBits = IrBits;

    private ModelFrameFormat _frame = ModelFrameFormat.Frame38;
    private int _readBusyAnswers;
    private int _family = 7;
    private int _cores = 1;
    private int _stepReads = 1;
    private bool _haltsOnHdtInstruction;

    private TapChainModel _chain = null!;

    private SessionRig()
    {
    }

    public FakeHdtCpu Model { get; private set; } = null!;

    public FakeHdtCore Core => Model.Cores[0];

    public HdtSession Session { get; private set; } = null!;

    /// <summary>How many adapters the session asked for: one per lease.</summary>
    public int Adapters { get; private set; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <param name="irBits">The IR length of the board's TAP and of the CPU record alike.</param>
    /// <param name="family">The family of the CPU record.</param>
    /// <param name="frame">The frame width of the CPU record and of the model alike.</param>
    /// <param name="recordIrBits">The IR length of the CPU record when it is not the board's.</param>
    /// <param name="recordFrame">The frame width of the CPU record when it is not the model's.</param>
    /// <param name="readBusyAnswers">Busy answers of the model to every READ, as the BIOS ROM gives them.</param>
    /// <param name="memoryAccess">The access by destination of the session, when not its default.</param>
    /// <param name="cores">The cores of the model; a K8 (family 8) reports them by CmpCap of F3xE8 of its northbridge.</param>
    /// <param name="stepReads">Reads of DBRDY a SINGLE_STEP of the model takes before its cores are halted again.</param>
    /// <param name="haltsOnHdtInstruction">The HDT instruction in IR halts the running model, as a K7 Barton.</param>
    public static async Task<SessionRig> OpenAsync(RegisterSetContent? set = null, bool startHalted = true, uint idcode = K7Idcode,
        int irBits = IrBits, int family = 7, int frame = 38, int? recordIrBits = null, int? recordFrame = null,
        int readBusyAnswers = 0, IReadOnlyDictionary<HdtMemoryDestination, HdtMemoryAccess>? memoryAccess = null, int cores = 1,
        int stepReads = 1, bool haltsOnHdtInstruction = false)
    {
        var rig = new SessionRig
        {
            _irBits = irBits, _frame = (ModelFrameFormat)frame, _readBusyAnswers = readBusyAnswers, _family = family, _cores = cores,
            _stepReads = stepReads, _haltsOnHdtInstruction = haltsOnHdtInstruction,
        };
        rig.ReplaceBoard(idcode, startHalted);
        var content = set ?? Set();
        var options = new HdtSessionOptions
        {
            Adapter = rig.NewAdapter,
            Database = new RegisterRepository(
                [new CpuEntry(K7Idcode, 0xFFFF_FFFF, "Made-up CPU", recordFrame ?? frame, recordIrBits ?? irBits, family, content)]),
        };
        if (memoryAccess is not null)
            options = options with { MemoryAccess = memoryAccess };

        rig.Session = await HdtSession.OpenAsync(options, Ct);

        return rig;
    }

    /// <summary>
    /// Like <see cref="OpenAsync"/>, but the open is expected to fail: the rig comes back with the exception, so a test
    /// can look at the board after it.
    /// </summary>
    public static async Task<(SessionRig Rig, Exception Error)> OpenFailingAsync(int irBits = IrBits, int frame = 38,
        int? recordIrBits = null, int? recordFrame = null)
    {
        var rig = new SessionRig { _irBits = irBits, _frame = (ModelFrameFormat)frame };
        rig.ReplaceBoard(K7Idcode);
        var content = Set();
        var options = new HdtSessionOptions
        {
            Adapter = rig.NewAdapter,
            Database = new RegisterRepository(
                [new CpuEntry(K7Idcode, 0xFFFF_FFFF, "Made-up CPU", recordFrame ?? frame, recordIrBits ?? irBits, 7, content)]),
        };

        var error = await Assert.ThrowsAnyAsync<Exception>(async () => await HdtSession.OpenAsync(options, Ct));

        return (rig, error);
    }

    /// <summary>The instruction in the IR of the board's TAP.</summary>
    public uint Instruction => _chain.Instruction(0);

    /// <summary>Another board from now on: a new model behind a new chain; the old one stays as it was.</summary>
    public void ReplaceBoard(uint idcode, bool startHalted = true)
    {
        Model = new FakeHdtCpu(new FakeHdtCpuOptions
        {
            Format = _frame, StartHalted = startHalted, ReadBusyAnswers = _readBusyAnswers, Cores = _cores,
            StepReads = _stepReads, HaltsOnHdtInstruction = _haltsOnHdtInstruction,
        });
        _chain = new TapChainModel(new ChainDescription([new ChainNodeDescription(_irBits, idcode, 0x02)]));
        Model.AttachTo(_chain, 0);
        foreach (var core in Model.Cores)
            MemoryMapModel.MapAsDram(core);

        if (_family != 8)
            return;

        // the northbridge of a K8: CmpCap in bits 13:12 of F3xE8, the cores less one
        Pci = new PciModel(Model, 0);
        var misc = Pci.Add(0, 0x18, 3);
        BitConverter.TryWriteBytes(misc.AsSpan(0xE8, 4), (uint)(_cores - 1) << 12);
    }

    /// <summary>The memory reads and writes of the model's commands.</summary>
    public IEnumerable<ModelCommandRecord> MemoryCommands() =>
        Model.Commands.Where(c => c.Executed && (c is { Code: 0xE, Value: <= 2 } || c.Code is >= 0x8 and <= 0xA));

    /// <summary>The values written to PHYS_TYPE: a write to an SRB takes its target from the LOAD_ADDRESS right before it.</summary>
    public List<ulong> PhysTypeWrites()
    {
        var writes = new List<ulong>();
        var commands = Model.Commands;
        for (int i = 1; i < commands.Count; i++)
        {
            if (commands[i].Code == 0x5 && commands[i - 1].Code == 0x1 && commands[i - 1].Value == PhysType)
                writes.Add(commands[i].Value);
        }

        return writes;
    }

    /// <summary>MSR reads of the model's commands, by number.</summary>
    public IEnumerable<uint> MsrReads() => Model.Commands.Where(c => c.Code == 0x6 && c.Executed).Select(c => (uint)c.Value);

    /// <summary>The configuration ports of a K8 model, which holds its northbridge; null on K7.</summary>
    public PciModel? Pci { get; private set; }

    /// <summary>The set of <see cref="OpenAsync"/>.</summary>
    public static RegisterSetContent Set() => Set(missing: null);

    /// <summary>
    /// The set of <see cref="Set()"/> widened as on K8: the names are the same, GPRs are 64-bit, R8 at 0x0B; SR DRn,
    /// Emem DRn and IC_DRn of 64 bits, Emem DRn 8 apart from 0x350 as in the database of K8.
    /// </summary>
    public static RegisterSetContent K8Set()
    {
        var k7 = Set();

        var registers = new Dictionary<RegisterEntry, RegisterEntry>(ReferenceEqualityComparer.Instance);
        foreach (var r in k7.Registers)
        {
            int emem = r.Name.StartsWith("Emem DR", StringComparison.Ordinal) && r.Name != "Emem DR6" ? r.Name[^1] - '0' : -1;
            bool debug = emem >= 0 || r.Name is "SR DR0" or "SR DR1" or "SR DR2" or "SR DR3" or "IC_DR0" or "IC_DR1" or "IC_DR2" or "IC_DR3";
            int bits = r.Space == RegisterSpace.Gpr || debug ? 64 : r.Bits;
            ulong address = emem >= 0 ? K8EmemDr(emem) : r.Address;
            registers.Add(r, new RegisterEntry(r.Space, address, r.Name, bits, r.Access, r.Description, r.FieldSet));
        }

        var r8 = new RegisterEntry(RegisterSpace.Gpr, 0x0B, "R8", 64, RegisterAccess.ReadWrite, null, null);
        var compounds = k7.Compounds
            .Select(c => new CompoundEntry(c.Name, c.Bits, c.Access, c.Description, c.FieldSet, registers[c.Read], [.. c.Writes.Select(w => registers[w])], c.Misc))
            .ToList();

        return new RegisterSetContent([.. registers.Values, r8], k7.FieldSets, [], compounds, []);
    }

    /// <summary>The set without the register <paramref name="register"/>, or without its field <paramref name="field"/>.</summary>
    public static RegisterSetContent SetWithout(string register, string? field = null) => Set((register, field));

    /// <summary>The set of <see cref="Set()"/> with the field <paramref name="field"/> two bits wide.</summary>
    public static RegisterSetContent SetWithWideField(string field) => Set(missing: null, wide: field);

    /// <summary>SR DRn, the address of slot <paramref name="n"/>.</summary>
    public static uint DrSrb(int n) => 2 + (uint)n;

    public static uint EmemDr(int n) => 0x350 + 4 * (uint)n;

    /// <summary>Emem DRn of <see cref="K8Set"/>: 64 bits each, the pair n / n+4, 8 apart.</summary>
    public static uint K8EmemDr(int n) => 0x350 + 8 * (uint)n;

    public static uint IcDr(int n) => 0x1B0 + (uint)n;

    /// <summary>The MISC codes the model got, in order.</summary>
    public IEnumerable<int> Miscs() => Model.Commands.Where(c => c.Code == 0xF && c.Executed).Select(c => (int)c.Value);

    private IJtagAdapter NewAdapter()
    {
        Adapters++;
        var adapter = new FakeJtagAdapter(_chain, [HdtLines.DebugRequest, HdtLines.DebugReady, StandardLines.Srst]);
        HdtModelLines.Connect(adapter, HdtLines.DebugRequest, HdtLines.DebugReady, Model);
        HdtModelLines.ConnectSystemReset(adapter, StandardLines.Srst, Model);

        return adapter;
    }

    private static RegisterSetContent Set((string Register, string? Field)? missing, string? wide = null)
    {
        var fieldSets = new List<FieldSetEntry>();
        var registers = new List<RegisterEntry>();

        RegisterEntry? Add(RegisterSpace space, ulong address, string name, int bits, params (string Name, int Bit)[] fields)
        {
            if (missing is { Field: null } && missing.Value.Register == name)
                return null;

            var kept = fields.Where(f => missing is null || missing.Value.Register != name || missing.Value.Field != f.Name).ToArray();
            FieldSetEntry? set = null;
            if (kept.Length > 0)
            {
                set = new FieldSetEntry([.. kept.Select(f => new FieldEntry(f.Name, f.Bit, f.Name == wide ? f.Bit + 1 : f.Bit, RegisterAccess.ReadWrite, null, []))]);
                fieldSets.Add(set);
            }

            var entry = new RegisterEntry(space, address, name, bits, RegisterAccess.ReadWrite, null, set);
            registers.Add(entry);

            return entry;
        }

        Add(RegisterSpace.Gpr, Eax, "rAX", 32);
        Add(RegisterSpace.Gpr, FakeHdtCore.Rip, "rIP", 32);
        Add(RegisterSpace.Gpr, Eflag, "rFLAG", 32, ("TrapFlag", 8), ("ResumeFlag", 16));
        var csBase = Add(RegisterSpace.Srb, CsBase, "CS Base", 32);
        Add(RegisterSpace.Srb, PhysType, "Upper 4 bits Phys Addr", 32);
        var cs = Add(RegisterSpace.Srb, CsSelector, "CS Sel", 16);
        var csCopy = Add(RegisterSpace.Srb, CsSelectorCopy, "Emem CS Sel", 16);
        var csAttributes = Add(RegisterSpace.Srb, CsAttributes, "CS Attr.", 16, ("L", 9), ("D", 10));
        var cr0 = Add(RegisterSpace.Srb, Cr0, "SR CR0", 32, ("CR0_PE", 0), ("CR0_PG", 31));
        var cr4 = Add(RegisterSpace.Srb, Cr4, "SR CR4", 32, ("Physical Addr Exts", 5));
        var cr3 = Add(RegisterSpace.Srb, Cr3, "BU_CR3", 32);
        var dr7 = Add(RegisterSpace.Srb, Dr7, "SR DR7", 32);
        var drs = Enumerable.Range(0, 4)
            .Select(n => (Sr: Add(RegisterSpace.Srb, DrSrb(n), $"SR DR{n}", 32), Emem: Add(RegisterSpace.Srb, EmemDr(n), $"Emem DR{n}", 32),
                Ic: Add(RegisterSpace.Srb, IcDr(n), $"IC_DR{n}", 32)))
            .ToArray();
        var dr6 = Add(RegisterSpace.Srb, Dr6, "Emem DR6", 32, ("B0", 0), ("B1", 1), ("B2", 2), ("B3", 3));
        var dr6Master = Add(RegisterSpace.Srb, Dr6Master, "DR6_MSTR", 32);
        Add(RegisterSpace.Msr, HdtCfg, "HDT_CFG", 32, ("HDT_DBG", 0));
        Add(RegisterSpace.Msr, DebugStatus, "DebugStatus", 32, ("Sys Manage Mode Active", 2));
        Add(RegisterSpace.Msr, Efer, "EFER", 64, ("LMA", 10));
        Add(RegisterSpace.Msr, SysCfg, "SYS_CFG", 64);
        foreach (var (address, name, bits) in MemoryMapModel.Msrs)
            Add(RegisterSpace.Msr, address, name, bits);

        var compounds = new List<CompoundEntry>();

        void Compound(string name, int bits, RegisterEntry? read, int? misc, params RegisterEntry?[] writes)
        {
            if (missing is { Field: null } && missing.Value.Register == name)
                return;

            if (read is null || writes.Any(w => w is null))
                return;

            compounds.Add(new CompoundEntry(name, bits, RegisterAccess.ReadWrite, null, null, read, [.. writes.Select(w => w!)], misc));
        }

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

        return new RegisterSetContent(registers, fieldSets, [], compounds, []);
    }
}
