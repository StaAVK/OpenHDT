namespace OpenHdt.Gdb.Target;

/// <summary>What <c>eip</c> means to the client.</summary>
internal enum GdbPcMode
{
    /// <summary>The linear address, CS base + rIP: GDB knows no segments, and its breakpoints are linear.</summary>
    Linear,

    /// <summary>rIP itself, for a client that adds the segment by itself (IDA with its real-mode setting).</summary>
    Raw,
}
