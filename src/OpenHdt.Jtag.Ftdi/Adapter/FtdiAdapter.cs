using OpenHdt.Bits;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Lock;
using OpenHdt.Jtag.Ftdi.Mpsse;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Adapter;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.SoftTap.Tap;

namespace OpenHdt.Jtag.Ftdi.Adapter;

/// <summary>
/// FT232H in MPSSE mode as a JTAG adapter. Primitives are encoded into <see cref="MpsseBatch"/>es, one per USB transfer,
/// a new one whenever the next command would not fit the transfer budget; <see cref="FlushAsync"/> sends them.
/// </summary>
public sealed class FtdiAdapter : SoftTapAdapter
{
    // each TMS command carries at most 7 clocks (AN_108)
    private const int MaxTmsClocks = 7;

    private readonly FtdiAdapterOptions _options;
    private readonly IFtdiPort _port;
    private readonly IAdapterLock _lock;
    private readonly MpsseTransport _transport;
    private readonly HashSet<LineId> _lines;
    private readonly List<MpsseBatch> _batches = [];
    private GpioState _gpio = new();
    private GpioState _sentGpio = new();
    private bool _open;
    private bool _exitHooked;
    private int _clockHz;

    /// <param name="adapterLock">Who may use the adapter across processes; by default the one of the machine
    /// (<see cref="NamedMutexLock.AdapterName"/>). Tests pass their own.</param>
    public FtdiAdapter(FtdiAdapterOptions options, IFtdiPort? port = null, ITapController? tap = null,
        IAdapterLock? adapterLock = null)
        : base(tap)
    {
        ArgumentNullException.ThrowIfNull(options);
        Validate(options);
        _options = options;
        _port = port ?? new D2xxPort();
        _lock = adapterLock ?? new NamedMutexLock();
        _transport = new MpsseTransport(_port, options.Port.IoTimeout);
        _lines = [.. options.Lines.Keys];
    }

    public override bool IsOpen => _open;

    public override IReadOnlySet<LineId> Lines => _lines;

    public override int ClockHz => _clockHz;

    public override ValueTask OpenAsync(CancellationToken ct = default)
    {
        if (_open) return ValueTask.CompletedTask;

        // another OpenHDT process may hold the adapter: wait for it before FT_Open would fail with status 3
        _lock.Acquire(_options.LockTimeout, ct);
        try
        {
            _port.Open(_options.Device);
            if (_options.AdoptOrphanedSession && _port.IsMpsseActive())
                SettleOrphanedSession();

            _port.Configure(_options.Port);
            _transport.Synchronize();
            TakeOverPins();
        }
        catch
        {
            _port.Close();
            _lock.Release();
            throw;
        }
        _open = true;
        Tap.Forget();
        HookProcessExit();
        
        return ValueTask.CompletedTask;
    }

    public override ValueTask CloseAsync(CancellationToken ct = default)
    {
        Close();
        return ValueTask.CompletedTask;
    }

