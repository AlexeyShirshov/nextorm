using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #460, full cold-path arm: time and allocations of a complete preparation (query
/// construction, shape key, SQL rendering, row mapper, command build) for three statement sizes,
/// plus a cache-hit control with parameter refresh.
/// <para>
/// SQLite renders the statements in process and the benchmark never opens the connection, so there
/// is no network I/O. Every cold arm prepares with <c>storeInCache: false</c>: QueryPlanner then
/// skips both the plan lookup and the store, so a cold arm cannot silently read a cached plan
/// (QueryPlanner.cs:1014-1026). The control arm proves it really hits the cache by requiring the
/// same prepared command instance on two preparations of one shape.
/// </para>
/// </summary>
[HideColumns(Column.Job, Column.Runtime, Column.RatioSD)]
[MemoryDiagnoser]
[BenchmarkCategory("t460-cold-path")]
[Config(typeof(NextormConfig))]
public class T460ColdPathBenchmark
{
    private readonly IDataContext _db;
    private readonly TestDataRepository _repo;
    private IPreparedQueryCommand<int>? _hitSink;

    public T460ColdPathBenchmark()
    {
        _db = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        _repo = new TestDataRepository(_db);

        // Fail loudly on a broken harness, outside the measured path: every cold arm must prepare,
        // and the control arm must reuse a cached plan (same prepared command instance twice).
        _ = PrepareCold(T460Queries.Short(_repo));
        _ = PrepareCold(T460Queries.Complex(_repo));
        _ = PrepareCold(T460Queries.Long(_repo));
        if (!ReferenceEquals(PrepareHit(), PrepareHit()))
            throw new InvalidOperationException("T460 cache-hit control did not reuse a cached plan.");
    }

    [Benchmark]
    public IPreparedQueryCommand<T460ShortRow> Prepare_Short_Uncached() => PrepareCold(T460Queries.Short(_repo));

    [Benchmark]
    public IPreparedQueryCommand<T460ComplexRow> Prepare_Complex_Uncached() => PrepareCold(T460Queries.Complex(_repo));

    [Benchmark]
    public IPreparedQueryCommand<T460WideRow> Prepare_Long_Uncached() => PrepareCold(T460Queries.Long(_repo));

    [Benchmark]
    public IPreparedQueryCommand<int> CacheHit_Short_ParameterRefresh() => _hitSink = PrepareHit();

    private IPreparedQueryCommand<T> PrepareCold<T>(QueryCommand<T> command)
        => _db.GetPreparedQueryCommand(command, false, false, CancellationToken.None);

    private IPreparedQueryCommand<int> PrepareHit()
        => _db.GetPreparedQueryCommand(T460Queries.Hit(_repo), false, true, CancellationToken.None);
}
