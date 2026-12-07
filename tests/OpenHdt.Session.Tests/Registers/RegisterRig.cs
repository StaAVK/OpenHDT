using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Wiring;
using OpenHdt.Jtag.Testing.Adapters;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Pci;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Tests.Registers;

/// <summary>
/// A modelled K7 (38-bit frame) behind the fake adapter, halted, and a small made-up set with every kind of register:
/// no data of AMD.
/// </summary>
internal sealed class RegisterRig
{
    private const int IrBits = 5;

    private RegisterRig(FakeHdtCpu model, IRegisterService registers)
    {
        Model = model;
        Registers = registers;
    }

    public FakeHdtCpu Model { get; }

    public FakeHdtCore Core => Model.Cores[0];

    public IRegisterService Registers { get; }

    public static async Task<RegisterRig> OpenAsync()
    {
        var model = new FakeHdtCpu(new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame38, StartHalted = true });
        var chain = new TapChainModel(new ChainDescription([new ChainNodeDescription(IrBits, 0x006A_0003, 0x02)]));
        model.AttachTo(chain, 0);

        var adapter = new FakeJtagAdapter(chain, [HdtLines.DebugRequest, HdtLines.DebugReady]);
        HdtModelLines.Connect(adapter, HdtLines.DebugRequest, HdtLines.DebugReady, [model]);
        await adapter.OpenAsync(TestContext.Current.CancellationToken);

        var link = new JtagHdtLink(adapter, IrBits, new JtagHdtNode(new Frame38Codec()));
        var cpu = new PdmHdtCpu(link);
        await cpu.HaltAsync(TestContext.Current.CancellationToken);

        // a K7: one core, no count to read
        var roster = new CoreRoster(new PciService(cpu), null);

        return new RegisterRig(model, new RegisterService(cores => new PdmHdtCpu(link, cores), Set(), frameDataBits: 32, roster));
    }

    private static RegisterSetContent Set()
    {
        var cr0Fields = new FieldSetEntry(
        [
            new FieldEntry("PE", 0, 0, RegisterAccess.ReadWrite, null, []),
            new FieldEntry("ET", 4, 4, RegisterAccess.ReadOnly, null, []),
            new FieldEntry("PG", 31, 31, RegisterAccess.ReadWrite, null, []),
        ]);

        RegisterEntry Gpr(ulong address, string name, int bits) => new(RegisterSpace.Gpr, address, name, bits, RegisterAccess.ReadWrite, null, null);

        RegisterEntry Srb(ulong address, string name, int bits, RegisterAccess access = RegisterAccess.ReadWrite, FieldSetEntry? fields = null) =>
            new(RegisterSpace.Srb, address, name, bits, access, null, fields);

        var eaxFields = new FieldSetEntry([new FieldEntry("BIT4", 4, 4, RegisterAccess.ReadWrite, null, [])]);
        var eax = new RegisterEntry(RegisterSpace.Gpr, 0x00, "EAX", 32, RegisterAccess.ReadWrite, null, eaxFields);
        var fpuCw = Gpr(0x23, "FPU CW", 16);
        var xmmLow = Gpr(0x40, "XMM0_LO", 64);
        var xmmHigh = Gpr(0x41, "XMM0_HI", 64);
        var cr0 = Srb(0x000, "SR CR0", 32, fields: cr0Fields);
        var dr7 = Srb(0x006, "SR DR7", 32);
        var csSelector = Srb(0x0E1, "CS Sel", 16);
        var csSelectorCopy = Srb(0x204, "Emem CS Sel", 16);
        var trLimit = Srb(0x08D, "TR Limit", 32);
        var trLimitCopy = Srb(0x21E, "Emem TR Limit", 16);
        var sysCfgSrb = Srb(0x111, "SYS_CFG", 32);
        var readOnly = Srb(0x050, "RO_SRB", 32, RegisterAccess.ReadOnly);
        var writeOnly = Srb(0x051, "WO_SRB", 32, RegisterAccess.WriteOnly);
        var wideEmem = Srb(0x350, "Emem WIDE", 64);
        var wideLow = Srb(0x138, "BU_MCA_CTL", 64);
        var sysCfgMsr = new RegisterEntry(RegisterSpace.Msr, 0xC001_0010, "SYS_CFG", 64, RegisterAccess.ReadWrite, null, null);
        var pairHigh = Srb(0x060, "PAIR_HI", 32);
        var pairLow = Srb(0x061, "PAIR_LO", 32);
        var badMisc = Srb(0x070, "BAD_MISC", 32);
        var apicId = new RegisterEntry(RegisterSpace.ApicLocal, 0x20, "Local APIC ID [20]", 32, RegisterAccess.ReadWrite, null, null);

        return new RegisterSetContent(
            [
                eax, fpuCw, xmmLow, xmmHigh, cr0, dr7, csSelector, csSelectorCopy, trLimit, trLimitCopy, sysCfgSrb, readOnly,
                writeOnly, wideEmem, wideLow, pairHigh, pairLow, badMisc, sysCfgMsr, apicId,
            ],
            [cr0Fields, eaxFields],
            [],
            [
                new CompoundEntry("CS Sel", 16, RegisterAccess.ReadWrite, null, null, csSelector, [csSelectorCopy, csSelector], null),
                new CompoundEntry("DR7", 32, RegisterAccess.ReadWrite, null, null, dr7, [dr7], 7),
                new CompoundEntry("TR Limit", 32, RegisterAccess.ReadWrite, null, null, trLimit, [trLimitCopy, trLimit], null),

                // RESUME after a write would let the CPU run behind the caller's back
                new CompoundEntry("BAD MISC", 32, RegisterAccess.ReadWrite, null, null, badMisc, [badMisc], 6),
            ],
            []);
    }
}
