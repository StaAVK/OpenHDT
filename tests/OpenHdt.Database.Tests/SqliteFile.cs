using Microsoft.Data.Sqlite;

namespace OpenHdt.Database.Tests;

/// <summary>Plain SQL against a database file, to look at what the writer left or to spoil it on purpose.</summary>
internal static class SqliteFile
{
    /// <returns>The first column of the first row; null for SQL NULL or no row.</returns>
    public static object? Scalar(string path, string sql)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        object? value = command.ExecuteScalar();

        return value is DBNull ? null : value;
    }

    public static void Execute(string path, string sql)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string path)
    {
        // a pooled connection keeps the file open and the temporary directory cannot be removed
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();

        return connection;
    }
}
