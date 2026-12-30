using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.Benchmark;

[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class InMemoryBenchmarkIteration
{
    private readonly InMemoryDataRepository _ctx;
    private readonly IPreparedStreamingQueryCommand<Tuple<int>> _cmd;
    private readonly IPreparedBufferedQueryCommand<Tuple<int>> _cmdToList;
    private readonly IEnumerable<SimpleEntity> _data;
    private readonly IDataSession _dataSession;
    private EFInMemoryDataSession? _efCtx;
    private Func<EFInMemoryDataSession, IEnumerable<int>>? _efCompiled;

    // Consumed by every benchmark to keep the JIT from eliminating the (otherwise unused) work.
    private long _sink;

    public InMemoryBenchmarkIteration()
    {
        var data = new List<SimpleEntity>(10_000);
        for (var i = 0; i < 10_000; i++)
            data.Add(new SimpleEntity { Id = i });
        _data = data;

        _dataSession = new InMemoryDataSession();
        _ctx = new InMemoryDataRepository(_dataSession);
        _ctx.SimpleEntity.WithData(_data);

        _cmd = _ctx.SimpleEntity.Select(entity => new Tuple<int>(entity.Id)).PrepareStreaming();
        _cmdToList = _ctx.SimpleEntity.Select(entity => new Tuple<int>(entity.Id)).PrepareBuffered();
    }

    private EFInMemoryDataSession EfContext => _efCtx ??= EfInMemory.Create(10_000);

    [Benchmark(Baseline = true)]
    public void NextormPreparedSync()
    {
        var acc = 0L;
        foreach (var row in _cmd.ToEnumerable(_dataSession))
        {
            acc += row.Item1;
        }
        _sink = acc;
    }
    [Benchmark()]
    public void NextormPreparedSyncToList()
    {
        var acc = 0L;
        foreach (var row in _cmdToList.ToList(_dataSession))
        {
            acc += row.Item1;
        }
        _sink = acc;
    }
    [Benchmark]
    public void Linq()
    {
        var acc = 0L;
        foreach (var row in _data.Select(entity => new { entity.Id }))
        {
            acc += row.Id;
        }
        _sink = acc;
    }
    [Benchmark]
    public void LinqToList()
    {
        var acc = 0L;
        foreach (var row in _data.Select(entity => new { entity.Id }).ToList())
        {
            acc += row.Id;
        }
        _sink = acc;
    }
    [Benchmark]
    public void EFCoreInMemory_Compiled()
    {
        _efCompiled ??= EF.CompileQuery((EFInMemoryDataSession ctx) => ctx.SimpleEntities.Select(e => e.Id));
        var acc = 0L;
        foreach (var row in _efCompiled(EfContext))
        {
            acc += row;
        }
        _sink = acc;
    }
    [Benchmark]
    public void EFCoreInMemory_Compiled_ToList()
    {
        _efCompiled ??= EF.CompileQuery((EFInMemoryDataSession ctx) => ctx.SimpleEntities.Select(e => e.Id));
        var acc = 0L;
        foreach (var row in _efCompiled(EfContext).ToList())
        {
            acc += row;
        }
        _sink = acc;
    }
}
