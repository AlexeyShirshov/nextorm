using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// #588 (FU-C6): the single <c>global_in</c> subquery predicate on a ClickHouse context is
/// rendered from the decoded IR path: the outer command emits the ordered
/// <c>DecodedSqlCallEmitted</c> → <c>DecodedSqlPredicateEmitted</c> pair in the same
/// preparation that produces the final <c>CommandText</c> (the authored fallback emits no
/// decoded events for the outer command). Never opens a database connection.
/// </summary>
public class GlobalInSubqueryIrTests
{
    [Fact]
    public void SubqueryGlobalIn_OuterCommandEmitsDecodedPairForFinalSql()
    {
        using var ctx = ClickHouseTestContext.Create();
        var command = ctx.From<ISimpleEntity>()
            .Where(x => SqlFunctions.ClickHouse.global_in(
                x.Id,
                ctx.From<ISimpleEntity>().Where(y => y.Id > 1).Select(y => y.Id)))
            .Select(x => x.Id);

        var stages = new List<QueryIrDiagnostics.Stage>();
        string sql;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command))
                stages.Add(item.Stage);
        }))
        {
            var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
                command, false, false, CancellationToken.None);
            sql = prepared.DbCommand.CommandText;
        }

        var callIndex = stages.IndexOf(QueryIrDiagnostics.Stage.DecodedSqlCallEmitted);
        var predicateIndex = stages.IndexOf(QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted);
        callIndex.Should().BeGreaterThanOrEqualTo(0, "the outer command emits the decoded call");
        predicateIndex.Should().BeGreaterThan(callIndex, "the decoded predicate emission follows the call emission");
        sql.Replace("\r\n", "\n").Should().Contain(
            "where id global in (select id\n from simple_entity\n where (id > 1))");
    }
}
