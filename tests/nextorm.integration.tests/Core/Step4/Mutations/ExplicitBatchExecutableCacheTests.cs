using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class SqliteExplicitBatchExecutableCacheTests
{
    [Fact]
    public async Task PreparedJoinedBatchSharesOneParameterAndKeepsItsOriginalQueries()
    {
        using var context = OpenDatabase();
        var query = context.From<Row>()
            .Where(row => row.Id == SqlFunctions.Parameter<int>(0)).Select(row => row.Id);
        var builder = context.CreateBatchBuilder().AddQuery(query).AddQuery(query);
        var prepared = builder.Prepare();
        builder.AddQuery(query);

        var connection = (SqliteConnection)context.GetConnection();
        const int category = SQLitePCL.raw.SQLITE_LIMIT_VARIABLE_NUMBER;
        SQLitePCL.raw.sqlite3_limit(connection.Handle!, category, 1);
        var first = prepared.Execute(1);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(1);
        var second = await prepared.ExecuteAsync([2], TestContext.Current.CancellationToken);
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(0);
    }

    [Fact]
    public void PreparedSingleResultDoesNotExecuteUntilCalledAndUsesTheCurrentTransaction()
    {
        using var context = OpenDatabase();
        var id = 3;
        var prepared = context.CreateBatchBuilder()
            .Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, id))
            .Query(context.From<Row>().Where(row => row.Id == id).Select(row => row.Id))
            .Prepare();
        id = 4;
        Read(context, 3).ToList().Should().BeEmpty();

        using (var transaction = ((ITransactionManager)context).BeginTransaction())
        {
            prepared.ToList().Should().Equal(3);
            transaction.Rollback();
        }

        Read(context, 3).ToList().Should().BeEmpty();
        prepared.ToList().Should().Equal(3);
        Read(context, 4).ToList().Should().BeEmpty();
    }

    [Fact]
    public async Task CompatibleBatchRebindsThroughSyncAndAsyncTerminals()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeFalse();

        Batch(context, 1).ToList().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(0);

        var rows = await Batch(context, 2).ToListAsync(TestContext.Current.CancellationToken);
        rows.Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void CachedJoinedCommandChecksTheCurrentConnectionParameterLimit()
    {
        using var context = OpenDatabase();
        var connection = (SqliteConnection)context.GetConnection();
        Batch(context, 1).ToList().Should().Equal(1);

        const int category = SQLitePCL.raw.SQLITE_LIMIT_VARIABLE_NUMBER;
        var previousLimit = SQLitePCL.raw.sqlite3_limit(connection.Handle!, category, 0);
        FluentActions.Invoking(() => Batch(context, 2).ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("*1 parameters*SqliteDialect limit of 0*");
        context.BatchExecutableCacheHits.Should().Be(0);

        SQLitePCL.raw.sqlite3_limit(connection.Handle!, category, previousLimit);
        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task OrderedShapeKeepsTwoResultSetsAndTheirCurrentBindings()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;

        BatchResult first = await context.CreateBatchBuilder()
            .AddQuery(Read(context, 1)).AddQuery(Read(context, 2)).ExecuteAsync(token);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);

        var second = context.CreateBatchBuilder()
            .AddQuery(Read(context, 2)).AddQuery(Read(context, 1)).Execute();
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var different = context.CreateBatchBuilder().AddQuery(Read(context, 1))
            .AddQuery(context.From<Row>().Where(row => row.Id == 2).Select(row => row.Id + 10)).Execute();
        different.Read<int>().Should().Equal(1);
        different.Read<int>().Should().Equal(12);
        context.BatchExecutableCacheHits.Should().Be(1, "different complete SQL must not check out the old executable");
    }

    [Fact]
    public void ARepeatRunsTheWriteAndUsesOnlyTheCurrentTransaction()
    {
        using var context = OpenDatabase();
        InsertAndRead(context, 3).Should().Equal(3);
        var inserts = context.BatchInsertTemplateHits;
        using (var transaction = ((ITransactionManager)context).BeginTransaction())
        {
            InsertAndRead(context, 4).Should().Equal(4);
            context.BatchExecutableCacheHits.Should().Be(1);
            transaction.Rollback();
        }

        InsertAndRead(context, 5).Should().Equal(5);
        context.BatchInsertTemplateHits.Should().Be(inserts + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 3, 5);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(13)]
    public void JoinedCommandReuseHonorsTheCurrentConnectionTimeoutOrContextOverride(int? contextTimeout)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Pooling=False") { DefaultTimeout = 5 };
        var options = new DataContextBuilder();
        if (contextTimeout is int timeout)
        {
            options.UseCommandTimeout(timeout);
        }
        using var context = new TrackingSqliteContext(connection, options);
        Seed(context);

        Batch(context, 1).ToList().Should().Equal(1);
        var command = context.LastCommand;
        command.Should().NotBeNull();
        context.LastTimeout.Should().Be(contextTimeout ?? 5);

        connection.DefaultTimeout = 9;
        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.LastCommand.Should().BeSameAs(command);
        context.LastTimeout.Should().Be(contextTimeout ?? 9);
    }

    [Fact]
    public void FailedCheckoutDiscardsTheExecutable()
    {
        using var context = OpenDatabase();
        InsertAndRead(context, 3).Should().Equal(3);

        FluentActions.Invoking(() => InsertAndRead(context, 3)).Should().Throw<SqliteException>()
            .Which.SqliteErrorCode.Should().Be(19);
        context.BatchExecutableCacheHits.Should().Be(1);

        InsertAndRead(context, 4).Should().Equal(4);
        context.BatchExecutableCacheHits.Should().Be(1, "the failed executable must not return to the cache");
        InsertAndRead(context, 5).Should().Equal(5);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void MovedInsertRebindsEveryValueWithoutReusingAnIncompatibleBatch()
    {
        using var context = OpenDatabase();
        InsertBuilder<Row> Insert(int id, int score) => context.CreateInsertBuilder<Row>()
            .Value(row => row.Id, id).Value(row => row.Score, score);

        context.CreateBatchBuilder().Insert(Insert(3, 30)).Query(ReadScore(context, 3))
            .ToList().Should().Equal(30);
        var inserts = context.BatchInsertTemplateHits;

        var moved = context.CreateBatchBuilder().Insert(Insert(4, 40)).Insert(Insert(5, 50))
            .AddQuery(ReadScore(context, 4)).AddQuery(ReadScore(context, 5)).Execute();
        moved.Read<int>().Should().Equal(40);
        moved.Read<int>().Should().Equal(50);
        context.BatchInsertTemplateHits.Should().Be(inserts + 2);
        context.BatchExecutableCacheHits.Should().Be(0);

        var reordered = context.CreateInsertBuilder<Row>()
            .Value(row => row.Score, 60).Value(row => row.Id, 6);
        context.CreateBatchBuilder().Insert(reordered).Query(ReadScore(context, 6))
            .ToList().Should().Equal(60);
        context.BatchInsertTemplateHits.Should().Be(inserts + 2, "column order is part of the insert shape");
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    [Fact]
    public void MultiRowInsertRebindsInRowOrderAndMissesWhenTheRowCountChanges()
    {
        using var context = OpenDatabase();
        InsertBuilder<Row> Insert(params (int Id, int Score)[] rows) => context.CreateInsertBuilder<Row>()
            .Values(rows, item => new Row { Id = item.Id, Score = item.Score });
        BatchResult Run(InsertBuilder<Row> insert, int first, int second) => context.CreateBatchBuilder()
            .Insert(insert).AddQuery(ReadScore(context, first)).AddQuery(ReadScore(context, second)).Execute();

        var cold = Run(Insert((3, 70), (4, 20)), 3, 4);
        cold.Read<int>().Should().Equal(70);
        cold.Read<int>().Should().Equal(20);
        var inserts = context.BatchInsertTemplateHits;

        var warm = Run(Insert((5, 40), (6, 80)), 5, 6);
        warm.Read<int>().Should().Equal(40);
        warm.Read<int>().Should().Equal(80);
        context.BatchInsertTemplateHits.Should().Be(inserts + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var moved = context.CreateBatchBuilder().Insert(Insert((7, 60), (8, 10))).Insert(Insert((9, 50), (10, 90)))
            .AddQuery(ReadScore(context, 8)).AddQuery(ReadScore(context, 10)).Execute();
        moved.Read<int>().Should().Equal(10);
        moved.Read<int>().Should().Equal(90);
        context.BatchInsertTemplateHits.Should().Be(inserts + 3);
        context.BatchExecutableCacheHits.Should().Be(1);

        var widened = Run(Insert((11, 120), (12, 110), (13, 130)), 11, 13);
        widened.Read<int>().Should().Equal(120);
        widened.Read<int>().Should().Equal(130);
        context.BatchInsertTemplateHits.Should().Be(inserts + 3);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList()
            .Should().Equal(0, 0, 70, 20, 40, 80, 60, 10, 50, 90, 120, 110, 130);
    }

    [Fact]
    public void EqualityDeleteRebindsTheCurrentKeyAfterItMoves()
    {
        using var context = OpenDatabase();
        DeleteBuilder<Row> Delete(int id) => context.CreateDeleteBuilder<Row>().Where(row => row.Id == id);
        List<int> Run(int id) => context.CreateBatchBuilder().Delete(Delete(id)).Query(Read(context, id)).ToList();
        InsertAndRead(context, 3).Should().Equal(3);

        Run(1).Should().BeEmpty();
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(2, 3);
        var templates = context.BatchDeleteTemplateHits;
        Run(2).Should().BeEmpty();
        context.BatchDeleteTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var moved = context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, 4))
            .Delete(Delete(3)).AddQuery(Read(context, 3)).AddQuery(Read(context, 4)).Execute();
        moved.Read<int>().Should().BeEmpty();
        moved.Read<int>().Should().Equal(4);
        context.BatchDeleteTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().Select(row => row.Id).ToList().Should().Equal(4);
    }

    [Fact]
    public void CompoundDeleteRebindsEveryOccurrenceAndMissesWhenAnOperatorChanges()
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("INSERT INTO batch_cache_419 (id) VALUES (3), (4), (5), (6), (7)");
        setup.ExecuteNonQuery();

        List<int> Run(int edge, int other, bool exclusive = false)
        {
            Expression<Func<Row, bool>> predicate = exclusive
                ? row => (row.Id >= edge && row.Id < edge) || row.Id == other
                : row => (row.Id >= edge && row.Id <= edge) || row.Id == other;
            return context.CreateBatchBuilder().Delete(context.CreateDeleteBuilder<Row>().Where(predicate))
                .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id)).ToList();
        }

        Run(1, 4).Should().Equal(2, 3, 5, 6, 7);
        var templates = context.BatchDeleteTemplateHits;
        Run(3, 5).Should().Equal(2, 6, 7);
        context.BatchDeleteTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(2, 6, exclusive: true).Should().Equal(2, 7);
        context.BatchDeleteTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(2, 7);
    }

    [Fact]
    public void FilteredDeleteBypassesL1AndPreservesTheFilter()
    {
        using var context = OpenDatabase();
        List<int> Run(int id) => context.CreateBatchBuilder()
            .Delete(context.CreateDeleteBuilder<FilteredRow>().Where(row => row.Id == id))
            .Query(Read(context, id)).ToList();

        Run(1).Should().BeEmpty();
        Run(2).Should().Equal(2);
        context.BatchDeleteTemplateHits.Should().Be(0);
        context.From<Row>().Select(row => row.Id).ToList().Should().Equal(2);
    }

    [Fact]
    public void EqualityUpdateRebindsSetAndWhereAfterItMoves()
    {
        using var context = OpenDatabase();
        UpdateBuilder<Row> Update(int id, int score, int revision, bool reverse = false)
        {
            var update = context.CreateUpdateBuilder<Row>().Where(row => row.Id == id);
            return reverse
                ? update.Set(row => row.Revision, revision).Set(row => row.Score, score)
                : update.Set(row => row.Score, score).Set(row => row.Revision, revision);
        }
        List<int> Run(int id, int score, int revision, bool reverse = false) => context.CreateBatchBuilder()
            .Update(Update(id, score, revision, reverse)).Query(ReadScore(context, id)).ToList();

        Run(1, 10, 100).Should().Equal(10);
        var templates = context.BatchUpdateTemplateHits;
        Run(2, 20, 200).Should().Equal(20);
        context.BatchUpdateTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, 3))
            .Update(Update(3, 30, 300)).Query(ReadScore(context, 3)).ToList().Should().Equal(30);
        context.BatchUpdateTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(2, 25, 250, reverse: true).Should().Equal(25);
        context.BatchUpdateTemplateHits.Should().Be(templates + 2, "the SET column order is part of the shape");
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(10, 25, 30);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Revision).ToList().Should().Equal(100, 250, 300);
    }

    [Fact]
    public void CompoundUpdateRebindsTheRangeAndAssignmentAfterItMoves()
    {
        using var context = OpenDatabase();
        UpdateBuilder<Row> Update(int lower, int upper, int score) => context.CreateUpdateBuilder<Row>()
            .Where(row => row.Id > lower && row.Id <= upper).Set(row => row.Score, score);
        List<int> Run(int lower, int upper, int score) => context.CreateBatchBuilder()
            .Update(Update(lower, upper, score))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score)).ToList();

        Run(0, 1, 10).Should().Equal(10, 0);
        var templates = context.BatchUpdateTemplateHits;
        Run(1, 2, 20).Should().Equal(10, 20);
        context.BatchUpdateTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, 3))
            .Update(Update(2, 3, 30)).Query(ReadScore(context, 3)).ToList().Should().Equal(30);
        context.BatchUpdateTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(10, 20, 30);
    }

    [Fact]
    public void CapturesOnTheLeftReuseMutationTemplatesAfterMovingButOperandOrderStillChangesTheShape()
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("INSERT INTO batch_cache_419 (id) VALUES (3), (4), (5), (6), (7), (8)");
        setup.ExecuteNonQuery();

        UpdateBuilder<Row> Update(int edge, int score, bool swapOperands = false)
        {
            Expression<Func<Row, bool>> predicate = swapOperands
                ? row => row.Id >= edge && edge >= row.Id
                : row => edge <= row.Id && edge >= row.Id;
            return context.CreateUpdateBuilder<Row>().Where(predicate).Set(row => row.Score, score);
        }

        DeleteBuilder<Row> Delete(int id) => context.CreateDeleteBuilder<Row>().Where(row => id == row.Id);
        QueryCommand<int> Scores() => context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score);
        List<int> Run(int edge, int score, int deleteId, bool swapOperands = false) => context.CreateBatchBuilder()
            .Update(Update(edge, score, swapOperands)).Delete(Delete(deleteId)).Query(Scores()).ToList();

        Run(1, 10, 3).Should().Equal(10, 0, 0, 0, 0, 0, 0);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        Run(2, 20, 4).Should().Equal(10, 20, 0, 0, 0, 0);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, 9))
            .Update(Update(5, 50)).Delete(Delete(6)).Query(Scores()).ToList().Should().Equal(10, 20, 50, 0, 0, 0);
        context.BatchUpdateTemplateHits.Should().Be(updates + 2);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(7, 70, 8, swapOperands: true).Should().Equal(10, 20, 50, 70, 0);
        context.BatchUpdateTemplateHits.Should().Be(updates + 2);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 3);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 5, 7, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegatedMutationComparisonsRebindEveryOccurrenceOnReuse(bool grouped)
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("INSERT INTO batch_cache_419 (id) VALUES (3), (4)");
        setup.ExecuteNonQuery();

        List<int> Run(int updateId, int score, int deleteId)
        {
            Expression<Func<Row, bool>> matchUpdate = grouped
                ? row => !(row.Id < updateId || row.Id > updateId)
                : row => !(row.Id < updateId) && row.Id <= updateId;
            Expression<Func<Row, bool>> matchDelete = grouped
                ? row => !(deleteId > row.Id || deleteId < row.Id) && row.Id <= deleteId
                : row => !(deleteId > row.Id) && row.Id <= deleteId;
            return context.CreateBatchBuilder()
                .Update(context.CreateUpdateBuilder<Row>().Where(matchUpdate).Set(row => row.Score, score))
                .Delete(context.CreateDeleteBuilder<Row>().Where(matchDelete))
                .Query(ReadScore(context, updateId)).ToList();
        }

        Run(2, 20, 1).Should().Equal(20);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        Run(4, 40, 3).Should().Equal(40);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(2, 4);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score).ToList().Should().Equal(20, 40);
    }

    [Fact]
    public void BooleanMutationPredicatesRebindTrueAndFalseOnExecutableReuse()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(bool updateActive, int score, bool keepActive) => context.CreateBatchBuilder()
            .Update(BatchCacheFlags.Update(context, updateActive, score))
            .Delete(BatchCacheFlags.Delete(context, keepActive))
            .Query(BatchCacheFlags.Scores(context)).ToList();

        Run(true, 11, false).Should().Equal(11, 0, 0);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        Run(false, 22, true).Should().Equal(11, 22);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<BatchCacheFlags.Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public void LiteralNullMutationPredicatesReuseTemplatesAndAffectCurrentRows()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(int id, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<BatchCacheFlags.Row>()
                .Where(row => row.OptionalActive != null && row.Id == id).Set(row => row.Score, score))
            .Delete(context.CreateDeleteBuilder<BatchCacheFlags.Row>().Where(row => row.OptionalActive == null))
            .Query(BatchCacheFlags.Scores(context)).ToList();

        Run(2, 20).Should().Equal(20, 0, 0);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        using var makeAnotherRowNull = context.CreateCommand("UPDATE batch_cache_419_flags SET optional_active = NULL WHERE id = 4");
        makeAnotherRowNull.ExecuteNonQuery();

        Run(3, 30).Should().Equal(20, 30);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<BatchCacheFlags.Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(2, 3);
    }

    [Fact]
    public void DirectBooleanMutationPredicatesReuseTemplatesAndAffectCurrentRows()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(int id, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<BatchCacheFlags.Row>()
                .Where(row => row.Active && row.Id == id).Set(row => row.Score, score))
            .Delete(context.CreateDeleteBuilder<BatchCacheFlags.Row>().Where(row => !row.Active))
            .Query(BatchCacheFlags.Scores(context)).ToList();

        Run(1, 11).Should().Equal(11, 0);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        using var insert = context.CreateCommand("INSERT INTO batch_cache_419_flags VALUES (5, 0, FALSE, NULL)");
        insert.ExecuteNonQuery();

        Run(3, 33).Should().Equal(11, 33);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<BatchCacheFlags.Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 3);
    }

    [Fact]
    public void ColumnComparisonMutationPredicatesReuseTemplatesAndReadCurrentValues()
    {
        using var context = OpenDatabase();
        using (var setup = context.CreateCommand("""
            UPDATE batch_cache_419 SET revision = id * 10;
            INSERT INTO batch_cache_419 (id, score, revision) VALUES (3, 70, 30), (4, 40, 40);
            """))
        {
            setup.ExecuteNonQuery();
        }
        var scores = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score);
        List<int> Run(int id, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>()
                .Where(row => row.Score < row.Revision && row.Id == id).Set(row => row.Score, score))
            .Delete(context.CreateDeleteBuilder<Row>().Where(row => row.Score > row.Revision))
            .Query(scores).ToList();

        Run(1, 8).Should().Equal(8, 0, 40);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        using var update = context.CreateCommand("UPDATE batch_cache_419 SET score = 41 WHERE id = 4");
        update.ExecuteNonQuery();

        Run(2, 18).Should().Equal(8, 18);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public void DecimalColumnMutationPredicatesReuseTemplatesAndReadCurrentValues()
    {
        using var context = OpenDatabase();
        SeedDecimalLimits(context);

        List<decimal> Run(int id, decimal amount) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<DecimalLimitRow>()
                .Where(row => row.Amount < row.Ceiling && row.Id == id).Set(row => row.Amount, amount))
            .Delete(context.CreateDeleteBuilder<DecimalLimitRow>().Where(row => row.Ceiling < row.Amount))
            .Query(context.From<DecimalLimitRow>().OrderBy(row => row.Id).Select(row => row.Amount)).ToList();

        Run(1, 3.25m).Should().Equal(3.25m, 2.50m, 40m);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        using var lowerCeiling = context.CreateCommand("UPDATE batch_cache_419_decimal_limits SET ceiling = 39.99 WHERE id = 4");
        lowerCeiling.ExecuteNonQuery();

        Run(2, 12.50m).Should().Equal(3.25m, 12.50m);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<DecimalLimitRow>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public void DecimalColumnReadPredicatesReuseTemplatesAndKeepNegationDistinct()
    {
        using var context = OpenDatabase();
        SeedDecimalLimits(context);

        QueryCommand<int> ReadIds(int minimum, bool negated = false)
        {
            var rows = context.From<DecimalLimitRow>();
            return (negated
                ? rows.Where(row => !(row.Amount < row.Ceiling) && row.Id >= minimum)
                : rows.Where(row => row.Amount < row.Ceiling && row.Id >= minimum))
                .Select(row => row.Id);
        }

        List<int> Run(int minimum, bool negated = false) =>
            context.CreateBatchBuilder().Query(ReadIds(minimum, negated)).ToList();

        Run(2).Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        using var raiseCeiling = context.CreateCommand("UPDATE batch_cache_419_decimal_limits SET ceiling = 41 WHERE id = 4");
        raiseCeiling.ExecuteNonQuery();
        Run(4).Should().Equal(4);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(3, negated: true).Should().Equal(3);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        Run(4, negated: true).Should().BeEmpty();
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);

        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadIds(4)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<int>().Should().Equal(4);
        context.BatchReadTemplateHits.Should().Be(templates + 3);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    private static void SeedDecimalLimits(DataContext context)
    {
        using var setup = context.CreateCommand("""
            CREATE TABLE batch_cache_419_decimal_limits (
                id INTEGER PRIMARY KEY, amount DECIMAL(12,2) NOT NULL, ceiling DECIMAL(12,2) NOT NULL
            );
            INSERT INTO batch_cache_419_decimal_limits VALUES
                (1, 1.50, 10.00), (2, 2.50, 20.00), (3, 30.25, 30.00), (4, 40.00, 40.00);
            """);
        setup.ExecuteNonQuery();
    }

    [Fact]
    public void NullableBooleanMutationPredicatesKeepTheExistingNullSemanticsWithoutL1()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(bool? active, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<BatchCacheFlags.Row>()
                .Where(row => row.OptionalActive == active).Set(row => row.Score, score))
            .Query(BatchCacheFlags.Scores(context)).ToList();

        Run(true, 10).Should().Equal(0, 0, 10, 10);
        Run(false, 20).Should().Equal(0, 20, 10, 10);
        Run(null, 30).Should().Equal(30, 20, 10, 10);
        context.BatchUpdateTemplateHits.Should().Be(0);
    }

    [Fact]
    public void BooleanReadPredicateRebindsInASingleStatementAndAfterMoving()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(bool active) => context.CreateBatchBuilder().Query(BatchCacheFlags.ReadId(context, active)).ToList();

        Run(true).Should().Equal(1);
        var templates = context.BatchReadTemplateHits;
        Run(false).Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var changeFlags = context.CreateCommand("UPDATE batch_cache_419_flags SET active = NOT active WHERE id <= 2");
        changeFlags.ExecuteNonQuery();
        var moved = context.CreateBatchBuilder().AddQuery(BatchCacheFlags.Scores(context))
            .AddQuery(BatchCacheFlags.ReadId(context, false)).Execute();
        moved.Read<int>().Should().Equal(0, 0, 0, 0);
        moved.Read<int>().Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void NegatedBooleanColumnReusesTheTemplateWithCurrentRowsAndBindings()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> Run(int minimumId) => context.CreateBatchBuilder()
            .Query(BatchCacheFlags.ReadInactiveId(context, minimumId)).ToList();

        Run(1).Should().BeEquivalentTo(new[] { 2, 4 });
        var templates = context.BatchReadTemplateHits;
        Run(3).Should().Equal(4);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("UPDATE batch_cache_419_flags SET active = FALSE WHERE id = 3");
        update.ExecuteNonQuery();
        var moved = context.CreateBatchBuilder().AddQuery(BatchCacheFlags.Scores(context))
            .AddQuery(BatchCacheFlags.ReadInactiveId(context, 3)).Execute();
        moved.Read<int>().Should().Equal(0, 0, 0, 0);
        moved.Read<int>().Should().BeEquivalentTo(new[] { 3, 4 });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegatedComparisonRebindsEveryOccurrenceAfterTheStepMoves(bool grouped)
    {
        using var context = OpenDatabase();
        QueryCommand<int> ReadBelow(int limit)
        {
            var lower = limit - 2;
            Expression<Func<Row, bool>> predicate = grouped
                ? row => row.Id <= limit && !(row.Id == limit || row.Id < lower)
                : row => row.Id <= limit && !(row.Id == limit);
            return context.From<Row>().Where(predicate).Select(row => row.Id);
        }
        List<int> Run(int limit) => context.CreateBatchBuilder().Query(ReadBelow(limit)).ToList();

        Run(1).Should().BeEmpty();
        var templates = context.BatchReadTemplateHits;
        Run(2).Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var moved = context.CreateBatchBuilder()
            .AddQuery(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id))
            .AddQuery(ReadBelow(3)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<int>().Should().BeEquivalentTo(new[] { 1, 2 });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegatedComputedComparisonKeepsTheExistingPath(bool grouped)
    {
        using var context = OpenDatabase();
        List<int> Run(int limit)
        {
            Expression<Func<Row, bool>> predicate = grouped
                ? row => row.Id <= limit && !(row.Id * 2 == limit || row.Id > limit)
                : row => row.Id <= limit && !(row.Id * 2 == limit);
            return context.CreateBatchBuilder().Query(context.From<Row>().Where(predicate).Select(row => row.Id)).ToList();
        }

        Run(2).Should().Equal(2);
        Run(4).Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void LiteralNullPredicatesReuseTheirOwnTemplatesAndReadCurrentRows()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);

        QueryCommand<int> ReadIds(int minimum, bool hasValue = false)
        {
            var source = context.From<BatchCacheFlags.Row>();
            return (hasValue
                ? source.Where(row => row.OptionalActive != null && row.Id >= minimum)
                : source.Where(row => row.OptionalActive == null && row.Id >= minimum))
                .Select(row => row.Id);
        }

        List<int> Run(int minimum, bool hasValue = false) =>
            context.CreateBatchBuilder().Query(ReadIds(minimum, hasValue)).ToList();

        Run(1).Should().Equal(1);
        var templates = context.BatchReadTemplateHits;
        using var update = context.CreateCommand("UPDATE batch_cache_419_flags SET optional_active = NULL WHERE id = 2");
        update.ExecuteNonQuery();
        Run(2).Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(4, hasValue: true).Should().Equal(4);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        Run(3, hasValue: true).Should().BeEquivalentTo(new[] { 3, 4 });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);

        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadIds(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<int>().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templates + 3);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void NullableAndComputedBooleanPredicatesAndBooleanProjectionsStayOffL1()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        List<int> ReadNullable(bool? active) => context.CreateBatchBuilder()
            .Query(context.From<BatchCacheFlags.Row>().Where(row => row.OptionalActive == active).Select(row => row.Id)).ToList();
        List<int> ReadComputed(bool active) => context.CreateBatchBuilder()
            .Query(context.From<BatchCacheFlags.Row>().Where(row => row.Active == !active).Select(row => row.Id)).ToList();
        List<bool> ReadProjection(bool active) => context.CreateBatchBuilder()
            .Query(context.From<BatchCacheFlags.Row>().Where(row => row.Id == 1).Select(row => row.Active == active)).ToList();

        ReadNullable(true).Should().BeEquivalentTo(new[] { 3, 4 });
        ReadNullable(false).Should().Equal(2);
        ReadNullable(null).Should().Equal(1);
        ReadComputed(true).Should().BeEquivalentTo(new[] { 2, 4 });
        ReadComputed(false).Should().BeEquivalentTo(new[] { 1, 3 });
        ReadProjection(true).Should().Equal(true);
        ReadProjection(false).Should().Equal(false);
        context.BatchReadTemplateHits.Should().Be(0);
    }

    [Fact]
    public void ComputedMutationPredicatesBypassL1AndStillRebindOnL2Reuse()
    {
        using var context = OpenDatabase();
        List<int> Run(int upper, int target, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>().Where(row => row.Id * 2 <= upper)
                .Set(row => row.Score, score))
            .Delete(context.CreateDeleteBuilder<Row>().Where(row => row.Id * 2 == target))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score)).ToList();
        InsertAndRead(context, 3).Should().Equal(3);

        Run(2, 6, 10).Should().Equal(10, 0);
        var executableHits = context.BatchExecutableCacheHits;
        Run(4, 2, 20).Should().Equal(20);
        context.BatchUpdateTemplateHits.Should().Be(0);
        context.BatchDeleteTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(executableHits + 1);
        context.From<Row>().Select(row => row.Id).ToList().Should().Equal(2);
    }

    [Theory]
    [InlineData(16, 1)]
    [InlineData(17, 0)]
    public void CompoundUpdateBoundsPlaceholderOccurrencesEvenWhenTheyShareOneSlot(int comparisons, int expectedHits)
    {
        using var context = OpenDatabase();
        List<int> Run(int id, int score)
        {
            Expression<Func<Row, bool>> term = row => row.Id == id;
            var body = term.Body;
            for (var i = 1; i < comparisons; i++)
            {
                body = Expression.AndAlso(body, term.Body);
            }
            var predicate = Expression.Lambda<Func<Row, bool>>(body, term.Parameters);
            return context.CreateBatchBuilder()
                .Update(context.CreateUpdateBuilder<Row>().Where(predicate).Set(row => row.Score, score))
                .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score)).ToList();
        }

        Run(1, 10).Should().Equal(10, 0);
        var templates = context.BatchUpdateTemplateHits;
        Run(2, 20).Should().Equal(10, 20);
        context.BatchUpdateTemplateHits.Should().Be(templates + expectedHits);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void FilteredUpdateBypassesL1AndPreservesTheFilter()
    {
        using var context = OpenDatabase();
        List<int> Run(int id, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<FilteredRow>().Where(row => row.Id == id).Set(row => row.Score, score))
            .Query(ReadScore(context, id)).ToList();

        Run(1, 10).Should().Equal(10);
        Run(2, 20).Should().Equal(0);
        context.BatchUpdateTemplateHits.Should().Be(0);
    }

    [Fact]
    public void ExpressionUpdateBypassesL1AndUsesTheCurrentRowAndValue()
    {
        using var context = OpenDatabase();
        List<int> Run(int id, int increment) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>().Where(row => row.Id == id).Set(row => row.Score, row => row.Score + increment))
            .Query(ReadScore(context, id)).ToList();

        Run(1, 10).Should().Equal(10);
        Run(1, 20).Should().Equal(30);
        context.BatchUpdateTemplateHits.Should().Be(0);
    }

    [Fact]
    public void OptOutAndConnectionResetDoNotCheckOutAnOldExecutable()
    {
        using var context = OpenDatabase();
        using var other = OpenDatabase();
        Batch(context, 1).ToList().Should().Equal(1);
        Batch(other, 2).ToList().Should().Equal(2);
        other.BatchReadTemplateHits.Should().Be(1);
        other.BatchExecutableCacheHits.Should().Be(0);

        var templateHits = context.BatchReadTemplateHits;
        var optedOut = Read(context, 2);
        optedOut.Cache = false;
        context.CreateBatchBuilder().Query(optedOut).ToList().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templateHits);
        context.BatchExecutableCacheHits.Should().Be(0);

        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templateHits + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.GetConnection().Close();
        Seed(context);

        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1, "closing the connection retires the old executable");
        Batch(context, 1).ToList().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(2);

        context.PurgeQueryCache();
        Batch(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task EarlyStreamDisposalDoesNotRepublishTheLeasedExecutable()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);

        await using (var stream = BatchAtLeast(context, 1).ToAsyncEnumerable(token).GetAsyncEnumerator(token))
        {
            (await stream.MoveNextAsync()).Should().BeTrue();
            stream.Current.Should().Be(1);
            context.BatchExecutableCacheHits.Should().Be(1);
        }

        BatchAtLeast(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1, "an incomplete reader's executable is discarded");
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);
        context.BatchExecutableCacheHits.Should().Be(2, "the next completed execution provides a usable executable");
    }

    [Fact]
    public async Task OverlappingReaderDoesNotShareTheLeasedExecutable()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);

        await using (var stream = BatchAtLeast(context, 1).ToAsyncEnumerable(token).GetAsyncEnumerator(token))
        {
            (await stream.MoveNextAsync()).Should().BeTrue();
            stream.Current.Should().Be(1);
            context.BatchExecutableCacheHits.Should().Be(1);

            BatchAtLeast(context, 2).ToList().Should().Equal(2);
            context.BatchExecutableCacheHits.Should().Be(1, "the original executable is still leased by the reader");
            (await stream.MoveNextAsync()).Should().BeTrue();
            stream.Current.Should().Be(2);
            (await stream.MoveNextAsync()).Should().BeFalse();
        }

        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task CancelledStreamDoesNotReturnTheLeasedExecutable()
    {
        using var context = OpenDatabase();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var token = cancellation.Token;
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);

        await using (var stream = BatchAtLeast(context, 1).ToAsyncEnumerable(token).GetAsyncEnumerator(token))
        {
            (await stream.MoveNextAsync()).Should().BeTrue();
            stream.Current.Should().Be(1);
            context.BatchExecutableCacheHits.Should().Be(1);

            cancellation.Cancel();
            await FluentActions.Awaiting(() => stream.MoveNextAsync().AsTask()).Should()
                .ThrowAsync<OperationCanceledException>();
        }

        BatchAtLeast(context, 2).ToList().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1, "cancellation retires the executable checked out by the stream");
        BatchAtLeast(context, 1).ToList().Should().Equal(1, 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void IndependentStepReusesItsTemplateAfterSiblingReplacementAndReorder()
    {
        using var context = OpenDatabase();
        var first = context.CreateBatchBuilder()
            .AddQuery(ReadSameValueTwice(context, 1))
            .AddQuery(Read(context, 2))
            .Execute();
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);
        var before = context.BatchReadTemplateHits;

        var moved = context.CreateBatchBuilder()
            .AddQuery(context.From<Row>().Where(row => row.Id == 1).Select(row => row.Id + 10))
            .AddQuery(ReadSameValueTwice(context, 2))
            .Execute();
        moved.Read<int>().Should().Equal(11);
        moved.Read<int>().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(before + 1);
        context.BatchExecutableCacheHits.Should().Be(0);

        var reversed = context.CreateBatchBuilder()
            .AddQuery(Read(context, 1))
            .AddQuery(ReadSameValueTwice(context, 2))
            .Execute();
        reversed.Read<int>().Should().Equal(1);
        reversed.Read<int>().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(before + 3);
        context.BatchExecutableCacheHits.Should().Be(0, "the reversed statement order needs its own executable");
    }

    [Fact]
    public void IndependentTemplateReadsCurrentPersistedRowsWhenTheTailChanges()
    {
        using var context = OpenDatabase();
        var first = context.CreateBatchBuilder().AddQuery(ReadScore(context, 1)).AddQuery(Read(context, 2)).Execute();
        first.Read<int>().Should().Equal(0);
        first.Read<int>().Should().Equal(2);
        var templates = context.BatchReadTemplateHits;

        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = 20 WHERE id = 2"))
        {
            update.ExecuteNonQuery();
        }

        var next = context.CreateBatchBuilder().AddQuery(ReadScore(context, 2))
            .AddQuery(context.From<Row>().Where(row => row.Id == 1).Select(row => row.Id + 410)).Execute();
        next.Read<int>().Should().Equal(20);
        next.Read<int>().Should().Equal(411);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    [Fact]
    public void ConstructorProjectionReusesTheTemplateAfterTheStepMoves()
    {
        using var context = OpenDatabase();
        QueryCommand<ProjectedRow> Project(int id) => context.From<Row>().Where(row => row.Id == id)
            .Select(row => new ProjectedRow(row.Id, row.Score));

        context.CreateBatchBuilder().Query(Project(1)).ToList().Should().Equal(new ProjectedRow(1, 0));
        var templates = context.BatchReadTemplateHits;
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = 20 WHERE id = 2"))
        {
            update.ExecuteNonQuery();
        }

        context.CreateBatchBuilder().Query(Project(2)).ToList().Should().Equal(new ProjectedRow(2, 20));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        // Sorting keeps the sibling outside L1, so the counter isolates the moved projection.
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(Project(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 20));
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void InitializerProjectionDoesNotShareTemplatesAcrossColumnOrderOrAliases()
    {
        using var context = OpenDatabase();
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = id * 10"))
        {
            update.ExecuteNonQuery();
        }

        QueryCommand<AliasedRow> Select(int id, int layout)
        {
            var rows = context.From<Row>().Where(row => row.Id == id);
            return layout switch
            {
                0 => rows.Select(row => new AliasedRow { Key = row.Id, Points = row.Score }),
                1 => rows.Select(row => new AliasedRow { Points = row.Score, Key = row.Id }),
                _ => rows.Select(row => new AliasedRow { Key = row.Id, Other = row.Score }),
            };
        }
        AliasedRow Run(int id, int layout) => context.CreateBatchBuilder()
            .Query(Select(id, layout)).ToList().Should().ContainSingle().Which;

        Run(1, 0).Should().BeEquivalentTo(new AliasedRow { Key = 1, Points = 10 });
        var templates = context.BatchReadTemplateHits;
        Run(2, 0).Should().BeEquivalentTo(new AliasedRow { Key = 2, Points = 20 });
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(1, 1).Should().BeEquivalentTo(new AliasedRow { Key = 1, Points = 10 });
        Run(2, 2).Should().BeEquivalentTo(new AliasedRow { Key = 2, Other = 20 });
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void ComputedMultiColumnProjectionBypassesL1()
    {
        using var context = OpenDatabase();
        int Run(int id) => context.CreateBatchBuilder()
            .Query(context.From<Row>().Where(row => row.Id == id).Select(row => new { row.Id, Value = row.Id + 10 }))
            .ToList().Should().ContainSingle().Which.Value;

        Run(1).Should().Be(11);
        Run(2).Should().Be(12);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void TextAndDecimalProjectionRebindsAfterMovingAndReadsCurrentNulls()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.Seed(context);
        BatchCacheMappedProjection.Result Run(int id) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.Read(context, id)).ToList().Should().ContainSingle().Which;

        Run(1).Should().Be(new BatchCacheMappedProjection.Result(1, "first", 12.50m, null));
        var templates = context.BatchReadTemplateHits;
        Run(2).Should().Be(new BatchCacheMappedProjection.Result(2, null, 28.25m, 2.50m));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("UPDATE batch_cache_419_projection SET label = 'changed', rebate = NULL WHERE id = 2");
        update.ExecuteNonQuery();
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling)
            .AddQuery(BatchCacheMappedProjection.Read(context, 2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<BatchCacheMappedProjection.Result>().Should().Equal(new BatchCacheMappedProjection.Result(2, "changed", 28.25m, null));
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void NullableBooleanProjectionsReuseTemplatesAndReturnCurrentNulls()
    {
        using var context = OpenDatabase();
        BatchCacheFlags.Seed(context);
        QueryCommand<bool?> ReadFlag(int id) => context.From<BatchCacheFlags.Row>()
            .Where(row => row.Id == id).Select(row => row.OptionalActive);
        var cold = context.CreateBatchBuilder().Query(ReadFlag(1)).ToList();
        cold.Should().Equal(new bool?[] { null });
        var templates = context.BatchReadTemplateHits;
        context.CreateBatchBuilder().Query(ReadFlag(2)).ToList().Should().Equal(false);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var id = 2;
        void CheckFlat(bool? expected)
        {
            var rows = context.CreateBatchBuilder()
                .Query(context.From<BatchCacheFlags.Row>().Where(row => row.Id == id)
                    .Select(row => new { row.Id, row.OptionalActive }))
                .ToList();
            rows.Should().ContainSingle().Which.OptionalActive.Should().Be(expected);
        }

        CheckFlat(false);

        using var update = context.CreateCommand("UPDATE batch_cache_419_flags SET optional_active = NULL WHERE id = 2");
        update.ExecuteNonQuery();
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadFlag(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<bool?>().Should().Equal(new bool?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        CheckFlat(null);
        context.BatchReadTemplateHits.Should().Be(templates + 3);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void NullableIntegerProjectionsReuseTemplatesAndDistinguishZeroFromNull()
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("""
            CREATE TABLE batch_cache_419_nullable_integers (
                id INTEGER PRIMARY KEY, optional_int INTEGER, optional_long BIGINT,
                optional_short SMALLINT, optional_byte TINYINT
            );
            INSERT INTO batch_cache_419_nullable_integers VALUES
                (1, NULL, 0, NULL, 0), (2, 0, NULL, -12, NULL);
            """);
        setup.ExecuteNonQuery();

        QueryCommand<NullableIntegerProjection> ReadValues(int id) => context.From<NullableIntegerRow>()
            .Where(row => row.Id == id)
            .Select(row => new NullableIntegerProjection(row.OptionalInt, row.OptionalLong, row.OptionalShort, row.OptionalByte));

        context.CreateBatchBuilder().Query(ReadValues(1)).ToList()
            .Should().Equal(new NullableIntegerProjection(null, 0, null, 0));
        var templates = context.BatchReadTemplateHits;
        context.CreateBatchBuilder().Query(ReadValues(2)).ToList()
            .Should().Equal(new NullableIntegerProjection(0, null, -12, null));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("""
            UPDATE batch_cache_419_nullable_integers
            SET optional_int = NULL, optional_long = 3000000000, optional_byte = 255 WHERE id = 2
            """);
        update.ExecuteNonQuery();
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadValues(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<NullableIntegerProjection>().Should().Equal(new NullableIntegerProjection(null, 3_000_000_000L, -12, 255));
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        List<int?> ReadScalar(int id) => context.CreateBatchBuilder()
            .Query(context.From<NullableIntegerRow>().Where(row => row.Id == id).Select(row => row.OptionalInt)).ToList();
        ReadScalar(1).Should().Equal(new int?[] { null });
        var beforeScalarRepeat = context.BatchReadTemplateHits;
        update.CommandText = "UPDATE batch_cache_419_nullable_integers SET optional_int = 0 WHERE id = 2";
        update.ExecuteNonQuery();
        ReadScalar(2).Should().Equal(0);
        context.BatchReadTemplateHits.Should().Be(beforeScalarRepeat + 1);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void FloatingPointProjectionsReuseTemplatesAndReadCurrentValues()
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("""
            CREATE TABLE batch_cache_419_floating_point (
                id INTEGER PRIMARY KEY, single_value REAL NOT NULL, double_value REAL NOT NULL,
                optional_single REAL, optional_double REAL
            );
            INSERT INTO batch_cache_419_floating_point VALUES
                (1, 1.25, 16777217.5, NULL, 0.0), (2, -2.75, 0.125, 12.5, NULL);
            """);
        setup.ExecuteNonQuery();

        QueryCommand<FloatingPointProjection> ReadValues(int id) => context.From<FloatingPointRow>()
            .Where(row => row.Id == id)
            .Select(row => new FloatingPointProjection(row.SingleValue, row.DoubleValue, row.OptionalSingle, row.OptionalDouble));

        context.CreateBatchBuilder().Query(ReadValues(1)).ToList()
            .Should().Equal(new FloatingPointProjection(1.25f, 16_777_217.5, null, 0));
        var templates = context.BatchReadTemplateHits;
        context.CreateBatchBuilder().Query(ReadValues(2)).ToList()
            .Should().Equal(new FloatingPointProjection(-2.75f, 0.125, 12.5f, null));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("""
            UPDATE batch_cache_419_floating_point
            SET single_value = 3.5, double_value = -16777217.5, optional_single = NULL, optional_double = 0.25
            WHERE id = 2
            """);
        update.ExecuteNonQuery();
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadValues(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<FloatingPointProjection>().Should().Equal(new FloatingPointProjection(3.5f, -16_777_217.5, null, 0.25));
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        List<double> ReadScalar(int id) => context.CreateBatchBuilder()
            .Query(context.From<FloatingPointRow>().Where(row => row.Id == id).Select(row => row.DoubleValue)).ToList();
        ReadScalar(1).Should().Equal(16_777_217.5);
        var beforeScalarRepeat = context.BatchReadTemplateHits;
        ReadScalar(2).Should().Equal(-16_777_217.5);
        context.BatchReadTemplateHits.Should().Be(beforeScalarRepeat + 1);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void NullableDateTimeProjectionReusesItsTemplateAfterMoving()
    {
        using var context = OpenDatabase();
        BatchCacheTimestamps.Seed(context);
        QueryCommand<DateTime?> ReadTimestamp(int id) => context.From<BatchCacheTimestamps.Row>()
            .Where(row => row.Id == id).Select(row => row.OptionalTimestamp);

        context.CreateBatchBuilder().Query(ReadTimestamp(1)).ToList().Should().Equal(new DateTime?[] { null });
        var templates = context.BatchReadTemplateHits;
        context.CreateBatchBuilder().Query(ReadTimestamp(2)).ToList().Should().Equal(new DateTime(2026, 2, 3, 4, 5, 6));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("UPDATE batch_cache_419_timestamps SET optional_timestamp = NULL WHERE id = 2");
        update.ExecuteNonQuery();
        var sibling = context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);
        var moved = context.CreateBatchBuilder().AddQuery(sibling).AddQuery(ReadTimestamp(2)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<DateTime?>().Should().Equal(new DateTime?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void TimeOnlyProjectionKeepsTheSqliteProviderRefusal()
    {
        using var context = OpenDatabase();
        using var setup = context.CreateCommand("""
            CREATE TABLE batch_cache_419_times (id INTEGER PRIMARY KEY, recorded_time TEXT, optional_time TEXT);
            INSERT INTO batch_cache_419_times VALUES (1, '12:34:56', NULL);
            """);
        setup.ExecuteNonQuery();

        for (var i = 0; i < 2; i++)
        {
            FluentActions.Invoking(() => context.CreateBatchBuilder()
                .Query(context.From<BatchCacheTimeRow>().Select(row => row.OptionalTime)).ToList())
                .Should().Throw<NotSupportedException>().WithMessage("TimeOnly projection refused for SQLite:*");
        }
        context.BatchReadTemplateHits.Should().Be(0);
    }

    [Fact]
    public void DecimalReadPredicateRebindsDifferentScalesAndReusesTheTemplateAfterMoving()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.Seed(context);
        List<int> Run(decimal minimum) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.ReadIdsByAmount(context, minimum)).ToList();

        Run(28.250m).Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        Run(30m).Should().BeEmpty();
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        using var update = context.CreateCommand("UPDATE batch_cache_419_projection SET amount = 30.50 WHERE id = 1");
        update.ExecuteNonQuery();
        var moved = context.CreateBatchBuilder()
            .AddQuery(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id))
            .AddQuery(BatchCacheMappedProjection.ReadIdsByAmount(context, 30m)).Execute();
        moved.Read<int>().Should().Equal(1, 2);
        moved.Read<int>().Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void DecimalMutationPredicatesRebindChangingValuesAndScales()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.SeedMutationRows(context);

        BatchCacheMappedProjection.MutateAndReadIds(context, 12.500m, 10, 40.500m).ToList().Should().Equal(2, 4, 10);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        BatchCacheMappedProjection.MutateAndReadIds(context, 28.25m, 20, 51.25m).ToList().Should().Equal(10, 20);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        BatchCacheMappedProjection.ReadIds(context).ToList().Should().Equal(10, 20);
    }

    [Fact]
    public void DecimalValuesAndAssignmentsRebindAndPersistOnExecutableReuse()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.Seed(context);

        BatchCacheMappedProjection.WriteAmounts(context, 3, [40.500m, 51.2500m], 1, 13.750m)
            .ToList().Should().Equal(13.75m, 28.25m, 40.5m, 51.25m);
        var inserts = context.BatchInsertTemplateHits;
        var updates = context.BatchUpdateTemplateHits;
        BatchCacheMappedProjection.WriteAmounts(context, 5, [62.75m, 73.5m], 2, 29.5m)
            .ToList().Should().Equal(13.75m, 29.5m, 40.5m, 51.25m, 62.75m, 73.5m);
        context.BatchInsertTemplateHits.Should().Be(inserts + 1);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        BatchCacheMappedProjection.ReadAmount(context, 2).ToList().Should().Equal(29.5m);
        BatchCacheMappedProjection.ReadAmount(context, 6).ToList().Should().Equal(73.5m);
    }

    [Fact]
    public void NullableAndComputedDecimalReadPredicatesStayOffL1()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.Seed(context);
        List<int> ReadRebate(decimal? rebate) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.ReadIdsByRebate(context, rebate)).ToList();
        List<int> ReadAdjusted(decimal minimum) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.ReadIdsByAdjustedAmount(context, minimum)).ToList();

        ReadRebate(2.50m).Should().Equal(2);
        ReadRebate(null).Should().Equal(1);
        ReadAdjusted(20m).Should().Equal(2);
        ReadAdjusted(5m).Should().BeEquivalentTo(new[] { 1, 2 });
        context.BatchReadTemplateHits.Should().Be(0);
    }

    [Fact]
    public void ScalarTextProjectionReusesBothCachesButComputedTextDoesNotReuseL1()
    {
        using var context = OpenDatabase();
        BatchCacheMappedProjection.Seed(context);
        List<string?> Run(int id, bool computed = false) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.ReadLabel(context, id, computed)).ToList();

        Run(1).Should().Equal("first");
        var templates = context.BatchReadTemplateHits;
        Run(2).Should().ContainSingle().Which.Should().BeNull();
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Run(1, computed: true).Should().Equal("first!");
        using var update = context.CreateCommand("UPDATE batch_cache_419_projection SET label = 'changed' WHERE id = 2");
        update.ExecuteNonQuery();
        Run(2, computed: true).Should().Equal("changed!");
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void ContextCacheOptOutBypassesBothLevels()
    {
        using var cached = OpenDatabase();
        Batch(cached, 1).ToList().Should().Equal(1);
        Batch(cached, 2).ToList().Should().Equal(2);
        cached.BatchReadTemplateHits.Should().BeGreaterThan(0);
        cached.BatchExecutableCacheHits.Should().Be(1);
        InsertAndRead(cached, 3).Should().Equal(3);
        InsertAndRead(cached, 4).Should().Equal(4);
        cached.BatchInsertTemplateHits.Should().BeGreaterThan(0);

        using var uncached = OpenDatabase(new DataContextBuilder().UseQueryCache(false));
        Batch(uncached, 1).ToList().Should().Equal(1);
        Batch(uncached, 2).ToList().Should().Equal(2);
        InsertAndRead(uncached, 3).Should().Equal(3);
        InsertAndRead(uncached, 4).Should().Equal(4);
        uncached.BatchReadTemplateHits.Should().Be(0);
        uncached.BatchInsertTemplateHits.Should().Be(0);
        uncached.BatchExecutableCacheHits.Should().Be(0);
    }

    [Fact]
    public void UnqualifiedReadIsIndependentOfADifferentlyNamedTempTable()
    {
        using var context = OpenDatabase();
        const string table = "batch_cache_419_temp";
        BatchBuilder Build(int id) => context.CreateBatchBuilder().CreateTempTable(table, Read(context, id));

        var first = Build(1).AddQuery(ReadTemp(context, table, 1)).AddQuery(Read(context, 2)).Execute();
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);
        var independent = context.BatchReadTemplateHits;
        using (var drop = context.CreateCommand("DROP TABLE temp.batch_cache_419_temp"))
            drop.ExecuteNonQuery();
        context.BatchScopedReadTemplateHits.Should().Be(0);

        var exactRepeat = Build(2).AddQuery(ReadTemp(context, table, 2)).AddQuery(Read(context, 1)).Execute();
        exactRepeat.Read<int>().Should().Equal(2);
        exactRepeat.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        using (var drop = context.CreateCommand("DROP TABLE temp.batch_cache_419_temp"))
            drop.ExecuteNonQuery();

        var id = 1;
        var moved = Build(id).AddQuery(Read(context, 2))
            .AddQuery(context.From(table).Where(row => row.GetInt32("id") == id).Select(row => row.GetInt32("id") + 10))
            .Execute();
        moved.Read<int>().Should().Equal(2);
        moved.Read<int>().Should().Equal(11);
        context.BatchScopedReadTemplateHits.Should().Be(1, "the changed tail makes the whole batch a different shape");
        context.BatchReadTemplateHits.Should().Be(independent + 2);
        context.BatchExecutableCacheHits.Should().Be(1);

        context.CreateBatchBuilder().Query(ReadTemp(context, table, 1)).ToList().Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(independent + 2, "the consumer has no standalone template");
        context.BatchScopedReadTemplateHits.Should().Be(1);
    }

    [Fact]
    public void FlatTempProjectionRequiresTheSameProducerAndOrderedResults()
    {
        using var context = OpenDatabase();
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = id * 10, revision = id * 100"))
        {
            update.ExecuteNonQuery();
        }
        const string table = "batch_cache_419_flat_temp";

        QueryCommand<ProjectedRow> Consume(int id) => context.From(table).Where(row => row.GetInt32("id") == id)
            .Select(row => new ProjectedRow(row.GetInt32("id"), row.GetInt32("score")));
        BatchBuilder Build(int id, bool useRevision = false)
        {
            var rows = context.From<Row>().Where(row => row.Id == id);
            var producer = useRevision
                ? rows.Select(row => new { id = row.Id, score = row.Revision })
                : rows.Select(row => new { id = row.Id, score = row.Score });
            return context.CreateBatchBuilder().CreateTempTable(table, producer)
                .AddQuery(Consume(id));
        }
        void DropTemp()
        {
            using var drop = context.CreateCommand("DROP TABLE temp.batch_cache_419_flat_temp");
            drop.ExecuteNonQuery();
        }

        var cold = Build(1).AddQuery(Read(context, 2)).Execute();
        cold.Read<ProjectedRow>().Should().Equal(new ProjectedRow(1, 10));
        cold.Read<int>().Should().Equal(2);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
        var independent = context.BatchReadTemplateHits;
        DropTemp();

        var warm = Build(2).AddQuery(Read(context, 1)).Execute();
        warm.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 20));
        warm.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        DropTemp();

        var changedTail = Build(1).AddQuery(context.From<Row>().Where(row => row.Id == 2).Select(row => row.Id + 7)).Execute();
        changedTail.Read<ProjectedRow>().Should().Equal(new ProjectedRow(1, 10));
        changedTail.Read<int>().Should().Equal(9);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
        DropTemp();

        var changedProducer = Build(2, useRevision: true).AddQuery(Read(context, 1)).Execute();
        changedProducer.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 200));
        changedProducer.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var beforeNamedOnly = context.BatchReadTemplateHits;
        for (var i = 0; i < 2; i++)
        {
            context.CreateBatchBuilder().Query(Consume(2)).ToList().Should().Equal(new ProjectedRow(2, 200));
        }
        context.BatchReadTemplateHits.Should().Be(beforeNamedOnly, "a named consumer must never publish a standalone template");
        context.BatchScopedReadTemplateHits.Should().Be(1);
    }

    [Fact]
    public void QualifiedMainReadReusesItsTemplateBesideATempTableWithTheSameName()
        => ExerciseQualifiedDatabaseRead<MainDatabase>("main", attach: false);

    [Fact]
    public void QualifiedAttachedReadReusesItsTemplateBesideATempTableWithTheSameName()
        => ExerciseQualifiedDatabaseRead<ArchiveDatabase>("archive", attach: true);

    private static void ExerciseQualifiedDatabaseRead<TDatabase>(string database, bool attach)
    {
        using var context = OpenDatabase();
        if (attach)
        {
            using var attachDatabase = context.CreateCommand($"""
                ATTACH DATABASE ':memory:' AS {database};
                CREATE TABLE {database}.batch_cache_419 AS SELECT * FROM main.batch_cache_419;
                """);
            attachDatabase.ExecuteNonQuery();
        }

        using (var setup = context.CreateCommand($"UPDATE {database}.batch_cache_419 SET score = id * 10, revision = id * 100"))
        {
            setup.ExecuteNonQuery();
        }

        var tempTable = attach ? "BATCH_CACHE_419" : "batch_cache_419";
        BatchResult Run(int tempId, int persistedId, bool movePersistedRead = false)
        {
            var source = context.From<QualifiedRow<TDatabase>>(configEntity: mapping => mapping.Schema(database))
                .Where(row => row.Id == tempId)
                .Select(row => new { id = row.Id, score = row.Revision });
            var batch = context.CreateBatchBuilder().CreateTempTable(tempTable, source);
            var persisted = context.From<QualifiedRow<TDatabase>>().Where(row => row.Id == persistedId).Select(row => row.Score);
            var named = context.From(tempTable).Where(row => row.GetInt32("id") == tempId)
                .Select(row => row.GetInt32("score"));

            return movePersistedRead
                ? batch.AddQuery(persisted)
                    .AddQuery(context.From<Row>().Where(row => row.Id == tempId).Select(row => row.Score + 1))
                    .AddQuery(named).Execute()
                : batch.AddQuery(named).AddQuery(ReadScore(context, tempId)).AddQuery(persisted).Execute();
        }

        using var dropTemp = context.CreateCommand("DROP TABLE temp.batch_cache_419");
        var cold = Run(1, 2);
        cold.Read<int>().Should().Equal(100);
        cold.Read<int>().Should().Equal(100);
        cold.Read<int>().Should().Equal(20);
        var independent = context.BatchReadTemplateHits;
        context.BatchScopedReadTemplateHits.Should().Be(0);
        dropTemp.ExecuteNonQuery();

        var warm = Run(2, 1);
        warm.Read<int>().Should().Equal(200);
        warm.Read<int>().Should().Equal(200);
        warm.Read<int>().Should().Equal(10);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchScopedReadTemplateHits.Should().Be(2);
        context.BatchExecutableCacheHits.Should().Be(1);
        dropTemp.ExecuteNonQuery();

        using (var update = context.CreateCommand($"UPDATE {database}.batch_cache_419 SET score = 25 WHERE id = 2"))
        {
            update.ExecuteNonQuery();
        }

        var moved = Run(1, 2, movePersistedRead: true);
        moved.Read<int>().Should().Equal(25);
        moved.Read<int>().Should().Equal(101);
        moved.Read<int>().Should().Equal(100);
        context.BatchReadTemplateHits.Should().Be(independent + 2);
        context.BatchScopedReadTemplateHits.Should().Be(2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void QualifiedTempReadHasNoStandaloneTemplate()
    {
        using var context = OpenDatabase();
        const string table = "batch_cache_419_temp";
        List<int> Run(int id)
        {
            var source = context.From<Row>().Where(row => row.Id == id)
                .Select(row => new { id = row.Id, score = row.Score, revision = row.Revision });
            var consumer = context.From<QualifiedRow<TemporaryDatabase>>(configEntity: static mapping =>
                mapping.Table(table).Schema("TEMP")).Where(row => row.Id == id).Select(row => row.Id);
            return context.CreateBatchBuilder().CreateTempTable(table, source).Query(consumer).ToList();
        }

        Run(1).Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        using (var drop = context.CreateCommand($"DROP TABLE temp.{table}"))
        {
            drop.ExecuteNonQuery();
        }

        Run(2).Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public void DeferredTableIsRebuiltOnExplicitHitsAndTheImplicitPathStaysUncached()
    {
        using var context = OpenDatabase();
        var minimum = 1;
        var table = context.From<Row>().Where(row => row.Id == minimum)
            .Select(row => new { id = row.Id, score = row.Score }).AsTempTable();
        QueryCommand<ProjectedRow> Consume(int id) => context.From(table).Where(row => row.GetInt32("id") == id)
            .Select(row => new ProjectedRow(row.GetInt32("id"), row.GetInt32("score")));

        var cold = context.CreateBatchBuilder().AddQuery(Consume(1)).AddQuery(Read(context, 2)).Execute();
        cold.Read<ProjectedRow>().Should().Equal(new ProjectedRow(1, 0));
        cold.Read<int>().Should().Equal(2);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        var independent = context.BatchReadTemplateHits;

        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = 20 WHERE id = 2"))
        {
            update.ExecuteNonQuery();
        }
        minimum = 2;
        var warm = context.CreateBatchBuilder().AddQuery(Consume(2)).AddQuery(Read(context, 1)).Execute();
        warm.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 20));
        warm.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var different = context.CreateBatchBuilder().AddQuery(Consume(2)).AddQuery(ReadScore(context, 2)).Execute();
        different.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 20));
        different.Read<int>().Should().Equal(20);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);

        var beforeImplicit = context.BatchReadTemplateHits;
        minimum = 1;
        Consume(1).ToList().Should().Equal(new ProjectedRow(1, 0));
        Consume(1).ToList().Should().Equal(new ProjectedRow(1, 0));
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(beforeImplicit);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeferredTableWithAnUnprovenProducerOrConsumerDoesNotUseEitherCache(bool unprovenProducer)
    {
        using var context = OpenDatabase();
        var id = 1;
        var source = context.From<Row>().Where(row => row.Id == id);
        var table = unprovenProducer
            ? source.Select(row => new { id = row.Id, score = row.Score + 10 }).AsTempTable()
            : source.Select(row => new { id = row.Id, score = row.Score }).AsTempTable();
        List<int> Run()
        {
            var consumer = context.From(table);
            var read = unprovenProducer ? consumer.Select(row => row.GetInt32("id"))
                : consumer.OrderBy(row => row.GetInt32("id")).Select(row => row.GetInt32("id"));
            return context.CreateBatchBuilder().Query(read).ToList();
        }

        Run().Should().Equal(1);
        id = 2;
        Run().Should().Equal(2);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    [Fact]
    public void DeferredViewProjectionReusesOnlyTheExplicitBatchAndStillDropsTheView()
    {
        using var context = OpenDatabase();
        var view = context.From<Row>().Select(row => new { id = row.Id, score = row.Score }).AsTempView();
        QueryCommand<ProjectedRow> Consume(int id) => context.From(view).Where(row => row.GetInt32("id") == id)
            .Select(row => new ProjectedRow(row.GetInt32("id"), row.GetInt32("score")));
        void AssertDropped()
        {
            using var probe = context.CreateCommand("SELECT count(*) FROM sqlite_temp_master WHERE type = 'view'");
            probe.ExecuteScalar().Should().Be(0L);
        }

        var cold = context.CreateBatchBuilder().AddQuery(Consume(1)).AddQuery(Read(context, 2)).Execute();
        cold.Read<ProjectedRow>().Should().Equal(new ProjectedRow(1, 0));
        cold.Read<int>().Should().Equal(2);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        var independent = context.BatchReadTemplateHits;
        AssertDropped();

        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = 60 WHERE id = 2"))
        {
            update.ExecuteNonQuery();
        }

        var warm = context.CreateBatchBuilder().AddQuery(Consume(2)).AddQuery(Read(context, 1)).Execute();
        warm.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 60));
        warm.Read<int>().Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        AssertDropped();

        var changed = context.CreateBatchBuilder().AddQuery(Consume(2))
            .AddQuery(context.From<Row>().Where(row => row.Id == 1).Select(row => row.Id + 11)).Execute();
        changed.Read<ProjectedRow>().Should().Equal(new ProjectedRow(2, 60));
        changed.Read<int>().Should().Equal(12);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
        AssertDropped();

        var beforeImplicit = context.BatchReadTemplateHits;
        Consume(1).ToList().Should().Equal(new ProjectedRow(1, 0));
        Consume(2).ToList().Should().Equal(new ProjectedRow(2, 60));
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(beforeImplicit);
        context.BatchExecutableCacheHits.Should().Be(1);
        AssertDropped();
    }

    [Fact]
    public void VerbatimTempProducerBypassesBothCaches()
    {
        using var context = OpenDatabase();
        const string table = "batch_cache_419_raw";
        BatchBuilder Build(string definition) => context.CreateBatchBuilder()
            .Raw("DROP TABLE IF EXISTS temp.batch_cache_419_raw")
            .Raw(definition);
        const string original = "CREATE TEMP TABLE batch_cache_419_raw AS SELECT id FROM batch_cache_419";
        BatchResult Run(int id, QueryCommand<int> tail) => Build(original)
            .AddQuery(ReadTemp(context, table, id)).AddQuery(tail).Execute();

        var first = Run(1, Read(context, 2));
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);
        var repeated = Run(2, Read(context, 1));
        repeated.Read<int>().Should().Equal(2);
        repeated.Read<int>().Should().Equal(1);
        var changedTail = Run(1, context.From<Row>().Where(row => row.Id == 2).Select(row => row.Id + 10));
        changedTail.Read<int>().Should().Equal(1);
        changedTail.Read<int>().Should().Equal(12);

        var newSchema = Build("CREATE TEMP TABLE batch_cache_419_raw AS SELECT id * 10 AS code FROM batch_cache_419")
            .AddQuery(context.From(table).Where(row => row.GetInt32("code") == 20).Select(row => row.GetInt32("code")))
            .AddQuery(Read(context, 1)).Execute();
        newSchema.Read<int>().Should().Equal(20);
        newSchema.Read<int>().Should().Equal(1);

        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(0);
    }

    private static SqliteDataContext OpenDatabase() => OpenDatabase(new DataContextBuilder());

    private static SqliteDataContext OpenDatabase(DataContextBuilder options)
    {
        var context = new SqliteDataContext("Data Source=:memory:;Pooling=False", options);
        try
        {
            Seed(context);
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static void Seed(DataContext context)
    {
        context.EnsureConnectionOpen();
        using var ddl = context.CreateCommand("""
            CREATE TABLE batch_cache_419 (
                id INTEGER PRIMARY KEY, score INTEGER NOT NULL DEFAULT 0, revision INTEGER NOT NULL DEFAULT 0
            );
            INSERT INTO batch_cache_419 (id) VALUES (1), (2);
            """);
        ddl.ExecuteNonQuery();
    }

    private static QueryCommand<int> Read(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Id);

    private static QueryCommand<int> ReadScore(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Score);

    private static QueryCommand<int> ReadSameValueTwice(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id >= id && row.Id <= id).Select(row => row.Id);

    private static QueryCommand<int> ReadTemp(DataContext context, string table, int id)
        => context.From(table).Where(row => row.GetInt32("id") == id).Select(row => row.GetInt32("id"));

    private static BatchQuery<int> Batch(DataContext context, int id)
        => context.CreateBatchBuilder().Query(Read(context, id));

    private static BatchQuery<int> BatchAtLeast(DataContext context, int id)
        => context.CreateBatchBuilder().Query(context.From<Row>().Where(row => row.Id >= id).OrderBy(row => row.Id).Select(row => row.Id));

    private static List<int> InsertAndRead(DataContext context, int id)
        => context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, id))
            .Query(Read(context, id)).ToList();

    private sealed class TrackingSqliteContext(SqliteConnection connection, DataContextBuilder options)
        : SqliteDataContext(connection, options)
    {
        internal DbCommand? LastCommand { get; private set; }
        internal int LastTimeout { get; private set; }

        protected internal override DbParameter CreateParam(DbCommand command, string name, object? value)
        {
            LastCommand = command;
            LastTimeout = command.CommandTimeout;
            return base.CreateParam(command, name, value);
        }
    }

    private sealed record ProjectedRow(int Key, int Points);

    private sealed record NullableIntegerProjection(int? OptionalInt, long? OptionalLong, short? OptionalShort, byte? OptionalByte);

    [Table("batch_cache_419_decimal_limits")]
    private sealed class DecimalLimitRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public decimal Amount { get; set; }

        [Column("ceiling")]
        public decimal Ceiling { get; set; }
    }

    private sealed record FloatingPointProjection(float SingleValue, double DoubleValue, float? OptionalSingle, double? OptionalDouble);

    [Table("batch_cache_419_floating_point")]
    private sealed class FloatingPointRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("single_value")]
        public float SingleValue { get; set; }

        [Column("double_value")]
        public double DoubleValue { get; set; }

        [Column("optional_single")]
        public float? OptionalSingle { get; set; }

        [Column("optional_double")]
        public double? OptionalDouble { get; set; }
    }

    [Table("batch_cache_419_nullable_integers")]
    private sealed class NullableIntegerRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("optional_int")]
        public int? OptionalInt { get; set; }

        [Column("optional_long")]
        public long? OptionalLong { get; set; }

        [Column("optional_short")]
        public short? OptionalShort { get; set; }

        [Column("optional_byte")]
        public byte? OptionalByte { get; set; }
    }

    [Table("batch_cache_419")]
    private sealed class QualifiedRow<TDatabase>
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("revision")]
        public int Revision { get; set; }
    }

    // Explicit database mappings are cached by CLR type.
    private sealed class MainDatabase { }
    private sealed class ArchiveDatabase { }
    private sealed class TemporaryDatabase { }

    private sealed class AliasedRow
    {
        public int Key { get; init; }
        public int Points { get; init; }
        public int Other { get; init; }
    }

    [Table("batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("revision")]
        public int Revision { get; set; }
    }

    [Table("batch_cache_419")]
    [QueryFilter(FilterLambda = nameof(OnlyFirst))]
    private sealed class FilteredRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        public static Expression<Func<FilteredRow, bool>> OnlyFirst => row => row.Id == 1;
    }
}

