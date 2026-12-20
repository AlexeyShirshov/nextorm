using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.AotPgInlineProbe;

/// <summary>
/// Executable native-consumption scenarios for the candidate <c>nextorm.pginline</c> package.
/// The same source runs under JIT and Native AOT; every scenario prints an explicit marker and
/// any failure makes the process exit non-zero. Scenarios cover typed parameterized query/DML,
/// a native transaction rollback, and PostgreSQL <c>integer[]</c> binding + materialisation.
/// </summary>
internal static class PgInlineProbeScenarios
{
    public static int RunAll(string dataDirectory)
    {
        var failures = 0;
        using var executor = new PgInlinePostgresExecutor(dataDirectory);
        // Planning-only context from the driver-free SQL package (a nextorm.pginline dependency):
        // builders render through it, execution happens only on the PgInline engine.
        var ctx = new PostgresSqlDataContext(new DataContextBuilder());

        failures += Run("typed-dml", () =>
        {
            Execute(executor, "create table probe_items (id integer primary key, name text not null, score integer not null)");
            var inserted = executor.ExecuteInsertReturning(
                ctx.CreateInsertBuilder<ProbeItem>()
                    .Values(new ProbeItem { Id = 1, Name = "alpha", Score = 10 })
                    .Returning(x => x.Name));
            if (inserted.Count != 1 || inserted[0] != "alpha")
                throw new InvalidOperationException("insert returning mismatch");

            var updated = executor.ExecuteUpdateReturning(
                ctx.CreateUpdateBuilder<ProbeItem>()
                    .Set(x => x.Score, 20)
                    .Where(x => x.Id == 1)
                    .Returning(x => x.Score));
            if (updated.Count != 1 || updated[0] != 20)
                throw new InvalidOperationException("update returning mismatch");

            var rows = executor.ToList<ProbeItem>(ctx, ctx.From<ProbeItem>().Where(x => x.Id == 1));
            if (rows.Count != 1 || rows[0].Name != "alpha" || rows[0].Score != 20)
                throw new InvalidOperationException("typed read mismatch");

            var deleted = executor.ExecuteDeleteReturning(
                ctx.CreateDeleteBuilder<ProbeItem>()
                    .Where(x => x.Id == 1)
                    .Returning(x => x.Name));
            if (deleted.Count != 1 || deleted[0] != "alpha")
                throw new InvalidOperationException("delete returning mismatch");
            Console.WriteLine("PROBE_TYPED_DML_PASS");
        });

        failures += Run("int-array", () =>
        {
            Execute(executor, "create table probe_arrays (id integer primary key, scores integer[])");
            Execute(executor, "insert into probe_arrays (id, scores) values (1, ARRAY[7,8,9]), (2, '{}'::integer[]), (3, null)");
            executor.ExecuteRaw(
                "insert into probe_arrays (id, scores) values (@id, @scores)",
                new ProcedureParameter("id", 4),
                new ProcedureParameter("scores", new[] { int.MaxValue, -5, int.MinValue }));
            var matched = executor.ExecuteRaw(
                "select id from probe_arrays where scores = @scores",
                new ProcedureParameter("scores", new[] { 7, 8, 9 }));
            if (matched.RowCount != 1 || matched.Get<int>(0, 0) != 1)
                throw new InvalidOperationException("int[] parameter equality mismatch");

            var rows = executor.ToList<ProbeArrayItem>(
                ctx, ctx.From<ProbeArrayItem>().Where(x => x.Id >= 1 && x.Id <= 4));
            if (rows.Count != 4
                || !(rows.Single(r => r.Id == 1).Scores ?? []).SequenceEqual(new[] { 7, 8, 9 })
                || rows.Single(r => r.Id == 2).Scores is not { Length: 0 }
                || rows.Single(r => r.Id == 3).Scores is not null
                || !(rows.Single(r => r.Id == 4).Scores ?? []).SequenceEqual(new[] { int.MaxValue, -5, int.MinValue }))
                throw new InvalidOperationException("int[] materialisation mismatch");
            Console.WriteLine("PROBE_INTARRAY_PASS");
        });

        failures += Run("transaction-rollback", () =>
        {
            using var transaction = executor.BeginNativeTransaction();
            executor.ExecuteInsertReturning(
                ctx.CreateInsertBuilder<ProbeItem>()
                    .Values(new ProbeItem { Id = 9, Name = "rolled", Score = 1 })
                    .Returning(x => x.Name),
                transaction);
            transaction.Rollback();
            var rows = executor.ToList<ProbeItem>(ctx, ctx.From<ProbeItem>().Where(x => x.Id == 9));
            if (rows.Count != 0)
                throw new InvalidOperationException("rollback did not discard the insert");
            Console.WriteLine("PROBE_TX_PASS");
        });

        Console.WriteLine(failures == 0 ? "PGINLINE_PROBE_OK" : $"PGINLINE_PROBE_FAIL failures={failures}");
        return failures == 0 ? 0 : 1;
    }

    private static int Run(string name, Action scenario)
    {
        try
        {
            scenario();
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PROBE_{name}_FAIL {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void Execute(PgInlinePostgresExecutor executor, string sql)
    {
        // The executor's raw-SQL execution surface used by the test harness seeds the schema;
        // it goes through the same public raw path as the scenarios themselves.
        executor.ExecuteRaw(sql);
    }
}

[SqlTable("probe_items")]
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicConstructors)]
public sealed class ProbeItem
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("score")]
    public int Score { get; set; }
}

[SqlTable("probe_arrays")]
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicConstructors)]
public sealed class ProbeArrayItem
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("scores")]
    public int[]? Scores { get; set; }
}
