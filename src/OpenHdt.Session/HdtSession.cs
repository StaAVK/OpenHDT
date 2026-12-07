using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Jtag.Probe;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Generations;
using OpenHdt.Session.Lease;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Memory.Map;
using OpenHdt.Session.Mode;
using OpenHdt.Session.Pci;
using OpenHdt.Session.Raw;
using OpenHdt.Session.Registers;
using OpenHdt.Session.Run;
using OpenHdt.Session.Smm;

namespace OpenHdt.Session;

/// <summary>
/// The composition root above HDT. The generation, the register set and the context registers live as long as the
/// session; the adapter, the link and the protocol CPU live one lease; the short state is forgotten with every lease.
/// </summary>
public sealed class HdtSession : IHdtSession
{
    private readonly AdapterLease _lease;
    private readonly RunService _run;
    private readonly CoreRoster _roster;

    private HdtSession(
        uint idcode,
        IHdtGeneration generation,
        AdapterLease lease,
        CoreRoster roster,
        RunService run,
        IModeService mode,
        ISmmService smm,
        IRegisterService registers,
        IMemoryService memory,
        IBreakpointService breakpoints,
        IPciService pci,
        ICacheArrayService cacheArrays,
        IRawService raw)
    {
        Idcode = idcode;
        GenerationName = generation.Name;
        _lease = lease;
        _roster = roster;
        _run = run;
        Run = run;
        Mode = mode;
        Smm = smm;
        Registers = registers;
        Memory = memory;
        Breakpoints = breakpoints;
        Pci = pci;
        CacheArrays = cacheArrays;
        Raw = raw;
    }

    public uint Idcode { get; }

    public string GenerationName { get; }

    public bool IsHeld => _lease.IsHeld;

    public IRunService Run { get; }

    public IModeService Mode { get; }

    public ISmmService Smm { get; }

    public IRegisterService Registers { get; }

    public IMemoryService Memory { get; }

    public IBreakpointService Breakpoints { get; }

    public IPciService Pci { get; }

    public ICacheArrayService CacheArrays { get; }

    public IRawService Raw { get; }

