using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Dapper;
using LinqToDB;
using IDataContext = NextORM.Core.IDataContext;
using Microsoft.Extensions.Logging;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Columns;
using NextORM.Core;

namespace NextORM.Benchmark;

//[SimpleJob(RuntimeMoniker.Net70, baseline: true)]
[GroupBenchmarksBy(BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByJob, BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByCategory)]
[HideColumns(Column.Job, Column.RatioSD, Column.Error, Column.StdDev)]
[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class SqliteBenchmarkWhere
{
    const int Iterations = 100;
    private readonly IDataContext _db;
    private readonly TestDataRepository _ctx;
    private readonly IPreparedStreamingQueryCommand<SimpleEntity> _cmd;
    private readonly IPreparedBufferedQueryCommand<SimpleEntity> _cmdToList;
    private readonly EFDataContext _efCtx;
    private readonly SqliteConnection _conn;
    private readonly Func<EFDataContext, int, IAsyncEnumerable<SimpleEntity>> _efCompiled = EF.CompileAsyncQuery((EFDataContext ctx, int i) => ctx.SimpleEntities.Where(it => it.Id == i));
    private readonly Linq2DbDataRepository _linq2Db;
    private readonly ILoggerFactory? _logFactory;
    public SqliteBenchmarkWhere() : this(false) { }
    public SqliteBenchmarkWhere(bool withLogging = false)
    {
        var builder = new DataContextBuilder();
        var filepath = BenchDb.FilePath;
        builder.UseSqliteSession(filepath);
        if (withLogging)
        {
            _logFactory = LoggerFactory.Create(config => config.AddConsole().SetMinimumLevel(LogLevel.Debug));
            builder.UseLoggerFactory(_logFactory);
            builder.LogSensitiveData(true);
        }
        _db = (IDataContext)builder.CreateDataSession();
        _ctx = new TestDataRepository(_db);
        ((IConnectionManager)_db).EnsureConnectionOpen();

        _cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).PrepareStreaming();

        _cmdToList = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).PrepareBuffered();

        var efBuilder = new DbContextOptionsBuilder<EFDataContext>();
        efBuilder.UseSqlite(@$"Filename={filepath}");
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
    //[BenchmarkCategory("Stream")]
    public async Task Nextorm_Prepared_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
        {
            await foreach (var row in _cmd.ToAsyncEnumerable(_db, i))
            {
            }
        }
    }
    [Benchmark()]
    //[BenchmarkCategory("Buffered")]
    public async Task Nextorm_Prepared_ToListAsync()
    {
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var row in await _cmdToList.ToListAsync(_db, i))
            {
            }
        }
    }
    // [Benchmark()]
    // public async Task Nextorm()
    // {
    //     for (var i = 0; i < Iterations; i++)
    //     {
    //         var p = i;
    //         // var cmd = new QueryCommand<SimpleEntity>(_ctx.DataProvider,
    //         //     (ISimpleEntity entity) => new SimpleEntity { Id = entity.Id },
    //         //     (ISimpleEntity it) => it.Id == p);
    //         var cmd = _ctx.SimpleEntity.Where(it => it.Id == p).Select(entity => new { entity.Id });
    //         cmd.Cache = false;
    //         // cmd.PrepareCommand(CancellationToken.None);
    //         await foreach (var row in cmd)
    //         {
    //         }
    //     }
    // }
    // [Benchmark()]
    // //[BenchmarkCategory("Stream")]
    // public async Task NextormCachedParamStream()
    // {
    //     var cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(entity => new { entity.Id }).Prepare(false);
    //     for (var i = 0; i < Iterations; i++)
    //     {
    //         foreach (var row in await _db.AsEnumerableAsync(cmd, i))
    //         {
    //         }
    //     }
    // }
    [Benchmark()]
    //[BenchmarkCategory("Stream")]
    public async Task Nextorm_Cached_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
        {
            var cmd = _ctx.SimpleEntity.Where(it => it.Id == i).Select(entity => new { entity.Id });
            await foreach (var row in cmd.ToAsyncEnumerable())
            {
            }
        }
    }
    [Benchmark()]
    [BenchmarkCategory("acceptance")]
    //[BenchmarkCategory("Stream")]
    public async Task Nextorm_Cached_ToListAsync()
    {
        for (var i = 0; i < Iterations; i++)
        {
            var cmd = _ctx.SimpleEntity.Where(it => it.Id == i).Select(entity => new { entity.Id });
            foreach (var row in await cmd.ToListAsync())
            {
            }
        }
    }
    [Benchmark()]
    //[BenchmarkCategory("Buffered")]
    public async Task Nextorm_CachedForLoop_ToListAsync()
    {
        var cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(entity => new { entity.Id }).PrepareBuffered();
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var row in await cmd.ToListAsync(_db, i))
            {
            }
        }
    }
    // [Benchmark()]
    // //[BenchmarkCategory("Stream")]
    // public async Task Nextorm_CachedParams_ToListAsync()
    // {
    //     for (var i = 0; i < Iterations; i++)
    //     {
    //         var cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(entity => new { entity.Id });
    //         foreach (var row in await cmd.ToListAsync(i))
    //         {
    //         }
    //     }
    // }
    [Benchmark]
    //[BenchmarkCategory("Buffered")]
    public async Task EFCore_ToListAsync()
    {
        for (var i = 0; i < Iterations; i++)
        {
            var p = i;
            foreach (var row in await _efCtx.SimpleEntities.Where(it => it.Id == p).Select(entity => new { entity.Id }).ToListAsync())
            {
            }
        }
    }
    [Benchmark]
    //[BenchmarkCategory("Stream")]
    public async Task EFCore_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
        {
            await foreach (var row in _efCtx.SimpleEntities.Where(it => it.Id == i).Select(entity => new { entity.Id }).AsAsyncEnumerable())
            {
            }
        }
    }
    [Benchmark]
    //[BenchmarkCategory("Stream")]
    public async Task EFCore_Compiled_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
        {
            await foreach (var row in _efCompiled(_efCtx, i))
            {
            }
        }
    }
    [Benchmark]
    //[BenchmarkCategory("Buffered")]
    public async Task Dapper_Async()
    {
        for (var i = 0; i < Iterations; i++)
            foreach (var row in await _conn.QueryAsync<SimpleEntity>("select id from simple_entity where id=@id", new { id = i }))
            {
            }
    }
    [Benchmark]
    //[BenchmarkCategory("Stream")]
    public async Task Dapper_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
            await foreach (var row in _conn.QueryUnbufferedAsync<SimpleEntity>("select id from simple_entity where id=@id", new { id = i }))
            {
            }
    }
    [Benchmark]
    public async Task Linq2Db_ToListAsync()
    {
        for (var i = 0; i < Iterations; i++)
            foreach (var row in await _linq2Db.WhereIdsToListAsync(i))
            {
            }
    }
    [Benchmark]
    public async Task Linq2Db_AsyncStream()
    {
        for (var i = 0; i < Iterations; i++)
            await foreach (var row in _linq2Db.WhereIdsStreamAsync(i))
            {
            }
    }
    [Benchmark]
    public long Linq2Db_Compiled_ToList()
    {
        long n = 0;
        for (var i = 0; i < Iterations; i++)
            n += _l2dbWhere(_linq2Db.Db, i).Count;
        _sink = n;
        return n;
    }

    private long _sink;
    private static readonly Func<LinqToDB.IDataContext, int, List<int>> _l2dbWhere = LinqToDB.CompiledQuery.Compile(
        (LinqToDB.IDataContext db, int id) => db.GetTable<Linq2DbSimpleEntity>().Where(it => it.Id == id).Select(it => it.Id).ToList());
}
