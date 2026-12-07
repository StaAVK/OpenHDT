using OpenHdt.Hdt.Operations;
using OpenHdt.Session.CacheArrays;

namespace OpenHdt.Session.Generations.K8;

/// <summary>
/// The L2 of a K8 by SYS_INITL, as HDT 9 sizes it for K8 [S]. The same die comes with different sizes of L2, so the
/// revision does not tell it; the field Index of the L2 select addresses 1024 sets whatever the size.
/// </summary>
internal sealed class K8L2CacheSizeReader : IL2CacheSizeReader
{
    public const uint SysInitL = 0xC001_2112;

    public IReadOnlyList<string> Arrays { get; } = ["L2 Tag Array", "L2 Data Array"];

    public async ValueTask<int> ReadKiBAsync(IHdtCpu cpu, CancellationToken ct) =>
        Decode(await cpu.ReadMsrAsync(SysInitL, ct));

    /// <summary>
    /// The decoding of HDT 9, its checks in its order: bits 30:28 say the kind, bit 12 and bits 3:2 the step. On DH_E6
    /// C409C0D0 gives 512 KiB, the 512 sets of 16 ways its L2 tags show: index 512 repeats index 0 (2026-11-22) [H].
    /// </summary>
    public static int Decode(ulong value)
    {
        int kind = (int)(value >> 28 & 7);
        int step = (int)((value >> 12 & 1) << 2 | (value >> 2 & 3));

        if ((kind & 1) != 0)
            return 128 + 64 * step;

        if ((kind & 2) != 0)
            return 256 + 128 * (step & 6);

        if ((kind & 4) != 0)
            return (step & 4) != 0 ? 1024 : 512;

        return 1024;
    }
}
