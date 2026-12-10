using System.Globalization;
using System.Text;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #459 phase-3b memory probe: measures the retained bytes of the normal plan key today (a
/// <see cref="QueryPlan"/> holding its detached cache clone) against the candidate prepared IR (the
/// canonical token stream) on the same fixed 100-plan set.
/// Benchmark-project-only (<c>--issue459-cache-memory &lt;outDir&gt;</c>); it changes no product
/// behaviour and runs no BenchmarkDotNet job.
/// </summary>
internal static class Issue459CacheMemoryProbe
{
    private const int PlanCount = 100;

    public static Task<int> RunAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);

        var builder = new DataContextBuilder();
        builder.UseSqlite(BenchDb.FilePath);
        var context = builder.CreateDataContext();
        var data = new TestDataRepository(context);

        // Warm the metadata caches and the JIT before any retention measurement.
        Warmup(data);

        var baseline = MeasurePlans(data);
        var candidate = MeasureShapes(data);
        var tokens = TokensByFamily(data);

        Console.WriteLine();
        Console.WriteLine($"=== Issue459 cache key retention ({PlanCount} plans) ===");
        Console.WriteLine($"stored_ir_key    retained={baseline.Bytes,10} bytes  per_plan={baseline.Bytes / (double)PlanCount,9:F1}");
        Console.WriteLine($"candidate_tokens retained={candidate.Bytes,10} bytes  per_plan={candidate.Bytes / (double)PlanCount,9:F1}  tokens={candidate.Tokens}");
        Console.WriteLine($"  ints={candidate.Ints} longs={candidate.Longs} payloads={candidate.Payloads}");
        Console.WriteLine($"token_bytes_est  tokens={candidate.Tokens,8}  approx={candidate.Tokens * 5L,10} bytes");
        foreach (var (family, count) in tokens)
            Console.WriteLine($"  {family,-14} tokens={count,8}");

        var csv = new StringBuilder();
        csv.AppendLine("arm,retained_bytes,per_plan_bytes,tokens");
        csv.AppendLine($"stored_ir_key,{baseline.Bytes},{baseline.Bytes / (double)PlanCount:F1},0");
        csv.AppendLine($"candidate_tokens,{candidate.Bytes},{candidate.Bytes / (double)PlanCount:F1},{candidate.Tokens}");
        File.WriteAllText(Path.Combine(outDir, "issue459-cache-memory.csv"), csv.ToString());
        Console.WriteLine($"probe evidence: {Path.Combine(outDir, "issue459-cache-memory.csv")}");

        return Task.FromResult(0);
    }

    private static void Warmup(TestDataRepository data)
    {
        for (var i = 0; i < 3; i++)
        {
            foreach (var command in BuildCommands(data))
            {
                command.PrepareCommand(false, CancellationToken.None);
                _ = command.GetOrCreatePlanKey(null).GetSqlCacheVersion();
                _ = QueryCommand.PreparedShape.Capture(command);
            }
        }
    }

    private static (long Bytes, long Tokens) MeasurePlans(TestDataRepository data)
    {
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var plans = new List<QueryPlan>(PlanCount);
        var commands = BuildCommands(data);
        foreach (var command in commands)
        {
            command.PrepareCommand(false, CancellationToken.None);
            plans.Add(command.GetOrCreatePlanKey(null).GetSqlCacheVersion());
        }

        commands.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var bytes = GC.GetTotalMemory(forceFullCollection: true) - baseline;

        GC.KeepAlive(plans);
        plans.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return (bytes, 0);
    }

    private static (long Bytes, long Tokens, long Ints, long Longs, long Payloads) MeasureShapes(TestDataRepository data)
    {
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var shapes = new List<QueryCommand.PreparedShape>(PlanCount);
        var commands = BuildCommands(data);
        long tokens = 0, ints = 0, longs = 0, payloads = 0;
        foreach (var command in commands)
        {
            command.PrepareCommand(false, CancellationToken.None);
            var shape = QueryCommand.PreparedShape.Capture(command)!;
            if (shape.Packed is { } packed)
            {
                tokens += packed.Count;
                ints += packed.IntCount;
                longs += packed.LongCount;
                payloads += packed.PayloadCount;
            }
            shapes.Add(shape);
        }

        commands.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var bytes = GC.GetTotalMemory(forceFullCollection: true) - baseline;

        GC.KeepAlive(shapes);
        shapes.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return (bytes, tokens, ints, longs, payloads);
    }

    private static List<(string Family, long Tokens)> TokensByFamily(TestDataRepository data)
    {
        var result = new List<(string Family, long Tokens)>();
        foreach (var (family, commands) in BuildFamilies(data))
        {
            long tokens = 0;
            foreach (var command in commands)
            {
                command.PrepareCommand(false, CancellationToken.None);
                tokens += QueryCommand.PreparedShape.Capture(command)!.Packed?.Count ?? 0;
            }

            result.Add((family, tokens));
        }

        return result;
    }

    private static List<QueryCommand> BuildCommands(TestDataRepository data)
    {
        var commands = new List<QueryCommand>(PlanCount);
        foreach (var (_, familyCommands) in BuildFamilies(data))
            commands.AddRange(familyCommands);
        return commands;
    }

    private static List<(string Family, List<QueryCommand> Commands)> BuildFamilies(TestDataRepository data)
    {
        var simple = new List<QueryCommand>(20);
        var paged = new List<QueryCommand>(20);
        var joined = new List<QueryCommand>(20);
        var ctes = new List<QueryCommand>(20);
        var setOps = new List<QueryCommand>(10);
        var groups = new List<QueryCommand>(10);

        for (var i = 0; i < 20; i++)
        {
            simple.Add(data.SimpleEntity.Where(x => x.Id > i).Select(x => x.Id));
            paged.Add(data.SimpleEntity.Where(x => x.Id > i).Select(x => x.Id).OrderBy(x => x).Offset(i).Limit(10));
            joined.Add(data.SimpleEntity
                .Join(data.ComplexEntity, (s, c) => s.Id == c.Id)
                .Select(p => p.Item1.Id));
            ctes.Add(BuildCte(data, i));
        }

        for (var i = 0; i < 10; i++)
        {
            setOps.Add(data.SimpleEntity.Where(x => x.Id > i).Select(x => x.Id)
                .Except(data.ComplexEntity.Select(c => (int)c.Id)));
            groups.Add(data.ComplexEntity
                .GroupBy(c => c.RequiredString)
                .Select(c => new { c.RequiredString, Count = SqlFunctions.Sql.count() }));
        }

        return
        [
            ("simple", simple),
            ("paged", paged),
            ("join", joined),
            ("cte", ctes),
            ("setop", setOps),
            ("group", groups),
        ];
    }

    private static QueryCommand<int> BuildCte(TestDataRepository data, int i)
    {
        var recent = data.ComplexEntity.Where(c => c.Id > i).Select(c => new { c.Id, c.RequiredString });
        return data.DataContext.With("recent", recent)
            .From("recent")
            .Join(data.SimpleEntity, (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
    }
}
