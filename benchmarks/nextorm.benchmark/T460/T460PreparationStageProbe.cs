using System.Diagnostics;
using System.Text;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #460, per-block profile of one preparation, mapped to the blocks of the command-execution
/// diagram (docs/engine/index.md):
/// <list type="bullet">
/// <item><b>Construct</b> - EntityBuilder/QueryCommand/QueryPlan construction;</item>
/// <item><b>QueryPreparer</b> - the public <c>QueryCommand.PrepareCommand</c> call, measured
///   directly (exact time and allocations);</item>
/// <item><b>PlanKey</b>, <b>CacheProbe</b>, <b>SqlRender</b>, <b>Publication</b> - the stages the
///   product times through the public <see cref="IQueryPreparationInterceptor"/>;</item>
/// <item><b>Remainder</b> - parameters, command, row mapper and apply, i.e. the part of the
///   preparation call after the last stage.</item>
/// </list>
/// <para>
/// Exact allocation splits exist only where the counter can be read around a known call
/// (construction, QueryPreparer, and the whole preparation call). Inside the preparation call the
/// interceptor only delivers stage observations at the end, so per-stage allocation attribution is
/// not claimed. SQLite in memory, connection never opened; guards abort on a wrong Hit/Miss.
/// </para>
/// </summary>
internal static class T460PreparationStageProbe
{
    private enum Block
    {
        Construct,
        QueryPreparer,
        PlanKey,
        CacheProbe,
        SqlRender,
        Publication,
        Remainder,
    }

    private static readonly Block[] Blocks = Enum.GetValues<Block>();

    public static int Run(string outputPath)
    {
        var builder = new DataContextBuilder();
        builder.AddPreparationInterceptor(new CollectingInterceptor());
        using var db = new SqliteDataContext("Data Source=:memory:", builder);
        var repo = new TestDataRepository(db);

        var rows = new List<Row>();
        rows.AddRange(Measure(db, repo, "short", samples: 300, static r => T460Queries.Short(r), storeInCache: false, expectHit: false));
        rows.AddRange(Measure(db, repo, "complex", samples: 200, static r => T460Queries.Complex(r), storeInCache: false, expectHit: false));
        rows.AddRange(Measure(db, repo, "long", samples: 40, static r => T460Queries.Long(r), storeInCache: false, expectHit: false));
        rows.AddRange(Measure(db, repo, "cold-miss", samples: 200, static r => T460Queries.Short(r), storeInCache: true, expectHit: false, purgeBeforeSample: true));
        rows.AddRange(Measure(db, repo, "cold-miss-long", samples: 30, static r => T460Queries.Long(r), storeInCache: true, expectHit: false, purgeBeforeSample: true));
        rows.AddRange(Measure(db, repo, "cache-hit", samples: 500, static r => T460Queries.Hit(r), storeInCache: true, expectHit: true));

        var sb = new StringBuilder();
        sb.AppendLine("# T460 preparation stage probe").AppendLine();
        sb.AppendLine("One preparation per sample; time shares are medians of per-sample shares. SQLite in memory, connection never opened.");
        sb.AppendLine("Construction and QueryPreparer are measured directly (stopwatch + `GC.GetAllocatedBytesForCurrentThread`); the other stages are timed by the product's `IQueryPreparationInterceptor`.").AppendLine();

        foreach (var (arm, armRows) in rows.GroupBy(static r => r.Arm).Select(static g => (g.Key, g.ToList())))
        {
            sb.AppendLine($"## {arm}").AppendLine();
            sb.AppendLine($"SQL: {armRows[0].SqlChars} chars, samples: {armRows[0].Samples}.").AppendLine();
            sb.AppendLine("| block | time µs (median) | time share | allocated B (median) | alloc share |");
            sb.AppendLine("|---|---:|---:|---:|---:|");
            foreach (var row in armRows)
                sb.AppendLine($"| {row.Block} | {row.TimeUs:F2} | {row.TimeShare:P1} | {row.AllocBytes} | {row.AllocShare:P1} |");
            sb.AppendLine();
        }

        var text = sb.ToString();
        Console.WriteLine(text);
        File.WriteAllText(outputPath, text);
        return 0;
    }

