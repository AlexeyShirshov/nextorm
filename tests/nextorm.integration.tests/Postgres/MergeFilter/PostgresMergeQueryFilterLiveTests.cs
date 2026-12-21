using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// #589: a full-MERGE <c>ThenInsert(assignments)</c> under an active target query filter. The INSERT
/// projection is allowed when every column the filter reads is written as a direct same-name source
/// read (the written value is then the pre-validated source value); the filter stays in the MERGE
/// <c>ON</c>, so a same-key row owned by another tenant is not matched. Unsupported projections are
/// rejected before any row is written. Live PostgreSQL only (external endpoint, PG 15+ MERGE).
/// </summary>
[Collection("Postgres")]
public sealed class PostgresMergeQueryFilterLiveTests
{
    private const string TenantKey = "merge_filter_589_tenant";

    [SqlTable("merge_filter_589_target")]
    public sealed class MergeFilter589Row
    {
        [Key]
        [Column("tenant_id")]
        public int TenantId { get; set; }

        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    private static (NpgsqlConnection Connection, PostgresDataContext Context, NpgsqlCommand Command) CreateLiveContext()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TEMP TABLE merge_filter_589_target (
                tenant_id integer NOT NULL,
                id integer NOT NULL,
                name text,
                PRIMARY KEY (tenant_id, id));
            """;
        command.ExecuteNonQuery();

        var context = new PostgresDataContext(connection, new DataContextBuilder());
        context.Properties[TenantKey] = 1;
        context.From<MergeFilter589Row>(b => b
            .HasQueryFilter("tenant", (e, c) => e.TenantId == (int)c.Properties[TenantKey]));
        return (connection, context, command);
    }

    private static List<(int TenantId, int Id, string? Name)> Snapshot(NpgsqlCommand command)
    {
        command.CommandText = "SELECT tenant_id, id, name FROM pg_temp.merge_filter_589_target ORDER BY tenant_id, id";
        using var reader = command.ExecuteReader();
        var rows = new List<(int, int, string?)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return rows;
    }

    [Fact]
    public void FullMerge_ExpressionInsert_TwoTenantsSharingMatchKey_ShouldInsertFilteredTenantRowOnly()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        command.CommandText = "INSERT INTO pg_temp.merge_filter_589_target VALUES (2, 1, 'other-tenant')";
        command.ExecuteNonQuery();
        Snapshot(command).Should().Equal([(2, 1, (string?)"other-tenant")], "pre-state: only the other tenant has match key id=1");

        context.CreateMergeBuilder<MergeFilter589Row>()
            .Using(new MergeFilter589Row { TenantId = 1, Id = 1, Name = "mine" })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = source.TenantId, Name = source.Name })
            .Merge();

        Snapshot(command).Should().Equal([(1, 1, (string?)"mine"), (2, 1, (string?)"other-tenant")]);
    }

    [Fact]
    public void FullMerge_ExpressionInsert_WrongTenantSource_ShouldRejectWithoutWritingRows()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        command.CommandText = "INSERT INTO pg_temp.merge_filter_589_target VALUES (1, 7, 'keep')";
        command.ExecuteNonQuery();
        var before = Snapshot(command);

        var act = () => context.CreateMergeBuilder<MergeFilter589Row>()
            .Using(new MergeFilter589Row { TenantId = 2, Id = 8, Name = "wrong" })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = source.TenantId, Name = source.Name })
            .Merge();

        act.Should().Throw<QueryFilterException>("the written row would belong to another tenant");
        Snapshot(command).Should().Equal(before, "the rejected attempt writes no rows");
    }

    [Fact]
    public void FullMerge_ExpressionInsert_WrongTenantConstantProjection_ShouldRejectWithoutWritingRows()
    {
        var (connection, context, command) = CreateLiveContext();
        using var _connection = connection;
        using var _context = context;
        using var _command = command;

        command.CommandText = "INSERT INTO pg_temp.merge_filter_589_target VALUES (1, 7, 'keep')";
        command.ExecuteNonQuery();
        var before = Snapshot(command);

        var act = () => context.CreateMergeBuilder<MergeFilter589Row>()
            .Using(new MergeFilter589Row { TenantId = 1, Id = 9, Name = "wrong" })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = 2, Name = source.Name })
            .Merge();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*MERGE expression INSERT with active target filters is not supported*");
        Snapshot(command).Should().Equal(before, "the rejected attempt writes no rows");
    }
}
