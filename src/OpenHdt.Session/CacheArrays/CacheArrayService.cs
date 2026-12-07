using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Cores;

namespace OpenHdt.Session.CacheArrays;

/// <summary>
/// Through the MSRs of the CPU of the lease, not the combinations of the register service: the order of the parts is
/// the generation's (high first on K7 as checked on the board, low first on K8 as HDT 9 does), not that of the register
/// service. The arrays are each core's own (BH_E4/E9, 2026-11-28) [H]; the size of L2 is read through core 0.
/// </summary>
internal sealed class CacheArrayService : ICacheArrayService
{
    // a line of L2 is 64 bytes on K7 and K8
    private const int LineBytes = 64;

    private readonly Func<CoreSelection, IHdtCpu> _cpus;
    private readonly CoreRoster _roster;
    private readonly CacheArrayPartOrder _order;
    private readonly IL2CacheSizeReader? _l2;
    private readonly HashSet<string> _l2Arrays = new(StringComparer.OrdinalIgnoreCase);
    private readonly OrderedDictionary<string, (CacheArray Array, CacheArrayEntry Entry)> _arrays = new(StringComparer.OrdinalIgnoreCase);

    // the size of L2 does not change while the CPU is the same one: read once for the session
    private int? _l2KiB;

    public CacheArrayService(Func<CoreSelection, IHdtCpu> cpus, CoreRoster roster, RegisterSetContent set, CacheArrayPartOrder order,
        IL2CacheSizeReader? l2)
    {
        _cpus = cpus;
        _roster = roster;
        _order = order;
        _l2 = l2;
        if (l2 is not null)
            _l2Arrays.UnionWith(l2.Arrays);

        foreach (var entry in set.CacheArrays)
            _arrays.TryAdd(entry.Name, (Describe(entry, _l2Arrays.Contains(entry.Name)), entry));

        _l2Arrays.IntersectWith(_arrays.Keys);
    }

    public IReadOnlyList<CacheArray> List() => [.. _arrays.Values.Select(a => a.Array)];

    public CacheArray Find(string name) => Get(name).Array;

    public async ValueTask<BitString> ReadAsync(string array, CacheElement element, CoreSelection? cores = null, CancellationToken ct = default)
    {
        var cpu = _cpus(await _roster.OneAsync(cores, ct));
        await SizeL2Async(array, ct);
        var (description, entry) = Get(array);
        var select = Select(description, entry, element, write: false, keepCheckBits: false);
        var data = Parts(entry.Data);

        await cpu.WriteMsrAsync(select.Number, select.Value, ct);

        var parts = new BitString[data.Count];
        foreach (int i in Order(data.Count))
        {
            ulong value = await cpu.ReadMsrAsync((uint)data[i].Address, ct);
            parts[i] = BitString.FromUInt128(value & Mask(data[i].Bits), data[i].Bits);
        }

        // the first part is the high one, Concat puts its first argument low
        Array.Reverse(parts);

        return BitString.Concat(parts);
    }

    public async ValueTask WriteAsync(string array, CacheElement element, BitString value, bool keepCheckBits = false,
        CoreSelection? cores = null, CancellationToken ct = default)
    {
        var cpu = _cpus(await _roster.OneOrAllAsync(cores, ct));
        await SizeL2Async(array, ct);
        var (description, entry) = Get(array);
        if (value.Length != description.DataBits)
            throw new ArgumentException($"{description.Name} takes {description.DataBits} bits, not {value.Length}", nameof(value));

        var select = Select(description, entry, element, write: true, keepCheckBits);
        var data = Parts(entry.Data);

        // where each part starts in the value: the first part of the database is the high one
        var starts = new int[data.Count];
        int at = description.DataBits;
        for (int i = 0; i < data.Count; i++)
        {
            at -= data[i].Bits;
            starts[i] = at;
        }

        foreach (int i in Order(data.Count))
            await cpu.WriteMsrAsync((uint)data[i].Address, value.Slice(starts[i], data[i].Bits).ToUInt64(), ct);

        // the select with W = 1 is what makes the CPU take the data (CacheArray.Write of HDT 7)
        await cpu.WriteMsrAsync(select.Number, select.Value, ct);
    }

    /// <summary>
    /// On the first access to an array sized by L2, reads the size of L2 and gives every such array its number of sets.
    /// A size that does not fit the field Index is refused and not remembered: the decoding is wrong for this CPU.
    /// </summary>
    private async ValueTask SizeL2Async(string array, CancellationToken ct)
    {
        if (_l2 is null || _l2KiB is not null || !_l2Arrays.Contains(array))
            return;

        int kib = await _l2.ReadKiBAsync(_cpus(CoreSelection.Single(0)), ct);

        var sized = new List<(string Name, CacheArray Array, CacheArrayEntry Entry)>();
        foreach (string name in _l2Arrays)
        {
            var (description, entry) = _arrays[name];
            int fieldIndexes = Count(description.AddressFields, "Index");
            long bytesPerSet = (long)LineBytes * description.Ways;
            long sets = kib * 1024L / bytesPerSet;
            if (kib * 1024L % bytesPerSet != 0 || sets <= 0 || sets > fieldIndexes)
                throw new InvalidOperationException(
                    $"{description.Name}: an L2 of {kib} KiB in {description.Ways} ways makes {kib * 1024.0 / bytesPerSet} sets, the field Index holds {fieldIndexes}");

            sized.Add((name, description with { Indexes = (int)sets }, entry));
        }

        foreach (var (name, description, entry) in sized)
            _arrays[name] = (description, entry);

        _l2KiB = kib;
    }

