using System.Numerics;

namespace OpenHdt.Hdt.Frames;

/// <summary>
/// The cores of one node a command goes to, a bit per core. Frames can address one core or all of them at once; an
/// arbitrary mask is not encodable.
/// </summary>
public readonly record struct CoreSelection(uint Mask)
{
    public const int MaxCore = 31;

    /// <summary>Every core of the node: a broadcast.</summary>
    public static CoreSelection All { get; } = new(uint.MaxValue);

    public static CoreSelection Single(int core)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(core);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(core, MaxCore);

        return new CoreSelection(1u << core);
    }

    public bool IsAll => Mask == uint.MaxValue;

    public bool IsSingle => BitOperations.IsPow2(Mask);

    /// <summary>The number of the only selected core.</summary>
    public int Core => IsSingle
        ? BitOperations.TrailingZeroCount(Mask)
        : throw new InvalidOperationException($"core selection 0x{Mask:X8} is not a single core");

    public override string ToString() => IsAll ? "all" : IsSingle ? $"core {Core}" : $"0x{Mask:X8}";
}
