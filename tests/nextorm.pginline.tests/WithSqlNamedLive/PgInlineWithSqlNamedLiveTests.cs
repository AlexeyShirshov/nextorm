using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineWithSqlNamedLiveTests
{
    [Fact]
    public void WithSqlNamedParameterControlsResult()
    {
        WithContext(db =>
        {
            Seed(db);
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // WITHSQL-NAMED-BINDING only: the typed query points at
            // Id == 1, and the baseline proves that predicate alone
            // yields exactly [1]. WithSql then replaces the generated
            // SQL with user SQL filtering on the separately bound
            // named parameter @target, given three different values
            // in this one execution. Observing [2] for target=2,
            // [4] for target=4 and an empty result for target=999
            // distinguishes the bound value being applied through
            // WithSql from it being ignored (which could not select
            // by the supplied value and would keep returning [1]),
            // bound incorrectly, or replaced by a fixed value
            // regardless of input (a fixed 2 would fail the
            // target=4 read). The historical source expectation [2]
            // for target=2 alone would not distinguish those cases,
            // so it is not presented as proof here. Literal WithSql
            // (N28), FromSql @target (N34) and ExecuteRaw @name (N23)
            // are accepted in earlier steps and are not repeated or
            // credited by this fact; $n and the whole QSL-002/QSL
            // group are not claimed.
            const string named = "select id from matrix_rows where id = @target order by id";

            db.From<NamedRow>().Where(x => x.Id == 1).Select(x => x.Id).ToList()
                .Should().Equal(1);

            var forTarget2 = db.From<NamedRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql(named, new { target = 2 }).ToList();
            var forTarget4 = db.From<NamedRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql(named, new { target = 4 }).ToList();
            var forTarget999 = db.From<NamedRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql(named, new { target = 999 }).ToList();

            forTarget2.Should().Equal(2);
            forTarget4.Should().Equal(4);
            forTarget999.Should().BeEmpty();

            // The reads change nothing: the full seed is still the stored state.
            State(db).Should().BeEquivalentTo(ExpectedSeed());
        });
    }

    private static NamedRow[] ExpectedSeed() =>
    [
        new() { Id = 1, Bucket = 1, Label = "left-match" },
        new() { Id = 2, Bucket = 2, Label = "left-only" },
        new() { Id = 3, Bucket = 2, Label = "left-only" },
        new() { Id = 4, Bucket = 1, Label = "right-match" },
        new() { Id = 5, Bucket = 3, Label = "right-only" }
    ];

    private static void Seed(PgInlineDataContext db)
    {
        db.Engine.Execute("""
            create table matrix_rows (id integer primary key, bucket integer not null, label text not null);
            insert into matrix_rows values
              (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
              (4, 1, 'right-match'), (5, 3, 'right-only');
            """);
    }

    private static List<NamedRow> State(PgInlineDataContext db) =>
        db.From<NamedRow>().OrderBy(x => x.Id).ToList();

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-withsql-named-");
        try
        {
            using var db = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("matrix_rows")]
    private sealed class NamedRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