    /// <summary>
    /// Opens the adapter, resets the TAP and reads IDCODE, finds the CPU record, the generation by its family, the codec
    /// by its frame and the set, finds the context registers. The CPU is left as it was found; the adapter stays held until
    /// <see cref="ReleaseAsync"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">No CPU record, generation or register set for the IDCODE.</exception>
    /// <exception cref="KeyNotFoundException">The set lacks a register or a field a role needs.</exception>
    public static async ValueTask<HdtSession> OpenAsync(HdtSessionOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var adapter = options.Adapter();
        try
        {
            await adapter.OpenAsync(ct);
            // nothing goes into IR before the CPU is known: its IR length comes from the database
            uint idcode = await adapter.ReadIdcodeAfterTapResetAsync(ct);

            var record = options.Database.FindCpu(idcode)
                ?? throw new NotSupportedException($"unknown CPU {idcode:X8}: not in the database");

            // the record is found by the part of IDCODE, and eight K8 rev G share their part with a K7 (0680 is BH_G0A
            // and a Thoroughbred); the version of IDCODE may tell them apart, but nobody has seen it on a rev G. The IR
            // length does: 5 bits on K7, 8 on K8 F/G. Only ones go into IR until it is known
            var ir = await adapter.MeasureIrLengthAsync(ct: ct);
            if (ir.Bits != record.IrBits)
                throw new NotSupportedException($"CPU {idcode:X8}: IR is {ir.Bits} bits, the database record {record.Name} has {record.IrBits}: another CPU with the same IDCODE");

            var generation = HdtGenerationCatalog.Find(record.Family)
                ?? throw new NotSupportedException($"unknown CPU {idcode:X8}: no generation for family {record.Family}");

            // the HDT instruction alone takes a running K7 Barton into HDT (2026-12-05), not a K8 DH_E6 (2026-11-23):
            // a CPU found running is let go again after the measurement
            bool foundRunning = !await adapter.ReadLineAsync(HdtLines.DebugReady, ct);

            // K7 and K8 rev A-E both have 5 bits of IR; the HDT register tells them apart: 38 bits on K7, 74 or 78 on K8
            int frame = await adapter.MeasureDrLengthAsync(ir.Bits, JtagHdtLink.HdtInstruction, ct: ct);
            if (frame != record.FrameBits)
                throw new NotSupportedException($"CPU {idcode:X8}: the HDT register is {frame} bits, the database record {record.Name} has a frame of {record.FrameBits}");

            var codec = HdtFrameCodecs.ForBits(record.FrameBits);
            var set = options.Database.LoadSet(idcode)
                ?? throw new NotSupportedException($"unknown CPU {idcode:X8}: no register set for it");

            var state = new ShortState();
            var lease = new AdapterLease(options, generation, codec, record.IrBits, idcode, state);
            // the package: DBREQ#, resumes, resets, writes to every core; a mask of cores through On
            var cpu = new LeasedCpu(lease, state);
            Func<CoreSelection, IHdtCpu> cpus = cores => cpu.On(cores);
            ContextNames.Require(set);
            // the northbridge is one, its ports are reached through core 0
            var pci = new PciService(cpu.On(CoreSelection.Single(0)));
            var roster = new CoreRoster(pci, generation.CoreCountReader);
            var registers = new RegisterService(cpus, set, generation.FrameDataBits, roster);
            // by name, as on K7 and K8 alike: a set without it is refused here, before the first call
            uint physTypeSrb = (uint)set.Find(RegisterSpace.Srb, ContextNames.PhysType).Address;
            var cacheModeSwitcher = new CacheModeSwitcher(cpus, physTypeSrb, options.MemoryAccess);
            var memoryMap = new MemoryMap(registers, set, state);
            var memory = new MemoryService(cpus, registers, cacheModeSwitcher, memoryMap, roster, generation.PhysicalAddressBits);
            var table = new BreakpointTable();
            var debugRegisters = new DebugRegisters(registers, table);
            var codeAddress = new CodeLinearAddress(registers, set);
            var software = new SoftwareBreakpoints(memory, codeAddress, table);
            int hdtDebugBit = set.Find(RegisterSpace.Msr, ContextNames.HdtConfig).Field(ContextNames.HdtDebug).Lo;
            var coreReturn = new CoreReturn(cpu, registers, options.CpuOptions.StepTimeout);
            var trapStepper = new TrapStepper(cpus, registers, state, debugRegisters, hdtDebugBit, coreReturn);
            var analyzer = new StopAnalyzer(registers, state, table, debugRegisters, software, memory, roster,
                generation.StepsByTrapAfterDebugEntry);
            var watcher = new StopWatcher(cpu, state, analyzer, options.StopPollInterval);
            var run = new RunService(cpu, cpus, registers, state, table, debugRegisters, software, trapStepper, coreReturn, analyzer, watcher, roster,
                codeAddress, generation.StepsAfterReset, generation.StepsByTrapAfterDebugEntry);
            var mode = new ModeService(registers, set);
            var smm = new SmmService(cpu, cpus, registers, set, roster, run);
            var breakpoints = new BreakpointService(registers, set, table, debugRegisters, software, roster, generation.LinearAddressBits);
            var cacheArrays = new CacheArrayService(cpus, roster, set, generation.CacheArrayPartOrder, generation.L2CacheSizeReader);
            var raw = new RawService(cpus, roster);
            await lease.AttachAsync(adapter, ct);
            // straight to the protocol CPU: there is no stop of the session to analyse, no breakpoint to put back
            if (foundRunning && lease.Current!.IsInHdt)
                await lease.Current.ResumeAsync(HdtResumeKind.Resume, ct);

            return new HdtSession(idcode, generation, lease, roster, run, mode, smm, registers, memory, breakpoints, pci, cacheArrays, raw);
        }
        catch
        {
            await adapter.DisposeAsync();

            throw;
        }
    }

    public async ValueTask AcquireAsync(CancellationToken ct = default) =>
        await _lease.AcquireAsync(ct);

    public ValueTask ReleaseAsync(CancellationToken ct = default) => ReleaseAdapterAsync();

    public ValueTask<int> ReadCoreCountAsync(CancellationToken ct = default) => _roster.CountAsync(ct);

    public ValueTask DisposeAsync() => ReleaseAdapterAsync();

    // the watch ends first: a poll after the release would take the adapter again. The adapter goes even when taking the
    // software breakpoints out of memory fails
    private async ValueTask ReleaseAdapterAsync()
    {
        try
        {
            await _run.ForgetAsync();
        }
        finally
        {
            await _lease.ReleaseAsync();
        }
    }
}
