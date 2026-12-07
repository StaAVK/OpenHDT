namespace OpenHdt.Hdt.Operations;

/// <summary>
/// How memory is accessed; the caller chooses, as it knows where the address goes. Nothing is ever sent again: a block
/// that is too fast for its destination fails with <c>HdtException(NotReady)</c>.
/// </summary>
public enum HdtMemoryAccess
{
    /// <summary>Aligned dwords pipelined after one LOAD_ADDRESS. Fast; DRAM keeps up with it [H].</summary>
    Block,

    /// <summary>
    /// Every dword in a transfer of its own, its answer polled until ready. For the I/O side: a read of the BIOS ROM is
    /// not ready at the next scan [H].
    /// </summary>
    Single,
}
