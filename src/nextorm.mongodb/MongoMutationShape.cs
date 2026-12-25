using MongoDB.Bson;
using NextORM.Core;

namespace NextORM.MongoDB;

internal static class MongoMutationShape
{
    internal static BsonDocument[] InsertDocuments(
        InsertCommand command, Func<IPropertyMetadata, string> field, Func<IPropertyMetadata, object?, BsonValue> encode)
    {
        RequirePlain(command);
        if (command.Source is not null || command.IdentityColumn is not null || command.TableSchema is not null
            || command.IgnoreConflicts || command.KeepIdentity || command.DynamicColumns is not null
            || command.ConflictSelect is not null || command.IsBulkReturning)
            throw Unsupported();

        var documents = new BsonDocument[command.RowCount];
        for (var row = 0; row < documents.Length; row++)
        {
            var document = new BsonDocument();
            foreach (var column in command.Columns)
            {
                var value = column.Values[row];
                if (value.IsDefault || value.IsColumn || value.IsExpression)
                    throw Unsupported();
                document.Add(field(column.Property), encode(column.Property, value.Constant));
            }
            if (!document.TryGetValue("_id", out var id) || !IsKeyValue(id))
                throw new NotSupportedException("MongoDB inserts require an explicit, non-null mapped key.");
            documents[row] = document;
        }
        return documents;
    }

    internal static BsonDocument UpdateDocument(
        UpdateCommand command, Func<IPropertyMetadata, string> field, Func<IPropertyMetadata, object?, BsonValue> encode)
    {
        RequirePlain(command);
        if (command.HasManagedTemporaryTarget || command.DynamicColumns is not null || command.TableSchema is not null)
            throw Unsupported();

        var values = new BsonDocument();
        foreach (var assignment in command.Assignments)
        {
            var name = field(assignment.Property);
            if (name == "_id" || assignment.Kind != UpdateValueKind.Constant)
                throw Unsupported();
            values.Add(name, encode(assignment.Property, assignment.Constant));
        }
        if (values.ElementCount == 0)
            throw Unsupported();
        return new BsonDocument("$set", values);
    }

    internal static BsonDocument Match(
        MutationCommand command,
        Func<QueryCommand, BsonDocument> queryFilter,
        Func<IPropertyMetadata, string> field,
        Func<IPropertyMetadata, object?, BsonValue> encode)
    {
        RequirePlain(command);
        (QueryCommand? query, IReadOnlyList<KeyValue>? keys) = command switch
        {
            UpdateCommand update => (update.Source, update.Keys),
            DeleteCommand { BoundedKeys: null, Schema: null } delete => (delete.Condition, delete.Keys),
            _ => throw Unsupported(),
        };

        var predicate = query is null ? new BsonDocument() : queryFilter(query);
        if (keys is null)
            return predicate;
        if (keys.Count != 1)
            throw Unsupported();

        var key = keys[0];
        var name = field(key.Property);
        var value = encode(key.Property, key.Value);
        if (name != "_id" || !IsKeyValue(value))
            throw Unsupported();
        var keyFilter = new BsonDocument(name, new BsonDocument("$eq", value));
        return predicate.ElementCount == 0
            ? keyFilter
            : new BsonDocument("$and", new BsonArray { predicate, keyFilter });
    }

    private static bool IsKeyValue(BsonValue value)
        => value.BsonType is not (BsonType.Null or BsonType.Array or BsonType.RegularExpression or BsonType.Undefined);

    private static void RequirePlain(MutationCommand command)
    {
        if (command.MappingVariant != MappingVariant.Default || command.ReturningColumns is not null
            || command.OutputInto is not null || command.RouteSources is not null)
            throw Unsupported();
    }

    private static NotSupportedException Unsupported()
        => new("This mutation shape is not supported by the Nextorm MongoDB provider.");
}
