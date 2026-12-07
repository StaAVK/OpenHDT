using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenHdt.Database.Mapping;
using OpenHdt.Database.Model;
using OpenHdt.Database.Schema;

namespace OpenHdt.Database.Repositories;

/// <summary>
/// The register database in memory: CPUs and their register sets, never changed once built. <see cref="Open(string)"/>
/// reads a whole file and closes it; <see cref="Create(string, DatabaseContent)"/> builds a new file. Nothing writes into
/// an existing database: it is edited by hand. The file is small, 13 sets of 82 CPUs (2026-11-26), so reading all of it
/// keeps no connection open and no lifetime to look after.
/// </summary>
public sealed class RegisterRepository : IRegisterRepository
{
    public const string FileName = "registers.db";

    public const string PathVariable = "OPENHDT_DB";

    private readonly CpuEntry[] _cpus;

    /// <summary>CPUs and their sets held as given, for a set made in code.</summary>
    public RegisterRepository(IReadOnlyList<CpuEntry> cpus)
    {
        ArgumentNullException.ThrowIfNull(cpus);

        // the order the file query had: the widest mask value is the narrowest match
        _cpus = [.. cpus.OrderByDescending(c => c.IdcodeMask).ThenBy(c => c.Idcode)];
    }

    /// <summary>
    /// <see cref="PathVariable"/> when set, otherwise <see cref="FileName"/> next to OpenHdt.Database.dll, where the
    /// build puts the database. Not <see cref="AppContext.BaseDirectory"/>: under pythonnet 3.2.1 it is empty
    /// (2026-11-19) [H].
    /// </summary>
    public static string DefaultPath
    {
        get
        {
            string? path = Environment.GetEnvironmentVariable(PathVariable);

            return string.IsNullOrWhiteSpace(path)
                ? Path.Combine(Path.GetDirectoryName(typeof(RegisterRepository).Assembly.Location)!, FileName)
                : path;
        }
    }

    /// <summary>Reads the database at <see cref="DefaultPath"/>.</summary>
    /// <exception cref="FileNotFoundException">No file at <see cref="DefaultPath"/>.</exception>
    /// <exception cref="InvalidDataException">The schema version is not <see cref="RegisterDatabaseSchema.Version"/>, or
    /// the file holds a value the schema does not allow.</exception>
    public static RegisterRepository Open() => Open(DefaultPath);

    /// <summary>Reads every CPU and every set of the file; CPUs of one set share one instance.</summary>
    /// <exception cref="FileNotFoundException">No file at <paramref name="path"/>.</exception>
    /// <exception cref="InvalidDataException">The schema version is not <see cref="RegisterDatabaseSchema.Version"/>, or
    /// the file holds a value the schema does not allow.</exception>
    public static RegisterRepository Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // read-only mode would report a missing file as a generic SQLite error
        if (!File.Exists(path))
            throw new FileNotFoundException("register database not found", path);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            // a pooled connection would keep the file open after the read
            Pooling = false,
        };

        using var connection = new SqliteConnection(connectionString.ToString());
        connection.Open();
        using var context = RegisterDatabaseContext.Over(connection);

        int version = RegisterDatabaseSchema.ReadVersion(context.Database);
        if (version != RegisterDatabaseSchema.Version)
            throw new InvalidDataException($"{path}: register database version {version}, this build reads {RegisterDatabaseSchema.Version}");

        var rows = context.Cpus
            .AsNoTracking()
            .Select(c => new
            {
                c.Idcode,
                c.IdcodeMask,
                c.Name,
                c.FrameBits,
                c.IrBits,
                c.Family,
                SetId = EF.Property<long>(c, RegisterSetContentConfiguration.SetId),
            })
            .ToList();

        var sets = rows.Select(r => r.SetId).Distinct().ToDictionary(id => id, id => RegisterSetLoader.Load(context, id));

        return new RegisterRepository(
            [.. rows.Select(r => new CpuEntry(r.Idcode, r.IdcodeMask, r.Name, r.FrameBits, r.IrBits, r.Family, sets[r.SetId]))]);
    }

    /// <summary>Builds a new database file from one conversion, replacing the file at <paramref name="path"/>.</summary>
    /// <exception cref="ArgumentException">The content breaks a rule of the model: a reference outside its set, a frame
    /// width not in the schema, IDCODE bits outside the mask.</exception>
    public static void Create(string path, DatabaseContent content)
    {
        ArgumentNullException.ThrowIfNull(content);

        Create(path, [content]);
    }

    /// <summary>Several conversions in one new file, each with its source side by side.</summary>
    /// <exception cref="ArgumentException">A content breaks a rule of the model, or two of them hold the same IDCODE and
    /// mask.</exception>
    public static void Create(string path, IReadOnlyList<DatabaseContent> contents) => RegisterFileWriter.Write(path, contents);

    /// <summary>The CPU matching the IDCODE; with several matches the narrowest mask wins.</summary>
    /// <returns>The CPU, or null when none matches.</returns>
    public DatabaseCpu? FindCpu(uint idcode) =>
        Match(idcode) is { } cpu ? new DatabaseCpu(cpu.Idcode, cpu.IdcodeMask, cpu.Name, cpu.FrameBits, cpu.IrBits, cpu.Family) : null;

    /// <summary>The whole register set of the CPU matching the IDCODE, as <see cref="FindCpu"/> picks it.</summary>
    /// <returns>The set, or null when no CPU matches.</returns>
    public RegisterSetContent? LoadSet(uint idcode) => Match(idcode)?.Set;

    private CpuEntry? Match(uint idcode) => _cpus.FirstOrDefault(c => (idcode & c.IdcodeMask) == c.Idcode);
}
