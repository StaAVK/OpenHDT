using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Device;

namespace OpenHdt.Jtag.Ftdi.Mpsse;

/// <summary>Sends one <see cref="MpsseBatch"/> per USB transfer and hands the answers back to it.</summary>
public sealed class MpsseTransport(IFtdiPort port, TimeSpan ioTimeout)
{
    // stale bytes still in the chip (the GPIO answer of IsMpsseActive, say) come before the echo; this many are tolerated
    private const int SyncGuardBytes = 64;

    /// <summary>
    /// Writes the commands, adds Send Immediate when answers are expected (otherwise the chip would wait for its latency
    /// timer), reads every answer byte and decodes it. On a failed or short exchange the chip buffers are purged, so that
    /// the next transfer starts clean.
    /// </summary>
    public void Exchange(MpsseBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.IsEmpty) return;

        int answers = batch.AnswerBytes;
        byte[] tx = new byte[batch.CommandBytes + (answers > 0 ? 1 : 0)];
        batch.Commands.CopyTo(tx);
        if (answers > 0) tx[^1] = MpsseOpcode.SendImmediate;

        try
        {
            port.Write(tx);
        }
        catch (JtagAdapterException)
        {
            port.Purge();
            throw;
        }
        if (answers == 0) return;

        byte[] rx = new byte[answers];
        int got = port.Read(rx, ioTimeout);
        if (got != answers)
        {
            port.Purge();
            throw new JtagAdapterException(JtagAdapterError.IoTimeout, $"expected {answers} answer bytes from the FT232H, got {got}");
        }
        batch.Decode(rx);
    }

    /// <summary>
    /// Proves the MPSSE engine listens: an invalid opcode is answered with 0xFA and the opcode. Bytes before the echo are
    /// stale answers and are skipped.
    /// </summary>
    public void Synchronize()
    {
        port.Write([MpsseOpcode.BadCommand]);
        Span<byte> one = stackalloc byte[1];
        byte previous = 0;
        for (int i = 0; i < SyncGuardBytes; i++)
        {
            if (port.Read(one, ioTimeout) != 1) break;
            if (previous == MpsseOpcode.BadCommandAnswer && one[0] == MpsseOpcode.BadCommand) return;
            previous = one[0];
        }
        throw new JtagAdapterException(JtagAdapterError.OpenFailed, "the FT232H did not answer the MPSSE synchronisation opcode");
    }
}
