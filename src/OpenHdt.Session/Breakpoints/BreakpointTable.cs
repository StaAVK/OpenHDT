using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// The breakpoints of the session and what they changed. Lives as long as the session, not one lease: a CPU let
/// go keeps its debug registers and halts on them by itself. Software breakpoints are in memory only while the CPU
/// runs within a lease (<see cref="Inserted"/>). Every core has four slots; a breakpoint on all cores takes the same slot
/// in each.
/// </summary>
internal sealed class BreakpointTable
{
    public const int Count = 4;

    /// <summary>The hardware breakpoints, in the order they were set.</summary>
    public List<Breakpoint> Hardware { get; } = [];

    public List<Breakpoint> Software { get; } = [];

    /// <summary>The INT3 bytes in memory now, with what they replaced.</summary>
    public List<SoftwareInsertion> Inserted { get; } = [];

    /// <summary>HDT_CFG of each core as found before its first breakpoint.</summary>
    public Dictionary<int, BitString> SavedHdtConfig { get; } = [];

    /// <summary>CR4 of each core as found before its first port breakpoint.</summary>
    public Dictionary<int, BitString> SavedCr4 { get; } = [];

    /// <summary>The hardware ones first, in slot order, then the software ones as set.</summary>
    public IEnumerable<Breakpoint> Set => Hardware.OrderBy(b => b.Slot).Concat(Software);

    public bool AnyHardware => Hardware.Count > 0;

    /// <summary>The hardware breakpoints armed in one core.</summary>
    public IEnumerable<Breakpoint> HardwareOn(int core) => Hardware.Where(b => b.IsOn(core));

    /// <summary>The breakpoint of a core in a slot, or null.</summary>
    public Breakpoint? InSlot(int core, int slot) => HardwareOn(core).FirstOrDefault(b => b.Slot == slot);

    /// <summary>The first slot free in every core of the mask; -1 when there is none.</summary>
    public int FreeSlot(CoreSelection cores) =>
        Enumerable.Range(0, Count).FirstOrDefault(n => !Hardware.Any(b => b.Slot == n && Overlap(b.Cores, cores)), -1);

    /// <summary>A breakpoint of any kind keeps HDT_CFG.HDT_DBG on in a core: a software one is on every core.</summary>
    public bool AnyOn(int core) => Software.Count > 0 || HardwareOn(core).Any();

    public bool AnyExecuteOn(int core) => HardwareOn(core).Any(b => b.Kind == BreakpointKind.Execute);

    /// <summary>A write, an access or a port: a trap after the instruction.</summary>
    public bool AnyTrapOn(int core) => HardwareOn(core).Any(b => b.Kind != BreakpointKind.Execute);

    public bool AnyIoOn(int core) => HardwareOn(core).Any(b => b.Kind == BreakpointKind.Io);

    /// <summary>
    /// After a reset by the session: the reset cleared the debug registers, HDT_CFG and CR4 itself. INT3 bytes a reset
    /// of a running CPU left in memory stay there.
    /// </summary>
    public void Forget()
    {
        Hardware.Clear();
        Software.Clear();
        Inserted.Clear();
        SavedHdtConfig.Clear();
        SavedCr4.Clear();
    }

    private static bool Overlap(CoreSelection a, CoreSelection b) => a.IsAll || b.IsAll || a.Mask == b.Mask;
}
