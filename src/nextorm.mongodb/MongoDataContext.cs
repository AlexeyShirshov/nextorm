using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using NextORM.Core;

namespace NextORM.MongoDB;

internal sealed partial class MongoDataContext : IDataContext, IMutationExecutor
{
    private readonly IMongoDatabase _database;
    private readonly MongoMutationExecutor _mutation;
    private bool _disposed;

    internal MongoDataContext(IMongoDatabase database, DataContextBuilder options)
    {
        if (options.EntityMetadataProvider.GetType() != typeof(DefaultEntityMetadataProvider)
            || options.EntityVariantResolver.GetType() != typeof(DefaultEntityVariantResolver)
            || options.NamingConvention is not null || options.ShardTopology is not null || options.Topologies.Count != 0
            || options.DefaultTopologyName is not null || options.CommandTimeout is not null
            || options.QueryInterceptors.Length != 0 || options.ConnectionInterceptors.Length != 0
            || options.PreparationInterceptors.Length != 0 || !database.Settings.WriteConcern.IsAcknowledged)
            throw new NotSupportedException("The Nextorm MongoDB provider does not support this context configuration.");
        _database = database;
        _mutation = new MongoMutationExecutor(Collection, command => MongoQuery.MutationFilter(this, command), MongoMapping.Field, MongoMapping.Encode);
        Logger = options.LoggerFactory?.CreateLogger<MongoDataContext>();
    }

    public ILogger? Logger { get; }
    public ILogger? CommandLogger => null;
    public bool NeedMapping => true;
    public Dictionary<string, object> Properties { get; } = new();
    public Lazy<QueryCommand<bool>>? AnyCommand { get; set; }
    public void PurgeQueryCache() => AnyCommand = null;
    public void Dispose() => _disposed = true;
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private IMongoCollection<BsonDocument> Collection(Type entityType)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _database.GetCollection<BsonDocument>(new MongoMapping(this, entityType).Collection);
    }

    int IMutationExecutor.Execute(MutationCommand command) => _mutation.Execute(command);
    Task<int> IMutationExecutor.Execute(MutationCommand command, CancellationToken token) => _mutation.Execute(command, token);
    bool IMutationExecutor.SupportsGeneratedColumns => false;
    string IMutationExecutor.Render(MutationCommand command) => throw MongoQuery.Unsupported();
    string IMutationExecutor.RenderIdentityFunction(MutationCommand command) => throw MongoQuery.Unsupported();
    object? IMutationExecutor.ExecuteIdentity(MutationCommand command) => throw MongoQuery.Unsupported();
    Task<object?> IMutationExecutor.ExecuteIdentity(MutationCommand command, CancellationToken token) => throw MongoQuery.Unsupported();
    object? IMutationExecutor.ExecuteIdentityFunction(MutationCommand command) => throw MongoQuery.Unsupported();
    Task<object?> IMutationExecutor.ExecuteIdentityFunction(MutationCommand command, CancellationToken token) => throw MongoQuery.Unsupported();
    IReadOnlyList<TResult> IMutationExecutor.ExecuteReturning<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn) => throw MongoQuery.Unsupported();
    Task<IReadOnlyList<TResult>> IMutationExecutor.ExecuteReturning<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, CancellationToken token) => throw MongoQuery.Unsupported();
}
