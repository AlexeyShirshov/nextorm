using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[Collection("SqlServer")]
public sealed class ExplicitBatchCaptureCacheTests
{
    private const string CaptureName = "@captured";
    private const string PlainDefinition = "id int, score int";

    [Fact]
    public void CaptureReadIsScopedToTheCompleteBatchAndUsesTheCurrentRows()
    {
        using var context = OpenDatabase();
        context.Dialect.BatchUsesJoinedCommand.Should().BeTrue();

        BatchResult Run(int id, int score, string definition = PlainDefinition, bool changeTail = false)
        {
            var batch = Capture(context, id, score, definition);
            var read = ReadCapture(batch, id);
            var rows = context.From<Row>().Where(row => row.Id == id);
            return batch.AddQuery(read).AddQuery(changeTail ? rows.Select(row => row.Score) : rows.Select(row => row.Id))
                .Execute();
        }

        var cold = Run(1, 10);
        cold.Read<CapturedRow>().Should().Equal(new CapturedRow(1, 10));
        cold.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);

        var warm = Run(2, 20);
        warm.Read<CapturedRow>().Should().Equal(new CapturedRow(2, 20));
        warm.Read<int>().Should().Equal(2);
        context.BatchScopedReadTemplateHits.Should().Be(2);
        context.BatchExecutableCacheHits.Should().Be(1);

        var changedTail = Run(3, 30, changeTail: true);
        changedTail.Read<CapturedRow>().Should().Equal(new CapturedRow(3, 30));
        changedTail.Read<int>().Should().Equal(30);
        context.BatchScopedReadTemplateHits.Should().Be(2);
        context.BatchExecutableCacheHits.Should().Be(1);

        var changedDefinition = Run(4, 40, "id INT, score int");
        changedDefinition.Read<CapturedRow>().Should().Equal(new CapturedRow(4, 40));
        changedDefinition.Read<int>().Should().Equal(4);
        context.BatchScopedReadTemplateHits.Should().Be(2);
        context.BatchExecutableCacheHits.Should().Be(1);

        var outside = ReadCapture(Capture(context, 5, 50, PlainDefinition), 5);
        FluentActions.Invoking(() => outside.ToList()).Should().Throw<NotSupportedException>().WithMessage("*batch output source*");
        context.BatchReadTemplateHits.Should().Be(0);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void CaptureWithAnUnprovenDeclarationRendersAndExecutesWithoutEitherCache()
    {
        using var context = OpenDatabase();
        List<CapturedRow> Run(int id)
        {
            var batch = Capture(context, id, id * 10, "id int NOT NULL, score int");
            return batch.Query(ReadCapture(batch, id)).ToList();
        }

        Run(1).Should().Equal(new CapturedRow(1, 10));
        Run(2).Should().Equal(new CapturedRow(2, 20));
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    private static DataContext OpenDatabase()
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is unavailable.");
        var context = new SqlServerDataContext(SqlServerContainer.ConnectionString, new DataContextBuilder());
        try
        {
            context.EnsureConnectionOpen();
            using var setup = context.CreateCommand("CREATE TABLE #nextorm_batch_cache_419 (id int PRIMARY KEY, score int NOT NULL)");
            setup.ExecuteNonQuery();
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static BatchBuilder Capture(DataContext context, int id, int score, string definition)
        => context.CreateBatchBuilder().OutputIntoTableVariable(context.CreateInsertBuilder<Row>()
            .Value(row => row.Id, id).Value(row => row.Score, score)
            .Returning(row => new { row.Id, row.Score }), CaptureName, definition);

    private static QueryCommand<CapturedRow> ReadCapture(BatchBuilder batch, int id)
        => batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") == id)
            .Select(row => new CapturedRow(row.GetInt32("id"), row.GetInt32("score")));

    private sealed record CapturedRow(int Id, int Score);

    [Table("#nextorm_batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }
    }
}
