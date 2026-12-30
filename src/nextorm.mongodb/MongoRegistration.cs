using MongoDB.Driver;
using NextORM.Core;

namespace NextORM.MongoDB;

/// <summary>Registers the native MongoDB provider.</summary>
public static class MongoRegistration
{
    /// <summary>Uses an existing MongoDB database. The caller retains ownership of its client.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="database">The MongoDB database to use.</param>
    /// <returns>The context builder.</returns>
    public static DataSessionBuilder UseMongoDB(this DataSessionBuilder builder, IMongoDatabase database)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(database);
        builder.SessionFactory = options => new MongoDataSession(database, options);
        return builder;
    }
}
