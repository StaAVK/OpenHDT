namespace OpenHdt.Jtag.Tap;

public static class TapStateExtensions
{
    /// <summary>
    /// A stable state is one the TAP stays in while TCK runs with a constant TMS (IEEE 1149.1): Test-Logic-Reset,
    /// Run-Test/Idle, Shift-DR, Pause-DR, Shift-IR, Pause-IR. Only these can end a command; every other state is
    /// passed through on the way.
    /// </summary>
    public static bool IsStable(this TapState state) => state is
        TapState.TestLogicReset or
        TapState.RunTestIdle or
        TapState.ShiftDr or
        TapState.PauseDr or
        TapState.ShiftIr or
        TapState.PauseIr;
}
