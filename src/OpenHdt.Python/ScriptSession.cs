using OpenHdt.Bits;
using OpenHdt.Adapters.Settings;
using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;
using OpenHdt.Hdt.Frames;
using OpenHdt.Python.Breakpoints;
using OpenHdt.Python.CacheArrays;
using OpenHdt.Python.Run;
using OpenHdt.Python.Values;
using OpenHdt.Session;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Mode;
using OpenHdt.Session.Pci;
using OpenHdt.Session.Run;

namespace OpenHdt.Python;

/// <summary>
/// The session for Python scripts: synchronous, with types pythonnet passes as they are. No
/// <c>ValueTask</c>, <c>CancellationToken</c>, <c>ReadOnlyMemory</c>, <c>BitString</c> or <c>IReadOnlyList</c> leaves
/// it; values wider than 64 bits are hex strings. Exceptions of the session go through as they are. The session is
/// opened, and the adapter taken, by the first call; <see cref="Dispose"/> lets the adapter go. <c>core</c> is a core
/// number, null being core 0 (every core for a breakpoint).
/// </summary>
/// <remarks>Single-threaded, as the session: a script calls it from one thread.</remarks>
public sealed class ScriptSession : IDisposable
{
    private readonly HdtSessionOptions _options;
    private IHdtSession? _session;

