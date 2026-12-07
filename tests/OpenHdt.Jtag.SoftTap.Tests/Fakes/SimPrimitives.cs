using OpenHdt.Bits;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.SoftTap.Tests.Fakes;

/// <summary>Primitives that clock a <see cref="TapChainModel"/> at once, without any encoding in between.</summary>
internal sealed class SimPrimitives(TapChainModel chain) : ITapPrimitives
{
    public void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo = null)
    {
        for (int i = 0; i < clocks; i++)
        {
            bool bit = chain.Clock((tms >> i & 1) != 0, tdi);
            if (i == 0) tdo?.Set(0, bit);
        }
    }

    public void ShiftBits(BitString tdi, BitTarget? tdo = null)
    {
        for (int i = 0; i < tdi.Length; i++)
        {
            bool bit = chain.Clock(false, tdi[i]);
            tdo?.Set(i, bit);
        }
    }

    public void Idle(int clocks)
    {
        for (int i = 0; i < clocks; i++) chain.Clock(false, false);
    }
}
