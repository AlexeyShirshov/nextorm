using System.Globalization;
using System.Reflection;

namespace NextORM.Edm;

/// <summary>
/// Turns the builder's registrations into generation plans: EDM type names, nullability, keys,
/// navigations and enum definitions, with every model inconsistency reported as a typed error
/// naming the offending member instead of a silently wrong document.
/// </summary>
internal static class EdmModelResolver
{
    internal readonly record struct PropertyPlan(string Name, string Type, bool Nullable, bool IsKey, int? Precision, int? Scale);

    internal readonly record struct NavigationPlan(string Name, string Type, bool Nullable);

    internal sealed record EntityPlan(string Name, string? EntitySetName, IReadOnlyList<PropertyPlan> Properties, IReadOnlyList<NavigationPlan> Navigations);

    internal readonly record struct EnumMemberPlan(string Name, long Value);

    internal sealed record EnumPlan(string Name, bool IsFlags, string UnderlyingType, IReadOnlyList<EnumMemberPlan> Members);

    internal sealed record ResolvedModel(IReadOnlyList<EntityPlan> Entities, IReadOnlyList<EnumPlan> Enums);

    public static ResolvedModel Resolve(
        string namespaceName,
        IReadOnlyList<EdmModelBuilder.Registration> registrations,
        IReadOnlyDictionary<Type, string> entitySetOverrides)
    {
        var byType = new Dictionary<Type, EdmModelBuilder.Registration>();
        foreach (var registration in registrations)
            byType[registration.EntityType] = registration;

        foreach (var overridden in entitySetOverrides.Keys)
        {
            if (!byType.ContainsKey(overridden))
                throw new InvalidOperationException($"Entity set override names entity type '{overridden.FullName}', which is not registered in this OData model.");
        }

        var entitySetNames = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            var hasKey = registration.Metadata.Properties.Any(p => p.IsKey);
            var hasExplicitSet = entitySetOverrides.TryGetValue(registration.EntityType, out var chosen);
            if (!hasKey && hasExplicitSet)
                throw new InvalidOperationException($"Entity set '{chosen}' cannot be declared for entity type '{registration.Name}', which has no keys defined; an OData entity set requires a keyed entity type. Define a key in the Nextorm model or remove the EntitySet declaration; no key is invented.");
            if (!hasKey)
                continue;

            var setName = hasExplicitSet
                ? chosen!
                : !string.IsNullOrWhiteSpace(registration.Metadata.TableName)
                    ? registration.Metadata.TableName
                    : registration.Name;
            if (!EdmIdentifiers.IsIdentifier(setName))
                throw new InvalidOperationException($"Entity set name '{setName}' for entity type '{registration.EntityType.FullName}' is not a valid CSDL identifier; override it with EntitySet(name, entityType).");
            if (!entitySetNames.TryAdd(setName, registration.EntityType))
                throw new InvalidOperationException($"Entity set name '{setName}' is produced by both '{entitySetNames[setName].FullName}' and '{registration.EntityType.FullName}'; OData entity set names must be unique, override one with EntitySet(name, entityType).");
        }

        var enums = new Dictionary<Type, EnumPlan>();
        var enumNames = new Dictionary<string, Type>(StringComparer.Ordinal);

        EnumPlan RegisterEnum(Type enumType)
        {
            if (enums.TryGetValue(enumType, out var existing))
                return existing;

            var name = EdmIdentifiers.SimpleName(enumType);
            if (enumNames.TryGetValue(name, out var other) && other != enumType)
                throw new InvalidOperationException($"Enum type name '{name}' is produced by both '{other.FullName}' and '{enumType.FullName}'; OData type names must be unique within the namespace.");

            var members = new List<EnumMemberPlan>();
            foreach (var field in enumType.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var raw = field.GetRawConstantValue()!;
                long value;
                if (raw is ulong wide)
                {
                    // Bit-cast instead of truncating: a ulong member above Int64.MaxValue has
                    // no Edm.Int64 representation and must fail loudly, not wrap negative.
                    if (wide > long.MaxValue)
                        throw new NotSupportedException($"Enum member '{enumType.FullName}.{field.Name}' has value '{wide.ToString(CultureInfo.InvariantCulture)}', which exceeds the Edm.Int64 range; such a member has no OData representation.");
                    value = (long)wide;
                }
                else
                {
                    value = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
                }
                members.Add(new EnumMemberPlan(field.Name, value));
            }

            var plan = new EnumPlan(name, enumType.IsDefined(typeof(FlagsAttribute), inherit: false), EnumUnderlyingTypeName(enumType), members);
            enums[enumType] = plan;
            enumNames[name] = enumType;
            return plan;
        }

        string Qualified(Type entityType) => namespaceName + "." + byType[entityType].Name;

