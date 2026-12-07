using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Memory.Map;

namespace OpenHdt.Session.Lease;

/// <summary>
/// What the session knows about the CPU only within one lease: forgotten on release and on every new acquire,
/// since another process may have used the CPU in between. Kept per core.
/// </summary>
internal sealed class ShortState
{
    private readonly Dictionary<int, HdtEntry> _entries = [];
    private HdtEntry _entry = HdtEntry.Debug;
    private uint _written;

    /// <summary>A GPR or an SRB of some core was written: the next resume is RESUME_IP, since RESUME does not take it [H].</summary>
    public bool ContextWritten => _written != 0;

    /// <summary>A GPR or an SRB of the cores of the mask was written.</summary>
    public void MarkWritten(CoreSelection cores) => _written |= cores.Mask;

    /// <summary>The cores of the mask were let run by RESUME_IP: what was written to them is taken.</summary>
    public void Taken(CoreSelection cores) => _written &= ~cores.Mask;

    /// <summary>
    /// The MSRs of the memory map by core, as read after the last stop; forgotten whenever the CPU may have changed them.
    /// </summary>
    public Dictionary<int, MapRegisters> MapRegisters { get; } = [];

    /// <summary>The CPU ran, stepped, was reset, or an MSR was written: the memory map is read again.</summary>
    public void ForgetMemoryMap() => MapRegisters.Clear();

    /// <summary>How a core came into HDT: on K8 a step after #DB goes by TF.</summary>
    public HdtEntry EntryOf(int core) => _entries.GetValueOrDefault(core, _entry);

    public void SetEntry(int core, HdtEntry entry) => _entries[core] = entry;

    /// <summary>Every core came into HDT so: a halt of the package, a reset.</summary>
    public void SetEntries(HdtEntry entry)
    {
        _entries.Clear();
        _entry = entry;
    }

    public void Forget()
    {
        _written = 0;
        ForgetMemoryMap();
        SetEntries(HdtEntry.Debug);
    }
}
