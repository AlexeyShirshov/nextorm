using System.Reflection;
using NextORM.Core;

namespace NextORM.ClickHouse;

internal static class ClickHouseMigrationSchema
{
    private static readonly ClickHouseDialect Dialect = ClickHouseDialect.Instance;

    internal static MigrationTable Project(Type type, DataContextBuilder options, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (mappingVariant is null && options.EntityVariantResolver is IShardRouter router && router.IsSharded(type))
            throw new NotSupportedException($"ClickHouse generation for sharded model '{type.Name}' requires an explicit bucket variant: use GenerateForVariant, GenerateBucketInitial, or GenerateMixedBucketUpgrade instead of ordinary Generate.");
        var variant = mappingVariant ?? options.EntityVariantResolver.Resolve(type);
        var metadata = options.EntityMetadataProvider.GetMetadata(type, in variant);
        if (metadata.TableName is not { Length: > 0 } table
            || metadata.DynamicColumnsStore is not null)
            throw new NotSupportedException("ClickHouse Initial requires an ordinary mapped table.");

        if (metadata.IsTableNameAuto)
            table = options.NamingConvention?.TableName(table, type.IsInterface) ?? table;

        var nullability = new NullabilityInfoContext();
        var columns = metadata.Properties.Select(property =>
        {
            if (property.IsComputed || property.IsIdentity || property.RangeColumns is not null
                || property.DurationUnit is not null || property.DurationPrecision != 0
                || property.DecimalPrecision is not null || property.DecimalScale is not null || property.Collation is not null)
                throw new NotSupportedException($"ClickHouse Initial cannot represent the special mapping of '{property.ColumnName}'.");

            var member = property.PropertyInfo;
            var name = options.EntityMetadataProvider.GetColumnName(member, in variant, options.NamingConvention);
            var nullable = Nullable.GetUnderlyingType(member.PropertyType) is not null
                || (!member.PropertyType.IsValueType && nullability.Create(member).ReadState != NullabilityState.NotNull);
            var storageType = StorageType(property.Converter?.ProviderType ?? member.PropertyType);
            return new MigrationColumn(name, storageType, nullable && !property.IsKey, property.IsKey)
            {
                RenameFrom = member.GetCustomAttribute<RenameFromAttribute>(inherit: true)?.OldName,
            };
        }).ToArray();

        if (columns.Length == 0 || columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() != columns.Length)
            throw new NotSupportedException("ClickHouse Initial requires nonempty, distinct mapped columns.");

        return new MigrationTable(metadata.Schema is { Length: > 0 } schema ? schema : "", table, columns)
        {
            RenameFrom = type.GetCustomAttribute<RenameFromAttribute>(inherit: false)?.OldName,
        };
    }

    internal static string CreateTable(MigrationTable table)
    {
        var definitions = string.Join(",\n", table.Columns.Select(column => $"    {Define(column)}"));
        var keys = string.Join(", ", table.Columns.Where(column => column.Key).Select(column => Quote(column.Name)));
        return $"CREATE TABLE {Qualify(table)} (\n{definitions}\n) ENGINE = MergeTree ORDER BY ({keys});";
    }

    internal static string Qualify(MigrationTable table) => table.Schema.Length == 0
        ? Quote(table.Table) : $"{Quote(table.Schema)}.{Quote(table.Table)}";

    internal static string Define(MigrationColumn column) =>
        $"{Quote(column.Name)} {(column.Nullable ? $"Nullable({column.Type})" : column.Type)}";

    internal static string Quote(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            throw new NotSupportedException("ClickHouse Initial requires identifiers without control characters.");
        if (name.Length > 128)
            throw new NotSupportedException("ClickHouse migration identifiers cannot exceed 128 UTF-16 units.");
        return Dialect.QuoteIdentifier(name);
    }

    private static string StorageType(Type type) => Dialect.MakeColumnType(type);
}

internal sealed record MigrationTable(string Schema, string Table, MigrationColumn[] Columns)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RenameFrom { get; init; }
}

internal sealed record MigrationColumn(string Name, string Type, bool Nullable, bool Key)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RenameFrom { get; init; }
}
