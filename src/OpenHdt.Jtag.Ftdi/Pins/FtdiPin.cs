namespace OpenHdt.Jtag.Ftdi.Pins;

/// <summary>
/// FT232H pins as the MPSSE engine numbers them: ADBUS is the low GPIO byte, ACBUS the high one.
/// ADBUS0..3 belong to the JTAG engine (TCK, TDI, TDO, TMS).
/// </summary>
public enum FtdiPin
{
    AdBus0, AdBus1, AdBus2, AdBus3, AdBus4, AdBus5, AdBus6, AdBus7,
    AcBus0, AcBus1, AcBus2, AcBus3, AcBus4, AcBus5, AcBus6, AcBus7,
}
