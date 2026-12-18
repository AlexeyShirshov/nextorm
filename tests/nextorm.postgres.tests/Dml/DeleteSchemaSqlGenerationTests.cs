using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public class DeleteSchemaSqlGenerationTests
{
    [Fact]
    public void ExplicitSchema_QualifiesDeleteTarget()
    {
        using var context = PostgresTestContext.Create();

        var sql = context.CreateDeleteBuilder<ExplicitSchemaRow>(mapping =>
            mapping.Table("aggregate").Schema("agg"))
            .Where(row => row.Id == 1)
            .ToSql();

        sql.Should().Be("delete from agg.aggregate where Id = 1");
    }

    [Fact]
    public void RegisteredSchema_QualifiesDeleteTargetWithoutDeleteConfiguration()
    {
        using var context = PostgresTestContext.CreateQuoted();
        _ = context.From<RegisteredSchemaRow>(mapping => mapping.Table("aggregate").Schema("registered"));

        context.CreateDeleteBuilder<RegisteredSchemaRow>()
            .Where(row => row.Id == 1)
            .ToSql()
            .Should().Be("delete from \"registered\".\"aggregate\" where \"Id\" = 1");
    }

    private sealed class ExplicitSchemaRow
    {
        public int Id { get; set; }
    }

    private sealed class RegisteredSchemaRow
    {
        public int Id { get; set; }
    }
}
