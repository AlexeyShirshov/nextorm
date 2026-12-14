using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #521: a repository is itself a native LINQ source. Each case compares the direct repository
/// root against the established <c>repository.Query().AsQueryable()</c> control: same results,
/// same generated SQL, same command count on live SQLite.
/// </summary>
public sealed class RepositoryNativeQueryableTests : IDisposable
{
    [Table("orders")]
    private sealed class OrderRow
    {
        public int Id { get; set; }

        [Column("customer_id")]
        public int CustomerId { get; set; }

        public int Amount { get; set; }
    }

    [Table("customers")]
    private sealed class CustomerRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    [Table("orders_archive")]
    private sealed class ArchiveRow
    {
        public int Id { get; set; }
        public int Amount { get; set; }
    }

    private sealed class AppContext(IDataContext context) : RepositoryContext(context)
    {
        internal IRepository<OrderRow> Orders => Repository<OrderRow>();
        internal IRepository<CustomerRow> Customers => Repository<CustomerRow>();
        internal IRepository<ArchiveRow> Archive => Repository<ArchiveRow>();
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly CommandObserver _observer = new();
    private readonly SqliteDataContext _context;
    private readonly AppContext _app;

    public RepositoryNativeQueryableTests()
    {
        _connection.Open();
        using var setup = _connection.CreateCommand();
        setup.CommandText = """
            create table customers (id integer primary key, name text not null);
            create table orders (id integer primary key, customer_id integer not null, amount integer not null);
            create table orders_archive (id integer primary key, amount integer not null);
            insert into customers values (1, 'Ann'), (2, 'Bob');
            insert into orders values (1, 1, 150), (2, 2, 50), (3, 1, 200);
            """;
        setup.ExecuteNonQuery();
        _context = new SqliteDataContext(_connection, new DataContextBuilder().AddInterceptor(_observer));
        _app = new AppContext(_context);
    }

    [Fact]
    public void DirectFilteredProjectionMatchesControlAndDefers()
    {
        IQueryable<OrderRow> assigned = _app.Orders;
        assigned.Should().NotBeNull();

        var candidateQuery =
            from o in _app.Orders
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;
        _observer.Commands.Should().BeEmpty("composition must not fetch rows");

        var actual = candidateQuery.ToList();
        var candidateSql = _observer.Commands.Should().ContainSingle().Which;
        _observer.Commands.Clear();

        var controlQuery =
            from o in _app.Orders.Query().AsQueryable()
            where o.Amount > 100
            orderby o.Id descending
            select o.Id;
        var expected = controlQuery.ToList();

        actual.Should().Equal(3, 1);
        expected.Should().Equal(3, 1);
        _observer.Commands.Should().Equal(candidateSql);
    }

    [Fact]
    public async Task BareRootExportsCommandWithoutExecuting()
    {
        var command = ((IQueryable<OrderRow>)_app.Orders).ToQueryCommand();
        _observer.Commands.Should().BeEmpty("bare-root export must not execute");

        var rows = await command.ToListAsync(TestContext.Current.CancellationToken);
        rows.Select(o => o.Id).Should().Equal(1, 2, 3);

        _observer.Commands.Clear();
        var filtered = await _app.Orders.Where(o => o.Amount > 100).ToQueryCommand()
            .ToListAsync(TestContext.Current.CancellationToken);
        filtered.Select(o => o.Id).Should().Equal(1, 3);
    }

    [Fact]
    public void IndependentChainsAndRepeatedEnumerationAreStable()
    {
        var expensive = _app.Orders.Where(o => o.Amount > 100);
        var cheap = _app.Orders.Where(o => o.Amount <= 100);
        _observer.Commands.Should().BeEmpty();

        expensive.Select(o => o.Id).ToList().Should().Equal(1, 3);
        expensive.Select(o => o.Id).ToList().Should().Equal(1, 3);
        cheap.Select(o => o.Id).ToList().Should().Equal(2);
    }

    [Fact]
    public async Task FluentEscapeHatchRemainsAvailable()
    {
        var rows = await _app.Orders.Query().Where(o => o.Amount > 100)
            .OrderBy(o => o.Id).ToListAsync(TestContext.Current.CancellationToken);

        rows.Select(o => o.Id).Should().Equal(1, 3);
    }

