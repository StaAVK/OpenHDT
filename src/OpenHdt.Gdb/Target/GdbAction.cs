namespace OpenHdt.Gdb.Target;

/// <summary>What the connection does after a packet; <see cref="Replies"/> for <see cref="GdbActionKind.Reply"/>.</summary>
internal sealed record GdbAction(GdbActionKind Kind, IReadOnlyList<string> Replies)
{
    public static GdbAction Continue { get; } = new(GdbActionKind.Continue, []);

    public static GdbAction Detach { get; } = new(GdbActionKind.Detach, []);

    public static GdbAction Kill { get; } = new(GdbActionKind.Kill, []);

    public static GdbAction NoAck { get; } = new(GdbActionKind.NoAck, []);

    public static GdbAction Reply(params string[] replies) => new(GdbActionKind.Reply, replies);
}
