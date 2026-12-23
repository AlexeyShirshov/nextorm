using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// QCC-002-CH (issue #624): a filter using <c>??</c> on a nullable property, executed against a real
/// ClickHouse server. ClickHouse does not derive <see cref="CommonTestSuite"/>, so the correlated
/// coalesce shape is re-pinned here over its own Memory-engine tables, mirroring the SQLite
/// Cycle7CompositionTests correlated predicate (a nullable child amount compensated to 0 per parent).
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseCoalesceCorrelatedTests : IDisposable
{
    private readonly IDataContext _ctx;

    public ClickHouseCoalesceCorrelatedTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void CorrelatedPredicate_WithCoalescedNullableColumn_ShouldCompensateNullPerParent()
    {
        var ids = _ctx.From<Ch624CoalesceParent>()
            .Where(p => p.Id >= 624001 && p.Id <= 624003)
            .Where(p => SqlFunctions.Sql.exists(
                _ctx.From<Ch624CoalesceChild>().Where(c => c.ParentId == p.Id && (c.Amount ?? 0) > p.Score)))
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToList();

        ids.Should().Equal(new[] { 624001, 624002 },
            "15 > 10 and 25 > 20 match; the NULL amount is compensated to 0 and 624003 has no child at all");
    }

    [Fact]
    public void DirectFilter_WithCoalescedNullableColumn_ShouldSubstituteFallbackForNull()
    {
        var ids = _ctx.From<Ch624CoalesceChild>()
            .Where(c => (c.Amount ?? 0) > 10)
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .ToList();

        ids.Should().Equal(new[] { 624103, 624104 }, "the amount=15 and amount=25 children pass; the NULL amount is read as 0");
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_coalesce_child");
        Execute("drop table if exists ch624_coalesce_parent");
        Execute("create table ch624_coalesce_parent (id Int32, score Int32) engine = Memory");
        Execute("create table ch624_coalesce_child (id Int32, parent_id Int32, amount Nullable(Int32)) engine = Memory");
        Execute("insert into ch624_coalesce_parent (id, score) values (624001, 10), (624002, 20), (624003, 30)");
        Execute("insert into ch624_coalesce_child (id, parent_id, amount) values " +
            "(624101, 624001, 5), (624102, 624001, null), (624103, 624001, 15), (624104, 624002, 25)");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("ch624_coalesce_parent")]
internal sealed class Ch624CoalesceParent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("score")]
    public int Score { get; set; }
}

[SqlTable("ch624_coalesce_child")]
internal sealed class Ch624CoalesceChild
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("amount")]
    public int? Amount { get; set; }
}
