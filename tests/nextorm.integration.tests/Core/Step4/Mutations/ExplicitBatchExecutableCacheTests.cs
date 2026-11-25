using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class SqliteExplicitBatchExecutableCacheTests
{
    [Fact]
    public async Task CompatibleBatchRebindsThroughSyncAndAsyncTerminals()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeFalse();

        Batch(context, 1).ToList().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(0);

        var rows = await Batch(context, 2).ToListAsync(TestContext.Current.CancellationToken);
        rows.Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task OrderedShapeKeepsTwoResultSetsAndTheirCurrentBindings()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;

        BatchResult first = await context.CreateBatchBuilder()
            .AddQuery(Read(context, 1)).AddQuery(Read(context, 2)).ExecuteAsync(token);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);

        var second = context.CreateBatchBuilder()
            .AddQuery(Read(context, 2)).AddQuery(Read(context, 1)).Execute();
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var different = context.CreateBatchBuilder().AddQuery(Read(context, 1))
            .AddQuery(context.From<Row>().Where(row => row.Id == 2).Select(row => row.Id + 10)).Execute();
        different.Read<int>().Should().Equal(1);
        different.Read<int>().Should().Equal(12);
        context.BatchExecutableCacheHits.Should().Be(1, "different complete SQL must not check out the old executable");
    }

    [Fact]
    public void ARepeatRunsTheWriteAndUsesOnlyTheCurrentTransaction()
    {
        using var context = OpenDatabase();
        using (var transaction = ((ITransactionManager)context).BeginTransaction())
        {
            InsertAndRead(context, 3).Should().Equal(3);
            transaction.Rollback();
        }

        InsertAndRead(context, 4).Should().Equal(4);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 4);
    }

    [Fact]
    public void OptOutAndConnectionResetDoNotCheckOutAnOldExecutable()
    {
        using var context = OpenDatabase();
        using var other = OpenDatabase();
        Batch(context, 1).ToList().Should().Equal(1);
        Batch(other, 2).ToList().Should().Equal(2);
        other.BatchExecutableCacheHits.Should().Be(0);

        var optedOut = Read(context, 2);
        optedOut.Cache = false;
        context.CreateBatchBuilder().Query(optedOut).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(0);

        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.GetConnection().Close();
        Seed(context);

        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1, "closing the connection retires the old executable");
        Batch(context, 1).ToList().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(2);

        context.PurgeQueryCache();
        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task EarlyStreamDisposalDoesNotRepublishTheLeasedExecutable()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);

        await using (var stream = BatchAtLeast(context, 1).ToAsyncEnumerable(token).GetAsyncEnumerator(token))
        {
            (await stream.MoveNextAsync()).Should().BeTrue();
            stream.Current.Should().Be(1);
            context.BatchExecutableCacheHits.Should().Be(1);
        }

        BatchAtLeast(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1, "an incomplete reader's executable is discarded");
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);
        context.BatchExecutableCacheHits.Should().Be(2, "the next completed execution provides a usable executable");
    }

    private static SqliteDataContext OpenDatabase()
    {
        var context = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        try
        {
            Seed(context);
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static void Seed(DataContext context)
    {
        context.EnsureConnectionOpen();
        using var ddl = context.CreateCommand("""
            CREATE TABLE batch_cache_419 (id INTEGER PRIMARY KEY);
            INSERT INTO batch_cache_419 VALUES (1), (2);
            """);
        ddl.ExecuteNonQuery();
    }

    private static QueryCommand<int> Read(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Id);

    private static BatchQuery<int> Batch(DataContext context, int id)
        => context.CreateBatchBuilder().Query(Read(context, id));

    private static BatchQuery<int> BatchAtLeast(DataContext context, int id)
        => context.CreateBatchBuilder().Query(context.From<Row>().Where(row => row.Id >= id).OrderBy(row => row.Id).Select(row => row.Id));

    private static List<int> InsertAndRead(DataContext context, int id)
        => context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, id))
            .Query(Read(context, id)).ToList();

    [Table("batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }
    }
}

[Collection("Postgres")]
public sealed class PostgresExplicitBatchExecutableCacheTests
{
    [Fact]
    public async Task NativeBatchRebindsEveryChildBeforeItsNextExecution()
    {
        var provider = PostgresTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var context = (DataContext)provider.CreateContext();
        context.EnsureConnectionOpen();
        using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419 (id INTEGER PRIMARY KEY);
            INSERT INTO batch_cache_419 VALUES (1), (2), (3), (4);
            """))
        {
            setup.ExecuteNonQuery();
        }
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();

        var first = await Run(context, 1, 2);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(0);

        var second = await Run(context, 3, 4);
        second.Read<int>().Should().Equal(3);
        second.Read<int>().Should().Equal(4);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    private static Task<BatchResult> Run(DataContext context, int first, int second)
        => context.CreateBatchBuilder().AddQuery(Read(context, first)).AddQuery(Read(context, second))
            .ExecuteAsync(TestContext.Current.CancellationToken);

    private static QueryCommand<int> Read(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Id);

    [Table("batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }
    }
}
