using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Session.Tests.CacheArrays;

/// <summary>
/// Cache arrays behind the MSRs of the model CPU, as seen on the board (2026-10-29) [H]: a write of a
/// select with W = 0 puts the element into the data registers, with W = 1 takes the data registers into the element.
/// The element is the select without W and without the bits of <c>ignored</c> (SP, SE).
/// </summary>
internal sealed class CacheArrayModel
{
    private const int WriteBit = 31;

    private readonly FakeHdtCpu _model;
    private readonly Dictionary<uint, (uint[] Data, ulong Ignored)> _selects = [];
    private readonly HashSet<uint> _logged = [];

    public CacheArrayModel(FakeHdtCpu model)
    {
        _model = model;
        model.MsrWritten = Written;
        model.MsrRead = Read;
    }

    /// <summary>The data dwords of each element: (select MSR, element) → the parts in the order of the data MSRs.</summary>
    public Dictionary<(uint Select, ulong Element), ulong[]> Elements { get; } = [];

    /// <summary>Accesses to the MSRs of the arrays: <c>wr C0012168 80000000</c>, <c>rd C0012169</c>.</summary>
    public List<string> Log { get; } = [];

    public void Add(uint select, uint[] data, params int[] ignoredBits)
    {
        _selects[select] = (data, ignoredBits.Aggregate(0UL, (mask, bit) => mask | 1UL << bit));
        _logged.Add(select);
        _logged.UnionWith(data);
    }

    /// <summary>Logs the accesses to one more MSR, such as the one the size of L2 is read from.</summary>
    public void Watch(uint number) => _logged.Add(number);

    private void Written(uint number, ulong value)
    {
        if (_logged.Contains(number))
            Log.Add($"wr {number:X} {value:X}");

        if (!_selects.TryGetValue(number, out var select))
            return;

        var msr = _model.Cores[0].Msr;
        ulong element = value & ~(1UL << WriteBit | select.Ignored);
        if ((value >> WriteBit & 1) == 1)
        {
            Elements[(number, element)] = [.. select.Data.Select(d => msr.GetValueOrDefault(d))];

            return;
        }

        var parts = Elements.GetValueOrDefault((number, element)) ?? new ulong[select.Data.Length];
        for (int i = 0; i < parts.Length; i++)
            msr[select.Data[i]] = parts[i];
    }

    private ulong? Read(uint number)
    {
        if (_logged.Contains(number))
            Log.Add($"rd {number:X}");

        return null;
    }
}
