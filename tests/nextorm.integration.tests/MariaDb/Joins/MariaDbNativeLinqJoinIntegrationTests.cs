using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QLN-003-MARIADB (issue #622): LINQ <c>Join</c> on keys from two mapped sources, pinned
/// against a real MariaDB server over class-owned tables. The four-argument native join keeps
/// both source predicates, mirroring the SQLite native-queryable shape.
/// </summary>
public sealed class MariaDbNativeLinqJoinIntegrationTests : IDisposable
{
    private readonly MariaDbDataContext _ctx;

    public MariaDbNativeLinqJoinIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void LinqJoinFourArg_OnMappedSources_KeepsBothSourcePredicates()
    {
        var parents = _ctx.From<Qln622JoinParent>().AsQueryable().Where(p => p.Id <= 2);
        var children = _ctx.From<Qln622JoinChild>().AsQueryable().Where(c => c.Id >= 11);

        var rows = parents
            .Join(children, p => p.Id, c => c.ParentId, (p, c) => new { ParentId = p.Id, ChildId = c.Id, c.Value })
            .ToList();

        rows.OrderBy(r => r.ChildId).Select(r => (r.ParentId, r.ChildId, r.Value))
            .Should().Equal((1, 11, "c2"), (2, 12, "c3"));
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qln_child");
        Execute("drop table if exists q622_qln_parent");
        Execute("create table q622_qln_parent (id int not null primary key, label varchar(50) null)");
        Execute("create table q622_qln_child (id int not null primary key, parent_id int not null, value varchar(50) null)");
        Execute("insert into q622_qln_parent (id, label) values (1, 'p1'), (2, 'p2'), (3, 'p3')");
        Execute("insert into q622_qln_child (id, parent_id, value) values (10, 1, 'c1'), (11, 1, 'c2'), (12, 2, 'c3'), (13, 99, 'c9')");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qln_parent")]
internal sealed class Qln622JoinParent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("label")]
    public string? Label { get; set; }
}

[SqlTable("q622_qln_child")]
internal sealed class Qln622JoinChild
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("value")]
    public string? Value { get; set; }
}
