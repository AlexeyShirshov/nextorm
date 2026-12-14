using Npgsql;

namespace NextORM.LINQPad;

/// <summary>
/// Reads the user-table schema of one PostgreSQL schema from the catalog. This is the
/// single schema source for both the Schema Explorer items and the generated dynamic
/// context (which map onto the shared internal table model), so the two cannot drift.
/// </summary>
internal static class PostgresSchemaReader
{
    /// <summary>Reads every base table of the schema and its columns, in name order.</summary>
    /// <param name="connectionString">A PostgreSQL (Npgsql) connection string.</param>
    /// <param name="schema">The schema to read (<c>public</c> by default).</param>
    /// <returns>The tables in name order, with primary-key ordinals and foreign keys.</returns>
    internal static IReadOnlyList<SqliteTableModel> Read(string connectionString, string? schema)
    {
        var effectiveSchema = string.IsNullOrWhiteSpace(schema) ? NextormConnectionConfig.DefaultPostgresSchema : schema.Trim();
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();

        var primaryKeys = new Dictionary<(string Table, string Column), int>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT kcu.table_name, kcu.column_name, kcu.ordinal_position
                FROM information_schema.table_constraints tc
                JOIN information_schema.key_column_usage kcu
                  ON tc.constraint_name = kcu.constraint_name AND tc.constraint_schema = kcu.table_schema
                WHERE tc.constraint_schema = @p1 AND tc.table_schema = @p1 AND tc.constraint_type = 'PRIMARY KEY'
                """;
            command.Parameters.AddWithValue("p1", effectiveSchema);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                primaryKeys[(reader.GetString(0), reader.GetString(1))] = reader.GetInt32(2);
        }

        var foreignKeys = new Dictionary<string, List<SqliteForeignKeyModel>>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT kcu.table_name, kcu.column_name, ccu.table_name, ccu.column_name
                FROM information_schema.table_constraints tc
                JOIN information_schema.key_column_usage kcu
                  ON tc.constraint_name = kcu.constraint_name AND tc.constraint_schema = kcu.table_schema
                JOIN information_schema.constraint_column_usage ccu
                  ON tc.constraint_name = ccu.constraint_name AND tc.constraint_schema = ccu.table_schema
                WHERE tc.constraint_schema = @p1 AND tc.table_schema = @p1 AND tc.constraint_type = 'FOREIGN KEY'
                ORDER BY kcu.table_name, kcu.ordinal_position
                """;
            command.Parameters.AddWithValue("p1", effectiveSchema);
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
                SELECT c.table_name, c.column_name, c.data_type, c.is_nullable
                FROM information_schema.columns c
                JOIN information_schema.tables t
                  ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                WHERE c.table_schema = @p1
                ORDER BY c.table_name, c.ordinal_position
                """;
            command.Parameters.AddWithValue("p1", effectiveSchema);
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
