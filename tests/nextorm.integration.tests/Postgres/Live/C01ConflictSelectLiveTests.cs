using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class C01ConflictSelectLiveTests
{
    [Fact]
    public async Task ConcurrentCallsReturnOneInsertedRowWithoutUpdatingIt()
    {
        using var fixture = new Scenario();
        using var first = fixture.OpenContext();
        using var second = fixture.OpenContext();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var left = Insert(first, "left");
        var right = Insert(second, "right");
        start.SetResult();
        var rows = await Task.WhenAll(left, right);
        rows[0].Should().Be(rows[1]);
        rows[0].Key.Should().Be("shared");
        rows[0].Payload.Should().BeOneOf("left", "right");

        async Task<RowProjection> Insert(C01Context context, string payload)
        {
            await start.Task;
            return await context.CreateInsertBuilder<Row>()
                .Value(row => row.Key, "shared").Value(row => row.Payload, payload)
                .Returning(row => new RowProjection(row.Key, row.Payload))
                .OnConflictDoSelect(row => row.Key, null)
                .SingleAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(ConflictSelectLock.None)]
    [InlineData(ConflictSelectLock.Update)]
    [InlineData(ConflictSelectLock.NoKeyUpdate)]
    [InlineData(ConflictSelectLock.Share)]
    [InlineData(ConflictSelectLock.KeyShare)]
    public void ConflictWhereAndProjectionUseTheExistingRow(ConflictSelectLock mode)
    {
        using var fixture = new Scenario();
        using var context = fixture.OpenContext();
        Operation("existing").ToList().Should().ContainSingle()
            .Which.Should().Be(new RowProjection("key", "incoming"));
        Operation("incoming").ToList().Should().ContainSingle()
            .Which.Should().Be(new RowProjection("key", "incoming"));
        Operation("does-not-match").ToList().Should().BeEmpty();

        InsertReturningBuilder<Row, RowProjection> Operation(string expected)
            => context.CreateInsertBuilder<Row>()
                .Value(row => row.Key, "key").Value(row => row.Payload, "incoming")
                .Returning(row => new RowProjection(row.Key, row.Payload))
                .OnConflictDoSelect(row => row.Key, row => row.Payload == expected, mode);
    }

    [Fact]
    public void GlobalFilterRefusesToReturnHiddenConflict()
    {
        using var fixture = new Scenario();
        fixture.Execute($"INSERT INTO {fixture.Schema}.c01_rows VALUES ('hidden', 'secret')");
        using var context = fixture.OpenContext();
        context.From<FilteredRow>(mapping => mapping.HasQueryFilter("visible", (row, _) => row.Payload != "secret"));
        var operation = context.CreateInsertBuilder<FilteredRow>()
            .Value(row => row.Key, "hidden").Value(row => row.Payload, "incoming")
            .Returning(row => row.Payload)
            .OnConflictDoSelect(row => row.Key, null);

        FluentActions.Invoking(() => operation.ToList()).Should().Throw<NotSupportedException>()
            .WithMessage("*target with global query filters*");
    }

    [SqlTable("c01_rows")]
    public sealed class Row
    {
        [Column("row_key")]
        public string Key { get; set; } = string.Empty;
        [Column("payload")]
        public string Payload { get; set; } = string.Empty;
    }

    [SqlTable("c01_rows")]
    public sealed class FilteredRow
    {
        [Column("row_key")]
        public string Key { get; set; } = string.Empty;
        [Column("payload")]
        public string Payload { get; set; } = string.Empty;
    }

    public sealed record RowProjection(string Key, string Payload);

    private sealed class C01Context(string connectionString)
        : PostgresDataContext(connectionString, new DataContextBuilder(), new Version(19, 0));

    private sealed class Scenario : IDisposable
    {
        private readonly string _external;
        public string Schema { get; } = $"nextorm_c01_{Guid.NewGuid():N}";

        public Scenario()
        {
            if (!PostgresContainer.IsExternallyConfigured)
                throw new InvalidOperationException("C01 requires the explicitly configured external PostgreSQL 19 endpoint.");

            _external = PostgresContainer.ConnectionString;
            using var connection = new NpgsqlConnection(_external);
            connection.Open();
            connection.PostgreSqlVersion.Should().Be(new Version(19, 0));
            Execute($"""
                CREATE SCHEMA {Schema};
                CREATE TABLE {Schema}.c01_rows (row_key text PRIMARY KEY, payload text NOT NULL);
                CREATE FUNCTION {Schema}.reject_update() RETURNS trigger LANGUAGE plpgsql
                AS $$ BEGIN RAISE EXCEPTION 'C01 must not execute UPDATE'; END; $$;
                CREATE TRIGGER reject_update BEFORE UPDATE ON {Schema}.c01_rows
                    FOR EACH ROW EXECUTE FUNCTION {Schema}.reject_update();
                """);
        }

        public C01Context OpenContext()
            => new(new NpgsqlConnectionStringBuilder(_external) { SearchPath = Schema, Pooling = false }.ConnectionString);

        public void Execute(string sql)
        {
            using var connection = new NpgsqlConnection(_external);
            connection.Open();
            using var command = new NpgsqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        public void Dispose() => Execute($"DROP SCHEMA {Schema} CASCADE");
    }
}
