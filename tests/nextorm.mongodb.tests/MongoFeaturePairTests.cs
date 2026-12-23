using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using NextORM.Core;
using NextORM.Core.Repositories;
using Xunit;

namespace NextORM.MongoDB.Tests;

// Direct xUnit evidence for the MongoDB pairs of #626 that were not mapped in the
// provider feature test matrix: QEX-001, QEX-003, QLN-001, QLN-002, DCX-001, DCX-002, SPE-001.
// Live cases follow the existing NEXTORM_MONGODB_TEST_URI gate (MongoCrudTests);
// disposal, DI-resolution and planning-role cases need no server round-trip.
public sealed class MongoFeaturePairTests
{
    private static string LiveConnection()
    {
        var connection = Environment.GetEnvironmentVariable("NEXTORM_MONGODB_TEST_URI");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set NEXTORM_MONGODB_TEST_URI to run MongoDB tests.");
        return connection!;
    }

    private static MongoClient Client(string connection)
    {
        var settings = MongoClientSettings.FromConnectionString(connection);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(3);
        return new MongoClient(settings);
    }

    private static IDataContext LiveContext(out MongoClient client, out IMongoDatabase database)
    {
        client = Client(LiveConnection());
        database = client.GetDatabase($"nextorm_test_{Guid.NewGuid():N}");
        return new DataContextBuilder().UseMongoDB(database).CreateDataContext();
    }

    private static void Seed(IDataContext context)
    {
        context.CreateInsertBuilder<Item>().Value(x => x.Code, "a").Value(x => x.Name, "A").Value(x => x.Rank, 1).Insert().Should().Be(1);
        context.CreateInsertBuilder<Item>().Value(x => x.Code, "b").Value(x => x.Name, "B").Value(x => x.Rank, 2).Insert().Should().Be(1);
        context.CreateInsertBuilder<Item>().Value(x => x.Code, "c").Value(x => x.Name, "C").Value(x => x.Rank, 3).Insert().Should().Be(1);
    }

