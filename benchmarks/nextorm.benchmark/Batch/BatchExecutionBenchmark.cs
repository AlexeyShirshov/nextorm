using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Dapper;
using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;
using DataContext = NextORM.Core.DataContext;

namespace NextORM.Benchmark;

/// <summary>
/// Runs two parameterized primary-key lookups against the same open connection.
/// Compares NextORM's prepared and direct batches, and compares building and executing two separate typed
/// queries across NextORM, linq2db, and EF Core. Dapper's handwritten SQL is a separate reference.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public abstract class BatchExecutionBenchmark
{
    private const string DapperBatchSql = """
        SELECT value FROM batch_execution WHERE id = @id;
        SELECT value FROM batch_execution WHERE id = @secondId;
        """;

    private DbConnection _connection = null!;
    private DataContext _cached = null!;
    private DataContext _uncached = null!;
    private PreparedBatch _prepared = null!;
    private DataConnection _linq2Db = null!;
    private BatchEfContext _efCore = null!;
    private int _lastId = 2;

    protected abstract DbConnection CreateConnection();
    protected abstract DataContext CreateNextormContext(DbConnection connection, DataContextBuilder options);
    protected abstract IDataProvider GetLinq2DbProvider(DbConnection connection);
    protected abstract void ConfigureEfCore(DbContextOptionsBuilder options, DbConnection connection);

    protected virtual void VerifyConnection(DbConnection connection) { }

    [GlobalSetup]
    public void Setup()
    {
        _connection = CreateConnection();
        _connection.Open();
        VerifyConnection(_connection);
        using (var seed = _connection.CreateCommand())
        {
            seed.CommandText = """
                CREATE TEMP TABLE batch_execution (id INTEGER PRIMARY KEY, value INTEGER NOT NULL);
                INSERT INTO batch_execution (id, value) VALUES (1, 11), (2, 29);
                """;
            seed.ExecuteNonQuery();
        }

        _cached = CreateNextormContext(_connection, new DataContextBuilder().UseQueryCache(true));
        _uncached = CreateNextormContext(_connection, new DataContextBuilder().UseQueryCache(false));
        _prepared = _cached.CreateBatchBuilder()
            .AddQuery(_cached.From<BatchRow>()
                .Where(row => row.Id == SqlFunctions.Parameter<int>(0)).Select(row => row.Value))
            .AddQuery(_cached.From<BatchRow>()
                .Where(row => row.Id == SqlFunctions.Parameter<int>(1)).Select(row => row.Value))
            .Prepare();
        _linq2Db = new DataConnection(new DataOptions().UseConnection(GetLinq2DbProvider(_connection), _connection));
        var efOptions = new DbContextOptionsBuilder<BatchEfContext>();
        ConfigureEfCore(efOptions, _connection);
        _efCore = new BatchEfContext(efOptions.Options);

        // Warm each path and verify ordered results with different values bound to the same SQL shape.
        VerifyResults(firstId: 1, expected: (11, 29));
        var templateHits = _cached.BatchReadTemplateHits;
        var executableHits = _cached.BatchExecutableCacheHits;
        VerifyResults(firstId: 2, expected: (29, 11));

        if (_cached.BatchReadTemplateHits != templateHits + 2
            || _cached.BatchExecutableCacheHits != executableHits + 2
            || _uncached.BatchReadTemplateHits != 0
            || _uncached.BatchExecutableCacheHits != 0)
        {
            throw new InvalidOperationException("The enabled and disabled batch cache paths did not behave as expected.");
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _efCore?.Dispose();
        _linq2Db?.Dispose();
        _uncached?.Dispose();
        _cached?.Dispose();
        _connection?.Dispose();
    }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("NextORM batch cache")]
    public (int First, int Second) Nextorm_Batch_Cached() => ExecuteNextormBatch(_cached);

    [Benchmark]
    [BenchmarkCategory("NextORM batch cache")]
    public (int First, int Second) Nextorm_Batch_Uncached() => ExecuteNextormBatch(_uncached);

    [Benchmark]
    [BenchmarkCategory("NextORM batch cache")]
    public (int First, int Second) Nextorm_Batch_Prepared()
    {
        var (id, secondId) = NextKeys();
        var results = _prepared.Execute(id, secondId);
        return (results.Read<int>().Single(), results.Read<int>().Single());
    }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Separate LINQ queries")]
    public (int First, int Second) Nextorm_Separate_Cached()
    {
        var (id, secondId) = NextKeys();
        return (NextormQuery(_cached, id).ToList().Single(), NextormQuery(_cached, secondId).ToList().Single());
    }

    [Benchmark]
    [BenchmarkCategory("Separate LINQ queries")]
    public (int First, int Second) Linq2Db_Separate_Cached()
    {
        var (id, secondId) = NextKeys();
        return (Read(id), Read(secondId));

        int Read(int key) => _linq2Db.GetTable<BatchRow>()
            .Where(row => row.Id == key).Select(row => row.Value).ToList().Single();
    }

    [Benchmark]
    [BenchmarkCategory("Separate LINQ queries")]
    public (int First, int Second) EFCore_Separate_Cached()
    {
        var (id, secondId) = NextKeys();
        return (Read(id), Read(secondId));

        int Read(int key) => _efCore.Rows.Where(row => row.Id == key).Select(row => row.Value).ToList().Single();
    }

    [Benchmark]
    [BenchmarkCategory("Raw SQL reference")]
    public (int First, int Second) Dapper_RawSql_Batch()
    {
        var (id, secondId) = NextKeys();
        using var results = _connection.QueryMultiple(DapperBatchSql, new { id, secondId });
        return (results.Read<int>().Single(), results.Read<int>().Single());
    }

    private (int First, int Second) ExecuteNextormBatch(DataContext context)
    {
        var (id, secondId) = NextKeys();
        var results = context.CreateBatchBuilder()
            .AddQuery(NextormQuery(context, id))
            .AddQuery(NextormQuery(context, secondId))
            .Execute();
        return (results.Read<int>().Single(), results.Read<int>().Single());
    }

    private static QueryCommand<int> NextormQuery(DataContext context, int key)
        => context.From<BatchRow>().Where(row => row.Id == key).Select(row => row.Value);

    private (int First, int Second) NextKeys()
    {
        _lastId = 3 - _lastId;
        return (_lastId, 3 - _lastId);
    }

    private void VerifyResults(int firstId, (int First, int Second) expected)
    {
        // Start every backend with the same pair without resetting keys inside timed operations.
        Verify(Nextorm_Batch_Cached);
        Verify(Nextorm_Batch_Uncached);
        Verify(Nextorm_Batch_Prepared);
        Verify(Nextorm_Separate_Cached);
        Verify(Linq2Db_Separate_Cached);
        Verify(EFCore_Separate_Cached);
        Verify(Dapper_RawSql_Batch);

        void Verify(Func<(int First, int Second)> execute)
        {
            _lastId = 3 - firstId;
            var actual = execute();
            if (actual != expected)
            {
                throw new InvalidOperationException($"{execute.Method.Name} returned {actual}; expected {expected}.");
            }
        }
    }

    [Table("batch_execution")]
    [LinqToDB.Mapping.Table("batch_execution")]
    private sealed class BatchRow
    {
        [Column("id")]
        [LinqToDB.Mapping.Column("id")]
        public int Id { get; set; }

        [Column("value")]
        [LinqToDB.Mapping.Column("value")]
        public int Value { get; set; }
    }

    private sealed class BatchEfContext(DbContextOptions<BatchEfContext> options) : DbContext(options)
    {
        public DbSet<BatchRow> Rows => Set<BatchRow>();
    }
}
