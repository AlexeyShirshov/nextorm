using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #536 (IR/C1) live SQLite evidence: correlated subqueries (including nested lambdas), boxing
/// comparisons against query-expression nodes and nullable navigation comparisons prepare and execute
/// over a real in-process SQLite database.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqliteIrNodeNormalizationLiveTests : IDisposable
{
    private const string RowsTable = "st536_rows";
    private const string ItemsTable = "st536_items";

    public SqliteIrNodeNormalizationLiveTests() => QueryPlanStore.Clear();

    public void Dispose() => QueryPlanStore.Clear();

    private static SqliteConnection OpenSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                create table {RowsTable} (id integer not null primary key, name text null, amount integer null);
                insert into {RowsTable} (id, name, amount) values
                    (1, 'alpha', 10),
                    (2, null, null),
                    (3, 'gamma', 5),
                    (4, 'delta', 20);
                create table {ItemsTable} (id integer not null primary key, row_id integer not null, qty integer null);
                insert into {ItemsTable} (id, row_id, qty) values
                    (100, 1, 2),
                    (101, 1, 3),
                    (102, 2, 4),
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
    public void CorrelatedAnyAndNestedLambdas_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var anyIds = ctx.From<St536Row>()
            .Where(r => ctx.From<St536Item>().Where(i => i.RowId == r.Id).Any())
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        anyIds.Should().Equal(new[] { 1, 2, 4 });

        var nestedIds = ctx.From<St536Row>()
            .Where(outer => ctx.From<St536Row>()
                .Where(inner => ctx.From<St536Item>()
                    .Where(item => item.RowId == outer.Id && item.RowId == inner.Id)
                    .Any())
                .Any()
                && outer.Amount != null)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        nestedIds.Should().Equal(new[] { 1, 4 });
    }

    [Fact]
    public void BoxingComparison_QueryExpressionNode_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var equalIds = ctx.From<St536Row>()
            .Where(r => r.Id == ctx.From<St536Item>().Where(i => i.RowId == r.Id).Select(i => i.RowId).First())
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        equalIds.Should().Equal(new[] { 1, 2, 4 });

        var notEqualIds = ctx.From<St536Row>()
            .Where(r => r.Id != ctx.From<St536Item>().Where(i => i.RowId == r.Id).Select(i => i.Id).First())
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
        notEqualIds.Should().Equal(new[] { 1, 2, 4 });
    }

    [Fact]
    public void NullableNavigationComparison_ShouldExecuteOnSqlite()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        ctx.From<St536NavRow>();
        ctx.From<St536NavItem>(b => b.HasOne(i => i.Row, i => i.RowId));

        var itemIds = ctx.From<St536NavItem>()
            .Where(i => (int?)i.Row!.Amount > 5)
            .OrderBy(i => i.Id)
            .Select(i => i.Id)
            .ToList();
        itemIds.Should().Equal(new[] { 100, 101, 103 });
    }

    [SqlTable("st536_rows")]
    public sealed class St536Row
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [SqlTable("st536_items")]
    public sealed class St536Item
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("row_id")]
        public int RowId { get; set; }

        [Column("qty")]
        public int? Qty { get; set; }
    }

    [SqlTable("st536_rows")]
    public sealed class St536NavRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [SqlTable("st536_items")]
    public sealed class St536NavItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("row_id")]
        public int RowId { get; set; }

        public St536NavRow? Row { get; set; }
    }
}
