using MySqlConnector;

namespace NextORM.LINQPad;

/// <summary>
/// Reads the user-table schema of the database named by the connection string from
/// <c>information_schema</c>. One reader serves both MySQL and MariaDB: both speak the
/// MySqlConnector wire protocol for connections, and their catalogs answer these queries
/// the same way (the provider difference lives in the dialect/context, not the catalog
/// shape read here). This is one schema source for both the Schema Explorer items and
/// the generated dynamic context (which map onto the shared internal table model), so
/// the two cannot drift.
/// </summary>
internal static class MySqlSchemaReader
{
    /// <summary>Reads every base table of the connection's database and its columns, in name order.</summary>
    /// <param name="connectionString">A MySQL or MariaDB (MySqlConnector) connection string.</param>
    /// <returns>The tables in name order, with primary-key ordinals and foreign keys.</returns>
    internal static IReadOnlyList<SqliteTableModel> Read(string connectionString)
    {
        var builder = new MySqlConnectionStringBuilder(connectionString);
        var database = builder.Database;
        if (string.IsNullOrWhiteSpace(database))
            throw new ArgumentException("The MySQL-family connection string has no 'Database' entry.", nameof(connectionString));

        using var connection = new MySqlConnection(connectionString);
        connection.Open();

        var primaryKeys = new Dictionary<(string Table, string Column), int>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT table_name, column_name, ordinal_position
                FROM information_schema.key_column_usage
                WHERE table_schema = @p1 AND constraint_name = 'PRIMARY'
                """;
            command.Parameters.AddWithValue("p1", database);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                primaryKeys[(reader.GetString(0), reader.GetString(1))] = reader.GetInt32(2);
        }

        var foreignKeys = new Dictionary<string, List<SqliteForeignKeyModel>>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT table_name, column_name, referenced_table_name, referenced_column_name
                FROM information_schema.key_column_usage
                WHERE table_schema = @p1 AND referenced_table_name IS NOT NULL
                ORDER BY table_name, ordinal_position
                """;
            command.Parameters.AddWithValue("p1", database);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var table = reader.GetString(0);
                if (!foreignKeys.TryGetValue(table, out var list))
                    foreignKeys[table] = list = [];
                list.Add(new SqliteForeignKeyModel(reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            }
        }

        var tableOrder = new List<string>();
        var columnsByTable = new Dictionary<string, List<SqliteColumnModel>>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT c.table_name, c.column_name, c.column_type, c.is_nullable
                FROM information_schema.columns c
                JOIN information_schema.tables t
                  ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                WHERE c.table_schema = @p1
                ORDER BY c.table_name, c.ordinal_position
                """;
            command.Parameters.AddWithValue("p1", database);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var table = reader.GetString(0);
                var column = reader.GetString(1);
                var declaredType = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                var notNull = !reader.IsDBNull(3) && string.Equals(reader.GetString(3), "NO", StringComparison.OrdinalIgnoreCase);
                var pkOrdinal = primaryKeys.TryGetValue((table, column), out var ordinal) ? ordinal : 0;

                if (!columnsByTable.TryGetValue(table, out var columns))
                {
                    columnsByTable[table] = columns = [];
                    tableOrder.Add(table);
                }

                columns.Add(new SqliteColumnModel(column, declaredType, notNull, pkOrdinal));
            }
        }

        var result = new List<SqliteTableModel>(tableOrder.Count);
        foreach (var table in tableOrder)
        {
            foreignKeys.TryGetValue(table, out var fks);
            result.Add(new SqliteTableModel(table, columnsByTable[table])
            {
                ForeignKeys = fks ?? [],
            });
        }

        return result;
    }
}
