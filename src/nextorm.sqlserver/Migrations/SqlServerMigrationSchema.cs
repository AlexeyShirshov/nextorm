using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using NextORM.Core;

namespace NextORM.SqlServer;

internal static class SqlServerMigrationSchema
{
    internal static MigrationTable Project(Type type, DataContextBuilder options, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (mappingVariant is null && options.EntityVariantResolver is IShardRouter router && router.IsSharded(type))
            throw new NotSupportedException($"SQL Server generation for sharded model '{type.Name}' requires an explicit bucket variant: use GenerateForVariant, GenerateBucketInitial, or GenerateMixedBucketUpgrade instead of ordinary Generate.");
        var variant = mappingVariant ?? options.EntityVariantResolver.Resolve(type);
        var metadata = options.EntityMetadataProvider.GetMetadata(type, in variant);
        if (metadata.TableName is not { Length: > 0 } table
            || metadata.DynamicColumnsStore is not null)
            throw new NotSupportedException("SQL Server Initial requires an ordinary mapped table.");

        if (metadata.IsTableNameAuto)
            table = options.NamingConvention?.TableName(table, type.IsInterface) ?? table;

        var nullability = new NullabilityInfoContext();
        var columns = metadata.Properties.Select(property =>
        {
            if (property.IsComputed || property.IsIdentity || property.RangeColumns is not null
                || property.DurationUnit is not null || property.DurationPrecision != 0
                || property.DecimalPrecision is not null || property.DecimalScale is not null || property.Collation is not null)
                throw new NotSupportedException($"SQL Server Initial cannot represent the special mapping of '{property.ColumnName}'.");

            var member = property.PropertyInfo;
            var name = options.EntityMetadataProvider.GetColumnName(member, in variant, options.NamingConvention);
            var nullable = Nullable.GetUnderlyingType(member.PropertyType) is not null
                || (!member.PropertyType.IsValueType && nullability.Create(member).ReadState != NullabilityState.NotNull);
            var providerType = property.Converter?.ProviderType ?? member.PropertyType;
            var storageType = StorageType(providerType);
            if (storageType == "decimal(38,18)"
                && member.GetCustomAttribute<ColumnAttribute>()?.TypeName is { } explicitType
                && IsDecimalStorageType(explicitType))
                storageType = explicitType;
            return new MigrationColumn(name, storageType, nullable && !property.IsKey, property.IsKey);
        }).ToArray();

        if (columns.Length == 0 || columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Length)
            throw new NotSupportedException("SQL Server Initial requires nonempty, distinct mapped columns.");

        return new MigrationTable(metadata.Schema is { Length: > 0 } schema ? schema : "dbo", table, columns);
    }

    internal static string CreateTable(MigrationTable table)
    {
        var definitions = table.Columns.Select(column => $"    {Define(column)}").ToList();
        if (table.Columns.Any(column => column.Key && column.Type is "nvarchar(max)" or "varbinary(max)"))
            throw new NotSupportedException("SQL Server migration requires an indexable primary key type.");
        var keys = table.Columns.Where(column => column.Key).Select(column => Quote(column.Name)).ToArray();
        if (keys.Length != 0)
            definitions.Add($"    PRIMARY KEY ({string.Join(", ", keys)})");

        return $"CREATE TABLE {Qualify(table)} (\n{string.Join(",\n", definitions)}\n);";
    }

    internal static string Qualify(MigrationTable table) => $"{Quote(table.Schema)}.{Quote(table.Table)}";

    internal static string Define(MigrationColumn column) =>
        $"{Quote(column.Name)} {column.Type}{(column.Nullable ? "" : " NOT NULL")}";

    internal static string Quote(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            throw new NotSupportedException("SQL Server Initial requires identifiers without control characters.");
        if (name.Length > 128)
            throw new NotSupportedException("SQL Server migration identifiers cannot exceed 128 UTF-16 units.");
        return "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    // Snapshot types are also emitted into DDL. Accept only the canonical decimal(p,s) spelling.
    internal static bool IsDecimalStorageType(string? type)
    {
        if (type is null || !type.StartsWith("decimal(", StringComparison.Ordinal) || type[^1] != ')')
            return false;

        var arguments = type.AsSpan(8, type.Length - 9);
        var comma = arguments.IndexOf(',');
        return comma >= 0
            && TryReadDecimalArgument(arguments[..comma], out var precision)
            && precision is >= 1 and <= 38
            && TryReadDecimalArgument(arguments[(comma + 1)..], out var scale)
            && scale <= precision;
    }

    private static bool TryReadDecimalArgument(ReadOnlySpan<char> text, out int value)
    {
        value = 0;
        if (text.Length is < 1 or > 2 || text.Length == 2 && text[0] == '0')
            return false;
        foreach (var digit in text)
        {
            if (digit is < '0' or > '9')
                return false;
            value = value * 10 + digit - '0';
        }
        return true;
    }

    private static string StorageType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(byte[])) return "varbinary(max)";
        if (type == typeof(bool)) return "bit";
        if (type == typeof(byte)) return "tinyint";
        if (type == typeof(short) || type == typeof(sbyte)) return "smallint";
        if (type == typeof(int) || type == typeof(ushort)) return "int";
        if (type == typeof(long) || type == typeof(uint)) return "bigint";
        if (type == typeof(float)) return "real";
        if (type == typeof(double)) return "float";
        if (type == typeof(decimal)) return "decimal(38,18)";
        if (type == typeof(string) || type == typeof(char)) return "nvarchar(max)";
        if (type == typeof(Guid)) return "uniqueidentifier";
        if (type == typeof(DateOnly)) return "date";
        if (type == typeof(TimeOnly) || type == typeof(TimeSpan)) return "time(7)";
        if (type == typeof(DateTime)) return "datetime2(7)";
        if (type == typeof(DateTimeOffset)) return "datetimeoffset(7)";
        throw new NotSupportedException($"SQL Server Initial has no storage mapping for provider type '{type}'.");
    }
}

internal sealed record MigrationTable(string Schema, string Table, MigrationColumn[] Columns);

internal sealed record MigrationColumn(string Name, string Type, bool Nullable, bool Key);
