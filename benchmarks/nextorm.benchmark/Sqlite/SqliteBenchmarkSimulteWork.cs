using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Dapper;
using Microsoft.Extensions.Logging;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Columns;
using NextORM.Core;

namespace NextORM.Benchmark;

[GroupBenchmarksBy(BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByJob, BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByCategory)]
[HideColumns(Column.Job, Column.Runtime, Column.RatioSD, Column.Error, Column.StdDev)]
[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class SqliteBenchmarkSimulateWork
{
    const int WorkDuration = 1;
    const int WorkIterations = 1000;
    const int SmallIterations = 10;
    const int LargeListSize = 500;
    private readonly IDataContext _db;
    private readonly TestDataRepository _ctx;
    private readonly IPreparedStreamingQueryCommand<LargeEntity> _cmd;
    private readonly IPreparedBufferedQueryCommand<LargeEntity> _cmdToList;
    private readonly EFDataContext _efCtx;
    private readonly SqliteConnection _conn;
    private readonly IPreparedBufferedQueryCommand<SimpleEntity?> _cmdInner;
    private readonly Func<EFDataContext, IAsyncEnumerable<LargeEntity>> _efCompiled = EF.CompileAsyncQuery((EFDataContext ctx) => ctx.LargeEntities.Where(it => it.Id < LargeListSize));
    private readonly Func<EFDataContext, long, int, Task<SimpleEntity?>> _efInnerCompiled = EF.CompileAsyncQuery((EFDataContext ctx, long id, int i) => ctx.SimpleEntities.Where(it => (it.Id - i) == id).FirstOrDefault());
    private readonly Linq2DbDataRepository _linq2Db;
    private readonly ILoggerFactory? _logFactory;
    public SqliteBenchmarkSimulateWork() : this(false) { }
    public SqliteBenchmarkSimulateWork(bool withLogging = false)
    {
        var builder = new DataContextBuilder();
        var filepath = BenchDb.FilePath;
        _conn = new SqliteConnection($"Data Source='{filepath}'");
        _conn.Open();

        builder.UseSqliteSession(_conn);
        if (withLogging)
        {
            _logFactory = LoggerFactory.Create(config => config.AddConsole().SetMinimumLevel(LogLevel.Debug));
            builder.UseLoggerFactory(_logFactory);
            builder.LogSensitiveData(true);
        }
        _db = (IDataContext)builder.CreateDataSession();
        _ctx = new TestDataRepository(_db);
        ((IConnectionManager)_ctx.DataContext).EnsureConnectionOpen();

        _cmd = _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new LargeEntity { Id = entity.Id, Str = entity.Str, Dt = entity.Dt }).PrepareStreaming();

        _cmdToList = _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new LargeEntity { Id = entity.Id, Str = entity.Str, Dt = entity.Dt }).PrepareBuffered();

        _cmdInner = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0) + SqlFunctions.Parameter<int>(1)).FirstOrFirstOrDefaultCommand().PrepareBuffered();

        var efBuilder = new DbContextOptionsBuilder<EFDataContext>();
        efBuilder.UseSqlite(_conn);
        efBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        if (withLogging)
        {
            efBuilder.UseLoggerFactory(_logFactory);
            efBuilder.EnableSensitiveDataLogging(true);
        }

        _efCtx = new EFDataContext(efBuilder.Options);

        _linq2Db = new Linq2DbDataRepository();
    }
    // [Benchmark()]
    // public async Task NextormPreparedAsync()
    // {
    //     await foreach (var row in _cmd)
    //     {
    //         await DoWork();
    //         for (var i = 0; i < SmallIterations; i++)
    //         {
    //             var p = i;
    //             var s = _ctx.SimpleEntity.Where(it => it.Id == (row.Item1 + p)).Select(entity => new { entity.Id }).FirstOrDefaultAsync();
    //         }
    //     }
    // }
    [Benchmark()]
    public async Task Nextorm_Prepared_AsyncStream()
    {
        await foreach (var row in _cmd.ToAsyncEnumerable(_db))
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                _ = await _cmdInner.FirstOrDefaultAsync(_db, row.Id, i);
            }
        }
    }
    // [Benchmark()]
    // public async Task NextormPreparedFetch()
    // {
    //     await foreach (var row in _cmd.Pipeline())
    //     {
    //         await DoWork();
    //         for (var i = 0; i < SmallIterations; i++)
    //         {
    //             var p = i;
    //             var s = (await _ctx.SimpleEntity.Where(it => it.Id == (row.Item1 + p)).Select(entity => new { entity.Id }).Exec()).FirstOrDefault();
    //         }
    //     }
    // }
    [Benchmark(Baseline = true)]
    public async Task Nextorm_Prepared_ToListAsync()
    {
        foreach (var row in await _cmdToList.ToListAsync(_db))
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                await _cmdInner.FirstOrDefaultAsync(_db, row.Id, i);
                //var s = await _cmdInner.AnyAsync(row.Item1, i);
            }
        }
    }
    [Benchmark()]
    public async Task Nextorm_Cached_AsyncStream()
    {
        await foreach (var row in _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).ToAsyncEnumerable())
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                _ = await _ctx.SimpleEntity.Where(it => it.Id == row.Id + i).Select(entity => new { entity.Id }).FirstOrDefaultAsync();
            }
        }
    }
    // [Benchmark()]
    // public async Task NextormCachedFetch()
    // {
    //     await foreach (var row in _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).Pipeline())
    //     {
    //         await DoWork();
    //         for (var i = 0; i < SmallIterations; i++)
    //         {
    //             var p = i;
    //             var s = (await _ctx.SimpleEntity.Where(it => it.Id == row.Id + p).Select(entity => new { entity.Id }).Exec()).FirstOrDefault();
    //         }
    //     }
    // }
    [Benchmark()]
    public void Nextorm_Cached_ToList()
    {
        foreach (var row in _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).ToList())
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                _ = _ctx.SimpleEntity.Where(it => it.Id == row.Id + i).Select(entity => new { entity.Id }).FirstOrDefault();
            }
        }
    }
    [Benchmark()]
    public async Task Nextorm_PreparedForLoop_ToListAsync()
    {
        var cmdInner = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0) + SqlFunctions.Parameter<int>(1)).FirstOrFirstOrDefaultCommand(entity => new { entity.Id }).PrepareBuffered();
        foreach (var row in await _ctx.LargeEntity.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).ToListAsync())
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                await cmdInner.FirstOrDefaultAsync(_db, row.Id, i);
            }
        }
    }
    // [Benchmark]
    // public async Task EFCore()
    // {
    //     foreach (var row in await _efCtx.LargeEntities.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).ToListAsync())
    //     {
    //         await DoWork();
    //         for (var i = 0; i < SmallIterations; i++)
    //         {
    //             var p = i;
    //             var s = (await _efCtx.SimpleEntities.Where(it => it.Id == (row.Id + p)).Select(entity => new { entity.Id }).ToListAsync()).FirstOrDefault();
    //         }
    //     }
    // }
    // [Benchmark]
    // public async Task EFCoreStream()
    // {
    //     await foreach (var row in _efCtx.LargeEntities.Where(it => it.Id < LargeListSize).Select(entity => new { entity.Id, entity.Str, entity.Dt }).AsAsyncEnumerable())
    //     {
    //         await DoWork();
    //         for (var i = 0; i < SmallIterations; i++)
    //         {
    //             var p = i;
    //             var s = (await _efCtx.SimpleEntities.Where(it => it.Id == (row.Id + p)).Select(entity => new { entity.Id }).AsAsyncEnumerable().ToListAsync()).FirstOrDefault();
    //         }
    //     }
    // }
    [Benchmark]
    public async Task EFCore_Compiled_ToListAsync()
    {
        foreach (var row in await _efCompiled(_efCtx).ToListAsync())
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                await _efInnerCompiled(_efCtx, row.Id, i);
            }
        }
    }
    [Benchmark()]
    public async Task Dapper_Async()
    {
        foreach (var row in await _conn.QueryAsync<LargeEntity>("select id, someString as str, dt from large_table where id < @limit", new { limit = LargeListSize }))
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                var p = i;
                await _conn.QueryFirstOrDefaultAsync<SimpleEntity>("select id from simple_entity where id=@id+@p", new { id = row.Id, p });
                // var s = (await _conn.QueryAsync<SimpleEntity>("select id from simple_entity where id=@id+@p", new { id = row.Id, p })).FirstOrDefault();
            }
        }
    }
    [Benchmark()]
    public async Task Dapper_AsyncStream()
    {
        await foreach (var row in _conn.QueryUnbufferedAsync<LargeEntity>("select id, someString as str, dt from large_table where id < @limit", new { limit = LargeListSize }))
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                var p = i;
                await _conn.QueryFirstOrDefaultAsync<SimpleEntity>("select id from simple_entity where id=@id+@p", new { id = row.Id, p });
                // var s = (await _conn.QueryAsync<SimpleEntity>("select id from simple_entity where id=@id+@p", new { id = row.Id, p })).FirstOrDefault();
            }
        }
    }
    [Benchmark()]
    public async Task Linq2Db_ToListAsync()
    {
        foreach (var row in await _linq2Db.LargeLessThanToListAsync(LargeListSize))
        {
            for (var i = 0; i < SmallIterations; i++)
            {
                await _linq2Db.InnerFirstAsync(row.Id, i);
            }
        }
    }
}
