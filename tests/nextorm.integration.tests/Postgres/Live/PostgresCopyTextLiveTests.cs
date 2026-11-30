using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresCopyTextLiveTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SkipsTwoHeadersAndNullsOnlyTheInvalidField(bool csv)
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await Open(token);
        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var source = new StringReader(csv
            ? "first header\nsecond header\n1,bad,\"first, item\"\n2,42,second\n"
            : "first header\nsecond header\n1\tbad\tfirst, item\n2\t42\tsecond\n");

        await context.CopyText("pg_temp", "copy_text_rows", source, csv, headerLines: 2,
            setNullOnConversionError: true, token);

        var rows = context.From<ImportedRow>().OrderBy(row => row.Id).ToList();
        rows.Select(row => row.Id).Should().Equal(1, 2);
        rows.Select(row => row.Amount).Should().Equal(null, 42);
        rows.Select(row => row.Label).Should().Equal("first, item", "second");
    }

    [Fact]
    public async Task DefaultErrorActionDoesNotInsertThePartialInput()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await Open(token);
        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var source = new StringReader("1,4,first\n2,bad,second\n");
        var import = () => context.CopyText("pg_temp", "copy_text_rows", source, csv: true, headerLines: 0,
            setNullOnConversionError: false, token);

        (await import.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("22P02");
        context.From<ImportedRow>().ToList().Should().BeEmpty();
    }

    private static async Task<NpgsqlConnection> Open(CancellationToken token)
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        try
        {
            await connection.OpenAsync(token);
            Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
            await using var setup = connection.CreateCommand();
            setup.CommandText = "CREATE TEMP TABLE copy_text_rows (id integer NOT NULL, amount integer, label text NOT NULL)";
            await setup.ExecuteNonQueryAsync(token);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    [SqlTable("copy_text_rows")]
    public sealed class ImportedRow
    {
        public int Id { get; set; }
        public int? Amount { get; set; }
        public string Label { get; set; } = string.Empty;
    }
}
