using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.Generations.K8;

/// <summary>
/// AMD K8, family 8: the PDM commands of K7 with a frame of 64 data bits (74 or 78 bits by the database). Built from HDT 9
/// data before any check on the board, apart from IDCODE (2026-11-21); the register names are those of HDT 7, the same as on K7.
/// </summary>
internal sealed class K8Generation : IHdtGeneration
{
    public string Name => "K8";

    public int Family => 8;

    // R8 written 1122334455667788 read back so, with R9 read between them, and SR DR0 likewise (DH_E6, 2026-11-21) [H]
    int IHdtGeneration.FrameDataBits => 64;

    // on DH_E6 after every reset (board, RESUME_RESET, RESUME_INIT, CF9) R8 written before it was still read, along with
    // the old rIP and EFER = FFFFFFFF; one step gave F000:FFF0, R8 = 0, rDX = 20FF2, the signature of the CPU
    // (2026-11-22) [H]
    bool IHdtGeneration.StepsAfterReset => true;

    // the physical address of K8 by AMD64; on a BH_E4/E9 with 4 GiB, 1_0007FE00 was written and read back through HDT
    // while 7FE00 stayed as it was (2026-12-01) [H]: 33 bits checked, above them no memory to try
    int IHdtGeneration.PhysicalAddressBits => 40;

    // long mode: 48 bits, canonical; the kernel of Debian 12 amd64 ran at FFFFFFFFB1B61C74 (BH_E4/E9, 2026-12-01) [H]
    int IHdtGeneration.LinearAddressBits => 48;

    // on DH_E6 after a stop on a debug register or on INT3 SINGLE_STEP let the CPU go ("DBRDY did not rise"), even with
    // the breakpoints off; a step by TF stopped one instruction later with DR6.BS. After a halt by DBREQ# SINGLE_STEP
    // works hundreds of times (2026-11-22, 2026-11-26) [H]
    bool IHdtGeneration.StepsByTrapAfterDebugEntry => true;

    // HDT 9 reads and writes the data parts of a K8 array low first (ArrayContainer) [S]; not checked on the board
    CacheArrayPartOrder IHdtGeneration.CacheArrayPartOrder => CacheArrayPartOrder.LowFirst;

    IL2CacheSizeReader? IHdtGeneration.L2CacheSizeReader { get; } = new K8L2CacheSizeReader();

    // CmpCap of the northbridge
    ICoreCountReader? IHdtGeneration.CoreCountReader { get; } = new K8CoreCountReader();

    public IHdtCpu CreateCpu(IHdtLink link, CoreSelection cores, HdtCpuOptions options) => new PdmHdtCpu(link, cores, options);
}
