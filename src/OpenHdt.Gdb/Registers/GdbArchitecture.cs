namespace OpenHdt.Gdb.Registers;

/// <summary>The target description the server offers, chosen by <c>--arch</c>.</summary>
internal enum GdbArchitecture
{
    /// <summary>By the CPU at the connection: x86-64 on a K8 whose core 0 is in long mode, i386 otherwise.</summary>
    Auto,

    /// <summary>i386: the low halves of the registers; GDB can switch to i8086 for real mode.</summary>
    I386,

    /// <summary>i386:x86-64 on K8: every code is disassembled as 64-bit, so it serves long mode only.</summary>
    X64,
}
