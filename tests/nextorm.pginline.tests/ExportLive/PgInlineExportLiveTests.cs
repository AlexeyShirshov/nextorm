using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineExportLiveTests
{
    [Theory]
    [InlineData("QEX-004")]
    [InlineData("QEX-005")]
    public void ExportsFlatProjection(string criterion)
    {
        WithContext(db =>
        {
            Seed(db);
            var query = db.From<ExportLiveRow>().Where(x => x.Id <= 2).OrderBy(x => x.Id).Select(x => new { x.Id, x.Label });
            using var stream = new MemoryStream();
            if (criterion == "QEX-004")
                query.WriteJson(stream, new JsonStreamOptions());
            else
                query.WriteCsv(stream, new CsvStreamOptions());
            var actual = Encoding.UTF8.GetString(stream.ToArray());
            if (criterion == "QEX-004")
            {
                using var json = JsonDocument.Parse(actual);
                json.RootElement.EnumerateArray().Select(x => (x.GetProperty("Id").GetInt32(), x.GetProperty("Label").GetString()))
                    .Should().Equal((1, "left-match"), (2, "left-only"));
            }
            else
                actual.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').Should().Equal("Id,Label", "1,left-match", "2,left-only");
        });
    }

    private static void Seed(PgInlineDataSession db) => db.Engine.Execute("""
        create table export_live_rows (id integer primary key, bucket integer not null, label text not null);
        insert into export_live_rows values
          (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
          (4, 1, 'right-match'), (5, 3, 'right-only');
        """);

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-export-");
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

    [SqlTable("export_live_rows")]
    private sealed class ExportLiveRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
