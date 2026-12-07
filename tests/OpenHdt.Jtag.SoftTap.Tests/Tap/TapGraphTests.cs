using OpenHdt.Jtag.SoftTap.Tap;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.SoftTap.Tests.Tap;

public sealed class TapGraphTests
{
    public static TheoryData<TapState, TapState> AllPairs()
    {
        var data = new TheoryData<TapState, TapState>();
        foreach (var from in Enum.GetValues<TapState>())
            foreach (var to in Enum.GetValues<TapState>())
                data.Add(from, to);
        return data;
    }

    [Fact]
    public void TransitionsAgreeWithTheIndependentModel()
    {
        foreach (var state in Enum.GetValues<TapState>())
        {
            Assert.Equal(TapChainModel.NextState(state, false), TapGraph.Next(state, false));
            Assert.Equal(TapChainModel.NextState(state, true), TapGraph.Next(state, true));
        }
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void ShortestPathLeadsToTheTarget(TapState from, TapState to)
    {
        var path = TapGraph.ShortestPath(from, to);

        var state = from;
        for (int i = 0; i < path.Length; i++) state = TapChainModel.NextState(state, (path.Bits >> i & 1) != 0);

        Assert.Equal(to, state);
        if (from == to) Assert.Equal(0, path.Length);
    }

    [Theory]
    [InlineData(TapState.TestLogicReset, TapState.ShiftDr, 4, 0b0010)]    // 0 1 0 0
    [InlineData(TapState.RunTestIdle, TapState.ShiftIr, 4, 0b0011)]       // 1 1 0 0
    [InlineData(TapState.Exit1Dr, TapState.RunTestIdle, 2, 0b01)]         // 1 0
    [InlineData(TapState.PauseDr, TapState.ShiftDr, 2, 0b01)]             // 1 0
    [InlineData(TapState.RunTestIdle, TapState.TestLogicReset, 3, 0b111)]
    public void KnownShortestPaths(TapState from, TapState to, int length, int bits)
    {
        Assert.Equal(new TmsPath(length, (uint)bits), TapGraph.ShortestPath(from, to));
    }
}
