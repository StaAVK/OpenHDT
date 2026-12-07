namespace OpenHdt.Jtag.Tap;

/// <summary>
/// The 16 TAP controller states of IEEE 1149.1. There is no "unknown" value: only the executor of a queue
/// (the adapter) can be unsure of the state, and it keeps that knowledge to itself.
/// </summary>
public enum TapState
{
    TestLogicReset,
    RunTestIdle,
    SelectDrScan,
    CaptureDr,
    ShiftDr,
    Exit1Dr,
    PauseDr,
    Exit2Dr,
    UpdateDr,
    SelectIrScan,
    CaptureIr,
    ShiftIr,
    Exit1Ir,
    PauseIr,
    Exit2Ir,
    UpdateIr,
}
