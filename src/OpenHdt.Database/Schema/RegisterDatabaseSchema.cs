using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OpenHdt.Database.Schema;

/// <summary>
/// The SQLite schema of the register database. The version lives in
/// <c>PRAGMA user_version</c>; a reader refuses any other.
/// </summary>
public static class RegisterDatabaseSchema
{
    public const int Version = 4;

    /// <summary>The HDT frame widths <c>cpu.frame</c> may hold, as the CHECK of the schema says.</summary>
    public static IReadOnlySet<int> FrameWidths { get; } = new HashSet<int> { 38, 74, 78, 80 };

    private const string Ddl = """
        CREATE TABLE source (
            id INTEGER PRIMARY KEY,
            tool TEXT NOT NULL,
            file TEXT NOT NULL,
            sha256 TEXT NOT NULL,
            converter TEXT NOT NULL,
            converted_at TEXT NOT NULL);

        CREATE TABLE register_set (
            id INTEGER PRIMARY KEY);

        CREATE TABLE cpu (
            idcode INTEGER NOT NULL,
            idcode_mask INTEGER NOT NULL,
            name TEXT NOT NULL,
            frame INTEGER NOT NULL CHECK (frame IN (38, 74, 78, 80)),
            ir_bits INTEGER NOT NULL CHECK (ir_bits BETWEEN 1 AND 32),
            family INTEGER NOT NULL CHECK (family > 0),
            set_id INTEGER NOT NULL REFERENCES register_set (id),
            source_id INTEGER NOT NULL REFERENCES source (id),
            PRIMARY KEY (idcode, idcode_mask));

        CREATE TABLE field_set (
            id INTEGER PRIMARY KEY,
            set_id INTEGER NOT NULL REFERENCES register_set (id));

        CREATE TABLE field (
            id INTEGER PRIMARY KEY,
            field_set_id INTEGER NOT NULL REFERENCES field_set (id),
            name TEXT NOT NULL,
            lo INTEGER NOT NULL,
            hi INTEGER NOT NULL,
            access TEXT NOT NULL,
            description TEXT);

        CREATE TABLE field_value (
            id INTEGER PRIMARY KEY,
            field_id INTEGER NOT NULL REFERENCES field (id),
            value INTEGER NOT NULL,
            name TEXT NOT NULL);

        CREATE TABLE register (
            id INTEGER PRIMARY KEY,
            set_id INTEGER NOT NULL REFERENCES register_set (id),
            space TEXT NOT NULL,
            address INTEGER NOT NULL,
            name TEXT NOT NULL,
            bits INTEGER NOT NULL,
            access TEXT NOT NULL,
            description TEXT,
            field_set_id INTEGER REFERENCES field_set (id),
            UNIQUE (set_id, space, name));

        CREATE INDEX register_address ON register (set_id, space, address);

        CREATE TABLE combination (
            id INTEGER PRIMARY KEY,
            set_id INTEGER NOT NULL REFERENCES register_set (id),
            name TEXT NOT NULL,
            bits INTEGER NOT NULL,
            access TEXT NOT NULL,
            description TEXT,
            field_set_id INTEGER REFERENCES field_set (id),
            UNIQUE (set_id, name));

        CREATE TABLE combination_part (
            combination_id INTEGER NOT NULL REFERENCES combination (id),
            position INTEGER NOT NULL,
            register_id INTEGER NOT NULL REFERENCES register (id),
            PRIMARY KEY (combination_id, position));

        CREATE TABLE compound (
            id INTEGER PRIMARY KEY,
            set_id INTEGER NOT NULL REFERENCES register_set (id),
            name TEXT NOT NULL,
            bits INTEGER NOT NULL,
            access TEXT NOT NULL,
            description TEXT,
            field_set_id INTEGER REFERENCES field_set (id),
            read_register_id INTEGER NOT NULL REFERENCES register (id),
            misc INTEGER,
            UNIQUE (set_id, name));

        CREATE TABLE compound_write (
            compound_id INTEGER NOT NULL REFERENCES compound (id),
            position INTEGER NOT NULL,
            register_id INTEGER NOT NULL REFERENCES register (id),
            PRIMARY KEY (compound_id, position));

        CREATE TABLE cache_array (
            id INTEGER PRIMARY KEY,
            set_id INTEGER NOT NULL REFERENCES register_set (id),
            name TEXT NOT NULL,
            array_id INTEGER NOT NULL,
            address_combination_id INTEGER NOT NULL REFERENCES combination (id),
            data_combination_id INTEGER NOT NULL REFERENCES combination (id),
            indexes INTEGER CHECK (indexes > 0),
            UNIQUE (set_id, name));
        """;

    // PRAGMA takes no parameters; the version is a constant, so the text holds nothing from outside
    private static readonly string CreateSql = $"{Ddl}\nPRAGMA user_version = {Version};";

    /// <summary>Creates the tables in an empty database and stamps the version, in the current transaction.</summary>
    internal static void Create(DatabaseFacade database)
    {
        ArgumentNullException.ThrowIfNull(database);

        database.ExecuteSqlRaw(CreateSql);
    }

    /// <summary>The version stamped in the database.</summary>
    internal static int ReadVersion(DatabaseFacade database)
    {
        ArgumentNullException.ThrowIfNull(database);

        // EF Core reads a scalar query from the column named Value
        return database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version").AsEnumerable().Single();
    }
}
