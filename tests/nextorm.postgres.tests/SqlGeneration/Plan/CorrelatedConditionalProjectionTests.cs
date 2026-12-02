using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class CorrelatedConditionalProjectionTests
{
    [Fact]
    public void CorrelatedAnyInConditionalProjection_ShouldRenderCaseWithOuterAlias()
    {
        using var context = PostgresTestContext.Create();
        var inner = context.From<ISimpleEntity>();
        var query = context.From<IComplexEntity>().Select(row =>
            inner.Where(candidate => candidate.Id == row.Int).Any() ? row.Int : -1);

        var prepared = (DbPreparedQueryCommand<int?>)context.GetPreparedQueryCommand(
            query, false, false, CancellationToken.None);
        var sql = prepared.DbCommand.CommandText.ToLowerInvariant();

        sql.Should().Contain("case when exists").And.Contain("t2.id = t1.nullableint")
            .And.Contain("then t1.nullableint else -1 end");
    }
}