[Collection("Postgres")]
public sealed class PostgresExplicitBatchExecutableCacheTests
{
    [Fact]
    public async Task PreparedNativeBatchBindsValuesOnEveryExecution()
    {
        using var context = OpenDatabase();
        var firstQuery = context.From<Row>()
            .Where(row => row.Id == SqlFunctions.Parameter<int>(0)).Select(row => row.Id);
        var secondQuery = context.From<Row>()
            .Where(row => row.Id == SqlFunctions.Parameter<int>(1)).Select(row => row.Id);
        var prepared = context.CreateBatchBuilder().AddQuery(firstQuery).AddQuery(secondQuery).Prepare();
        FluentActions.Invoking(() => prepared.Execute(1)).Should().Throw<ArgumentException>()
            .WithParameterName("parameters");

        var first = prepared.Execute(1, 2);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(2);
        var second = await prepared.ExecuteAsync([2, 1], TestContext.Current.CancellationToken);
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task NativeBatchRebindsEveryChildBeforeItsNextExecution(int insertCount)
    {
        var provider = PostgresTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var database = new NpgsqlConnection(PostgresContainer.ConnectionString);
        using var connection = new BatchTrackingConnection(database);
        using var context = SeedDatabase(new PostgresDataContext(connection, new DataContextBuilder()));
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();

        var first = await Run(context, 1, 3, insertCount);
        first.Read<int>().Should().Equal(1);
        first.Read<int>().Should().Equal(3);
        connection.BatchesCreated.Should().Be(1);
        DbBatch original = connection.LastBatch.Should().BeOfType<NpgsqlBatch>().Which;
        original.BatchCommands.Count.Should().Be(3);
        DbBatchCommand[] nextChildren = [original.BatchCommands[0], original.BatchCommands[1], original.BatchCommands[2]];
        context.BatchExecutableCacheHits.Should().Be(0);
        var templates = context.BatchReadTemplateHits;
        var inserts = context.BatchInsertTemplateHits;

        var second = await Run(context, 2, 3 + insertCount, insertCount);
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(3 + insertCount);
        connection.BatchesCreated.Should().Be(1);
        connection.LastBatch.Should().BeSameAs(original);
        for (var i = 0; i < nextChildren.Length; i++)
        {
            original.BatchCommands[i].Should().NotBeSameAs(nextChildren[i]);
        }
        context.BatchExecutableCacheHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchInsertTemplateHits.Should().Be(inserts + 1);

        var shortened = await context.CreateBatchBuilder().Query(Read(context, 3 + insertCount))
            .ToListAsync(TestContext.Current.CancellationToken);
        shortened.Should().Equal(3 + insertCount);
        connection.BatchesCreated.Should().Be(2);
        DbBatch replacement = connection.LastBatch.Should().BeOfType<NpgsqlBatch>().Which;
        replacement.Should().NotBeSameAs(original);
        replacement.BatchCommands.Count.Should().Be(1);
        var replacementChild = replacement.BatchCommands[0];
        foreach (var child in nextChildren)
        {
            replacementChild.Should().NotBeSameAs(child);
        }
        context.BatchExecutableCacheHits.Should().Be(1);

        var singleTemplateHits = context.BatchReadTemplateHits;
        var repeated = await context.CreateBatchBuilder().Query(Read(context, 2))
            .ToListAsync(TestContext.Current.CancellationToken);
        repeated.Should().Equal(2);
        connection.BatchesCreated.Should().Be(2);
        connection.LastBatch.Should().BeSameAs(replacement);
        replacement.BatchCommands[0].Should().NotBeSameAs(replacementChild);
        context.BatchReadTemplateHits.Should().Be(singleTemplateHits + 1);
        context.BatchExecutableCacheHits.Should().Be(2);

        // A prepared Npgsql command needs the real connection when it rebinds.
        using var verification = new PostgresDataContext(database, new DataContextBuilder());
        verification.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList()
            .Should().Equal(Enumerable.Range(1, 2 + 2 * insertCount));
    }

    [Fact]
    public void NativeBatchKeepsParameterlessChildrenWhenRecycled()
    {
        var provider = PostgresTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var database = new NpgsqlConnection(PostgresContainer.ConnectionString);
        using var connection = new BatchTrackingConnection(database);
        using var context = SeedDatabase(new PostgresDataContext(connection, new DataContextBuilder()));

        BatchResult Run(int id) => context.CreateBatchBuilder()
            .AddQuery(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id))
            .AddQuery(Read(context, id))
            .Execute();

        var first = Run(1);
        first.Read<int>().Should().Equal(1, 2);
        first.Read<int>().Should().Equal(1);
        var batch = connection.LastBatch.Should().BeOfType<NpgsqlBatch>().Which;
        var unparameterized = batch.BatchCommands[0];
        var parameterized = batch.BatchCommands[1];

        var second = Run(2);
        second.Read<int>().Should().Equal(1, 2);
        second.Read<int>().Should().Equal(2);
        context.BatchExecutableCacheHits.Should().Be(1);
        connection.LastBatch.Should().BeSameAs(batch);
        batch.BatchCommands[0].Should().BeSameAs(unparameterized);
        batch.BatchCommands[1].Should().NotBeSameAs(parameterized);
    }

