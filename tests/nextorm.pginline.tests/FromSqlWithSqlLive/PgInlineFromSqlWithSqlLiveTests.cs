using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineFromSqlWithSqlLiveTests
{
    [Fact]
    public void FromSqlReturnsRowsDefinedBySuppliedSql()
    {
        WithContext(db =>
        {
            Seed(db);
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // QSL-FROMSQL-LIVE only: the supplied SQL is the FROM source.
            // It filters Bucket == 20 and transforms Label with a suffix
            // that no stored row carries, so the suffixed labels below can
            // only come from the supplied SQL being evaluated as the
            // source -- not from a substituted table source, a wrong
            // result, or a call that never executed. The typed baseline
            // first proves the stored labels in that scope are the plain
            // 'beta'/'gamma'. Literal SQL only: no parameter binding is
            // claimed by this fact.
            const string sql = "select id, label || '-fromsql' as label from qsl_rows where bucket = 20";

            db.From<QslRow>().Where(x => x.Bucket == 20).OrderBy(x => x.Id)
                .Select(x => x.Label).ToList()
                .Should().Equal("beta", "gamma");

            var ids = db.FromSql(sql).Select(x => x.GetInt32("id")).ToList();
            ids.Should().BeEquivalentTo(new[] { 2, 3 });

            var labels = db.FromSql(sql).Select(x => x.GetString("label")).ToList();
            labels.Should().BeEquivalentTo(new[] { "beta-fromsql", "gamma-fromsql" });

            // The reads change nothing: the full seed is still the stored state.
            State(db).Should().BeEquivalentTo(ExpectedSeed());
        });
    }

    [Fact]
    public void WithSqlReplacesTypedQuerySql()
    {
        WithContext(db =>
        {
            Seed(db);
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // QSL-WITHSQL-LIVE only: the typed query points at Id == 1, and
            // the baseline proves that predicate alone yields exactly [1].
            // WithSql then replaces the generated SQL with a literal
            // statement over Bucket == 30. Observing [4, 5] therefore
            // distinguishes the supplied SQL being executed from it being
            // ignored (which would return [1]). Literal SQL only: no
            // parameter binding is claimed by this fact, and no separate
            // FromSql result proves this behaviour.
            db.From<QslRow>().Where(x => x.Id == 1).Select(x => x.Id).ToList()
                .Should().Equal(1);

            var ids = db.From<QslRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql("select id from qsl_rows where bucket = 30 order by id").ToList();
            ids.Should().Equal(4, 5);

            // The read changes nothing: the full seed is still the stored state.
            State(db).Should().BeEquivalentTo(ExpectedSeed());
        });
    }

    private static QslRow[] ExpectedSeed() =>
    [
        new() { Id = 1, Bucket = 10, Label = "alpha", Amount = 100 },
        new() { Id = 2, Bucket = 20, Label = "beta", Amount = 200 },
        new() { Id = 3, Bucket = 20, Label = "gamma", Amount = 300 },
        new() { Id = 4, Bucket = 30, Label = "delta", Amount = 400 },
        new() { Id = 5, Bucket = 30, Label = "epsilon", Amount = 500 }
    ];

    private static void Seed(PgInlineDataSession db)
    {
        db.Engine.Execute("""
            create table qsl_rows (id integer primary key, bucket integer not null, label text not null, amount integer not null);
            insert into qsl_rows values
              (1, 10, 'alpha', 100), (2, 20, 'beta', 200), (3, 20, 'gamma', 300),
              (4, 30, 'delta', 400), (5, 30, 'epsilon', 500);
            """);
    }

    private static List<QslRow> State(PgInlineDataSession db) =>
        db.From<QslRow>().OrderBy(x => x.Id).ToList();

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-qsl-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("qsl_rows")]
    private sealed class QslRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";

        [Column("amount")]
        public int Amount { get; set; }
    }
}
