using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using NextORM.ClickHouse;
using NextORM.Core.Repositories;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.SqlServer;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class ConfiguredServerSessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Postgres(bool asynchronous) => ExerciseTransactional<PostgresDataSession, PostgresDataSession>(
        new NpgsqlConnection(Connection("Postgres")),
        b => b.UsePostgresSession(Connection("Postgres")),
        (b, c) => b.UsePostgresSession(connection: c),
        b => b.UsePostgresSession(),
        (b, c) => b.UsePostgres(connection: c),
        "PostgreSQL", "select version()", "create temporary table nextorm_di (id integer primary key)", "nextorm_di", asynchronous);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SqlServer(bool asynchronous)
    {
        var connectionString = Connection("SqlServer");
        await ExerciseTransactional<SqlServerDataSession, SqlServerDataSession>(
            new SqlConnection(connectionString),
            b => b.UseSqlServerSession(connectionString: connectionString),
            (b, c) => b.UseSqlServerSession(connection: c),
            b => b.UseSqlServerSession(),
            (b, c) => b.UseSqlServer(connection: c),
            "Microsoft SQL Server", "select @@version", "create table #nextorm_di (id integer primary key)", "#nextorm_di", asynchronous);

        await using var connection = new SqlConnection(connectionString);
        var services = new ServiceCollection();
        var version = new Version(17, 0);
        services.AddNextOrmSession(b => b.UseSqlServerSession(connectionString, version, SqlServerVectorSearchSyntax.TopN));
        services.AddKeyedNextOrmSession(b => b.UseSqlServerSession(connection, version,
            SqlServerEngineEdition.SqlDatabase, SqlServerVectorSearchSyntax.WithApproximate), "approximate");
        services.AddKeyedNextOrmSession(b => b.UseSqlServerSession(connectionString, new Version(12, 0),
            SqlServerEngineEdition.SqlDatabase, SqlServerVectorSearchSyntax.TopN), "edition");
        await using var root = services.BuildServiceProvider();
        await using var scope = root.CreateAsyncScope();
        var topN = scope.ServiceProvider.GetRequiredService<IDataSession>().Should().BeAssignableTo<SqlServerDataSession>().Which;
        var approximate = scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("approximate")
            .Should().BeAssignableTo<SqlServerDataSession>().Which;
        var edition = Resolve<SqlServerDataSession>(scope.ServiceProvider, "edition");
        topN.Dialect.SupportsVectorSearch.Should().BeTrue();
        topN.Dialect.ApproximateVectorSearchTopNArgumentName.Should().NotBeNull();
        approximate.Dialect.SupportsJson.Should().BeTrue();
        approximate.Dialect.SupportsVectorSearch.Should().BeTrue();
        approximate.Dialect.ApproximateVectorSearchTopNArgumentName.Should().BeNull();
        approximate.GetConnection().Should().BeSameAs(connection);
        edition.Dialect.SupportsJson.Should().BeTrue("the declared edition enables native JSON independently of major version");
        edition.Dialect.SupportsVectorSearch.Should().BeFalse("major version 12 must not enable vector search");
        Scalar(topN, "select 42").Should().Be(42);
        Scalar(approximate, "select 42").Should().Be(42);
        Scalar(edition, "select 42").Should().Be(42);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MySql(bool asynchronous) => ExerciseTransactional<MySqlDataSession, MySqlDataSession>(
        new MySqlConnection(Connection("MySql")),
        b => b.UseMySqlSession(Connection("MySql")),
        (b, c) => b.UseMySqlSession(connection: c),
        b => b.UseMySqlSession(),
        (b, c) => b.UseMySql(connection: c),
        "MySQL", "select @@version_comment", "create temporary table nextorm_di (id integer primary key)", "nextorm_di", asynchronous);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MariaDb(bool asynchronous) => ExerciseTransactional<MariaDbDataSession, MariaDbDataSession>(
        new MySqlConnection(Connection("MariaDb")),
        b => b.UseMariaDbSession(Connection("MariaDb")),
        (b, c) => b.UseMariaDbSession(connection: c),
        b => b.UseMariaDbSession(),
        (b, c) => b.UseMariaDb(connection: c),
        "MariaDB", "select version()", "create temporary table nextorm_di (id integer primary key)", "nextorm_di", asynchronous);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClickHouse(bool asynchronous)
    {
        var connectionString = Connection("ClickHouse");
        await using var connection = new ClickHouseConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var client = new ClickHouseClient(new ClickHouseClientSettings(connectionString));
        using var source = new ClickHouseDataSource(new ClickHouseClientSettings(connectionString));
        var services = new ServiceCollection();
        services.AddNextOrmContext(b => b.UseClickHouse(connection: connection));
        services.AddNextOrmSession(b => b.UseClickHouseSession(connection: connection));
        services.AddKeyedNextOrmSession(b => b.UseClickHouseSession(connectionString), "owned");
        services.AddKeyedNextOrmSession(b => b.UseClickHouseSession().UseDataRouting(
            r => r.UseDefaultTopology("main", connectionString)), "routed");
        services.AddKeyedNextOrmSession(b => b.UseClickHouseSession(client: client), "client");
        services.AddKeyedNextOrmSession(b => b.UseClickHouseSession(dataSource: source), "source");
        await using var root = services.BuildServiceProvider();
        var scope = root.CreateScope();
        var disposals = new List<Action>();
        try
        {
            var legacy = scope.ServiceProvider.GetRequiredService<IDataSession>().Should().BeOfType<ClickHouseDataSession>().Which;
            Convert.ToInt32(Scalar(legacy, "select 42")).Should().Be(42);
            var borrowed = Resolve<ClickHouseDataSession>(scope.ServiceProvider, null);
            borrowed.GetConnection().Should().BeSameAs(connection);
            var borrowedDisposals = 0;
            connection.Disposed += (_, _) => borrowedDisposals++;
            disposals.Add(() => borrowedDisposals.Should().Be(0));
            foreach (var key in new[] { "owned", "routed", "client", "source" })
            {
                var session = Resolve<ClickHouseDataSession>(scope.ServiceProvider, key);
                session.Should().NotBeSameAs(borrowed);
                disposals.Add(ObserveOwned(session));
                new Facade<One>(session).Rows.Query().WithTableName("system.one").Single().Dummy.Should().Be(0);
            }
            FluentActions.Invoking(() => ((ITransactionManager)borrowed).BeginTransaction())
                .Should().Throw<NotSupportedException>();
        }
        finally
        {
            await Release(scope, asynchronous);
        }
        foreach (var verify in disposals)
            verify();
        var token = TestContext.Current.CancellationToken;
        Convert.ToInt32(await client.ExecuteScalarAsync("select 42", cancellationToken: token)).Should().Be(42);
        Convert.ToInt32(await source.GetClient().ExecuteScalarAsync("select 42", cancellationToken: token)).Should().Be(42);
    }

    private static async Task ExerciseTransactional<TSession, TLegacy>(
        DbConnection connection, Action<DataSessionBuilder> owned, Action<DataSessionBuilder, DbConnection> borrowed,
        Action<DataSessionBuilder> topology, Action<DataSessionBuilder, DbConnection> legacy,
        string engine, string versionSql, string createSql, string table, bool asynchronous)
        where TSession : DataSession
        where TLegacy : DataSession
    {
        await using var callerOwned = connection;
        var connectionString = connection.ConnectionString;
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var services = new ServiceCollection();
        services.AddNextOrmContext(b => legacy(b, connection));
        services.AddNextOrmSession(b => borrowed(b, connection));
        services.AddKeyedNextOrmSession(owned, "owned");
        services.AddKeyedNextOrmSession(b =>
        {
            topology(b);
            b.UseDataRouting(r => r.UseDefaultTopology("main", connectionString));
        }, "routed");
        await using var root = services.BuildServiceProvider();
        var scope = root.CreateScope();
        var borrowedDisposals = 0;
        connection.Disposed += (_, _) => borrowedDisposals++;
        var disposals = new List<Action>();
        try
        {
            var sp = scope.ServiceProvider;
            var legacyContext = sp.GetRequiredService<IDataSession>().Should().BeOfType<TLegacy>().Which;
            Scalar(legacyContext, versionSql).Should().BeOfType<string>().Which.Should().Contain(engine);
            var session = Resolve<TSession>(sp, null);
            session.GetConnection().Should().BeSameAs(connection);
            var independent = Resolve<TSession>(sp, "owned");
            var routed = Resolve<TSession>(sp, "routed");
            independent.Should().NotBeSameAs(session).And.NotBeSameAs(routed);
            routed.Should().NotBeSameAs(session);
            foreach (var item in new[] { independent, routed })
            {
                disposals.Add(ObserveOwned(item));
                Scalar(item, versionSql).Should().BeOfType<string>().Which.Should().Contain(engine);
            }
            using var create = session.CreateCommand(createSql);
            create.ExecuteNonQuery();
            using var insert = session.CreateCommand($"insert into {table} (id) values (1)");
            insert.ExecuteNonQuery().Should().Be(1);
            var facade = new Facade<Row>(session);
            facade.Rows.Query().WithTableName(table).Single().Id = 99;
            // Outside a transaction: teardown cannot mask a write here by rolling it back.
            Convert.ToInt32(Scalar(session, $"select id from {table}")).Should().Be(1);
        }
        finally
        {
            await Release(scope, asynchronous);
        }
        foreach (var verify in disposals)
            verify();
        borrowedDisposals.Should().Be(0);
        using (var control = connection.CreateCommand())
        {
            control.CommandText = $"select id from {table}";
            Convert.ToInt32(control.ExecuteScalar()).Should().Be(1, "editing a materialized row must not flush on scope exit");
        }
        var transactionScope = root.CreateScope();
        try
        {
            var session = Resolve<TSession>(transactionScope.ServiceProvider, null);
            _ = ((ITransactionManager)session).BeginTransaction();
            using var pending = session.CreateCommand($"insert into {table} (id) values (2)");
            pending.ExecuteNonQuery().Should().Be(1);
            Convert.ToInt32(Scalar(session, $"select count(*) from {table}")).Should().Be(2);
        }
        finally
        {
            await Release(transactionScope, asynchronous);
        }
        borrowedDisposals.Should().Be(0);
        using var rows = connection.CreateCommand();
        rows.CommandText = $"select id from {table} order by id";
        using var reader = rows.ExecuteReader();
        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(1);
        reader.Read().Should().BeFalse("teardown must not commit the observed pending write");
    }

    private static T Resolve<T>(IServiceProvider scope, string? key) where T : DataSession
    {
        IDataSession Get() => key is null
            ? scope.GetRequiredService<IDataSession>()
            : scope.GetRequiredKeyedService<IDataSession>(key);
        var session = Get().Should().BeAssignableTo<T>().Which;
        Get().Should().BeSameAs(session);
        var facade = new Facade<Row>(session);
        facade.Session.Should().BeSameAs(session);
        facade.Rows.Session.Should().BeSameAs(session);
        return session;
    }

    private static Action ObserveOwned(DataSession session)
    {
        var connection = session.GetConnection();
        var disposed = 0;
        connection.Disposed += (_, _) => disposed++;
        return () =>
        {
            if (disposed == 0)
                FluentActions.Invoking(connection.Open).Should().Throw<ObjectDisposedException>();
            else
                disposed.Should().Be(1);
        };
    }

    private static object? Scalar(DataSession session, string sql)
    {
        session.EnsureConnectionOpen();
        using var command = session.CreateCommand(sql);
        return command.ExecuteScalar();
    }

    private static async ValueTask Release(IServiceScope scope, bool asynchronous)
    {
        if (asynchronous)
            await ((IAsyncDisposable)scope).DisposeAsync();
        else
            scope.Dispose();
    }

    private static string Connection(string provider)
    {
        switch (provider)
        {
            case "Postgres":
                Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL unavailable");
                return PostgresContainer.ConnectionString;
            case "SqlServer":
                Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server unavailable");
                return SqlServerContainer.ConnectionString;
            case "ClickHouse":
                Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse unavailable");
                return ClickHouseContainer.ConnectionString;
            case "MySql":
                Assert.SkipUnless(MySqlContainer.IsAvailable, MySqlContainer.Failure ?? "MySQL unavailable");
                return MySqlContainer.ConnectionString;
            case "MariaDb":
                Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB unavailable");
                return MariaDbContainer.ConnectionString;
            default:
                throw new ArgumentOutOfRangeException(nameof(provider));
        }
    }

    private sealed class Facade<T>(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<T> Rows => Repository<T>();
    }

    private sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }
    }

    private sealed class One
    {
        [Column("dummy")]
        public byte Dummy { get; set; }
    }
}