    [Fact]
    public async Task NativeBatchRebindsTheDeletePredicateOnReuse()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        Task<List<int>> Run(int id) => context.CreateBatchBuilder()
            .Delete(context.CreateDeleteBuilder<Row>().Where(row => row.Id == id))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id)).ToListAsync(token);

        (await Run(1)).Should().Equal(2);
        var templates = context.BatchDeleteTemplateHits;
        (await Run(2)).Should().BeEmpty();
        context.BatchDeleteTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchRebindsUpdateAssignmentsAndPredicateOnReuse()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        Task<List<int>> Run(int id, int score) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>().Where(row => row.Id == id).Set(row => row.Score, score))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score)).ToListAsync(token);

        (await Run(1, 10)).Should().Equal(10, 0);
        var templates = context.BatchUpdateTemplateHits;
        (await Run(2, 20)).Should().Equal(10, 20);
        context.BatchUpdateTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBatchRebindsCompoundPredicatesInBothMutations(bool captureOnLeft)
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        using var setup = context.CreateCommand("INSERT INTO batch_cache_419 (id) VALUES (3), (4), (5), (6)");
        setup.ExecuteNonQuery();

        UpdateBuilder<Row> Update(int edge, int upper, int score)
        {
            Expression<Func<Row, bool>> predicate = captureOnLeft
                ? row => edge <= row.Id && upper >= row.Id
                : row => row.Id >= edge && row.Id <= upper;
            return context.CreateUpdateBuilder<Row>().Where(predicate).Set(row => row.Score, score);
        }

        DeleteBuilder<Row> Delete(int edge, int other)
        {
            Expression<Func<Row, bool>> predicate = captureOnLeft
                ? row => (edge <= row.Id && edge >= row.Id) || other == row.Id
                : row => (row.Id >= edge && row.Id <= edge) || row.Id == other;
            return context.CreateDeleteBuilder<Row>().Where(predicate);
        }

        Task<List<int>> Run(int lower, int upper, int score, int edge, int other) => context.CreateBatchBuilder()
            .Update(Update(lower, upper, score)).Delete(Delete(edge, other))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score))
            .ToListAsync(TestContext.Current.CancellationToken);

        (await Run(1, 2, 40, 3, 5)).Should().Equal(40, 40, 0, 0);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2, 4, 6);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        (await Run(2, 4, 80, 6, 4)).Should().Equal(40, 80);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public async Task NativeBatchRebindsBooleanMutationPredicatesOnReuse()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheFlags.Seed(context);
        Task<List<int>> Run(bool updateActive, int score, bool keepActive) => context.CreateBatchBuilder()
            .Update(BatchCacheFlags.Update(context, updateActive, score))
            .Delete(BatchCacheFlags.Delete(context, keepActive))
            .Query(BatchCacheFlags.Scores(context)).ToListAsync(TestContext.Current.CancellationToken);

        (await Run(true, 11, false)).Should().Equal(11, 0, 0);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;
        (await Run(false, 22, true)).Should().Equal(11, 22);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchRebindsBooleanReadPredicatesForEveryResult()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheFlags.Seed(context);
        Task<BatchResult> Run(bool active)
        {
            var limit = active ? 1 : 2;
            return context.CreateBatchBuilder()
                .AddQuery(BatchCacheFlags.ReadId(context, active))
                .AddQuery(BatchCacheFlags.ReadId(context, active, negated: true))
                .AddQuery(BatchCacheFlags.ReadInactiveId(context, limit + 1))
                .AddQuery(context.From<Row>().Where(row => !(row.Id <= limit)).Select(row => row.Id))
                .ExecuteAsync(TestContext.Current.CancellationToken);
        }

        var cold = await Run(true);
        cold.Read<int>().Should().Equal(1);
        cold.Read<int>().Should().Equal(2);
        cold.Read<int>().Should().BeEquivalentTo(new[] { 2, 4 });
        cold.Read<int>().Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        var warm = await Run(false);
        warm.Read<int>().Should().Equal(2);
        warm.Read<int>().Should().Equal(1);
        warm.Read<int>().Should().Equal(4);
        warm.Read<int>().Should().BeEmpty();
        context.BatchReadTemplateHits.Should().Be(templates + 4);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesTheAnonymousProjectionWithTheCurrentPredicate()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = id * 10"))
        {
            update.ExecuteNonQuery();
        }

        var token = TestContext.Current.CancellationToken;
        async Task<(int Key, int Points)> Run(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<Row>().Where(row => row.Id == id).Select(row => new { Key = row.Id, Points = row.Score }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Key, row.Points);
        }

        (await Run(1)).Should().Be((1, 10));
        var templates = context.BatchReadTemplateHits;
        (await Run(2)).Should().Be((2, 20));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesTheTextAndDecimalProjectionWithTheCurrentPredicate()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.Seed(context);
        Task<List<BatchCacheMappedProjection.Result>> Run(int id) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.Read(context, id)).ToListAsync(TestContext.Current.CancellationToken);

        (await Run(1)).Should().Equal(new BatchCacheMappedProjection.Result(1, "first", 12.50m, null));
        var templates = context.BatchReadTemplateHits;
        (await Run(2)).Should().Equal(new BatchCacheMappedProjection.Result(2, null, 28.25m, 2.50m));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesTheDateTimeProjectionWithCurrentValuesAndNulls()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheTimestamps.Seed(context);
        var token = TestContext.Current.CancellationToken;
        async Task<(DateTime Timestamp, DateTime? OptionalTimestamp)> Run(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<BatchCacheTimestamps.Row>().Where(row => row.Id == id)
                    .Select(row => new { row.Timestamp, row.OptionalTimestamp }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Timestamp, row.OptionalTimestamp);
        }

        (await Run(1)).Should().Be((new DateTime(2026, 1, 2, 3, 4, 5), (DateTime?)null));
        var templates = context.BatchReadTemplateHits;
        (await Run(2)).Should().Be((new DateTime(2026, 2, 3, 0, 0, 0), (DateTime?)new DateTime(2026, 2, 3, 4, 5, 6)));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesGuidProjectionsAndDistinguishesEmptyFromNull()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_guids (
                id INTEGER PRIMARY KEY, identifier UUID NOT NULL, optional_identifier UUID
            );
            INSERT INTO batch_cache_419_guids VALUES
                (1, '00000000-0000-0000-0000-000000000000', NULL),
                (2, 'c6ee151e-dcec-4565-b572-35a502fa93cd', '00000000-0000-0000-0000-000000000000');
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        Task<List<Guid?>> ReadOptional(int id) => context.CreateBatchBuilder()
            .Query(context.From<GuidRow>().Where(row => row.Id == id).Select(row => row.OptionalIdentifier))
            .ToListAsync(token);
        (await ReadOptional(1)).Should().Equal(new Guid?[] { null });
        var templates = context.BatchReadTemplateHits;
        (await ReadOptional(2)).Should().Equal(Guid.Empty);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        async Task<(Guid Identifier, Guid? OptionalIdentifier)> ReadBoth(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<GuidRow>().Where(row => row.Id == id)
                    .Select(row => new { row.Identifier, row.OptionalIdentifier }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Identifier, row.OptionalIdentifier);
        }

        (await ReadBoth(1)).Should().Be((Guid.Empty, (Guid?)null));
        (await ReadBoth(2)).Should().Be((Guid.Parse("c6ee151e-dcec-4565-b572-35a502fa93cd"), (Guid?)Guid.Empty));
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task NativeBatchReusesTimeOnlyProjectionsWithCurrentValuesAndNulls()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_times (
                id INTEGER PRIMARY KEY, recorded_time TIME NOT NULL, optional_time TIME
            );
            INSERT INTO batch_cache_419_times VALUES
                (1, '03:04:05.123456', '00:00:00'),
                (2, '23:59:59.987654', NULL);
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        Task<List<TimeProjection>> ReadBoth(int id) => context.CreateBatchBuilder()
            .Query(context.From<BatchCacheTimeRow>().Where(row => row.Id == id)
                .Select(row => new TimeProjection(row.RecordedTime, row.OptionalTime)))
            .ToListAsync(token);
        (await ReadBoth(1)).Should().Equal(new TimeProjection(new TimeOnly(3, 4, 5, 123, 456), TimeOnly.MinValue));
        var templates = context.BatchReadTemplateHits;
        (await ReadBoth(2)).Should().Equal(new TimeProjection(new TimeOnly(23, 59, 59, 987, 654), null));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Task<List<TimeOnly?>> ReadOptionalTime(int id) => context.CreateBatchBuilder()
            .Query(context.From<BatchCacheTimeRow>().Where(row => row.Id == id).Select(row => row.OptionalTime))
            .ToListAsync(token);
        (await ReadOptionalTime(1)).Should().Equal(TimeOnly.MinValue);
        (await ReadOptionalTime(2)).Should().Equal(new TimeOnly?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task NativeBatchReusesDateTimeOffsetProjectionsAndPreservesUtcValues()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_offsets (
                id INTEGER PRIMARY KEY, recorded_at TIMESTAMPTZ NOT NULL, optional_at TIMESTAMPTZ
            );
            INSERT INTO batch_cache_419_offsets VALUES
                (1, '2026-01-02 03:04:05+02:00', NULL),
                (2, '2026-02-03 04:05:06-05:00', '2026-02-03 07:08:09+03:00');
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        async Task<(DateTimeOffset Recorded, DateTimeOffset? Optional)> ReadBoth(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<OffsetRow>().Where(row => row.Id == id).Select(row => new { row.Recorded, row.Optional }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Recorded, row.Optional);
        }

        (await ReadBoth(1)).Should().Be((new DateTimeOffset(2026, 1, 2, 1, 4, 5, TimeSpan.Zero), (DateTimeOffset?)null));
        var templates = context.BatchReadTemplateHits;
        var second = await ReadBoth(2);
        second.Recorded.Should().Be(new DateTimeOffset(2026, 2, 3, 9, 5, 6, TimeSpan.Zero));
        second.Recorded.Offset.Should().Be(TimeSpan.Zero);
        second.Optional.Should().Be(new DateTimeOffset(2026, 2, 3, 4, 8, 9, TimeSpan.Zero));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Task<List<DateTimeOffset?>> ReadOptional(int id) => context.CreateBatchBuilder()
            .Query(context.From<OffsetRow>().Where(row => row.Id == id).Select(row => row.Optional))
            .ToListAsync(token);
        (await ReadOptional(2)).Should().Equal(new DateTimeOffset(2026, 2, 3, 4, 8, 9, TimeSpan.Zero));
        (await ReadOptional(1)).Should().Equal(new DateTimeOffset?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task NativeBatchReusesBinaryProjectionsAndDistinguishesEmptyFromNull()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_binary (
                id INTEGER PRIMARY KEY, payload BYTEA NOT NULL, optional_payload BYTEA
            );
            INSERT INTO batch_cache_419_binary VALUES
                (1, decode('00ff', 'hex'), NULL),
                (2, decode('ff0001', 'hex'), decode('', 'hex'));
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        async Task<(byte[] Payload, byte[]? Optional)> ReadBoth(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<BinaryRow>().Where(row => row.Id == id).Select(row => new { row.Payload, row.Optional }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Payload, row.Optional);
        }

        var first = await ReadBoth(1);
        first.Payload.Should().Equal(0, 255);
        first.Optional.Should().BeNull();
        var templates = context.BatchReadTemplateHits;
        var second = await ReadBoth(2);
        second.Payload.Should().Equal(255, 0, 1);
        second.Optional.Should().NotBeNull().And.BeEmpty();
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Task<List<byte[]?>> ReadOptional(int id) => context.CreateBatchBuilder()
            .Query(context.From<BinaryRow>().Where(row => row.Id == id).Select(row => row.Optional))
            .ToListAsync(token);
        (await ReadOptional(2)).Should().ContainSingle().Which.Should().NotBeNull().And.BeEmpty();
        (await ReadOptional(1)).Should().ContainSingle().Which.Should().BeNull();
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task NativeBatchReusesDurationProjectionsAndDistinguishesZeroFromNull()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using (var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_durations (
                id INTEGER PRIMARY KEY, duration INTERVAL NOT NULL, optional_duration INTERVAL
            );
            INSERT INTO batch_cache_419_durations VALUES
                (1, INTERVAL '1.234567 seconds', NULL),
                (2, INTERVAL '-51 hours', INTERVAL '0 seconds');
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        async Task<(TimeSpan Duration, TimeSpan? Optional)> ReadBoth(int id)
        {
            var rows = await context.CreateBatchBuilder()
                .Query(context.From<DurationRow>().Where(row => row.Id == id).Select(row => new { row.Duration, row.Optional }))
                .ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Duration, row.Optional);
        }

        (await ReadBoth(1)).Should().Be((TimeSpan.FromTicks(12_345_670), (TimeSpan?)null));
        var templates = context.BatchReadTemplateHits;
        (await ReadBoth(2)).Should().Be((TimeSpan.FromHours(-51), (TimeSpan?)TimeSpan.Zero));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        Task<List<TimeSpan?>> ReadOptional(int id) => context.CreateBatchBuilder()
            .Query(context.From<DurationRow>().Where(row => row.Id == id).Select(row => row.Optional))
            .ToListAsync(token);
        (await ReadOptional(2)).Should().Equal(TimeSpan.Zero);
        (await ReadOptional(1)).Should().Equal(new TimeSpan?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public async Task NativeBatchReusesLiteralNullPredicatesOnTextAndDecimalColumns()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.Seed(context);
        var token = TestContext.Current.CancellationToken;
        Task<List<int>> Run(int minimum) => context.CreateBatchBuilder()
            .Query(BatchCacheMappedProjection.ReadIdsWithMissingValues(context, minimum)).ToListAsync(token);

        (await Run(2)).Should().Equal(2);
        var templates = context.BatchReadTemplateHits;
        await using (var update = context.CreateCommand("UPDATE batch_cache_419_projection SET label = 'second' WHERE id = 2"))
        {
            await update.ExecuteNonQueryAsync(token);
        }

        (await Run(1)).Should().Equal(1);
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchRebindsDirectAndNegatedDecimalComparisons()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.Seed(context);
        Task<BatchResult> Run(decimal minimum) => context.CreateBatchBuilder()
            .AddQuery(BatchCacheMappedProjection.ReadIdsByAmount(context, minimum))
            .AddQuery(BatchCacheMappedProjection.ReadIdsByAmount(context, minimum, negated: true))
            .ExecuteAsync(TestContext.Current.CancellationToken);

        var first = await Run(12.500m);
        first.Read<int>().Should().BeEquivalentTo(new[] { 1, 2 });
        first.Read<int>().Should().BeEquivalentTo(new[] { 1, 2 });
        var templates = context.BatchReadTemplateHits;

        var second = await Run(28.25m);
        second.Read<int>().Should().Equal(2);
        second.Read<int>().Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchRebindsDecimalPredicatesInBothMutations()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.SeedMutationRows(context);
        var token = TestContext.Current.CancellationToken;

        var first = await BatchCacheMappedProjection.MutateAndReadIds(context, 12.500m, 10, 40.500m).ToListAsync(token);
        first.Should().Equal(2, 4, 10);
        var updates = context.BatchUpdateTemplateHits;
        var deletes = context.BatchDeleteTemplateHits;

        var second = await BatchCacheMappedProjection.MutateAndReadIds(context, 28.25m, 20, 51.25m).ToListAsync(token);
        second.Should().Equal(10, 20);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchDeleteTemplateHits.Should().Be(deletes + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
        BatchCacheMappedProjection.ReadIds(context).ToList().Should().Equal(10, 20);
    }

    [Fact]
    public async Task NativeBatchRebindsWrittenDecimalAmountsOnReuse()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.Seed(context);
        var token = TestContext.Current.CancellationToken;

        var first = await BatchCacheMappedProjection.WriteAmounts(context, 3, [40.500m, 51.2500m], 1, 13.750m).ToListAsync(token);
        first.Should().Equal(13.75m, 28.25m, 40.5m, 51.25m);
        var inserts = context.BatchInsertTemplateHits;
        var updates = context.BatchUpdateTemplateHits;

        var second = await BatchCacheMappedProjection.WriteAmounts(context, 5, [62.75m, 73.5m], 2, 29.5m).ToListAsync(token);
        second.Should().Equal(13.75m, 29.5m, 40.5m, 51.25m, 62.75m, 73.5m);
        context.BatchInsertTemplateHits.Should().Be(inserts + 1);
        context.BatchUpdateTemplateHits.Should().Be(updates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesBothScalarDecimalProjectionsWithCurrentValuesAndNulls()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        BatchCacheMappedProjection.Seed(context);
        Task<BatchResult> Run(int id) => context.CreateBatchBuilder()
            .AddQuery(BatchCacheMappedProjection.ReadAmount(context, id))
            .AddQuery(BatchCacheMappedProjection.ReadRebate(context, id))
            .ExecuteAsync(TestContext.Current.CancellationToken);

        var cold = await Run(1);
        cold.Read<decimal>().Should().Equal(12.50m);
        cold.Read<decimal?>().Should().ContainSingle().Which.Should().BeNull();
        var templates = context.BatchReadTemplateHits;

        var warm = await Run(2);
        warm.Read<decimal>().Should().Equal(28.25m);
        warm.Read<decimal?>().Should().Equal((decimal?)2.50m);
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesTheFlatTempConsumerWithCurrentRows()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = id * 10"))
        {
            update.ExecuteNonQuery();
        }

        const string table = "batch_cache_419_flat_temp";
        var token = TestContext.Current.CancellationToken;
        async Task<(int Key, int Points)> Run(int id)
        {
            var producer = context.From<Row>().Where(row => row.Id == id)
                .Select(row => new { id = row.Id, score = row.Score });
            var consumer = context.From(table).Where(row => row.GetInt32("id") == id)
                .Select(row => new { Key = row.GetInt32("id"), Points = row.GetInt32("score") });
            var rows = await context.CreateBatchBuilder().CreateTempTable(table, producer)
                .Query(consumer).ToListAsync(token);
            var row = rows.Should().ContainSingle().Which;
            return (row.Key, row.Points);
        }

        (await Run(1)).Should().Be((1, 10));
        context.BatchScopedReadTemplateHits.Should().Be(0);
        using (var drop = context.CreateCommand("DROP TABLE pg_temp.batch_cache_419_flat_temp"))
        {
            drop.ExecuteNonQuery();
        }

        (await Run(2)).Should().Be((2, 20));
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public Task QualifiedPublicReadReusesItsTemplateBesideATempTableWithTheSameName()
        => ExerciseQualifiedSchemaRead<PublicSchema>("public", createSchema: false);

    [Fact]
    public Task QualifiedApplicationSchemaReadReusesItsTemplateBesideATempTableWithTheSameName()
        => ExerciseQualifiedSchemaRead<ApplicationSchema>("nextorm_419_app", createSchema: true);

    private static async Task ExerciseQualifiedSchemaRead<TSchema>(string schema, bool createSchema)
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        await using var transaction = await ((ITransactionManager)context).BeginTransactionAsync(token);
        if (createSchema)
        {
            await using var schemaCommand = context.CreateCommand($"CREATE SCHEMA {schema}");
            await schemaCommand.ExecuteNonQueryAsync(token);
        }

        const string table = "batch_cache_419_shadow";
        await using (var setup = context.CreateCommand($"""
            CREATE TABLE {schema}.{table} (id integer PRIMARY KEY, score integer NOT NULL);
            INSERT INTO {schema}.{table} VALUES (1, 10), (2, 20);
            UPDATE pg_temp.batch_cache_419 SET score = id * 100;
            """))
        {
            await setup.ExecuteNonQueryAsync(token);
        }

        Task<BatchResult> Run(int tempId, int persistedId, bool movePersistedRead = false)
        {
            var source = context.From<Row>().Where(row => row.Id == tempId).Select(row => new { id = row.Id, score = row.Score });
            var batch = context.CreateBatchBuilder().CreateTempTable(table, source);
            var persisted = context.From<ShadowRow<TSchema>>(configEntity: mapping => mapping.Schema(schema))
                .Where(row => row.Id == persistedId).Select(row => row.Score);
            var temporary = context.From(table).Where(row => row.GetInt32("id") == tempId);
            return movePersistedRead
                ? batch.AddQuery(persisted).AddQuery(temporary.Select(row => row.GetInt32("score") + 1)).ExecuteAsync(token)
                : batch.AddQuery(temporary.Select(row => row.GetInt32("score"))).AddQuery(persisted).ExecuteAsync(token);
        }

        await using var dropTemp = context.CreateCommand($"DROP TABLE pg_temp.{table}");
        var cold = await Run(1, 2);
        cold.Read<int>().Should().Equal(100);
        cold.Read<int>().Should().Equal(20);
        var independent = context.BatchReadTemplateHits;
        context.BatchScopedReadTemplateHits.Should().Be(0);
        await dropTemp.ExecuteNonQueryAsync(token);

        var warm = await Run(2, 1);
        warm.Read<int>().Should().Equal(200);
        warm.Read<int>().Should().Equal(10);
        context.BatchReadTemplateHits.Should().Be(independent + 1);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
        await dropTemp.ExecuteNonQueryAsync(token);

        await using (var update = context.CreateCommand($"UPDATE {schema}.{table} SET score = 25 WHERE id = 2"))
        {
            await update.ExecuteNonQueryAsync(token);
        }
        var moved = await Run(1, 2, movePersistedRead: true);
        moved.Read<int>().Should().Equal(25);
        moved.Read<int>().Should().Equal(101);
        context.BatchReadTemplateHits.Should().Be(independent + 2);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
        await transaction.RollbackAsync(token);
        await using var cleanup = context.GetConnection().CreateCommand();
        cleanup.CommandText = $"""
            SELECT to_regclass('{schema}.{table}') IS NULL
               AND to_regclass('pg_temp.{table}') IS NULL;
            """;
        (await cleanup.ExecuteScalarAsync(token)).Should().Be(true);
        if (createSchema)
        {
            cleanup.CommandText = $"SELECT to_regnamespace('{schema}') IS NULL";
            (await cleanup.ExecuteScalarAsync(token)).Should().Be(true);
        }
    }

    [Fact]
    public async Task QualifiedPgTempReadHasNoStandaloneTemplate()
    {
        using var context = OpenDatabase();
        var token = TestContext.Current.CancellationToken;
        const string table = "batch_cache_419_shadow";
        Task<List<int>> Run(int id)
        {
            var source = context.From<Row>().Where(row => row.Id == id).Select(row => new { id = row.Id, score = row.Score });
            return context.CreateBatchBuilder().CreateTempTable(table, source)
                .Query(context.From<ShadowRow<TemporarySchema>>(configEntity: static mapping => mapping.Schema("pg_temp"))
                    .Where(row => row.Id == id).Select(row => row.Id))
                .ToListAsync(token);
        }

        (await Run(1)).Should().Equal(1);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        await using (var drop = context.CreateCommand($"DROP TABLE pg_temp.{table}"))
        {
            await drop.ExecuteNonQueryAsync(token);
        }

        (await Run(2)).Should().Equal(2);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchReusesTheDeferredViewReadAndExecutesCleanup()
    {
        using var context = OpenDatabase();
        var connection = context.GetConnection();
        connection.CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();

        var view = context.From<Row>().Select(row => new { id = row.Id, score = row.Score }).AsTempView();
        var token = TestContext.Current.CancellationToken;
        Task<List<int>> Run(int id) => context.CreateBatchBuilder()
            .Query(context.From(view).Where(row => row.GetInt32("id") == id).Select(row => row.GetInt32("id")))
            .ToListAsync(token);
        await using var probe = context.CreateCommand(
            "SELECT count(*) FROM pg_class WHERE relnamespace = pg_my_temp_schema() AND relkind = 'v'");

        (await Run(1)).Should().Equal(1);
        (await probe.ExecuteScalarAsync(token)).Should().Be(0L);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        (await Run(2)).Should().Equal(2);
        (await probe.ExecuteScalarAsync(token)).Should().Be(0L);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchRebuildsTheDeferredTableWithCurrentBindings()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        using (var update = context.CreateCommand("UPDATE batch_cache_419 SET score = id * 10"))
        {
            update.ExecuteNonQuery();
        }

        var id = 1;
        var table = context.From<Row>().Where(row => row.Id == id)
            .Select(row => new { id = row.Id, score = row.Score }).AsTempTable();
        var token = TestContext.Current.CancellationToken;
        Task<List<int>> Run(int current) => context.CreateBatchBuilder()
            .Query(context.From(table).Where(row => row.GetInt32("id") == current).Select(row => row.GetInt32("score")))
            .ToListAsync(token);

        (await Run(1)).Should().Equal(10);
        context.BatchScopedReadTemplateHits.Should().Be(0);
        id = 2;
        (await Run(2)).Should().Equal(20);
        context.BatchScopedReadTemplateHits.Should().Be(1);
        context.BatchReadTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
    }

    [Fact]
    public async Task NativeBatchIsReusedBeforeDuringAndAfterATransaction()
    {
        using var context = OpenDatabase();
        context.GetConnection().CanCreateBatch.Should().BeTrue();
        context.Dialect.BatchUsesJoinedCommand.Should().BeFalse();
        var token = TestContext.Current.CancellationToken;
        var transactions = (ITransactionManager)context;
        Task<List<int>> InsertAndRead(int id) => context.CreateBatchBuilder()
            .Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, id))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id)).ToListAsync(token);

        (await InsertAndRead(3)).Should().Equal(1, 2, 3);
        await using (var transaction = await transactions.BeginTransactionAsync(token))
        {
            (await InsertAndRead(4)).Should().Equal(1, 2, 3, 4);
            context.BatchExecutableCacheHits.Should().Be(1);
            await transaction.RollbackAsync(token);
        }

        (await InsertAndRead(5)).Should().Equal(1, 2, 3, 5);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    private static DataContext OpenDatabase()
    {
        var provider = PostgresTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        return SeedDatabase((DataContext)provider.CreateContext());
    }

    private static DataContext SeedDatabase(DataContext context)
    {
        try
        {
            context.EnsureConnectionOpen();
            using var setup = context.CreateCommand("""
                CREATE TEMP TABLE batch_cache_419 (id INTEGER PRIMARY KEY, score INTEGER NOT NULL DEFAULT 0);
                INSERT INTO batch_cache_419 (id) VALUES (1), (2);
                """);
            setup.ExecuteNonQuery();
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static Task<BatchResult> Run(DataContext context, int first, int second, int insertCount)
        => context.CreateBatchBuilder().Insert(context.CreateInsertBuilder<Row>().Values(row => row.Id, Enumerable.Range(second, insertCount)))
            .AddQuery(Read(context, first)).AddQuery(Read(context, second))
            .ExecuteAsync(TestContext.Current.CancellationToken);

    private static QueryCommand<int> Read(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Id);

    // Observe construction at the provider boundary while executing real Npgsql batches.
    private sealed class BatchTrackingConnection(NpgsqlConnection database) : DbConnection
    {
        internal int BatchesCreated { get; private set; }
        internal DbBatch? LastBatch { get; private set; }

        [AllowNull]
        public override string ConnectionString
        {
            get => database.ConnectionString;
            set => database.ConnectionString = value;
        }

        public override string Database => database.Database;
        public override string DataSource => database.DataSource;
        public override string ServerVersion => database.ServerVersion;
        public override ConnectionState State => database.State;
        public override bool CanCreateBatch => database.CanCreateBatch;

        public override void ChangeDatabase(string databaseName) => database.ChangeDatabase(databaseName);
        public override void Close() => database.Close();
        public override void Open() => database.Open();
        public override Task OpenAsync(CancellationToken cancellationToken) => database.OpenAsync(cancellationToken);

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => database.BeginTransaction(isolationLevel);
        protected override DbCommand CreateDbCommand() => database.CreateCommand();

        protected override DbBatch CreateDbBatch()
        {
            BatchesCreated++;
            return LastBatch = database.CreateBatch();
        }
    }

    [Table("batch_cache_419_shadow")]
    private sealed class ShadowRow<TSchema>
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }
    }

    // Each schema uses its own CLR type because the default mapping is cached per type.
    private sealed class PublicSchema { }
    private sealed class ApplicationSchema { }
    private sealed class TemporarySchema { }

    private sealed record TimeProjection(TimeOnly RecordedTime, TimeOnly? OptionalTime);

    [Table("batch_cache_419_durations")]
    private sealed class DurationRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("duration")]
        public TimeSpan Duration { get; set; }

        [Column("optional_duration")]
        public TimeSpan? Optional { get; set; }
    }

    [Table("batch_cache_419_binary")]
    private sealed class BinaryRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("payload")]
        public byte[] Payload { get; set; } = [];

        [Column("optional_payload")]
        public byte[]? Optional { get; set; }
    }

    [Table("batch_cache_419_offsets")]
    private sealed class OffsetRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("recorded_at")]
        public DateTimeOffset Recorded { get; set; }

        [Column("optional_at")]
        public DateTimeOffset? Optional { get; set; }
    }

    [Table("batch_cache_419_guids")]
    private sealed class GuidRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("identifier")]
        public Guid Identifier { get; set; }

        [Column("optional_identifier")]
        public Guid? OptionalIdentifier { get; set; }
    }

    [Table("batch_cache_419")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }
    }
}

