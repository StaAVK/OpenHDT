using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.Generations.K7;

/// <summary>
/// AMD K7, family 7: 38-bit frame, one core. Checked on the board with Athlon XP Barton A0-3 (IDCODE 006A0003) only.
/// </summary>
internal sealed class K7Generation : IHdtGeneration
{
    public string Name => "K7";

    public int Family => 7;

    // the 38-bit frame: status bits and 32 bits of data
    int IHdtGeneration.FrameDataBits => 32;

    // a reset halts the CPU right at the reset vector [H]; a step would execute the first instruction of the BIOS
    bool IHdtGeneration.StepsAfterReset => false;

    // the 38-bit frame carries 32 bits of data: LOAD_ADDRESS cannot name more
    int IHdtGeneration.PhysicalAddressBits => 32;

    // no long mode
    int IHdtGeneration.LinearAddressBits => 32;

    // SINGLE_STEP after a stop on a breakpoint comes back into HDT [H]
    bool IHdtGeneration.StepsByTrapAfterDebugEntry => false;

    // the first part of the database first: the arrays were read and written in this order on the board (2026-10-29) [H]
    CacheArrayPartOrder IHdtGeneration.CacheArrayPartOrder => CacheArrayPartOrder.HighFirst;

    // the size of the L2 of Barton is in the field Index of the database, corrected to 512 sets
    IL2CacheSizeReader? IHdtGeneration.L2CacheSizeReader => null;

    // one core: K7 has one
    ICoreCountReader? IHdtGeneration.CoreCountReader { get; } = null;

    public IHdtCpu CreateCpu(IHdtLink link, CoreSelection cores, HdtCpuOptions options) => new PdmHdtCpu(link, cores, options);
}
