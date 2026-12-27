using BenchmarkDotNet.Attributes;
using NextORM.Sqlite;
using Microsoft.EntityFrameworkCore;
using BenchmarkDotNet.Jobs;
using System.Linq.Expressions;
using NextORM.Core;
using DataSession = NextORM.Core.DataSession;

namespace NextORM.Benchmark;

[MemoryDiagnoser]
[Config(typeof(NextormConfig))]
public class BenchmarkQueryCommand
{
    private readonly TestDataRepository _ctx;
    // private readonly SqlDataProvider.QueryPlan _plan;
    // private readonly SqlDataProvider.QueryPlan _plan2;
    private readonly ExpressionPlanEqualityComparer _planComparer;
    private readonly Expression _condition;
    private readonly TestDataRepository _nonCacheCtx;
    // [Params(1, 2, 3, 5)]
    // public int Iterations { get; set; } = 1;
    public QueryCommand<LargeEntity> Command { get; }

    public BenchmarkQueryCommand()
    {
        var filepath = BenchDb.FilePath;

        var builder = new DataSessionBuilder
        {
            //  CacheExpressions = false
        };
        builder.UseSqliteSession(filepath);
        _nonCacheCtx = new TestDataRepository((IDataSession)builder.CreateDataSession());

        builder = new DataSessionBuilder
        {
            // CacheExpressions = true
        };
        builder.UseSqliteSession(filepath);
        _ctx = new TestDataRepository((IDataSession)builder.CreateDataSession());

        Command = _ctx.LargeEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(it => new LargeEntity { Id = it.Id, Str = it.Str, Dt = it.Dt });

        _condition = Command.Condition!;
        _planComparer = new ExpressionPlanEqualityComparer(Command);
    }
    // [Benchmark()]
    // public void CacheExpressions()
    // {
    //     DataSessionCache.ExpressionsCache.Clear();
    //     Workload(_ctx);
    // }
    // [Benchmark()]
    // public void DontCacheExpressions()
    // {
    //     Workload(_nonCacheCtx);
    // }
    // void Workload(TestDataRepository repo)
    // {
    //     for (int i = 0; i < Iterations; i++)
    //     {
    //         var cmd = repo.LargeEntity.Where(it => it.Id == i).Select(it => new { it.Id, it.Str, it.Dt });
    //         cmd.ToEnumerable();
    //     }
    // }
    // Comparer is created once (as in production, it is cached per QueryCommand), so this
    // measures pure GetHashCode traversal without construction overhead.
    [Benchmark]
    public int ExpressionPlanEqualityComparer() => _planComparer.GetHashCode(_condition);

}
