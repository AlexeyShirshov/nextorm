using System.Diagnostics;
using System.Text;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #459 IR fusion audit: drift probe for the fresh-command plan-hit path
/// (SqliteBenchmarkCachedPlan.Cached_PlanOnly_Param shape). Repeated fresh
/// commands are prepared through the cache in blocks; per-block elapsed and
/// allocated bytes expose both fixed per-query cost and any growth over time.
/// After the original Parameter(0) arms (kept comparable), a fresh captured-id
/// closure arm adds the binder path, an untimed loop measures planner-only
/// allocations directly around GetPreparedQueryCommand (construction excluded),
/// and existing plan-cache counters verify each arm's outcome. Counters are
/// read only outside the measured loops. Benchmark-project-only; no product change.
/// </summary>
internal static class IrFusionDriftProbe
{
    private const int Blocks = 10;
    private const int BlockSize = 20_000;

    private static object? _sink;

    public static int Run(string outputPath)
    {
        var builder = new DataContextBuilder();
        using var db = new SqliteDataContext("Data Source=:memory:", builder);
        var repo = new TestDataRepository(db);

        for (var i = 0; i < 1_000; i++)
            _sink = db.GetPreparedQueryCommand(Build(repo), false, true, CancellationToken.None);

        var sb = new StringBuilder();
        sb.AppendLine("# IR fusion fresh plan-hit drift probe").AppendLine();
        sb.AppendLine("Fresh `SimpleEntity.Where(Id == Parameter(0)).Select(Id)` command per iteration, SQLite in memory, connection never opened. 10 blocks x 20000 iterations; values are per-iteration means inside the block.").AppendLine();

        var verification = new List<string>();

        var before = CounterSnapshot.Capture();
        RunArm(sb, "planonly-cache", repo, db, static (repo, db) => db.GetPreparedQueryCommand(Build(repo), false, true, CancellationToken.None));
        verification.Add(before.FormatDelta("planonly-cache"));

        before = CounterSnapshot.Capture();
        RunArm(sb, "planonly-nocache", repo, db, static (repo, db) => db.GetPreparedQueryCommand(Build(repo), false, false, CancellationToken.None));
        verification.Add(before.FormatDelta("planonly-nocache"));

        before = CounterSnapshot.Capture();
        RunArm(sb, "construct-only", repo, db, static (repo, db) => Build(repo));
        verification.Add(before.FormatDelta("construct-only"));

        // Warm the captured-id shape after the original arms so their results stay comparable.
        for (var i = 0; i < 1_000; i++)
            _sink = db.GetPreparedQueryCommand(BuildCaptured(repo, i), false, true, CancellationToken.None);

        before = CounterSnapshot.Capture();
        RunCapturedArm(sb, repo, db);
        verification.Add(before.FormatDelta("planonly-cache-captured"));

        sb.AppendLine("## planner-only B/op (untimed allocation loop, construction excluded)").AppendLine();
        sb.AppendLine("| arm | B/op |").AppendLine();
        sb.AppendLine("|---|---:|");
        AppendPlannerOnly(sb, verification, "param-cache", repo, db, captured: false, storeInCache: true);
        AppendPlannerOnly(sb, verification, "param-nocache", repo, db, captured: false, storeInCache: false);
        AppendPlannerOnly(sb, verification, "captured-cache", repo, db, captured: true, storeInCache: true);
        sb.AppendLine();

        sb.AppendLine("## counter verification (deltas over each arm, read outside the measured loops)").AppendLine();
        foreach (var line in verification)
            sb.AppendLine($"- {line}");
        sb.AppendLine();

        var text = sb.ToString();
        Console.WriteLine(text);
        File.WriteAllText(outputPath, text);
        return 0;
    }

    private static QueryCommand<int> Build(TestDataRepository repo)
        => repo.SimpleEntity.Where(it => it.Id == SqlFunctions.Parameter<int>(0)).Select(it => it.Id);

