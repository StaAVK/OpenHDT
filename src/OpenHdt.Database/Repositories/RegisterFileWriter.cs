using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenHdt.Database.Mapping;
using OpenHdt.Database.Model;
using OpenHdt.Database.Schema;

namespace OpenHdt.Database.Repositories;

/// <summary>
/// Builds a database in a new file for <see cref="RegisterRepository.Create(string, IReadOnlyList{DatabaseContent})"/>.
/// The file is built next to the target and moved over it only when complete, so a failed conversion never leaves half
/// a database.
/// </summary>
internal static class RegisterFileWriter
{
    /// <exception cref="ArgumentException">A content breaks a rule of the model, or two of them hold the same IDCODE and
    /// mask.</exception>
    public static void Write(string path, IReadOnlyList<DatabaseContent> contents)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.Count == 0)
            throw new ArgumentException("nothing to write", nameof(contents));

        var keys = new HashSet<(uint, uint)>();
        foreach (var content in contents)
        {
            Validate(content);
            foreach (var cpu in content.Cpus)
            {
                if (!keys.Add((cpu.Idcode, cpu.IdcodeMask)))
                    throw new ArgumentException($"CPU {cpu.Name}: IDCODE {cpu.Idcode:X8} under mask {cpu.IdcodeMask:X8} is written twice", nameof(contents));
            }
        }

        string temporary = path + ".tmp";
        File.Delete(temporary);
        try
        {
            WriteFile(temporary, contents);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    private static void Validate(DatabaseContent content)
    {
        foreach (var cpu in content.Cpus)
        {
            if ((cpu.Idcode & ~cpu.IdcodeMask) != 0)
                throw new ArgumentException($"CPU {cpu.Name}: IDCODE {cpu.Idcode:X8} has bits outside mask {cpu.IdcodeMask:X8}", nameof(content));

            if (!RegisterDatabaseSchema.FrameWidths.Contains(cpu.FrameBits))
                throw new ArgumentException($"CPU {cpu.Name}: frame of {cpu.FrameBits} bits is not an HDT frame width", nameof(content));

            if (cpu.IrBits is < 1 or > 32)
                throw new ArgumentException($"CPU {cpu.Name}: IR of {cpu.IrBits} bits is not 1 to 32", nameof(content));

            if (cpu.Family <= 0)
                throw new ArgumentException($"CPU {cpu.Name}: family {cpu.Family} is not positive", nameof(content));

            ValidateSet(cpu.Set, cpu.Name);
        }
    }

    private static void ValidateSet(RegisterSetContent set, string cpuName)
    {
        var fieldSets = new HashSet<FieldSetEntry>(set.FieldSets, ReferenceEqualityComparer.Instance);
        var registers = new HashSet<RegisterEntry>(set.Registers, ReferenceEqualityComparer.Instance);
        var combinations = new HashSet<CombinationEntry>(set.Combinations, ReferenceEqualityComparer.Instance);

        void RequireFieldSet(FieldSetEntry? fieldSet, string owner)
        {
            if (fieldSet is not null && !fieldSets.Contains(fieldSet))
                throw new ArgumentException($"CPU {cpuName}: the fields of {owner} are not in its set");
        }

        void RequireRegister(RegisterEntry register, string owner)
        {
            if (!registers.Contains(register))
                throw new ArgumentException($"CPU {cpuName}: {owner} refers to register {register.Name} outside its set");
        }

        foreach (var register in set.Registers)
            RequireFieldSet(register.FieldSet, register.Name);

        foreach (var combination in set.Combinations)
        {
            RequireFieldSet(combination.FieldSet, combination.Name);
            foreach (var part in combination.Parts)
                RequireRegister(part, combination.Name);
        }

        foreach (var compound in set.Compounds)
        {
            RequireFieldSet(compound.FieldSet, compound.Name);
            RequireRegister(compound.Read, compound.Name);
            foreach (var write in compound.Writes)
                RequireRegister(write, compound.Name);
        }

        foreach (var array in set.CacheArrays)
        {
            if (!combinations.Contains(array.Address) || !combinations.Contains(array.Data))
                throw new ArgumentException($"CPU {cpuName}: cache array {array.Name} refers to a register outside its set");

            if (array.Indexes is <= 0)
                throw new ArgumentException($"CPU {cpuName}: cache array {array.Name} has {array.Indexes} indexes");
        }
    }

    private static void WriteFile(string path, IReadOnlyList<DatabaseContent> contents)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            // a pooled connection keeps the file open and the move over the target fails
            Pooling = false,
        };

        using var connection = new SqliteConnection(connectionString.ToString());
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var context = RegisterDatabaseContext.Over(connection);
        context.Database.UseTransaction(transaction);

        RegisterDatabaseSchema.Create(context.Database);

        var keys = new KeyNumbers(context);
        foreach (var content in contents)
            WriteContent(context, keys, content);

        context.SaveChanges();
        transaction.Commit();
    }

    private static void WriteContent(RegisterDatabaseContext context, KeyNumbers keys, DatabaseContent content)
    {
        // each content keeps a source row of its own, even when two contents hold one SourceInfo
        var given = content.Source;
        var source = new SourceInfo(given.Tool, given.File, given.Sha256, given.Converter, given.ConvertedAt);
        context.Add(source);
        long sourceId = keys.Number(source);

        foreach (var cpu in content.Cpus)
        {
            context.Add(cpu);
            // CPUs have no reference to their source: the key goes to them by hand
            context.Entry(cpu).Property<long>(CpuEntryConfiguration.SourceId).CurrentValue = sourceId;
            keys.NumberSet(cpu.Set);
        }
    }

    /// <summary>
    /// Gives tracked entries their keys in the order of the lists. The reader orders by key, and EF Core inserts rows
    /// of one table in an order of its own: the parts of a sample set came back as HIGH_ALIAS before LOW (2026-11-26).
    /// </summary>
    private sealed class KeyNumbers(RegisterDatabaseContext context)
    {
        private readonly Dictionary<Type, long> _last = [];

        // a set shared by CPUs is one tracked instance: it goes in, and gets its keys, once
        private readonly HashSet<RegisterSetContent> _sets = new(ReferenceEqualityComparer.Instance);

        public long Number(object entity)
        {
            long key = _last.GetValueOrDefault(entity.GetType()) + 1;
            _last[entity.GetType()] = key;
            context.Entry(entity).Property(RegisterDatabaseContext.Id).CurrentValue = key;

            return key;
        }

        public void NumberSet(RegisterSetContent set)
        {
            if (!_sets.Add(set))
                return;

            Number(set);
            foreach (var fieldSet in set.FieldSets)
            {
                Number(fieldSet);
                foreach (var field in fieldSet.Fields)
                {
                    Number(field);
                    foreach (var value in field.Values)
                        Number(value);
                }
            }

            NumberAll(set.Registers);
            NumberAll(set.Combinations);
            NumberAll(set.Compounds);
            NumberAll(set.CacheArrays);
        }

        private void NumberAll(IEnumerable<object> entities)
        {
            foreach (var entity in entities)
                Number(entity);
        }
    }
}