    internal ScriptSession(HdtSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    public uint Idcode => Session.Idcode;

    public string GenerationName => Session.GenerationName;

    /// <summary>The name of the CPU in the register database.</summary>
    public string? CpuName => _options.Database.FindCpu(Session.Idcode)?.Name;

    /// <summary>False before the first call and after <see cref="Release"/>.</summary>
    public bool IsHeld => _session?.IsHeld ?? false;

    private IHdtSession Session => _session ??= HdtSession.OpenAsync(_options).AsTask().GetAwaiter().GetResult();

    /// <summary>
    /// <see cref="Open(string)"/> with the database at <see cref="RegisterRepository.DefaultPath"/>: OPENHDT_DB, otherwise
    /// the one the build puts next to the assemblies.
    /// </summary>
    public static ScriptSession Open() => Open(RegisterRepository.DefaultPath);

    /// <summary>
    /// The adapter of the settings file and the register database read from <paramref name="databasePath"/>; the session
    /// is not opened yet. A missing or broken settings file fails here, before the database is read.
    /// </summary>
    public static ScriptSession Open(string databasePath)
    {
        var adapter = AdapterSettings.LoadAdapter();
        var database = RegisterRepository.Open(databasePath);

        return new ScriptSession(new HdtSessionOptions { Adapter = adapter, Database = database });
    }

    public void Acquire() => Wait(Session.AcquireAsync());

    /// <summary>Lets the adapter go for another process; the next call takes it again.</summary>
    public void Release()
    {
        if (_session is not null)
            Wait(_session.ReleaseAsync());
    }

    public void Dispose()
    {
        if (_session is not null)
            Wait(_session.DisposeAsync());

        _session = null;
    }

    // ---- run, mode, SMM

    /// <summary><c>running</c>, <c>halted</c> or <c>left_hdt</c>.</summary>
    public string State() => Words.State(Wait(Session.Run.ReadStateAsync()));

    /// <summary>The cores of the CPU: 1 on K7; on K8 by the northbridge of the halted CPU.</summary>
    public int CoreCount() => Wait(Session.ReadCoreCountAsync());

    /// <summary>Halts every core; where core 0 is, or the core a breakpoint stopped, with it.</summary>
    public ScriptStop Halt()
    {
        var found = Wait(Session.Run.HaltAsync());
        var stop = found == RunState.Halted ? Session.Run.LastStop : null;
        var at = stop?.Core is not null ? stop.At : Wait(CodeAddress.ReadAsync(Session.Registers));
        var hit = stop?.Hit;

        return new ScriptStop(Address(at), found != RunState.Halted, found == RunState.LeftHdt, hit?.Slot, Kind(hit), stop?.Core);
    }

    public void Resume() => Wait(Session.Run.ResumeAsync());

    public void Step(int count = 1, int? core = null) => Wait(Session.Run.StepAsync(count, Cores(core)));

    /// <summary>Null when the CPU still runs after <paramref name="timeoutMs"/>.</summary>
    public ScriptStop? WaitStopped(int timeoutMs) => Stop(Wait(Session.Run.WaitStoppedAsync(TimeSpan.FromMilliseconds(timeoutMs))));

    /// <summary><c>hardware</c> or <c>init</c>: not a real reset; MSRs stay on K7, start over on K8 [H].</summary>
    public void ResetCpu(string kind = "hardware") => Wait(Session.Run.ResetCpuAsync(Words.Reset(kind)));

    /// <summary>SYS_RST# with DBREQ# held: the whole board.</summary>
    public void ResetBoard() => Wait(Session.Run.ResetBoardAsync());

    public CpuMode Mode(int? core = null) => Wait(Session.Mode.ReadAsync(Cores(core)));

    /// <summary>SMI to one core, or to every core with <paramref name="allCores"/>.</summary>
    public void EnterSmm(int? core = null, bool allCores = false) => Wait(Session.Smm.EnterAsync(SmmCores(core, allCores)));

    /// <summary>RSM to one core, or to every core with <paramref name="allCores"/>, one by one; the other cores are let go
    /// as by a resume.</summary>
    public void LeaveSmm(int? core = null, bool allCores = false) => Wait(Session.Smm.LeaveAsync(SmmCores(core, allCores)));

    // ---- registers by the names of the database; a value written may be narrower than the register

    /// <summary>The value as hex, as many digits as the register has bits.</summary>
    public string ReadGprByName(string name, int? core = null) => HexBits.Format(Wait(Session.Registers.ReadGprAsync(name, Cores(core))));

    public void WriteGprByName(string name, string hexValue, int? core = null) =>
        Wait(Session.Registers.WriteGprAsync(name, HexBits.Shortest(HexBits.Parse(hexValue)), Cores(core)));

    public string ReadSrbByName(string name, int? core = null) => HexBits.Format(Wait(Session.Registers.ReadSrbAsync(name, Cores(core))));

    /// <summary><paramref name="allCopies"/> writes every copy of the SRB the database has, then its MISC.</summary>
    public void WriteSrbByName(string name, string hexValue, bool allCopies = false, int? core = null) =>
        Wait(Session.Registers.WriteSrbAsync(name, HexBits.Shortest(HexBits.Parse(hexValue)), allCopies, Cores(core)));

    public string ReadMsrByName(string name, int? core = null) => HexBits.Format(Wait(Session.Registers.ReadMsrAsync(name, Cores(core))));

    public void WriteMsrByName(string name, string hexValue, int? core = null) =>
        Wait(Session.Registers.WriteMsrAsync(name, HexBits.Shortest(HexBits.Parse(hexValue)), Cores(core)));

    // ---- memory

    // dest and cache: neither goes by the memory map, both make a PHYS_TYPE of the caller's
    public byte[] ReadLinear(ulong address, int length, string? dest = null, string? cache = null, int? core = null) =>
        Words.PhysType(dest, cache) is { } physType
            ? Wait(Session.Memory.ReadLinearAsync(physType, address, length, Cores(core)))
            : Wait(Session.Memory.ReadLinearAsync(address, length, Cores(core)));

    public void WriteLinear(ulong address, byte[] data, string? dest = null, string? cache = null, int? core = null)
    {
        if (Words.PhysType(dest, cache) is { } physType)
            Wait(Session.Memory.WriteLinearAsync(physType, address, data, Cores(core)));
        else
            Wait(Session.Memory.WriteLinearAsync(address, data, Cores(core)));
    }

    public byte[] ReadPhysical(ulong address, int length, string? dest = null, string? cache = null, int? core = null) =>
        Words.PhysType(dest, cache) is { } physType
            ? Wait(Session.Memory.ReadPhysicalAsync(physType, address, length, Cores(core)))
            : Wait(Session.Memory.ReadPhysicalAsync(address, length, Cores(core)));

    public void WritePhysical(ulong address, byte[] data, string? dest = null, string? cache = null, int? core = null)
    {
        if (Words.PhysType(dest, cache) is { } physType)
            Wait(Session.Memory.WritePhysicalAsync(physType, address, data, Cores(core)));
        else
            Wait(Session.Memory.WritePhysicalAsync(address, data, Cores(core)));
    }

    public PageTranslation Translate(ulong address, int? core = null) => Wait(Session.Memory.TranslateAsync(address, Cores(core)));

    public void FlushCaches(int? core = null) => Wait(Session.Memory.FlushCachesAsync(Cores(core)));

    public void FlushTlb(int? core = null) => Wait(Session.Memory.FlushTlbAsync(Cores(core)));

    // ---- breakpoints

    /// <summary><c>execute</c>, <c>write</c>, <c>access</c> or <c>io</c>; length 1, 2 or 4.</summary>
    public ScriptBreakpoint SetBreakpoint(string kind, ulong address, int length = 1, int? core = null) =>
        Breakpoint(Wait(Session.Breakpoints.SetAsync(Words.Breakpoint(kind), address, length, cores: Cores(core))));

    /// <summary>Stops only when <c>value &amp; mask</c> equals <paramref name="value"/>, or differs with <paramref name="notEqual"/>.</summary>
    public ScriptBreakpoint SetConditionalBreakpoint(string kind, ulong address, int length, uint value, uint mask = uint.MaxValue,
        bool notEqual = false, int? core = null) =>
        Breakpoint(Wait(Session.Breakpoints.SetAsync(Words.Breakpoint(kind), address, length, new ValueCondition(value, mask, notEqual), Cores(core))));

    public bool ClearBreakpoint(string kind, ulong address) => Wait(Session.Breakpoints.ClearAsync(Words.Breakpoint(kind), address));

    public void ClearAllBreakpoints() => Wait(Session.Breakpoints.ClearAllAsync());

    public ScriptBreakpoint[] Breakpoints() => [.. Session.Breakpoints.List.Select(Breakpoint)];

    // ---- PCI

    public byte[] PciRead(int bus, int device, int function, int start = 0, int length = 256) =>
        Wait(Session.Pci.ReadAsync(new PciAddress(bus, device, function), start, length));

    public void PciWrite(int bus, int device, int function, int start, byte[] data) =>
        Wait(Session.Pci.WriteAsync(new PciAddress(bus, device, function), start, data));

    // ---- cache arrays

    public ScriptCacheArray[] CacheArrays() =>
        [.. Session.CacheArrays.List().Select(a => new ScriptCacheArray(a.Name, a.ArrayId, a.Ways, a.Indexes, a.Banks, a.DataBits,
            a.CanKeepCheckBits, [.. a.DataFields.Select(Field)]))];

    /// <summary>The element as hex, as many digits as the array has data bits.</summary>
    public string CacheRead(string array, int way, int index, int bank = 0, int? core = null) =>
        HexBits.Format(Wait(Session.CacheArrays.ReadAsync(array, new CacheElement(way, index, bank), Cores(core))));

    /// <summary>
    /// The value is padded with zeros to the width of the element; the CPU computes parity and ECC unless kept:
    /// <paramref name="keepCheckBits"/> sets SP and SE, whichever the array has.
    /// </summary>
    public void CacheWrite(string array, int way, int index, int bank, string hexValue, bool keepCheckBits = false, int? core = null)
    {
        var description = Session.CacheArrays.Find(array);
        var value = HexBits.Fit(HexBits.Parse(hexValue), description.DataBits);
        Wait(Session.CacheArrays.WriteAsync(description.Name, new CacheElement(way, index, bank), value, keepCheckBits, Cores(core)));
    }

    // ---- by number (the Raw service)

    public ulong ReadGprByNumber(uint number, int? core = null) => Wait(Session.Raw.ReadGprAsync(number, Cores(core)));

    public void WriteGprByNumber(uint number, ulong value, int? core = null) => Wait(Session.Raw.WriteGprAsync(number, value, Cores(core)));

    public ulong ReadSrbByNumber(uint number, int? core = null) => Wait(Session.Raw.ReadSrbAsync(number, Cores(core)));

    public void WriteSrbByNumber(uint number, ulong value, int? core = null) => Wait(Session.Raw.WriteSrbAsync(number, value, Cores(core)));

    public ulong ReadMsrByNumber(uint number, int? core = null) => Wait(Session.Raw.ReadMsrAsync(number, Cores(core)));

    public void WriteMsrByNumber(uint number, ulong value, int? core = null) => Wait(Session.Raw.WriteMsrAsync(number, value, Cores(core)));

    public uint ReadIo(ushort port, int size = 1, int? core = null) => Wait(Session.Raw.ReadIoAsync(port, size, Cores(core)));

    public void WriteIo(ushort port, int size, uint value, int? core = null) => Wait(Session.Raw.WriteIoAsync(port, size, value, Cores(core)));

    // ---- conversions

    // no synchronization context under pythonnet: blocking on the session's tasks does not deadlock
    private static T Wait<T>(ValueTask<T> task) => task.AsTask().GetAwaiter().GetResult();

    private static void Wait(ValueTask task) => task.AsTask().GetAwaiter().GetResult();

    private static ScriptAddress Address(CodeAddress at) => new(at.Cs, at.Ip);

    private static CoreSelection? Cores(int? core) => core is { } n ? CoreSelection.Single(n) : null;

    private static CoreSelection? SmmCores(int? core, bool all)
    {
        if (all && core is not null)
            throw new ArgumentException("a core or every core, not both", nameof(core));

        return all ? CoreSelection.All : Cores(core);
    }

    private static ScriptStop? Stop(StopResult? stop) =>
        stop is null ? null : new ScriptStop(Address(stop.At), false, false, stop.Hit?.Slot, Kind(stop.Hit), stop.Core);

    private static string? Kind(Breakpoint? hit) => hit is null ? null : Words.Of(hit.Kind);

    private static ScriptField Field(FieldEntry field) => new(field.Name, field.Lo, field.Hi, field.Access.ToString(), field.Description);

    private static ScriptBreakpoint Breakpoint(Breakpoint point) => new(point.Slot, Words.Of(point.Kind), point.Address, point.Length,
        point.Condition is not null, point.Condition?.Value ?? 0, point.Condition?.Mask ?? 0, point.Condition?.NotEqual ?? false, point.Reported,
        point.Skipped, point.Cores.IsSingle ? point.Cores.Core : null);
}
