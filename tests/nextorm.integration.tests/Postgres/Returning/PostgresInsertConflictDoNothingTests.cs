using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresInsertConflictDoNothingTests
{
    [Fact]
    public void ValuesReturningContainsOnlyNewRows()
    {
        using var fixture = new Scenario();
        using var context = fixture.OpenContext();
        var insert = context.CreateInsertBuilder<Operation>()
            .Values([new Operation { Id = 1, Payload = "duplicate" }, new Operation { Id = 2, Payload = "new" }])
            .OnConflictDoNothing().Returning(row => row.Id);

        insert.ToList().Should().Equal(2);
        insert.ToList().Should().BeEmpty();
        context.From<Operation>().Where(row => row.Id == 1).Select(row => row.Payload).Single()
            .Should().Be("existing");
    }

    [Fact]
    public async Task SelectReturningFeedsADependentInsert()
    {
        using var fixture = new Scenario();
        using var context = fixture.OpenContext();
        var operations = context.With("inserted", context.CreateInsertBuilder<Operation>()
            .Values(context.From<Incoming>(), row => new { row.Id, row.Payload })
            .OnConflictDoNothing().Returning(row => new { row.Id, row.Payload }));
        var outbox = context.CreateInsertBuilder<OutboxItem>()
            .Values(operations.From("inserted"), row => new { row.Id, row.Payload });

        var cancellationToken = TestContext.Current.CancellationToken;
        (await outbox.InsertAsync(cancellationToken)).Should().Be(1);
        (await outbox.InsertAsync(cancellationToken)).Should().Be(0);
        context.From<OutboxItem>().Select(row => row.Id).ToList().Should().Equal(2);
        context.From<Operation>().Where(row => row.Id == 1).Select(row => row.Payload).Single()
            .Should().Be("existing");
    }

    [Fact]
    public async Task ConcurrentConflictDoesNotDiscardOtherRows()
    {
        using var fixture = new Scenario();
        using var first = fixture.OpenContext();
        using var secondConnection = fixture.OpenConnection();
        using var second = new PostgresDataContext(secondConnection, new DataContextBuilder());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        using (var transaction = ((ITransactionManager)first).BeginTransaction())
        {
            Insert(first, "winner", 4).ToList().Should().BeEquivalentTo([3, 4]);
            var competingInsert = Insert(second, "loser", 5).ToListAsync(timeout.Token);
            await fixture.WaitUntilBlocked(secondConnection.ProcessID, timeout.Token);
            transaction.Commit();

            (await competingInsert).Should().Equal(5);
        }

        first.From<Operation>().Where(row => row.Id == 3).Select(row => row.Payload).Single()
            .Should().Be("winner");

        static InsertReturningBuilder<Operation, int> Insert(PostgresDataContext context, string payload, int otherId)
            => context.CreateInsertBuilder<Operation>()
                .Values([new Operation { Id = 3, Payload = payload }, new Operation { Id = otherId, Payload = payload }])
                .OnConflictDoNothing().Returning(row => row.Id);
    }

    [SqlTable("operations")]
    public sealed class Operation : Row;

    [SqlTable("incoming")]
    public sealed class Incoming : Row;

    [SqlTable("outbox")]
    public sealed class OutboxItem : Row;

    public abstract class Row
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("payload")]
        public string Payload { get; set; } = string.Empty;
    }

    private sealed class Scenario : IDisposable
    {
        private readonly string _schema = $"nextorm_conflict_{Guid.NewGuid():N}";
        private readonly string _connectionString = PostgresContainer.ConnectionString;

        internal Scenario() => Execute($"""
            CREATE SCHEMA {_schema};
            CREATE TABLE {_schema}.operations (id integer PRIMARY KEY, payload text NOT NULL);
            CREATE TABLE {_schema}.incoming (LIKE {_schema}.operations INCLUDING ALL);
            CREATE TABLE {_schema}.outbox (LIKE {_schema}.operations INCLUDING ALL);
            INSERT INTO {_schema}.operations VALUES (1, 'existing');
            INSERT INTO {_schema}.incoming VALUES (1, 'duplicate'), (2, 'new');
            """);

        internal PostgresDataContext OpenContext()
            => new(ScopedConnectionString(), new DataContextBuilder());

        internal NpgsqlConnection OpenConnection()
        {
            var connection = new NpgsqlConnection(ScopedConnectionString());
            connection.Open();
            return connection;
        }

        internal async Task WaitUntilBlocked(int processId, CancellationToken cancellationToken)
        {
            using var connection = OpenConnection();
            using var command = new NpgsqlCommand("SELECT cardinality(pg_blocking_pids(@pid)) > 0", connection);
            command.Parameters.AddWithValue("pid", processId);
            while (await command.ExecuteScalarAsync(cancellationToken) is not true)
                await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }

        private string ScopedConnectionString()
            => new NpgsqlConnectionStringBuilder(_connectionString) { SearchPath = _schema, Pooling = false }.ConnectionString;

        private void Execute(string sql)
        {
            using var connection = new NpgsqlConnection(_connectionString);
            connection.Open();
            using var command = new NpgsqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        public void Dispose() => Execute($"DROP SCHEMA {_schema} CASCADE");
    }
}
