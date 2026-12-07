namespace OpenHdt.Gdb.Target;

internal enum GdbActionKind
{
    /// <summary>Send the replies.</summary>
    Reply,

    /// <summary>Send OK, then no more acknowledgments.</summary>
    NoAck,

    /// <summary>Let the CPU run and send the stop when it comes.</summary>
    Continue,

    /// <summary>Send OK, end the connection, let the CPU run.</summary>
    Detach,

    /// <summary>End the connection, the CPU stays halted.</summary>
    Kill,
}
