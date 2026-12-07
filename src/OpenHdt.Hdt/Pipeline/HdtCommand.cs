using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Pipeline;

/// <summary>A command in an <see cref="HdtBatch"/>; its answer is readable after the batch has run.</summary>
public sealed class HdtCommand : IHdtBatchItem
{
    private HdtResponse? _response;

    internal HdtCommand(HdtCommandCode command, ulong value, CoreSelection cores, HdtAnswer answer)
    {
        Command = command;
        Value = value;
        Cores = cores;
        Answer = answer;
    }

    public HdtCommandCode Command { get; }

    public ulong Value { get; }

    public CoreSelection Cores { get; }

    public HdtAnswer Answer { get; }

    public bool HasResponse => _response is not null;

    /// <summary>The decoded answer; always ready once set, a batch throws on an answer that is not.</summary>
    public HdtResponse Response => _response ?? throw new InvalidOperationException(
        Answer == HdtAnswer.None ? "the command has no answer" : "the batch has not run, or failed before this answer");

    public ulong Data => Response.Data;

    /// <summary>Executor side: the link sets the answer once it is ready.</summary>
    public void SetResponse(HdtResponse response) => _response = response;

    public override string ToString() => $"0x{(byte)Command:X2} 0x{Value:X} {Cores}";
}