        var entities = new List<EntityPlan>(registrations.Count);
        foreach (var registration in registrations)
        {
            var properties = new List<PropertyPlan>();
            var seenProperties = new HashSet<string>(StringComparer.Ordinal);

            foreach (var property in registration.Metadata.Properties)
            {
                var info = property.PropertyInfo;
                var propertyName = info.Name;
                if (!seenProperties.Add(propertyName))
                    throw new InvalidOperationException($"Entity '{registration.Name}' maps property '{propertyName}' more than once; OData property names must be unique within an entity type.");

                if (property.RangeColumns is not null)
                    throw new NotSupportedException($"Property '{registration.Name}.{propertyName}' is mapped with range columns (Range<T> pair), which has no OData representation; remove the range mapping or exclude the entity from the model.");

                var modelType = info.PropertyType;
                var boundType = property.Converter?.ProviderType ?? modelType;
                var boundUnderlying = Nullable.GetUnderlyingType(boundType) ?? boundType;

                string edmType;
                bool nullable;
                int? precision = null;
                int? scale = null;

                if (boundUnderlying.IsEnum)
                {
                    var enumPlan = RegisterEnum(boundUnderlying);
                    edmType = namespaceName + "." + enumPlan.Name;
                    nullable = EdmTypeMapper.IsNullable(info, modelType);
                }
                else if (EdmTypeMapper.TryGetCollectionElement(Nullable.GetUnderlyingType(boundType) ?? boundType, out var elementType)
                    && (Nullable.GetUnderlyingType(elementType) ?? elementType).IsEnum)
                {
                    var elementUnderlying = Nullable.GetUnderlyingType(elementType) ?? elementType;
                    var enumPlan = RegisterEnum(elementUnderlying);
                    edmType = "Collection(" + namespaceName + "." + enumPlan.Name + ")";
                    nullable = false;
                }
                else if (EdmTypeMapper.TryMapPrimitive(boundType, out var primitive, out var isCollection, out _))
                {
                    edmType = primitive;
                    nullable = isCollection ? false : EdmTypeMapper.IsNullable(info, modelType);
                    if (primitive == "Edm.Decimal")
                    {
                        precision = property.DecimalPrecision;
                        scale = property.DecimalScale;
                    }
                }
                else
                {
                    throw new NotSupportedException($"Property '{registration.Name}.{propertyName}' of type '{modelType.FullName}' has no OData primitive mapping; map it with a value converter to a supported provider type, declare it as a relationship navigation, or exclude the entity from the model.");
                }

                if (property.IsKey)
                {
                    if (EdmTypeMapper.IsExplicitlyNullable(info, modelType))
                        throw new InvalidOperationException($"Key property '{registration.Name}.{propertyName}' is nullable; an OData key property cannot be nullable.");
                    nullable = false;
                    if (edmType.StartsWith("Collection(", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Key property '{registration.Name}.{propertyName}' is a collection; an OData key property cannot be a collection.");
                }

                properties.Add(new PropertyPlan(propertyName, edmType, nullable, property.IsKey, precision, scale));
            }

            var navigations = new List<NavigationPlan>();
            foreach (var relationship in registration.Metadata.Relationships)
            {
                if (relationship.Navigation is null)
                    continue;

                if (!byType.TryGetValue(relationship.RelatedType, out _))
                    throw new InvalidOperationException($"Navigation '{registration.Name}.{relationship.Navigation.Name}' targets entity type '{relationship.RelatedType.FullName}', which is not registered in this OData model; register the related entity or remove the relationship from the model.");

                if (!seenProperties.Add(relationship.Navigation.Name))
                    throw new InvalidOperationException($"Entity '{registration.Name}' declares navigation '{relationship.Navigation.Name}' with the same name as a structural property; OData member names must be unique within an entity type.");

                var isCollection = relationship.IsCollection
                    || relationship.Kind is Core.RelationshipKind.OneToMany or Core.RelationshipKind.ManyToMany;
                var type = isCollection
                    ? "Collection(" + Qualified(relationship.RelatedType) + ")"
                    : Qualified(relationship.RelatedType);
                var nullable = !isCollection && EdmTypeMapper.IsNullable(relationship.Navigation, relationship.Navigation.PropertyType);
                navigations.Add(new NavigationPlan(relationship.Navigation.Name, type, nullable));
            }

            // A keyless entity type is emitted without a Key and without an entity set:
            // an OData entity set requires a keyed type (IEdmModel.Validate rejects it
            // otherwise), and no key is invented. An explicit EntitySet for such a type
            // was already rejected above.
            var setName = !properties.Any(p => p.IsKey)
                ? null
                : entitySetOverrides.TryGetValue(registration.EntityType, out var overrideName)
                    ? overrideName
                    : !string.IsNullOrWhiteSpace(registration.Metadata.TableName)
                        ? registration.Metadata.TableName
                        : registration.Name;
            entities.Add(new EntityPlan(registration.Name, setName, properties, navigations));
        }

        return new ResolvedModel(entities, enums.Values.ToList());
    }

    // The CLR enum underlying type as an EDM primitive name, emitted as EnumType/@UnderlyingType
    // so consumers (e.g. model scaffolders) rebuild the same enum width instead of assuming
    // Edm.Int32. OData has no unsigned primitives wider than Byte, so ushort/uint widen to the
    // next signed EDM type that holds their range, mirroring the property type mapping; ulong
    // members are range-checked to Edm.Int64 by the caller.
    private static string EnumUnderlyingTypeName(Type enumType)
    {
        var underlying = enumType.GetEnumUnderlyingType();
        if (underlying == typeof(byte))
            return "Edm.Byte";
        if (underlying == typeof(sbyte))
            return "Edm.SByte";
        if (underlying == typeof(short))
            return "Edm.Int16";
        if (underlying == typeof(ushort) || underlying == typeof(int))
            return "Edm.Int32";
        return "Edm.Int64";
    }
}
