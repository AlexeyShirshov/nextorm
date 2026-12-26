using System.Data;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core.Repositories;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class SqliteDataSessionTests
{
    private const string ConnectionString = "Data Source=:memory:;Pooling=False";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedConnectionSupportsExplicitWritesAndIsDisposedBySession(bool asynchronous)
    {
        DataSession provider = new SqliteDataSession(ConnectionString, new DataContextBuilder());
        IDataSession session = provider;
        var connection = provider.GetConnection();
        var disposed = 0;
        connection.Disposed += (_, _) => disposed++;
        try
        {
            provider.EnsureConnectionOpen();
            using (var create = connection.CreateCommand())
            {
                create.CommandText = "create table session_row (Id integer primary key, Label text not null)";
                create.ExecuteNonQuery();
            }

            var facade = new ApplicationContext(session);
            facade.Session.Should().BeSameAs(session);
            facade.Rows.Session.Should().BeSameAs(session);
            facade.DataContext.Should().BeSameAs(provider);
            facade.Rows.DataContext.Should().BeSameAs(provider);
            facade.Rows.Should().BeSameAs(facade.Rows);

            (await facade.Rows.ToListAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
            var insert = facade.Rows.MakeInsert().Value(row => row.Id, 1).Value(row => row.Label, "original");
            facade.Session.From<Row>().ToList().Should().BeEmpty();
            insert.Insert().Should().Be(1);
            var loaded = (await facade.Rows.ToListAsync(TestContext.Current.CancellationToken)).Should().ContainSingle().Which;
            loaded.Label.Should().Be("original");
            loaded.Label = "untracked edit";
            facade.Session.From<Row>().Single().Label.Should().Be("original");
            disposed.Should().Be(0);
        }
        finally
        {
            await Release(session, asynchronous);
        }

        disposed.Should().Be(1);
        connection.State.Should().Be(ConnectionState.Closed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BorrowedConnectionRemainsUsableUntilOwnerDisposesIt(bool asynchronous)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        var disposed = 0;
        connection.Disposed += (_, _) => disposed++;
        var provider = new SqliteDataSession(connection, new DataContextBuilder());
        IDataSession session = provider;
        provider.GetConnection().Should().BeSameAs(connection);
        await Release(session, asynchronous);
        disposed.Should().Be(0);
        connection.State.Should().Be(ConnectionState.Open);

        using (var query = connection.CreateCommand())
        {
            query.CommandText = "select 42";
            query.ExecuteScalar().Should().Be(42L);
        }
        connection.Dispose();
        disposed.Should().Be(1);
    }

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

    [SqlTable("session_row")]
    public sealed class Row
    {
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }
}
