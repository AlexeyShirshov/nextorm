using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresCopyRejectLimitLiveTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pg18_SucceedsAtLimitAndFailsAboveIt(bool csv)
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        await connection.OpenAsync(token);
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TEMP TABLE copy_reject_rows (id integer NOT NULL, amount integer NOT NULL)";
        await command.ExecuteNonQueryAsync(token);
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        using var atLimit = new StringReader(csv ? "1,10\n2,bad\n3,30\n" : "1\t10\n2\tbad\n3\t30\n");
        await context.CopyTextWithRejectLimit("pg_temp", "copy_reject_rows", atLimit, csv, 1, token);
        command.CommandText = "SELECT array_agg(id ORDER BY id) FROM copy_reject_rows";
        ((int[])(await command.ExecuteScalarAsync(token))!).Should().Equal(1, 3);

        using var aboveLimit = new StringReader(csv
            ? "4,40\n5,bad\n6,bad\n7,70\n"
            : "4\t40\n5\tbad\n6\tbad\n7\t70\n");
        var import = () => context.CopyTextWithRejectLimit("pg_temp", "copy_reject_rows", aboveLimit, csv, 1, token);
        var failure = (await import.Should().ThrowAsync<PostgresException>()).Which;
        failure.SqlState.Should().Be("22P02");
        failure.MessageText.Should().Contain("REJECT_LIMIT");
        ((int[])(await command.ExecuteScalarAsync(token))!).Should().Equal(1, 3);
    }
}
