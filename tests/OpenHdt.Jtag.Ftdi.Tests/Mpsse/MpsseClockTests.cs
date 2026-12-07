using OpenHdt.Jtag.Ftdi.Mpsse;

namespace OpenHdt.Jtag.Ftdi.Tests.Mpsse;

public sealed class MpsseClockTests
{
    [Theory]
    [InlineData(30_000_000, 0, 30_000_000)]
    [InlineData(40_000_000, 0, 30_000_000)]
    [InlineData(15_000_000, 1, 15_000_000)]
    [InlineData(12_000_000, 2, 10_000_000)]     // rounded down to the next step, never above the request
    [InlineData(10_000_000, 2, 10_000_000)]
    [InlineData(1_000_000, 29, 1_000_000)]
    [InlineData(458, 65502, 457)]
    public void TckNeverExceedsTheRequest(int requested, int divisor, int actual)
    {
        Assert.Equal(divisor, MpsseClock.Divisor(requested));
        Assert.Equal(actual, MpsseClock.Frequency((ushort)divisor));
        Assert.True(actual <= requested);
    }

    [Fact]
    public void TckBelowTheSlowestPossibleIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MpsseClock.Divisor(MpsseClock.MinHz - 1));
    }
}
