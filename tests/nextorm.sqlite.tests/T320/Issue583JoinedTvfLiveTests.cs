using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Live regression tests for #583: a query whose root and joined sources are both
/// SQLite <c>json_each</c> table functions must bind each call's own captured argument
/// and execute that binding on a real (in-process) SQLite database. Changing one
/// capture must refresh only that call's values on the same context.
/// </summary>
public class Issue583JoinedTvfLiveTests
{
    private static SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static SqliteDataContext NewDb(SqliteConnection connection)
        => new(connection, new DataContextBuilder().UseQuotedIdentifiers().UseQueryCache(true));

    [Fact]
    public void RootAndJoinedJsonEach_BindDistinctCapturesAndReturnCrossProduct()
    {
        using var connection = CreateConnection();
        using var ctx = NewDb(connection);
        var outerJson = "[10,20]";
        var innerJson = "[7,8,9]";

        Execute().Should().Equal(
            new { Outer = "10", Inner = "7" },
            new { Outer = "10", Inner = "8" },
            new { Outer = "10", Inner = "9" },
            new { Outer = "20", Inner = "7" },
            new { Outer = "20", Inner = "8" },
            new { Outer = "20", Inner = "9" });

        List<object> Execute()
            => ctx.From(() => SqlFunctions.Sqlite.json_each(outerJson))
                .CrossJoin(row => SqlFunctions.Sqlite.json_each(innerJson))
                .Select(p => new { Outer = p.Item1.Value, Inner = p.Item2.Value })
                .ToList()
                .OrderBy(r => r.Outer)
                .ThenBy(r => r.Inner)
                .Cast<object>()
                .ToList();
    }

    [Fact]
    public void JoinedCaptureChange_RefreshesOnlyJoinedValuesOnSameContext()
    {
        using var connection = CreateConnection();
        using var ctx = NewDb(connection);
        var outerJson = "[10,20]";
        var innerJson = "[7,8]";

        Execute().Should().Equal(
            new { Outer = "10", Inner = "7" },
            new { Outer = "10", Inner = "8" },
            new { Outer = "20", Inner = "7" },
            new { Outer = "20", Inner = "8" });

        innerJson = "[70]";
        Execute().Should().Equal(
            new object[]
            {
                new { Outer = "10", Inner = "70" },
                new { Outer = "20", Inner = "70" },
            },
            "changing only the joined capture must refresh only the joined values");

        outerJson = "[1]";
        Execute().Should().Equal(
            new object[] { new { Outer = "1", Inner = "70" } },
            "changing only the root capture must refresh only the root values");

        List<object> Execute()
            => ctx.From(() => SqlFunctions.Sqlite.json_each(outerJson))
                .CrossJoin(row => SqlFunctions.Sqlite.json_each(innerJson))
                .Select(p => new { Outer = p.Item1.Value, Inner = p.Item2.Value })
                .ToList()
                .OrderBy(r => r.Outer)
                .ThenBy(r => r.Inner)
                .Cast<object>()
                .ToList();
    }

    [Fact]
    public void JoinedJsonEach_StringConcatArgument_PreservesJsonTextOnLiveSqlite()
    {
        using var connection = CreateConnection();
        using var ctx = NewDb(connection);
        var outerJson = "[10,20]";
        var joined = new JoinedJsonHolder { Json = "[7,8,9]" };

        var rows = ctx.From(() => SqlFunctions.Sqlite.json_each(outerJson))
            .CrossJoin(row => SqlFunctions.Sqlite.json_each(joined.Json + ""))
            .Select(p => new { Outer = p.Item1.Value, Inner = p.Item2.Value })
            .ToList()
            .OrderBy(r => r.Outer)
            .ThenBy(r => r.Inner)
            .Cast<object>()
            .ToList();

        rows.Should().Equal(
            new object[]
            {
                new { Outer = "10", Inner = "7" },
                new { Outer = "10", Inner = "8" },
                new { Outer = "10", Inner = "9" },
                new { Outer = "20", Inner = "7" },
                new { Outer = "20", Inner = "8" },
                new { Outer = "20", Inner = "9" },
            },
            "the joined string-concat argument must keep its JSON text semantics on SQLite, not become numeric addition");
    }

    private sealed class JoinedJsonHolder
    {
        public string Json { get; set; } = "[7,8,9]";
    }
}