[Table("batch_cache_419_times")]
internal sealed class BatchCacheTimeRow
{
    [Column("id")]
    public int Id { get; set; }

    [Column("recorded_time")]
    public TimeOnly RecordedTime { get; set; }

    [Column("optional_time")]
    public TimeOnly? OptionalTime { get; set; }
}

internal static class BatchCacheFlags
{
    internal static void Seed(DataContext context)
    {
        using var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_flags (
                id INTEGER PRIMARY KEY, score INTEGER NOT NULL, active BOOLEAN NOT NULL, optional_active BOOLEAN
            );
            INSERT INTO batch_cache_419_flags VALUES (1, 0, TRUE, NULL), (2, 0, FALSE, FALSE),
                (3, 0, TRUE, TRUE), (4, 0, FALSE, TRUE);
            """);
        setup.ExecuteNonQuery();
    }

    internal static UpdateBuilder<Row> Update(DataContext context, bool active, int score)
    {
        var lastUpdatedId = 2;
        return context.CreateUpdateBuilder<Row>().Where(row => row.Active == active && row.Id <= lastUpdatedId).Set(row => row.Score, score);
    }

    internal static DeleteBuilder<Row> Delete(DataContext context, bool active)
    {
        var lastUpdatedId = 2;
        return context.CreateDeleteBuilder<Row>().Where(row => active != row.Active && row.Id > lastUpdatedId);
    }

    internal static QueryCommand<int> Scores(DataContext context)
        => context.From<Row>().OrderBy(row => row.Id).Select(row => row.Score);

    internal static QueryCommand<int> ReadId(DataContext context, bool active, bool negated = false)
    {
        var lastId = 2;
        var rows = context.From<Row>();
        return (negated
            ? rows.Where(row => active != row.Active && row.Id <= lastId)
            : rows.Where(row => row.Active == active && row.Id <= lastId))
            .Select(row => row.Id);
    }

    internal static QueryCommand<int> ReadInactiveId(DataContext context, int minimumId)
        => context.From<Row>().Where(row => !row.Active && row.Id >= minimumId).Select(row => row.Id);

    [Table("batch_cache_419_flags")]
    internal sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("active")]
        public bool Active { get; set; }

        [Column("optional_active")]
        public bool? OptionalActive { get; set; }
    }
}

internal static class BatchCacheTimestamps
{
    internal static void Seed(DataContext context)
    {
        using var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_timestamps (
                id INTEGER PRIMARY KEY, recorded_timestamp TIMESTAMP NOT NULL, optional_timestamp TIMESTAMP
            );
            INSERT INTO batch_cache_419_timestamps VALUES
                (1, '2026-01-02 03:04:05', NULL),
                (2, '2026-02-03 00:00:00', '2026-02-03 04:05:06');
            """);
        setup.ExecuteNonQuery();
    }

    [Table("batch_cache_419_timestamps")]
    internal sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("recorded_timestamp")]
        public DateTime Timestamp { get; set; }

        [Column("optional_timestamp")]
        public DateTime? OptionalTimestamp { get; set; }
    }
}

