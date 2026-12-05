using System.Data;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

public sealed class QueryPreparerRawPolicyTests
{
    [Fact]
    public void NamedSourceClassification_RequiresMappedTableMetadata()
    {
        var command = new QueryCommand(null, new QueryDefinition { SrcType = typeof(MappedRow) }, typeof(MappedRow));

        command.From = new FromExpression("qp_rows");
        command.ContainsRawSql(includeUnmappedSqlSources: true).Should().BeTrue();

        command.From = new FromExpression("qp_rows", schema: null, isAutoMapped: false, sourceIsInterface: false);
        command.ContainsRawSql(includeUnmappedSqlSources: true).Should().BeFalse();
    }

    [Fact]
    public void UnmappedTableFunctionPlan_UsesTheExistingRawPolicyOnExecution()
    {
        using var permissive = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var restricted = new SqliteDataContext(connection, new DataContextBuilder { DisallowRawSql = true });
        var plan = permissive.From(() => SqlFunctions.Sqlite.json_each("[\"a\"]"))
            .Select(row => row.Value).PrepareBuffered(new PrepareOptions(), TestContext.Current.CancellationToken);

        plan.ToList(permissive).Should().Equal("a");
        FluentActions.Invoking(() => plan.ToList(restricted)).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        FluentActions.Invoking(() => restricted.From(() => SqlFunctions.Sqlite.json_each("[\"a\"]"))
            .Select(row => row.Value).ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        connection.State.Should().Be(ConnectionState.Closed);
    }

    [Fact]
    public void MappedProjectionAndCte_RemainOrdinaryUnderTheRawPolicy()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var seed = connection.CreateCommand();
        seed.CommandText = "create table qp_rows (id integer); insert into qp_rows values (42);";
        seed.ExecuteNonQuery();
        using var context = new SqliteDataContext(connection, new DataContextBuilder { DisallowRawSql = true });

        var source = context.From<MappedRow>().Select(row => new { row.Id }).AsCte("qp_mapped");
        for (var i = 0; i < 2; i++)
            context.From(source).Select(row => row.Id).ToList().Should().Equal(42);
    }

    [Fact]
    public void ReusedMappedPlan_RemainsNonRawInARestrictedContext()
    {
        using var permissive = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var restricted = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder { DisallowRawSql = true });
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = permissive.From<MappedRow>().WithTag("mapped raw-policy cache reuse").Select(row => row.Id);
        var second = restricted.From<MappedRow>().WithTag("mapped raw-policy cache reuse").Select(row => row.Id);

        var original = (DbPreparedQueryCommand<int>)permissive.GetPreparedQueryCommand(first, false, true, cancellationToken);
        var reused = (DbPreparedQueryCommand<int>)restricted.GetPreparedQueryCommand(second, false, true, cancellationToken);

        reused.Should().BeSameAs(original);
        reused.UsesRawSql.Should().BeFalse();
    }

    [Fact]
    public void ReusedTableFunctionPlan_EnforcesThePolicyOfTheExecutingContext()
    {
        using var permissive = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var restricted = new SqliteDataContext(connection, new DataContextBuilder { DisallowRawSql = true });
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = TableFunctionQuery(permissive);
        var second = TableFunctionQuery(restricted);

        var original = permissive.GetPreparedQueryCommand(first, false, true, cancellationToken);
        var reused = restricted.GetPreparedQueryCommand(second, false, true, cancellationToken);

        reused.Should().BeSameAs(original);
        first.ToList().Should().Equal("cache");
        FluentActions.Invoking(() => second.ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        connection.State.Should().Be(ConnectionState.Closed);

        static QueryCommand<string?> TableFunctionQuery(SqliteDataContext context) =>
            context.From(() => SqlFunctions.Sqlite.json_each("[\"cache\"]"))
                .WithTag("table function raw-policy cache reuse").Select(row => row.Value);
    }

    [SqlTable("qp_rows")]
    private sealed class MappedRow
    {
        public int Id { get; set; }
    }
}
