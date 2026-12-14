using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #534 (IR/B) live SQLite evidence: a reused prepared IR (and its cached plan) follows the current
/// nested/CTE dependencies — IN-length and NULL-layout changes invalidate the dependent form and a
/// value-only change binds fresh data. Every fact executes against a real SQLite database and asserts
/// the returned rows, so a stale reused shape surfaces as a wrong row set rather than a silent hit.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqlitePreparedIrReuseLiveTests : IDisposable
{
    private const string RowsTable = "pir534_rows";

    public SqlitePreparedIrReuseLiveTests() => QueryPlanStore.Clear();

    public void Dispose() => QueryPlanStore.Clear();

    private static SqliteConnection OpenSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                create table {RowsTable} (id integer not null primary key, a int null, b int null);
                insert into {RowsTable} (id, a, b) values (1, 1, null), (2, null, 2), (3, 2, null);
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
    public void NestedSubquery_InLengthGrow_ShouldInvalidateAndReturnNewRows()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var ids = new List<int> { 1 };
        var inner = ctx.From<PirRow>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
        var query = ctx.From(inner).Select(t => t.Id);

        query.ToList().OrderBy(x => x).Should().Equal(1);

        ids.Add(2);
        query.ToList().OrderBy(x => x).Should().Equal(1, 2);

        ids.Add(3);
        query.ToList().OrderBy(x => x).Should().Equal(1, 2, 3);

        ids.Clear();
        ids.Add(2);
        query.ToList().OrderBy(x => x).Should().Equal(new[] { 2 },
            "the shrunk nested IN list must also re-key the dependent form");
    }

    [Fact]
    public void CteBody_InLengthGrow_ShouldInvalidateAndReturnNewRows()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var ids = new List<int> { 1 };
        var body = ctx.From<PirRow>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
        var query = ctx.With("recent", body)
            .From("recent")
            .Select(t => t["id"].AsInt);

        query.ToList().OrderBy(x => x).Should().Equal(1);

        ids.Add(3);
        query.ToList().OrderBy(x => x).Should().Equal(1, 3);
    }

    [Fact]
    public void NestedSubquery_TupleNullLayoutChange_ShouldInvalidateAndReturnNewRows()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var tuples = new List<(int?, int?)> { (1, null), (null, 2) };
        var inner = ctx.From<PirRow>()
            .Where(x => tuples.Contains(new ValueTuple<int?, int?>(x.A, x.B)))
            .Select(x => new { x.Id });
        var query = ctx.From(inner).Select(t => t.Id);

        query.ToList().OrderBy(x => x).Should().Equal(1, 2);

        // Same arity and row count; the NULL moved between the tuple cells (and rows), so the
        // dependent form must not be applied unchanged.
        tuples = [(null, 1), (2, null)];
        query.ToList().OrderBy(x => x).Should().Equal(3);
    }

    [Fact]
    public void NestedValueChange_ShouldRebindFreshWithoutReusingStaleData()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var threshold = 1;
        var inner = ctx.From<PirRow>().Where(x => x.Id > threshold).Select(x => new { x.Id });
        var query = ctx.From(inner).Select(t => t.Id);

        query.ToList().OrderBy(x => x).Should().Equal(2, 3);

        threshold = 100;
        query.ToList().Should().BeEmpty("the nested captured scalar change must bind fresh");

        threshold = 0;
        query.ToList().OrderBy(x => x).Should().Equal(new[] { 1, 2, 3 },
            "the earlier binding must not linger after changing the ordinary value again");
    }

    [Fact]
    public void NestedSubquery_InValuesSameShapeValueChange_ShouldRebindFresh()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var ids = new List<int> { 1 };
        var inner = ctx.From<PirRow>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
        var query = ctx.From(inner).Select(t => t.Id);

        query.ToList().Should().Equal(1);

        ids[0] = 3;
        query.ToList().Should().Equal(new[] { 3 }, "same-shape captured list values must bind fresh");
    }

    [Fact]
    public void CteBody_StructureChange_ShouldInvalidateDependentForm()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var body = ctx.From<PirRow>().OrderBy(x => x.Id).Select(x => new { x.Id });
        var query = ctx.With("recent", body)
            .From("recent")
            .Select(t => t["id"].AsInt);

        query.ToList().OrderBy(x => x).Should().Equal(1, 2, 3);

        body.Paging = new Paging { Limit = 1 };
        query.ToList().OrderBy(x => x).Should().Equal(new[] { 1 },
            "a structural change in the CTE body must invalidate the parent's dependent form");
    }

    [SqlTable(RowsTable)]
    public sealed class PirRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("a")]
        public int? A { get; set; }

        [Column("b")]
        public int? B { get; set; }
    }
}
