using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[Collection("SqlServer")]
public sealed class ExplicitBatchCaptureCacheTests
{
    private const string CaptureName = "@captured";
    private const string PlainDefinition = "id int, score int";
    private const string WideDefinition = "id int, total bigint";

    [Fact]
    public void CaptureReadIsScopedToTheCompleteBatchAndUsesTheCurrentRows()
    {
        using var context = OpenDatabase();
        context.Dialect.BatchUsesJoinedCommand.Should().BeTrue();

        BatchResult Run(int id, int score, string definition = PlainDefinition, bool changeTail = false)
        {
            var batch = Capture(context, id, score, definition);
            var read = ReadCapture(batch, id);
            var independent = context.From<Row>().Where(row => row.Id == id).Select(row => row.Id);
            var rows = context.From<Row>().Where(row => row.Id == id);
            return changeTail
                ? batch.AddQuery(independent).AddQuery(rows.Select(row => row.Score + 1)).AddQuery(read).Execute()
                : batch.AddQuery(read).AddQuery(independent).AddQuery(rows.Select(row => row.Score)).Execute();
        }

        var cold = Run(1, 10);
        cold.Read<CapturedRow>().Should().Equal(new CapturedRow(1, 10));
        cold.Read<int>().Should().Equal(1);
        cold.Read<int>().Should().Equal(10);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
        var independent = context.BatchReadTemplateHits;

        var warm = Run(2, 20);
        warm.Read<CapturedRow>().Should().Equal(new CapturedRow(2, 20));
        warm.Read<int>().Should().Equal(2);
        warm.Read<int>().Should().Equal(20);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        var changedTail = Run(3, 30, changeTail: true);
        changedTail.Read<int>().Should().Equal(3);
        changedTail.Read<int>().Should().Equal(31);
        changedTail.Read<CapturedRow>().Should().Equal(new CapturedRow(3, 30));
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 3);
        context.BatchExecutableCacheHits.Should().Be(1);