    public static int RunScaling(string outputPath)
    {
        var builder = new DataContextBuilder();
        builder.AddPreparationInterceptor(new CollectingInterceptor());
        using var db = new SqliteDataContext("Data Source=:memory:", builder);
        var repo = new TestDataRepository(db);

        var rows = new List<Row>();
        var tokenRows = new List<(int Predicates, int Tokens, int Ints, int Longs, int Payloads, int SqlChars)>();

        foreach (var n in new[] { 1, 5, 20, 50, 100, 200, 500 })
        {
            var coldRows = Measure(db, repo, $"cold-n{n}", n <= 20 ? 200 : n <= 100 ? 60 : 30, r => T460Queries.Long(r, n), storeInCache: true, expectHit: false, purgeBeforeSample: true);
            rows.AddRange(coldRows);
            rows.AddRange(Measure(db, repo, $"hit-n{n}", n <= 20 ? 300 : 100, r => T460Queries.Long(r, n), storeInCache: true, expectHit: true));
            var uncachedRows = Measure(db, repo, $"uncached-n{n}", n <= 20 ? 120 : 40, r => T460Queries.Long(r, n), storeInCache: false, expectHit: false);
            rows.AddRange(uncachedRows);

            var command = T460Queries.Long(repo, n);
            command.PrepareCommand(false, CancellationToken.None);
            var shape = QueryCommand.PreparedShape.Capture(command);
            tokenRows.Add((n, shape?.Packed?.Count ?? 0, shape?.Packed?.IntCount ?? 0, shape?.Packed?.LongCount ?? 0, shape?.Packed?.PayloadCount ?? 0, uncachedRows[0].SqlChars));
        }

        var sb = new StringBuilder();
        sb.AppendLine("# IR fusion predicate scaling probe").AppendLine();
        sb.AppendLine("One preparation per sample; time shares are medians of per-sample shares. SQLite in memory, connection never opened.");
        sb.AppendLine("`Measure` pre-prepares the command via `PrepareCommand` before `GetPreparedQueryCommand` (same semantics as `--t460-stages`), so construction and QueryPreparer are measured directly (stopwatch + `GC.GetAllocatedBytesForCurrentThread`) and the other stages are timed by the product's `IQueryPreparationInterceptor`.").AppendLine();
        sb.AppendLine("For each predicate count `n`, `cold-n{n}` purges the plan cache before every sample (`storeInCache: true`), `hit-n{n}` expects a cache hit, and `uncached-n{n}` bypasses the cache.").AppendLine();

        foreach (var (arm, armRows) in rows.GroupBy(static r => r.Arm).Select(static g => (g.Key, g.ToList())))
        {
            sb.AppendLine($"## {arm}").AppendLine();
            sb.AppendLine($"SQL: {armRows[0].SqlChars} chars, samples: {armRows[0].Samples}.").AppendLine();
            sb.AppendLine("| block | time µs (median) | time share | allocated B (median) | alloc share |");
            sb.AppendLine("|---|---:|---:|---:|---:|");
            foreach (var row in armRows)
                sb.AppendLine($"| {row.Block} | {row.TimeUs:F2} | {row.TimeShare:P1} | {row.AllocBytes} | {row.AllocShare:P1} |");
            sb.AppendLine();
        }

        sb.AppendLine("## stored tokens").AppendLine();
        sb.AppendLine("| predicates | tokens | ints | longs | payloads | sql chars |");
        sb.AppendLine("|---:|---:|---:|---:|---:|---:|");
        foreach (var tokenRow in tokenRows)
            sb.AppendLine($"| {tokenRow.Predicates} | {tokenRow.Tokens} | {tokenRow.Ints} | {tokenRow.Longs} | {tokenRow.Payloads} | {tokenRow.SqlChars} |");
        sb.AppendLine();

        var text = sb.ToString();
        Console.WriteLine(text);
        File.WriteAllText(outputPath, text);
        return 0;
    }

