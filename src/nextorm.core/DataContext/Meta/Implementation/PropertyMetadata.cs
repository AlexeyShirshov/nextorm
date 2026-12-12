using System.Reflection;

namespace NextORM.Core;

internal class PropertyMetadata : IPropertyMetadata
{
    public required PropertyInfo PropertyInfo { get; init; }
    public required string ColumnName { get; init; }
    public required bool IsColumnNameAuto { get; init; }
    public bool IsKey { get; set; }
    public bool IsIdentity { get; init; }
    public bool IsComputed { get; init; }
    public DurationUnit? DurationUnit { get; init; }
    public int DurationPrecision { get; init; }
    public int? DecimalPrecision { get; init; }
    public int? DecimalScale { get; init; }
    public string? Collation { get; init; }
    public string? SqlDefaultExpression { get; init; }
    public IPropertyValueConverter? Converter { get; init; }
    public RangeColumnsMetadata? RangeColumns { get; init; }
    public bool IsDynamicColumnsStore { get; init; }
    internal object? ProviderMetadata { get; init; }
}
