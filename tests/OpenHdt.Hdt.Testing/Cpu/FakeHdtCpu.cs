using OpenHdt.Bits;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>
/// A CPU behind the HDT data register (IR 0x06) of a <see cref="TapChainModel"/> node. The pipeline
/// comes from the TAP itself: Update-DR executes the command of the frame, Capture-DR of the next scan loads its result.
/// Lines are not wired here: <see cref="SetDebugRequest"/> and <see cref="ReadDebugReady"/> are called by
/// <c>HdtModelLines</c> or by a test. Time is counted in reads of DBRDY.
/// </summary>
public sealed class FakeHdtCpu : IModelDataRegister, IModelInstructionSelected
{
    public const uint Instruction = 0x06;

    private const byte LoadAddress = 0x1;
    private const byte ReadGpr = 0x2;
    private const byte WriteGpr = 0x3;
    private const byte ReadSrb = 0x4;
    private const byte WriteSrb = 0x5;
    private const byte ReadMsr = 0x6;
    private const byte WriteMsr = 0x7;
    private const byte WriteMem8 = 0x8;
    private const byte WriteMem32 = 0xA;
    private const byte WriteIo8 = 0xB;
    private const byte WriteIo32 = 0xD;
    private const byte Read = 0xE;
    private const byte Misc = 0xF;

    private const int ResetHardware = 1;
    private const int ResetInit = 2;
    private const int SingleStep = 5;
    private const int Wbinvd = 9;
    private const int LastMiscCode = 10;

    private readonly FakeHdtCpuOptions _options;
    private readonly FakeHdtCore[] _cores;
    private int _haltCountdown;
    private uint _haltMask;
    private bool _stepping;
    private uint _stepMask;
    private int _stepCountdown;
    private int _busyAnswers;
    private bool _busy;
    private bool _lost;
    private ulong? _response;

    public FakeHdtCpu(FakeHdtCpuOptions? options = null)
    {
        _options = options ?? new FakeHdtCpuOptions();
        int maxCores = _options.Format switch
        {
            ModelFrameFormat.Frame78 => 4,
            ModelFrameFormat.Frame80 => 32,
            _ => 1,
        };
        if (_options.Cores < 1 || _options.Cores > maxCores)
            throw new ArgumentOutOfRangeException(nameof(options), $"a {(int)_options.Format}-bit CPU has 1..{maxCores} cores");

        _cores = [.. Enumerable.Range(0, _options.Cores).Select(n => new FakeHdtCore(n))];
        SetHalted(AllCores, _options.StartHalted);
    }

    public FakeHdtCpuOptions Options => _options;

    public IReadOnlyList<FakeHdtCore> Cores => _cores;

    public int Bits => (int)_options.Format;

    /// <summary>DBRDY: any core is in HDT [H].</summary>
    public bool IsHalted => _cores.Any(c => c.IsHalted);

    /// <summary>The cores the last SINGLE_STEP went to, a bit per core.</summary>
    public uint StepMask { get; private set; }

    public bool DebugRequest { get; private set; }

    /// <summary>The system reset of the board (SYS_RST#) is held: the CPU does not run and does not halt.</summary>
    public bool SystemReset { get; private set; }

    /// <summary>How many times the CPU went to the reset vector: by MISC 1 or 2, or by the system reset.</summary>
    public int Resets { get; private set; }

    /// <summary>How many times DBRDY was read.</summary>
    public int DebugReadyReads { get; private set; }

    /// <summary>Physical memory, sparse, by byte; a byte never written reads 0.</summary>
    public Dictionary<ulong, byte> Memory { get; } = [];

    /// <summary>Every command received, NOP excluded.</summary>
    public List<ModelCommandRecord> Commands { get; } = [];

    /// <summary>
    /// What a real CPU would not survive or would ignore: a command to a running CPU, a command before the last one was
    /// ready, a malformed frame, an unknown command. A test of correct code expects this list to stay empty. READ_GPR to
    /// a running core while another one is in HDT is not here: it is how a debugger finds out the core still runs,
    /// answered "not ready" [H].
    /// </summary>
    public List<string> Violations { get; } = [];

    /// <summary>A port read: (port, bytes) → value. By default the open bus answers all ones.</summary>
    public Func<ulong, int, ulong>? IoRead { get; set; }

    /// <summary>A port write: (port, bytes, value).</summary>
    public Action<ulong, int, ulong>? IoWrite { get; set; }

