using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Link;

namespace OpenHdt.Hdt.Pipeline;

/// <summary>
/// HDT commands to one CPU collected first and run together by <see cref="IHdtLink.ExecuteAsync"/>, the HDT counterpart
/// of <c>JtagQueue</c>. The batch is data only: what the protocol inserts (the NOP
/// that brings the last answer, polls for a command that waits, pauses between scans) and how it reaches the CPU is up to
/// the link. Arguments are checked here, when an item is added; whether the CPU is in HDT at the place of a command is
/// checked by the link before anything is sent.
/// </summary>
public sealed class HdtBatch
{
    private readonly List<IHdtBatchItem> _items = [];

    /// <param name="codec">The frame format of the CPU, as <see cref="IHdtLink.Codec"/> gives it.</param>
    public HdtBatch(IHdtFrameCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        Codec = codec;
    }

    public IHdtFrameCodec Codec { get; }

    /// <summary>Executor side: the items in order.</summary>
    public IReadOnlyList<IHdtBatchItem> Items => _items;

    /// <summary>True after <see cref="MarkExecuted"/>: the batch has run, or tried to; it does not run again.</summary>
    public bool IsExecuted { get; private set; }

    /// <summary>Queues a command; <paramref name="cores"/> defaults to all cores of the CPU.</summary>
    public HdtCommand Command(HdtCommandCode command, ulong value, CoreSelection? cores = null, HdtAnswer answer = HdtAnswer.Pipelined)
    {
        RequireOpen();
        var selection = cores ?? CoreSelection.All;
        if (!Codec.CanEncode((byte)command))
            throw new ArgumentOutOfRangeException(nameof(command), $"command 0x{(byte)command:X2} is not encodable in a {Codec.Name}-bit frame");

        if (!Codec.CanAddress(selection))
            throw new ArgumentException($"{selection} is not addressable in a {Codec.Name}-bit frame", nameof(cores));

        return Add(new HdtCommand(command, value, selection, answer));
    }

    public void Idle(TimeSpan duration)
    {
        RequireOpen();
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        Add(new HdtIdle(duration));
    }

    /// <summary>Sets (true) or releases the debug request of the CPU: asserted, it halts the CPU.</summary>
    public void DebugRequest(bool asserted)
    {
        RequireOpen();
        Add(new HdtDebugRequest(asserted));
    }

    /// <summary>Sets (true) or releases the system reset of the board; the link must have one.</summary>
    public void SystemReset(bool asserted)
    {
        RequireOpen();
        Add(new HdtSystemReset(asserted));
    }

    /// <summary>Reads the debug ready of the CPU: true while it is halted.</summary>
    public HdtReadDebugReady ReadDebugReady()
    {
        RequireOpen();

        return Add(new HdtReadDebugReady());
    }

    /// <summary>The CPU is in HDT from here on: it takes frames.</summary>
    public void Enter()
    {
        RequireOpen();
        Add(new HdtEnter());
    }

    /// <summary>The CPU is out of HDT from here on: it takes no frames.</summary>
    public void Leave()
    {
        RequireOpen();
        Add(new HdtLeave());
    }

    /// <summary>Brings the delivery into a known state; a JTAG link resets the TAP.</summary>
    public void Resync()
    {
        RequireOpen();
        Add(new HdtResync());
    }

    /// <summary>Executor side: called by the link once it has run the batch, also when it failed.</summary>
    public void MarkExecuted() => IsExecuted = true;

    private T Add<T>(T item)
        where T : IHdtBatchItem
    {
        _items.Add(item);

        return item;
    }

    private void RequireOpen()
    {
        if (IsExecuted)
            throw new InvalidOperationException("the batch has already run");
    }
}