    // Fresh closure per call: the id parameter is captured into a new display class on every build.
    private static QueryCommand<int> BuildCaptured(TestDataRepository repo, int id)
        => repo.SimpleEntity.Where(it => it.Id == id).Select(it => it.Id);

    private static void RunArm(
        StringBuilder sb,
        string arm,
        TestDataRepository repo,
        IDataContext db,
        Func<TestDataRepository, IDataContext, object?> step)
    {
        sb.AppendLine($"## {arm}").AppendLine();
        sb.AppendLine("| block | µs/op | B/op |").AppendLine();
        sb.AppendLine("|---:|---:|---:|");
        for (var block = 0; block < Blocks; block++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < BlockSize; i++)
                _sink = step(repo, db);
            var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / BlockSize;
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)BlockSize;
            sb.AppendLine($"| {block} | {us:F2} | {bytes:F0} |");
        }

        sb.AppendLine();
    }

    private static void RunCapturedArm(StringBuilder sb, TestDataRepository repo, IDataContext db)
    {
        sb.AppendLine("## planonly-cache-captured").AppendLine();
        sb.AppendLine("| block | µs/op | B/op |").AppendLine();
        sb.AppendLine("|---:|---:|---:|");
        for (var block = 0; block < Blocks; block++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < BlockSize; i++)
                _sink = db.GetPreparedQueryCommand(BuildCaptured(repo, block * BlockSize + i), false, true, CancellationToken.None);
            var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / BlockSize;
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)BlockSize;
            sb.AppendLine($"| {block} | {us:F2} | {bytes:F0} |");
        }

        sb.AppendLine();
    }

    private static void AppendPlannerOnly(
        StringBuilder sb,
        List<string> verification,
        string arm,
        TestDataRepository repo,
        IDataContext db,
        bool captured,
        bool storeInCache)
    {
        var before = CounterSnapshot.Capture();
        var bytes = MeasurePlannerOnlyBytesPerOp(repo, db, captured, storeInCache);
        verification.Add(before.FormatDelta($"planner-only-alloc {arm}"));
        sb.AppendLine($"| {arm} | {bytes:F0} |");
    }

    // Untimed loop: the allocation snapshot is taken after construction, directly around
    // GetPreparedQueryCommand, so only planner allocations are counted.
    private static double MeasurePlannerOnlyBytesPerOp(
        TestDataRepository repo,
        IDataContext db,
        bool captured,
        bool storeInCache)
    {
        long total = 0;
        for (var i = 0; i < BlockSize; i++)
        {
            var command = captured ? BuildCaptured(repo, i) : Build(repo);
            var before = GC.GetAllocatedBytesForCurrentThread();
            _sink = db.GetPreparedQueryCommand(command, false, storeInCache, CancellationToken.None);
            total += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return total / (double)BlockSize;
    }

    private readonly record struct CounterSnapshot(
        int NativeHits,
        int NativeMisses,
        int NativePublishes,
        int RecipeReuses,
        int RecipePublishes,
        int RecipeRejections,
        int BindHits)
    {
        public static CounterSnapshot Capture() => new(
            QueryPlanStore.NativeHits,
            QueryPlanStore.NativeMisses,
            QueryPlanStore.NativePublishes,
            QueryPlanner.RecipeReuses,
            QueryPlanner.RecipePublishes,
            QueryPlanner.RecipeRejections,
            InvocationSlotBinder.BindHits);

        public string FormatDelta(string arm)
        {
            var after = Capture();
            return $"{arm}: nativeHits={after.NativeHits - NativeHits} nativeMisses={after.NativeMisses - NativeMisses} " +
                   $"nativePublishes={after.NativePublishes - NativePublishes} recipeReuses={after.RecipeReuses - RecipeReuses} " +
                   $"recipePublishes={after.RecipePublishes - RecipePublishes} " +
                   $"recipeRejections={after.RecipeRejections - RecipeRejections} bindHits={after.BindHits - BindHits}";
        }
    }
}
