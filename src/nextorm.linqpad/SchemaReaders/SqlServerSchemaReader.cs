using Microsoft.Data.SqlClient;

namespace NextORM.LINQPad;

/// <summary>
/// Reads the user-table schema of one SQL Server schema from <c>information_schema</c>.
/// This is one schema source for both the Schema Explorer items and the generated dynamic
/// context (which map onto the shared internal table model), so the two cannot drift.
/// </summary>
internal static class SqlServerSchemaReader
{
    /// <summary>Reads every base table of the schema and its columns, in name order.</summary>
    /// <param name="connectionString">A SQL Server (SqlClient) connection string.</param>
    /// <param name="schema">The schema to read (<c>dbo</c> by default).</param>
    /// <returns>The tables in name order, with primary-key ordinals and foreign keys.</returns>
    internal static IReadOnlyList<SqliteTableModel> Read(string connectionString, string? schema)
    {
        var effectiveSchema = string.IsNullOrWhiteSpace(schema) ? NextormConnectionConfig.DefaultSqlServerSchema : schema.Trim();
        using var connection = new SqlConnection(connectionString);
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
            // sys.foreign_key_columns pairs referencing/referenced columns by
            // constraint_column_id; information_schema.constraint_column_usage has no
            // ordinal_position column on SQL Server, so it cannot pair composite FK columns.
            command.CommandText = """
                SELECT parent.name, parent_col.name, referenced.name, referenced_col.name
                FROM sys.foreign_keys fk
                JOIN sys.tables parent ON parent.object_id = fk.parent_object_id
                JOIN sys.tables referenced ON referenced.object_id = fk.referenced_object_id
                JOIN sys.schemas parent_schema ON parent_schema.schema_id = parent.schema_id
                JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
                JOIN sys.columns parent_col ON parent_col.object_id = parent.object_id AND parent_col.column_id = fkc.parent_column_id
                JOIN sys.columns referenced_col ON referenced_col.object_id = referenced.object_id AND referenced_col.column_id = fkc.referenced_column_id
                WHERE parent_schema.name = @p1
                ORDER BY parent.name, fkc.constraint_column_id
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
