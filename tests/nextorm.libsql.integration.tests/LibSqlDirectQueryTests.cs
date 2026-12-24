using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Integration.Tests;
using NextORM.LibSql;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// Direct libSQL live facts for the #620 QueryCommand pairs that have no inherited
/// <c>CommonTestSuite</c> method selected by this lane (QCC-002, QLN-001..003, QSL-002).
/// Each fact adapts its SQLite analog noted inline; the provider availability gate is inherited
/// from <see cref="ProviderTestSuite"/>, so a missing endpoint fails closed instead of skipping.
/// </summary>
public sealed class LibSqlDirectQueryTests : ProviderTestSuite
{
    protected override ITestProvider Provider => LibSqlTestProvider.Instance;

    private static void Run(LibSqlDataContext db, params string[] statements)
    {
        foreach (var statement in statements)
        {
            using var result = db.ExecuteRaw(statement);
        }
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }

    // QCC-002-LIBSQL: filter with ?? over a nullable column inside a correlated predicate.
    // Adapted from Cycle7CompositionTests.CorrelatedPredicate_WithCoalescedNullableColumn_ShouldCompensateNullPerParent.
    [Fact]
    public void CorrelatedPredicate_WithCoalescedNullableColumn_ShouldCompensateNullPerParent()
    {
        Provider.EnsureSeeded();
        using var db = (LibSqlDataContext)Provider.CreateContext();
        Run(db,
            "drop table if exists libsql_qcc002_child",
            "drop table if exists libsql_qcc002_parent",
            "create table libsql_qcc002_parent (id integer primary key, score int not null)",
            "create table libsql_qcc002_child (id integer primary key, parent_id int not null, amount int null)",
            "insert into libsql_qcc002_parent (id, score) values (7001, 10), (7002, 20), (7003, 30)",
            "insert into libsql_qcc002_child (id, parent_id, amount) values (7101, 7001, 15), (7102, 7001, null), (7103, 7002, 25)");

        var ids = db.From<Qcc002Parent>()
            .Where(p => p.Id >= 7001 && p.Id <= 7003)
            .Where(p => SqlFunctions.Sql.exists(
                db.From<Qcc002Child>().Where(c => c.ParentId == p.Id && (c.Amount ?? 0) > p.Score)))
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToList();

        ids.Should().Equal(new[] { 7001, 7002 },
            "15 > 10 and 25 > 20 match; the NULL amount is compensated to 0 and 7003 has no child at all");
    }

    // QLN-001-LIBSQL: AsQueryable().Where().Select() with a simple projection.
    // Adapted from NativeQueryableCompositionTests.WhereThenSelectExecutesOneEquivalentNativeCommand
    // over the seeded simple_entity rows (ids 1..10 instead of the file-local 40..43).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AsQueryableWhereThenSelect_ExecutesOneEquivalentNativeCommand(int count)
    {
        Provider.EnsureSeeded();
        var observer = new CommandObserver();
        using var db = (LibSqlDataContext)Provider.CreateContext(new DataContextBuilder().AddInterceptor(observer));
        var source = db.From<ISimpleEntity>().Where(row => row.Id > 5);
        var root = source.AsQueryable();
        var filtered = Queryable.Where(root, row => row.Id <= 5 + count);
        var query = Queryable.Select(filtered, row => new { row.Id, Doubled = row.Id * 2 });
        observer.Commands.Should().BeEmpty("native composition must not fetch rows");

        var actual = query.ToArray();
        var sql = observer.Commands.Should().ContainSingle().Which;
        sql.ToUpperInvariant().Should().Contain("WHERE").And.Contain("*");

        observer.Commands.Clear();
        var expected = source.Where(row => row.Id <= 5 + count)
            .Select(row => new { row.Id, Doubled = row.Id * 2 }).ToArray();
        expected.Should().HaveCount(count);
        actual.Should().BeEquivalentTo(expected);
        observer.Commands.Should().Equal(sql);
    }

