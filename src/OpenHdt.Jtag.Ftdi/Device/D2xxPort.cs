using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Mpsse;

namespace OpenHdt.Jtag.Ftdi.Device;

/// <summary>
/// <see cref="IFtdiPort"/> over the D2XX driver. The setup order (reset, purge, USB transfer size, timeouts, latency,
/// flow control, MPSSE mode) is the one proven on the FT232H adapter with level shifters.
/// </summary>
public sealed class D2xxPort : IFtdiPort
{
    private const uint UsbTransferSize = 65536;

    // an MPSSE engine answers within a USB frame or two; 150 ms is a wide margin
    private static readonly TimeSpan MpsseCheckTimeout = TimeSpan.FromMilliseconds(150);

    private IntPtr _handle;

    public bool IsOpen => _handle != IntPtr.Zero;

    public void Open(FtdiDeviceSelector device)
    {
        if (IsOpen) return;
        IntPtr handle;
        uint status;
        try
        {
            if (device.Serial is not null) 
            {
                status = D2xxNative.FT_OpenEx(device.Serial, D2xxNative.OpenBySerialNumber, out handle);
            }
            else if (device.Description is not null)
            {
                status = D2xxNative.FT_OpenEx(device.Description, D2xxNative.OpenByDescription, out handle);
            }
            else
            {
                status = D2xxNative.FT_Open(device.Index ?? FtdiDeviceFinder.FindAdapter(), out handle);
            }
        }
        catch (DllNotFoundException e)
        {
            throw new JtagAdapterException(JtagAdapterError.OpenFailed, "ftd2xx.dll was not found", e);
        }
        // status 3 (FT_DEVICE_NOT_OPENED) usually means another process holds the adapter
        if (status != D2xxNative.Ok)
            throw new JtagAdapterException(JtagAdapterError.OpenFailed, $"FT_Open failed (status {status}); is another process using the adapter?");
        _handle = handle;
    }

    public bool IsMpsseActive()
    {
        Require();
        Check(D2xxNative.FT_Purge(_handle, D2xxNative.PurgeRx), "FT_Purge");

        // only an MPSSE engine answers GPIO reads; the levels themselves are not needed, only that they come back
        Write([MpsseOpcode.ReadLowByte, MpsseOpcode.ReadHighByte]);
        Span<byte> answer = stackalloc byte[2];

        return Read(answer, MpsseCheckTimeout) == 2;
    }

    public void Configure(FtdiPortOptions options)
    {
        Require();
        uint timeoutMs = (uint)options.IoTimeout.TotalMilliseconds;
        Check(D2xxNative.FT_ResetDevice(_handle), "FT_ResetDevice");
        Check(D2xxNative.FT_Purge(_handle, D2xxNative.PurgeRx | D2xxNative.PurgeTx), "FT_Purge");
        Check(D2xxNative.FT_SetUSBParameters(_handle, UsbTransferSize, UsbTransferSize), "FT_SetUSBParameters");
        Check(D2xxNative.FT_SetChars(_handle, 0, 0, 0, 0), "FT_SetChars");
        Check(D2xxNative.FT_SetTimeouts(_handle, timeoutMs, timeoutMs), "FT_SetTimeouts");
        Check(D2xxNative.FT_SetLatencyTimer(_handle, (byte)options.LatencyMs), "FT_SetLatencyTimer");
        // RTS/CTS flow control would put CTS# on ADBUS3, which is TMS, and block writes while that pin floats
        Check(D2xxNative.FT_SetFlowControl(_handle, D2xxNative.FlowNone, 0, 0), "FT_SetFlowControl");
        Check(D2xxNative.FT_SetBitMode(_handle, 0x00, D2xxNative.BitModeReset), "FT_SetBitMode(reset)");
        Check(D2xxNative.FT_SetBitMode(_handle, 0x00, D2xxNative.BitModeMpsse), "FT_SetBitMode(MPSSE)");
        Check(D2xxNative.FT_Purge(_handle, D2xxNative.PurgeRx | D2xxNative.PurgeTx), "FT_Purge");
    }

    public void Purge()
    {
        Require();
        Check(D2xxNative.FT_Purge(_handle, D2xxNative.PurgeRx | D2xxNative.PurgeTx), "FT_Purge");
    }

    public void Close()
    {
        if (_handle == IntPtr.Zero) 
            return;

        var handle = _handle;
        _handle = IntPtr.Zero;
        D2xxNative.FT_SetBitMode(handle, 0x00, D2xxNative.BitModeReset);
        D2xxNative.FT_Close(handle);
    }

    public void Dispose() => Close();

    public void Write(ReadOnlySpan<byte> data)
    {
        Require();

        if (data.IsEmpty) 
            return;

        uint status = D2xxNative.FT_Write(_handle, ref MemoryMarshal.GetReference(data), (uint)data.Length, out uint written);
        
        if (status != D2xxNative.Ok) 
            throw new JtagAdapterException(JtagAdapterError.IoFailed, $"FT_Write failed (status {status})");

        if (written != data.Length)
            throw new JtagAdapterException(JtagAdapterError.IoTimeout, $"FT_Write wrote {written} of {data.Length} bytes");
    }

    public int Read(Span<byte> buffer, TimeSpan timeout)
    {
        Require();
        int got = 0;
        var clock = Stopwatch.StartNew();
        while (got < buffer.Length)
        {
            Check(D2xxNative.FT_GetQueueStatus(_handle, out uint available), "FT_GetQueueStatus");
            if (available > 0)
            {
                uint want = (uint)Math.Min(available, buffer.Length - got);
                uint status = D2xxNative.FT_Read(_handle, ref buffer[got], want, out uint read);
                if (status != D2xxNative.Ok) 
                    throw new JtagAdapterException(JtagAdapterError.IoFailed, $"FT_Read failed (status {status})");

                got += (int)read;
                continue;
            }
            if (clock.Elapsed >= timeout) 
                break;
            // answers arrive within a USB frame; yielding keeps the latency of a busy wait without burning a core
            Thread.Yield();
        }
        return got;
    }

    private void Require()
    {
        if (_handle == IntPtr.Zero) 
            throw new JtagAdapterException(JtagAdapterError.NotOpen, "the FTDI device is not open");
    }

    private static void Check(uint status, string call)
    {
        if (status != D2xxNative.Ok) 
            throw new JtagAdapterException(JtagAdapterError.IoFailed, $"{call} failed (status {status})");
    }
}
