using OpenHdt.Bits;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Queue;

/// <summary>
/// Shifts <see cref="Tdi"/> through IR or DR and ends in <see cref="EndState"/>. Bit 0 is shifted first, on both TDI and
/// TDO.
/// </summary>
public sealed class ScanCommand : JtagCommand
{
    private BitString? _tdo;

    internal ScanCommand(ScanRegister register, BitString tdi, bool readTdo, TapState endState)
    {
        Register = register;
        Tdi = tdi;
        ReadTdo = readTdo;
        EndState = endState;
        TdoBuffer = readTdo ? new BitStringBuilder(tdi.Length) : null;
    }

    public ScanRegister Register { get; }

    /// <summary>The bits to shift in; immutable, so the command keeps the caller's string as is.</summary>
    public BitString Tdi { get; }

    public int Bits => Tdi.Length;

    public bool ReadTdo { get; }

    public TapState EndState { get; }

    /// <summary>The captured TDO bits. Readable after execution and only when <see cref="ReadTdo"/> was requested.</summary>
    public BitString Tdo
    {
        get
        {
            RequireExecuted();
            if (_tdo is not { } tdo)
                throw new InvalidOperationException("TDO was not requested for this scan");

            return tdo;
        }
    }

    /// <summary>
    /// Executor side: where the adapter assembles captured TDO, possibly in several pieces. Null when
    /// <see cref="ReadTdo"/> is false.
    /// </summary>
    public BitStringBuilder? TdoBuffer { get; }

    private protected override void OnExecuted() => _tdo = TdoBuffer?.ToBitString();
}
