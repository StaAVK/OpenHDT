using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.Generations;

/// <summary>
/// What differs between CPU generations: the TAP, the protocol CPU, the data bits of the frame. The registers the
/// session reads have the same names in every set of the database. Strategies for breakpoints and cache arrays join them
/// only when a second generation shows they differ.
/// </summary>
/// <remarks>
/// A new generation also needs its protocol CPU in OpenHdt.Hdt and a converter for its database (HDT 9 for later CPUs):
/// a folder under Generations is the last step, not the only one.
/// </remarks>
public interface IHdtGeneration
{
    /// <summary>For messages: <c>K7</c>.</summary>
    string Name { get; }

    /// <summary>The AMD family the generation serves, as the database records it for a CPU: 7 for K7.</summary>
    int Family { get; }

    /// <summary>The protocol CPU of the cores of <paramref name="cores"/>, over a link it shares with the other masks.</summary>
    IHdtCpu CreateCpu(IHdtLink link, CoreSelection cores, HdtCpuOptions options);

    /// <summary>
    /// The data bits of the frame: a GPR or an SRB below Emem as wide goes in one operation, a wider one is refused.
    /// </summary>
    internal int FrameDataBits { get; }

    /// <summary>
    /// After a reset the CPU halts before its context is loaded: GPRs and SRBs still show the state before the reset,
    /// and one step, which executes nothing, brings it to the reset vector.
    /// </summary>
    internal bool StepsAfterReset { get; }

    /// <summary>
    /// After the CPU came into HDT through #DB (a breakpoint, a step by TF) SINGLE_STEP lets it go: a step is made by TF.
    /// </summary>
    internal bool StepsByTrapAfterDebugEntry { get; }

    /// <summary>
    /// The bits of a physical address HDT of the generation reaches: the page walk refuses a table or a page beyond them.
    /// </summary>
    internal int PhysicalAddressBits { get; }

    /// <summary>
    /// The bits of a linear address the CPU has: 32, or 48 of long mode, where an address is canonical, bits 63:47 equal.
    /// A breakpoint beyond them is refused.
    /// </summary>
    internal int LinearAddressBits { get; }

    /// <summary>The order the data parts of a cache array go to and from the CPU.</summary>
    internal CacheArrayPartOrder CacheArrayPartOrder { get; }

    /// <summary>The arrays sized by the L2 the CPU reports, and how to read it; null where the fields size them all.</summary>
    internal IL2CacheSizeReader? L2CacheSizeReader { get; }

    /// <summary>How to read the number of cores; null for a CPU of one core.</summary>
    internal ICoreCountReader? CoreCountReader { get; }
}