internal static class BatchCacheMappedProjection
{
    internal static void Seed(DataContext context)
    {
        using var setup = context.CreateCommand("""
            CREATE TEMP TABLE batch_cache_419_projection (
                id INTEGER PRIMARY KEY, label VARCHAR(40), amount DECIMAL(12,2) NOT NULL, rebate DECIMAL(12,2)
            );
            INSERT INTO batch_cache_419_projection VALUES (1, 'first', 12.50, NULL), (2, NULL, 28.25, 2.50);
            """);
        setup.ExecuteNonQuery();
    }

    internal static QueryCommand<Result> Read(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => new Result(row.Id, row.Label, row.Amount, row.Rebate));

    internal static QueryCommand<string?> ReadLabel(DataContext context, int id, bool computed)
    {
        var rows = context.From<Row>().Where(row => row.Id == id);
        return computed ? rows.Select<string?>(row => row.Label + "!") : rows.Select(row => row.Label);
    }

    internal static QueryCommand<decimal> ReadAmount(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Amount);

    internal static QueryCommand<decimal?> ReadRebate(DataContext context, int id)
        => context.From<Row>().Where(row => row.Id == id).Select(row => row.Rebate);

    internal static QueryCommand<int> ReadIdsByAmount(DataContext context, decimal minimum, bool negated = false)
    {
        var rows = context.From<Row>();
        return (negated ? rows.Where(row => !(minimum > row.Amount)) : rows.Where(row => row.Amount >= minimum))
            .Select(row => row.Id);
    }

