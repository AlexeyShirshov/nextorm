using System.Text.Json;
using Microsoft.Data.SqlClient;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>One explicitly managed SQL Server foreign key, expressed using physical identifiers.</summary>
/// <param name="Name">The constraint name on the dependent table.</param>
/// <param name="DependentSchema">The dependent table's schema.</param>
/// <param name="DependentTable">The dependent table.</param>
/// <param name="DependentColumn">The referencing column.</param>
/// <param name="PrincipalSchema">The principal table's schema.</param>
/// <param name="PrincipalTable">The referenced table.</param>
/// <param name="PrincipalColumn">The referenced primary-key column.</param>
public sealed record SqlServerMigrationForeignKey(string Name, string DependentSchema, string DependentTable,
    string DependentColumn, string PrincipalSchema, string PrincipalTable, string PrincipalColumn);

internal static class SqlServerMigrationForeignKeys
{
    internal static void RejectCrossDatabase(DataContextBuilder options, Type[] models, SqlServerMigrationForeignKey key)
    {
        if (options.ShardTopology is not { PlacementMode: BucketPlacementMode.SchemaPerBucket } topology)
            return;

        string? dependentDatabase = null;
        string? principalDatabase = null;
        foreach (var model in models)
        {
            var variant = options.EntityVariantResolver.Resolve(model);
            if (variant == MappingVariant.Default)
                continue;

            var table = SqlServerMigrationSchema.Project(model, options, variant);
            var isDependent = table.Schema == key.DependentSchema && table.Table == key.DependentTable;
            var isPrincipal = table.Schema == key.PrincipalSchema && table.Table == key.PrincipalTable;
            if ((!isDependent && !isPrincipal) || !topology.TryGetHost(new TopologyContext(variant, CommandKind.Write), out var host))
                continue;

            // Different database names prove separation even when the shard host is shared.
            var connection = new SqlConnectionStringBuilder(host.ConnectionString);
            var database = connection.InitialCatalog;
            if (isDependent)
                dependentDatabase = database;
            if (isPrincipal)
                principalDatabase = database;
        }

        if (!string.IsNullOrEmpty(dependentDatabase) && !string.IsNullOrEmpty(principalDatabase)
            && !string.Equals(dependentDatabase, principalDatabase, StringComparison.Ordinal))
            throw new NotSupportedException($"SQL Server cross-database foreign key '{key.Name}' from "
                + $"'{key.DependentSchema}.{key.DependentTable}.{key.DependentColumn}' to "
                + $"'{key.PrincipalSchema}.{key.PrincipalTable}.{key.PrincipalColumn}' is not supported.");
    }

    internal static SqlServerMigrationForeignKey[] Add(MigrationTable[] tables, SqlServerMigrationForeignKey[] previous,
        SqlServerMigrationForeignKey? requested, List<string> statements)
    {
        foreach (var key in previous)
        {
            if (key is null)
                throw new JsonException("Expected a non-null SQL Server foreign key.");
            Resolve(tables, key);
        }

        if (requested is null || previous.Contains(requested))
            return previous;

        var (dependent, principal) = Resolve(tables, requested);
        if (previous.Any(key => string.Equals(key.DependentSchema, requested.DependentSchema, StringComparison.OrdinalIgnoreCase)
            && string.Equals(key.Name, requested.Name, StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException($"SQL Server foreign key '{requested.Name}' cannot replace an existing managed constraint.");

        if (string.IsNullOrWhiteSpace(requested.Name) || requested.Name.Length > 128 || requested.Name.Any(char.IsControl))
            throw new NotSupportedException($"SQL Server foreign key '{requested.Name}' requires a nonempty constraint name of at most 128 UTF-16 units without control characters.");

        statements.Add($"ALTER TABLE {SqlServerMigrationSchema.Qualify(dependent)} ADD CONSTRAINT {SqlServerMigrationSchema.Quote(requested.Name)} "
            + $"FOREIGN KEY ({SqlServerMigrationSchema.Quote(requested.DependentColumn)}) "
            + $"REFERENCES {SqlServerMigrationSchema.Qualify(principal)} ({SqlServerMigrationSchema.Quote(requested.PrincipalColumn)});");
        return [.. previous, requested];
    }

    private static (MigrationTable Dependent, MigrationTable Principal) Resolve(
        MigrationTable[] tables, SqlServerMigrationForeignKey key)
    {
        var dependent = tables.FirstOrDefault(table => table.Schema == key.DependentSchema && table.Table == key.DependentTable);
        var principal = tables.FirstOrDefault(table => table.Schema == key.PrincipalSchema && table.Table == key.PrincipalTable);
        var source = dependent?.Columns.FirstOrDefault(column => column.Name == key.DependentColumn);
        var target = principal?.Columns.FirstOrDefault(column => column.Name == key.PrincipalColumn && column.Key);
        if (dependent is null || principal is null || source is null || target is null
            || target.Type is "nvarchar(max)" or "varbinary(max)"
            || principal.Columns.Count(column => column.Key) != 1 || source.Type != target.Type)
            throw new NotSupportedException($"SQL Server foreign key '{key.Name}' from '{key.DependentSchema}.{key.DependentTable}.{key.DependentColumn}' "
                + $"to '{key.PrincipalSchema}.{key.PrincipalTable}.{key.PrincipalColumn}' requires managed columns of the same storage type and a single-column primary key.");
        return (dependent, principal);
    }

    internal static string Snapshot(MigrationTable[] tables, SqlServerMigrationForeignKey[] keys) =>
        (keys.Length == 0
            ? JsonSerializer.Serialize(new { Provider = "sqlserver", Tables = tables })
            : JsonSerializer.Serialize(new { Provider = "sqlserver", Tables = tables, ForeignKeys = keys })) + "\n";
}
