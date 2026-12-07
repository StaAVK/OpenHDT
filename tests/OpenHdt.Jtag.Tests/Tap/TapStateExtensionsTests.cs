using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Tests.Tap;

public sealed class TapStateExtensionsTests
{
    [Fact]
    public void ExactlyTheSixStableStatesOfTheStandardAreStable()
    {
        var stable = Enum.GetValues<TapState>().Where(s => s.IsStable()).ToHashSet();

        Assert.Equal(
            new HashSet<TapState>
            {
                TapState.TestLogicReset, TapState.RunTestIdle,
                TapState.ShiftDr, TapState.PauseDr,
                TapState.ShiftIr, TapState.PauseIr,
            },
            stable);
    }
}
