using System.Reflection;
using NextORM.Core;

namespace NextORM.ClickHouse;

internal static class ClickHouseMigrationSchema
{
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
            return new MigrationColumn(name, storageType, nullable && !property.IsKey, property.IsKey);
        }).ToArray();

        if (columns.Length == 0 || columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() != columns.Length)
            throw new NotSupportedException("ClickHouse Initial requires nonempty, distinct mapped columns.");

        return new MigrationTable(metadata.Schema is { Length: > 0 } schema ? schema : "", table, columns);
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
        return "`" + name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal) + "`";
    }

    private static string StorageType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(sbyte)) return "Int8";
        if (type == typeof(byte)) return "UInt8";
        if (type == typeof(short)) return "Int16";
        if (type == typeof(ushort)) return "UInt16";
        if (type == typeof(int)) return "Int32";
        if (type == typeof(uint)) return "UInt32";
        if (type == typeof(long)) return "Int64";
        if (type == typeof(ulong)) return "UInt64";
        if (type == typeof(bool)) return "Bool";
        if (type == typeof(float)) return "Float32";
        if (type == typeof(double)) return "Float64";
        if (type == typeof(decimal)) return "Decimal(38,10)";
        if (type == typeof(string)) return "String";
        if (type == typeof(Guid)) return "UUID";
        if (type == typeof(DateOnly)) return "Date32";
        if (type == typeof(DateTime)) return "DateTime64(7)";
        throw new NotSupportedException($"ClickHouse Initial has no storage mapping for provider type '{type}'.");
    }
}

internal sealed record MigrationTable(string Schema, string Table, MigrationColumn[] Columns);

internal sealed record MigrationColumn(string Name, string Type, bool Nullable, bool Key);
