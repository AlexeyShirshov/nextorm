using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// DMP-002-CH (issue #624): renaming a source field in metadata against a real ClickHouse server —
/// CLR properties are bound through <see cref="ColumnAttribute"/> names that differ from the
/// property names, for both materialization and filtering. ClickHouse does not derive
/// <see cref="CommonTestSuite"/>, so the renamed-column shape is pinned here over its own
/// Memory-engine table.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseRenamedColumnTests : IDisposable
{
    private readonly IDataContext _ctx;

    public ClickHouseRenamedColumnTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void RenamedSourceFields_ShouldMaterializeAndFilterThroughMetadataNames()
    {
        var rows = _ctx.From<Ch624RenamedRow>()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Label, x.Amount })
            .ToList();

        rows.Should().BeEquivalentTo(
            [
                new { Label = "alpha", Amount = (int?)10 },
                new { Label = "beta", Amount = (int?)20 },
            ],
            "the CLR properties must bind through their renamed source fields src_label/src_amount");

        var filtered = _ctx.From<Ch624RenamedRow>()
            .Where(x => x.Amount > 15)
            .Select(x => x.Label)
            .ToList();

        filtered.Should().Equal(new[] { "beta" }, "the filter must resolve the renamed source field too");
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_renamed");
        Execute("create table ch624_renamed (id Int32, src_label Nullable(String), src_amount Nullable(Int32)) engine = Memory");
        Execute("insert into ch624_renamed (id, src_label, src_amount) values (1, 'alpha', 10), (2, 'beta', 20)");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("ch624_renamed")]
internal sealed class Ch624RenamedRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("src_label")]
    public string? Label { get; set; }

    [Column("src_amount")]
    public int? Amount { get; set; }
}
