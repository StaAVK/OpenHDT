namespace OpenHdt.Database.Model;

/// <summary>
/// Everything a CPU has, computed by the converter for its revision. Every reference inside points at an entry
/// of the same set. CPUs with equal sets share one instance, and the database keeps it once. A register is looked up
/// by name within its space, case aside.
/// </summary>
public sealed class RegisterSetContent
{
    // built on first use, once the lists are complete: EF Core fills them after the constructor
    private readonly Lazy<Lookups> _lookups;

    private readonly List<RegisterEntry> _registers = [];

    private readonly List<FieldSetEntry> _fieldSets = [];

    private readonly List<CombinationEntry> _combinations = [];

    private readonly List<CompoundEntry> _compounds = [];

    private readonly List<CacheArrayEntry> _cacheArrays = [];

    public RegisterSetContent(
        IReadOnlyList<RegisterEntry> registers,
        IReadOnlyList<FieldSetEntry> fieldSets,
        IReadOnlyList<CombinationEntry> combinations,
        IReadOnlyList<CompoundEntry> compounds,
        IReadOnlyList<CacheArrayEntry> cacheArrays)
    {
        _registers.AddRange(registers);
        _fieldSets.AddRange(fieldSets);
        _combinations.AddRange(combinations);
        _compounds.AddRange(compounds);
        _cacheArrays.AddRange(cacheArrays);
        _lookups = new Lazy<Lookups>(() => new Lookups(this));
    }

    // for EF Core when it materializes a row
    private RegisterSetContent()
    {
        _lookups = new Lazy<Lookups>(() => new Lookups(this));
    }

    public IReadOnlyList<RegisterEntry> Registers => _registers;

    public IReadOnlyList<FieldSetEntry> FieldSets => _fieldSets;

    public IReadOnlyList<CombinationEntry> Combinations => _combinations;

    public IReadOnlyList<CompoundEntry> Compounds => _compounds;

    public IReadOnlyList<CacheArrayEntry> CacheArrays => _cacheArrays;

    /// <summary>The register of this name in the space, case aside.</summary>
    /// <exception cref="KeyNotFoundException">No such register.</exception>
    /// <exception cref="InvalidDataException">The set breaks a rule of the lookup; see <see cref="FindOrDefault"/>.</exception>
    public RegisterEntry Find(RegisterSpace space, string name) =>
        FindOrDefault(space, name) ?? throw new KeyNotFoundException($"no register {space}:{name}");

    /// <summary>The register of this name in the space, case aside; null when there is none.</summary>
    /// <exception cref="InvalidDataException">Two names of one space differ only in case, or a register is a copy of
    /// two compounds.</exception>
    public RegisterEntry? FindOrDefault(RegisterSpace space, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return _lookups.Value.Names.GetValueOrDefault((space, name));
    }

    /// <summary>
    /// The compound that writes the register among its copies, with the MISC after the writes; null for a register
    /// without copies.
    /// </summary>
    /// <exception cref="InvalidDataException">The set breaks a rule of the lookup; see <see cref="FindOrDefault"/>.</exception>
    public CompoundEntry? CompoundOf(RegisterEntry register)
    {
        ArgumentNullException.ThrowIfNull(register);

        return _lookups.Value.Compounds.GetValueOrDefault(register);
    }

    private sealed class Lookups
    {
        public Lookups(RegisterSetContent set)
        {
            foreach (var register in set.Registers)
            {
                if (!Names.TryAdd((register.Space, register.Name), register))
                    throw new InvalidDataException($"{register}: names of one space differ only in case");
            }

            foreach (var compound in set.Compounds)
            {
                foreach (var copy in compound.Writes)
                {
                    if (!Compounds.TryAdd(copy, compound))
                        throw new InvalidDataException($"{copy} is a copy of {Compounds[copy].Name} and of {compound.Name}");
                }
            }
        }

        public Dictionary<(RegisterSpace Space, string Name), RegisterEntry> Names { get; } = new(new NameComparer());

        public Dictionary<RegisterEntry, CompoundEntry> Compounds { get; } = new(ReferenceEqualityComparer.Instance);
    }

    private sealed class NameComparer : IEqualityComparer<(RegisterSpace Space, string Name)>
    {
        public bool Equals((RegisterSpace Space, string Name) x, (RegisterSpace Space, string Name) y) =>
            x.Space == y.Space && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((RegisterSpace Space, string Name) key) =>
            HashCode.Combine(key.Space, StringComparer.OrdinalIgnoreCase.GetHashCode(key.Name));
    }
}
