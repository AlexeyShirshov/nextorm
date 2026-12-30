using System.Data;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core.Repositories;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class SqliteSessionRegistrationTests
{
    private const string ConnectionString = "Data Source=:memory:;Pooling=False";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypedKeyedAliasesReleaseOwnedConnectionsOnce(bool asynchronous)
    {
        var services = new ServiceCollection();
        services.AddKeyedNextOrmSession<OwnedSession>("owned");
        services.AddKeyedNextOrmSession<OwnedSession>("other");
        var root = services.BuildServiceProvider();
        var scope = root.CreateScope();
        var sp = scope.ServiceProvider;
        var session = sp.GetRequiredKeyedService<IDataSession>("owned");
        var actual = sp.GetRequiredKeyedService<OwnedSession>("owned");
        session.Should().BeSameAs(actual);
        sp.GetRequiredKeyedService<IDataSession>("owned").Should().BeSameAs(actual);
        sp.GetRequiredKeyedService<IDataSession>("other").Should().NotBeSameAs(actual);
        var connection = actual.GetConnection();
        var releases = 0;
        connection.Disposed += (_, _) => releases++;
        try
        {
            actual.EnsureConnectionOpen();
            Seed(connection);
            AssertQuery(session);
            releases.Should().Be(0);
        }
        finally
        {
            if (asynchronous)
                await ((IAsyncDisposable)scope).DisposeAsync();
            else
                scope.Dispose();
        }

        try
        {
            releases.Should().Be(1);
            connection.State.Should().Be(ConnectionState.Closed);
        }
        finally
        {
            if (asynchronous)
                await root.DisposeAsync();
            else
                root.Dispose();
        }
        releases.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FactoryResolvesExactSqliteTypeAndDoesNotOwnBorrowedConnection(bool keyed)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        Seed(connection);
        var releases = 0;
        connection.Disposed += (_, _) => releases++;
        var services = new ServiceCollection();
        services.AddScoped(_ => new Borrowed(connection));
        if (keyed)
        {
            services.AddKeyedNextOrmContext(b => b.UseSqlite(connection), "sqlite");
            services.AddKeyedNextOrmSession((sp, b) => b.UseSqliteSession(sp.GetRequiredService<Borrowed>().Connection), "sqlite");
        }
        else
        {
            services.AddNextOrmContext(b => b.UseSqlite(connection));
            services.AddNextOrmSession(b => b.UseSqliteSession(connection));
        }
        await using (var root = services.BuildServiceProvider())
        {
            await using (var scope = root.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var session = keyed ? sp.GetRequiredKeyedService<IDataSession>("sqlite") : sp.GetRequiredService<IDataSession>();
                var legacy = keyed ? sp.GetRequiredKeyedService<IDataSession>("sqlite") : sp.GetRequiredService<IDataSession>();
                legacy.Should().BeOfType<SqliteDataSession>();
                session.Should().BeOfType<SqliteDataSession>().Subject.GetConnection().Should().BeSameAs(connection);
                AssertQuery(session);
            }
            releases.Should().Be(0);
        }
        releases.Should().Be(0);
        connection.State.Should().Be(ConnectionState.Open);
        using var query = connection.CreateCommand();
        query.CommandText = "select Label from di_session_row";
        query.ExecuteScalar().Should().Be("original");
    }

    [Fact]
    public void OwnedFileFactoryDoesNotCommitOnScopeDisposal()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var seed = new SqliteConnection($"Data Source='{path}';Pooling=False"))
            {
                seed.Open();
                Seed(seed);
            }
            var services = new ServiceCollection();
            services.AddNextOrmSession(b => b.UseSqliteSession(path));
            using (var root = services.BuildServiceProvider())
            {
                using (var scope = root.CreateScope())
                {
                    var session = scope.ServiceProvider.GetRequiredService<IDataSession>();
                    var sqlite = session.Should().BeOfType<SqliteDataSession>().Subject;
                    AssertQuery(session);
                    var transaction = ((ITransactionManager)sqlite).BeginTransaction();
                    try
                    {
                        var facade = new Facade(session);
                        facade.Rows.MakeInsert().Value(row => row.Id, 99).Value(row => row.Label, "pending").Insert().Should().Be(1);
                        facade.Rows.ToList().Should().HaveCount(2);
                    }
                    finally
                    {
                        // Let the container release the session while the transaction is still active.
                        scope.Dispose();
                        transaction.Dispose();
                    }
                }
            }

            using var reopened = new SqliteConnection($"Data Source='{path}';Pooling=False");
            reopened.Open();
            using var query = reopened.CreateCommand();
            query.CommandText = "select count(*) from di_session_row where Id = 42 and Label = 'original' or Id = 99";
            query.ExecuteScalar().Should().Be(1L);
            query.CommandText = "select Id from di_session_row";
            query.ExecuteScalar().Should().Be(42L);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RoutedFactoryUsesTheConfiguredDefaultTopology()
    {
        var path = Path.GetTempFileName();
        try
        {
            var connectionString = $"Data Source='{path}';Pooling=False";
            using (var seed = new SqliteConnection(connectionString))
            {
                seed.Open();
                Seed(seed);
            }
            var services = new ServiceCollection();
            services.AddNextOrmSession(b => b.UseSqliteSession().UseDataRouting(routing => routing
                .AddTopology(new RoundRobinTopology("sqlite", connectionString))
                .UseDefaultTopology("sqlite")));
            using var root = services.BuildServiceProvider();
            using var scope = root.CreateScope();
            var session = scope.ServiceProvider.GetRequiredService<IDataSession>();
            session.Should().BeOfType<SqliteDataSession>();
            AssertQuery(session);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Seed(System.Data.Common.DbConnection connection)
    {
        using var seed = connection.CreateCommand();
        seed.CommandText = "create table di_session_row (Id integer primary key, Label text); insert into di_session_row values (42, 'original')";
        seed.ExecuteNonQuery();
    }

    private static void AssertQuery(IDataSession session)
    {
        var facade = new Facade(session);
        facade.Session.Should().BeSameAs(session);
        facade.Rows.Session.Should().BeSameAs(session);
        var row = facade.Rows.Single();
        row.Id.Should().Be(42);
        row.Label.Should().Be("original");
        row.Label = "not persisted";
    }

    private sealed record Borrowed(SqliteConnection Connection);
    private sealed class OwnedSession() : SqliteDataSession(SqliteSessionRegistrationTests.ConnectionString, new DataSessionBuilder());
    private sealed class Facade(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    [SqlTable("di_session_row")]
    public sealed class Row
    {
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }
}
