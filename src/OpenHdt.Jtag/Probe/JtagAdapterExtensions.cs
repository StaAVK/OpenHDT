using OpenHdt.Bits;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Probe;

/// <summary>
/// One-off operations: each builds a queue of one command and executes it. Adapters do not implement these.
/// For several commands in a row build a <see cref="JtagQueue"/> instead: one queue is one batch, these are one each.
/// </summary>
public static class JtagAdapterExtensions
{
    /// <summary>One IR scan; returns the captured bits.</summary>
    public static async ValueTask<BitString> ShiftIrAsync(this IJtagAdapter adapter, BitString tdi,
        TapState end = TapState.RunTestIdle, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        var scan = queue.ScanIr(tdi, readTdo: true, end);
        await adapter.ExecuteAsync(queue, ct);

        return scan.Tdo;
    }

    /// <summary>One DR scan; returns the captured bits.</summary>
    public static async ValueTask<BitString> ShiftDrAsync(this IJtagAdapter adapter, BitString tdi,
        TapState end = TapState.RunTestIdle, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        var scan = queue.ScanDr(tdi, readTdo: true, end);
        await adapter.ExecuteAsync(queue, ct);

        return scan.Tdo;
    }

    /// <summary>
    /// Loads the IDCODE instruction and reads 32 bits of DR, in one queue; ends in Run-Test/Idle. The instruction is loaded
    /// explicitly rather than trusted to be the one after reset: whether K7 selects IDCODE by itself is not known.
    /// </summary>
    /// <param name="irBits">The IR length of the TAP, 1 to 32 bits.</param>
    /// <param name="instruction">The IDCODE instruction; must fit <paramref name="irBits"/>.</param>
    public static async ValueTask<uint> ReadIdcodeAsync(this IJtagAdapter adapter, int irBits, uint instruction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentOutOfRangeException.ThrowIfLessThan(irBits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(irBits, 32);
        if (irBits < 32 && instruction >> irBits != 0)
            throw new ArgumentOutOfRangeException(nameof(instruction), $"0x{instruction:X} does not fit {irBits} bits of IR");

        var queue = new JtagQueue();
        queue.ScanIr(BitString.FromUInt128(instruction, irBits));
        var idcode = queue.ScanDr(BitString.AllZeros(32), readTdo: true);
        await adapter.ExecuteAsync(queue, ct);

        return idcode.Tdo.ToUInt32();
    }

    /// <summary>
    /// Resets the TAP and reads 32 bits of DR, in one queue; ends in Run-Test/Idle. After a reset IEEE 1149.1 selects
    /// IDCODE (BYPASS on a TAP without one), so neither the IR length nor the instruction need be known: K7 and K8 do
    /// select IDCODE (2026-11-21) [H].
    /// </summary>
    public static async ValueTask<uint> ReadIdcodeAfterTapResetAsync(this IJtagAdapter adapter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        var queue = new JtagQueue();
        queue.ResetTap();
        var idcode = queue.ScanDr(BitString.AllZeros(32), readTdo: true);
        await adapter.ExecuteAsync(queue, ct);

        return idcode.Tdo.ToUInt32();
    }

    /// <summary>
    /// Measures the IR length in one IR scan: <paramref name="maxBits"/> ones, one zero, <paramref name="maxBits"/> ones.
    /// The zero comes out the IR length after it went in. The last bits shifted are ones, so Update-IR latches all ones
    /// (BYPASS) whatever the length; no other value reaches Update-IR. Ends in Run-Test/Idle.
    /// </summary>
    /// <param name="maxBits">The longest IR expected, 2 to 32 bits.</param>
    /// <exception cref="InvalidOperationException">
    /// The zero did not come out, or the capture is not ...01 as IEEE 1149.1 requires: TDO is stuck, or the line has no
    /// TAP or more than one.
    /// </exception>
    public static async ValueTask<IrMeasurement> MeasureIrLengthAsync(this IJtagAdapter adapter, int maxBits = 32,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBits, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBits, 32);

        var tdi = BitString.Concat(BitString.AllOnes(maxBits), BitString.AllZeros(1), BitString.AllOnes(maxBits));
        var tdo = await adapter.ShiftIrAsync(tdi, ct: ct);

        int bits = FirstFrom(tdo, maxBits, value: false) - maxBits;
        if (bits < 0)
            throw new InvalidOperationException($"the zero did not come out of IR in {tdi.Length} clocks: IR is longer than {maxBits} bits or TDO is stuck at 1 (TDO {tdo})");

        uint captured = bits == 0 ? 0 : tdo.Slice(0, bits).ToUInt32();
        if (bits < 2 || (captured & 0b11) != 0b01)
            throw new InvalidOperationException($"IR of {bits} bits captured 0x{captured:X}, not ...01: TDO is stuck at 0, or not one TAP (TDO {tdo})");

        return new IrMeasurement(bits, captured);
    }