    internal static QueryCommand<int> ReadIdsByRebate(DataContext context, decimal? rebate)
        => context.From<Row>().Where(row => row.Rebate == rebate).Select(row => row.Id);

    internal static QueryCommand<int> ReadIdsWithMissingValues(DataContext context, int minimum)
        => context.From<Row>().Where(row => row.Id >= minimum && (row.Label == null || !(row.Rebate != null)))
            .Select(row => row.Id);

    internal static QueryCommand<int> ReadIdsByAdjustedAmount(DataContext context, decimal minimum)
        => context.From<Row>().Where(row => row.Amount >= minimum + 5m).Select(row => row.Id);

    internal static void SeedMutationRows(DataContext context)
    {
        Seed(context);
        using var setup = context.CreateCommand("""
            INSERT INTO batch_cache_419_projection (id, amount) VALUES (3, 40.50), (4, 51.25);
            """);
        setup.ExecuteNonQuery();
    }

    internal static BatchQuery<int> MutateAndReadIds(DataContext context, decimal updatedAmount, int newId, decimal deletedAmount)
        => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>()
                .Where(row => row.Amount >= updatedAmount && updatedAmount >= row.Amount).Set(row => row.Id, newId))
            .Delete(context.CreateDeleteBuilder<Row>().Where(row => deletedAmount == row.Amount))
            .Query(ReadIds(context));

    internal static QueryCommand<int> ReadIds(DataContext context)
        => context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id);

    internal static BatchQuery<decimal> WriteAmounts(DataContext context, int firstId, decimal[] amounts, int updatedId, decimal newAmount)
        => context.CreateBatchBuilder()
            .Insert(context.CreateInsertBuilder<Row>()
                .Values(row => row.Id, Enumerable.Range(firstId, amounts.Length)).Values(row => row.Amount, amounts))
            .Update(context.CreateUpdateBuilder<Row>().Where(row => row.Id == updatedId).Set(row => row.Amount, newAmount))
            .Query(context.From<Row>().OrderBy(row => row.Id).Select(row => row.Amount));

    internal sealed record Result(int Id, string? Label, decimal Amount, decimal? Rebate);

    [Table("batch_cache_419_projection")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("amount")]
        public decimal Amount { get; set; }

        [Column("rebate")]
        public decimal? Rebate { get; set; }
    }
}