    // QLN-002-LIBSQL: IRepository<T> as the root of a simple LINQ query.
    // Adapted from RepositoryNativeQueryableTests.DirectFilteredProjectionMatchesControlAndDefers.
    [Fact]
    public void DirectFilteredProjectionMatchesControlAndDefers()
    {
        Provider.EnsureSeeded();
        var observer = new CommandObserver();
        using var db = (LibSqlDataContext)Provider.CreateContext(new DataContextBuilder().AddInterceptor(observer));
        EnsureOrdersSeeded(db);
        observer.Commands.Clear();
        var app = new AppContext(db);

        IQueryable<OrderRow> assigned = app.Orders;
        assigned.Should().NotBeNull();

        var candidateQuery =
            from o in app.Orders
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;
        observer.Commands.Should().BeEmpty("composition must not fetch rows");

        var actual = candidateQuery.ToList();
        var candidateSql = observer.Commands.Should().ContainSingle().Which;
        observer.Commands.Clear();

        var controlQuery =
            from o in app.Orders.Query().AsQueryable()
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;
        var expected = controlQuery.ToList();

        actual.Should().Equal(3, 1);
        expected.Should().Equal(3, 1);
        observer.Commands.Should().Equal(candidateSql);
    }

    // QLN-003-LIBSQL: LINQ Join by keys of two mapped sources.
    // Adapted from RepositoryNativeQueryableTests.JoinBetweenRepositoriesMatchesControl.
    [Fact]
    public void JoinBetweenRepositoriesMatchesControl()
    {
        Provider.EnsureSeeded();
        var observer = new CommandObserver();
        using var db = (LibSqlDataContext)Provider.CreateContext(new DataContextBuilder().AddInterceptor(observer));
        EnsureOrdersSeeded(db);
        observer.Commands.Clear();
        var app = new AppContext(db);

        var candidate =
            from o in app.Orders
            join c in app.Customers on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var actual = candidate.ToList();
        var candidateSql = observer.Commands.Should().ContainSingle().Which;
        observer.Commands.Clear();

        var control =
            from o in app.Orders.Query().AsQueryable()
            join c in app.Customers.Query().AsQueryable() on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var expected = control.ToList();

        actual.Should().BeEquivalentTo(expected);
        actual.Select(x => x.Id).Should().Equal(1, 2, 3);
        observer.Commands.Should().Equal(candidateSql);
    }

    // QSL-002-LIBSQL: WithSql replacement of a typed query.
    // Adapted from SqliteSharedPlanBindingTests.CachedRawOverride_BindsTheParameterObjectOfTheCurrentCall
    // (the unprepared WithSql arm): each call rebinds its own parameter object.
    [Fact]
    public void WithSql_ShouldReplaceTypedQuerySqlAndRebindParameters()
    {
        Provider.EnsureSeeded();
        using var db = (LibSqlDataContext)Provider.CreateContext();
        const string sql = "select id from simple_entity where id = @Target";

        db.From<ISimpleEntity>().Select(row => row.Id)
            .WithSql(sql, new { Target = 2 }).ToList().Should().Equal(2);
        db.From<ISimpleEntity>().Select(row => row.Id)
            .WithSql(sql, new { Target = 3 }).ToList().Should().Equal(3);
    }

    private static void EnsureOrdersSeeded(LibSqlDataContext db)
    {
        Run(db,
            "drop table if exists libsql_orders",
            "drop table if exists libsql_customers",
            "create table libsql_customers (id integer primary key, name text not null)",
            "create table libsql_orders (id integer primary key, customer_id integer not null, amount integer not null)",
            "insert into libsql_customers values (1, 'Ann'), (2, 'Bob')",
            "insert into libsql_orders values (1, 1, 150), (2, 2, 50), (3, 1, 200)");
    }

    [SqlTable("libsql_qcc002_parent")]
    private sealed class Qcc002Parent
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }
    }

    [SqlTable("libsql_qcc002_child")]
    private sealed class Qcc002Child
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [Table("libsql_orders")]
    private sealed class OrderRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("customer_id")]
        public int CustomerId { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }

    [Table("libsql_customers")]
    private sealed class CustomerRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";
    }

    private sealed class AppContext(IDataContext context) : RepositoryContext(context)
    {
        internal IRepository<OrderRow> Orders => Repository<OrderRow>();
        internal IRepository<CustomerRow> Customers => Repository<CustomerRow>();
    }
}
