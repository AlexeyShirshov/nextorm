using System.Text;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #460, share probe: how much of one preparation call is SQL text rendering. It registers a
/// public <see cref="IQueryPreparationInterceptor"/> that times the product's own
/// <see cref="QueryPreparationEvents.SqlRender"/> and <see cref="QueryPreparationEvents.Result"/>
/// stages, so both the numerator and the denominator come from the same instrumented path.
/// <para>
/// Query construction happens outside the measurement; only <c>GetPreparedQueryCommand</c> is
/// measured, in batches, and the median per-call value is reported. The context is SQLite in memory
/// and is never opened. Guard: the cache-hit arm must probe Hit every time and the uncached arms
/// must never probe Hit; a violated guard aborts the probe instead of publishing a wrong number.
/// The instrumented process measured absolute preparation times several times above the BDN
/// cold-path run, so only the share is used; the BDN numbers are the absolute costs.
/// </para>
/// </summary>
internal static class T460SqlRenderShareProbe
{
    public static int Run(string outputPath)
    {
        var builder = new DataContextBuilder();
        builder.AddPreparationInterceptor(new CollectingInterceptor());
        using var db = new SqliteDataContext("Data Source=:memory:", builder);
        var repo = new TestDataRepository(db);

        var rows = new[]
        {
            Measure(db, repo, "short", samples: 100, batch: 16, static r => T460Queries.Short(r), storeInCache: false, expectHit: false),
            Measure(db, repo, "complex", samples: 100, batch: 8, static r => T460Queries.Complex(r), storeInCache: false, expectHit: false),
            Measure(db, repo, "long", samples: 30, batch: 2, static r => T460Queries.Long(r), storeInCache: false, expectHit: false),
            Measure(db, repo, "cache-hit", samples: 100, batch: 16, static r => T460Queries.Hit(r), storeInCache: true, expectHit: true),
        };

        var sb = new StringBuilder();
        sb.AppendLine("# T460 SQL render share probe").AppendLine();
        sb.AppendLine("`nextorm.sql.render` vs the whole preparation, both timed by the product's `IQueryPreparationInterceptor`; medians of batched per-call means.");
        sb.AppendLine("SQLite in-memory context, connection never opened, single process.").AppendLine();
        sb.AppendLine("| arm | sql chars | prepare µs (median) | sql render µs (median) | render share | allocated B (median) |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach (var row in rows)
            sb.AppendLine($"| {row.Arm} | {row.SqlChars} | {row.TotalUs:F2} | {row.RenderUs:F2} | {row.RenderShare:P1} | {row.AllocatedBytes} |");

        var text = sb.ToString();
        Console.WriteLine(text);
        File.WriteAllText(outputPath, text);
        return 0;
    }

    private static Row Measure<T>(
        IDataContext db,
        TestDataRepository repo,
        string arm,
        int samples,
        int batch,
        Func<TestDataRepository, QueryCommand<T>> factory,
        bool storeInCache,
        bool expectHit)
    {
        for (var i = 0; i < batch * 5; i++)
            _ = db.GetPreparedQueryCommand(factory(repo), false, storeInCache, CancellationToken.None);

        var total = new List<double>(samples);
        var render = new List<double>(samples);
        var allocated = new List<long>(samples);
        var sqlChars = -1;
        for (var sample = 0; sample < samples; sample++)
        {
            double totalSum = 0;
            double renderSum = 0;
            long allocSum = 0;
            for (var i = 0; i < batch; i++)
            {
                var command = factory(repo);
                CollectingInterceptor.SqlRenderSpans.Clear();
                CollectingInterceptor.ResultSpans.Clear();
                CollectingInterceptor.ProbeOutcomes.Clear();

                var before = GC.GetAllocatedBytesForCurrentThread();
                var prepared = db.GetPreparedQueryCommand(command, false, storeInCache, CancellationToken.None);
                allocSum += GC.GetAllocatedBytesForCurrentThread() - before;
                if (prepared is DbPreparedQueryCommand<T> dbCommand)
                    sqlChars = dbCommand.DbCommand.CommandText.Length;

                if (expectHit && CollectingInterceptor.ProbeOutcomes.Any(static o => o != QueryPreparationOutcome.Hit))
                    throw new InvalidOperationException($"T460 {arm}: expected a cache hit on every preparation.");
                if (!expectHit && CollectingInterceptor.ProbeOutcomes.Any(static o => o == QueryPreparationOutcome.Hit))
                    throw new InvalidOperationException($"T460 {arm}: an uncached arm read a cached plan.");

                totalSum += CollectingInterceptor.ResultSpans.Sum(static span => span.TotalMicroseconds);
                renderSum += CollectingInterceptor.SqlRenderSpans.Sum(static span => span.TotalMicroseconds);
            }

            total.Add(totalSum / batch);
            render.Add(renderSum / batch);
            allocated.Add(allocSum / batch);
        }

        return new Row(arm, sqlChars, Median(total), Median(render), Median(allocated));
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
        public static readonly List<TimeSpan> SqlRenderSpans = [];
        public static readonly List<TimeSpan> ResultSpans = [];
        public static readonly List<QueryPreparationOutcome> ProbeOutcomes = [];

        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.SqlRender | QueryPreparationEvents.Result;

        public QueryPreparationEvents Events => QueryPreparationEvents.SqlRender | QueryPreparationEvents.Result | QueryPreparationEvents.CacheProbe;

        public void OnPreparation(in QueryPreparationObservation observation)
        {
            if (observation.Event == QueryPreparationEvents.CacheProbe)
            {
                if (observation.Outcome is { } outcome) ProbeOutcomes.Add(outcome);
                return;
            }

            if (observation.Elapsed is not { } elapsed) return;
            if (observation.Event == QueryPreparationEvents.SqlRender) SqlRenderSpans.Add(elapsed);
            else if (observation.Event == QueryPreparationEvents.Result) ResultSpans.Add(elapsed);
        }
    }

    private readonly record struct Row(string Arm, int SqlChars, double TotalUs, double RenderUs, long AllocatedBytes)
    {
        public double RenderShare => TotalUs > 0 ? RenderUs / TotalUs : 0;
    }
}