    /// <summary>An MSR read: number → value; <c>null</c> falls back to <see cref="FakeHdtCore.Msr"/>.</summary>
    public Func<uint, ulong?>? MsrRead { get; set; }

    /// <summary>An MSR write, after <see cref="FakeHdtCore.Msr"/> took it: (number, value).</summary>
    public Action<uint, ulong>? MsrWritten { get; set; }

    /// <summary>Called when a MISC code lets the CPU run (0, 3, 4, 6): the test plays what the CPU does next.</summary>
    public Action<FakeHdtCpu, int>? Resumed { get; set; }

    /// <summary>Called when a single step completes: the test plays the instruction.</summary>
    public Action<FakeHdtCpu>? Stepped { get; set; }

    /// <summary>Connects the HDT register (IR 0x06) to a node of the chain.</summary>
    public void AttachTo(TapChainModel chain, int node)
    {
        ArgumentNullException.ThrowIfNull(chain);
        chain.Attach(node, Instruction, this);
    }

    /// <summary>The HDT instruction in IR: halts a running CPU when <see cref="FakeHdtCpuOptions.HaltsOnHdtInstruction"/>.</summary>
    public void Selected()
    {
        if (!_options.HaltsOnHdtInstruction || !AnyRunning || SystemReset)
            return;

        _haltCountdown = 0;
        SetHalted(AllCores, true);
    }

    /// <summary>
    /// DBREQ#: asserted on a running CPU halts it after <see cref="FakeHdtCpuOptions.HaltReads"/> reads of DBRDY; with a
    /// core in HDT already (DBRDY high) the running ones halt at once, as fast as the request takes to reach them.
    /// </summary>
    public void SetDebugRequest(bool asserted)
    {
        DebugRequest = asserted;

        if (!asserted)
            _haltCountdown = 0;
        else if (AnyRunning && IsHalted && !SystemReset)
            SetHalted(AllCores, true);
        else if (AnyRunning && !_stepping && !SystemReset)
            StartHaltCountdown();
    }

    /// <summary>
    /// SYS_RST#: asserted, the board is held in reset and the CPU neither runs nor answers; released, the CPU starts at
    /// the reset vector and halts there when DBREQ# is held, as on the bench [H].
    /// </summary>
    public void SetSystemReset(bool asserted)
    {
        if (asserted == SystemReset)
            return;

        SystemReset = asserted;
        if (asserted)
        {
            SetHalted(AllCores, false);
            _stepping = false;
            _haltCountdown = 0;
            _busy = false;
            _lost = false;
            _busyAnswers = 0;
            _response = null;

            return;
        }

        ToResetVector();
        if (DebugRequest)
            StartHaltCountdown();
    }

    /// <summary>
    /// The CPU leaves HDT by itself, as after a reset from outside or CF9: it runs, and DBREQ# is not asserted.
    /// </summary>
    public void LeaveHdt()
    {
        SetHalted(AllCores, false);
        _stepping = false;
        _haltCountdown = 0;
        _busy = false;
        _lost = false;
        _busyAnswers = 0;
        _response = null;
    }

    /// <summary>
    /// A running CPU stops by itself (a breakpoint, an exception into HDT) after <paramref name="reads"/> reads of DBRDY;
    /// 0 stops it now. <paramref name="core"/>: only that core stops, as a breakpoint of one core does [H]; null — every
    /// core.
    /// </summary>
    public void HaltAfter(int reads, int? core = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(reads);
        uint mask = core is { } n ? 1u << n : AllCores;
        if (reads == 0)
        {
            SetHalted(mask, true);
        }
        else
        {
            _haltCountdown = reads;
            _haltMask = mask;
        }
    }

    /// <summary>DBRDY: 1 when the CPU is halted. Every read is a tick of model time.</summary>
    public bool ReadDebugReady()
    {
        DebugReadyReads++;

        if (_stepping)
        {
            if (_stepCountdown > 0)
            {
                _stepCountdown--;
            }
            else
            {
                _stepping = false;
                SetHalted(_stepMask, true);
                Stepped?.Invoke(this);
            }
        }
        else if (_haltCountdown > 0 && --_haltCountdown == 0)
        {
            SetHalted(_haltMask, true);
        }

        return IsHalted;
    }