    private static List<Row> Measure<T>(
        IDataContext db,
        TestDataRepository repo,
        string arm,
        int samples,
        Func<TestDataRepository, QueryCommand<T>> factory,
        bool storeInCache,
        bool expectHit,
        bool purgeBeforeSample = false)
    {
        for (var i = 0; i < Math.Max(samples / 10, 20); i++)
            _ = db.GetPreparedQueryCommand(factory(repo), false, storeInCache, CancellationToken.None);

        var timeUs = Blocks.ToDictionary(static b => b, static _ => new List<double>());
        var allocBytes = Blocks.ToDictionary(static b => b, static _ => new List<long>());
        var timeShare = Blocks.ToDictionary(static b => b, static _ => new List<double>());
        var allocShare = Blocks.ToDictionary(static b => b, static _ => new List<double>());
        var sqlChars = 0;

        for (var sample = 0; sample < samples; sample++)
        {
            // Outside the timed region: a real cold miss is forced, so the plan-cache blocks
            // (key, probe, publication) are measured instead of being bypassed.
            if (purgeBeforeSample) db.PurgeQueryCache();

            var beforeConstruct = GC.GetAllocatedBytesForCurrentThread();
            var constructStart = Stopwatch.GetTimestamp();
            var command = factory(repo);
            var constructUs = Stopwatch.GetElapsedTime(constructStart).TotalMicroseconds;
            var constructAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeConstruct;

            // QueryPreparer (normalization and translation of the command), measured directly.
            // dontCalculateHash mirrors what the planner would pass: it skips the hash when the
            // plan cache is bypassed.
            var beforePrepare = GC.GetAllocatedBytesForCurrentThread();
            var prepareStart = Stopwatch.GetTimestamp();
            command.PrepareCommand(!storeInCache, CancellationToken.None);
            var prepareUs = Stopwatch.GetElapsedTime(prepareStart).TotalMicroseconds;
            var prepareAlloc = GC.GetAllocatedBytesForCurrentThread() - beforePrepare;

            CollectingInterceptor.Observations.Clear();
            CollectingInterceptor.ProbeOutcomes.Clear();
            var startAlloc = GC.GetAllocatedBytesForCurrentThread();
            var prepared = db.GetPreparedQueryCommand(command, false, storeInCache, CancellationToken.None);
            var preparationAlloc = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
            sqlChars = prepared is DbPreparedQueryCommand<T> dbCommand ? dbCommand.DbCommand.CommandText.Length : 0;

            if (expectHit && CollectingInterceptor.ProbeOutcomes.Any(static o => o != QueryPreparationOutcome.Hit))
                throw new InvalidOperationException($"T460 {arm}: expected a cache hit on every preparation.");
            if (!expectHit && CollectingInterceptor.ProbeOutcomes.Any(static o => o == QueryPreparationOutcome.Hit))
                throw new InvalidOperationException($"T460 {arm}: an uncached arm read a cached plan.");

            var time = new double[Blocks.Length];
            time[(int)Block.Construct] = constructUs;
            time[(int)Block.QueryPreparer] = prepareUs;

            double preparationUs = 0;
            foreach (var observation in CollectingInterceptor.Observations)
            {
                var block = observation.Event switch
                {
                    QueryPreparationEvents.CacheKey => (int)Block.PlanKey,
                    QueryPreparationEvents.CacheProbe => (int)Block.CacheProbe,
                    QueryPreparationEvents.SqlRender => (int)Block.SqlRender,
                    QueryPreparationEvents.Publication => (int)Block.Publication,
                    _ => -1,
                };

                if (observation.Event == QueryPreparationEvents.Result)
                {
                    preparationUs = observation.Elapsed.TotalMicroseconds;
                    continue;
                }

                if (block < 0) continue;
                time[block] += observation.Elapsed.TotalMicroseconds;
            }

            time[(int)Block.Remainder] = Math.Max(
                preparationUs - (time[(int)Block.PlanKey] + time[(int)Block.CacheProbe] + time[(int)Block.SqlRender] + time[(int)Block.Publication]),
                0);

            // Exact allocation buckets: construction, QueryPreparer, and the rest of the call.
            // The rest is one bucket because per-stage attribution inside it is not reliable.
            var alloc = new long[Blocks.Length];
            alloc[(int)Block.Construct] = constructAlloc;
            alloc[(int)Block.QueryPreparer] = prepareAlloc;
            alloc[(int)Block.Remainder] = preparationAlloc;

            var totalUs = time.Sum();
            var totalAlloc = alloc.Sum();
            for (var i = 0; i < Blocks.Length; i++)
            {
                timeUs[Blocks[i]].Add(time[i]);
                allocBytes[Blocks[i]].Add(alloc[i]);
                timeShare[Blocks[i]].Add(totalUs > 0 ? time[i] / totalUs : 0);
                allocShare[Blocks[i]].Add(totalAlloc > 0 ? alloc[i] / (double)totalAlloc : 0);
            }
        }

        var rows = new List<Row>(Blocks.Length);
        foreach (var block in Blocks)
        {
            rows.Add(new Row(
                arm,
                block.ToString(),
                sqlChars,
                samples,
                Median(timeUs[block]),
                Median(timeShare[block]),
                Median(allocBytes[block]),
                Median(allocShare[block])));
        }

        return rows;
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static long Median(List<long> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private sealed class CollectingInterceptor : IQueryPreparationInterceptor
    {
        public static readonly List<Observation> Observations = [];
        public static readonly List<QueryPreparationOutcome> ProbeOutcomes = [];

        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.All;

        public QueryPreparationEvents Events => QueryPreparationEvents.All;

        public void OnPreparation(in QueryPreparationObservation observation)
        {
            if (observation.Event == QueryPreparationEvents.CacheProbe && observation.Outcome is { } outcome)
                ProbeOutcomes.Add(outcome);

            Observations.Add(new Observation(observation.Event, observation.Elapsed ?? TimeSpan.Zero));
        }
    }

    private readonly record struct Observation(QueryPreparationEvents Event, TimeSpan Elapsed);

    private readonly record struct Row(
        string Arm,
        string Block,
        int SqlChars,
        int Samples,
        double TimeUs,
        double TimeShare,
        long AllocBytes,
        double AllocShare);
}
