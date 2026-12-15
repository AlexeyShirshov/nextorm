using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #535 (IR/C) live SQLite evidence: a fresh joined/grouped/having/ordered query prepares and executes
/// over a real database, and reusing its current IR with a changed captured collection returns the
/// current rows while performing zero source-expression-tree visits.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqliteIrSingleTraversalLiveTests : IDisposable
{
    private const string RowsTable = "st535_rows";

    public SqliteIrSingleTraversalLiveTests() => QueryPlanStore.Clear();

    public void Dispose() => QueryPlanStore.Clear();

    private static SqliteConnection OpenSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                create table {RowsTable} (id integer not null primary key, name text not null);
                insert into {RowsTable} (id, name) values (1, 'a'), (2, 'b'), (3, 'b'), (4, 'c');
                create table st535_items (id integer not null primary key, parent_id integer not null);
                insert into st535_items (id, parent_id) values (10, 1), (20, 2), (30, 99);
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
    public void FreshJoinGroupHavingOrder_ShouldExecuteAndReuseWithoutTreeReads()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var ids = new List<int> { 1, 2, 3 };

        var query = ctx.From<St535Row>()
            .Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.Name)
            .Select(x => x.Name);

        query.ToList().Should().Equal("a", "b", "b");
        query.IsPrepared.Should().BeTrue();
        query.Prep!.Analysis.Should().NotBeNull();

        ids.Clear();
        ids.Add(4);
        var visits = new List<QueryIrDiagnostics.ExpressionVisit>();
        List<string> names;
        using (QueryIrDiagnostics.ObserveExpressionVisits(visits.Add))
            names = query.ToList();

        visits.Should().BeEmpty("reusing the current IR reads no source expression node");
        names.Should().Equal("c");

        var joined = ctx.From<St535Row>()
            .Join<St535Row>((a, b) => a.Name == b.Name && a.Id < b.Id)
            .GroupBy(p => p.Item1.Name)
            .Having(p => SqlFunctions.Sql.count() > 0)
            .OrderBy(p => p.Item1.Name)
            .Select(p => new St535GroupRow { Name = p.Item1.Name, Cnt = SqlFunctions.Sql.count() });
        var grouped = joined.ToList();
        grouped.Should().ContainSingle();
        grouped[0].Name.Should().Be("b");
        grouped[0].Cnt.Should().BeGreaterThan(0);
    }

    [Fact]
    public void NavigationAndComputedColumns_ShouldPreserveOperatorsBindingsAndMissingRows()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        ctx.From<St535Row>();
        ctx.From<St535Item>(b => b.HasOne(x => x.Owner, x => x.ParentId));
        var adjustment = 3;
        var query = ctx.From<St535Item>()
            .Where(i => i.Owner!.Name != "b")
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                OwnerLabel = i.Owner!.Name,
                Sum = i.Id + i.ParentId,
                Diff = i.Id - i.ParentId,
                Computed = i.Id > 10 ? i.Id + adjustment : i.ParentId - adjustment,
                OwnerId = (int?)i.Owner!.Id ?? -1
            });
        var rows = query.ToList();
        rows.Select(x => x.Id).Should().Equal(10, 30);
        rows.Select(x => x.OwnerLabel).Should().Equal("a", null);
        rows.Select(x => x.Sum).Should().Equal(11, 129);
        rows.Select(x => x.Diff).Should().Equal(9, -69);
        rows.Select(x => x.OwnerId).Should().Equal(1, -1);
        rows.Select(x => x.Computed).Should().Equal(-2, 33);
        query.Joins.Should().ContainSingle();

        adjustment = 5;
        var visits = new List<QueryIrDiagnostics.ExpressionVisit>();
        using (QueryIrDiagnostics.ObserveExpressionVisits(visits.Add))
            query.ToList().Select(x => x.Computed).Should().Equal(-4, 35);
        visits.Should().BeEmpty();
    }

    [SqlTable("st535_items")]
    public sealed class St535Item
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("parent_id")] public int ParentId { get; set; }
        public St535Row? Owner { get; set; }
    }

    [SqlTable("st535_rows")]
    public sealed class St535Row
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;
    }

    public sealed class St535GroupRow
    {
        public string Name { get; set; } = string.Empty;

        public int Cnt { get; set; }
    }
}
