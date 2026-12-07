using OpenHdt.Session.Cores;
using OpenHdt.Session.Pci;

namespace OpenHdt.Session.Generations.K8;

/// <summary>
/// The cores of a K8 by CmpCap (bits 13:12) of F3xE8, the northbridge capabilities of node 0 (bus 0, device 18h,
/// function 3): 0 one core, 1 two. BH_E4/E9 showed 00001119, two cores, and its masks of core 2 and 3 answered zeros as
/// if they were there (2026-11-28) [H]: the answers do not tell.
/// </summary>
internal sealed class K8CoreCountReader : ICoreCountReader
{
    public static readonly PciAddress NorthBridge = new(0, 0x18, 3);

    public const int Capabilities = 0xE8;

    public async ValueTask<int> ReadAsync(IPciService pci, CancellationToken ct) =>
        Decode(BitConverter.ToUInt32(await pci.ReadAsync(NorthBridge, Capabilities, 4, ct)));

    public static int Decode(uint capabilities) => (int)(capabilities >> 12 & 3) + 1;
}
