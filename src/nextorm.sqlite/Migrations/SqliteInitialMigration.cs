using System.Reflection;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>Generates a goose Initial migration and its SQLite schema snapshot without opening a database.</summary>
public static class SqliteInitialMigration
{
    /// <summary>Generates Initial artifacts for one explicitly selected ordinary table on an empty migration history.</summary>
    /// <typeparam name="TEntity">The mapped model to include.</typeparam>
    /// <param name="options">The mapping options used by the application.</param>
    /// <returns>The editable goose SQL and a deterministic JSON snapshot of the target table.</returns>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by this Initial generator.</exception>
    public static (string Sql, string Snapshot) Generate<TEntity>(DataContextBuilder options)
    {
        var table = Project(typeof(TEntity), options);
        var sql = $"-- +goose Up\n{CreateTable(table)}\n\n-- +goose Down\nDROP TABLE {Qualify(table.Table)};\n";
        return (sql, JsonSerializer.Serialize(table) + "\n");
    }

    internal static MigrationTable Project(Type type, DataContextBuilder options, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (mappingVariant is null && options.EntityVariantResolver is IShardRouter router && router.IsSharded(type))
            throw new NotSupportedException($"SQLite generation for sharded model '{type.Name}' requires an explicit bucket variant: use GenerateForVariant, GenerateBucketInitial, or GenerateMixedBucketUpgrade instead of ordinary Generate.");
        var variant = mappingVariant ?? options.EntityVariantResolver.Resolve(type);
        var metadata = options.EntityMetadataProvider.GetMetadata(type, in variant);
        if (metadata.TableName is not { Length: > 0 } table
            || (metadata.Schema is { Length: > 0 } schema && !schema.Equals("main", StringComparison.OrdinalIgnoreCase))
            || metadata.DynamicColumnsStore is not null)
            throw new NotSupportedException("SQLite Initial requires an ordinary mapped table in main.");

        if (metadata.IsTableNameAuto)
            table = options.NamingConvention?.TableName(table, type.IsInterface) ?? table;

        var nullability = new NullabilityInfoContext();
        var columns = metadata.Properties.Select(property =>
        {
            if (property.IsComputed || property.IsIdentity || property.RangeColumns is not null
                || property.DurationUnit is not null || property.DurationPrecision != 0
                || property.DecimalPrecision is not null || property.DecimalScale is not null || property.Collation is not null)
                throw new NotSupportedException($"SQLite Initial cannot represent the special mapping of '{property.ColumnName}'.");

            var member = property.PropertyInfo;
            var name = options.EntityMetadataProvider.GetColumnName(member, in variant, options.NamingConvention);
            var nullable = Nullable.GetUnderlyingType(member.PropertyType) is not null
                || (!member.PropertyType.IsValueType && nullability.Create(member).ReadState != NullabilityState.NotNull);
            var storageType = StorageType(property.Converter?.ProviderType ?? member.PropertyType);
            return new MigrationColumn(name, storageType, nullable && !property.IsKey, property.IsKey);
        }).ToArray();

        if (columns.Length == 0 || columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Length)
            throw new NotSupportedException("SQLite Initial requires nonempty, distinct mapped columns.");

        return new MigrationTable("main", table, columns);
    }

    internal static string CreateTable(MigrationTable table, SqliteMigrationForeignKey? key = null)
    {
        var definitions = table.Columns.Select(column => $"    {Define(column)}").ToList();
        var keys = table.Columns.Where(column => column.Key).Select(column => Quote(column.Name)).ToArray();
        if (keys.Length != 0)
            definitions.Add($"    PRIMARY KEY ({string.Join(", ", keys)})");

        if (key is not null && table.Table == key.DependentTable)
            definitions.Add($"    CONSTRAINT {Quote(key.Name)} FOREIGN KEY ({Quote(key.DependentColumn)}) REFERENCES {Quote(key.PrincipalTable)} ({Quote(key.PrincipalColumn)})");

        return $"CREATE TABLE {Qualify(table.Table)} (\n{string.Join(",\n", definitions)}\n);";
    }

    internal static string Qualify(string table) => $"\"main\".{Quote(table)}";

    internal static string Define(MigrationColumn column) =>
        $"{Quote(column.Name)} {column.Type}{(column.Nullable ? "" : " NOT NULL")}";

    internal static string Quote(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            throw new NotSupportedException("SQLite Initial requires identifiers without control characters.");
        return "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static string StorageType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(byte[]))
            return "BLOB";
        if (type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(int) || type == typeof(uint) || type == typeof(long))
            return "INTEGER";
        if (type == typeof(float) || type == typeof(double))
            return "REAL";
        if (type == typeof(string) || type == typeof(char) || type == typeof(decimal) || type == typeof(Guid)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan)
            || type == typeof(DateOnly) || type == typeof(TimeOnly))
            return "TEXT";
        throw new NotSupportedException($"SQLite Initial has no storage mapping for provider type '{type}'.");
    }
}

internal sealed record MigrationTable(string Schema, string Table, MigrationColumn[] Columns);

internal sealed record MigrationColumn(string Name, string Type, bool Nullable, bool Key);
