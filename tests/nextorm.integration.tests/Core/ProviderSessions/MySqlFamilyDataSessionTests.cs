using System.Data;
using System.Reflection;
using FluentAssertions;
using MySqlConnector;
using NextORM.Core.Repositories;
using NextORM.MariaDb;
using NextORM.MySql;

namespace NextORM.Integration.Tests;

public sealed class MySqlFamilyDataSessionTests
{
    [Fact]
    public Task MySqlSessionRunsOnMySql()
    {
        Assert.SkipUnless(MySqlContainer.IsAvailable, MySqlContainer.Failure ?? "MySQL is not available.");
        return Exercise(
            MySqlContainer.ConnectionString,
            mariaDb: false,
            (connectionString, optionsBuilder, _) => new MySqlDataSession(connectionString: connectionString, optionsBuilder: optionsBuilder),
            (connection, optionsBuilder, _) => new MySqlDataSession(connection: connection, optionsBuilder: optionsBuilder),
            optionsBuilder => new MySqlDataSession(optionsBuilder: optionsBuilder));
    }

    [Fact]
    public Task MariaDbSessionRunsOnMariaDb()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");
        return Exercise(
            MariaDbContainer.ConnectionString,
            mariaDb: true,
            (connectionString, optionsBuilder, serverVersion) => new MariaDbDataSession(
                connectionString: connectionString, optionsBuilder: optionsBuilder, serverVersion: serverVersion),
            (connection, optionsBuilder, serverVersion) => new MariaDbDataSession(
                connection: connection, optionsBuilder: optionsBuilder, serverVersion: serverVersion),
            optionsBuilder => new MariaDbDataSession(optionsBuilder: optionsBuilder));
    }

    private static async Task Exercise(
        string configured,
        bool mariaDb,
        Func<string, DataContextBuilder, Version, DataContext> createOwned,
        Func<MySqlConnection, DataContextBuilder, Version, DataContext> createBorrowed,
        Func<DataContextBuilder, DataContext> createRouted)
    {
        var settings = new MySqlConnectionStringBuilder(configured) { Pooling = false };
        var connectionString = settings.ConnectionString;
        using var connection = new MySqlConnection(connectionString);
        connection.Open();
        using var readiness = connection.CreateCommand();
        readiness.CommandText = "select version(), database()";
        Version serverVersion;
        using (var reader = readiness.ExecuteReader())
        {
            reader.Read().Should().BeTrue();
            var reportedVersion = reader.GetString(0);
            reportedVersion.Contains("MariaDB", StringComparison.Ordinal).Should().Be(mariaDb);
            serverVersion = Version.Parse(reportedVersion.Split('-')[0]);
            reader.GetString(1).Equals(settings.Database, StringComparison.Ordinal).Should().BeTrue("the authenticated fixture selected its configured database");
        }
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"authenticated worker: engine={(mariaDb ? "MariaDB" : "MySQL")}; version={serverVersion}; expected fixture=true");

        using (var routed = createRouted(new DataContextBuilder().UseDataRouting(
            b => b.UseDefaultTopology("main", connectionString))))
        {
            routed.EnsureConnectionOpen();
            using var query = routed.CreateCommand("select 42");
            Convert.ToInt32(query.ExecuteScalar()).Should().Be(42);
        }

        foreach (var asynchronous in new[] { false, true })
        {
            var provider = createOwned(connectionString, new DataContextBuilder(), serverVersion);
            IDataSession session = provider;
            var owned = provider.GetConnection();
            try
            {
                provider.EnsureConnectionOpen();
                provider.GetConnection().Should().BeSameAs(owned);
                using (var command = provider.CreateCommand("select version()"))
                {
                    var version = command.ExecuteScalar().Should().BeOfType<string>().Which;
                    version.Should().StartWith(serverVersion.ToString());
                    if (mariaDb)
                        version.Should().Contain("MariaDB");
                    else
                        version.Should().NotContain("MariaDB");
                }
                if (!mariaDb)
                {
                    using var comment = provider.CreateCommand("select @@version_comment");
                    comment.ExecuteScalar().Should().BeOfType<string>().Which.Should().Contain("MySQL");
                }

                if (mariaDb)
                {
                    provider.Dialect.Should().BeOfType<MariaDbDialect>();
                    typeof(DataContext).GetProperty("ServerVersion", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .GetValue(provider).Should().Be(serverVersion);
                    provider.Dialect.Should().NotBeSameAs(MariaDbDialect.Instance);
                }
                else
                {
                    provider.Dialect.Should().BeSameAs(MySqlDialect.Instance);
                }

                using (var command = provider.CreateCommand(
                    "create temporary table nextorm_s4_row (Id int not null primary key, Label varchar(40) not null) engine=InnoDB"))
                    command.ExecuteNonQuery();

                var facade = new ApplicationContext(session);
                facade.Session.Should().BeSameAs(session);
                facade.Rows.Session.Should().BeSameAs(session);
                facade.Rows.DataContext.Should().BeSameAs(provider);
                Insert(facade, 1).Should().Be(1);

                var loaded = facade.Rows.ToList().Should().ContainSingle().Which;
                loaded.Label = "untracked";
                session.From<Row>().Single().Label.Should().Be("stored");

                using (var transaction = ((ITransactionManager)provider).BeginTransaction())
                {
                    Insert(facade, 2).Should().Be(1);
                    session.From<Row>().ToList().Should().HaveCount(2);
                    transaction.Rollback();
                }
                session.From<Row>().Single().Id.Should().Be(1);
            }
            finally
            {
                await Release(session, asynchronous);
            }

            FluentActions.Invoking(owned.Open).Should().Throw<ObjectDisposedException>();

            using (var create = connection.CreateCommand())
            {
                create.CommandText = "create temporary table if not exists nextorm_s4_row (Id int not null primary key, Label varchar(40) not null) engine=InnoDB";
                create.ExecuteNonQuery();
            }
            var borrowed = createBorrowed(connection, new DataContextBuilder(), serverVersion);
            try
            {
                borrowed.GetConnection().Should().BeSameAs(connection);
                var facade = new ApplicationContext(borrowed);
                var id = asynchronous ? 2 : 1;
                Insert(facade, id).Should().Be(1);
                facade.Rows.Query().Where(row => row.Id == id).Single().Label = "not persisted after release";
            }
            finally
            {
                await Release(borrowed, asynchronous);
            }
            connection.State.Should().Be(ConnectionState.Open);
            using var probe = connection.CreateCommand();
            probe.CommandText = "select Label from nextorm_s4_row where Id = " + (asynchronous ? "2" : "1");
            probe.ExecuteScalar().Should().Be("stored");
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"async={asynchronous}; owned reopen rejected as disposed; borrowed remains open; explicit insert=1; rollback observed; after release=stored");
        }
    }

    private static int Insert(ApplicationContext facade, int id)
        => facade.Rows.MakeInsert().Value(row => row.Id, id).Value(row => row.Label, "stored").Insert();

    private static ValueTask Release(IDataSession session, bool asynchronous)
    {
        if (asynchronous)
            return session.DisposeAsync();

        session.Dispose();
        return ValueTask.CompletedTask;
    }

    private sealed class ApplicationContext(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    [SqlTable("nextorm_s4_row")]
    public sealed class Row
    {
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }
}
