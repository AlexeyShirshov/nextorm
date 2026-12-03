using MongoDB.Bson;
using MongoDB.Driver;
using NextORM.Core;

namespace NextORM.MongoDB;

internal sealed class MongoMutationExecutor(
    Func<Type, IMongoCollection<BsonDocument>> collection,
    Func<QueryCommand, BsonDocument> filter,
    Func<IPropertyMetadata, string> field,
    Func<IPropertyMetadata, object?, BsonValue> encode)
{
    public int Execute(MutationCommand command)
    {
        switch (command)
        {
            case InsertCommand insert:
                var documents = MongoMutationShape.InsertDocuments(insert, field, encode);
                if (documents.Length != 0)
                    collection(command.EntityType).InsertMany(documents);
                return documents.Length;
            case UpdateCommand update:
                var changes = MongoMutationShape.UpdateDocument(update, field, encode);
                var predicate = MongoMutationShape.Match(update, filter, field, encode);
                return checked((int)collection(command.EntityType).UpdateMany(predicate, changes).MatchedCount);
            case DeleteCommand delete:
                var condition = MongoMutationShape.Match(delete, filter, field, encode);
                return checked((int)collection(command.EntityType).DeleteMany(condition).DeletedCount);
            default:
                throw Unsupported();
        }
    }

    public async Task<int> Execute(MutationCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (command)
        {
            case InsertCommand insert:
                var documents = MongoMutationShape.InsertDocuments(insert, field, encode);
                if (documents.Length != 0)
                    await collection(command.EntityType).InsertManyAsync(documents, cancellationToken: cancellationToken).ConfigureAwait(false);
                return documents.Length;
            case UpdateCommand update:
                var changes = MongoMutationShape.UpdateDocument(update, field, encode);
                var predicate = MongoMutationShape.Match(update, filter, field, encode);
                var updated = await collection(command.EntityType).UpdateManyAsync(predicate, changes, cancellationToken: cancellationToken).ConfigureAwait(false);
                return checked((int)updated.MatchedCount);
            case DeleteCommand delete:
                var condition = MongoMutationShape.Match(delete, filter, field, encode);
                var deleted = await collection(command.EntityType).DeleteManyAsync(condition, cancellationToken: cancellationToken).ConfigureAwait(false);
                return checked((int)deleted.DeletedCount);
            default:
                throw Unsupported();
        }
    }

    private static NotSupportedException Unsupported()
        => new("This mutation shape is not supported by the Nextorm MongoDB provider.");
}
