namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>
/// Which FTDI device to open: by serial number, by description, by index in the driver list, in that order of priority.
/// With none of them the adapter is looked up by its EEPROM Product Description (<see cref="FtdiDeviceFinder"/>).
/// </summary>
public readonly record struct FtdiDeviceSelector(string? Serial = null, string? Description = null, int? Index = null);
