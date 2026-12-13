using Microsoft.Data.Sqlite;

namespace NextORM.LINQPad;

/// <summary>One column of a SQLite table, as reported by <c>PRAGMA table_info</c>.</summary>
internal sealed record SqliteColumnModel(string Name, string DeclaredType, bool NotNull, int PrimaryKeyOrdinal);

/// <summary>One user table of a SQLite database with its columns.</summary>
internal sealed record SqliteTableModel(string Name, IReadOnlyList<SqliteColumnModel> Columns);

/// <summary>
/// Reads the user-table schema of a real SQLite database. This is the single schema source for
/// both the Schema Explorer items and the generated dynamic context, so the two cannot drift.
/// </summary>
internal static class SqliteSchemaReader
{
    /// <summary>Reads every user table (excluding <c>sqlite_%</c> internals) and its columns.</summary>
    /// <param name="connectionStringOrPath">A SQLite connection string or database file path.</param>
    /// <returns>The tables in name order.</returns>
    internal static IReadOnlyList<SqliteTableModel> Read(string connectionStringOrPath)
    {
        var path = NextormConnectionConfig.ExtractDataSource(connectionStringOrPath);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                tables.Add(reader.GetString(0));
        }

        var result = new List<SqliteTableModel>(tables.Count);
        foreach (var table in tables)
        {
            var columns = new List<SqliteColumnModel>();
            using var command = connection.CreateCommand();
            // Table names come from sqlite_master itself; quote-escape embedded quotes anyway.
            command.CommandText = $"PRAGMA table_info(\"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\")";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                columns.Add(new SqliteColumnModel(
                    reader.GetString(1),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    reader.GetInt32(3) != 0,
                    reader.GetInt32(5)));
            }

            result.Add(new SqliteTableModel(table, columns));
        }

        return result;
    }
}
