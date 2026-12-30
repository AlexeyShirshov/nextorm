using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineDwrLiveTests
{
    [Fact]
    public void InsertWithExplicitKeyPersistsRowWithThatKey()
    {
        WithContext(db =>
        {
            Seed(db);
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // DWR-001 only: insert with an explicitly given key. The table
            // has no generated-key default, so a missing or substituted key
            // cannot produce Id 44. The write call returning is not the
            // proof: the row below is observed back from stored state with
            // every expected value, and no other row is added or changed.
            var returned = db.CreateInsertBuilder<DwrRow>()
                .Values(new DwrRow { Id = 44, Bucket = 20, Label = "inserted-44", Amount = 777 })
                .Returning(x => x.Label).ToList();
            returned.Should().Equal("inserted-44");

            State(db).Should().BeEquivalentTo(
                ExpectedSeed().Append(new DwrRow { Id = 44, Bucket = 20, Label = "inserted-44", Amount = 777 }));
            db.From<DwrRow>().Where(x => x.Id == 44).ToList()
                .Should().ContainSingle()
                .Which.Should().BeEquivalentTo(new DwrRow { Id = 44, Bucket = 20, Label = "inserted-44", Amount = 777 });
            db.From<DwrRow>().Where(x => x.Id == 6).ToList().Should().BeEmpty();
        });
    }

    [Fact]
    public void UpdateWithConstantChangesOnlyRowsInScope()
    {
        WithContext(db =>
        {
            Seed(db);
            const string constant = "updated-constant";
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // DWR-002 only: update with a constant over the Bucket == 20
            // scope (Ids 2 and 3). Their stored labels 'beta'/'gamma'
            // differ from the constant before the write, so a no-op update
            // or a wrong constant cannot pass; rows outside the scope and
            // the Amount column of targeted rows must stay unchanged.
            var returned = db.CreateUpdateBuilder<DwrRow>()
                .Set(x => x.Label, constant).Where(x => x.Bucket == 20)
                .Returning(x => x.Label).ToList();
            returned.Should().BeEquivalentTo(constant, constant);

            State(db).Should().BeEquivalentTo(new[]
            {
                new DwrRow { Id = 1, Bucket = 10, Label = "alpha", Amount = 100 },
                new DwrRow { Id = 2, Bucket = 20, Label = constant, Amount = 200 },
                new DwrRow { Id = 3, Bucket = 20, Label = constant, Amount = 300 },
                new DwrRow { Id = 4, Bucket = 30, Label = "delta", Amount = 400 },
                new DwrRow { Id = 5, Bucket = 30, Label = "epsilon", Amount = 500 }
            });
        });
    }

    [Fact]
    public void DeleteByPredicateRemovesOnlyMatchingRows()
    {
        WithContext(db =>
        {
            Seed(db);
            State(db).Should().BeEquivalentTo(ExpectedSeed());

            // DWR-003 only: delete by the Bucket == 30 predicate (Ids 4
            // and 5). Stored state afterwards separates a correct delete
            // from an incomplete one (a matching row survives) and from an
            // overbroad one (a non-matching row disappears).
            var returned = db.CreateDeleteBuilder<DwrRow>()
                .Where(x => x.Bucket == 30)
                .Returning(x => x.Label).ToList();
            returned.Should().BeEquivalentTo("delta", "epsilon");

            State(db).Should().BeEquivalentTo(new[]
            {
                new DwrRow { Id = 1, Bucket = 10, Label = "alpha", Amount = 100 },
                new DwrRow { Id = 2, Bucket = 20, Label = "beta", Amount = 200 },
                new DwrRow { Id = 3, Bucket = 20, Label = "gamma", Amount = 300 }
            });
            db.From<DwrRow>().Where(x => x.Id == 4 || x.Id == 5).ToList().Should().BeEmpty();
        });
    }

    private static DwrRow[] ExpectedSeed() =>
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
            create table dwr_rows (id integer primary key, bucket integer not null, label text not null, amount integer not null);
            insert into dwr_rows values
              (1, 10, 'alpha', 100), (2, 20, 'beta', 200), (3, 20, 'gamma', 300),
              (4, 30, 'delta', 400), (5, 30, 'epsilon', 500);
            """);
    }

    private static List<DwrRow> State(PgInlineDataSession db) =>
        db.From<DwrRow>().OrderBy(x => x.Id).ToList();

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-dwr-");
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

    [SqlTable("dwr_rows")]
    private sealed class DwrRow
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
