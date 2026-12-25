using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QEX-001/002/003-MARIADB (issue #622): prepared typed commands and the buffered/streaming
/// async terminals on MariaDB itself. MariaDB has no <see cref="CommonTestSuite"/>-based class,
/// so these terminals are pinned here over a class-owned table instead of inherited evidence.
/// </summary>
public sealed class MariaDbQueryExecutionIntegrationTests : IDisposable
{
    private readonly MariaDbDataContext _ctx;

    public MariaDbQueryExecutionIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void PreparedTypedCommand_RepeatedExecutionWithExplicitParameters_ReturnsBoundRows()
    {
        var query = _ctx.From<Qex622Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id);
        var prepared = query.PrepareBuffered(cancellationToken: TestContext.Current.CancellationToken);

        prepared.ToList(_ctx, new object?[] { 2 }).Should().Equal(2);
        // The same prepared command rebinds its explicit parameter on each execution.
        prepared.ToList(_ctx, new object?[] { 4 }).Should().Equal(4);
        prepared.ToList(_ctx, new object?[] { 2 }).Should().Equal(2);
    }

    [Fact]
    public async Task BufferedRead_ToListAsync_ReturnsFilteredRows()
    {
        var rows = await _ctx.From<Qex622Row>()
            .Where(x => x.Id > 2)
            .Select(x => new { x.Id, x.Label })
            .ToListAsync();

        rows.Select(r => r.Id).OrderBy(x => x).Should().Equal(3, 4);
        rows.OrderBy(r => r.Id).Select(r => r.Label).Should().Equal("r3", "r4");
    }

    [Fact]
    public async Task AsyncEnumeration_ToAsyncEnumerable_YieldsFilteredRows()
    {
        var ids = new List<int>();
        await foreach (var id in _ctx.From<Qex622Row>()
            .Where(x => x.Id >= 2)
            .Select(x => x.Id)
            .ToAsyncEnumerable())
        {
            ids.Add(id);
        }

        ids.OrderBy(x => x).Should().Equal(2, 3, 4);
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qex_rows");
        Execute("create table q622_qex_rows (id int not null primary key, label varchar(50) null)");
        Execute("insert into q622_qex_rows (id, label) values (1, 'r1'), (2, 'r2'), (3, 'r3'), (4, 'r4')");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qex_rows")]
internal sealed class Qex622Row
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("label")]
    public string? Label { get; set; }
}
