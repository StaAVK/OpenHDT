using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Memory;

/// <summary>
/// What the walk needs of CR0, CR3, CR4 and EFER of one core, read once per call; the tables are read through that core.
/// <see cref="LongMode"/> is EFER.LMA with paging and PAE on.
/// </summary>
internal readonly record struct PagingState(CoreSelection Core, bool Paging, bool Pse, bool Pae, bool LongMode, ulong Cr3);
