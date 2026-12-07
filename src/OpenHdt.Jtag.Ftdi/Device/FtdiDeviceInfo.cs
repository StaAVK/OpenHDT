namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>One entry of the D2XX device list.</summary>
public sealed record FtdiDeviceInfo(int Index, uint Type, string Serial, string Description);
