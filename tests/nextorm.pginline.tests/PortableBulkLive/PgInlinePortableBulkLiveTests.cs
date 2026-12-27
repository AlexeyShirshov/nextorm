using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlinePortableBulkLiveTests
{
    [Fact]
    public void PortableBulkInsertPersistsExpectedRowsWithTransmittedValues()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table portable_bulk_rows (id integer primary key, bucket integer not null, label text not null);
                insert into portable_bulk_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);

            var written = db.CreateBulkInsertBuilder<BulkRow>(x => x.Mode(BulkInsertMode.Portable))
                .Values([
                    new BulkRow { Id = 6, Bucket = 3, Label = "bulk-a" },
                    new BulkRow { Id = 7, Bucket = 3, Label = "bulk-b" }])
                .BulkInsert();

            written.Should().Be(2);
            var inserted = db.From<BulkRow>().Where(x => x.Id >= 6).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Bucket, x.Label }).ToList();
            inserted.Should().Equal(
                new { Id = 6, Bucket = 3, Label = "bulk-a" },
                new { Id = 7, Bucket = 3, Label = "bulk-b" });
            var state = db.From<BulkRow>().OrderBy(x => x.Id).Select(x => x.Label).ToList();
            state.Should().Equal("left-match", "left-only", "left-only", "right-match", "right-only", "bulk-a", "bulk-b");
        });
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-portable-bulk-");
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

    [SqlTable("portable_bulk_rows")]
    private sealed class BulkRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