    public override ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default)
    {
        if (!_open) 
            throw new JtagAdapterException(JtagAdapterError.NotOpen, "the adapter is not open");

        ushort divisor = MpsseClock.Divisor(hz);
        var batch = new MpsseBatch();
        batch.SetDivisor(divisor);
        _transport.Exchange(batch);
        _clockHz = MpsseClock.Frequency(divisor);

        return ValueTask.FromResult(_clockHz);
    }

    protected override ValueTask FlushAsync(CancellationToken ct)
    {
        try
        {
            foreach (var batch in _batches) 
            {
                _transport.Exchange(batch);
            }
        }
        catch
        {
            // part of the work may have reached the chip; the recorded pin levels are the best guess of what it has now
            _sentGpio = _gpio.Clone();
            throw;
        }
        _batches.Clear();
        _sentGpio = _gpio.Clone();
        return ValueTask.CompletedTask;
    }

    protected override void DiscardPending()
    {
        _batches.Clear();
        _gpio = _sentGpio.Clone();
    }

    protected override void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo)
    {
        for (int done = 0; done < clocks;)
        {
            int n = Math.Min(MaxTmsClocks, clocks - done);
            byte data = (byte)((tms >> done & ((1u << n) - 1)) | (tdi ? 0x80u : 0u));
            // only the first block can carry the TDO bit the caller asked for (ITapPrimitives.ClockTms)
            BitTarget? target = done == 0 ? tdo : null;
            Batch(3, target is null ? 0 : 1).ClockTms(data, n, target);
            done += n;
        }
        // TMS stays at the last level clocked; GPIO writes must keep it, or a SET would clock the TAP out of its state
        _gpio.Tms = (tms >> (clocks - 1) & 1) != 0;
    }

    protected override void ShiftBits(BitString tdi, BitTarget? tdo)
    {
        // MPSSE clocks whole bytes and a tail of bits, so the string goes out as its bytes
        var bytes = tdi.AsBytes();
        int whole = tdi.Length >> 3;
        for (int at = 0; at < whole;)
        {
            int n = Math.Min(whole - at, MaxChunk(tdo is not null));
            Batch(3 + n, tdo is null ? 0 : n).ShiftBytes(bytes.Slice(at, n), tdo?.Skip(at * 8));
            at += n;
        }

        int rest = tdi.Length & 7;
        if (rest > 0)
            Batch(3, tdo is null ? 0 : 1).ShiftBits(bytes[whole], rest, tdo?.Skip(whole * 8));
    }

    protected override void Idle(int clocks)
    {
        // 3 bytes per 0x8F command of up to 65536 × 8 clocks, plus 2 for the 0x8E rest
        int commands = (clocks >> 3) / MpsseBatch.MaxIdleBytes + 1;
        Batch(3 * commands + 2, 0).Idle(clocks);
    }

    protected override void SetLine(LineId line, bool asserted)
    {
        var pin = _options.Lines[line];
        _gpio.SetLevel(pin.Pin, pin.PinLevel(asserted));
        Batch(6, 0).SetGpio(_gpio);
    }

    protected override void ReadLine(ReadLineCommand target) =>
        Batch(1, 1).ReadPin(_options.Lines[target.Line], target);

    // the batch the next command goes into: a new one when it would not fit the transfer budget
    private MpsseBatch Batch(int commandBytes, int answerBytes)
    {
        var current = _batches.Count > 0 ? _batches[^1] : null;
        if (current is null || !current.IsEmpty && (
                current.CommandBytes + commandBytes + 1 > _options.CommandBytesPerTransfer ||   // + Send Immediate
                current.AnswerBytes + answerBytes > _options.AnswerBytesPerTransfer))
        {
            current = new MpsseBatch();
            _batches.Add(current);
        }
        return current;
    }

    // the largest data chunk that fits an empty transfer
    private int MaxChunk(bool read)
    {
        int limit = Math.Min(MpsseBatch.MaxShiftBytes, _options.CommandBytesPerTransfer - 4);
        return read ? Math.Min(limit, _options.AnswerBytesPerTransfer) : limit;
    }

    private IEnumerable<PinAssignment> Outputs() =>
        _options.Lines.Where(l => l.Key.Direction == LineDirection.Output).Select(l => l.Value);

    private void SettleOrphanedSession()
    {
        // the killed session is still alive: release the lines, translators off, before the chip reset lets them float
        var rest = GpioState.Rest(Outputs().Concat(_options.OutputEnable is { } oe ? [oe] : []));
        var batch = new MpsseBatch();
        batch.SetGpio(rest);
        _port.Write(batch.Commands);
    }

    private void TakeOverPins()
    {
        var batch = new MpsseBatch();
        batch.ConfigureEngine();

        // levels first, then the pins become outputs, the translators come on last: nothing is asserted
        var gpio = new GpioState { Tms = true };
        foreach (var output in Outputs()) 
            gpio.SetLevel(output.Pin, output.PinLevel(asserted: false));

        if (_options.OutputEnable is { } oe) 
            gpio.SetLevel(oe.Pin, oe.PinLevel(asserted: false));
        
        batch.SetGpio(gpio);
        foreach (var output in Outputs()) 
            gpio.SetDirection(output.Pin, output: true);
        
        if (_options.OutputEnable is { } oe2) 
            gpio.SetDirection(oe2.Pin, output: true);

        batch.SetGpio(gpio);
        if (_options.OutputEnable is { } oe3)
        {
            gpio.SetLevel(oe3.Pin, oe3.PinLevel(asserted: true));
            batch.SetGpio(gpio);
        }

        ushort divisor = MpsseClock.Divisor(_options.TckHz);
        batch.SetDivisor(divisor);
        _transport.Exchange(batch);

        _gpio = gpio;
        _sentGpio = gpio.Clone();
        _clockHz = MpsseClock.Frequency(divisor);
    }

    private void Close()
    {
        UnhookProcessExit();
        if (!_open)
        {
            _port.Close();
            _lock.Release();
            return;
        }
        _open = false;
        try
        {
            DiscardPending();
            var batch = new MpsseBatch();
            // outputs in the order their owners declared (DBREQ# first), each its own write, then the translators off
            foreach (var line in _options.Lines.Keys.Where(l => l.Direction == LineDirection.Output).OrderBy(l => l.ReleaseOrder))
            {
                var pin = _options.Lines[line];
                _gpio.SetLevel(pin.Pin, pin.PinLevel(asserted: false));
                batch.SetGpio(_gpio);
            }

            if (_options.OutputEnable is { } oe)
            {
                _gpio.SetLevel(oe.Pin, oe.PinLevel(asserted: false));
                batch.SetGpio(_gpio);
            }
            _transport.Exchange(batch);
        }
        catch (JtagAdapterException)
        {
            // the device is going away anyway; closing it is all that is left to do
        }
        finally
        {
            // the next process may open the device only once this one has closed it
            _port.Close();
            _lock.Release();
        }
    }

    private void HookProcessExit()
    {
        if (_exitHooked) return;
        // the target must never be left with an asserted or floating line: abrupt exits run the same shutdown as Close
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        _exitHooked = true;
    }

    private void UnhookProcessExit()
    {
        if (!_exitHooked) return;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        _exitHooked = false;
    }

    private void OnProcessExit(object? sender, EventArgs e) => Close();

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) => Close();

    private static void Validate(FtdiAdapterOptions options)
    {
        var pins = options.Lines.Values.Select(p => p.Pin).ToList();
        if (options.OutputEnable is { } oe) 
            pins.Add(oe.Pin);

        if (pins.Any(p => p <= FtdiPin.AdBus3))
            throw new ArgumentException("ADBUS0..3 belong to the JTAG engine and cannot carry a line", nameof(options));
        
        if (pins.Distinct().Count() != pins.Count)
            throw new ArgumentException("two lines share a pin", nameof(options));
        
        if (options.AnswerBytesPerTransfer < 1 || options.CommandBytesPerTransfer < 16)
            throw new ArgumentException("the transfer budget is too small", nameof(options));
    }
}
