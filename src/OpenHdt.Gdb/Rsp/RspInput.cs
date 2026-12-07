namespace OpenHdt.Gdb.Rsp;

/// <summary>What came from the client: a packet, unescaped, or the interrupt byte 0x03 (Ctrl-C) outside a packet.</summary>
internal sealed record RspInput(byte[] Payload, bool IsInterrupt)
{
    public static RspInput Interruption { get; } = new([], true);

    public static RspInput Packet(byte[] payload) => new(payload, false);
}
