namespace OpenHdt.Hdt.Testing.Cpu;

/// <summary>A command frame as the model decoded it. <see cref="Problem"/> is set for a frame no debugger should send.</summary>
public readonly record struct ModelCommand(bool IsNop, byte Code, ulong Value, uint CoreMask, string? Problem = null)
{
    public static ModelCommand Nop { get; } = new(true, 0, 0, 0);

    public static ModelCommand Malformed(string problem) => new(false, 0, 0, 0, problem);
}
