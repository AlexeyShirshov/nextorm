using System.Reflection;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using NextORM.Core;

namespace NextORM.MongoDB;

internal sealed class MongoMapping
{
    internal MongoMapping(IDataContext context, Type entityType)
    {
        var metadata = DataContextExtensions.ResolveMetadata(context, entityType);
        if (metadata.Filters.Count != 0 || metadata.Schema is not null || metadata.DynamicColumnsStore is not null
            || QueryFilterResolver.GetFilters(entityType, QueryFilterScope.None, context).Count != 0
            || metadata.Properties.Count(p => p.IsKey) != 1 || string.IsNullOrEmpty(metadata.TableName))
            throw Unsupported();

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in metadata.Properties)
        {
            if (property.IsIdentity || property.IsComputed || property.RangeColumns is not null || property.Converter is not null
                || property.Collation is not null || !names.Add(Field(property)))
                throw Unsupported();
            BsonSerializer.LookupSerializer(property.PropertyInfo.PropertyType);
        }
        Collection = metadata.TableName;
        Properties = metadata.Properties;
    }

    internal string Collection { get; }
    internal IReadOnlyList<IPropertyMetadata> Properties { get; }

    internal IPropertyMetadata Property(MemberInfo member)
        => Properties.FirstOrDefault(p => p.PropertyInfo == member) ?? throw Unsupported();

    internal static string Field(IPropertyMetadata property)
    {
        if (property.IsKey)
            return "_id";
        var name = property.ColumnName;
        if (name.Length == 0 || name == "_id" || name[0] == '$' || name.Contains('.') || name.Contains('\0'))
            throw Unsupported();
        return name;
    }

    internal static BsonValue Encode(IPropertyMetadata property, object? value)
    {
        if (value is null)
            return BsonNull.Value;
        var document = new BsonDocument();
        using var writer = new BsonDocumentWriter(document);
        writer.WriteStartDocument();
        writer.WriteName("value");
        var type = property.PropertyInfo.PropertyType;
        BsonSerializer.LookupSerializer(type).Serialize(BsonSerializationContext.CreateRoot(writer), new BsonSerializationArgs { NominalType = type }, value);
        writer.WriteEndDocument();
        return document["value"];
    }

    internal static object? Read(BsonDocument document, IPropertyMetadata property)
    {
        var type = property.PropertyInfo.PropertyType;
        if (!document.TryGetValue(Field(property), out var value) || value.IsBsonNull)
            return type.IsValueType ? Activator.CreateInstance(type) : null;

        using var reader = new BsonDocumentReader(new BsonDocument("value", value));
        reader.ReadStartDocument();
        reader.ReadName();
        return BsonSerializer.LookupSerializer(type).Deserialize(BsonDeserializationContext.CreateRoot(reader), new BsonDeserializationArgs { NominalType = type });
    }

    internal static NotSupportedException Unsupported() => new("This entity mapping is not supported by the Nextorm MongoDB provider. Use one explicit, non-generated key and ordinary mapped properties without SQL-specific mappings or query filters.");
}
