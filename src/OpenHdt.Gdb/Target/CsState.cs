namespace OpenHdt.Gdb.Target;

/// <summary>
/// CS with its hidden part as the CPU uses it: the base is not CS * 16 right after a reset (F000 with base FFFF0000)
/// nor in unreal mode, where base and limit stay from protected mode.
/// </summary>
internal sealed record CsState(ushort Selector, ulong Base, ulong Limit, bool Code32, bool Code64);
