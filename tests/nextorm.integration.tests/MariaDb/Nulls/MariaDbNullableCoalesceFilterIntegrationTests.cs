using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QCC-002-MARIADB (issue #622): a filter using <c>??</c> on a nullable property substitutes a
/// fallback for <c>null</c>. MariaDB has no <see cref="CommonTestSuite"/>-based class, so the
/// joined-child shape of the shared suite (<c>p.Item2.Boolean ?? false</c>) is re-pinned here
/// against a real MariaDB server over class-owned tables.
/// </summary>
public sealed class MariaDbNullableCoalesceFilterIntegrationTests : IDisposable
{
    private readonly MariaDbDataContext _ctx;

    public MariaDbNullableCoalesceFilterIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void FilterWithNullableCoalesce_OnJoinedChild_ReturnsOnlyTrueRows()
    {
        var rows = _ctx.From<Qcc622Parent>()
            .Join(_ctx.From<Qcc622Child>(), (p, c) => p.Id == c.ParentId)
            .Where(p => p.Item2.Flag ?? false)
            .Select(p => new { ParentId = p.Item1.Id, ChildId = p.Item2.Id })
            .ToList();

        // flag = 0 and flag IS NULL both fall back to false and are filtered out.
        rows.Select(r => r.ChildId).OrderBy(x => x).Should().Equal(10, 13);
        rows.OrderBy(r => r.ChildId).Select(r => r.ParentId).Should().Equal(1, 3);
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qcc_child");
        Execute("drop table if exists q622_qcc_parent");
        Execute("create table q622_qcc_parent (id int not null primary key, label varchar(50) null)");
        Execute("create table q622_qcc_child (id int not null primary key, parent_id int not null, flag tinyint(1) null, label varchar(50) null)");
        Execute("insert into q622_qcc_parent (id, label) values (1, 'p1'), (2, 'p2'), (3, 'p3')");
        Execute("insert into q622_qcc_child (id, parent_id, flag, label) values (10, 1, 1, 'c1'), (11, 1, 0, 'c2'), (12, 2, null, 'c3'), (13, 3, 1, 'c4')");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qcc_parent")]
internal sealed class Qcc622Parent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("label")]
    public string? Label { get; set; }
}

[SqlTable("q622_qcc_child")]
internal sealed class Qcc622Child
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("flag")]
    public bool? Flag { get; set; }

    [Column("label")]
    public string? Label { get; set; }
}