[Collection("MySql")]
public sealed class MySqlExplicitBatchExecutableCacheTests
{
    [Fact]
    public void UnsignedProjectionsReuseTemplatesWithoutNarrowingOrLosingNulls()
    {
        var provider = MySqlTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var context = (DataContext)provider.CreateContext();
        context.EnsureConnectionOpen();
        using (var setup = context.CreateCommand("""
            CREATE TEMPORARY TABLE batch_cache_419_unsigned (
                id INTEGER PRIMARY KEY, value32 INT UNSIGNED NOT NULL, value64 BIGINT UNSIGNED NOT NULL,
                optional32 INT UNSIGNED, optional64 BIGINT UNSIGNED
            );
            INSERT INTO batch_cache_419_unsigned VALUES
                (1, 0, 9223372036854775808, NULL, 0),
                (2, 4294967295, 18446744073709551615, 4294967295, NULL);
            """))
        {
            setup.ExecuteNonQuery();
        }

        List<UnsignedProjection> ReadValues(int id) => context.CreateBatchBuilder()
            .Query(context.From<UnsignedRow>().Where(row => row.Id == id)
                .Select(row => new UnsignedProjection(row.Value32, row.Value64, row.Optional32, row.Optional64)))
            .ToList();
        ReadValues(1).Should().Equal(new UnsignedProjection(0, 9_223_372_036_854_775_808UL, null, 0));
        var templates = context.BatchReadTemplateHits;
        ReadValues(2).Should().Equal(new UnsignedProjection(uint.MaxValue, ulong.MaxValue, uint.MaxValue, null));
        context.BatchReadTemplateHits.Should().Be(templates + 1);
        context.BatchExecutableCacheHits.Should().Be(1);

        List<ulong?> ReadOptional(int id) => context.CreateBatchBuilder()
            .Query(context.From<UnsignedRow>().Where(row => row.Id == id).Select(row => row.Optional64)).ToList();
        ReadOptional(1).Should().Equal(0UL);
        ReadOptional(2).Should().Equal(new ulong?[] { null });
        context.BatchReadTemplateHits.Should().Be(templates + 2);
        context.BatchExecutableCacheHits.Should().Be(2);
    }

