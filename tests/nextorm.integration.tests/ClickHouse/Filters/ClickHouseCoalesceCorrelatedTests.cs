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
/// Seed and distinguisher design (predicate: exists a child of this parent with
/// <c>(Amount ?? 0) &gt; Score</c>; global max coalesced amount = 25):
/// <code>
/// parent  score  children amounts   correlated   no-??      no-correlation
/// 624001    10   25, NULL          PASS (25)    PASS       PASS
/// 624002    20   15                FAIL         FAIL       PASS (25 &gt; 20)  &lt;-- distinguishes correlation removal
/// 624003    -5   NULL              PASS (0)     FAIL       PASS             &lt;-- distinguishes ?? removal
/// 624004    30   NULL              FAIL         FAIL       FAIL             (negative control)
/// </code>
/// Expected correlated+fallback result: {624001, 624003}. Removing <c>??</c> drops 624003
/// (NULL &gt; -5 is not true); removing the correlation adds 624002 (another parent's 25 &gt; 20).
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
            .Where(p => p.Id >= 624001 && p.Id <= 624004)
            .Where(p => SqlFunctions.Sql.exists(
                _ctx.From<Ch624CoalesceChild>().Where(c => c.ParentId == p.Id && (c.Amount ?? 0) > p.Score)))
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToList();

        ids.Should().Equal(new[] { 624001, 624003 },
            "624001 passes via its own 25 > 10; 624002 fails correlated (own max 15 <= 20) even though another parent's 25 would pass uncorrelated; 624003 passes only through the fallback (NULL -> 0 > -5); 624004 fails both ways (0 <= 30)");
    }

    [Fact]
    public void DirectFilter_WithCoalescedNullableColumn_ShouldSubstituteFallbackForNull()
    {
        var ids = _ctx.From<Ch624CoalesceChild>()
            .Where(c => (c.Amount ?? 0) > -1)
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .ToList();

        ids.Should().Equal(new[] { 624101, 624102, 624103, 624104, 624105 },
            "every row passes only through the fallback: the NULL amounts coalesce to 0, which is > -1; without ?? the NULL rows would be excluded");
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_coalesce_child");
        Execute("drop table if exists ch624_coalesce_parent");
        Execute("create table ch624_coalesce_parent (id Int32, score Int32) engine = Memory");
        Execute("create table ch624_coalesce_child (id Int32, parent_id Int32, amount Nullable(Int32)) engine = Memory");
        Execute("insert into ch624_coalesce_parent (id, score) values (624001, 10), (624002, 20), (624003, -5), (624004, 30)");
        Execute("insert into ch624_coalesce_child (id, parent_id, amount) values " +
            "(624101, 624001, 25), (624102, 624001, null), (624103, 624002, 15), (624104, 624003, null), (624105, 624004, null)");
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
