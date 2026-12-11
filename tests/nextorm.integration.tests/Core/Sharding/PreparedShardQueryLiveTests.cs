using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Reflection;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live prepared <c>AcrossBuckets</c> fan-out (issue #513, step-2 slice) over two SQLite shard
/// files: one prepared handle is reused with fresh positional values through the preparing
/// context and through an independent compatible context created after the preparing context is
/// disposed, while the ordinary send budget (one batch per participating connection) is kept.
/// An incompatible mapping is refused before any SQL reaches a shard.
/// </summary>
[Collection("Sqlite")]
public sealed class PreparedShardQueryLiveTests : IDisposable
{
    private const int BucketCount = 8;

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "nextorm-prepared-sharding-live-" + Guid.NewGuid().ToString("N"));

    public PreparedShardQueryLiveTests()
    {
        Directory.CreateDirectory(_directory);
        Seed();
    }

    [Fact]
    public async Task PreparedFanOut_ReusedAcrossContextsWithFreshValues_PreservesResultsAndSendBudget()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
            prepared.Buckets.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);

            context.Calls.Clear();
            var at100 = prepared.ToList(context, 100);
            AssertNames(at100, 100);
            AssertSends(context, "originating threshold=100");

            context.Calls.Clear();
            var at200 = await prepared.ToListAsync(context, cancellationToken, 200);
            AssertNames(at200, 200);
            AssertSends(context, "originating threshold=200");
        }

        // The preparing context is disposed here; the same handle must run through an
        // independently created, mapping-equivalent context without re-preparing.
        using (var context = CreateContext())
        {
            context.Calls.Clear();
            var at100 = prepared.ToList(context, 100);
            AssertNames(at100, 100);
            AssertSends(context, "independent threshold=100");

            context.Calls.Clear();
            var at200 = await prepared.ToListAsync(context, cancellationToken, 200);
            AssertNames(at200, 200);
            AssertSends(context, "independent threshold=200");

            context.Calls.Clear();
            var empty = prepared.ToList(context, 300);
            empty.Should().HaveCount(BucketCount);
            empty.Should().OnlyContain(vector => vector.Count == 0, "empty buckets stay in the result, in bucket order");
            AssertSends(context, "independent threshold=300 (empty)");
        }
    }

    [Fact]
    public void PreparedEntityFanOut_ReturnsEntitiesPerBucketThroughIndependentContext()
    {
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .PrepareBuffered();
        }

        using var independent = CreateContext();
        independent.Calls.Clear();
        var rows = prepared.ToList(independent, 200);

        rows.Should().HaveCount(BucketCount);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            rows[bucket].Select(row => row.Name).Should().BeEquivalentTo([$"b{bucket}-250"]);
        AssertSends(independent, "entity facade independent threshold=200");
    }

    [Fact]
    public void PreparedFanOut_IncompatibleMapping_IsRefusedBeforeAnySql()
    {
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.ToList(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the refusal happens before any SQL reaches a shard");
        }

        // The refusal does not poison the handle: a compatible context still executes it.
        using var compatible = CreateContext();
        compatible.Calls.Clear();
        AssertNames(prepared.ToList(compatible, 100), 100);
        AssertSends(compatible, "compatible after refusal threshold=100");
    }

    [Fact]
    public void PreparedFanOut_PolicyOnlyWithoutInterceptor_PreservesOrdinaryPerBucketFallback()
    {
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        var ordinaryRows = governed.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).ToList();
        AssertNames(ordinaryRows, 100);
        governed.Calls.Should().HaveCount(BucketCount,
            "the ordinary path executes a policy-governed read per bucket");

        governed.Calls.Clear();
        AssertNames(prepared.ToList(governed, 100), 100);
        governed.Calls.Should().HaveCount(BucketCount,
            "the prepared path preserves the ordinary per-bucket fallback under a policy instead of batching");

        policy.Allowed = false;
        governed.Calls.Clear();
        FluentActions.Invoking(() => prepared.ToList(governed, 100))
            .Should().Throw<AggregateException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow sends nothing on any shard");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A pooled handle may still hold a file on this platform; the OS temp cleaner owns the rest.
        }
    }

    private static void AssertNames(List<string>[] rows, int threshold)
    {
        rows.Should().HaveCount(BucketCount);
        var seededIds = new[] { 150, 250 };
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            var expected = seededIds.Where(id => id > threshold).Select(id => $"b{bucket}-{id}").ToArray();
            rows[bucket].Should().BeEquivalentTo(expected, $"bucket {bucket} must hold exactly its own rows at threshold {threshold}");
        }
    }

    private static void AssertSends(ObservedContext context, string because)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(2, because + ": one batch send per participating shard connection");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(1, because + ": shard-a receives exactly one send");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(1, because + ": shard-b receives exactly one send");
        calls.Select(call => call.Sql)
            .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal), because);
    }

    private string ConnectionString(string shardId)
        => $"Data Source={Path.Combine(_directory, shardId + ".db")};Pooling=False";

    private ShardTopology CreateTopology()
    {
        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        topology.AddShard("shard-a", ConnectionString("shard-a"));
        topology.AddShard("shard-b", ConnectionString("shard-b"));
        return topology;
    }

    private ObservedContext CreateContext(IEntityMetadataProvider? metadataProvider = null, IEntityAccessPolicy? accessPolicy = null)
    {
        var builder = new DataContextBuilder();
        if (metadataProvider is not null)
            builder.UseEntityMetadataProvider(metadataProvider);
        if (accessPolicy is not null)
            builder.AddEntityAccessPolicy(accessPolicy);
        builder
            .UseSharding(CreateTopology())
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
        var context = new ObservedContext(builder);
        context.EnsureConnectionOpen();
        return context;
    }

    private void Seed()
    {
        var router = new ShardRouter(CreateTopology());
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            var connectionString = ConnectionString(router.GetShard(bucket));
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                $"CREATE TABLE PreparedSeed_{bucket} (Id INTEGER, Tenant TEXT, Name TEXT); " +
                $"INSERT INTO PreparedSeed_{bucket} VALUES (150, 't{bucket}', 'b{bucket}-150'), (250, 't{bucket}', 'b{bucket}-250');";
            command.ExecuteNonQuery();
        }
    }

    private sealed record Execution(string? ConnectionString, string Kind, string Sql);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public ConcurrentBag<Execution> Calls { get; } = [];

        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, ConcurrentBag<Execution> calls)
        : SqliteConnection(connectionString)
    {
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this, calls);

        private sealed class ObservedCommand(ObservedConnection owner, ConcurrentBag<Execution> calls) : SqliteCommand(null, owner)
        {
            private int _depth;

            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));

            public override async Task<SqliteDataReader> ExecuteReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
            {
                if (_depth++ == 0)
                    calls.Add(new(Connection?.ConnectionString, "reader-async", CommandText));
                try
                {
                    return await base.ExecuteReaderAsync(behavior, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _depth--;
                }
            }

            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);

            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> execute)
            {
                if (_depth++ == 0)
                    calls.Add(new(Connection?.ConnectionString, kind, CommandText));
                try
                {
                    return execute();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }

    /// <summary>Renames the prepared entity's base table; everything else delegates unchanged.</summary>
    private sealed class RenamedTableMetadataProvider(IEntityMetadataProvider inner) : IEntityMetadataProvider
    {
        public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
        {
            var metadata = inner.GetMetadata(entityType, variant);
            return entityType == typeof(PreparedSeed) && variant == MappingVariant.Default
                ? new RenamedMetadata(metadata)
                : metadata;
        }

        public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
            => inner.GetColumnName(property, variant, convention);

        private sealed class RenamedMetadata(IEntityMetadata inner) : IEntityMetadata
        {
            public IReadOnlyList<IPropertyMetadata> Properties => inner.Properties;

            public string? TableName => "PreparedSeedOther";

            public string? Schema => inner.Schema;

            public bool IsTableNameAuto => inner.IsTableNameAuto;

            public IPropertyMetadata? DynamicColumnsStore => inner.DynamicColumnsStore;

            public IReadOnlyList<IQueryFilterMetadata> Filters => inner.Filters;

            public IReadOnlyList<IRelationshipMetadata> Relationships => inner.Relationships;
        }
    }

    /// <summary>Access policy with no query interceptor registered alongside it.</summary>
    private sealed class PolicyOnlyAccessPolicy : IEntityAccessPolicy
    {
        public bool Allowed { get; set; }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
            => !Allowed;
    }

    [ShardKey(nameof(Tenant))]
    private sealed class PreparedSeed
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }
}
