using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Postgres.Tests;

/// <summary>
/// SQL-generation coverage for a native LINQ join of one mapped source to
/// itself whose result is consumed by a later <c>Where</c> and <c>Select</c>
/// (the query-comprehension transparent-identifier shape): the later clauses
/// read the left and right sides through the transparent identifier, so the
/// generated SQL must keep the two sides' columns distinct in both the
/// filter and the outer projection. These tests never open a connection.
/// </summary>
public sealed class NativeQueryableJoinTransparentSqlGenerationTests
{
    [Fact]
    public void JoinSameSourceWhereAndSelectBothSides_KeepsLeftAndRightColumnsDistinct()
    {
        using var ctx = PostgresTestContext.Create();

        var rows = ctx.From<JoinTransparentRow>().AsQueryable();
        var query =
            from left in rows
            join right in rows on left.Bucket equals right.Bucket
            where left.Id <= 3 && right.Id >= 4
            select new { Left = left.Label, Right = right.Label };

        var sql = SqlOf(ctx, query.ToQueryCommand());

        // The outer projection reads both labels through the transparent
        // identifier: the column referenced for "Left" and the column
        // referenced for "Right" must not be the same column.
        var selectClause = sql[..sql.IndexOf(" from ", StringComparison.OrdinalIgnoreCase)];
        ColumnRefOfAlias(selectClause, "Left").Should().NotBe(
            ColumnRefOfAlias(selectClause, "Right"),
            "the right side of a self-join must not collapse onto the left side's column");

        // The transparent-identifier filter reads both Ids: the column
        // compared with <= 3 (left) and the column compared with >= 4
        // (right) must not be the same column.
        ColumnRefBefore(sql, "<=").Should().NotBe(
            ColumnRefBefore(sql, ">="),
            "the right side's filter column must not collapse onto the left side's");
    }

    private static string SqlOf<T>(IDataSession ctx, QueryCommand<T> cmd)
    {
        var prepared = (DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None);
        return prepared.DbCommand.CommandText.Replace("\r\n", "\n");
    }

    private static string ColumnRefOfAlias(string selectClause, string alias)
    {
        if (selectClause.StartsWith("select", StringComparison.OrdinalIgnoreCase))
            selectClause = selectClause["select".Length..];

        foreach (var item in selectClause.Split(','))
        {
            var trimmed = item.Trim();
            if (trimmed.EndsWith($"as \"{alias}\"", StringComparison.OrdinalIgnoreCase))
                return trimmed[..trimmed.LastIndexOf(" as ", StringComparison.OrdinalIgnoreCase)].Trim();
        }

        throw new InvalidOperationException($"No projection item aliased \"{alias}\" in: {selectClause}");
    }

    private static string ColumnRefBefore(string sql, string comparison)
    {
        var index = sql.IndexOf(comparison, StringComparison.Ordinal);
        index.Should().BeGreaterThan(0, $"the generated SQL must contain a {comparison} comparison");
        var head = sql[..index].TrimEnd();
        var start = head.LastIndexOfAny([' ', '(', ',']) + 1;
        return head[start..];
    }

    [SqlTable("join_transparent_rows")]
    private sealed class JoinTransparentRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
