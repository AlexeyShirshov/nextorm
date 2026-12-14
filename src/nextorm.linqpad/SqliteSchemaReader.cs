using Microsoft.Data.Sqlite;

namespace NextORM.LINQPad;

/// <summary>One column of a SQLite table, as reported by <c>PRAGMA table_info</c>.</summary>
internal sealed record SqliteColumnModel(string Name, string DeclaredType, bool NotNull, int PrimaryKeyOrdinal);

/// <summary>
/// One foreign-key relationship of a SQLite table, as reported by
/// <c>PRAGMA foreign_key_list</c>: the dependent column, the referenced table, and
/// the referenced column (resolved to the referenced primary key when the schema
/// declares the relationship without naming the target column).
/// </summary>
internal sealed record SqliteForeignKeyModel(string FromColumn, string ToTable, string ToColumn);

/// <summary>One user table of a SQLite database with its columns and foreign keys.</summary>
internal sealed record SqliteTableModel(string Name, IReadOnlyList<SqliteColumnModel> Columns)
{
    /// <summary>The table's foreign-key relationships (empty when the table declares none).</summary>
    public IReadOnlyList<SqliteForeignKeyModel> ForeignKeys { get; init; } = [];
}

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

            var foreignKeys = new List<SqliteForeignKeyModel>();
            using (var fkCommand = connection.CreateCommand())
            {
                // Table names come from sqlite_master itself; quote-escape embedded quotes anyway.
                fkCommand.CommandText = $"PRAGMA foreign_key_list(\"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\")";
                using var fkReader = fkCommand.ExecuteReader();
                while (fkReader.Read())
                {
                    foreignKeys.Add(new SqliteForeignKeyModel(
                        fkReader.GetString(3),
                        fkReader.GetString(2),
                        fkReader.IsDBNull(4) ? string.Empty : fkReader.GetString(4)));
                }
            }

            result.Add(new SqliteTableModel(table, columns) { ForeignKeys = foreignKeys });
        }

        // A foreign key declared without a target column references the principal
        // table's primary key; resolve it so Explorer labels name the real column.
        for (var i = 0; i < result.Count; i++)
        {
            var unresolved = result[i].ForeignKeys.Where(fk => fk.ToColumn.Length == 0).ToList();
            if (unresolved.Count == 0)
                continue;

            var resolved = result[i].ForeignKeys
                .Select(fk => fk.ToColumn.Length == 0
                    ? fk with { ToColumn = PrimaryKeyColumn(result, fk.ToTable) }
                    : fk)
                .ToList();
            result[i] = result[i] with { ForeignKeys = resolved };
        }

        return result;
    }

    private static string PrimaryKeyColumn(IReadOnlyList<SqliteTableModel> tables, string principalTable)
    {
        var principal = tables.FirstOrDefault(t => string.Equals(t.Name, principalTable, StringComparison.OrdinalIgnoreCase));
        var pk = principal?.Columns
            .Where(c => c.PrimaryKeyOrdinal > 0)
            .OrderBy(c => c.PrimaryKeyOrdinal)
            .FirstOrDefault();
        return pk?.Name ?? string.Empty;
    }
}
