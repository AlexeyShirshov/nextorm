using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.ClickHouse;
using NextORM.Core.Repositories;
using NextORM.Postgres;
using NextORM.SqlServer;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class ServerDataSessionTests
{
    [Fact]
    public async Task PostgresSessionRunsOnPostgres()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is unavailable");
        var connectionString = PostgresContainer.ConnectionString;
        await ExerciseTransactional(
            new NpgsqlConnection(connectionString),
            () => new PostgresDataSession(connectionString: connectionString, optionsBuilder: new()),
            connection => new PostgresDataSession(connection: connection, optionsBuilder: new()),
            () => new PostgresDataSession(optionsBuilder: Route(connectionString)),
            "select version()", "PostgreSQL", "create temporary table nextorm_s5_rows (id integer primary key)", "nextorm_s5_rows");

        using var pg17 = new Pg17Session(connectionString);
        using var pg18 = new Pg18Session(connectionString);
        pg17.Dialect.UuidGenerators!.Supports("uuidv7").Should().BeFalse();
        pg18.Dialect.UuidGenerators!.Supports("uuidv7").Should().BeTrue();
        FluentActions.Invoking(() => new Pg17Session(connectionString, new Version(18, 0)))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task SqlServerSessionRunsOnSqlServer()
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is unavailable");
        var connectionString = SqlServerContainer.ConnectionString;
        await ExerciseTransactional(
            new SqlConnection(connectionString),
            () => new SqlServerDataSession(connectionString: connectionString, optionsBuilder: new()),
            connection => new SqlServerDataSession(connection: connection, optionsBuilder: new()),
            () => new SqlServerDataSession(optionsBuilder: Route(connectionString)),
            "select @@version", "Microsoft SQL Server", "create table #nextorm_s5_rows (id integer primary key)", "#nextorm_s5_rows");

        using var old = new Sql16Session(connectionString);
        using var edition = new AzureSqlSession(connectionString);
        using var approximate = new ApproximateSqlSession(connectionString);
        old.Dialect.SupportsJson.Should().BeFalse();
        edition.Dialect.SupportsJson.Should().BeTrue();
        approximate.Dialect.SupportsVectorSearch.Should().BeTrue();
        approximate.Dialect.ApproximateVectorSearchTopNArgumentName.Should().BeNull();
    }

    [Fact]
    public async Task ClickHouseSessionRunsOnClickHouse()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is unavailable");
        var connectionString = ClickHouseContainer.ConnectionString;
        var options = new DataContextBuilder();
        await using var connection = new ClickHouseConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var legacy = new ClickHouseDataContext(connection: connection, optionsBuilder: options);
        var legacyFailure = FluentActions.Invoking(() => ((ITransactionManager)legacy).BeginTransaction())
            .Should().Throw<NotSupportedException>().Which;
        using var client = new ClickHouseClient(new ClickHouseClientSettings(connectionString));
        using var source = new ClickHouseDataSource(new ClickHouseClientSettings(connectionString));
        using var old = new ClickHouse258Session(connectionString);
        using var recent = new ClickHouse259Session(connection);
        old.Dialect.ScalarFunctions!.Supports("array_except").Should().BeFalse();
        recent.Dialect.ScalarFunctions!.Supports("array_except").Should().BeTrue();
        foreach (var asynchronous in new[] { false, true })
        {
            var borrowed = new ClickHouseDataSession(connection: connection, optionsBuilder: options);
            try
            {
                borrowed.GetConnection().Should().BeSameAs(connection);
                CheckRoute(borrowed);
                IDataSession session = borrowed;
                var facade = new SessionFacade<ClickHouseOne>(session);
                facade.Rows.Session.Should().BeSameAs(session);
                facade.Rows.Query().WithTableName("system.one").Single().Dummy.Should().Be(0);
                session.From<ClickHouseOne>().WithTableName("system.one").Single().Dummy.Should().Be(0);
                var version = Scalar(borrowed, "select version()").Should().BeOfType<string>().Which;
                Version.TryParse(version, out _).Should().BeTrue();
                TestContext.Current.TestOutputHelper?.WriteLine($"authenticated ClickHouse HTTP worker; version={version}");
                FluentActions.Invoking(() => ((ITransactionManager)borrowed).BeginTransaction())
                    .Should().ThrowExactly<NotSupportedException>().Which.Message.Should().Be(legacyFailure.Message);
            }
            finally
            {
                await Release(borrowed, asynchronous);
            }
            connection.State.Should().Be(ConnectionState.Open);

            foreach (var session in new[]
            {
                new ClickHouseDataSession(connectionString: connectionString, optionsBuilder: options),
                new ClickHouseDataSession(optionsBuilder: Route(connectionString)),
                new ClickHouseDataSession(client: client, optionsBuilder: options),
                new ClickHouseDataSession(dataSource: source, optionsBuilder: options),
            })
                await ExerciseOwned(session, asynchronous);

            var cancellationToken = TestContext.Current.CancellationToken;
            Convert.ToInt32(await client.ExecuteScalarAsync("select 42", cancellationToken: cancellationToken)).Should().Be(42);
            Convert.ToInt32(await source.GetClient().ExecuteScalarAsync("select 42", cancellationToken: cancellationToken)).Should().Be(42);
        }
    }

    private static async Task ExerciseTransactional(
        DbConnection connection, Func<DataContext> owned, Func<DbConnection, DataContext> borrowed,
        Func<DataContext> routed, string versionSql, string engine, string createSql, string table)
    {
        await using var callerOwned = connection;
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var routing = routed();
        CheckRoute(routing);
        foreach (var asynchronous in new[] { false, true })
        {
            await ExerciseOwned(owned(), asynchronous);
            var context = borrowed(connection);
            try
            {
                context.GetConnection().Should().BeSameAs(connection);
                CheckRoute(context);
                var version = Scalar(context, versionSql).Should().BeOfType<string>().Which;
                version.Should().Contain(engine);
                TestContext.Current.TestOutputHelper?.WriteLine($"authenticated worker: {version}");
                using var create = connection.CreateCommand();
                create.CommandText = asynchronous ? $"delete from {table}" : createSql;
                create.ExecuteNonQuery();
                using var insert = context.CreateCommand($"insert into {table} (id) values (1)");
                insert.ExecuteNonQuery().Should().Be(1);
                IDataSession session = context;
                var facade = new SessionFacade<Row>(session);
                facade.Rows.Query().WithTableName(table).Single().Id.Should().Be(1);
                facade.Rows.Query().WithTableName(table).Single().Id = 99;
                session.From<Row>().WithTableName(table).Single().Id.Should().Be(1);
                using (var transaction = ((ITransactionManager)context).BeginTransaction())
                {
                    using var rollback = context.CreateCommand($"insert into {table} (id) values (2)");
                    rollback.ExecuteNonQuery().Should().Be(1);
                    transaction.Rollback();
                }
                Convert.ToInt32(Scalar(context, $"select count(*) from {table}")).Should().Be(1);
                // Leave this transaction active until the session is released.
                _ = ((ITransactionManager)context).BeginTransaction();
                using var uncommitted = context.CreateCommand($"insert into {table} (id) values (3)");
                uncommitted.ExecuteNonQuery().Should().Be(1);
                Convert.ToInt32(Scalar(context, $"select count(*) from {table}")).Should().Be(2);
            }
            finally
            {
                await Release(context, asynchronous);
            }
            connection.State.Should().Be(ConnectionState.Open);
            using var verify = connection.CreateCommand();
            verify.CommandText = $"select id from {table}";
            using var rows = verify.ExecuteReader();
            rows.Read().Should().BeTrue();
            rows.GetInt32(0).Should().Be(1);
            rows.Read().Should().BeFalse("the active transaction must not be committed on release");
        }
    }

    private static async Task ExerciseOwned(DataContext provider, bool asynchronous)
    {
        var connection = provider.GetConnection();
        var disposed = false;
        connection.Disposed += (_, _) => disposed = true;
        try
        {
            CheckRoute(provider);
            provider.GetConnection().Should().BeSameAs(connection);
            disposed.Should().BeFalse();
        }
        finally
        {
            await Release(provider, asynchronous);
        }
        if (!disposed)
        {
            // Some drivers do not raise Component.Disposed. A disposed connection must
            // reject reopening, while one that was only closed could be opened again.
            FluentActions.Invoking(connection.Open).Should().Throw<ObjectDisposedException>(
                "the session owns its connection");
        }
    }

    private static DataContextBuilder Route(string connectionString) => new DataContextBuilder().UseDataRouting(
        builder => builder.UseDefaultTopology("main", connectionString));

    private static void CheckRoute(DataContext provider)
    {
        IDataSession session = provider;
        var repository = new SessionFacade<Row>(session);
        repository.Session.Should().BeSameAs(session);
        repository.Rows.Session.Should().BeSameAs(session);
        Convert.ToInt32(Scalar(provider, "select 42")).Should().Be(42);
    }

    private static object? Scalar(DataContext provider, string sql)
    {
        provider.EnsureConnectionOpen();
        using var command = provider.CreateCommand(sql);
        return command.ExecuteScalar();
    }

    private static ValueTask Release(IDataSession session, bool asynchronous)
    {
        if (asynchronous)
            return session.DisposeAsync();
        session.Dispose();
        return ValueTask.CompletedTask;
    }

    private sealed class SessionFacade<TEntity>(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<TEntity> Rows => Repository<TEntity>();
    }

    private sealed class Pg17Session(string connectionString, Version? version = null)
        : PostgresDataSession(connectionString: connectionString, optionsBuilder: new(), serverVersion: version ?? new(17, 0));

    private sealed class Pg18Session(string connectionString)
        : PostgresDataSession(connectionString: connectionString, optionsBuilder: new(), serverVersion: new(18, 0));

    private sealed class Sql16Session(string connectionString)
        : SqlServerDataSession(serverVersion: new(16, 0), connectionString: connectionString);

    private sealed class AzureSqlSession(string connectionString)
        : SqlServerDataSession(serverVersion: new(12, 0), engineEdition: SqlServerEngineEdition.SqlDatabase,
            connectionString: connectionString);

    private sealed class ApproximateSqlSession(string connectionString)
        : SqlServerDataSession(serverVersion: new(17, 0), connectionString: connectionString,
            vectorSearchSyntax: SqlServerVectorSearchSyntax.WithApproximate);

    private sealed class ClickHouse258Session(string connectionString)
        : ClickHouseDataSession(serverVersion: new(25, 8), connectionString: connectionString, optionsBuilder: new());

    private sealed class ClickHouse259Session(DbConnection connection)
        : ClickHouseDataSession(serverVersion: new(25, 9), connection: connection, optionsBuilder: new());

    public sealed class Row
    {
        [Column("id")]
        public int Id { get; set; }
    }

    public sealed class ClickHouseOne
    {
        [Column("dummy")]
        public byte Dummy { get; set; }
    }
}
