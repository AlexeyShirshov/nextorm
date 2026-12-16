using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresDeleteSchemaLiveTests : ProviderTestSuite
{
    protected override ITestProvider Provider => PostgresTestProvider.Instance;

    [Fact]
    public void ExplicitSchema_DeleteLeavesUnqualifiedShadowUntouched()
    {
        using var context = (DataContext)Provider.CreateContext();
        using var transaction = ((ITransactionManager)context).BeginTransaction();
        var schema = $"agg_{Guid.NewGuid():N}";
        using (var setup = context.CreateCommand($"""
            create schema {schema};
            create table {schema}.aggregate (id integer primary key);
            create temp table aggregate (id integer primary key);
            insert into {schema}.aggregate values (1), (2);
            insert into pg_temp.aggregate values (1);
            set local search_path = pg_temp, pg_catalog;
            """))
        {
            setup.ExecuteNonQuery();
        }

        context.CreateDeleteBuilder<AggregateRow>(mapping => mapping.Table("aggregate").Schema(schema))
            .Where(row => row.Id == 1)
            .Delete()
            .Should().Be(1);

        using var removed = context.CreateCommand($"select count(*) from {schema}.aggregate where id = 1");
        using var retained = context.CreateCommand($"select count(*) from {schema}.aggregate where id = 2");
        using var shadow = context.CreateCommand("select count(*) from pg_temp.aggregate where id = 1");
        removed.ExecuteScalar().Should().Be(0L);
        retained.ExecuteScalar().Should().Be(1L);
        shadow.ExecuteScalar().Should().Be(1L);
        transaction.Rollback();
    }

    private sealed class AggregateRow
    {
        public int Id { get; set; }
    }
}
