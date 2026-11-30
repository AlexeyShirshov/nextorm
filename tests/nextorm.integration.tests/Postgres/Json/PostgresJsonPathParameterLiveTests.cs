using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresJsonPathParameterLiveTests
{
    [Fact]
    public void StringPathParametersDriveScalarJsonPathQueries()
    {
        using var connection = Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE pg19_jsonpath_probe (id integer); INSERT INTO pg19_jsonpath_probe VALUES (1);";
            setup.ExecuteNonQuery();
        }

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var json = JsonDocument.Parse("""{"values":[1,2],"name":"alpha"}""");
        var jsonText = json.RootElement.GetRawText();
        var arrayPath = "$.values[*]";
        var firstPath = "$.values[0]";
        var valuePath = "$.name";
        var predicate = "$.values[0] == 1";
        var row = context.From<ProbeRow>().Select(_ => new
        {
            Exists = SqlFunctions.Postgres.jsonb_path_exists(json, arrayPath),
            Match = SqlFunctions.Postgres.jsonb_path_match(json, predicate),
            Array = SqlFunctions.Postgres.jsonb_path_query_array(json, arrayPath),
            First = SqlFunctions.Postgres.jsonb_path_query_first(json, firstPath),
            SqlExists = SqlFunctions.Postgres.json_exists(json, firstPath, true),
            SqlQuery = SqlFunctions.Postgres.json_query(json, firstPath),
            SqlValue = SqlFunctions.Postgres.json_value(json, valuePath),
            TzExists = SqlFunctions.Postgres.jsonb_path_exists_tz(jsonText, arrayPath, "{}", false),
            TzMatch = SqlFunctions.Postgres.jsonb_path_match_tz(jsonText, predicate, "{}", false),
            TzArray = SqlFunctions.Postgres.jsonb_path_query_array_tz(jsonText, arrayPath, "{}", false),
            TzFirst = SqlFunctions.Postgres.jsonb_path_query_first_tz(jsonText, firstPath, "{}", false)
        }).First();

        row.Exists.Should().BeTrue();
        row.Match.Should().BeTrue();
        row.First.Should().Be("1");
        row.SqlExists.Should().BeTrue();
        row.SqlQuery.Should().Be("1");
        row.SqlValue.Should().Be("alpha");
        using var array = JsonDocument.Parse(row.Array!);
        array.RootElement.EnumerateArray().Select(x => x.GetInt32()).Should().Equal(1, 2);
        row.TzExists.Should().BeTrue();
        row.TzMatch.Should().BeTrue();
        row.TzFirst.Should().Be("1");
        using var tzArray = JsonDocument.Parse(row.TzArray!);
        tzArray.RootElement.EnumerateArray().Select(x => x.GetInt32()).Should().Equal(1, 2);
    }

    [Fact]
    public void StringPathParameterWorksInJsonPathTableFunction()
    {
        using var connection = Open();
        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var json = JsonDocument.Parse("""{"values":[3,7]}""");
        var path = "$.values[*]";
        var values = context.From(() => SqlFunctions.Postgres.jsonb_path_query(json, SqlFunctions.Postgres.jsonpath(path)))
            .Select(row => row.Value).ToList();
        var jsonText = json.RootElement.GetRawText();
        var tzValues = context.From(() => SqlFunctions.Postgres.jsonb_path_query_tz(jsonText, path, "{}", false))
            .Select(row => row.Value).ToList();

        values.Should().Equal("3", "7");
        tzValues.Should().Equal("3", "7");
    }

    private static NpgsqlConnection Open()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        try
        {
            connection.Open();
            Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    [SqlTable("pg19_jsonpath_probe")]
    public sealed class ProbeRow
    {
        public int Id { get; set; }
    }
}
