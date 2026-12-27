using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Dapper;
using LinqToDB;
using IDataSession = NextORM.Core.IDataSession;
using Microsoft.Extensions.Logging;
using BenchmarkDotNet.Jobs;
using NextORM.Core;

namespace NextORM.Benchmark;

//[SimpleJob(RuntimeMoniker.Net70, baseline: true)]
[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class SqliteBenchmarkFirst
{
    private readonly IDataSession _db;
    private readonly TestDataRepository _ctx;
    private readonly IPreparedBufferedQueryCommand<int> _cmd;
    private readonly IPreparedBufferedQueryCommand<LargeEntity?> _cmdEntPrepared;
    private readonly EFDataSession _efCtx;
    private readonly SqliteConnection _conn;
    //private readonly Func<EFDataSession, int i, Task<int>> _efCompiled = EF.CompileAsyncQuery((EFDataSession ctx) => ctx.SimpleEntities.Where(it => it.Id == i).Select(it => it.Id).First());
    private readonly Func<EFDataSession, int, Task<LargeEntity?>> _efLargeCompiled = EF.CompileAsyncQuery((EFDataSession ctx, int i) => ctx.LargeEntities.FirstOrDefault(it => it.Id == i));
    private readonly Func<EFDataSession, int, Task<int>> _efCompiledFirstOrDefault = EF.CompileAsyncQuery((EFDataSession ctx, int i) => ctx.SimpleEntities.Where(it => it.Id == i).Select(it => it.Id).FirstOrDefault());
    // private readonly Func<EFDataSession, int, Task<int>> _efCompiledFilterParam = EF.CompileAsyncQuery((EFDataSession ctx, int id) => ctx.SimpleEntities.Where(it => it.Id > id).Select(it => it.Id).First());
    private readonly Linq2DbDataRepository _linq2Db;
    private readonly ILoggerFactory? _logFactory;
    public SqliteBenchmarkFirst() : this(false) { }
    public SqliteBenchmarkFirst(bool withLogging = false)
    {
        var builder = new DataSessionBuilder();
        builder.UseSqliteSession(BenchDb.FilePath);
        if (withLogging)
        {
            _logFactory = LoggerFactory.Create(config => config.AddConsole().SetMinimumLevel(LogLevel.Trace));
            builder.UseLoggerFactory(_logFactory);
            builder.LogSensitiveData(true);
        }
        _db = (IDataSession)builder.CreateDataSession();
        _ctx = new TestDataRepository(_db);
        ((IConnectionManager)_db).EnsureConnectionOpen();

        _cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).FirstOrFirstOrDefaultCommand(it => it.Id).PrepareBuffered();
        _cmdEntPrepared = _ctx.LargeEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).FirstOrFirstOrDefaultCommand().PrepareBuffered();

        var efBuilder = new DbContextOptionsBuilder<EFDataSession>();
        efBuilder.UseSqlite(@$"Filename={BenchDb.FilePath}");
        efBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        if (withLogging)
        {
            efBuilder.UseLoggerFactory(_logFactory);
            efBuilder.EnableSensitiveDataLogging(true);
        }

        _efCtx = new EFDataSession(efBuilder.Options);

        _conn = new SqliteConnection(((SqliteDataSession)_ctx.DataSession).ConnectionString);
        _conn.Open();

        _linq2Db = new Linq2DbDataRepository();
    }
    // [Benchmark(Baseline = true)]
    // public async Task NextormFirstCompiled()
    // {
    //     await _cmd.FirstAsync();
    // }
    [Benchmark()]
    public async Task Nextorm_Prepared_Entity_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _cmdEntPrepared.FirstOrDefaultAsync(_db, i);
    }
    [Benchmark()]
    public async Task Nextorm_Prepared_Scalar_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _cmd.FirstOrDefaultAsync(_db, i);
    }
    [Benchmark()]
    public async Task Nextorm_PreparedForLoop_Entity_FirstOrDefault()
    {
        var cmdEnt = _ctx.LargeEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0));
        for (int i = 0; i < 10; i++)
            await cmdEnt.FirstOrDefaultAsync(i);
    }
    [Benchmark()]
    public async Task Nextorm_Cached_Entity_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _ctx.LargeEntity.Where(it => it.Id == i).FirstOrDefaultAsync();
    }
    [Benchmark()]
    public async Task Nextorm_Cached_Scalar_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _ctx.SimpleEntity.Where(it => it.Id == i).Select(it => it.Id).FirstOrDefaultAsync();
    }
    // [Benchmark]
    // public async Task EFCoreFirst()
    // {
    //     await _efCtx.SimpleEntities.Select(it => it.Id).FirstAsync();
    // }
    // [Benchmark]
    // public async Task EFCoreFirstOrDefault()
    // {
    //     await _efCtx.SimpleEntities.Select(it => it.Id).FirstOrDefaultAsync();
    // }
    // [Benchmark]
    // public async Task EFCoreFirstCompiled()
    // {
    //     await _efCompiled(_efCtx);
    // }
    [Benchmark]
    public async Task EFCore_Compiled_Entity_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _efLargeCompiled(_efCtx, i);
    }
    [Benchmark]
    public async Task EFCore_Compiled_Scalar_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _efCompiledFirstOrDefault(_efCtx, i);
    }
    // [Benchmark]
    // public async Task DapperFirst()
    // {
    //     await _conn.QueryFirstAsync<int>("select id from simple_entity limit 1");
    // }
    [Benchmark]
    public async Task Dapper_Entity_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _conn.QueryFirstOrDefaultAsync<LargeEntity>("select id, someString as str, dt from large_table where id = @id limit 1", new { id = i });
    }
    [Benchmark]
    public async Task Dapper_Scalar_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _conn.QueryFirstOrDefaultAsync<int?>("select id from simple_entity where id = @id limit 1", new { id = i });
    }
    [Benchmark]
    public async Task Linq2Db_Entity_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _linq2Db.FirstLargeAsync(i);
    }
    [Benchmark]
    public async Task Linq2Db_Scalar_FirstOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _linq2Db.FirstScalarAsync(i);
    }
    [Benchmark]
    public long Linq2Db_Compiled_Entity_FirstOrDefault()
    {
        long n = 0;
        for (int i = 0; i < 10; i++)
            n += _l2dbFirstLarge(_linq2Db.Db, i)?.Id ?? 0;
        _sink = n;
        return n;
    }
    [Benchmark]
    public long Linq2Db_Compiled_Scalar_FirstOrDefault()
    {
        long n = 0;
        for (int i = 0; i < 10; i++)
            n += _l2dbFirstScalar(_linq2Db.Db, i);
        _sink = n;
        return n;
    }

    private long _sink;
    private static readonly Func<LinqToDB.IDataContext, int, Linq2DbLargeEntity?> _l2dbFirstLarge = LinqToDB.CompiledQuery.Compile(
        (LinqToDB.IDataContext db, int id) => db.GetTable<Linq2DbLargeEntity>().FirstOrDefault(it => it.Id == id));
    private static readonly Func<LinqToDB.IDataContext, int, int> _l2dbFirstScalar = LinqToDB.CompiledQuery.Compile(
        (LinqToDB.IDataContext db, int id) => db.GetTable<Linq2DbSimpleEntity>().Where(it => it.Id == id).Select(it => it.Id).FirstOrDefault());
}
