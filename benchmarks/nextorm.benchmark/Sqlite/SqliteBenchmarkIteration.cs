using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Dapper;
using LinqToDB;
using IDataContext = NextORM.Core.IDataContext;
using Microsoft.Extensions.Logging;
using BenchmarkDotNet.Jobs;
using NextORM.Core;

namespace NextORM.Benchmark;

//[SimpleJob(RuntimeMoniker.Net70, baseline: true)]
[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class SqliteBenchmarkIteration
{
    private readonly IDataContext _db;
    private readonly TestDataRepository _ctx;
    private readonly IPreparedStreamingQueryCommand<SimpleEntity> _cmd;
    private readonly IPreparedBufferedQueryCommand<SimpleEntity> _cmdToList;
    private readonly IPreparedQueryCommand<SimpleEntity> _cmdManualToList;
    private readonly EFDataContext _efCtx;
    private readonly SqliteConnection _conn;
    private readonly Func<EFDataContext, IAsyncEnumerable<SimpleEntity>> _efCompiled = EF.CompileAsyncQuery((EFDataContext ctx) => ctx.SimpleEntities);
    private readonly Linq2DbDataRepository _linq2Db;
    private readonly ILoggerFactory? _logFactory;
    public SqliteBenchmarkIteration() : this(false) { }
    public SqliteBenchmarkIteration(bool withLogging = false)
    {
        var builder = new DataContextBuilder();
        builder.UseSqliteSession(BenchDb.FilePath);
        if (withLogging)
        {
            _logFactory = LoggerFactory.Create(config => config.AddConsole().SetMinimumLevel(LogLevel.Debug));
            builder.UseLoggerFactory(_logFactory);
            builder.LogSensitiveData(true);
        }
        _db = (IDataContext)builder.CreateDataSession();
        _ctx = new TestDataRepository(_db);
        ((IConnectionManager)_db).EnsureConnectionOpen();

        _cmd = _ctx.SimpleEntity.PrepareStreaming();

        _cmdToList = _ctx.SimpleEntity.PrepareBuffered();

        _cmdManualToList = _ctx.SimpleEntity.PrepareFromSql("select id from simple_entity");

        var efBuilder = new DbContextOptionsBuilder<EFDataContext>();
        efBuilder.UseSqlite(@$"Filename={BenchDb.FilePath}");
        efBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        if (withLogging)
        {
            efBuilder.UseLoggerFactory(_logFactory);
            efBuilder.EnableSensitiveDataLogging(true);
        }

        _efCtx = new EFDataContext(efBuilder.Options);

        _conn = new SqliteConnection(((SqliteDataSession)_ctx.DataContext).ConnectionString);
        _conn.Open();

        _linq2Db = new Linq2DbDataRepository();
    }
    [Benchmark()]
    public async Task Nextorm_Prepared_AsyncStream()
    {
        await foreach (var row in _cmd.ToAsyncEnumerable(_db))
        {
        }
    }
    // [Benchmark(Baseline = true)]
    // public async Task NextormPrepared()
    // {
    //     foreach (var row in await _cmd.Exec())
    //     {
    //     }
    // }
    [Benchmark()]
    public async Task Nextorm_Prepared_ToListAsync()
    {
        foreach (var row in await _cmdToList.ToListAsync(_db))
        {
        }
    }
    [Benchmark()]
    public async Task Nextorm_PreparedManualSql_ToListAsync()
    {
        foreach (var row in await _cmdManualToList.ToListAsync(_db))
        {
        }
    }
    // [Benchmark()]
    // public async Task NextormCached()
    // {
    //     foreach (var row in await _ctx.SimpleEntity.Select(entity => new { entity.Id }).Exec())
    //     {
    //     }
    // }
    [Benchmark()]
    public async Task Nextorm_Cached_ToListAsync()
    {
        foreach (var row in await _ctx.SimpleEntity.ToListAsync())
        {
        }
    }
    [Benchmark()]
    public async Task Nextorm_CachedManualSql_ToListAsync()
    {
        var cmd = _ctx.SimpleEntity.WithSql("select id from simple_entity");
        foreach (var row in await cmd.ToListAsync())
        {
        }
    }
    // [Benchmark]
    // public async Task EFCore()
    // {
    //     foreach (var row in await _efCtx.SimpleEntities.ToListAsync())
    //     {
    //     }
    // }
    // [Benchmark]
    // public async Task EFCoreAny()
    // {
    //     await _efCtx.SimpleEntities.Select(entity => new { entity.Id }).AnyAsync();
    // }
    // [Benchmark]
    // public async Task EFCoreStream()
    // {
    //     await foreach (var row in _efCtx.SimpleEntities.Select(entity => new { entity.Id }).AsAsyncEnumerable())
    //     {
    //     }
    // }
    [Benchmark]
    public async Task EFCore_Compiled_ToListAsync()
    {
        foreach (var row in await _efCompiled(_efCtx).ToListAsync())
        {
        }
    }
    [Benchmark]
    public async Task Dapper_AsyncStream()
    {
        await foreach (var row in _conn.QueryUnbufferedAsync<SimpleEntity>("select id from simple_entity"))
        {
        }
    }
    [Benchmark]
    public async Task DapperAsync()
    {
        foreach (var row in await _conn.QueryAsync<SimpleEntity>("select id from simple_entity"))
        {
        }
    }
    [Benchmark]
    public async Task Linq2Db_ToListAsync()
    {
        foreach (var row in await _linq2Db.ToListSimpleAsync())
        {
        }
    }
    [Benchmark]
    public async Task Linq2Db_AsyncStream()
    {
        await foreach (var row in _linq2Db.StreamSimpleAsync())
        {
        }
    }
    [Benchmark]
    public long Linq2Db_Compiled_ToList()
    {
        _sink = _l2dbAllSimple(_linq2Db.Db).Count;
        return _sink;
    }

    private long _sink;
    private static readonly Func<LinqToDB.IDataContext, List<Linq2DbSimpleEntity>> _l2dbAllSimple = LinqToDB.CompiledQuery.Compile(
        (LinqToDB.IDataContext db) => db.GetTable<Linq2DbSimpleEntity>().ToList());
}
