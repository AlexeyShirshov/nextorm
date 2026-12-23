using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Core.Repositories;

namespace NextORM.Integration.Tests;

/// <summary>
/// QLN-001-CH / QLN-002-CH / QLN-003-CH (issue #624): native LINQ roots against a real ClickHouse
/// server — <c>AsQueryable()</c> composition, an <see cref="IRepository{T}"/> used directly as the
/// query root, and a LINQ <c>Join</c> between two repository roots. Each case compares the candidate
/// root against its fluent/<c>Query().AsQueryable()</c> control over the same ClickHouse rows,
/// mirroring the SQLite NativeQueryableCompositionTests and RepositoryNativeQueryableTests shapes.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseNativeQueryableTests : IDisposable
{
    private readonly IDataContext _ctx;
    private readonly AppContext _app;

    public ClickHouseNativeQueryableTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
        _app = new AppContext(_ctx);
    }

    public void Dispose() => _ctx.Dispose();

    /// <summary>QLN-001-CH: <c>AsQueryable().Where().Select()</c> with a simple projection.
    /// The fluent source filter is permissive for the native predicate: <c>Amount &gt;= 50</c> keeps
    /// all three seeded orders (amounts 150/50/200), and the native
    /// <c>Queryable.Where(Id &lt;= 2)</c> is the only predicate that excludes id 3. If the native
    /// Where were ignored, the candidate would return ids {1,2,3} and both the control comparison
    /// and the exact expectations below would fail.</summary>
    [Fact]
    public void AsQueryableWhereThenSelect_ShouldMatchFluentControl()
    {
        var source = _ctx.From<Ch624Order>().Where(row => row.Amount >= 50);
        var root = source.AsQueryable();
        var query = Queryable.Select(Queryable.Where(root, row => row.Id <= 2), row => new { row.Id, Doubled = row.Amount * 2 });

        var actual = query.ToList().OrderBy(row => row.Id).ToList();
        var expected = source.Where(row => row.Id <= 2)
            .OrderBy(row => row.Id)
            .Select(row => new { row.Id, Doubled = row.Amount * 2 })
            .ToList();

        actual.Should().BeEquivalentTo(expected);
        actual.Select(row => row.Id).Should().Equal(1, 2);
        actual.Select(row => row.Doubled).Should().Equal(300, 100);
    }

    /// <summary>QLN-002-CH: <see cref="IRepository{T}"/> itself as the root of a simple LINQ query.</summary>
    [Fact]
    public void RepositoryRoot_ShouldMatchQueryAsQueryableControl()
    {
        var candidateQuery =
            from o in _app.Orders
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;

        var actual = candidateQuery.ToList();

        var controlQuery =
            from o in _app.Orders.Query().AsQueryable()
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;
        var expected = controlQuery.ToList();

        actual.Should().Equal(3, 1);
        expected.Should().Equal(3, 1);
    }

    /// <summary>QLN-003-CH: LINQ <c>Join</c> on keys of two mapped repository sources.</summary>
    [Fact]
    public void JoinBetweenRepositories_ShouldMatchControl()
    {
        var candidate =
            from o in _app.Orders
            join c in _app.Customers on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var actual = candidate.ToList();

        var control =
            from o in _app.Orders.Query().AsQueryable()
            join c in _app.Customers.Query().AsQueryable() on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var expected = control.ToList();

        actual.Should().BeEquivalentTo(expected);
        actual.Select(x => x.Id).Should().Equal(1, 2, 3);
        actual.Select(x => x.Name).Should().Equal("Ann", "Bob", "Ann");
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_order");
        Execute("drop table if exists ch624_customer");
        Execute("create table ch624_customer (id Int32, name Nullable(String)) engine = Memory");
        Execute("create table ch624_order (id Int32, customer_id Int32, amount Int32) engine = Memory");
        Execute("insert into ch624_customer (id, name) values (1, 'Ann'), (2, 'Bob')");
        Execute("insert into ch624_order (id, customer_id, amount) values (1, 1, 150), (2, 2, 50), (3, 1, 200)");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }

    private sealed class AppContext(IDataContext context) : RepositoryContext(context)
    {
        internal IRepository<Ch624Order> Orders => Repository<Ch624Order>();
        internal IRepository<Ch624Customer> Customers => Repository<Ch624Customer>();
    }
}

[SqlTable("ch624_order")]
internal sealed class Ch624Order
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("customer_id")]
    public int CustomerId { get; set; }

    [Column("amount")]
    public int Amount { get; set; }
}

[SqlTable("ch624_customer")]
internal sealed class Ch624Customer
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}
