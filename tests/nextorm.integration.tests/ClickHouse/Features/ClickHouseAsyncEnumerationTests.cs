using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// QEX-003-CH (issue #624): asynchronous enumeration with <c>ToAsyncEnumerable</c> against a real
/// ClickHouse server. ClickHouse does not derive <see cref="CommonTestSuite"/> (only its dedicated
/// prepared-command suite runs there), so the streaming shape from
/// CommonTestSuite.SqlCommand.cs is re-pinned here over its own Memory-engine table.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseAsyncEnumerationTests : IDisposable
{
    private readonly IDataContext _ctx;

    public ClickHouseAsyncEnumerationTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public async Task ToAsyncEnumerable_ShouldStreamEveryRowInOrder()
    {
        var ids = new List<int>();
        await foreach (var row in _ctx.From<Ch624StreamRow>()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id })
            .ToAsyncEnumerable(TestContext.Current.CancellationToken))
        {
            ids.Add(row.Id);
        }

        ids.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task ToAsyncEnumerableCount_ShouldCountEveryRow()
    {
        var count = await _ctx.From<Ch624StreamRow>()
            .Select(x => new { x.Id })
            .ToAsyncEnumerable(TestContext.Current.CancellationToken)
            .CountAsync(TestContext.Current.CancellationToken);

        count.Should().Be(3);
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_stream");
        Execute("create table ch624_stream (id Int32, name Nullable(String)) engine = Memory");
        Execute("insert into ch624_stream (id, name) values (1, 'one'), (2, 'two'), (3, 'three')");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("ch624_stream")]
internal sealed class Ch624StreamRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}
