using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.SoftTap.Tap;

/// <summary>The TAP transition graph of IEEE 1149.1 and the shortest TMS path between any two states.</summary>
public static class TapGraph
{
    private const int StateCount = 16;

    // computed once: 16 x 16 breadth-first searches are cheap, and every move afterwards is a table lookup
    private static readonly TmsPath[,] Paths = BuildPaths();

    public static TapState Next(TapState state, bool tms) => state switch
    {
        TapState.TestLogicReset => tms ? TapState.TestLogicReset : TapState.RunTestIdle,
        TapState.RunTestIdle => tms ? TapState.SelectDrScan : TapState.RunTestIdle,
        TapState.SelectDrScan => tms ? TapState.SelectIrScan : TapState.CaptureDr,
        TapState.CaptureDr => tms ? TapState.Exit1Dr : TapState.ShiftDr,
        TapState.ShiftDr => tms ? TapState.Exit1Dr : TapState.ShiftDr,
        TapState.Exit1Dr => tms ? TapState.UpdateDr : TapState.PauseDr,
        TapState.PauseDr => tms ? TapState.Exit2Dr : TapState.PauseDr,
        TapState.Exit2Dr => tms ? TapState.UpdateDr : TapState.ShiftDr,
        TapState.UpdateDr => tms ? TapState.SelectDrScan : TapState.RunTestIdle,
        TapState.SelectIrScan => tms ? TapState.TestLogicReset : TapState.CaptureIr,
        TapState.CaptureIr => tms ? TapState.Exit1Ir : TapState.ShiftIr,
        TapState.ShiftIr => tms ? TapState.Exit1Ir : TapState.ShiftIr,
        TapState.Exit1Ir => tms ? TapState.UpdateIr : TapState.PauseIr,
        TapState.PauseIr => tms ? TapState.Exit2Ir : TapState.PauseIr,
        TapState.Exit2Ir => tms ? TapState.UpdateIr : TapState.ShiftIr,
        TapState.UpdateIr => tms ? TapState.SelectDrScan : TapState.RunTestIdle,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>The shortest TMS sequence from one state to another; empty when they are the same.</summary>
    public static TmsPath ShortestPath(TapState from, TapState to) => Paths[(int)from, (int)to];

    private static TmsPath[,] BuildPaths()
    {
        var table = new TmsPath[StateCount, StateCount];
        for (int from = 0; from < StateCount; from++)
        {
            // breadth-first: the first time a state is reached is along a shortest path
            var seen = new bool[StateCount];
            var queue = new Queue<int>();
            seen[from] = true;
            queue.Enqueue(from);

            while (queue.Count > 0)
            {
                int s = queue.Dequeue();
                var path = table[from, s];
                
                for (int tms = 0; tms < 2; tms++)
                {
                    int next = (int)Next((TapState)s, tms == 1);

                    if (seen[next]) 
                        continue;

                    seen[next] = true;
                    table[from, next] = new TmsPath(path.Length + 1, path.Bits | ((uint)tms << path.Length));
                    queue.Enqueue(next);
                }
            }
        }
        return table;
    }
}
