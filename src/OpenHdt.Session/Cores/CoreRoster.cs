using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Pci;

namespace OpenHdt.Session.Cores;

/// <summary>
/// The cores of the CPU and the masks the services take: none given is core 0; a read goes to one core, since the
/// broadcast answers with core 0 only [H]; a write goes to one core or to all. Core 0 is always there; the number of
/// cores is read at the first mask above it and kept for the session, the CPU being the same one.
/// </summary>
internal sealed class CoreRoster(IPciService pci, ICoreCountReader? reader)
{
    private int? _count;

    public async ValueTask<int> CountAsync(CancellationToken ct)
    {
        if (_count is { } known)
            return known;

        int count = reader is null ? 1 : await reader.ReadAsync(pci, ct);
        _count = count;

        return count;
    }

    /// <summary>The one core of a read.</summary>
    /// <exception cref="ArgumentException">The mask selects more than one core.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The CPU has no such core.</exception>
    public async ValueTask<CoreSelection> OneAsync(CoreSelection? cores, CancellationToken ct)
    {
        var one = cores ?? CoreSelection.Single(0);
        if (!one.IsSingle)
            throw new ArgumentException($"{one}: a read goes to one core", nameof(cores));

        await RequireAsync(one.Core, ct);

        return one;
    }

    /// <summary>One core or all of them, for a write.</summary>
    /// <exception cref="ArgumentException">The mask is neither one core nor all.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The CPU has no such core.</exception>
    public async ValueTask<CoreSelection> OneOrAllAsync(CoreSelection? cores, CancellationToken ct)
    {
        var selected = cores ?? CoreSelection.Single(0);
        if (selected.IsAll)
            return selected;

        return await OneAsync(selected, ct);
    }

    /// <summary>The numbers of the cores of a mask: every core for all.</summary>
    public async ValueTask<IReadOnlyList<int>> EachAsync(CoreSelection cores, CancellationToken ct)
    {
        if (cores.IsAll)
            return [.. Enumerable.Range(0, await CountAsync(ct))];

        return [(await OneAsync(cores, ct)).Core];
    }

    private async ValueTask RequireAsync(int core, CancellationToken ct)
    {
        if (core == 0)
            return;

        int count = await CountAsync(ct);
        if (core >= count)
            throw new ArgumentOutOfRangeException(nameof(core), $"core {core}: the CPU has {count}");
    }
}
