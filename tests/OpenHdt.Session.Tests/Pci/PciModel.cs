using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Session.Tests.Pci;

/// <summary>
/// Configuration mechanism #1 behind the ports of the model CPU: CF8 selects, CFC..CFF reach the bytes of the selected
/// register. A function not in <see cref="Functions"/> answers all ones, as an empty slot does.
/// </summary>
internal sealed class PciModel
{
    public const ushort AddressPort = 0xCF8;
    public const ushort DataPort = 0xCFC;

    public PciModel(FakeHdtCpu model, uint cf8)
    {
        Cf8 = cf8;
        model.IoRead = Read;
        model.IoWrite = Write;
    }

    public uint Cf8 { get; private set; }

    /// <summary>Writes to CF8 do not take, as when a bridge I/O window covers CF8/CFC (2026-11-08) [H].</summary>
    public bool Cf8Stuck { get; set; }

    /// <summary>The next write to the data ports makes <see cref="Cf8Stuck"/> true: a write that opened such a window.</summary>
    public bool SwallowOnDataWrite { get; set; }

    public Dictionary<(int Bus, int Device, int Function), byte[]> Functions { get; } = [];

    /// <summary>Every port access: <c>in CF8 4</c>, <c>out CFC 2 1234</c>.</summary>
    public List<string> Log { get; } = [];

    public byte[] Add(int bus, int device, int function)
    {
        var bytes = new byte[256];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)(i * 7 + device);

        Functions[(bus, device, function)] = bytes;

        return bytes;
    }

    private ulong Read(ulong port, int bytes)
    {
        Log.Add($"in {port:X} {bytes}");
        if (port == AddressPort)
            return Cf8;

        ulong value = 0;
        var selected = Selected();
        for (int i = 0; i < bytes; i++)
            value |= (ulong)(selected?[Register(port) + i] ?? 0xFF) << 8 * i;

        return value;
    }

    private void Write(ulong port, int bytes, ulong value)
    {
        Log.Add($"out {port:X} {bytes} {value:X}");
        if (port == AddressPort)
        {
            if (!Cf8Stuck)
                Cf8 = (uint)value;

            return;
        }

        if (Selected() is { } selected)
        {
            for (int i = 0; i < bytes; i++)
                selected[Register(port) + i] = (byte)(value >> 8 * i);
        }

        if (SwallowOnDataWrite)
            Cf8Stuck = true;
    }

    private byte[]? Selected() =>
        (Cf8 & 0x8000_0000) == 0 ? null : Functions.GetValueOrDefault(((int)(Cf8 >> 16 & 0xFF), (int)(Cf8 >> 11 & 0x1F), (int)(Cf8 >> 8 & 7)));

    private int Register(ulong port) => (int)(Cf8 & 0xFC) + (int)(port - DataPort);
}
