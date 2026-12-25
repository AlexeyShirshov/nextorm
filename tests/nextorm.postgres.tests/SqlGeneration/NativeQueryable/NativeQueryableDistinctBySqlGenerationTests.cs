using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Postgres.Tests;

/// <summary>
/// SQL-generation coverage for the native LINQ <c>CountBy</c>/<c>DistinctBy</c> operators on the
/// PostgreSQL dialect: <c>DistinctBy</c> uses native <c>DISTINCT ON</c> with the key leading the
/// <c>ORDER BY</c>, and <c>CountBy</c> uses <c>GROUP BY</c> with a count.
/// </summary>
public sealed class NativeQueryableDistinctBySqlGenerationTests
{
    [Fact]
    public void DistinctBy_UsesDistinctOnWithKeyLeadingOrderBy()
    {
        using var ctx = PostgresTestContext.Create();

        var query = ctx.From<IComplexEntity>().AsQueryable()
            .OrderByDescending(row => row.Id)
            .DistinctBy(row => row.Int);
        var sql = SqlOf(ctx, query.ToQueryCommand());

        sql.Should().Contain("distinct on (t1.\"Int\")");
        sql.Should().Contain("order by t1.\"Int\"");
        sql.Should().Contain("t1.id desc");
    }

    [Fact]
    public void CountBy_UsesGroupByWithCount()
    {
        using var ctx = PostgresTestContext.Create();

        var query = ctx.From<IComplexEntity>().AsQueryable().CountBy(row => row.Id);
        var sql = SqlOf(ctx, query.ToQueryCommand());

        sql.Should().Contain("group by id");
        sql.ToUpperInvariant().Should().Contain("COUNT(");
    }

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
    {
        var prepared = (DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None);
        return prepared.DbCommand.CommandText.Replace("\r\n", "\n");
    }
}
