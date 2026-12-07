namespace OpenHdt.Jtag.Probe;

/// <summary>The IR length of a TAP and the value its Capture-IR loaded, bit 0 being the bit shifted out first.</summary>
public sealed record IrMeasurement(int Bits, uint Captured);
