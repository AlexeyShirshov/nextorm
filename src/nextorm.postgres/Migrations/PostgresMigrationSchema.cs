using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Postgres;

internal static class PostgresMigrationSchema
{
    private static readonly PostgresDialect Dialect = PostgresDialect.Instance;

    internal static MigrationTable Project(Type type, DataContextBuilder options, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var variant = mappingVariant ?? options.EntityVariantResolver.Resolve(type);
        var metadata = options.EntityMetadataProvider.GetMetadata(type, in variant);
        if (metadata.TableName is not { Length: > 0 } table
            || metadata.DynamicColumnsStore is not null)
            throw new NotSupportedException("PostgreSQL Initial requires an ordinary mapped table.");

        if (metadata.IsTableNameAuto)
            table = options.NamingConvention?.TableName(table, type.IsInterface) ?? table;

        var nullability = new NullabilityInfoContext();
        var columns = metadata.Properties.Select(property =>
        {
            if (property.IsComputed || property.IsIdentity || property.RangeColumns is not null
                || property.DurationUnit is not null || property.DurationPrecision != 0
                || property.DecimalPrecision is not null || property.DecimalScale is not null || property.Collation is not null)
                throw new NotSupportedException($"PostgreSQL Initial cannot represent the special mapping of '{property.ColumnName}'.");

            var member = property.PropertyInfo;
            // The default provider's member lookup starts at DeclaringType. For an inherited
            // member, use the mapping already resolved for the table being projected instead.
            var name = member.DeclaringType != type && options.EntityMetadataProvider is DefaultEntityMetadataProvider
                ? (property.IsColumnNameAuto ? options.NamingConvention?.ColumnName(property.ColumnName) : null) ?? property.ColumnName
                : options.EntityMetadataProvider.GetColumnName(member, in variant, options.NamingConvention);
            var nullable = Nullable.GetUnderlyingType(member.PropertyType) is not null
                || (!member.PropertyType.IsValueType && nullability.Create(member).ReadState != NullabilityState.NotNull);
            var storageType = StorageType(property.Converter?.ProviderType ?? member.PropertyType);
            if (storageType == "numeric"
                && TryParseNumericTypmod(member.GetCustomAttribute<ColumnAttribute>(inherit: true)?.TypeName,
                    out var precision, out var scale))
                storageType = FormattableString.Invariant($"numeric({precision},{scale})");
            return new MigrationColumn(name, storageType, nullable && !property.IsKey, property.IsKey)
            {
                RenameFrom = member.GetCustomAttribute<RenameFromAttribute>(inherit: true)?.OldName,
            };
        }).ToArray();

        if (columns.Length == 0 || columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() != columns.Length)
            throw new NotSupportedException("PostgreSQL Initial requires nonempty, distinct mapped columns.");

        var renameFrom = type.GetCustomAttribute<RenameFromAttribute>(inherit: false)?.OldName;
        if (renameFrom is not null)
        {
            Quote(renameFrom);
            if (renameFrom == table)
                throw new NotSupportedException($"PostgreSQL table rename hint for '{table}' must name a different previous table.");
        }
        return new MigrationTable(metadata.Schema is { Length: > 0 } schema ? schema : "public", table, columns)
        {
            RenameFrom = renameFrom,
        };
    }

    internal static string CreateTable(MigrationTable table)
    {
        var definitions = table.Columns.Select(column => $"    {Define(column)}").ToList();
        var keys = table.Columns.Where(column => column.Key).Select(column => Quote(column.Name)).ToArray();
        if (keys.Length != 0)
            definitions.Add($"    PRIMARY KEY ({string.Join(", ", keys)})");

        return $"CREATE TABLE {Qualify(table)} (\n{string.Join(",\n", definitions)}\n);";
    }

    internal static string Qualify(MigrationTable table) => $"{Quote(table.Schema)}.{Quote(table.Table)}";

    internal static string Define(MigrationColumn column) =>
        $"{Quote(column.Name)} {column.Type}{(column.Nullable ? "" : " NOT NULL")}";

    // Recognize only the decimal typmod, never emit an arbitrary attribute or snapshot string as SQL.
    internal static bool IsNumericTypmod(string? type) => TryParseNumericTypmod(type, out _, out _);

    private static bool TryParseNumericTypmod(string? type, out int precision, out int scale)
    {
        precision = scale = 0;
        if (type is null || !type.StartsWith("numeric(", StringComparison.Ordinal) || !type.EndsWith(')'))
            return false;

        var args = type.AsSpan(8, type.Length - 9);
        var comma = args.IndexOf(',');
        if (comma <= 0)
            return false;

        var p = args[..comma].Trim();
        var s = args[(comma + 1)..].Trim();
        var digits = s.StartsWith("-", StringComparison.Ordinal) ? s[1..] : s;
        return p.Length is >= 1 and <= 4 && digits.Length is >= 1 and <= 4
            && p.IndexOfAnyExceptInRange('0', '9') < 0 && digits.IndexOfAnyExceptInRange('0', '9') < 0
            && int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out precision)
            && precision is >= 1 and <= 1000
            && int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out scale)
            && scale is >= -1000 and <= 1000;
    }

    internal static string Quote(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            throw new NotSupportedException("PostgreSQL Initial requires identifiers without control characters.");
        if (System.Text.Encoding.UTF8.GetByteCount(name) > 63)
            throw new NotSupportedException("PostgreSQL migration identifiers cannot exceed 63 UTF-8 bytes.");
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