    /// <summary>The places of the parts in the database, in the order they go to and from the CPU.</summary>
    private IEnumerable<int> Order(int count) =>
        _order == CacheArrayPartOrder.HighFirst ? Enumerable.Range(0, count) : Enumerable.Range(0, count).Reverse();

    private (CacheArray Array, CacheArrayEntry Entry) Get(string name) =>
        _arrays.TryGetValue(name, out var array) ? array : throw new KeyNotFoundException($"no cache array {name}");

    /// <param name="sizedByL2">Its number of indexes comes from the size of L2 later; until then the field gives it.</param>
    private static CacheArray Describe(CacheArrayEntry entry, bool sizedByL2)
    {
        var address = Fields(entry.Address);

        return new CacheArray(
            entry.Name,
            entry.ArrayId,
            Count(address, "WAY"),
            sizedByL2 ? Count(address, "Index") : entry.Indexes ?? Count(address, "Index"),
            Count(address, "Bank"),
            entry.Data.Bits,
            address,
            Fields(entry.Data),
            CheckBitsFields(address).Count > 0);
    }

    private static (uint Number, ulong Value) Select(CacheArray array, CacheArrayEntry entry, CacheElement element, bool write, bool keepCheckBits)
    {
        Require(element.Way, array.Ways, "way", array);
        Require(element.Index, array.Indexes, "index", array);
        Require(element.Bank, array.Banks, "bank", array);

        var fields = array.AddressFields;
        ulong value = Put(0, Field(fields, "ArrayID"), (ulong)array.ArrayId, array);
        value = Put(value, Field(fields, "WAY"), (ulong)element.Way, array);
        value = Put(value, Field(fields, "Index"), (ulong)element.Index, array);
        value = Put(value, Field(fields, "Bank"), (ulong)element.Bank, array);
        if (write)
            value = Put(value, Field(fields, "W") ?? throw new InvalidOperationException($"{array.Name}: the address register has no field W"), 1, array);

        if (keepCheckBits)
        {
            var checkBits = CheckBitsFields(fields);
            if (checkBits.Count == 0)
                throw new ArgumentException($"{array.Name} has no SP or SE: the CPU always computes its check bits", nameof(keepCheckBits));

            foreach (var field in checkBits)
                value = Put(value, field, 1, array);
        }

        var parts = Parts(entry.Address);
        if (parts.Count != 1)
            throw new InvalidOperationException($"{array.Name}: the address register has {parts.Count} parts, one expected");

        return ((uint)parts[0].Address, value);
    }

    private static IReadOnlyList<RegisterEntry> Parts(CombinationEntry combination)
    {
        int sum = combination.Parts.Sum(p => p.Bits);
        if (sum != combination.Bits)
            throw new InvalidOperationException($"Combination:{combination.Name} is {combination.Bits} bits, its parts {sum}");

        var other = combination.Parts.FirstOrDefault(p => p.Space != RegisterSpace.Msr || p.Bits > 64);
        if (other is not null)
            throw new InvalidOperationException($"Combination:{combination.Name}: part {other.Name} is not an MSR of up to 64 bits");

        return combination.Parts;
    }

    private static IReadOnlyList<FieldEntry> Fields(CombinationEntry combination) => combination.FieldSet?.Fields ?? [];

    private static FieldEntry? Field(IReadOnlyList<FieldEntry> fields, string name) =>
        fields.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // SP in the L1 arrays and the tag of L2 on K7, SE in the data of L2 of K7 (works as SP there, 2026-11-18) [H]; L2 of
    // K8 has both, bits 29 and 30 [S]: keeping the check bits sets every one of them
    private static List<FieldEntry> CheckBitsFields(IReadOnlyList<FieldEntry> fields) =>
        [.. new[] { Field(fields, "SP"), Field(fields, "SE") }.OfType<FieldEntry>()];

    private static int Count(IReadOnlyList<FieldEntry> fields, string name) =>
        Field(fields, name) is { } field ? 1 << (field.Hi - field.Lo + 1) : 1;

    private static ulong Put(ulong select, FieldEntry? field, ulong value, CacheArray array)
    {
        if (field is null)
            return select;

        int width = field.Hi - field.Lo + 1;
        if (value > Mask(width))
            throw new InvalidOperationException($"{array.Name}: {value:X} does not fit the field {field.Name} of {width} bits");

        return select | value << field.Lo;
    }

    private static void Require(int value, int count, string what, CacheArray array)
    {
        if (value < 0 || value >= count)
            throw new ArgumentOutOfRangeException(what, $"{array.Name}: {what} {value} is out of 0..{count - 1}");
    }

    private static ulong Mask(int bits) => bits >= 64 ? ulong.MaxValue : (1UL << bits) - 1;
}
