using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using BenchmarkDotNet.Jobs;
using NextORM.Core;
using DataSession = NextORM.Core.DataSession;

namespace NextORM.Benchmark;

[Config(typeof(NextormConfig))]
[MemoryDiagnoser]
public class SqliteBenchmarkMakeSelect
{
    private readonly TestDataRepository _ctx;
    private readonly DataSession _dataSession;
    private readonly QueryCommand _cmd;

    public SqliteBenchmarkMakeSelect()
    {
        var builder = new DataSessionBuilder();
        builder.UseSqliteSession(BenchDb.FilePath);
        _ctx = new TestDataRepository((IDataSession)builder.CreateDataSession());

        _dataSession = (DataSession)_ctx.DataSession;

        var p = 10;
        _cmd = _ctx.SimpleEntity.Where(it => it.Id == p).Select(entity => new { entity.Id });
        _cmd.PrepareCommand(CancellationToken.None);
    }
    // [Benchmark(Baseline = true)]
    // public void MakeParams()
    // {
    //     var p = 10;
    //     var cmd = _ctx.SimpleEntity.Where(it => it.Id == p).Select(entity => new { entity.Id });
    //     cmd.PrepareCommand(CancellationToken.None);
    //     cmd.GetHashCode();
    //     cmd.Equals(cmd);
    //     _dataSession.MakeSelect(cmd, true);
    // }
    // [Benchmark()]
    // public void MakeSelect()
    // {
    //     var p = 10;
    //     var cmd = _ctx.SimpleEntity.Where(it => it.Id == p).Select(entity => new { entity.Id });
    //     cmd.PrepareCommand(CancellationToken.None);
    //     _dataSession.MakeSelect(cmd, false);
    // }
    // [Benchmark()]
    // public void Lookup()
    // {
    //     var p = 10;
    //     var cmd = _ctx.SimpleEntity.Where(it => it.Id == p).Select(entity => new { entity.Id });
    //     cmd.PrepareCommand(CancellationToken.None);
    //     cmd.GetHashCode();
    //     cmd.Equals(cmd);
    // }
}
