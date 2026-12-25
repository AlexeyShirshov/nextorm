using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Live regression tests for #501: a correlated <c>CrossJoin</c> chain over SQLite
/// <c>json_each</c> table functions must prepare and execute on a used
/// <see cref="SqliteDataContext"/> — on repeat preparation on the same context and as the
/// first correlated query after any other prepared query — with the plan cache enabled and
/// disabled. A fresh context alone is not the fix.
/// </summary>
public class Issue501CorrelatedTvfReprepareTests
{
    private static SqliteConnection CreateSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText =
            "CREATE TABLE instruction_state(session_id TEXT, initial_values TEXT, current_values TEXT);"
            + "INSERT INTO instruction_state VALUES('s1', '{\"a\":\"h1\"}', '{\"a\":\"h2\"}');";
        cmd.ExecuteNonQuery();
        return connection;
    }

    private static SqliteDataContext NewDb(SqliteConnection connection, bool queryCacheEnabled)
        => new(connection, new DataContextBuilder().UseQuotedIdentifiers().UseQueryCache(queryCacheEnabled));

    private static JoinedEntityBuilder<Issue501InstructionState, SqlFunctions.IJsonEachRow, SqlFunctions.IJsonEachRow> Q(SqliteDataContext db)
        => db.From<Issue501InstructionState>()
            .CrossJoin(i => SqlFunctions.Sqlite.json_each(SqlFunctions.Sqlite.json_array(
                SqlFunctions.Sqlite.json(i.InitialValues),
                SqlFunctions.Sqlite.json(i.CurrentValues))))
            .CrossJoin(row => SqlFunctions.Sqlite.json_each(row.Item2.Value));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CorrelatedTvfChain_FirstAndSecondPrepareOnSameContext_BothTrue(bool queryCacheEnabled)
    {
        using var connection = CreateSeededConnection();
        using var ctx = NewDb(connection, queryCacheEnabled);

        (await Q(ctx).AnyAsync(CancellationToken.None)).Should().BeTrue("501-C1: first prepare on a fresh context");
        (await Q(ctx).AnyAsync(CancellationToken.None)).Should().BeTrue("501-C2: repeat prepare on the same context");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CorrelatedTvfChain_AfterSimpleQueryOnSameContext_BothTrue(bool queryCacheEnabled)
    {
        using var connection = CreateSeededConnection();
        using var ctx = NewDb(connection, queryCacheEnabled);

        (await ctx.From<Issue501InstructionState>().AnyAsync(CancellationToken.None)).Should().BeTrue("501-C3: simple query first");
        (await Q(ctx).AnyAsync(CancellationToken.None)).Should().BeTrue("501-C3: first correlated query after the simple query");
    }
}

[Table("instruction_state")]
internal sealed class Issue501InstructionState
{
    [Column("session_id")] public string? SessionId { get; set; }
    [Column("initial_values")] public string InitialValues { get; set; } = null!;
    [Column("current_values")] public string CurrentValues { get; set; } = null!;
}
