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
public class SqliteBenchmarkSingle
{
    private readonly IDataSession _db;
    private readonly TestDataRepository _ctx;
    private readonly IPreparedBufferedQueryCommand<int> _cmd;
    private readonly EFDataSession _efCtx;
    private readonly SqliteConnection _conn;
    private readonly Linq2DbDataRepository _linq2Db;
    // private readonly Func<EFDataSession, Task<int>> _efCompiled = EF.CompileAsyncQuery((EFDataSession ctx) => ctx.SimpleEntities.Where(it => it.Id == 1).Select(it => it.Id).Single());
    private readonly Func<EFDataSession, int, Task<int>> _efCompiledSingleOrDefault = EF.CompileAsyncQuery((EFDataSession ctx, int i) => ctx.SimpleEntities.Where(it => it.Id == i).Select(it => it.Id).SingleOrDefault());
    // private readonly Func<EFDataSession, int, Task<int>> _efCompiledFilterParam = EF.CompileAsyncQuery((EFDataSession ctx, int id) => ctx.SimpleEntities.Where(it => it.Id > id).Select(it => it.Id).Single());
    private readonly ILoggerFactory? _logFactory;
    public SqliteBenchmarkSingle() : this(false) { }
    public SqliteBenchmarkSingle(bool withLogging = false)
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

        _cmd = _ctx.SimpleEntity.Where(it => it.Id == 1).SingleOrSingleOrDefaultCommand(it => it.Id).PrepareBuffered();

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
    [Benchmark(Baseline = true)]
    public async Task Nextorm_Prepared_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _cmd.SingleOrDefaultAsync(_db, i);
    }
    [Benchmark()]
    public async Task Nextorm_Cached_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _ctx.SimpleEntity.Where(it => it.Id == i).Select(it => it.Id).SingleOrDefaultAsync();
    }
    [Benchmark]
    public async Task EFCore_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _efCtx.SimpleEntities.Where(it => it.Id == i).Select(it => it.Id).SingleOrDefaultAsync();
    }
    [Benchmark]
    public async Task EFCore_Compiled_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _efCompiledSingleOrDefault(_efCtx, i);
    }
    [Benchmark]
    public async Task Dapper_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _conn.QuerySingleOrDefaultAsync<int?>("select id from simple_entity where id = @id", new { id = i });
    }
    [Benchmark]
    public async Task Linq2Db_SingleOrDefault()
    {
        for (int i = 0; i < 10; i++)
            await _linq2Db.SingleOrDefaultScalarAsync(i);
    }
    [Benchmark]
    public long Linq2Db_Compiled_SingleOrDefault()
    {
        long n = 0;
        for (int i = 0; i < 10; i++)
            n += _l2dbSingleScalar(_linq2Db.Db, i);
        _sink = n;
        return n;
    }

    private long _sink;
    private static readonly Func<LinqToDB.IDataContext, int, int> _l2dbSingleScalar = LinqToDB.CompiledQuery.Compile(
        (LinqToDB.IDataContext db, int id) => db.GetTable<Linq2DbSimpleEntity>().Where(it => it.Id == id).Select(it => it.Id).SingleOrDefault());
}
