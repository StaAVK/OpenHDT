namespace OpenHdt.Jtag.Ftdi.Pins;

/// <summary>Which pin carries a logical line, and whether "asserted" is the low level on it.</summary>
public readonly record struct PinAssignment(FtdiPin Pin, bool ActiveLow)
{
    /// <summary>The pin level (true = high) for a logical level (true = asserted).</summary>
    public bool PinLevel(bool asserted) => asserted != ActiveLow;

    /// <summary>The logical level (true = asserted) for a pin level (true = high).</summary>
    public bool Logical(bool pinLevel) => pinLevel != ActiveLow;
}