    [Fact]
    public void JoinBetweenRepositoriesMatchesControl()
    {
        var candidate =
            from o in _app.Orders
            join c in _app.Customers on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var actual = candidate.ToList();
        var candidateSql = _observer.Commands.Should().ContainSingle().Which;
        _observer.Commands.Clear();

        var control =
            from o in _app.Orders.Query().AsQueryable()
            join c in _app.Customers.Query().AsQueryable() on o.CustomerId equals c.Id
            orderby o.Id
            select new { o.Id, c.Name, o.Amount };
        var expected = control.ToList();

        actual.Should().BeEquivalentTo(expected);
        actual.Select(x => x.Id).Should().Equal(1, 2, 3);
        _observer.Commands.Should().Equal(candidateSql);
    }

    [Fact]
    public void GroupingMatchesControl()
    {
        var actual = _app.Orders
            .GroupBy(o => o.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .OrderBy(x => x.CustomerId)
            .ToList();
        var candidateSql = _observer.Commands.Should().ContainSingle().Which;
        _observer.Commands.Clear();

        var expected = _app.Orders.Query().AsQueryable()
            .GroupBy(o => o.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .OrderBy(x => x.CustomerId)
            .ToList();

        actual.Should().BeEquivalentTo(expected);
        actual.Select(x => x.CustomerId).Should().Equal(1, 2);
        _observer.Commands.Should().Equal(candidateSql);
    }

    [Fact]
    public void ScalarOperatorsBindToQueryableOverTheRepositoryRoot()
    {
        _app.Orders.Any(o => o.Amount > 100).Should().BeTrue();
        _app.Orders.Any(o => o.Amount > 1000).Should().BeFalse();
        _app.Orders.Count(o => o.Amount > 100).Should().Be(2);
        _app.Orders.First(o => o.Amount > 100).Id.Should().Be(1);
        _app.Orders.Sum(o => o.Amount).Should().Be(400);
        _app.Orders.Max(o => o.Amount).Should().Be(200);
    }

    [Fact]
    public void QueryableInFeedsOneServerSubquery()
    {
        var ids = _app.Orders.Where(o => o.Amount > 100).Select(o => o.Id);
        var rows = _app.Orders.Query()
            .Where(o => SqlFunctions.Sql.@in(o.Id, ids))
            .OrderBy(o => o.Id).Select(o => o.Id).ToList();

        rows.Should().Equal(1, 3);
        _observer.Commands.Should().ContainSingle();
        _observer.Commands[0].ToUpperInvariant().Should().Contain("IN (SELECT");
    }

    [Fact]
    public void QueryableNotInEmptySourceKeepsEveryRow()
    {
        var ids = _app.Orders.Where(o => o.Amount > 10000).Select(o => o.Id);
        var rows = _app.Orders.Query()
            .Where(o => SqlFunctions.Sql.not_in(o.Id, ids))
            .OrderBy(o => o.Id).Select(o => o.Id).ToList();

        rows.Should().Equal(1, 2, 3);
        _observer.Commands.Should().ContainSingle();
        _observer.Commands[0].ToUpperInvariant().Should().Contain("NOT IN (SELECT");
    }

    [Fact]
    public void ClientEnumerablePathStaysClientSideAndAsEnumerableDoesNotFetch()
    {
        IEnumerable<int> ids = _app.Orders.Select(o => o.Id);
        _app.Orders.AsEnumerable().Should().NotBeNull();
        _observer.Commands.Should().BeEmpty("AsEnumerable() by itself must not fetch rows");

        var rows = _app.Orders.Query()
            .Where(o => SqlFunctions.Sql.@in(o.Id, ids))
            .OrderBy(o => o.Id).Select(o => o.Id).ToList();

        rows.Should().Equal(1, 2, 3);
        // The client path first materializes the source sequence, then runs the filtered query
        // with a value list: exactly two commands, and the query command is not a subquery.
        _observer.Commands.Should().HaveCount(2);
        var sql = _observer.Commands[_observer.Commands.Count - 1].ToUpperInvariant();
        sql.Should().Contain("IN ($").And.NotContain("IN (SELECT");
    }

    [Fact]
    public void NonNativeQueryableSourceIsRejectedBeforeReads()
    {
        IQueryable<int> foreign = new List<int> { 1, 3 }.AsQueryable();

        var act = () => _app.Orders.Query()
            .Where(o => SqlFunctions.Sql.@in(o.Id, foreign))
            .Select(o => o.Id).ToList();

        FluentActions.Invoking(act).Should().Throw<ArgumentException>()
            .WithMessage("*native NextORM query*");
        _observer.Commands.Should().BeEmpty();
    }

    [Fact]
    public void CrossContextQueryableSourceIsRejectedBeforeReads()
    {
        using var otherConnection = new SqliteConnection("Data Source=:memory:");
        otherConnection.Open();
        using (var setup = otherConnection.CreateCommand())
        {
            setup.CommandText = "create table orders (id integer primary key, customer_id integer not null, amount integer not null);";
            setup.ExecuteNonQuery();
        }

        using var otherContext = new SqliteDataContext(otherConnection, new DataContextBuilder());
        var foreignIds = new AppContext(otherContext).Orders.Select(o => o.Id);

        var act = () => _app.Orders.Query()
            .Where(o => SqlFunctions.Sql.@in(o.Id, foreignIds))
            .Select(o => o.Id).ToList();

        FluentActions.Invoking(act).Should().Throw<ArgumentException>()
            .WithMessage("*different data context*");
        _observer.Commands.Should().BeEmpty();
    }

    [Fact]
    public void MappedInsertFromQueryableSourceExecutesServerSide()
    {
        var inserted = _app.Archive.MakeInsert()
            .Values(_app.Orders.Where(o => o.Amount > 100),
                o => new ArchiveRow { Id = o.Id, Amount = o.Amount })
            .Insert();

        inserted.Should().Be(2);
        _observer.Commands.Should().ContainSingle();
        _observer.Commands[0].ToUpperInvariant().Should().Contain("INSERT INTO").And.Contain("SELECT");
        _app.Archive.Query().OrderBy(a => a.Id).Select(a => new { a.Id, a.Amount }).ToList()
            .Should().BeEquivalentTo([new { Id = 1, Amount = 150 }, new { Id = 3, Amount = 200 }]);
    }

    [Fact]
    public void InsertAndMergeRejectNonNativeQueryableSourcesBeforeReads()
    {
        var insertAct = () => _app.Archive.MakeInsert()
            .Values(new List<OrderRow> { new() { Id = 9, CustomerId = 1, Amount = 1 } }.AsQueryable(),
                o => new ArchiveRow { Id = o.Id, Amount = o.Amount });
        FluentActions.Invoking(insertAct).Should().Throw<ArgumentException>()
            .WithMessage("*native NextORM query*");

        var mergeAct = () => _app.Orders.DataContext.CreateMergeBuilder<OrderRow>()
            .Using(new List<OrderRow>().AsQueryable());
        FluentActions.Invoking(mergeAct).Should().Throw<ArgumentException>()
            .WithMessage("*native NextORM query*");

        _observer.Commands.Should().BeEmpty();
    }

    [Fact]
    public void StaticForwardersRemainCallableExplicitly()
    {
        var builder = RepositoryExtensions.Where(_app.Orders, o => o.Amount > 100);
        builder.Should().BeOfType<EntityBuilder<OrderRow>>();
        builder.OrderBy(o => o.Id).Select(o => o.Id).ToList().Should().Equal(1, 3);

        RepositoryExtensions.Count(_app.Orders).Should().Be(3);
        RepositoryExtensions.Sum(_app.Orders, o => o.Amount).Should().Be(400);
    }

    [Fact]
    public void PredicateJoinLimitAndDmlStartersAreRetained()
    {
        var joined = _app.Orders
            .Join(_app.Customers, (o, c) => o.CustomerId == c.Id)
            .Select(pair => pair.Item1.Id)
            .OrderBy(id => id)
            .ToList();
        joined.Should().Equal(1, 2, 3);

        _app.Orders.Limit(1).Select(o => o.Id).ToList().Should().ContainSingle();

        _app.Orders.Query().Where(o => o.Id == 2).Delete().Should().Be(1);
        _app.Orders.Query().Count().Should().Be(2);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
