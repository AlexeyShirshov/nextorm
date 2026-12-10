using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace NextORM.Core;

internal sealed class FileRowBinding<T> where T : class, new()
{
    private readonly (int Ordinal, PropertyInfo Property, TypeConverter? Converter, bool Nullable)[] _bindings;

    internal FileRowBinding(string[] headers)
    {
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < headers.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(headers[i]) || !byName.TryAdd(headers[i], i))
                throw new InvalidDataException("File headers must be nonempty and unique.");
        }
        var bindings = new List<(int, PropertyInfo, TypeConverter?, bool)>();
        var nullability = new NullabilityInfoContext();
        foreach (var property in typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.SetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                continue;
            if (!byName.TryGetValue(property.Name, out int ordinal))
                throw new InvalidDataException($"Missing file header '{property.Name}'.");
            var nullableType = Nullable.GetUnderlyingType(property.PropertyType);
            var type = nullableType ?? property.PropertyType;
            if (type != typeof(string) && !type.IsEnum && type != typeof(Guid) && type != typeof(DateOnly) &&
                type != typeof(TimeOnly) && type != typeof(DateTimeOffset) && Type.GetTypeCode(type) == TypeCode.Object)
                throw new NotSupportedException($"File property '{property.Name}' is not a supported scalar.");
            var converter = type == typeof(string) ? null : TypeDescriptor.GetConverter(type);
            bindings.Add((ordinal, property, converter, nullableType is not null ||
                nullability.Create(property).WriteState == NullabilityState.Nullable));
        }
        if (bindings.Count == 0)
            throw new InvalidDataException("The file row type must have at least one writable public property.");
        _bindings = bindings.ToArray();
    }

    internal T Bind(string[] values)
    {
        var row = new T();
        foreach (var (ordinal, property, converter, nullable) in _bindings)
        {
            var text = ordinal < values.Length ? values[ordinal] : string.Empty;
            object? value;
            try
            {
                value = converter is null ? text : text switch
                {
                    "" when nullable => null,
                    "1" when property.PropertyType == typeof(bool) || property.PropertyType == typeof(bool?) => true,
                    "0" when property.PropertyType == typeof(bool) || property.PropertyType == typeof(bool?) => false,
                    _ => converter.ConvertFrom(null, CultureInfo.InvariantCulture, text),
                };
            }
            catch (Exception error) when (error is FormatException or ArgumentException or OverflowException or NotSupportedException)
            {
                throw new InvalidDataException($"Invalid value for file column '{property.Name}'.", error);
            }
            property.SetValue(row, value);
        }
        return row;
    }
}
