namespace OpenHdt.Gdb.Target;

/// <summary>How the server reaches memory for GDB.</summary>
internal enum GdbMemoryMode
{
    /// <summary>By the memory map of the session: where the CPU itself reads, page by page.</summary>
    Auto,

    /// <summary>DRAM + WB everywhere, as the CPU sees cached memory; cache-as-RAM before the memory is set up.</summary>
    Wb,

    /// <summary>DRAM + UC everywhere, by the address map and past the caches.</summary>
    Uc,

    /// <summary>The I/O side + UC everywhere: ROM before the memory is set up, when a read of DRAM hangs K8 [H].</summary>
    Io,
}
