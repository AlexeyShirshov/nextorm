using ClickHouse.Driver.ADO;

namespace NextORM.LINQPad;

/// <summary>
/// Reads the table schema of the database named by the connection string from the
/// ClickHouse <c>system</c> catalogs. This is one schema source for both the Schema
/// Explorer items and the generated dynamic context (which map onto the shared internal
/// table model), so the two cannot drift. ClickHouse has no foreign-key constraint
/// catalog: tables simply report no foreign keys, which the explorer and generator
/// already handle as an ordinary empty list.
/// </summary>
internal static class ClickHouseSchemaReader
{
    /// <summary>Reads every table of the connection's database and its columns, in name order.</summary>
    /// <param name="connectionString">A ClickHouse (ClickHouse.Driver) connection string.</param>
    /// <returns>The tables in name order, with primary-key ordinals where the sorting key names plain columns.</returns>
    internal static IReadOnlyList<SqliteTableModel> Read(string connectionString)
    {
        var database = new ClickHouseConnectionStringBuilder(connectionString).Database;
        if (string.IsNullOrWhiteSpace(database))
            database = "default";

        // The ClickHouse ADO driver has no generic bind-parameter form for catalog
        // queries, so the database literal is inlined with single quotes escaped by
        // doubling. The value comes from the caller's own connection string.
        var databaseLiteral = "'" + database.Replace("'", "''", StringComparison.Ordinal) + "'";

        using var connection = new ClickHouseConnection(connectionString);
        connection.Open();

        // ClickHouse "primary key" is the (prefix of the) sorting key expression. When
        // it names plain columns, those columns carry the ordinal; anything else (bare
        // expressions, functions) reports no ordinal rather than guessing.
        var primaryKeyColumns = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT name, primary_key FROM system.tables
                WHERE database = {databaseLiteral} AND is_temporary = 0
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var table = reader.GetString(0);
                var primaryKey = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                var columns = new List<string>();
                foreach (var token in primaryKey.Split(','))
                {
                    var column = token.Trim().Trim('`');
                    if (column.Length > 0 && !column.Contains('(', StringComparison.Ordinal))
                        columns.Add(column);
                }

                if (columns.Count > 0)
                    primaryKeyColumns[table] = columns;
            }
        }

        var tableOrder = new List<string>();
        var columnsByTable = new Dictionary<string, List<SqliteColumnModel>>(StringComparer.Ordinal);
        // Views are excluded by engine: ClickHouse has no system.views catalog (25.8
        // rejects it as an unknown table), while system.tables lists views with a
        // View/MaterializedView engine.
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT c.table, c.name, c.type
                FROM system.columns c
                JOIN system.tables t ON t.database = c.database AND t.name = c.table
                WHERE c.database = {databaseLiteral} AND t.is_temporary = 0
                  AND t.engine NOT LIKE '%View%'
                ORDER BY c.table, c.position
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var table = reader.GetString(0);
                var column = reader.GetString(1);
                var declaredType = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                var notNull = !IsNullableType(declaredType);
                var pkOrdinal = 0;
                if (primaryKeyColumns.TryGetValue(table, out var pkColumns))
                {
                    var pkIndex = pkColumns.IndexOf(column);
                    if (pkIndex >= 0)
                        pkOrdinal = pkIndex + 1;
                }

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
            result.Add(new SqliteTableModel(table, columnsByTable[table]));

        return result;
    }

    private static bool IsNullableType(string declaredType)
    {
        var core = declaredType;
        const string lowCardinality = "LowCardinality(";
        if (core.StartsWith(lowCardinality, StringComparison.Ordinal) && core.EndsWith(')'))
            core = core[lowCardinality.Length..^1];
        return core.StartsWith("Nullable(", StringComparison.Ordinal);
    }
}