    // QEX-001-MONGO: a prepared typed command is re-executed against the same context.
    // The MongoDB provider binds captured values at preparation (its prepared executor
    // rejects positional parameters), so the filter value is a captured local.
    [Fact]
    public async Task Qex001_PreparedBufferedCommandReexecutesTypedQuery()
    {
        var token = TestContext.Current.CancellationToken;
        var context = LiveContext(out var client, out var database);
        using var _ = client;
        try
        {
            Seed(context);
            var key = "a";
            var prepared = context.From<Item>().Where(x => x.Code == key).Select(x => x.Name).PrepareBuffered(cancellationToken: token);

            prepared.ToList(context).Should().Equal("A");
            (await prepared.ToListAsync(context, token)).Should().Equal("A");
            prepared.First(context).Should().Be("A");
        }
        finally
        {
            context.Dispose();
            await client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, CancellationToken.None);
        }
    }

    // QEX-003-MONGO: ToAsyncEnumerable streams filtered, ordered rows.
    [Fact]
    public async Task Qex003_ToAsyncEnumerableStreamsRows()
    {
        var token = TestContext.Current.CancellationToken;
        var context = LiveContext(out var client, out var database);
        using var _ = client;
        try
        {
            Seed(context);

            var names = new List<string>();
            await foreach (var name in context.From<Item>().Where(x => x.Rank >= 2).OrderByDescending(x => x.Rank)
                               .Select(x => x.Name).ToAsyncEnumerable(token))
                names.Add(name);

            names.Should().Equal("C", "B");
        }
        finally
        {
            context.Dispose();
            await client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, CancellationToken.None);
        }
    }

    // QLN-001-MONGO: AsQueryable().Where().Select() over a mapped source.
    [Fact]
    public async Task Qln001_AsQueryableWhereSelect()
    {
        var context = LiveContext(out var client, out var database);
        using var _ = client;
        try
        {
            Seed(context);

            var names = context.From<Item>().AsQueryable().Where(x => x.Rank >= 2).Select(x => x.Name).ToList();

            names.Should().BeEquivalentTo("B", "C");
        }
        finally
        {
            context.Dispose();
            await client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, CancellationToken.None);
        }
    }

    // QLN-002-MONGO: IRepository<T> itself is the root of a simple LINQ query.
    [Fact]
    public async Task Qln002_RepositoryRootLinq()
    {
        var context = LiveContext(out var client, out var database);
        using var _ = client;
        try
        {
            Seed(context);
            var repositories = new ItemRepositories(context);
            IQueryable<Item> root = repositories.Items;

            var names = root.Where(x => x.Code == "a").Select(x => x.Name).ToList();

            names.Should().Equal("A");
        }
        finally
        {
            context.Dispose();
            await client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, CancellationToken.None);
        }
    }

    // DCX-001-MONGO: IDataContext disposal releases the context; further queries fail
    // with ObjectDisposedException and repeated disposal is a no-op. No server round-trip.
    [Fact]
    public async Task Dcx001_DisposeBlocksFurtherQueries()
    {
        using var client = new MongoClient("mongodb://127.0.0.1:1");
        var context = new DataContextBuilder().UseMongoDB(client.GetDatabase("unused")).CreateDataContext();

        context.Dispose();
        FluentActions.Invoking(() => context.From<Item>().Where(x => x.Code == "a").ToList())
            .Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => context.Dispose()).Should().NotThrow();

        var asyncContext = new DataContextBuilder().UseMongoDB(client.GetDatabase("unused")).CreateDataContext();
        await asyncContext.DisposeAsync();
        FluentActions.Invoking(() => asyncContext.From<Item>().ToList())
            .Should().Throw<ObjectDisposedException>();
    }

    // DCX-002-MONGO: the context is resolved as scoped IDataContext through the core DI
    // registration composed with the provider's UseMongoDB builder extension.
    [Fact]
    public void Dcx002_DiRegistrationResolvesMongoContext()
    {
        using var client = new MongoClient("mongodb://127.0.0.1:1");
        var services = new ServiceCollection();
        services.AddNextOrmContext(builder => builder.UseMongoDB(client.GetDatabase("unused")));
        using var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<IDataContext>();
        context.Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IDataContext>().Should().BeSameAs(context);

        scope.Dispose();
        FluentActions.Invoking(() => context.From<Item>().ToList())
            .Should().Throw<ObjectDisposedException>();
    }

    // SPE-001-MONGO: the IDataContext planning role (IQueryMaterializer.GetPreparedQueryCommand)
    // prepares a typed command and the execution role runs it (live, when NEXTORM_MONGODB_TEST_URI
    // is set); after disposal the prepared command refuses to run. Preparation needs no round-trip.
    [Fact]
    public async Task Spe001_DataContextRolesPrepareViaIDataContext()
    {
        using var client = new MongoClient("mongodb://127.0.0.1:1");
        var context = new DataContextBuilder().UseMongoDB(client.GetDatabase("unused")).CreateDataContext();
        IDataContext dataContext = context;
        var command = context.From<Item>().Where(x => x.Code == "a").Select(x => x.Name);

        var prepared = dataContext.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);

        prepared.Should().NotBeNull();

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NEXTORM_MONGODB_TEST_URI")))
        {
            var liveContext = LiveContext(out var liveClient, out var liveDatabase);
            using var _liveClient = liveClient;
            try
            {
                Seed(liveContext);
                IDataContext liveDataContext = liveContext;
                var liveCommand = liveContext.From<Item>().Where(x => x.Code == "a").Select(x => x.Name);
                var livePrepared = liveDataContext.GetPreparedQueryCommand(liveCommand, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);

                livePrepared.ToList(liveDataContext).Should().Equal("A");
            }
            finally
            {
                liveContext.Dispose();
                await liveClient.DropDatabaseAsync(liveDatabase.DatabaseNamespace.DatabaseName, CancellationToken.None);
            }
        }

        context.Dispose();
        FluentActions.Invoking(() => prepared.ToList(dataContext))
            .Should().Throw<ObjectDisposedException>();
    }

    private sealed class ItemRepositories(IDataContext dataContext) : RepositoryContext(dataContext)
    {
        public IRepository<Item> Items => Repository<Item>();
    }

    public sealed class Item
    {
        [Key] public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int Rank { get; set; }
    }
}