    /// <summary>
    /// Measures the length of the data register <paramref name="instruction"/> selects, in one queue: the IR scan, one DR
    /// scan of <paramref name="maxBits"/> zeros, a one, <paramref name="maxBits"/> zeros, then all ones (BYPASS) into IR.
    /// The register holds zeros again at Update-DR. Ends in Run-Test/Idle. Which instruction is safe to load is the
    /// caller's to know.
    /// </summary>
    /// <param name="irBits">The IR length of the TAP, 1 to 32 bits.</param>
    /// <param name="instruction">The instruction; must fit <paramref name="irBits"/>.</param>
    /// <param name="maxBits">The longest register expected, 1 to 1024 bits.</param>
    /// <exception cref="InvalidOperationException">The one did not come out: the register is longer or TDO is stuck at 0.</exception>
    public static async ValueTask<int> MeasureDrLengthAsync(this IJtagAdapter adapter, int irBits, uint instruction,
        int maxBits = 128, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentOutOfRangeException.ThrowIfLessThan(irBits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(irBits, 32);
        if (irBits < 32 && instruction >> irBits != 0)
            throw new ArgumentOutOfRangeException(nameof(instruction), $"0x{instruction:X} does not fit {irBits} bits of IR");

        ArgumentOutOfRangeException.ThrowIfLessThan(maxBits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBits, 1024);

        var tdi = BitString.Concat(BitString.AllZeros(maxBits), BitString.AllOnes(1), BitString.AllZeros(maxBits));
        var queue = new JtagQueue();
        queue.ScanIr(BitString.FromUInt128(instruction, irBits));
        var scan = queue.ScanDr(tdi, readTdo: true);
        queue.ScanIr(BitString.AllOnes(irBits));
        await adapter.ExecuteAsync(queue, ct);

        int bits = FirstFrom(scan.Tdo, maxBits, value: true) - maxBits;
        if (bits < 1)
            throw new InvalidOperationException($"the one did not come out of DR 0x{instruction:X} in {tdi.Length} clocks: the register is longer than {maxBits} bits or TDO is stuck at 0");

        return bits;
    }

    public static ValueTask ResetTapAsync(this IJtagAdapter adapter, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        queue.ResetTap();
        return adapter.ExecuteAsync(queue, ct);
    }

    public static ValueTask MoveToAsync(this IJtagAdapter adapter, TapState state, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        queue.MoveTo(state);
        return adapter.ExecuteAsync(queue, ct);
    }

    public static ValueTask SetLineAsync(this IJtagAdapter adapter, LineId line, bool asserted, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        queue.SetLine(line, asserted);
        return adapter.ExecuteAsync(queue, ct);
    }

    /// <summary>Reads a line; true = asserted.</summary>
    public static async ValueTask<bool> ReadLineAsync(this IJtagAdapter adapter, LineId line, CancellationToken ct = default)
    {
        var queue = new JtagQueue();
        var read = queue.ReadLine(line);
        await adapter.ExecuteAsync(queue, ct);
        return read.Level;
    }

    // the index of the first bit equal to value at or after start; -1 when there is none
    private static int FirstFrom(BitString bits, int start, bool value)
    {
        for (int i = start; i < bits.Length; i++)
        {
            if (bits[i] == value)
                return i;
        }

        return -1;
    }
}