    [Fact]
    public void ChangedLoweredLiteralCannotReuseTheOldExecutable()
    {
        var provider = MySqlTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var context = (DataContext)provider.CreateContext();
        context.EnsureConnectionOpen();
        using (var setup = context.CreateCommand("""
            CREATE TEMPORARY TABLE batch_cache_419_literal
                (id INTEGER PRIMARY KEY, label VARCHAR(40) CHARACTER SET utf8mb4 NOT NULL)
            """))
        {
            setup.ExecuteNonQuery();
        }

        BatchQuery<string> Build(int id, string label) => context.CreateBatchBuilder()
            .Insert(context.CreateInsertBuilder<Row>().Value(row => row.Id, id).Value(row => row.Label, label))
            .Query(context.From<Row>().Where(row => row.Id == id).Select(row => row.Label));

        const string first = "one";
        const string second = "two";
        Build(1, first).ToSql().Should().Contain("_utf8mb4 X'6f6e65'");
        Build(3, second).ToSql().Should().Contain("_utf8mb4 X'74776f'");

        Build(1, first).ToList().Should().Equal(first);
        Build(2, first).ToList().Should().Equal(first);
        context.BatchExecutableCacheHits.Should().Be(1);

        Build(3, second).ToList().Should().Equal(second);
        context.BatchExecutableCacheHits.Should().Be(1, "the new literal changes the executable SQL");
        Build(4, second).ToList().Should().Equal(second);
        context.BatchExecutableCacheHits.Should().Be(2);
        context.BatchInsertTemplateHits.Should().Be(0, "a text insert isn't eligible for an unspecialized L1 template");
    }

    [Fact]
    public void TextUpdateBypassesL1AndOnlyReusesL2ForTheSameLiteral()
    {
        var provider = MySqlTestProvider.Instance;
        Assert.SkipUnless(provider.IsAvailable, provider.SkipReason);
        using var context = (DataContext)provider.CreateContext();
        context.EnsureConnectionOpen();
        using (var setup = context.CreateCommand("""
            CREATE TEMPORARY TABLE batch_cache_419_literal
                (id INTEGER PRIMARY KEY, label VARCHAR(40) CHARACTER SET utf8mb4 NOT NULL);
            INSERT INTO batch_cache_419_literal (id, label) VALUES (1, 'old'), (2, 'old')
            """))
        {
            setup.ExecuteNonQuery();
        }

        BatchQuery<string> Build(int id, string label) => context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<Row>().Where(row => row.Id == id).Set(row => row.Label, label))
            .Query(context.From<Row>().Where(row => row.Id == id).Select(row => row.Label));

        Build(1, "one").ToList().Should().Equal("one");
        Build(2, "one").ToList().Should().Equal("one");
        context.BatchExecutableCacheHits.Should().Be(1);
        Build(1, "two").ToSql().Should().Contain("_utf8mb4 X'74776f'");
        Build(1, "two").ToList().Should().Equal("two");
        context.BatchUpdateTemplateHits.Should().Be(0);
        context.BatchExecutableCacheHits.Should().Be(1);
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Label).ToList().Should().Equal("two", "one");
    }

    private sealed record UnsignedProjection(uint Value32, ulong Value64, uint? Optional32, ulong? Optional64);

    [Table("batch_cache_419_unsigned")]
    private sealed class UnsignedRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("value32")]
        public uint Value32 { get; set; }

        [Column("value64")]
        public ulong Value64 { get; set; }

        [Column("optional32")]
        public uint? Optional32 { get; set; }

        [Column("optional64")]
        public ulong? Optional64 { get; set; }
    }

    [Table("batch_cache_419_literal")]
    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
