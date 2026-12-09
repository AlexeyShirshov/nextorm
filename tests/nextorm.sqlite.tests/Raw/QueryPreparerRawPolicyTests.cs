using System.Data;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

public sealed class QueryPreparerRawPolicyTests
{
    [Fact]
    public Task EntityInterceptor_AndProcessRawPolicy_ApplyIndependently()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(
            nameof(EntityInterceptor_AndProcessRawPolicy_ApplyIndependently), restricted =>
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var seed = connection.CreateCommand();
        seed.CommandText = "create table qp_rows (id integer); insert into qp_rows values (42);";
        seed.ExecuteNonQuery();
        var interceptor = new EntityPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));

        var mapped = context.From<MappedRow>().Select(row => row.Id);
        mapped.ToList().Should().Equal(42);
        interceptor.Allowed = false;
        FluentActions.Invoking(() => mapped.ToList()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(MappedRow)}'*");
        interceptor.Allowed = true;

        var opaque = context.From(() => SqlFunctions.Sqlite.json_each("[\"opaque\"]")).Select(row => row.Value);
        if (restricted)
        {
            FluentActions.Invoking(() => opaque.ToList()).Should().Throw<InvalidOperationException>()
                .WithMessage("Raw SQL execution is disabled for this data context.");
        }
        else
        {
            // Raw SQL is allowed in this process: entity access does not claim its provenance and
            // the query executes; established pairs were already demanded above.
            opaque.ToList().Should().Equal("opaque");
        }

        interceptor.Calls.Should().Be(2);
    }, bothPolicies: true);

    [Fact]
    public Task BindEntity_EntityInterceptorCannotBypassRawPolicyOrOpaqueProvenance()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(
            nameof(BindEntity_EntityInterceptorCannotBypassRawPolicyOrOpaqueProvenance), restricted =>
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var interceptor = new EntityPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var bound = context.FromSql("select 42 as id")
            .BindEntity<MappedRow>(["id"])
            .Select(row => row.Id);

        if (restricted)
        {
            FluentActions.Invoking(() => bound.ToList()).Should().Throw<InvalidOperationException>()
                .WithMessage("Raw SQL execution is disabled for this data context.");
        }
        else
        {
            // BindEntity does not create entity-access provenance for the raw source, and entity
            // access does not deny it: the raw SQL policy alone governs this execution.
            bound.ToList().Should().Equal(42);
        }

        interceptor.Calls.Should().Be(0);
    }, bothPolicies: true);

    private sealed class EntityPolicy : IEntityAccessPolicy, IQueryInterceptor
    {
        public bool Allowed { get; set; } = true;
        public int Calls { get; private set; }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Calls++;
            return !Allowed;
        }
    }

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
    public Task UnmappedTableFunctionPlan_UsesTheExistingRawPolicyOnExecution()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(nameof(UnmappedTableFunctionPlan_UsesTheExistingRawPolicyOnExecution), restricted =>
    {
        using var origin = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var other = new SqliteDataContext(connection, new DataContextBuilder());
        var plan = origin.From(() => SqlFunctions.Sqlite.json_each("[\"a\"]"))
            .Select(row => row.Value).PrepareBuffered(new PrepareOptions(), TestContext.Current.CancellationToken);

        if (!restricted)
        {
            plan.ToList(origin).Should().Equal("a");
            plan.ToList(other).Should().Equal("a");
            return;
        }

        FluentActions.Invoking(() => plan.ToList(other)).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        FluentActions.Invoking(() => other.From(() => SqlFunctions.Sqlite.json_each("[\"a\"]"))
            .Select(row => row.Value).ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        connection.State.Should().Be(ConnectionState.Closed);
    }, bothPolicies: true);

    [Fact]
    public Task MappedProjectionAndCte_RemainOrdinaryUnderTheRawPolicy()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(nameof(MappedProjectionAndCte_RemainOrdinaryUnderTheRawPolicy), _ =>
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var seed = connection.CreateCommand();
        seed.CommandText = "create table qp_rows (id integer); insert into qp_rows values (42);";
        seed.ExecuteNonQuery();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());

        var source = context.From<MappedRow>().Select(row => new { row.Id }).AsCte("qp_mapped");
        for (var i = 0; i < 2; i++)
            context.From(source).Select(row => row.Id).ToList().Should().Equal(42);
    });

    [Fact]
    public Task ReusedMappedPlan_RemainsNonRawInARestrictedContext()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(nameof(ReusedMappedPlan_RemainsNonRawInARestrictedContext), _ =>
    {
        using var origin = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var restricted = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = origin.From<MappedRow>().WithTag("mapped raw-policy cache reuse").Select(row => row.Id);
        var second = restricted.From<MappedRow>().WithTag("mapped raw-policy cache reuse").Select(row => row.Id);

        var original = (DbPreparedQueryCommand<int>)origin.GetPreparedQueryCommand(first, false, true, cancellationToken);
        var reused = (DbPreparedQueryCommand<int>)restricted.GetPreparedQueryCommand(second, false, true, cancellationToken);

        reused.Should().BeSameAs(original);
        reused.UsesRawSql.Should().BeFalse();
    });

    [Fact]
    public Task ReusedTableFunctionPlan_EnforcesTheProcessPolicy()
        => RawPolicyProcess.Run<QueryPreparerRawPolicyTests>(nameof(ReusedTableFunctionPlan_EnforcesTheProcessPolicy), restricted =>
    {
        using var origin = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var other = new SqliteDataContext(connection, new DataContextBuilder());
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = TableFunctionQuery(origin);
        var second = TableFunctionQuery(other);

        var original = origin.GetPreparedQueryCommand(first, false, true, cancellationToken);
        var reused = other.GetPreparedQueryCommand(second, false, true, cancellationToken);

        reused.Should().BeSameAs(original);
        if (!restricted)
        {
            first.ToList().Should().Equal("cache");
            second.ToList().Should().Equal("cache");
            return;
        }

        FluentActions.Invoking(() => second.ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("Raw SQL execution is disabled for this data context.");
        connection.State.Should().Be(ConnectionState.Closed);

        static QueryCommand<string?> TableFunctionQuery(SqliteDataContext context) =>
            context.From(() => SqlFunctions.Sqlite.json_each("[\"cache\"]"))
                .WithTag("table function raw-policy cache reuse").Select(row => row.Value);
    }, bothPolicies: true);

    [SqlTable("qp_rows")]
    private sealed class MappedRow
    {
        public int Id { get; set; }
    }
}
