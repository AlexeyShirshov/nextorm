using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #537 (IR/C2) live SQLite evidence: the typed-operation forms the IR compiler now emits
/// directly (lifted nullable comparisons, string equality, negation, numeric casts and the
/// natural floating literal) execute over a real in-process SQLite database, and an aliased
/// join source keeps its typed column operands end to end.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqliteIrTypedOperationLiveTests : IDisposable
{
    private const string RowsTable = "st537_rows";
    private const string ItemsTable = "st537_items";

    public SqliteIrTypedOperationLiveTests() => QueryPlanStore.Clear();

    public void Dispose() => QueryPlanStore.Clear();

    private static SqliteConnection OpenSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                create table {RowsTable} (id integer not null primary key, name text null, amount integer null, score real null);
                insert into {RowsTable} (id, name, amount, score) values
                    (1, 'alpha', 10, 0.5),
                    (2, null, null, null),
                    (3, 'gamma', 5, 1.5),
                    (4, 'delta', 20, 2.5);
                create table {ItemsTable} (id integer not null primary key, row_id integer not null, qty integer null);
                insert into {ItemsTable} (id, row_id, qty) values
                    (100, 1, 2),
                    (101, 1, 3),
                    (102, 3, 4),
                    (103, 4, null);
                """;
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteDataContext CreateContext(SqliteConnection connection)
        => new(connection, new DataContextBuilder());

    [Fact]
    public void LiftedNullableAndStringEquality_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var liftedIds = ctx.From<St537Row>()
            .Where(r => r.Amount > 5)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        liftedIds.Should().Equal(new[] { 1, 4 });

        var namedIds = ctx.From<St537Row>()
            .Where(r => r.Name == "alpha")
            .Select(r => r.Id)
            .ToList();
        namedIds.Should().Equal(new[] { 1 });
    }

    [Fact]
    public void NegateCastAndNaturalLiteral_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var negated = ctx.From<St537Row>()
            .OrderBy(r => r.Id)
            .Select(r => -r.Id)
            .ToList();
        negated.Should().Equal(new[] { -1, -2, -3, -4 });

        var widened = ctx.From<St537Row>()
            .OrderBy(r => r.Id)
            .Select(r => (long)r.Id)
            .ToList();
        widened.Should().Equal(new long[] { 1, 2, 3, 4 });

        var scoredIds = ctx.From<St537Row>()
            .Where(r => r.Score > 1)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        scoredIds.Should().Equal(new[] { 3, 4 });
    }

    [Fact]
    public void CapturedSlotAndJoinAlias_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var threshold = 5;

        var capturedIds = ctx.From<St537Row>()
            .Where(r => r.Amount > threshold)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        capturedIds.Should().Equal(new[] { 1, 4 });

        threshold = 15;
        var raisedIds = ctx.From<St537Row>()
            .Where(r => r.Amount > threshold)
            .Select(r => r.Id)
            .ToList();
        raisedIds.Should().Equal(new[] { 4 });

        var joinedNames = ctx.From<St537Row>()
            .Join<St537Item>((row, item) => row.Id == item.RowId)
            .Where(p => p.Item2.Qty > 2)
            .OrderBy(p => p.Item2.Id)
            .Select(p => p.Item1.Name)
            .ToList();
        joinedNames.Should().Equal(new string?[] { "alpha", "gamma" });
    }

    [SqlTable("st537_rows")]
    public sealed class St537Row
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }

        [Column("score")]
        public double? Score { get; set; }
    }

    [SqlTable("st537_items")]
    public sealed class St537Item
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("row_id")]
        public int RowId { get; set; }

        [Column("qty")]
        public int? Qty { get; set; }
    }
}
