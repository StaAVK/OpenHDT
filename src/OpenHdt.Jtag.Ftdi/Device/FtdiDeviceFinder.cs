using System.Runtime.InteropServices;
using System.Text;
using OpenHdt.Jtag.Errors;

namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>
/// Finds the adapter: an FT232H whose EEPROM Product Description is <see cref="AdapterProduct"/>. The EEPROM is read rather
/// than the name in the driver list, because Windows caches that name until the device is plugged in again. Choosing is
/// separate from reading the hardware, so it can be tested.
/// </summary>
public static class FtdiDeviceFinder
{
    /// <summary>Product Description written into the adapter's EEPROM (FT_PROG).</summary>
    public const string AdapterProduct = "OpenHDT";

    /// <summary>FT_DEVICE_232H in the D2XX device list.</summary>
    public const uint TypeFt232H = 8;

    // size of the FT_EEPROM_232H structure passed to FT_EEPROM_Read; a larger zeroed buffer is allocated
    private const uint Eeprom232HSize = 44;

    /// <summary>Index of the adapter in the driver list; throws listing what was found when there is none.</summary>
    public static int FindAdapter() => Select(List(), ReadProduct).Index;

    public static FtdiDeviceInfo Select(IEnumerable<FtdiDeviceInfo> devices, Func<FtdiDeviceInfo, string?> productOf)
    {
        var seen = new List<string>();
        foreach (var device in devices.Where(d => d.Type == TypeFt232H))
        {
            string? product = productOf(device);
            if (product == AdapterProduct) 
                return device;

            seen.Add(product is null
                ? $"serial {device.Serial}: EEPROM could not be read (device busy?)"
                : $"serial {device.Serial}: Product Description '{product}'");
        }
        throw new JtagAdapterException(JtagAdapterError.OpenFailed, seen.Count == 0
            ? $"no FT232H found (is the adapter plugged in?); looking for Product Description '{AdapterProduct}'"
            : $"no FT232H with Product Description '{AdapterProduct}'; found: {string.Join("; ", seen)}. " +
              $"Write '{AdapterProduct}' into the EEPROM Product Description (FT_PROG).");
    }

    private static List<FtdiDeviceInfo> List()
    {
        try
        {
            Check("FT_CreateDeviceInfoList", D2xxNative.FT_CreateDeviceInfoList(out uint count));
            var devices = new List<FtdiDeviceInfo>();
            for (uint i = 0; i < count; i++)
            {
                var serial = new byte[16];
                var description = new byte[64];
                Check("FT_GetDeviceInfoDetail", D2xxNative.FT_GetDeviceInfoDetail(i, out _, out uint type, out _, out _, serial, description, out _));
                devices.Add(new FtdiDeviceInfo((int)i, type, Ascii(serial), Ascii(description)));
            }
            return devices;
        }
        catch (DllNotFoundException e)
        {
            throw new JtagAdapterException(JtagAdapterError.OpenFailed, "ftd2xx.dll was not found", e);
        }
    }

    // null when the device cannot be opened or read, for example because another process holds it
    private static string? ReadProduct(FtdiDeviceInfo info)
    {
        if (D2xxNative.FT_Open(info.Index, out IntPtr handle) != D2xxNative.Ok) return null;
        const int Capacity = 512;
        IntPtr data = Marshal.AllocHGlobal(Capacity);
        try
        {
            for (int i = 0; i < Capacity; i++) Marshal.WriteByte(data, i, 0);
            Marshal.WriteInt32(data, 0, (int)TypeFt232H);     // common.deviceType must be set before the call
            byte[] manufacturer = new byte[64], manufacturerId = new byte[64], description = new byte[64], serial = new byte[64];
            return D2xxNative.FT_EEPROM_Read(handle, data, Eeprom232HSize, manufacturer, manufacturerId, description, serial) == D2xxNative.Ok
                ? Ascii(description)
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(data);
            D2xxNative.FT_Close(handle);
        }
    }

    private static void Check(string call, uint status)
    {
        if (status != D2xxNative.Ok) 
            throw new JtagAdapterException(JtagAdapterError.OpenFailed, $"{call} failed (status {status})");
    }

    private static string Ascii(byte[] bytes)
    {
        int end = Array.IndexOf(bytes, (byte)0);
        return Encoding.ASCII.GetString(bytes, 0, end < 0 ? bytes.Length : end);
    }
}
