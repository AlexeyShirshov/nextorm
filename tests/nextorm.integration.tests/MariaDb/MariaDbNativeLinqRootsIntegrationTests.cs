using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QLN-001/002-MARIADB (issue #622): the two native LINQ roots on MariaDB itself —
/// <c>AsQueryable().Where().Select()</c> over a mapped source and <see cref="IRepository{T}"/>
/// as the source of a simple LINQ query. Adapted from the SQLite/PG shapes against a real
/// MariaDB server over a class-owned table.
/// </summary>
public sealed class MariaDbNativeLinqRootsIntegrationTests : IDisposable
{
    private sealed class AppContext(IDataContext context) : RepositoryContext(context)
    {
        internal IRepository<Qln622Order> Orders => Repository<Qln622Order>();
    }

    private readonly MariaDbDataContext _ctx;
    private readonly AppContext _app;

    public MariaDbNativeLinqRootsIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        _app = new AppContext(_ctx);
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void AsQueryableWhereSelect_OnMappedSource_ReturnsFilteredProjection()
    {
        var rows = _ctx.From<Qln622Order>()
            .AsQueryable()
            .Where(o => o.Amount > 100)
            .Select(o => new { o.Id, o.Amount })
            .ToList();

        rows.Select(r => r.Id).OrderBy(x => x).Should().Equal(1, 3);
        rows.OrderBy(r => r.Id).Select(r => r.Amount).Should().Equal(150, 200);
    }

    [Fact]
    public void RepositoryRoot_WhereSelect_ReturnsFilteredRows()
    {
        IQueryable<Qln622Order> root = _app.Orders;
        root.Should().NotBeNull("the repository itself is the native LINQ root");

        var rows = _app.Orders
            .Where(o => o.Amount > 100)
            .Select(o => o.Id)
            .ToList();

        rows.OrderBy(x => x).Should().Equal(1, 3);
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qln_orders");
        Execute("create table q622_qln_orders (id int not null primary key, customer_id int not null, amount int not null)");
        Execute("insert into q622_qln_orders (id, customer_id, amount) values (1, 1, 150), (2, 2, 50), (3, 1, 200)");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qln_orders")]
internal sealed class Qln622Order
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("customer_id")]
    public int CustomerId { get; set; }

    [Column("amount")]
    public int Amount { get; set; }
}
