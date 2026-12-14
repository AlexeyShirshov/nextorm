using System.Collections;
using System.Reflection;

namespace NextORM.OData;

/// <summary>
/// Maps a bound CLR property type to its EDM primitive type name, and answers CLR nullability
/// through <see cref="NullabilityInfoContext"/> so the emitted <c>Nullable</c> facet matches the
/// declared model.
/// </summary>
internal static class ODataTypeMapper
{
    private static readonly IReadOnlyDictionary<Type, string> Primitives = new Dictionary<Type, string>
    {
        [typeof(bool)] = "Edm.Boolean",
        [typeof(byte)] = "Edm.Byte",
        [typeof(sbyte)] = "Edm.SByte",
        [typeof(short)] = "Edm.Int16",
        // OData has no unsigned Edm primitives wider than Byte; wider unsigned values widen to
        // the next signed Edm type that can hold the declared range of ushort/uint.
        [typeof(ushort)] = "Edm.Int32",
        [typeof(int)] = "Edm.Int32",
        [typeof(uint)] = "Edm.Int64",
        [typeof(long)] = "Edm.Int64",
        [typeof(float)] = "Edm.Single",
        [typeof(double)] = "Edm.Double",
        [typeof(decimal)] = "Edm.Decimal",
        [typeof(string)] = "Edm.String",
        [typeof(char)] = "Edm.String",
        [typeof(Guid)] = "Edm.Guid",
        [typeof(DateTime)] = "Edm.DateTimeOffset",
        [typeof(DateTimeOffset)] = "Edm.DateTimeOffset",
        [typeof(DateOnly)] = "Edm.Date",
        [typeof(TimeOnly)] = "Edm.TimeOfDay",
        [typeof(TimeSpan)] = "Edm.Duration",
        [typeof(Uri)] = "Edm.String",
    };

    /// <summary>
    /// Maps <paramref name="boundType"/> (already unwrapped of a converter's provider type where
    /// one applies) to an EDM type name. Returns <see langword="false"/> when the type has no
    /// primitive mapping; enums and entity references are resolved by the caller, never here.
    /// </summary>
    public static bool TryMapPrimitive(Type boundType, out string edmType, out bool isCollection, out bool isBinary)
    {
        edmType = string.Empty;
        isCollection = false;
        isBinary = false;

        var type = Nullable.GetUnderlyingType(boundType) ?? boundType;

        if (type == typeof(byte[]))
        {
            edmType = "Edm.Binary";
            isBinary = true;
            return true;
        }

        if (TryGetCollectionElement(type, out var element))
        {
            isCollection = true;
            var elementType = Nullable.GetUnderlyingType(element) ?? element;
            if (elementType.IsEnum)
                return false;
            if (Primitives.TryGetValue(elementType, out var collectionEdm))
            {
                edmType = "Collection(" + collectionEdm + ")";
                return true;
            }

            return false;
        }

        if (Primitives.TryGetValue(type, out var primitive))
        {
            edmType = primitive;
            return true;
        }

        return false;
    }

    public static bool TryGetCollectionElement(Type type, out Type element)
    {
        element = typeof(object);
        if (type == typeof(string) || type == typeof(byte[]))
            return false;

        if (type.IsArray)
        {
            element = type.GetElementType()!;
            return true;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            element = type.GetGenericArguments()[0];
            return true;
        }

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                element = iface.GetGenericArguments()[0];
                return true;
            }
        }

        // A non-generic IEnumerable carries no element type to describe.
        if (typeof(IEnumerable).IsAssignableFrom(type))
            return false;

        return false;
    }

    /// <summary>Whether the property is declared nullable: <c>Nullable&lt;T&gt;</c> or a <c>string?</c>-style annotation.</summary>
    public static bool IsExplicitlyNullable(PropertyInfo property, Type propertyType)
    {
        if (Nullable.GetUnderlyingType(propertyType) is not null)
            return true;
        if (propertyType.IsValueType)
            return false;
        return new NullabilityInfoContext().Create(property).ReadState == NullabilityState.Nullable;
    }

    /// <summary>
    /// Whether the property may hold <see langword="null"/> in the model. Reference types whose
    /// annotation is unknown (a nullable-oblivious consumer assembly) are treated as nullable;
    /// explicitly annotated non-nullable references are not.
    /// </summary>
    public static bool IsNullable(PropertyInfo property, Type propertyType)
    {
        if (IsExplicitlyNullable(property, propertyType))
            return true;
        if (propertyType.IsValueType || Nullable.GetUnderlyingType(propertyType) is not null)
            return false;
        return new NullabilityInfoContext().Create(property).ReadState != NullabilityState.NotNull;
    }
}
