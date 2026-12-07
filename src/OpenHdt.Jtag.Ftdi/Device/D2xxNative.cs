using System.Runtime.InteropServices;

namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>
/// The FTDI D2XX driver (ftd2xx.dll). Every call returns an FT_STATUS, 0 = OK. Buffers are passed as <c>ref byte</c>
/// to the first element of a pinned span, so no unsafe code is needed.
/// </summary>
internal static class D2xxNative
{
    public const uint Ok = 0;
    public const uint OpenBySerialNumber = 1;
    public const uint OpenByDescription = 2;
    public const uint PurgeRx = 1;
    public const uint PurgeTx = 2;
    public const byte BitModeReset = 0x00;
    public const byte BitModeMpsse = 0x02;
    public const ushort FlowNone = 0x0000;

    private const string Dll = "ftd2xx.dll";

    [DllImport(Dll)] public static extern uint FT_Open(int index, out IntPtr handle);
    [DllImport(Dll, CharSet = CharSet.Ansi)] public static extern uint FT_OpenEx(string arg, uint flags, out IntPtr handle);
    [DllImport(Dll)] public static extern uint FT_Close(IntPtr handle);
    [DllImport(Dll)] public static extern uint FT_ResetDevice(IntPtr handle);
    [DllImport(Dll)] public static extern uint FT_Purge(IntPtr handle, uint mask);
    [DllImport(Dll)] public static extern uint FT_SetUSBParameters(IntPtr handle, uint inSize, uint outSize);
    [DllImport(Dll)] public static extern uint FT_SetChars(IntPtr handle, byte eventCh, byte eventEn, byte errorCh, byte errorEn);
    [DllImport(Dll)] public static extern uint FT_SetTimeouts(IntPtr handle, uint readMs, uint writeMs);
    [DllImport(Dll)] public static extern uint FT_SetLatencyTimer(IntPtr handle, byte ms);
    [DllImport(Dll)] public static extern uint FT_SetFlowControl(IntPtr handle, ushort flow, byte xon, byte xoff);
    [DllImport(Dll)] public static extern uint FT_SetBitMode(IntPtr handle, byte mask, byte mode);
    [DllImport(Dll)] public static extern uint FT_GetQueueStatus(IntPtr handle, out uint available);
    [DllImport(Dll)] public static extern uint FT_Write(IntPtr handle, ref byte buffer, uint bytes, out uint written);
    [DllImport(Dll)] public static extern uint FT_Read(IntPtr handle, ref byte buffer, uint bytes, out uint read);
    [DllImport(Dll)] public static extern uint FT_CreateDeviceInfoList(out uint count);

    [DllImport(Dll)]
    public static extern uint FT_GetDeviceInfoDetail(uint index, out uint flags, out uint type, out uint id, out uint locId,
        byte[] serial, byte[] description, out IntPtr handle);

    [DllImport(Dll)]
    public static extern uint FT_EEPROM_Read(IntPtr handle, IntPtr data, uint size,
        byte[] manufacturer, byte[] manufacturerId, byte[] description, byte[] serial);
}
