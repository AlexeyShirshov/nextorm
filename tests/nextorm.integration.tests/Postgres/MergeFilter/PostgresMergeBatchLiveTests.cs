using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// #652: a typed upsert (<c>MergeBuilder</c>) as a step of a PostgreSQL batch. The table is a
/// temporary table on the held connection, so it exists only on that one backend session: the
/// writes, the typed read that observes them and the in-batch <c>pg_backend_pid()</c> all have to
/// run on that session for the assertions to hold. A late failing step proves the physical batch
/// rolls back without any caller-managed transaction. Live PostgreSQL only (external endpoint).
/// </summary>
[Collection("Postgres")]
public sealed class PostgresMergeBatchLiveTests
{
    [SqlTable("merge_batch_652_target")]
    public sealed class MergeBatch652Row
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("status")]
        public string? Status { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }

    private static MergeBuilder<MergeBatch652Row> Upsert(PostgresDataContext context, params MergeBatch652Row[] rows)
        => context.CreateMergeBuilder<MergeBatch652Row>()
            .Using(rows)
            .OnKeys()
            .WhenMatchedUpdate()
            .WhenNotMatchedInsert();

    private static (NpgsqlConnection Connection, PostgresDataContext Context, NpgsqlCommand Command) CreateLiveContext()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TEMP TABLE merge_batch_652_target (
                id integer NOT NULL PRIMARY KEY,
                status text,
                amount integer NOT NULL);
            """;
        command.ExecuteNonQuery();

        var context = new PostgresDataContext(connection, new DataContextBuilder());
        return (connection, context, command);
    }

    private static List<(int Id, string? Status, int Amount)> Snapshot(NpgsqlCommand command)
    {
        command.CommandText = "SELECT id, status, amount FROM pg_temp.merge_batch_652_target ORDER BY id";
        using var reader = command.ExecuteReader();
        var rows = new List<(int, string?, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt32(2)));
        return rows;
    }

    private static int BackendPid(NpgsqlCommand command)
    {
        command.CommandText = "SELECT pg_backend_pid()";
        return (int)command.ExecuteScalar()!;
    }

    [Fact]
    public void MergeBatch_MatchedKeyUpdatesAndUnmatchedKeyInserts_ReadSeesBothOnOneSession()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        command.CommandText = "INSERT INTO pg_temp.merge_batch_652_target VALUES (1, 'before', 10)";
        command.ExecuteNonQuery();
        var outsidePid = BackendPid(command);

        var rows = context.CreateBatchBuilder()
            .Merge(Upsert(context,
                new MergeBatch652Row { Id = 1, Status = "upd'ated", Amount = 11 },
                new MergeBatch652Row { Id = 2, Status = "inserted", Amount = 20 }))
            .Query(context.From<MergeBatch652Row>()
                .OrderBy(x => x.Id)
                .Select(x => new
                {
                    x.Id,
                    x.Status,
                    x.Amount,
                    Pid = SqlFunctions.Sql.pg_backend_pid(),
                }))
            .ToList();

        rows.Should().HaveCount(2, "the matched key is updated in place and the unmatched key is inserted; no duplicate");
        rows[0].Id.Should().Be(1);
        rows[0].Status.Should().Be("upd'ated", "the apostrophe travels as a bound parameter value");
        rows[0].Amount.Should().Be(11);
        rows[1].Id.Should().Be(2);
        rows[1].Status.Should().Be("inserted");
        rows[1].Amount.Should().Be(20);
        rows.Should().OnlyContain(row => row.Pid == outsidePid,
            "the typed read ran on the same backend session as the connection that owns the temporary table");
        Snapshot(command).Should().Equal([(1, (string?)"upd'ated", 11), (2, (string?)"inserted", 20)]);
    }

    [Fact]
    public void MergeBatch_LaterUpsertSeesEarlierUpsertInTheSameBatch()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        var rows = context.CreateBatchBuilder()
            .Merge(Upsert(context, new MergeBatch652Row { Id = 5, Status = "first", Amount = 1 }))
            .Merge(Upsert(context, new MergeBatch652Row { Id = 5, Status = "second", Amount = 2 }))
            .Query(context.From<MergeBatch652Row>()
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Status, x.Amount }))
            .ToList();

        rows.Should().ContainSingle().Which.Status.Should().Be("second",
            "the second upsert matched the row the first upsert inserted earlier in the same batch");
        Snapshot(command).Should().Equal([(5, (string?)"second", 2)]);
    }

    [Fact]
    public void MergeBatch_LateStepFails_EarlierUpsertIsNotPersisted()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        command.CommandText = "INSERT INTO pg_temp.merge_batch_652_target VALUES (1, 'before', 10)";
        command.ExecuteNonQuery();
        var before = Snapshot(command);

        Action act = () => context.CreateBatchBuilder()
            .Merge(Upsert(context,
                new MergeBatch652Row { Id = 1, Status = "must-not-stick", Amount = 99 },
                new MergeBatch652Row { Id = 3, Status = "must-not-appear", Amount = 30 }))
            .Raw("SELECT 1/0")
            .Query(context.From<MergeBatch652Row>().Select(x => new { x.Id }))
            .ToList();

        FluentActions.Invoking(act).Should().Throw<PostgresException>()
            .Which.SqlState.Should().Be("22012", "the late step fails after the upsert step ran");
        Snapshot(command).Should().Equal(before,
            "the physical batch rolls back on its own; no caller transaction was begun");
    }
}
