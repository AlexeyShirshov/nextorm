using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.Benchmark;

[Config(typeof(NextormConfig))]
[MemoryDiagnoser]
public class InMemoryBenchmarkWhere
{
    const int Iterations = 100;
    private readonly InMemoryDataRepository _ctx;
    private readonly IPreparedStreamingQueryCommand<Tuple<int>> _cmd;
    private readonly IEnumerable<SimpleEntity> _data;
    private readonly IDataSession _dataSession;
    private EFInMemoryDataSession? _efCtx;
    private Func<EFInMemoryDataSession, int, IEnumerable<int>>? _efCompiled;

    // Consumed by every benchmark to keep the JIT from eliminating the (otherwise unused) work.
    private long _sink;

    public InMemoryBenchmarkWhere()
    {
        var data = new List<SimpleEntity>(10_000);
        for (var i = 0; i < 10_000; i++)
            data.Add(new SimpleEntity { Id = i });
        _data = data;

        _dataSession = new InMemoryDataSession();
        _ctx = new InMemoryDataRepository(_dataSession);
        _ctx.SimpleEntity.WithData(_data);

        _cmd = _ctx.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(entity => new Tuple<int>(entity.Id)).PrepareStreaming();
    }

    private EFInMemoryDataSession EfContext => _efCtx ??= EfInMemory.Create(10_000);

    [Benchmark(Baseline = true)]
    public void NextormPreparedParam()
    {
        var acc = 0L;
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var row in _cmd.ToEnumerable(_dataSession, i))
            {
                acc += row.Item1;
            }
        }
        _sink = acc;
    }
    [Benchmark]
    public void Linq()
    {
        var acc = 0L;
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var row in _data.Where(it => it.Id == i).Select(entity => new { entity.Id }))
            {
                acc += row.Id;
            }
        }
        _sink = acc;
    }
    [Benchmark]
    public void EFCoreInMemory_Compiled()
    {
        _efCompiled ??= EF.CompileQuery((EFInMemoryDataSession ctx, int id) => ctx.SimpleEntities.Where(it => it.Id == id).Select(it => it.Id));
        var acc = 0L;
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var row in _efCompiled(EfContext, i))
            {
                acc += row;
            }
        }
        _sink = acc;
    }
}
