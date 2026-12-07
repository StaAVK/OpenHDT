using System.Diagnostics;
using OpenHdt.Bits;
using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Context;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Run;

/// <summary>
/// Waits until one core is back in HDT after a step: its own answer to a read of rFLAGS, not DBRDY. DBRDY is the
/// package's, high while any core is in HDT (BH_E4/E9, 2026-11-28) [H]: with the other core halted it is high at once,
/// and a read of the stepping core still running answered "not ready" (status 0x40A, IDA in the BIOS setup,
/// 2026-11-28) [H]. On a CPU of one core DBRDY is the core's, and the first read is ready.
/// </summary>
internal sealed class CoreReturn(IHdtCpu package, IRegisterService registers, TimeSpan timeout)
{
    /// <summary>
    /// rFLAGS of the core once it answers; <c>null</c> when it did not within the step timeout, and then the package is
    /// halted by DBREQ#: every core stands, and the session agrees with the CPU again.
    /// </summary>
    public async ValueTask<BitString?> WaitAsync(int core, CancellationToken ct)
    {
        var mask = CoreSelection.Single(core);
        var clock = Stopwatch.StartNew();
        while (true)
        {
            // with DBRDY low no core is in HDT, and the link sends no command
            if (await package.IsHaltedAsync(ct))
            {
                try
                {
                    return await registers.ReadGprAsync(ContextNames.Flags, mask, ct);
                }
                catch (HdtException e) when (e.Error == HdtError.NotReady)
                {
                    // the core still runs: the read is the same every time, so a late answer to an earlier one is the
                    // same value
                }
            }

            if (clock.Elapsed > timeout)
            {
                // the TAP reset and DBREQ# brought the session back after such a read on the board (2026-11-28) [H]
                await package.HaltAsync(ct);

                return null;
            }
        }
    }
}