        var changedDefinition = Run(4, 40, "id INT, score int");
        changedDefinition.Read<CapturedRow>().Should().Equal(new CapturedRow(4, 40));
        changedDefinition.Read<int>().Should().Equal(4);
        changedDefinition.Read<int>().Should().Equal(40);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 5);
        context.BatchExecutableCacheHits.Should().Be(1);

        var outside = ReadCapture(Capture(context, 5, 50, PlainDefinition), 5);
        FluentActions.Invoking(() => outside.ToList()).Should().Throw<NotSupportedException>().WithMessage("*batch output source*");
        context.BatchReadTemplateHits.Should().Be(independent + 5);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void CaptureWithAnUnprovenDeclarationRendersAndExecutesWithoutEitherCache()
    {
        using var context = OpenDatabase();
        IReadOnlyList<CapturedRow> Run(int id)
        {
            var batch = Capture(context, id, id * 10, "id int NOT NULL, score int");
            var result = batch.AddQuery(ReadCapture(batch, id))
                .AddQuery(context.From<Row>().Where(row => row.Id == id).Select(row => row.Id)).Execute();
            var captured = result.Read<CapturedRow>();
            result.Read<int>().Should().Equal(id);
            return captured;
        }

        Run(1).Should().Equal(new CapturedRow(1, 10));
        Run(2).Should().Equal(new CapturedRow(2, 20));
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    [Fact]
    public void MultiRowCaptureUsesTheCurrentBindingsAndMissesWhenTheRowCountChanges()
    {
        using var context = OpenDatabase();
        List<CapturedRow> Run(int firstId, int rowCount, int firstScore, int minimumId)
        {
            var batch = CaptureRows(context, firstId, rowCount, firstScore);
            return batch.Query(batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") >= minimumId)
                .Select(row => new CapturedRow(row.GetInt32("id"), row.GetInt32("score")))).ToList();
        }

        Run(1, 2, 10, 2).Should().Equal(new CapturedRow(2, 11));
        var scoped = context.BatchScopedReadTemplateHits;
        Run(3, 2, 30, 3).Should().BeEquivalentTo(new[] { new CapturedRow(3, 30), new CapturedRow(4, 31) });
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(5, 3, 50, 7).Should().Equal(new CapturedRow(7, 52));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(8, 3, 80, 9).Should().BeEquivalentTo(new[] { new CapturedRow(9, 81), new CapturedRow(10, 82) });
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
        context.BatchInsertTemplateHits.Should().Be(0);
        context.BatchReadTemplateHits.Should().Be(0);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(Enumerable.Range(1, 10));
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList()
            .Should().Equal(10, 11, 30, 31, 50, 51, 52, 80, 81, 82);
    }

    [Theory]
    [InlineData(128, 1)]
    [InlineData(129, 0)]
    public void MultiRowCaptureBoundsScopedTemplatesByTheNumberOfValues(int rowCount, int expectedHits)
    {
        using var context = OpenDatabase();
        List<CapturedRow> Run(int firstId, int firstScore)
        {
            var batch = CaptureRows(context, firstId, rowCount, firstScore);
            return batch.Query(ReadCapture(batch, firstId + rowCount - 1)).ToList();
        }

        Run(1, 10).Should().Equal(new CapturedRow(rowCount, rowCount + 9));
        var scoped = context.BatchScopedReadTemplateHits;
        Run(1 + rowCount, 1000).Should().Equal(new CapturedRow(2 * rowCount, rowCount + 999));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + expectedHits);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().Count().Should().Be(2 * rowCount);
    }

    [Fact]
    public void BigIntCaptureReusesBothCachesAndKeysOnTheExactDeclaration()
    {
        using var context = OpenWideDatabase();
        const long firstTotal = (long)int.MaxValue + 1;
        var cold = RunWideCapture(context, 1, firstTotal, WideDefinition);
        cold.Should().Equal(new CapturedWideRow(2, firstTotal + 1));
        var scoped = context.BatchScopedReadTemplateHits;

        var warm = RunWideCapture(context, 3, firstTotal + 10, WideDefinition);
        warm.Should().Equal(new CapturedWideRow(4, firstTotal + 11));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var changed = RunWideCapture(context, 5, firstTotal + 20, "id int, total BIGINT");
        changed.Should().Equal(new CapturedWideRow(6, firstTotal + 21));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchInsertTemplateHits.Should().Be(0);
        context.From<WideRow>().OrderBy(row => row.Id).Select(row => row.Total).ToList()
            .Should().Equal(firstTotal, firstTotal + 1, firstTotal + 10, firstTotal + 11, firstTotal + 20, firstTotal + 21);
    }

    [Fact]
    public void BigIntCaptureWithAConstraintExecutesWithoutEitherCache()
    {
        using var context = OpenWideDatabase();
        const string constrained = "id int, total bigint NOT NULL";
        const long firstTotal = 3_000_000_000;

        RunWideCapture(context, 1, firstTotal, constrained).Should().Equal(new CapturedWideRow(2, firstTotal + 1));
        RunWideCapture(context, 3, firstTotal + 10, constrained).Should().Equal(new CapturedWideRow(4, firstTotal + 11));
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
        context.From<WideRow>().Count().Should().Be(4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpdateAndDeleteCapturesReuseTheOrderedBatchWithoutReplayingRows(bool captureOnLeft)
    {
        const string updated = "@updated";
        const string deleted = "@deleted";
        using var context = OpenDatabase();
        using var seed = context.CreateCommand("""
            INSERT INTO #nextorm_batch_cache_419 VALUES (1, 10), (2, 20), (3, 30), (4, 40), (5, 50), (6, 60)
            """);
        seed.ExecuteNonQuery();

        BatchResult Run(int updateId, int score, int deleteId, bool deleteFirst = false)
        {
            var batch = context.CreateBatchBuilder();
            Expression<Func<Row, bool>> updatePredicate = captureOnLeft ? row => updateId == row.Id : row => row.Id == updateId;
            Expression<Func<Row, bool>> deletePredicate = captureOnLeft ? row => deleteId == row.Id : row => row.Id == deleteId;
            var update = context.CreateUpdateBuilder<Row>().Where(updatePredicate)
                .Set(row => row.Score, score).Returning(row => new { row.Id, row.Score });
            var delete = context.CreateDeleteBuilder<Row>().Where(deletePredicate)
                .Returning(row => new { row.Id, row.Score });
            if (deleteFirst)
            {
                batch.OutputIntoTableVariable(delete, deleted, PlainDefinition)
                    .OutputIntoTableVariable(update, updated, PlainDefinition);
            }
            else
            {
                batch.OutputIntoTableVariable(update, updated, PlainDefinition)
                    .OutputIntoTableVariable(delete, deleted, PlainDefinition);
            }
            return batch.AddQuery(ReadCapture(batch, updateId, updated)).AddQuery(ReadCapture(batch, deleteId, deleted)).Execute();
        }

        var cold = Run(1, 11, 2);
        cold.Read<CapturedRow>().Should().Equal(new CapturedRow(1, 11));
        cold.Read<CapturedRow>().Should().Equal(new CapturedRow(2, 20));
        var scoped = context.BatchScopedReadTemplateHits;
        context.BatchExecutableCacheHits.Should().Be(0);

        var warm = Run(3, 33, 4);
        warm.Read<CapturedRow>().Should().Equal(new CapturedRow(3, 33));
        warm.Read<CapturedRow>().Should().Equal(new CapturedRow(4, 40));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        var reordered = Run(5, 55, 6, deleteFirst: true);
        reordered.Read<CapturedRow>().Should().Equal(new CapturedRow(5, 55));
        reordered.Read<CapturedRow>().Should().Equal(new CapturedRow(6, 60));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 2, "changing only producer order changes the scoped key");
        context.BatchExecutableCacheHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchUpdateTemplateHits.Should().Be(0);
        context.BatchDeleteTemplateHits.Should().Be(0);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 3, 5);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(11, 33, 55);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BooleanUpdateCaptureReusesTheScopedReadWithTheCurrentBitParameter(bool negate, bool grouped)
    {
        using var context = OpenFlaggedDatabase();

        List<CapturedRow> Run(bool active, int score, int id)
        {
            Expression<Func<FlaggedRow, bool>> predicate = (negate, grouped) switch
            {
                (true, true) => row => !(row.Active == active || row.Id != id),
                (true, false) => row => !(row.Active == active),
                _ => row => row.Active == active,
            };
            var batch = context.CreateBatchBuilder().OutputIntoTableVariable(
                context.CreateUpdateBuilder<FlaggedRow>().Where(predicate)
                    .Set(row => row.Score, score).Returning(row => new { row.Id, row.Score }),
                CaptureName, PlainDefinition);
            return batch.Query(ReadCapture(batch, id)).ToList();
        }

        Run(!negate, 11, 1).Should().Equal(new CapturedRow(1, 11));
        var scoped = context.BatchScopedReadTemplateHits;
        Run(negate, 22, 2).Should().Equal(new CapturedRow(2, 22));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<FlaggedRow>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(11, 22);
    }

    [Fact]
    public void BitReadPredicateRebindsWithoutRerenderingTheStatement()
    {
        using var context = OpenFlaggedDatabase();
        List<int> Run(bool active) => context.CreateBatchBuilder()
            .Query(context.From<FlaggedRow>().Where(row => row.Active == active).Select(row => row.Id)).ToList();

        Run(true).Should().Equal(1);
        var templates = context.BatchReadTemplateHits;
        Run(false).Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(false, "id int, active bit", 1)]
    [InlineData(true, "id int, active BIT", 1)]
    [InlineData(false, "id int, active bit NOT NULL", 0)]
    public void BitCaptureReturnsCurrentValuesAndReusesOnlyPlainDeclarations(bool insert, string definition, int expectedHits)
    {
        using var context = OpenFlaggedDatabase();

        List<CapturedFlag> Run(int id, bool active)
        {
            var batch = context.CreateBatchBuilder();
            if (insert)
            {
                batch.OutputIntoTableVariable(context.CreateInsertBuilder<FlaggedRow>()
                    .Value(row => row.Id, id).Value(row => row.Score, 0).Value(row => row.Active, active)
                    .Returning(row => new { row.Id, row.Active }), CaptureName, definition);
            }
            else
            {
                batch.OutputIntoTableVariable(context.CreateUpdateBuilder<FlaggedRow>()
                    .Where(row => row.Id == id).Set(row => row.Active, active)
                    .Returning(row => new { row.Id, row.Active }), CaptureName, definition);
            }

            return batch.Query(batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") == id)
                .Select(row => new CapturedFlag(row.GetInt32("id"), row.GetBoolean("active")))).ToList();
        }

        var firstId = insert ? 3 : 1;
        var secondId = firstId + 1;
        Run(firstId, false).Should().Equal(new CapturedFlag(firstId, false));
        var scoped = context.BatchScopedReadTemplateHits;
        Run(secondId, true).Should().Equal(new CapturedFlag(secondId, true));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + expectedHits);
        context.BatchExecutableCacheHits.Should().Be(expectedHits);
        context.BatchReadTemplateHits.Should().Be(0);
        context.From<FlaggedRow>().Where(row => row.Id >= firstId).OrderBy(row => row.Id)
            .Select(row => row.Active).ToList().Should().Equal(false, true);
    }

    [Fact]
    public void NegatedBitColumnUsesTheExistingPredicateRenderingOnReuse()
    {
        using var context = OpenFlaggedDatabase();
        List<int> Run(int minimumId) => context.CreateBatchBuilder()
            .Query(context.From<FlaggedRow>().Where(row => !row.Active && row.Id >= minimumId).Select(row => row.Id)).ToList();

        Run(1).Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        Run(3).Should().BeEmpty();
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData("id int, delta SMALLINT, priority tinyint", 1)]
    [InlineData("id int, delta smallint, priority tinyint NOT NULL", 0)]
    public void NarrowIntegerCapturesRebindAndReturnValuesAtTheTypeLimits(string definition, int expectedHits)
    {
        using var context = OpenDatabase("""
            CREATE TABLE #nextorm_batch_cache_419_narrow (
                id int PRIMARY KEY, delta smallint NOT NULL, priority tinyint NOT NULL);
            """);

        List<CapturedNarrowRow> Run(int firstId, short delta, byte priority)
        {
            var batch = context.CreateBatchBuilder().OutputIntoTableVariable(context.CreateInsertBuilder<NarrowRow>()
                .Values(row => row.Id, new[] { firstId, firstId + 1 })
                .Values(row => row.Delta, new short[] { 0, delta })
                .Values(row => row.Priority, new byte[] { 10, priority })
                .Returning(row => new { row.Id, row.Delta, row.Priority }), CaptureName, definition);
            var minimum = firstId + 1;
            return batch.Query(batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") >= minimum)
                .Select(row => new CapturedNarrowRow(row.GetInt32("id"), row.GetInt16("delta"), row.GetByte("priority")))).ToList();
        }

        var low = new CapturedNarrowRow(2, short.MinValue, byte.MaxValue);
        var high = new CapturedNarrowRow(4, short.MaxValue, byte.MinValue);
        Run(1, low.Delta, low.Priority).Should().Equal(low);
        var scoped = context.BatchScopedReadTemplateHits;
        Run(3, high.Delta, high.Priority).Should().Equal(high);
        context.BatchScopedReadTemplateHits.Should().Be(scoped + expectedHits);
        context.BatchExecutableCacheHits.Should().Be(expectedHits);
        context.BatchReadTemplateHits.Should().Be(0);

        context.From<NarrowRow>().OrderBy(row => row.Id)
            .Select(row => new CapturedNarrowRow(row.Id, row.Delta, row.Priority)).ToList()
            .Should().Equal(new CapturedNarrowRow(1, 0, 10), low, new CapturedNarrowRow(3, 0, 10), high);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegatedBitComparisonReusesBothCachesWithTheCurrentBinding(bool grouped)
    {
        using var context = OpenFlaggedDatabase();
        List<int> Run(bool active, int maximumId)
        {
            Expression<Func<FlaggedRow, bool>> predicate = grouped
                ? row => !(row.Active == active || row.Id > maximumId)
                : row => !(row.Active == active);
            return context.CreateBatchBuilder().Query(context.From<FlaggedRow>().Where(predicate).Select(row => row.Id)).ToList();
        }

        Run(true, 2).Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        Run(false, 1).Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void DecimalUpdateCaptureReusesTheScopedReadWithCurrentBindings()
    {
        using var context = OpenDatabase("""
            CREATE TABLE #nextorm_batch_cache_419 (id int PRIMARY KEY, score int NOT NULL, amount decimal(12,2) NOT NULL);
            INSERT INTO #nextorm_batch_cache_419 VALUES (1, 10, 12.50), (2, 20, 28.25);
            """);

        List<CapturedRow> Run(decimal amount, decimal newAmount, int score, int id)
        {
            var batch = context.CreateBatchBuilder().OutputIntoTableVariable(
                context.CreateUpdateBuilder<PricedRow>().Where(row => row.Amount == amount)
                    .Set(row => row.Amount, newAmount).Set(row => row.Score, score).Returning(row => new { row.Id, row.Score }),
                CaptureName, PlainDefinition);
            return batch.Query(ReadCapture(batch, id)).ToList();
        }

        Run(12.500m, 13.750m, 11, 1).Should().Equal(new CapturedRow(1, 11));
        var scoped = context.BatchScopedReadTemplateHits;
        Run(28.25m, 29.5m, 22, 2).Should().Equal(new CapturedRow(2, 22));
        context.BatchScopedReadTemplateHits.Should().Be(scoped + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<PricedRow>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(11, 22);
        context.From<PricedRow>().OrderBy(row => row.Id).Select(row => row.Amount).ToList().Should().Equal(13.75m, 29.5m);
    }

    [Theory]
    [InlineData("amount DECIMAL (12, 2), id int", "amount DECIMAL (12, 3), id int", 1)]
    [InlineData("amount decimal(12,2) NOT NULL, id int", "amount decimal(12,3) NOT NULL, id int", 0)]
    public void DecimalCaptureKeysOnScaleAndReadsCurrentRoundedValues(string definition, string changedDefinition, int expectedHits)
    {
        using var context = OpenDatabase("""
            CREATE TABLE #nextorm_batch_cache_419 (id int PRIMARY KEY, score int NOT NULL, amount decimal(12,3) NOT NULL);
            """);

        BatchResult Run(int id, decimal amount, string declaration)
        {
            var batch = context.CreateBatchBuilder().OutputIntoTableVariable(context.CreateInsertBuilder<PricedRow>()
                .Value(row => row.Id, id).Value(row => row.Score, 0).Value(row => row.Amount, amount)
                .Returning(row => new { row.Amount, row.Id }), CaptureName, declaration);

            return batch.AddQuery(batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") == id)
                    .Select(row => new CapturedAmount(row.GetInt32("id"), row.GetDecimal("amount"))))
                .AddQuery(batch.FromOutputTable(CaptureName).Where(row => row.GetInt32("id") == id)
                    .Select(row => row.GetDecimal("amount")))
                .Execute();
        }

        var cold = Run(1, 12.345m, definition);
        cold.Read<CapturedAmount>().Should().Equal(new CapturedAmount(1, 12.35m));
        cold.Read<decimal>().Should().Equal(12.35m);
        context.BatchScopedReadTemplateHits.Should().Be(0);

        var warm = Run(2, -28.127m, definition);
        warm.Read<CapturedAmount>().Should().Equal(new CapturedAmount(2, -28.13m));
        warm.Read<decimal>().Should().Equal(-28.13m);
        context.BatchScopedReadTemplateHits.Should().Be(2 * expectedHits);
        context.BatchExecutableCacheHits.Should().Be(expectedHits);

        var changedScale = Run(3, 8.125m, changedDefinition);
        changedScale.Read<CapturedAmount>().Should().Equal(new CapturedAmount(3, 8.125m));
        changedScale.Read<decimal>().Should().Equal(8.125m);
        context.BatchScopedReadTemplateHits.Should().Be(2 * expectedHits);
        context.BatchExecutableCacheHits.Should().Be(expectedHits);
        context.BatchReadTemplateHits.Should().Be(0);
        context.From<PricedRow>().OrderBy(row => row.Id).Select(row => row.Amount).ToList()
            .Should().Equal(12.345m, -28.127m, 8.125m);
    }

    [Fact]
    public void ComputedUpdateCaptureBypassesScopedTemplatesAndStillExecutesOnL2Reuse()
    {
        using var context = OpenDatabase();
        using var seed = context.CreateCommand("INSERT INTO #nextorm_batch_cache_419 VALUES (1, 10), (2, 20)");
        seed.ExecuteNonQuery();

        List<CapturedRow> Run(int id, int increment)
        {
            var batch = context.CreateBatchBuilder().OutputIntoTableVariable(
                context.CreateUpdateBuilder<Row>().Where(row => row.Id == id)
                    .Set(row => row.Score, row => row.Score + increment).Returning(row => new { row.Id, row.Score }),
                CaptureName, PlainDefinition);
            return batch.Query(ReadCapture(batch, id)).ToList();
        }

        Run(1, 100).Should().Equal(new CapturedRow(1, 110));
        Run(2, 200).Should().Equal(new CapturedRow(2, 220));
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(110, 220);
    }

    private static DataContext OpenDatabase()
        => OpenDatabase("CREATE TABLE #nextorm_batch_cache_419 (id int PRIMARY KEY, score int NOT NULL)");

    private static DataContext OpenFlaggedDatabase() => OpenDatabase("""
        CREATE TABLE #nextorm_batch_cache_419 (id int PRIMARY KEY, score int NOT NULL, active bit NOT NULL);
        INSERT INTO #nextorm_batch_cache_419 (id, score, active) VALUES (1, 10, 1), (2, 20, 0);
        """);

    private static DataContext OpenWideDatabase()
        => OpenDatabase("CREATE TABLE #nextorm_batch_cache_419_wide (id int PRIMARY KEY, total bigint NOT NULL)");

    private static DataContext OpenDatabase(string sql)
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is unavailable.");
        var context = new SqlServerDataContext(SqlServerContainer.ConnectionString, new DataContextBuilder());
        try
        {
            context.EnsureConnectionOpen();
            using var setup = context.CreateCommand(sql);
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

    private static BatchBuilder CaptureRows(DataContext context, int firstId, int rowCount, int firstScore)
        => context.CreateBatchBuilder().OutputIntoTableVariable(context.CreateInsertBuilder<Row>()
            .Values(row => row.Id, Enumerable.Range(firstId, rowCount)).Values(row => row.Score, Enumerable.Range(firstScore, rowCount))
            .Returning(row => new { row.Id, row.Score }), CaptureName, PlainDefinition);

    private static QueryCommand<CapturedRow> ReadCapture(BatchBuilder batch, int id, string name = CaptureName)
        => batch.FromOutputTable(name).Where(row => row.GetInt32("id") == id)
            .Select(row => new CapturedRow(row.GetInt32("id"), row.GetInt32("score")));

    private static List<CapturedWideRow> RunWideCapture(DataContext context, int firstId, long firstTotal, string definition)
    {
        var batch = context.CreateBatchBuilder().OutputIntoTableVariable(context.CreateInsertBuilder<WideRow>()
            .Values(row => row.Id, new[] { firstId, firstId + 1 })
            .Values(row => row.Total, new[] { firstTotal, firstTotal + 1 })
            .Returning(row => new { row.Id, row.Total }), CaptureName, definition);
        var minimum = firstTotal + 1;
        return batch.Query(batch.FromOutputTable(CaptureName).Where(row => row.GetInt64("total") >= minimum)
            .Select(row => new CapturedWideRow(row.GetInt32("id"), row.GetInt64("total")))).ToList();
    }

    private sealed record CapturedRow(int Id, int Score);
    private sealed record CapturedWideRow(int Id, long Total);
    private sealed record CapturedFlag(int Id, bool Active);
    private sealed record CapturedNarrowRow(int Id, short Delta, byte Priority);
    private sealed record CapturedAmount(int Id, decimal Amount);

    [Table("#nextorm_batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }
    }

    [Table("#nextorm_batch_cache_419")]
    private sealed class FlaggedRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("active")]
        public bool Active { get; set; }
    }

    [Table("#nextorm_batch_cache_419")]
    private sealed class PricedRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("amount")]
        public decimal Amount { get; set; }
    }

    [Table("#nextorm_batch_cache_419_wide")]
    private sealed class WideRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("total")]
        public long Total { get; set; }
    }

    [Table("#nextorm_batch_cache_419_narrow")]
    private sealed class NarrowRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("delta")]
        public short Delta { get; set; }

        [Column("priority")]
        public byte Priority { get; set; }
    }
}