    /// <summary>A write through HDT to one of these bytes is lost, as to ROM.</summary>
    public HashSet<ulong> ReadOnlyMemory { get; } = [];

    public void WriteMemory(ulong address, ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            if (!ReadOnlyMemory.Contains(address + (ulong)i))
                Memory[address + (ulong)i] = bytes[i];
        }
    }

    public ulong ReadMemory(ulong address, int bytes)
    {
        ulong value = 0;
        for (int i = 0; i < bytes; i++)
            value |= (ulong)Memory.GetValueOrDefault(address + (ulong)i) << (8 * i);

        return value;
    }

    // Capture-DR: the answer to the command of the previous scan
    public BitString Capture()
    {
        // a running CPU does not answer [?]: the model gives zeros, which no format reads as ready. While core 0 runs no
        // core answers [H]
        if (!_cores[0].IsHalted)
            return BitString.AllZeros(Bits);

        // a command a running core did not take is never answered [?]; a newer one taken ends the wait
        if (_lost)
            return ModelFrames.EncodeBusy(_options.Format);

        if (_busyAnswers > 0)
        {
            _busyAnswers--;

            return ModelFrames.EncodeBusy(_options.Format);
        }

        // the CPU is busy until it has given the ready answer: a command in the scan that got "busy" is lost [H]
        _busy = false;

        return _response is { } data ? ModelFrames.EncodeReady(_options.Format, data) : BitString.AllZeros(Bits);
    }

    // Update-DR: the command of this scan
    public void Update(BitString value)
    {
        var command = ModelFrames.Decode(_options.Format, value, _cores.Length);
        if (command.IsNop)
            return;

        if (command.Problem is { } problem)
        {
            Violations.Add($"malformed frame: {problem}");

            return;
        }

        var cores = _cores.Where(c => (command.CoreMask >> c.Number & 1) != 0).ToArray();
        // while core 0 runs no core answers, and a running core does not answer itself [H]
        string? refusal = !_cores[0].IsHalted ? "the CPU is running"
            : cores.Any(c => !c.IsHalted) ? "a selected core is running"
            : _busy ? "the previous command is not ready, the command is lost"
            : null;
        if (refusal is null && (cores.Length == 0 || (_cores.Length < 32 && command.CoreMask >> _cores.Length != 0)))
            refusal = $"core mask 0x{command.CoreMask:X} selects a core the CPU does not have";

        if (refusal is not null)
        {
            bool running = !_cores[0].IsHalted || cores.Any(c => !c.IsHalted);
            if (!(running && command.Code == ReadGpr && IsHalted))
                Violations.Add($"command 0x{command.Code:X2} {command.Value:X}: {refusal}");

            _lost = running;
            Commands.Add(new ModelCommandRecord(command.Code, command.Value, command.CoreMask, false));

            return;
        }

        _lost = false;
        Commands.Add(new ModelCommandRecord(command.Code, command.Value, command.CoreMask, true));
        _response = command.Code == Misc ? RunMisc((int)command.Value, command.CoreMask) : Execute(cores, command);

        if (command.Code == Read && _options.ReadBusyAnswers > 0)
        {
            _busyAnswers = _options.ReadBusyAnswers;
            _busy = true;
        }
    }

    // every selected core executes the command; the answer is the one of the lowest core [?]
    private ulong? Execute(FakeHdtCore[] cores, ModelCommand command)
    {
        ulong? answer = null;
        foreach (var core in cores)
        {
            ulong? result = Execute(core, command.Code, command.Value);
            if (result is null)
                return null;

            answer ??= result;
        }

        return answer;
    }

    private ulong? Execute(FakeHdtCore core, byte code, ulong value)
    {
        ulong width = _options.Format == ModelFrameFormat.Frame38 ? uint.MaxValue : ulong.MaxValue;
        switch (code)
        {
            case LoadAddress:
                core.Address = value;

                return value;
            case ReadGpr:
                return value < FakeHdtCore.GprCount ? core.Gpr[value] & width : Violate($"READ_GPR {value}: no such register");
            case WriteGpr:
                if (core.Address >= FakeHdtCore.GprCount)
                    return Violate($"WRITE_GPR to {core.Address}: no such register");

                core.Gpr[core.Address] = value;

                return value;
            case ReadSrb:
                return core.Srb.GetValueOrDefault((uint)value) & width;
            case WriteSrb:
                core.Srb[(uint)core.Address] = value;

                return value;
            case ReadMsr:
            {
                ulong msr = MsrRead?.Invoke((uint)value) ?? core.Msr.GetValueOrDefault((uint)value);
                core.Srb[FakeHdtCore.MsrHighSrb] = msr >> 32;

                return msr & uint.MaxValue;
            }
            case WriteMsr:
            {
                ulong msr = core.Srb.GetValueOrDefault(FakeHdtCore.MsrHighSrb) << 32 | (value & uint.MaxValue);
                core.Msr[(uint)core.Address] = msr;
                MsrWritten?.Invoke((uint)core.Address, msr);

                return value;
            }
            case >= WriteMem8 and <= WriteMem32:
            {
                int bytes = 1 << (code - WriteMem8);
                Span<byte> data = stackalloc byte[8];
                BitConverter.TryWriteBytes(data, value);
                WriteMemory(core.Address, data[..bytes]);
                Advance(core, bytes);

                return value;
            }
            case >= WriteIo8 and <= WriteIo32:
            {
                int bytes = 1 << (code - WriteIo8);
                IoWrite?.Invoke(core.Address, bytes, value & Mask(bytes));

                return value;
            }
            case Read:
                return ReadSubcode(core, value);
            default:
                return Violate($"command 0x{code:X2} is not modelled");
        }
    }

    private ulong? ReadSubcode(FakeHdtCore core, ulong subcode)
    {
        switch (subcode)
        {
            case <= 2:
            {
                int bytes = 1 << (int)subcode;
                ulong value = ReadMemory(core.Address, bytes);
                Advance(core, bytes);

                return value;
            }
            case <= 5:
            {
                int bytes = 1 << (int)(subcode - 3);

                return (IoRead?.Invoke(core.Address, bytes) ?? ulong.MaxValue) & Mask(bytes);
            }
            default:
                return Violate($"READ subcode {subcode} is not modelled");
        }
    }

    private ulong? RunMisc(int code, uint mask)
    {
        if (code > LastMiscCode)
            return Violate($"MISC {code} does not exist");

        switch (code)
        {
            case SingleStep:
                SetHalted(mask, false);
                _stepping = true;
                _stepMask = mask;
                StepMask = mask;
                _stepCountdown = _options.StepReads;
                break;
            case Wbinvd:
                _busyAnswers = _options.WbinvdBusyAnswers;
                _busy = _busyAnswers > 0;
                break;
            case ResetHardware or ResetInit:
                // with DBREQ# held the CPU halts at its first instruction [H]
                ToResetVector();
                SetHalted(AllCores, false);
                if (DebugRequest)
                    StartHaltCountdown();
                break;
            case <= 4 or 6:
                SetHalted(mask, false);
                Resumed?.Invoke(this, code);
                if (DebugRequest && AnyRunning)
                    StartHaltCountdown();
                break;
        }

        // the ready answer to MISC carries the code [H]
        return (ulong)code;
    }

    // only rIP is modelled: CS and the rest of the reset state are no business of the HDT layer
    private void ToResetVector()
    {
        Resets++;
        foreach (var core in _cores)
            core.Gpr[FakeHdtCore.Rip] = FakeHdtCore.ResetRip;
    }

    // DBREQ# is one line for the package: it halts every core [H]
    private void StartHaltCountdown()
    {
        if (_options.HaltReads == 0)
        {
            SetHalted(AllCores, true);
        }
        else
        {
            _haltCountdown = _options.HaltReads;
            _haltMask = AllCores;
        }
    }

    private bool AnyRunning => _cores.Any(c => !c.IsHalted);

    private uint AllCores => _cores.Length >= 32 ? uint.MaxValue : (1u << _cores.Length) - 1;

    private void SetHalted(uint mask, bool halted)
    {
        foreach (var core in _cores)
        {
            if ((mask >> core.Number & 1) != 0)
                core.IsHalted = halted;
        }
    }

    // after a dword the address advances by 4 [H]; what other widths do is not known, the model leaves it
    private static void Advance(FakeHdtCore core, int bytes)
    {
        if (bytes == 4)
            core.Address += 4;
    }

    private static ulong Mask(int bytes) => bytes >= 8 ? ulong.MaxValue : (1UL << (8 * bytes)) - 1;

    private ulong? Violate(string problem)
    {
        Violations.Add(problem);

        return null;
    }
}
