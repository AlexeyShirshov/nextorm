using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq.Expressions;
using System.Text.Json;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.SqlServer;
using NpgsqlTypes;

namespace NextORM.Postgres.Tests;

/// <summary>
/// Verifies the PostgreSQL specific SQL dialect. These tests never open a database connection,
/// so they run on every build/CI.
/// </summary>
public class SqlGenerationTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static DbPreparedQueryCommand<T> Prepare<T>(IDataContext ctx, QueryCommand<T> cmd)
    {
        return (DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None);
    }

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd) => Normalize(Prepare(ctx, cmd).DbCommand.CommandText);
    // Original, un-normalised CommandText: the selector-vs-explicit parity assertions compare the raw
    // generated SQL byte for byte (AC2-5). Normalize/SqlOf stay for expectations that embed multi-line SQL.
    private static string RawSqlOf<T>(IDataContext ctx, QueryCommand<T> cmd) => Prepare(ctx, cmd).DbCommand.CommandText;

    [Fact]
    public void GetColumn_ShouldUseTheColumnCapturedByEachQuery()
    {
        using var ctx = PostgresTestContext.Create();

        string ReadSql(string column, bool cache)
        {
            var query = ctx.From("issue_424").Select(row => (string)row.GetColumn(column));
            var prepared = (DbPreparedQueryCommand<string>)ctx.GetPreparedQueryCommand(query, false, cache, CancellationToken.None);
            return Normalize(prepared.DbCommand.CommandText);
        }

        ReadSql("label", false).Should().Be("select label\n from issue_424");
        ReadSql("vec", false).Should().Be("select vec\n from issue_424");
        ReadSql("label", true).Should().Be("select label\n from issue_424");
        ReadSql("vec", true).Should().Be("select vec\n from issue_424");
    }

    [Fact]
    public void GetColumn_ShouldUseTheCurrentNameWhenQueryIsReused()
    {
        using var ctx = PostgresTestContext.Create();
        var column = "label";

        QueryCommand<string> BuildQuery() => ctx.From("issue_424_reused").Select(row => (string)row.GetColumn(column));
        DbPreparedQueryCommand<string> PrepareCached(QueryCommand<string> query)
            => BoundQueryInvocation<string>.GetPlan(ctx.GetPreparedQueryCommand(query, false, true, CancellationToken.None))!;

        var query = BuildQuery();
        var label = PrepareCached(query);
        Normalize(label.CommandText).Should().Be("select label\n from issue_424_reused");
        column = "vec";
        var vec = PrepareCached(BuildQuery());
        Normalize(vec.CommandText).Should().Be("select vec\n from issue_424_reused");
        vec.Should().NotBeSameAs(label);
        PrepareCached(query).Should().BeSameAs(vec);

        column = "label";
        PrepareCached(query).Should().BeSameAs(label);
    }

    [Fact]
    public void QueryTag_ShouldRenderBlockCommentAfterSelect()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.WithTag("app.list").Select(x => new { x.Id }))
            .Should().Be("select /* app.list */ id\n from simple_entity");
    }

    [Fact]
    public void QueryTag_ShouldNeutraliseCommentDelimitersAndNewlines()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => new { x.Id }).WithTag("a*/b/*c\r\nd"))
            .Should().Be("select /* a* /b/ *c d */ id\n from simple_entity");
    }

    [Fact]
    public void QueryTag_WithHint_ShouldKeepTheOptimizerHintFirst()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => new { x.Id }).Hint("SeqScan(simple_entity)").WithTag("app.list"))
            .Should().Be("select /*+ SeqScan(simple_entity) */ /* app.list */ id\n from simple_entity");
    }

    [Fact]
    public void DynamicColumnsStore_ShouldAppendStar()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<DynamicColumnsEntity>();

        SqlOf(ctx, e.ToCommand()).Should().Be("select id, *\n from dynamic_entity");
    }

    [Fact]
    public void OtherDialects_DynamicSql_Unchanged()
    {
        // Regression guard for the MySQL-only qualification: PostgreSQL keeps the bare star.
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<DynamicColumnsEntity>();

        SqlOf(ctx, e.ToCommand()).Should().Be("select id, *\n from dynamic_entity");
    }

    private static DynamicColumnsEntity DynamicWriteEntity()
        => new()
        {
            Id = 1,
            Extra = { ["zeta"] = 2L, ["alpha"] = "a", ["mid"] = null },
        };

    [Fact]
    public void DynamicColumnsStore_Insert_ShouldRenderQuotedOrdinalKeysAndParameters()
    {
        using var ctx = PostgresTestContext.Create();

        // The dictionary's insertion order (zeta, alpha, mid) must not leak: keys are ordinal-sorted and
        // every dynamic key is double-quoted even though the global identifier-quoting flag is off.
        Normalize(ctx.CreateInsertBuilder<DynamicColumnsEntity>()
            .Values(DynamicWriteEntity())
            .ToSql())
            .Should().Contain("(id, \"alpha\", \"mid\", \"zeta\") values (@p0, @p1, @p2, @p3)");
    }

    [Fact]
    public void DynamicColumnsStore_Update_ShouldRenderQuotedKeysInSet()
    {
        using var ctx = PostgresTestContext.Create();

        Normalize(ctx.CreateUpdateBuilder<DynamicColumnsEntity>()
            .Set(DynamicWriteEntity())
            .Where(x => x.Id == 1)
            .ToSql())
            .Should().Contain("set \"alpha\" = @p0, \"mid\" = @p1, \"zeta\" = @p2 where id = 1");
    }

    [Fact]
    public void DynamicColumnsStore_KeyUpsert_ShouldKeepDynamicKeysOutOfMatchCondition()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = Normalize(ctx.CreateMergeBuilder<DynamicColumnsEntity>()
            .Using(DynamicWriteEntity())
            .OnKeys()
            .WhenMatchedUpdate()
            .WhenNotMatchedInsert()
            .ToSql());

        sql.Should().Contain("(id, \"alpha\", \"mid\", \"zeta\") values (@p0, @p1, @p2, @p3)");
        sql.Should().Contain("on conflict (id) do update set \"alpha\" = excluded.\"alpha\", \"mid\" = excluded.\"mid\", \"zeta\" = excluded.\"zeta\"");
        sql.Should().NotContain("on conflict (\"alpha\")");
    }

    [Fact]
    public void DynamicColumnsStore_FullMerge_ShouldKeepDynamicKeysOutOfMatchCondition()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = Normalize(ctx.CreateMergeBuilder<DynamicWritableEntity>()
            .Using(new DynamicWritableEntity { Id = 1, Label = "L", Extra = { ["zeta"] = 2L, ["alpha"] = "a", ["mid"] = null } })
            .OnKeys()
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert()
            .ToSql());

        sql.Should().Contain("as source (id, label, \"alpha\", \"mid\", \"zeta\")");
        sql.Should().Contain("on target.id = source.id");
        sql.Should().Contain("then update set label = source.label, \"alpha\" = source.\"alpha\", \"mid\" = source.\"mid\", \"zeta\" = source.\"zeta\"");
        sql.Should().Contain("insert (id, label, \"alpha\", \"mid\", \"zeta\") values (source.id, source.label, source.\"alpha\", source.\"mid\", source.\"zeta\")");
        sql.Should().NotContain("on target.\"alpha\"");
    }

    [Fact]
    public void Write_StorelessInsertSqlUnchanged()
    {
        using var ctx = PostgresTestContext.Create();

        // Regression guard: an entity without a dynamic store must render the exact pre-change SQL.
        ctx.CreateInsertBuilder<IMergeEntity>()
            .Values(new MergeEntity { Id = 1, Name = "a", Age = 5, Total = 9 })
            .ToSql()
            .Should().Be("insert into merge_entity (id, name, age) values (@p0, @p1, @p2)");
    }

    [Fact]
    public void IndexHint_ShouldThrowBecauseNotSupported()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>(o => o.WithIndex("idx_id"));

        var act = () => SqlOf(ctx, e.Select(x => new { x.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage("*Index hints*");
    }

    [Fact]
    public void KeywordCase_Upper_ShouldUppercaseSkeletonAliasesAndPaging()
    {
        using var ctx = PostgresTestContext.CreateUppercase();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Limit(3).Offset(2).Select(x => new { X = x.Id }));

        sql.Should().Be("SELECT id AS \"X\"\n FROM simple_entity\nLIMIT 3 OFFSET 2");
    }

    [Fact]
    public void Pivot_ShouldThrowBecauseNotSupported()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e
            .Pivot(PivotAggregate.Count, s => s.Id, s => s.Id, PivotValue.Create("1"))
            .Select(t => new { V = t.GetNullableInt32("1") }));

        act.Should().Throw<NotSupportedException>().WithMessage("*PIVOT*");
    }

    [Fact]
    public void NamingConvention_WithQuotedIdentifiers_ShouldQuoteTranslatedNamesWithTheProviderDelimiter()
    {
        using var ctx = PostgresTestContext.CreateSnakeCaseQuoted();

        SqlOf(ctx, ctx.From<BareEntity>().Select(x => new { x.Id, x.Name }))
            .Should().Be("select \"id\", \"name\"\n from \"bare_entity\"");
    }

    private static string SqlOfCached<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)).DbCommand.CommandText);

    [Fact]
    public void SelectDistinct_ShouldEmitDistinct()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Distinct().Select(x => new { x.Id })).Should().Be("select distinct id\n from simple_entity");
    }

    [Fact]
    public void QuotedIdentifiers_ShouldUseDoubleQuotes()
    {
        using var ctx = PostgresTestContext.CreateQuoted();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => new { x.Id })).Should().Be("select \"id\"\n from \"simple_entity\"");
    }

    [Fact]
    public void QuotedIdentifiers_CommandOverride_ShouldDisable()
    {
        using var ctx = PostgresTestContext.CreateQuoted();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => new { x.Id }).WithQuotedIdentifiers(false)).Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void SelectDistinctWithUnionAll_ShouldKeepDistinctInLeftBranch()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var cmd = e.Select(x => x.Id).Distinct().UnionAll(e.Select(x => x.Id));
        var sql = SqlOf(ctx, cmd);

        sql.Should().Contain("select distinct id\n from simple_entity");
        sql.Should().Contain(" union all ");
        sql.Should().Contain("select id\n from simple_entity");
    }

    [Fact]
    public void Union_ShouldEmitUnion()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).Union(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n union \nselect id\n from simple_entity");
    }

    [Fact]
    public void UnionAll_ShouldEmitUnionAll()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).UnionAll(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n union all \nselect id\n from simple_entity");
    }

    [Fact]
    public void Intersect_ShouldEmitIntersect()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).Intersect(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n intersect \nselect id\n from simple_entity");
    }

    [Fact]
    public void Except_ShouldEmitExcept()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).Except(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n except \nselect id\n from simple_entity");
    }

    [Fact]
    public void IntersectAll_ShouldEmitIntersectAll()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).IntersectAll(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n intersect all \nselect id\n from simple_entity");
    }

    [Fact]
    public void ExceptAll_ShouldEmitExceptAll()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => x.Id).ExceptAll(e.Select(x => x.Id)))
            .Should().Be("select id\n from simple_entity\n except all \nselect id\n from simple_entity");
    }

    [Fact]
    public void SelectBasic_ShouldProducePlainSelect()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => new { x.Id })).Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void ColumnByName_ShouldRenderColumnIdentifierAndRenameAlias()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Select(x => new { Region = SqlFunctions.Column<int>(x, "region_id") }));

        sql.Should().Be("select \"region_id\" as \"Region\"\n from simple_entity");
    }

    [Fact]
    public void Parameter_ShouldUseAtPrefix()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var command = Prepare(ctx, e.Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = @norm_p0");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("norm_p0");
    }

    [Fact]
    public void Paging_WithLimitAndOffset_ShouldUseLimitOffset()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Page(5, 10).Select(x => x.Id)).Should().EndWith("limit 5 offset 10");
    }

    [Fact]
    public void Paging_WithOffsetOnly_ShouldNotEmitLimit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Offset(10).Select(x => x.Id));

        sql.Should().EndWith("offset 10");
        sql.Should().NotContain("limit");
    }

    [Fact]
    public void BooleanLiteral_ShouldUseTrueKeyword()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => x.Boolean == true).Select(x => x.Boolean)).Should().Contain("= true");
    }

    [Fact]
    public void StringConcat_ShouldUseDoublePipe()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { V = x.String + "/" + x.String }));

        sql.Should().Contain("||");
        sql.Should().Contain("as \"V\"");
    }

    [Fact]
    public void Coalesce_ShouldUseCoalesceFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String ?? "" })).Should().Contain("coalesce(");
    }

    [Fact]
    public void Count_ShouldUseCountStar()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.count())).Should().Contain("count(*)");
    }

    [Fact]
    public void CountBig_ShouldUseCountStar()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.count_big())).Should().Contain("count(*)");
    }

    [Fact]
    public void GroupBy_ScalarKey_ShouldMatchAnonymousKey()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var anonymous = SqlOf(ctx, e
            .GroupBy(x => new { x.Int })
            .Select(x => new { x.Int, count = SqlFunctions.Sql.count() }));

        var scalar = SqlOf(ctx, e
            .GroupBy(x => x.Int)
            .Select(x => new { x.Int, count = SqlFunctions.Sql.count() }));

        scalar.Should().Contain("group by nullableint");
        scalar.Should().Be(anonymous);
    }

    [Fact]
    public void Stdev_ShouldMapToStddev()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => SqlFunctions.Sql.stdev((double)x.Id)));

        sql.Should().Contain("stddev(");
        sql.Should().NotContain("stdev(");
    }

    [Fact]
    public void Variance_ShouldMapToVarPop()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => SqlFunctions.Sql.varp((double)x.Id)));

        sql.Should().Contain("var_pop(");
        sql.Should().NotContain("varp(");
    }

    [Fact]
    public void ComputedColumn_ShouldBeAliasedWithDoubleQuotes()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id, Calc = x.Id + 1 }));

        sql.Should().Contain("as \"Calc\"");
        sql.Should().NotContain("as '");
    }

    [Fact]
    public void NestedCalculatedColumn_ShouldReferenceInnerAlias()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var nested = e.Select(x => new { x.Id, Calc = x.String + x.String });
        var sql = SqlOf(ctx, ctx.From(nested).Select(t => new { t.Id, t.Calc }));

        sql.Should().Contain("as \"Calc\"");
        sql.Should().Contain(") as \"t1\"");
    }

    [Fact]
    public void Subquery_ShouldAlwaysHaveAlias()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var nested = e.Select(x => new { x.Id });
        var sql = SqlOf(ctx, ctx.From(nested).Select(t => new { t.Id }));

        sql.Should().Contain(") as \"t1\"");
    }

    [Fact]
    public void Join_ShouldQuoteTableAliases()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.Join(complex, (s, c) => s.Id == c.Id).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain("as \"t1\"");
        sql.Should().Contain("as \"t2\"");
    }

    [Fact]
    public void LeftJoin_ShouldEmitLeftJoinWithOn()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.LeftJoin(complex, (s, c) => s.Id == c.Id).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" left join complex_entity");
        sql.Should().Contain(" on ");
    }

    [Fact]
    public void RightJoin_ShouldEmitRightJoinWithOn()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.RightJoin(complex, (s, c) => s.Id == c.Id).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" right join complex_entity");
        sql.Should().Contain(" on ");
    }

    [Fact]
    public void FullJoin_ShouldEmitFullJoinWithOn()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.FullJoin(complex, (s, c) => s.Id == c.Id).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" full join complex_entity");
        sql.Should().Contain(" on ");
    }

    [Fact]
    public void JoinStrictness_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, simple.LeftJoin(complex, (s, c) => s.Id == c.Id, j => j.WithStrictness(JoinStrictness.Any))
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        act.Should().Throw<NotSupportedException>().WithMessage("*join modifier is not supported*");
    }

    [Fact]
    public void GlobalJoin_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, simple.LeftJoin(complex, (s, c) => s.Id == c.Id, j => j.Global())
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        act.Should().Throw<NotSupportedException>().WithMessage("*GLOBAL join modifier is not supported*");
    }

    [Fact]
    public void SemiAntiPasteJoin_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var semi = () => SqlOf(ctx, simple.SemiJoin(complex, (s, c) => s.Id == c.Id).Select(s => new { s.Id }));
        semi.Should().Throw<NotSupportedException>().WithMessage("*Semi join is not supported*");

        var anti = () => SqlOf(ctx, simple.AntiJoin(complex, (s, c) => s.Id == c.Id).Select(s => new { s.Id }));
        anti.Should().Throw<NotSupportedException>().WithMessage("*Anti join is not supported*");

        var paste = () => SqlOf(ctx, simple.PasteJoin(complex).Select(p => new { p.Item1.Id, p.Item2.String }));
        paste.Should().Throw<NotSupportedException>().WithMessage("*PASTE join is not supported*");
    }

    [Fact]
    public void CrossJoin_ShouldEmitCrossJoinWithoutOn()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.CrossJoin(complex).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" cross join complex_entity");
        sql.Should().NotContain(" on ");
    }

    [Fact]
    public void CrossApply_OnPlainTable_ShouldEmitCrossJoinWithoutLateral()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.CrossApply(complex).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" cross join complex_entity as \"t2\"");
        sql.Should().NotContain("lateral");
        sql.Should().NotContain(" on true");
    }

    [Fact]
    public void OuterApply_OnPlainTable_ShouldEmitLeftJoinOnTrueWithoutLateral()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, simple.OuterApply(complex).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain(" left join complex_entity as \"t2\" on true");
        sql.Should().NotContain("lateral");
    }

    [Fact]
    public void CrossApply_ToSubquery_ShouldEmitDerivedTable()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();
        var subQuery = ctx.From<IComplexEntity>().Where(c => c.Id > 1).Select(c => new { c.Id, c.String });

        var sql = SqlOf(ctx, simple.CrossApply(subQuery).Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Contain("cross join lateral (select id, somestring as \"String\"\n from complex_entity");
        sql.Should().Contain(") as \"t2\"");
    }

    [Fact]
    public void CrossApply_ToCorrelatedSubquery_ShouldEmitCrossJoinLateral()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .CrossApply(s => ctx.From<IComplexEntity>().Where(c => c.Id == s.Id).Select(c => new { c.Id, c.String }))
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Be("select t1.id, t3.\"String\"\n from simple_entity as \"t1\"\n cross join lateral (select t2.id, t2.somestring as \"String\"\n from complex_entity as \"t2\"\n"
            + " where t2.id = cast(t1.id as bigint)) as \"t3\"");
    }

    [Fact]
    public void CrossApply_WithJoinHint_ShouldKeepTheCorrelatedApply()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .CrossApply(s => ctx.From<IComplexEntity>().Where(c => c.Id == s.Id).Select(c => new { c.Id, c.String }), j => j.WithJoinHint("NestLoop(t1 t3)"))
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        // The hint folds into the statement-level comment; the join modifier must not replace the join
        // with a copy that loses its correlated apply source, or the lateral derived table would
        // silently disappear.
        sql.Should().Be("select /*+ NestLoop(t1 t3) */ t1.id, t3.\"String\"\n from simple_entity as \"t1\"\n cross join lateral (select t2.id, t2.somestring as \"String\"\n from complex_entity as \"t2\"\n"
            + " where t2.id = cast(t1.id as bigint)) as \"t3\"");
    }

    [Fact]
    public void OuterApply_ToCorrelatedSubquery_ShouldEmitLeftJoinLateralOnTrue()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .OuterApply(s => ctx.From<IComplexEntity>().Where(c => c.Id == s.Id).Select(c => new { c.Id, c.String }))
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        sql.Should().Be("select t1.id, t3.\"String\"\n from simple_entity as \"t1\"\n left join lateral (select t2.id, t2.somestring as \"String\"\n from complex_entity as \"t2\"\n"
            + " where t2.id = cast(t1.id as bigint)) as \"t3\" on true");
    }

    [Fact]
    public void CrossApply_ToCorrelatedBuilderSource_ShouldReferenceProjectedAlias()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .CrossApply(s => ctx.From<IComplexEntity>().Where(c => c.Id == s.Id))
            .Select(p => new { p.Item1.Id, p.Item2.String }));

        // The derived table exposes the entity's columns under their projected names, so the
        // outer reference must use the alias ("String"), not the physical column (somestring).
        sql.Should().Contain("select t1.id, t3.\"String\"\n from");
        sql.Should().Contain("cross join lateral (select t2.id, t2.nullableint as \"Int\", t2.somestring as \"String\"");
        sql.Should().NotContain("t3.somestring");
    }

    [Fact]
    public void QueryHint_ShouldEmitInlineOptimizerHintComment()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id }).Hint("recompile"));

        sql.Should().Be("select /*+ recompile */ id\n from simple_entity");
    }

    [Fact]
    public void QueryHint_MultipleArguments_ShouldEmitBothHintsJoinedBySpace()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id }).Hint("recompile", "fast 10"));

        sql.Should().Be("select /*+ recompile fast 10 */ id\n from simple_entity");
    }

    [Fact]
    public void QueryHint_MultipleArguments_ShouldMatchSequentialCalls()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var multi = SqlOf(ctx, e.Select(x => new { x.Id }).Hint("recompile", "fast 10"));
        var sequential = SqlOf(ctx, e.Select(x => new { x.Id }).Hint("recompile").Hint("fast 10"));

        multi.Should().Be(sequential);
    }

    [Fact]
    public void QueryHint_WithCte_ShouldPlaceHintAfterTheTopLevelSelect()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var cte = e.Where(x => x.Id > 1).Select(x => new { x.Id });
        var sql = SqlOf(ctx, ctx.With("recent", cte).From("recent").Select(t => new { id = t["id"].AsInt })
            .Hint("SeqScan(recent)"));

        sql.Should().StartWith("with recent as (select id\n from complex_entity");
        sql.Should().Contain(") select /*+ SeqScan(recent) */ id");
        sql.Should().EndWith("from recent");
    }

    [Fact]
    public void Escape_ShouldUseDoubleQuotes()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        ctx.Dialect.Escape("Some Alias").Should().Be("\"Some Alias\"");
    }

    [Fact]
    public void JoinHint_ShouldFoldIntoInlineHintComment()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id, j => j.WithJoinHint("HashJoin(t1 t2)"))
            .Select(p => new { p.Item1.Id }));

        sql.Should().StartWith("select /*+ HashJoin(t1 t2) */");
        sql.Should().Contain("from simple_entity as \"t1\"\n join complex_entity as \"t2\"");
    }

    [Fact]
    public void SubQueryHint_ShouldFoldIntoInlineHintComment()
    {
        using var ctx = PostgresTestContext.Create();
        var inner = ctx.From<ISimpleEntity>().Select(x => new { x.Id });

        var sql = SqlOf(ctx, ctx.From(inner, o => o.WithSubQueryHint("SeqScan(t1)")).Select(t => new { t.Id }));

        sql.Should().StartWith("select /*+ SeqScan(t1) */");
    }

    [Fact]
    public void TablesInScopeHint_ShouldFoldIntoInlineHintComment()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .WithTablesInScopeHint("SeqScan(t1)")
            .Select(x => new { x.Id }));

        sql.Should().Be("select /*+ SeqScan(t1) */ id\n from simple_entity");
    }

    [Fact]
    public void VariantHints_ShouldCoexistWithStatementHints()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .WithTablesInScopeHint("SeqScan(t1)")
            .Select(x => new { x.Id })
            .Hint("Set(enable_hashjoin off)"));

        sql.Should().StartWith("select /*+ Set(enable_hashjoin off) SeqScan(t1) */");
    }

    [Fact]
    public void Conditional_ShouldEmitCaseWhen()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { V = x.Id > 1 ? "big" : "small" }));

        sql.Should().Contain("case when (id > 1) then E'big' else E'small' end");
        sql.Should().Contain("as \"V\"");
    }

    [Fact]
    public void NestedConditional_ShouldEmitNestedCaseWhen()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { V = x.Boolean == true ? (x.Int == null ? "a" : "b") : "c" }));

        sql.Should().Contain("case when b = true then case when nullableint is null then E'a' else E'b' end else E'c' end");
    }

    [Fact]
    public void Conditional_InWhere_ShouldEmitCaseWhen()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Where(x => (x.Int == null ? 0 : x.Int) == 1).Select(x => new { x.Id }));

        sql.Should().Contain("case when nullableint is null then 0 else nullableint end");
    }

    [Fact]
    public void ConditionalBoolean_ShouldEmitBooleanLiterals()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // PostgreSQL has a boolean type usable as a value and as a predicate, so the CASE stays ANSI.
        var sql = SqlOf(ctx, e.Select(x => new { V = x.Id > 1 ? true : false }));

        sql.Should().Contain("case when (id > 1) then true else false end");
    }

    [Fact]
    public void Switch_ShouldEmitSearchedCase()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(SwitchOfId("other", (1L, "one"), (2L, "two"))));

        sql.Should().Contain("case when id = 1 then E'one' when id = 2 then E'two' else E'other' end");
    }

    [Fact]
    public void StringToUpper_ShouldUseUpperFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.ToUpper() })).Should().Contain("upper(somestring)");
    }

    [Fact]
    public void SqlFunction_OverColumn_ShouldEmitMappedFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Udf.ToUpper(x.String!) }))
            .Should().Be("select upper(somestring) as \"V\"\n from complex_entity");
    }

    [Fact]
    public void SqlFunction_WithCapturedArgument_ShouldEmitParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var start = 1;

        var command = Prepare(ctx, e.Select(x => new { V = Udf.Slice(x.String!, start) }));

        Normalize(command.DbCommand.CommandText).Should().Be("select substr(somestring, @start) as \"V\"\n from complex_entity");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("start");
    }

    [Fact]
    public void SqlFunction_WithSchema_ShouldQualifyName()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Udf.WithSchema(x.Id) }))
            .Should().Be("select dbo.my_fn(id) as \"V\"\n from complex_entity");
    }

    private static class Udf
    {
        [SqlFunction("upper")]
        public static string ToUpper(string value) => throw new NotSupportedException();

        [SqlFunction("substr")]
        public static string Slice(string value, int start) => throw new NotSupportedException();

        [SqlFunction("my_fn", Schema = "dbo")]
        public static long WithSchema(long value) => throw new NotSupportedException();
    }

    [Fact]
    public void Contains_ShouldUseLikeWithWildcards()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => x.String!.Contains("df")).Select(x => new { x.Id }))
            .Should().Contain("somestring like E'%df%'");
    }

    [Fact]
    public void Contains_WithWildcard_ShouldEscapeAndEmitEscapeClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => x.String!.Contains("a%b_c")).Select(x => new { x.Id }))
            .Should().Contain("somestring like E'%a\\\\%b\\\\_c%' escape E'\\\\'");
    }

    [Fact]
    public void Substring_ShouldUseOneBasedOffset()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.Substring(1, 2) }))
            .Should().Contain("substring(somestring, 1 + 1, 2)");
    }

    [Fact]
    public void StringLength_ShouldUseLengthFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.Length })).Should().Contain("length(somestring)");
    }

    [Fact]
    public void Trim_ShouldUseTrimFunctions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.Trim() })).Should().Contain("trim(somestring)");
        SqlOf(ctx, e.Select(x => new { V = x.String!.TrimStart() })).Should().Contain("ltrim(somestring)");
        SqlOf(ctx, e.Select(x => new { V = x.String!.TrimEnd() })).Should().Contain("rtrim(somestring)");
    }

    [Fact]
    public void Replace_ShouldUseReplaceFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.Replace("a", "b") }))
            .Should().Contain("replace(somestring, E'a', E'b')");
    }

    [Fact]
    public void StringIsNullOrEmpty_ShouldEmitNullCheck()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => string.IsNullOrEmpty(x.String)).Select(x => new { x.Id }))
            .Should().Contain("(somestring is null or somestring = '')");
    }

    [Fact]
    public void Like_ShouldEmitLikePredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => SqlFunctions.Sql.like(x.String, "%a%")).Select(x => new { x.Id }))
            .Should().Contain("somestring like E'%a%'");
    }

    [Fact]
    public void MathAbs_ShouldUseAbsFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Math.Abs(x.Id - 5) })).Should().Contain("abs((id - 5))");
    }

    [Fact]
    public void MathRound_ShouldUseRoundFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Math.Round(x.Id / 2.0 + 0.2) }))
            .Should().Contain("round(((cast(id as double precision) / 2) + 0.2))");
    }

    [Fact]
    public void MathRoundWithDigits_ShouldCastDoublePrecisionToNumeric()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // PostgreSQL has no round(double precision, integer), so the first argument is cast.
        SqlOf(ctx, e.Select(x => new { V = Math.Round(x.Id / 2.0 + 0.2, 2) }))
            .Should().Contain("round((((cast(id as double precision) / 2) + 0.2))::numeric, 2)");
    }

    [Fact]
    public void MathRoundWithDigits_ShouldNotCastNumeric()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Math.Round(1.25m, 1) }))
            .Should().Contain("round(1.25, 1)").And.NotContain("::numeric");
    }

    [Fact]
    public void MathLog_ShouldUseNaturalLogarithm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // PostgreSQL's log() is base 10, so Math.Log must map to ln().
        SqlOf(ctx, e.Select(x => new { V = Math.Log(x.Id + 1.0) })).Should().Contain("ln(");
    }

    [Fact]
    public void MathTruncate_ShouldUseTruncFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = Math.Truncate(x.Id + 0.0) })).Should().Contain("trunc(");
    }

    [Fact]
    public void DateTimeNow_ShouldUseNowFunctions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { N = DateTime.Now })).Should().Contain("now()");
        SqlOf(ctx, e.Select(x => new { N = DateTime.UtcNow })).Should().Contain("now() at time zone 'utc'");
    }

    [Fact]
    public void DateTimePart_ShouldUseExtractFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { Y = x.Datetime!.Value.Year })).Should().Contain("extract(year from dt)");
        SqlOf(ctx, e.Select(x => new { D = x.Datetime!.Value.Day })).Should().Contain("extract(day from dt)");
        SqlOf(ctx, e.Select(x => new { DOY = x.Datetime!.Value.DayOfYear })).Should().Contain("extract(doy from dt)");
    }

    [Fact]
    public void Extract_ShouldUsePostgresDatePartForms()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { Q = SqlFunctions.Sql.extract("quarter", x.Datetime) }))
            .Should().Contain("extract(quarter from dt)");
        SqlOf(ctx, e.Select(x => new { W = SqlFunctions.Sql.extract("week", x.Datetime) }))
            .Should().Contain("extract(week from dt)");
        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.extract("dow", x.Datetime) }))
            .Should().Contain("extract(dow from dt)");
        SqlOf(ctx, e.Select(x => new { I = SqlFunctions.Sql.extract("isodow", x.Datetime) }))
            .Should().Contain("extract(isodow from dt)");
        SqlOf(ctx, e.Select(x => new { E = SqlFunctions.Sql.date_part("epoch", x.Datetime) }))
            .Should().Contain("cast(extract(epoch from dt) as double precision)");
    }

    [Fact]
    public void DatePart_UnsupportedSurface_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var extractEpoch = () => SqlOf(ctx, e.Select(x => new { E = SqlFunctions.Sql.extract("epoch", x.Datetime) }));
        extractEpoch.Should().Throw<NotSupportedException>();

        var datePartYear = () => SqlOf(ctx, e.Select(x => new { Y = SqlFunctions.Sql.date_part("year", x.Datetime) }));
        datePartYear.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void InValues_ShouldRenderInPredicateWithParameters()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new long[] { 1, 2, 3 };

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Id, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id in (@p0, @p1, @p2)");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("p0", "p1", "p2");
    }

    [Fact]
    public void InValues_InlineParams_ShouldBecomeParameters()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Id, 1L, 2L)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id in (@p0, @p1)");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("p0", "p1");
    }

    [Fact]
    public void InValues_Empty_ShouldRenderAlwaysFalse()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = Array.Empty<long>();

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Id, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("1 = 0");
        command.DbCommandParams.Cast<DbParameter>().Should().BeEmpty();
    }

    [Fact]
    public void InValues_SingleElement_ShouldRenderInPredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new long[] { 2 };

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Id, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id in (@p0)");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("p0");
    }

    [Fact]
    public void InValues_WithNull_ShouldAddNullBranch()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new int?[] { 1, null };

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Int, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("(nullableint in (@p0) or nullableint is null)");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("p0");
    }

    [Fact]
    public void InValues_AllNull_ShouldRenderIsNull()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new int?[] { null };

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Sql.@in(x.Int, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("nullableint is null");
        Normalize(command.DbCommand.CommandText).Should().NotContain(" in (");
        command.DbCommandParams.Cast<DbParameter>().Should().BeEmpty();
    }

    [Fact]
    public void Contains_CapturedList_ShouldBindOneArray()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new List<long> { 1, 2 };

        var command = Prepare(ctx, e.Where(x => values.Contains(x.Id)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = any(@p0)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.Value.Should().BeOfType<long[]>().Which.Should().Equal(values);
    }

    [Fact]
    public void Contains_CapturedArrayOf1000Ids_ShouldBindOneArray()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = Enumerable.Range(1, 1000).Select(id => (long)id).ToArray();

        var command = Prepare(ctx, e.Where(x => values.Contains(x.Id)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = any(@p0)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.Value.Should().BeOfType<long[]>().Which.Should().Equal(values);
    }

    [Fact]
    public void NotIn_CapturedNullableArray_ShouldBindOneArrayAndPreserveNullHandling()
    {
        using var ctx = PostgresTestContext.Create();
        var source = ctx.From<IComplexEntity>();
        var ids = Enumerable.Range(1, 1000).ToArray();

        var command = PrepareNotIn([.. ids.Select(id => (int?)id), null]);
        Normalize(command.DbCommand.CommandText).Should().Contain("(nullableint <> all(@p0) and nullableint is not null)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.Value.Should().BeOfType<int[]>().Which.Should().Equal(ids);

        var empty = PrepareNotIn([]);
        Normalize(empty.DbCommand.CommandText).Should().Contain("1 = 1");
        empty.DbCommandParams.Count.Should().Be(0);

        var allNull = PrepareNotIn([null]);
        Normalize(allNull.DbCommand.CommandText).Should().Contain("nullableint is not null");
        allNull.DbCommandParams.Count.Should().Be(0);

        DbPreparedQueryCommand<long> PrepareNotIn(int?[] values)
            => Prepare(ctx, source.Where(x => SqlFunctions.Sql.not_in(x.Int, values)).Select(x => x.Id));
    }

    [Fact]
    public void AnyArray_WithRuntimeParam_ShouldRenderAnyPredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e.Where(x => x.Id == SqlFunctions.Postgres.any(SqlFunctions.Parameter<long[]>(0))).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = any(@norm_p0)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("norm_p0");
    }

    [Fact]
    public void AnyArray_PredicateFormWithCapturedArray_ShouldBindWholeArrayAsSingleParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var values = new long[] { 1, 2, 3 };

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Postgres.any(x.Id, values)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = any(@p0)");
        Normalize(command.DbCommand.CommandText).Should().NotContain(" in (");

        var parameter = command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle().Subject;
        parameter.Value.Should().BeSameAs(values);
    }

    [Fact]
    public void AllArray_WithRuntimeParam_ShouldRenderAllPredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e.Where(x => x.Id == SqlFunctions.Postgres.all(SqlFunctions.Parameter<long[]>(0))).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = all(@norm_p0)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("norm_p0");
    }

    [Fact]
    public void InlineArray_ShouldBindAsSingleParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e.Where(x => x.Id == SqlFunctions.Postgres.any(new long[] { 1, 2, 3 })).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("id = any(@p0)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle();
    }

    [Fact]
    public void ArrayFunction_Cardinality_ShouldEmitFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { N = SqlFunctions.Postgres.cardinality(SqlFunctions.Parameter<long[]>(0)) }))
            .Should().Contain("cardinality(@norm_p0)");
    }

    [Fact]
    public void ArrayFunction_ArrayLengthAndPosition_ShouldEmitFunctions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.array_length(SqlFunctions.Parameter<long[]>(0), 1) == 3)
            .Where(x => SqlFunctions.Postgres.array_position(SqlFunctions.Parameter<long[]>(1), x.Id) == 1)
            .Select(x => new { x.Id }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("array_length(@norm_p0, 1)");
        sql.Should().Contain("array_position(@norm_p1, id)");
    }

    [Fact]
    public void ArrayFunction_ArrayToString_ShouldEmitFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { S = SqlFunctions.Postgres.array_to_string(SqlFunctions.Parameter<long[]>(0), ",") }))
            .Should().Contain("array_to_string(@norm_p0, E',')");
    }

    [Fact]
    public void ArrayOperator_ContainsAndOverlaps_ShouldEmitOperators()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.array_contains(SqlFunctions.Parameter<long[]>(0), SqlFunctions.Parameter<long[]>(1)))
            .Where(x => SqlFunctions.Postgres.array_overlaps(SqlFunctions.Parameter<long[]>(2), SqlFunctions.Parameter<long[]>(3)))
            .Select(x => new { x.Id }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("(@norm_p0 @> @norm_p1)");
        sql.Should().Contain("(@norm_p2 && @norm_p3)");
    }

    [Fact]
    public void JsonAgg_ShouldEmitJsonAggregate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Postgres.json_agg(x.String))).Should().Contain("json_agg(somestring)");
        SqlOf(ctx, e.Select(x => SqlFunctions.Postgres.jsonb_agg(x.String))).Should().Contain("jsonb_agg(somestring)");
    }

    [Fact]
    public void JsonObjectAgg_ShouldEmitAggregate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Postgres.jsonb_object_agg(x.Id, x.String)))
            .Should().Contain("jsonb_object_agg(id, somestring)");
    }

    [Fact]
    public void JsonBuildObject_ShouldEmitFunctionWithKeyValueArguments()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.json_build_object("id", x.Id, "s", x.String) }))
            .Should().Contain("json_build_object(E'id', id, E's', somestring) as \"V\"");
    }

    [Fact]
    public void ToJsonb_ShouldEmitConversionFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.to_jsonb(x.Id) })).Should().Contain("to_jsonb(id)");
    }

    [Fact]
    public void JsonGet_WithParameterAndKey_ShouldEmitAccessOperator()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.json_get(SqlFunctions.Parameter<JsonDocument>(0), "name") == "x")
            .Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("cast(@norm_p0 as jsonb) -> cast(E'name' as text)");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("norm_p0");
    }

    [Fact]
    public void JsonGetText_WithIntIndex_ShouldEmitTextAccessOperator()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.json_get_text(SqlFunctions.Parameter<JsonDocument>(0), 0) == "x")
            .Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("cast(@norm_p0 as jsonb) ->> cast(0 as integer)");
    }

    [Fact]
    public void JsonGetPath_WithCapturedArray_ShouldBindPathAsArrayParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        var path = new[] { "a", "b" };

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.json_get_path(SqlFunctions.Parameter<JsonDocument>(0), path) == "x")
            .Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("cast(@norm_p0 as jsonb) #> cast(@p0 as text[])");
        command.DbCommandParams.Cast<DbParameter>().Should().Contain(p => p.ParameterName == "p0");
    }

    [Fact]
    public void JsonPredicates_ShouldEmitContainmentAndExistenceOperators()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.json_contains(SqlFunctions.Parameter<JsonDocument>(0), SqlFunctions.Parameter<JsonDocument>(1)))
            .Where(x => SqlFunctions.Postgres.json_exists(SqlFunctions.Parameter<JsonDocument>(2), "key"))
            .Where(x => SqlFunctions.Postgres.json_exists_any(SqlFunctions.Parameter<JsonDocument>(3), new[] { "a", "b" }))
            .Where(x => SqlFunctions.Postgres.json_exists_all(SqlFunctions.Parameter<JsonDocument>(4), new[] { "a", "b" }))
            .Select(x => new { x.Id }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("@norm_p0 @> @norm_p1");
        sql.Should().Contain("@norm_p2 ? E'key'");
        sql.Should().Contain("@norm_p3 ?| @p0");
        sql.Should().Contain("@norm_p4 ?& @p1");
    }

    [Fact]
    public void JsonCast_ShouldEmitJsonbCast()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.json_exists(SqlFunctions.Postgres.json_cast(SqlFunctions.Parameter<string>(0)), "key"))
            .Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("cast(@norm_p0 as jsonb) ? E'key'");
    }

    [Fact]
    public void JsonIntrospection_ShouldEmitFunctions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            L = SqlFunctions.Postgres.json_array_length(SqlFunctions.Parameter<JsonDocument>(0)),
            T = SqlFunctions.Postgres.json_typeof(SqlFunctions.Parameter<JsonDocument>(1))
        }));

        sql.Should().Contain("json_array_length(@norm_p0)");
        sql.Should().Contain("json_typeof(@norm_p1)");
    }

    [Fact]
    public void NullIf_ShouldEmitNullIf()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Sql.nullif(x.Id, 0L) }))
            .Should().Contain("nullif(id, 0) as \"V\"");
    }

    [Fact]
    public void GreatestLeast_ShouldEmitFunctions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            G = SqlFunctions.Sql.greatest(x.Id, x.Id),
            L = SqlFunctions.Sql.least(x.Id, x.Id)
        }));

        sql.Should().Contain("greatest(id, id) as \"G\"");
        sql.Should().Contain("least(id, id) as \"L\"");
    }

    [Fact]
    public void DateTrunc_ShouldEmitFunction()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { M = SqlFunctions.Sql.date_trunc("month", x.Datetime) }))
            .Should().Contain("date_trunc('month', dt) as \"M\"");
    }

    [Fact]
    public void DateArithmetic_ShouldEmitIntervalExpressions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.date_add("day", 1, x.Datetime) }))
            .Should().Contain("dt + (1 * interval '1 day') as \"D\"");

        // Units PostgreSQL's interval literal has no part for are folded (decade -> 10 years).
        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.date_add("decade", 2, x.Datetime) }))
            .Should().Contain("dt + (2 * interval '10 years')");

        SqlOf(ctx, e.Select(x => new { E = SqlFunctions.Sql.end_of_month(x.Datetime) }))
            .Should().Contain("(date_trunc('month', dt) + interval '1 month - 1 day') as \"E\"");
    }

    [Fact]
    public void DateDiff_ShouldEmitDatePartDifference()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.date_diff("day", x.Datetime, x.Datetime) }))
            .Should().Contain("(cast(dt as date) - cast(dt as date)) as \"D\"");

        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.date_diff("month", x.Datetime, x.Datetime) }))
            .Should().Contain("(extract(year from dt) * 12 + extract(month from dt)) - (extract(year from dt) * 12 + extract(month from dt))");
    }

    [Fact]
    public void DateFromParts_ShouldEmitMakeDate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { D = SqlFunctions.Sql.date_from_parts(2023, 1, 31) }))
            .Should().Contain("make_date(2023, 1, 31) as \"D\"");
    }

    [Fact]
    public void DateTimeAddMethods_ShouldEmitIntervalExpressions()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { D = x.Datetime!.Value.AddDays(7) }))
            .Should().Contain("dt + (7 * interval '1 day') as \"D\"");

        SqlOf(ctx, e.Select(x => new { M = x.Datetime!.Value.AddMonths(2) }))
            .Should().Contain("dt + (2 * interval '1 month') as \"M\"");

        SqlOf(ctx, e.Select(x => new { S = x.Datetime!.Value.AddSeconds(30) }))
            .Should().Contain("dt + (30 * interval '1 second') as \"S\"");
    }

    [Fact]
    public void StringAndArrayAgg_ShouldEmitAggregates()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.string_agg(x.String, ",")))
            .Should().Contain("string_agg(somestring, E',')");
        // array_agg produces an array column; the row reader materialises it as T[].
        SqlOf(ctx, e.Select(x => SqlFunctions.Postgres.array_agg(x.Id)))
            .Should().Contain("array_agg(id)");
    }

    [Fact]
    public void GroupArray_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.group_array(x.Id) }));

        act.Should().Throw<NotSupportedException>().WithMessage("*groupArray/groupUniqArray*");
    }

    [Fact]
    public void HigherOrderArrayFunction_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.array_map(t => t, x.Tags)));

        act.Should().Throw<NotSupportedException>().WithMessage("*higher-order array functions*");
    }

    [Fact]
    public void ArrayRelationPredicates_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.has_substr(x.Tags, new[] { "a" })));

        act.Should().Throw<NotSupportedException>().WithMessage("*array functions*");
    }

    [Fact]
    public void TupleCreate_ShouldRenderRowConstructor()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => Tuple.Create(x.Id, x.String)))
            .Should().Contain("ROW(id, somestring)");
    }

    [Fact]
    public void TupleElementAccess_OnServerTuple_ShouldRenderRowField()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ITupleEntity>();

        SqlOf(ctx, e.Select(x => x.Pair.Item1))
            .Should().Contain("(pair).f1");
    }

    [Fact]
    public void TupleElementAccess_OnInlineConstructor_ShouldFoldToArgument()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => Tuple.Create(x.Id, x.String).Item2));

        sql.Should().Contain("somestring");
        sql.Should().NotContain("ROW(");
    }

    [Fact]
    public void TupleEquality_ShouldRenderRowComparison()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Where(x => Tuple.Create(x.Id, x.String) == Tuple.Create(1L, "a"))
            .Select(x => new { x.Id }));

        sql.Should().Contain("ROW(id, somestring) = ROW(1, E'a')");
    }

    [Fact]
    public void FilteredAggregates_ShouldEmitFilterClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            C = SqlFunctions.Sql.count(() => x.Id > 1L),
            S = SqlFunctions.Sql.sum(x.Id, () => x.Boolean!.Value),
            M = SqlFunctions.Sql.max(x.Int, () => x.Id > 0L)
        }));

        sql.Should().Contain("count(*) filter (where (id > 1))");
        sql.Should().Contain("sum(id) filter (where b)");
        sql.Should().Contain("max(nullableint) filter (where (id > 0))");
    }

    [Fact]
    public void StringAgg_WithFilter_ShouldEmitFilterClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.string_agg(x.String, ",", () => x.Id > 0L)))
            .Should().Contain("string_agg(somestring, E',') filter (where (id > 0))");
    }

    [Fact]
    public void TableFunction_GenerateSeries_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();
        var start = 1L;
        var stop = 3L;

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.generate_series(start, stop))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select generate_series as \"Value\"\n from (select generate_series\n from generate_series(@start, @stop)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_Unnest_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.unnest(SqlFunctions.Parameter<long[]>(0)))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select unnest as \"Value\"\n from (select unnest\n from unnest(@norm_p0)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_UnnestTwoArrays_ShouldRenameBothColumns()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.unnest(
                SqlFunctions.Parameter<long[]>(0), SqlFunctions.Parameter<string[]>(1)))
            .Select(r => new { r.Value1, r.Value2 }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value1, value2\n from (select value1, value2\n from rows from (unnest(@norm_p0), unnest(@norm_p1)) as u(value1, value2)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_UnnestThreeArrays_ShouldRenameAllColumns()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.unnest(
                SqlFunctions.Parameter<long[]>(0), SqlFunctions.Parameter<string[]>(1), SqlFunctions.Parameter<int[]>(2)))
            .Select(r => new { r.Value1, r.Value2, r.Value3 }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value1, value2, value3\n from (select value1, value2, value3\n from rows from (unnest(@norm_p0), unnest(@norm_p1), unnest(@norm_p2)) as u(value1, value2, value3)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_UnnestWithOrdinality_ShouldProjectValueAndOrdinality()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.unnest_with_ordinality(SqlFunctions.Parameter<long[]>(0)))
            .Select(r => new { r.Value, r.Ordinality }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value, ordinality\n from (select value, ordinality\n from rows from (unnest(@norm_p0)) with ordinality as u(value, ordinality)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_UnnestTwoArraysWithOrdinality_ShouldProjectBothColumnsAndOrdinality()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.unnest_with_ordinality(
                SqlFunctions.Parameter<long[]>(0), SqlFunctions.Parameter<string[]>(1)))
            .Select(r => new { r.Value1, r.Value2, r.Ordinality }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value1, value2, ordinality\n from (select value1, value2, ordinality\n from rows from (unnest(@norm_p0), unnest(@norm_p1)) with ordinality as u(value1, value2, ordinality)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_GenerateSubscripts_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.generate_subscripts(SqlFunctions.Parameter<long[]>(0), 1))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select generate_subscripts as \"Value\"\n from (select generate_subscripts\n from generate_subscripts(@norm_p0, 1)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_RegexpMatches_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();
        var source = "a1b2";
        var pattern = "\\d";

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.regexp_matches(source, pattern))
            .Select(r => new { r.Matches }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select regexp_matches as \"Matches\"\n from (select regexp_matches\n from regexp_matches(@source, @pattern)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_RegexpSplitToTable_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();
        var source = "a,b";
        var pattern = ",";

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.regexp_split_to_table(source, pattern))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select regexp_split_to_table as \"Value\"\n from (select regexp_split_to_table\n from regexp_split_to_table(@source, @pattern)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbArrayElements_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_array_elements(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value\n from jsonb_array_elements(@norm_p0) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbArrayElementsText_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_array_elements_text(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value\n from jsonb_array_elements_text(@norm_p0) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbEach_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_each(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.Key, r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select key, value\n from jsonb_each(@norm_p0) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbEachText_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_each_text(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.Key, r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select key, value\n from jsonb_each_text(@norm_p0) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbToRecord_ShouldRenderAliasColumnList()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_to_record<IDynamicRecordRow>(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.A, r.B }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select a, b\n from jsonb_to_record(@norm_p0) as \"t1\"(a integer, b text)");
    }

    [Fact]
    public void TableFunction_JsonbToRecordset_ShouldRenderAliasColumnList()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_to_recordset<IDynamicRecordRow>(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.A, r.B }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select a, b\n from jsonb_to_recordset(@norm_p0) as \"t1\"(a integer, b text)");
    }

    [Fact]
    public void TableFunction_WithUnsupportedLeadingArgument_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx
            .From(() => MismatchedTvf.Values("a integer", "(1)"))
            .Select(r => new { r.A }));

        act.Should().Throw<NotSupportedException>().WithMessage("*LeadingArgument*");
    }

    [Fact]
    public void ClickHouseValuesFunction_ShouldThrowBecauseOnlyClickHouseHasIt()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx
            .From(() => SqlFunctions.ClickHouse.values<IDynamicRecordRow>("(1, 'x')"))
            .Select(r => new { r.A }));

        act.Should().Throw<NotSupportedException>().WithMessage("*values*");
    }

    [Fact]
    public void TableFunction_JsonbObjectKeys_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_object_keys(SqlFunctions.Parameter<JsonDocument>(0)))
            .Select(r => new { r.Key }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select jsonb_object_keys as \"Key\"\n from (select jsonb_object_keys\n from jsonb_object_keys(@norm_p0)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbPathQuery_ShouldCastPathAndEmitCall()
    {
        using var ctx = PostgresTestContext.Create();
        var path = "$.a";

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_path_query(
                SqlFunctions.Parameter<JsonDocument>(0),
                SqlFunctions.Postgres.jsonpath(path)))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select jsonb_path_query as \"Value\"\n from (select jsonb_path_query\n from jsonb_path_query(@norm_p0, cast(@path as jsonpath))) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonArrayElements_ShouldCastDocumentAndProjectValue()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_array_elements("[1,{\"a\":2}]"))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value\n from json_array_elements(cast(E'[1,{\"a\":2}]' as json)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonArrayElementsText_ShouldCastDocumentAndProjectValue()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_array_elements_text("[1,\"a\",null]"))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select value\n from json_array_elements_text(cast(E'[1,\"a\",null]' as json)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonEach_ShouldCastDocumentAndProjectKeyAndValue()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_each("{\"a\":1,\"b\":{\"c\":2}}"))
            .Select(r => new { r.Key, r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select key, value\n from json_each(cast(E'{\"a\":1,\"b\":{\"c\":2}}' as json)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonEachText_ShouldCastDocumentAndProjectKeyAndValue()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_each_text("{\"a\":1,\"b\":2}"))
            .Select(r => new { r.Key, r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select key, value\n from json_each_text(cast(E'{\"a\":1,\"b\":2}' as json)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonbPathQueryTz_ShouldCastArgumentsAndRestoreFunctionColumn()
    {
        using var ctx = PostgresTestContext.Create();
        var path = "$.d.datetime()";
        var vars = "{}";

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.jsonb_path_query_tz(
                SqlFunctions.Parameter<string>(0), path, vars, false))
            .Select(r => new { r.Value }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select jsonb_path_query_tz as \"Value\"\n from (select jsonb_path_query_tz\n from jsonb_path_query_tz(cast(@norm_p0 as jsonb), cast(@path as jsonpath), cast(@vars as jsonb), false)) as \"t1\"");
    }

    [Fact]
    public void TableFunction_JsonToRecord_ShouldRenderAliasColumnList()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_to_record<IDynamicRecordRow>(SqlFunctions.Parameter<string>(0)))
            .Select(r => new { r.A, r.B }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select a, b\n from json_to_record(cast(@norm_p0 as json)) as \"t1\"(a integer, b text)");
    }

    [Fact]
    public void TableFunction_JsonToRecordset_ShouldRenderAliasColumnList()
    {
        using var ctx = PostgresTestContext.Create();

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.json_to_recordset<IDynamicRecordRow>(SqlFunctions.Parameter<string>(0)))
            .Select(r => new { r.A, r.B }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select a, b\n from json_to_recordset(cast(@norm_p0 as json)) as \"t1\"(a integer, b text)");
    }

    [Fact]
    public void TableFunction_TsStat_ShouldEmitCall()
    {
        using var ctx = PostgresTestContext.Create();
        var query = "select to_tsvector('a b')";

        var command = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.ts_stat(query))
            .Select(r => new { r.Word, r.Ndoc, r.Nentry }));

        Normalize(command.DbCommand.CommandText)
            .Should().Be("select word, ndoc, nentry\n from ts_stat(@query) as \"t1\"");
    }

    /// <summary>
    /// The #281 full-text readers of PostgreSQL 17 as FROM sources: <c>ts_debug</c> is wrapped in a
    /// projection that casts its <c>regdictionary</c>/<c>regdictionary[]</c> columns to
    /// <c>text</c>/<c>text[]</c> (they have no CLR mapping), while <c>ts_parse</c> and
    /// <c>ts_token_type</c> keep their bare calls — their text (name) argument form is the one the
    /// members expose. The live shape is asserted in
    /// <c>PostgresFunctionsTests.FullTextTokenizerReaders_ShouldExposeRowsSchemaAndClrTypes</c>.
    /// </summary>
    [Fact]
    [Trait("Issue", "281")]
    public void TableFunction_FullTextTokenizerReaders_ShouldEmitCallsAndProjectDictionaryColumns()
    {
        using var ctx = PostgresTestContext.Create();

        foreach (var name in new[] { "ts_debug", "ts_parse", "ts_token_type" })
            PostgresDialect.Instance.SupportsTableFunction(name).Should().BeTrue($"'{name}' is delivered on PostgreSQL");

        var debug = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.ts_debug(SqlFunctions.Parameter<string>(0)))
            .Select(r => new { r.Alias, r.Description, r.Token, r.Dictionaries, r.Dictionary, r.Lexemes }));

        Normalize(debug.DbCommand.CommandText)
            .Should().Be(
                "select alias, description, token, dictionaries, dictionary, lexemes\n from (select alias, description, token," +
                " dictionaries::text[] as dictionaries, dictionary::text as dictionary, lexemes\n from ts_debug(@norm_p0)) as \"t1\"");

        var parse = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.ts_parse(SqlFunctions.Parameter<string>(0), SqlFunctions.Parameter<string>(1)))
            .Select(r => new { r.Tokid, r.Token }));

        Normalize(parse.DbCommand.CommandText)
            .Should().Be("select tokid, token\n from ts_parse(@norm_p0, @norm_p1) as \"t1\"");

        var types = Prepare(ctx, ctx
            .From(() => SqlFunctions.Postgres.ts_token_type(SqlFunctions.Parameter<string>(0)))
            .Select(r => new { r.Tokid, r.Alias, r.Description }));

        Normalize(types.DbCommand.CommandText)
            .Should().Be("select tokid, alias, description\n from ts_token_type(@norm_p0) as \"t1\"");
    }

    [Fact]
    public void BuiltInTableFunction_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var csv = "a,b";

        var act = () => SqlOf(ctx, ctx.From(() => SqlFunctions.SqlServer.string_split(csv, ","))
            .Select(r => new { r.Value }));

        act.Should().Throw<NotSupportedException>().WithMessage("*string_split*");
    }

    [Fact]
    public void BuiltInTableFunction_Containstable_ShouldThrowOnPostgres()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx
            .From(() => SqlFunctions.SqlServer.containstable<int>("docs", "body", "cat"))
            .Select(r => new { r.Key }));

        act.Should().Throw<NotSupportedException>().WithMessage("*containstable*");
    }

    [Theory]
    [InlineData("url")]
    [InlineData("s3")]
    [InlineData("file")]
    [InlineData("remote")]
    [InlineData("remoteSecure")]
    [InlineData("cluster")]
    [InlineData("clusterAllReplicas")]
    public void BuiltInTableFunction_ClickHouseServerTableFunctions_ShouldThrowOnPostgres(string name)
    {
        using var ctx = PostgresTestContext.Create();
        var location = "http://127.0.0.1/data.csv";
        var format = "CSV";
        var structure = "id UInt64, name String";
        var addresses = "127.0.0.1:9000";
        var cluster = "my_cluster";
        var database = "default";
        var table = "hits";

        var source = name switch
        {
            "url" => ctx.From(() => SqlFunctions.ClickHouse.url<ISimpleEntity>(location, format, structure)),
            "s3" => ctx.From(() => SqlFunctions.ClickHouse.s3<ISimpleEntity>(location, format, structure)),
            "file" => ctx.From(() => SqlFunctions.ClickHouse.file<ISimpleEntity>(location, format, structure)),
            "remote" => ctx.From(() => SqlFunctions.ClickHouse.remote<ISimpleEntity>(addresses, database, table)),
            "remoteSecure" => ctx.From(() => SqlFunctions.ClickHouse.remote_secure<ISimpleEntity>(addresses, database, table)),
            "cluster" => ctx.From(() => SqlFunctions.ClickHouse.cluster<ISimpleEntity>(cluster, database, table)),
            "clusterAllReplicas" => ctx.From(() => SqlFunctions.ClickHouse.cluster_all_replicas<ISimpleEntity>(cluster, database, table)),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown ClickHouse server table function.")
        };

        var act = () => SqlOf(ctx, source.Select(r => new { r.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage($"*{name}*");
    }

    [Fact]
    public void LogicalNot_InWhere_ShouldEmitNotPredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => !x.Boolean!.Value).Select(x => new { x.Id }))
            .Should().Contain("where not (b)");
    }

    [Fact]
    public void LogicalNot_WhenProjected_ShouldEmitNotScalar()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // PostgreSQL has a boolean type valid as a scalar, so no cast/CASE is added around the negation.
        var sql = SqlOf(ctx, e.Select(x => !x.Boolean!.Value));

        sql.Should().Contain("not (b)");
        sql.Should().NotContain("cast(");
    }

    [Fact]
    public void Negate_ShouldParenthesiseOperand()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => -x.Id)).Should().Contain("-(id)");
    }

    [Fact]
    public void OnesComplement_ShouldEmitTilde()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Select(x => ~x.Id)).Should().Contain("~(id)");
    }

    [Fact]
    public void LogicalNot_OfAnd_ShouldNegateWholePredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => !(x.Boolean!.Value && x.Id > 1L)).Select(x => new { x.Id }))
            .Should().Contain("not ((b and (id > 1)))");
    }

    [Fact]
    public void LogicalNot_OfOr_ShouldNegateWholePredicate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => !(x.Boolean!.Value || x.Id > 1L)).Select(x => new { x.Id }))
            .Should().Contain("not ((b or (id > 1)))");
    }

    public sealed class CteNumberRow
    {
        public int n { get; set; }
    }

    [Fact]
    public void Cte_NonRecursive_ShouldEmitWithClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var cte = e.Where(x => x.Id > 1).Select(x => new { x.Id });
        var sql = SqlOf(ctx, ctx.With("recent", cte).From("recent").Select(t => new { id = t["id"].AsInt }));

        sql.Should().StartWith("with recent as (select id\n from complex_entity");
        sql.Should().Contain("where (id > 1))");
        sql.Should().EndWith("select id\n from recent");
    }

    [Fact]
    public void Cte_TwoChained_ShouldEmitBothWithClauses()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var first = e.Where(x => x.Id > 1).Select(x => new { x.Id });
        var second = ctx.From("first").Select(t => new { id = t["id"].AsInt });
        var sql = SqlOf(ctx, ctx.With("first", first).With("second", second).From("second").Select(t => new { id = t["id"].AsInt }));

        sql.Should().StartWith("with first as (select id\n from complex_entity");
        sql.Should().Contain("), second as (select id\n from first)");
        sql.Should().EndWith("select id\n from second");
    }

    [Fact]
    public void Cte_NestedBody_ShouldHoistIntoSingleTopLevelWith()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var inner = ctx.With("i", e.Where(x => x.Id > 1).Select(x => new { x.Id }))
            .From("i")
            .Select(t => new { id = t["id"].AsInt });

        var sql = SqlOf(ctx, ctx.With("o", inner).From("o").Select(t => new { id = t["id"].AsInt }));

        // PostgreSQL renders the hoisted declaration tree as one flat `with`, with the nested `i`
        // declared before the `o` that consumes it; still the ANSI form (no `recursive` needed here).
        sql.Should().Be("with i as (select id\n from complex_entity\n where (id > 1)), o as (select id\n from i) select id\n from o");
    }

    [Fact]
    public void Cte_ForwardSiblingReference_ShouldOrderDependencyBeforeConsumer()
    {
        using var ctx = PostgresTestContext.Create();

        // `b` reads the name `a` while `a` is declared only afterwards, so the hoist has to move the
        // declaration of `a` ahead of `b` (declaration order alone is not the dependency order).
        var a = ctx.From<IComplexEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var b = ctx.From("a").Select(t => new { id = t["id"].AsInt });

        var sql = SqlOf(ctx, ctx.With("b", b).With("a", a).From("b").Select(t => new { id = t["id"].AsInt }));

        sql.Should().StartWith("with a as (select id\n from complex_entity");
        sql.Should().Contain("), b as (select id\n from a)");
        sql.Should().EndWith("select id\n from b");
    }

    [Fact]
    public void Cte_NestedBodyJoinedToAnotherCte_ShouldHoistMergedDeclarations()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // The joined side is a CTE scope whose body itself carries a nested declaration. Joining it
        // merges its declarations into the outer statement (CteMerge.Merge), which the hoist then
        // flattens into one top-level `with`.
        var nested = ctx.With("i", ctx.From<ISimpleEntity>().Where(s => s.Id > 1).Select(s => new { s.Id }))
            .From("i")
            .Select(t => new { id = t["id"].AsInt });
        var right = ctx.With("o", nested).From("o");

        var sql = SqlOf(ctx, e
            .Join(right, (l, r) => l.Id == r.GetInt64("id"))
            .Select(p => new { Id = p.Item1.Id, Other = p.Item2.GetInt64("id") }));

        sql.Should().StartWith("with i as (select id\n from simple_entity");
        sql.Should().Contain("), o as (select id\n from i)");
        sql.Should().Contain("from complex_entity as \"t1\"\n join o as \"t2\"");
    }

    [Fact]
    public void Cte_JoinedToAnotherCte_ShouldQualifyAliasColumns()
    {
        using var ctx = PostgresTestContext.Create();

        var left = ctx.From<IComplexEntity>().Select(x => new { x.Id });
        var right = ctx.From<ISimpleEntity>().Select(x => new { x.Id });

        var sql = SqlOf(ctx, ctx.With("l", left).With("r", right)
            .From("l")
            .Join(ctx.From("r"), (l, r) => l.GetInt64("id") == r.GetInt64("id"))
            .Select(p => new { Id = p.Item1.GetInt64("id"), Other = p.Item2.GetInt64("id") }));

        sql.Should().Be("with l as (select id\n from complex_entity), r as (select id\n from simple_entity) select t1.id, t2.id\n from l as \"t1\"\n join r as \"t2\" on t1.id = t2.id");
    }

    [Fact]
    public void Cte_Source_ShouldSupportGroupByHavingOrderByLimit()
    {
        using var ctx = PostgresTestContext.Create();
        var cte = ctx.From<IComplexEntity>().Select(x => new { x.Id, somestring = x.String });

        var sql = SqlOf(ctx, ctx.With("recent", cte)
            .From("recent")
            .Where(t => t.GetInt64("id") > 0)
            .GroupBy(t => new { somestring = t.GetString("somestring") })
            .Having(t => SqlFunctions.Sql.count() > 1)
            .OrderBy(t => t.GetString("somestring"))
            .Limit(5)
            .Select(t => new { somestring = t.GetString("somestring"), count = SqlFunctions.Sql.count() }));

        sql.Should().StartWith("with recent as (select id, somestring\n from complex_entity) select somestring, count(*) as \"count\"\n from recent");
        sql.Should().Contain("group by somestring");
        sql.Should().Contain("having (count(*) > 1)");
        sql.Should().Contain("order by somestring");
        sql.Should().EndWith("limit 5");
    }

    [Fact]
    public void Cte_Recursive_ShouldEmitWithRecursiveKeyword()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var anchor = e.Where(s => s.Id == 1).Select(s => new CteNumberRow { n = s.Id });
        var step = ctx.From("nums").Where(t => t["n"].AsInt < 5).Select(t => new CteNumberRow { n = t["n"].AsInt + 1 });
        var body = anchor.UnionAll(step);

        var sql = SqlOf(ctx, ctx.WithRecursive("nums", body).From("nums").Select(t => new CteNumberRow { n = t["n"].AsInt }));

        // PostgreSQL uses the ANSI `with recursive` form and has no maxrecursion option.
        sql.Should().StartWith("with recursive nums as (");
        sql.Should().Contain(" union all ");
        sql.Should().Contain("select n\n from nums");
        sql.Should().NotContain("maxrecursion");
    }

    [Fact]
    public void Cte_Recursive_WithDistinctUnion_ShouldEmitUnionNotUnionAll()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var anchor = e.Where(s => s.Id == 1).Select(s => new CteNumberRow { n = s.Id });
        var step = ctx.From("nums").Where(t => t["n"].AsInt < 5).Select(t => new CteNumberRow { n = t["n"].AsInt + 1 });
        var body = anchor.Union(step);

        var sql = SqlOf(ctx, ctx.WithRecursive("nums", body).From("nums").Select(t => new CteNumberRow { n = t["n"].AsInt * 2 }));

        // PostgreSQL uses the ANSI `with recursive` form and has no maxrecursion option.
        sql.Should().StartWith("with recursive nums as (");
        sql.Should().Contain(" union ");
        sql.Should().NotContain("union all");
        sql.Should().Contain("(n * 2)");
        sql.Should().NotContain("from (select");
        sql.Should().NotContain("maxrecursion");
    }

    [Fact]
    public void RowNumber_ShouldEmitOverWithPartitionAndOrder()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(partitionBy: () => x.Int, orderBy: () => x.Id)
        }));

        sql.Should().Be("select id, row_number() over (partition by nullableint order by id) as \"rn\"\n from complex_entity");
    }

    [Fact]
    public void RankAndDenseRank_ShouldEmitOverWithOrder()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            r = SqlFunctions.Sql.rank().Over(SqlFunctions.Sql.asc(() => x.Id)),
            dr = SqlFunctions.Sql.dense_rank().Over(SqlFunctions.Sql.asc(() => x.Id))
        }));

        sql.Should().Be("select id, rank() over (order by id) as \"r\", dense_rank() over (order by id) as \"dr\"\n from complex_entity");
    }

    [Fact]
    public void PercentRankCumeDist_ShouldEmitOverWithOrder()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            pr = SqlFunctions.Sql.percent_rank().Over(SqlFunctions.Sql.asc(() => x.Id)),
            cd = SqlFunctions.Sql.cume_dist().Over(SqlFunctions.Sql.asc(() => x.Id))
        }));

        sql.Should().Be("select id, percent_rank() over (order by id) as \"pr\", cume_dist() over (order by id) as \"cd\"\n from complex_entity");
    }

    [Fact]
    public void UniqAggregates_ShouldThrowBecausePostgresHasNoUniq()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.uniq_exact(x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*uniq*");
    }

    [Fact]
    public void QuantileAggregates_ShouldThrowBecausePostgresHasNoQuantile()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.quantile(0.5, x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*quantile*");
    }

    [Fact]
    public void QuantilesAggregates_ShouldThrowBecausePostgresHasNoQuantile()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.quantiles(new[] { 0.25, 0.5 }, x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*quantile*");
    }

    [Fact]
    public void TopKAggregates_ShouldThrowBecausePostgresHasNoTopK()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.ClickHouse.top_k(3, x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*topK*");
    }

    [Fact]
    public void AnyAggregates_ShouldThrowBecausePostgresHasNoAnyAggregate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => SqlFunctions.Sql.any_agg(x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*any*");
    }

    [Fact]
    public void JsonExtract_ShouldThrowBecausePostgresHasNoJsonExtract()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        Action[] acts =
        [
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_string(x.String, "s") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_int(x.String, "n") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_float(x.String, "f") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_bool(x.String, "b") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_raw(x.String, "o") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_has(x.String, "s") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_length(x.String, "a") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_type(x.String, "s") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.visit_param_extract_string(x.String, "s") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.visit_param_extract_int(x.String, "n") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.visit_param_extract_float(x.String, "f") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.visit_param_extract_bool(x.String, "b") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.visit_param_extract_raw(x.String, "o") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_keys(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_array_raw(x.String, "a") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_extract_keys_and_values<int>(x.String) }))
        ];

        foreach (var act in acts)
            act.Should().Throw<NotSupportedException>().WithMessage("*JSONExtract*");
    }

    [Fact]
    public void NativeJsonFunctions_ShouldThrowBecausePostgresHasNoNativeJson()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        Action[] acts =
        [
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_all_paths(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.json_all_paths_with_types(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_json_string(x.String) }))
        ];

        foreach (var act in acts)
            act.Should().Throw<NotSupportedException>().WithMessage("*native-JSON*");
    }

    [Fact]
    public void DictFunctions_ShouldThrowBecausePostgresHasNoDictionaries()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        Action[] acts =
        [
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_get<string, long>("d", "a", x.Id) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_get_or_default<string, long>("d", "a", x.Id, "n/a") })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_has<long>("d", x.Id) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_get_hierarchy<long>("d", x.Id) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_get_children<long>("d", x.Id) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.dict_is_in<long>("d", x.Id, 3L) }))
        ];

        foreach (var act in acts)
            act.Should().Throw<NotSupportedException>().WithMessage("*dictionary*");
    }

    [Fact]
    public void DateConversionFunctions_ShouldThrowBecausePostgresHasNoClickHouseDateSurface()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        Action[] acts =
        [
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_date(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_date_time(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_date32(x.String) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_year(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_day_of_week(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_start_of_month(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_monday(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_yyyymm(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_yyyymmdd(x.Datetime) })),
            () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.ClickHouse.to_unix_timestamp(x.Datetime) }))
        ];

        foreach (var act in acts)
            act.Should().Throw<NotSupportedException>().WithMessage("*not supported by this provider*");
    }

    [Fact]
    public void Split_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new { V = x.String!.Split(',') }));

        act.Should().Throw<NotSupportedException>().WithMessage("*string.Split*");
    }

    [Fact]
    public void SessionInfoFunctions_ShouldUsePostgresNames()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            T = SqlFunctions.Postgres.pg_typeof(x.Id),
            CU = SqlFunctions.Sql.current_user(),
            SU = SqlFunctions.Sql.session_user(),
            CS = SqlFunctions.Sql.current_schema(),
            CD = SqlFunctions.Sql.current_database(),
            Ver = SqlFunctions.Sql.version()
        }));

        sql.Should().Contain("cast(pg_typeof(id) as text)");
        sql.Should().Contain("current_user");
        sql.Should().Contain("session_user");
        sql.Should().Contain("current_schema");
        sql.Should().Contain("current_database()");
        sql.Should().Contain("version()");
    }

    [Fact]
    public void UuidGenerators_ShouldUsePostgresNames()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            U = SqlFunctions.Sql.gen_random_uuid()
        }));

        sql.Should().Contain("gen_random_uuid()");

        // T260 (#260): uuidv7() exists only from PostgreSQL 18, so an unversioned context refuses it
        // instead of emitting SQL the server rejects; the explicit-18 native rendering is covered by
        // T260PostgresFunctionCapabilityTests.
        var v7 = () => SqlOf(ctx, e.Select(x => new { V7 = SqlFunctions.Sql.uuidv7() }));
        v7.Should().Throw<NotSupportedException>()
            .WithMessage("The uuidv7 function is not supported by this provider.");
    }

    [Fact]
    public void GroupByWithTotals_ShouldThrowBecausePostgresHasNoTotals()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.GroupBy(x => new { x.Int }).WithTotals().Select(x => new { x.Int }));

        act.Should().Throw<NotSupportedException>().WithMessage("*WITH TOTALS*");
    }

    [Fact]
    public void BuiltInTableFunction_Numbers_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var count = 3L;

        var act = () => SqlOf(ctx, ctx.From(() => SqlFunctions.ClickHouse.numbers(count))
            .Select(r => new { r.Value }));

        act.Should().Throw<NotSupportedException>().WithMessage("*numbers*");
    }

    [Fact]
    public void BuiltInTableFunction_Zeros_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var count = 3L;

        var act = () => SqlOf(ctx, ctx.From(() => SqlFunctions.ClickHouse.zeros(count))
            .Select(r => new { r.Value }));

        act.Should().Throw<NotSupportedException>().WithMessage("*zeros*");
    }

    [Fact]
    public void BuiltInTableFunction_GenerateRandom_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx.From(() => SqlFunctions.ClickHouse.generate_random())
            .Select(r => new { r.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage("*generateRandom*");
    }

    [Fact]
    public void GlobalIn_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e
            .Where(x => SqlFunctions.ClickHouse.global_in(
                x.Id,
                ctx.From<ISimpleEntity>().Where(y => y.Id > 1).Select(y => y.Id)))
            .Select(x => new { x.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage("*GLOBAL IN*");
    }

    [Fact]
    public void GlobalIn_Values_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();
        var values = new List<int> { 1, 2 };

        var act = () => SqlOf(ctx, e
            .Where(x => SqlFunctions.ClickHouse.global_in(x.Id, values))
            .Select(x => new { x.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage("*GLOBAL IN*");
    }

    [Fact]
    public void JsonPath_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e
            .Select(x => new { V = SqlFunctions.ClickHouse.json_value(x.String, "$.a") }));

        act.Should().Throw<NotSupportedException>().WithMessage("*JSONPath*");
    }

    [Fact]
    public void QueryModifiers_ShouldThrowBecausePostgresHasNone()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        ((Action)(() => SqlOf(ctx, e.Final().Select(x => new { x.Id }))))
            .Should().Throw<NotSupportedException>().WithMessage("*FINAL*");

        ((Action)(() => SqlOf(ctx, ctx.From<IComplexEntity>(o => o.Sample(0.1)).Select(x => new { x.Id }))))
            .Should().Throw<NotSupportedException>().WithMessage("*SAMPLE*");

        ((Action)(() => SqlOf(ctx, e.PreWhere(x => x.Id > 0L).Select(x => new { x.Id }))))
            .Should().Throw<NotSupportedException>().WithMessage("*PREWHERE*");

        ((Action)(() => SqlOf(ctx, e.Settings(("max_threads", "2")).Select(x => new { x.Id }))))
            .Should().Throw<NotSupportedException>().WithMessage("*SETTINGS*");
    }

    [Fact]
    public void LimitBy_ShouldThrowBecausePostgresHasNoLimitBy()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.LimitBy(2, x => x.Int).Select(x => new { x.Int }));

        act.Should().Throw<NotSupportedException>().WithMessage("*LIMIT BY*");
    }

    [Fact]
    public void Iif_ShouldEmitCaseExpression()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Sql.iif(x.Id > 0L, "yes", "no") }));

        sql.Should().Contain("case when");
        sql.Should().Contain("then E'yes' else E'no' end");
    }

    [Fact]
    public void NthValue_ShouldEmitOverWithOrder()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            V = SqlFunctions.Sql.nth_value(x.Id, 2).Over(SqlFunctions.Sql.asc(() => x.Id))
        }));

        sql.Should().Contain("nth_value(id, 2) over (order by id)");
    }

    [Fact]
    public void Choose_ShouldThrowBecausePostgresHasNoChoose()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new { C = SqlFunctions.SqlServer.choose(1, "a", "b") }));

        act.Should().Throw<NotSupportedException>().WithMessage("*choose*");
    }

    [Fact]
    public void WindowOrderByDescending_ShouldEmitDesc()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            r = SqlFunctions.Sql.row_number().Over(
                partitionBy: new Expression<Func<object?>>[] { () => x.Int },
                orderBy: new[] { SqlFunctions.Sql.desc(() => x.Id) })
        }));

        sql.Should().Be("select id, row_number() over (partition by nullableint order by id desc) as \"r\"\n from complex_entity");
    }

    [Fact]
    public void WindowScalarOverload_ShouldMatchTheArrayOverloadSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // The scalar (partition, WindowOrder) overload is a call-shape alias for the single-element array
        // form; both shapes must render byte-identical SQL, with and without a frame.
        var scalar = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(
                partitionBy: () => x.Int,
                orderBy: SqlFunctions.Sql.asc(() => x.Id))
        }));
        var array = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(
                partitionBy: new Expression<Func<object?>>[] { () => x.Int },
                orderBy: new WindowOrder[] { SqlFunctions.Sql.asc(() => x.Id) })
        }));
        scalar.Should().Be(array);

        var scalarDesc = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            r = SqlFunctions.Sql.row_number().Over(
                partitionBy: () => x.Int,
                orderBy: SqlFunctions.Sql.desc(() => x.Id))
        }));
        var arrayDesc = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            r = SqlFunctions.Sql.row_number().Over(
                partitionBy: new Expression<Func<object?>>[] { () => x.Int },
                orderBy: new WindowOrder[] { SqlFunctions.Sql.desc(() => x.Id) })
        }));
        scalarDesc.Should().Be(arrayDesc);
        scalarDesc.Should().Be("select id, row_number() over (partition by nullableint order by id desc) as \"r\"\n from complex_entity");

        var scalarFrame = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            v = SqlFunctions.Sql.sum_over(x.Id).Over(
                partitionBy: () => x.Int,
                orderBy: SqlFunctions.Sql.asc(() => x.Id),
                frame: WindowFrame.Rows(1, 1))
        }));
        var arrayFrame = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            v = SqlFunctions.Sql.sum_over(x.Id).Over(
                new Expression<Func<object?>>[] { () => x.Int },
                new WindowOrder[] { SqlFunctions.Sql.asc(() => x.Id) },
                WindowFrame.Rows(1, 1))
        }));
        scalarFrame.Should().Be(arrayFrame);
        scalarFrame.Should().Contain("over (partition by nullableint order by id rows between 1 preceding and 1 following)");
    }

    [Fact]
    public void WindowScalarOverload_WithNullPartition_ShouldEmitNoPartitionClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // `partitionBy: null` is the same no-partition call shape as a null partition array, an empty
        // partition array and the order-only overload: SplitWindowArguments forwards the null argument
        // untouched (Visitors/WindowSql.cs:163-164) and ParseWindowPartitions yields zero partitions for
        // a null/constant-null expression and for an empty array (Visitors/WindowSql.cs:65-72), so the
        // translator emits no `partition by` (Visitors/WindowFunctionTranslator.cs:152-154). All four
        // shapes must render byte-identical SQL.
        var scalar = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(
                partitionBy: (Expression<Func<object?>>?)null,
                orderBy: SqlFunctions.Sql.asc(() => x.Id))
        }));
        var arrayNull = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(
                partitionBy: (Expression<Func<object?>>[]?)null,
                orderBy: new WindowOrder[] { SqlFunctions.Sql.asc(() => x.Id) })
        }));
        var arrayEmpty = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(
                partitionBy: new Expression<Func<object?>>[0],
                orderBy: new WindowOrder[] { SqlFunctions.Sql.asc(() => x.Id) })
        }));
        var orderOnly = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over(SqlFunctions.Sql.asc(() => x.Id))
        }));

        scalar.Should().Be(arrayNull);
        scalar.Should().Be(arrayEmpty);
        scalar.Should().Be(orderOnly);
        scalar.Should().NotContainEquivalentOf("partition by");
        scalar.Should().Contain("row_number() over (order by id)");
    }

    [Fact]
    public void LagAndLead_ShouldEmitOffsetAndDefault()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            prev = SqlFunctions.Sql.lag(x.Id, 1, 0L).Over(SqlFunctions.Sql.asc(() => x.Id)),
            next = SqlFunctions.Sql.lead(x.Int, 2, 0).Over(SqlFunctions.Sql.asc(() => x.Id))
        }));

        sql.Should().Be("select id, lag(id, 1, 0) over (order by id) as \"prev\", lead(nullableint, 2, 0) over (order by id) as \"next\"\n from complex_entity");
    }

    [Fact]
    public void WindowAggregate_ShouldEmitOverPartition()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            total = SqlFunctions.Sql.sum_over(x.Id).Over(partitionBy: () => x.Int),
            n = SqlFunctions.Sql.count_over().Over(partitionBy: () => x.Int)
        }));

        sql.Should().Be("select id, sum(id) over (partition by nullableint) as \"total\", count(*) over (partition by nullableint) as \"n\"\n from complex_entity");
    }

    [Fact]
    public void WindowFrame_ShouldEmitRowsBetween()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            running = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RowsUnboundedPrecedingToCurrentRow),
            sliding = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.Rows(1, 1))
        }));

        sql.Should().Be("select id, sum(id) over (order by id rows between unbounded preceding and current row) as \"running\", sum(id) over (order by id rows between 1 preceding and 1 following) as \"sliding\"\n from complex_entity");
    }

    [Fact]
    public void NtileAndFirstLastValue_ShouldEmitOver()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            bucket = SqlFunctions.Sql.ntile(2).Over(SqlFunctions.Sql.asc(() => x.Id)),
            first = SqlFunctions.Sql.first_value(x.Int).Over(partitionBy: () => x.Int, orderBy: () => x.Id),
            last = SqlFunctions.Sql.last_value(x.Int).Over(partitionBy: () => x.Int, orderBy: () => x.Id)
        }));

        sql.Should().Be("select id, ntile(2) over (order by id) as \"bucket\", first_value(nullableint) over (partition by nullableint order by id) as \"first\", last_value(nullableint) over (partition by nullableint order by id) as \"last\"\n from complex_entity");
    }

    [Fact]
    public void WindowFrame_FullBoundaries_ShouldEmitRowsAndRange()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            full = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.desc(() => x.Id),
                WindowFrame.Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.UnboundedFollowing)),
            range = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RangeUnboundedPrecedingToCurrentRow)
        }));

        sql.Should().Contain("sum(id) over (order by id desc rows between unbounded preceding and unbounded following)");
        sql.Should().Contain("sum(id) over (order by id range between unbounded preceding and current row)");
    }

    [Fact]
    public void WindowFunction_WithoutOver_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new { x.Id, rn = SqlFunctions.Sql.row_number() }));

        act.Should().Throw<NotSupportedException>().WithMessage("*Over*");
    }

    [Fact]
    public void WindowFrameGroups_ShouldEmitGroupsUnit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            v = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.Groups(1, 1))
        }));

        sql.Should().Contain("sum(id) over (order by id groups between 1 preceding and 1 following) as \"v\"");
    }

    [Fact]
    public void WindowFrameExclusion_ShouldEmitEveryVariant()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            cur = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RowsUnboundedPrecedingToCurrentRow.WithExclusion(WindowFrameExclusion.CurrentRow)),
            grp = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RowsUnboundedPrecedingToCurrentRow.WithExclusion(WindowFrameExclusion.Group)),
            tie = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RowsUnboundedPrecedingToCurrentRow.WithExclusion(WindowFrameExclusion.Ties)),
            noo = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.RowsUnboundedPrecedingToCurrentRow.WithExclusion(WindowFrameExclusion.NoOthers))
        }));

        sql.Should().Contain("rows between unbounded preceding and current row exclude current row");
        sql.Should().Contain("rows between unbounded preceding and current row exclude group");
        sql.Should().Contain("rows between unbounded preceding and current row exclude ties");
        sql.Should().Contain("rows between unbounded preceding and current row exclude no others");
    }

    [Fact]
    public void NamedWindow_ShouldEmitWindowClauseAndOverReference()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var b = e.Window("w", partitionBy: [x => x.Int], orderBy: [e.Asc(x => x.Id)]);
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w"),
            total = SqlFunctions.Sql.sum_over(x.Id).Over("w")
        }));

        sql.Should().Contain("row_number() over w as \"rn\"");
        sql.Should().Contain("sum(id) over w as \"total\"");
        sql.Should().Contain("window w as (partition by nullableint order by id)");
    }

    [Fact]
    public void NamedWindow_WithGroupsFrameAndExclusion_ShouldEmitInClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var b = e.Window(
            "w",
            orderBy: [e.Asc(x => x.Id)],
            frame: WindowFrame.Groups(1, 1).WithExclusion(WindowFrameExclusion.Ties));
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            total = SqlFunctions.Sql.sum_over(x.Id).Over("w")
        }));

        sql.Should().Contain("window w as (order by id groups between 1 preceding and 1 following exclude ties)");
    }

    [Fact]
    public void NamedWindow_TwoWindows_ShouldEmitCommaSeparatedClause()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var b = e
            .Window("w1", orderBy: [e.Asc(x => x.Id)])
            .Window("w2", partitionBy: [x => x.Int]);
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            r1 = SqlFunctions.Sql.rank().Over("w1"),
            r2 = SqlFunctions.Sql.count_over().Over("w2")
        }));

        sql.Should().Contain("window w1 as (order by id), w2 as (partition by nullableint)");
    }

    [Fact]
    public void NamedWindow_UnknownName_ShouldStillEmitReference()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("notdeclared")
        }));

        sql.Should().Contain("row_number() over notdeclared");
    }

    [Fact]
    public void NamedWindow_InvalidReferenceName_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("bad name")
        }));

        act.Should().Throw<ArgumentException>().WithMessage("*identifier*");
    }

    [Fact]
    public void NamedWindow_ShouldReuseCachedPlanWithoutLosingTheClause()
    {
        using var ctx = PostgresTestContext.Create();

        var e1 = ctx.From<IComplexEntity>();
        var first = SqlOfCached(ctx, e1.Window("w", orderBy: [e1.Asc(x => x.Id)]).Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w")
        }));

        // A fresh, structurally identical command must hit the cached plan. In Debug the plan's
        // GetCacheVersion re-checks the clone's plan hash, which includes WindowsPlanHash.
        var e2 = ctx.From<IComplexEntity>();
        var second = SqlOfCached(ctx, e2.Window("w", orderBy: [e2.Asc(x => x.Id)]).Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w")
        }));

        second.Should().Be(first);
        second.Should().Contain("window w as (order by id)");
    }

    [Fact]
    public void WindowFrameGroups_ExclusionOnPlainFrame_ShouldRenderExclusion()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            x.Id,
            v = SqlFunctions.Sql.sum_over(x.Id).Over(
                SqlFunctions.Sql.asc(() => x.Id),
                WindowFrame.Range(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow)
                    .WithExclusion(WindowFrameExclusion.Group))
        }));

        sql.Should().Contain("range between unbounded preceding and current row exclude group");
    }

    public interface ITvfRow
    {
        [Column("id")]
        long Id { get; set; }
        [Column("value")]
        string? Value { get; set; }
    }

    public interface IDynamicRecordRow
    {
        [Column("a")]
        int A { get; set; }
        [Column("b")]
        string? B { get; set; }
    }

    private static class Tvf
    {
        public static TvfEntityBuilder<ITvfRow> AllRows() => new("all_rows");

        public static TvfEntityBuilder<ITvfRow> ById(long id) => new("rows_by_id");

        public static TvfEntityBuilder<ITvfRow> Between(long lo, long hi) => new("rows_between", "app");
    }

    private static class MismatchedTvf
    {
        public static TvfEntityBuilder<IDynamicRecordRow> Values(string structure, string tuples) => new("user_values", null, null, null, Array.Empty<int>(), TableFunctionSchema.LeadingArgument);
    }

    [Fact]
    public void TableFunction_NoArgs_ShouldEmitCallWithRequiredAlias()
    {
        using var ctx = PostgresTestContext.Create();

        SqlOf(ctx, ctx.From(() => Tvf.AllRows()).Select(r => new { r.Id }))
            .Should().Be("select id\n from all_rows() as \"t1\"");
    }

    [Fact]
    public void TableFunction_WithArgument_ShouldEmitParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var id = 5L;

        var command = Prepare(ctx, ctx.From(() => Tvf.ById(id)).Select(r => new { r.Id }));

        Normalize(command.DbCommand.CommandText).Should().Be("select id\n from rows_by_id(@id) as \"t1\"");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.ParameterName.Should().Be("id");
    }

    [Fact]
    public void TableFunction_TwoArgumentsAndSchema_ShouldEmitQualifiedCall()
    {
        using var ctx = PostgresTestContext.Create();
        var lo = 1L;
        var hi = 3L;

        var command = Prepare(ctx, ctx.From(() => Tvf.Between(lo, hi)).Select(r => new { r.Id }));

        Normalize(command.DbCommand.CommandText).Should().Be("select id\n from app.rows_between(@lo, @hi) as \"t1\"");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("lo", "hi");
    }

    [Fact]
    public void TableFunction_JoinedToTable_ShouldAliasBothSources()
    {
        using var ctx = PostgresTestContext.Create();
        var complex = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, ctx
            .From(() => Tvf.AllRows())
            .Join(complex, (r, c) => r.Id == c.Id)
            .Select(p => new { p.Item1.Value, p.Item2.String }));

        sql.Should().Be("select t1.value, t2.somestring as \"String\"\n from all_rows() as \"t1\"\n join complex_entity as \"t2\" on t1.id = t2.id");
    }

    [Fact]
    public void TableFunction_AsJoinedSource_ShouldAliasBothSources()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, simple
            .Join(ctx.From(() => Tvf.AllRows()), (s, r) => r.Id == s.Id)
            .Select(p => new { p.Item1.Id, p.Item2.Value }));

        sql.Should().Be("select t1.id, t2.value\n from simple_entity as \"t1\"\n join all_rows() as \"t2\" on t2.id = cast(t1.id as bigint)");
    }

    [Fact]
    public void TableFunction_CrossApply_ShouldRenderAppliedSource()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, simple
            .CrossApply(ctx.From(() => Tvf.AllRows()))
            .Select(p => new { p.Item1.Id, p.Item2.Value }));

        sql.Should().Be("select t1.id, t2.value\n from simple_entity as \"t1\"\n cross join lateral all_rows() as \"t2\"");
    }

    [Fact]
    public void TableFunction_CrossApply_Correlated_ShouldRenderLateralSubquery()
    {
        using var ctx = PostgresTestContext.Create();
        var simple = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, simple
            .CrossApply(s => ctx.From(() => Tvf.ById(s.Id)))
            .Select(p => new { p.Item1.Id, p.Item2.Value }));

        sql.Should().Be("select t1.id, t3.value\n from simple_entity as \"t1\"\n cross join lateral (select t2.id, t2.value\n from rows_by_id(cast(t1.id as bigint)) as \"t2\") as \"t3\"");
    }

    [Fact]
    public void BooleanAggregates_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.bool_and(x.Boolean),
            B = SqlFunctions.Postgres.bool_or(x.Boolean),
            C = SqlFunctions.Postgres.every(x.Boolean)
        }));

        sql.Should().Contain("bool_and(b)");
        sql.Should().Contain("bool_or(b)");
        sql.Should().Contain("every(b)");
    }

    [Fact]
    public void BitAggregates_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.bit_and(x.Id),
            B = SqlFunctions.Postgres.bit_or(x.Id),
            C = SqlFunctions.Postgres.bit_xor(x.Id)
        }));

        sql.Should().Contain("bit_and(id)");
        sql.Should().Contain("bit_or(id)");
        sql.Should().Contain("bit_xor(id)");
    }

    [Fact]
    public void StatisticalAggregates_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Sql.corr(x.Id, x.Id),
            B = SqlFunctions.Sql.covar_pop(x.Id, x.Id),
            C = SqlFunctions.Sql.covar_samp(x.Id, x.Id),
            D = SqlFunctions.Postgres.regr_slope(x.Id, x.Id),
            E = SqlFunctions.Postgres.regr_intercept(x.Id, x.Id),
            F = SqlFunctions.Postgres.regr_r2(x.Id, x.Id),
            G = SqlFunctions.Postgres.regr_count(x.Id, x.Id),
            H = SqlFunctions.Postgres.regr_avgx(x.Id, x.Id),
            I = SqlFunctions.Postgres.regr_avgy(x.Id, x.Id),
            J = SqlFunctions.Postgres.regr_sxx(x.Id, x.Id),
            K = SqlFunctions.Postgres.regr_sxy(x.Id, x.Id),
            L = SqlFunctions.Postgres.regr_syy(x.Id, x.Id)
        }));

        sql.Should().Contain("corr(id, id)");
        sql.Should().Contain("covar_pop(id, id)");
        sql.Should().Contain("covar_samp(id, id)");
        sql.Should().Contain("regr_slope(id, id)");
        sql.Should().Contain("regr_intercept(id, id)");
        sql.Should().Contain("regr_r2(id, id)");
        sql.Should().Contain("regr_count(id, id)");
        sql.Should().Contain("regr_avgx(id, id)");
        sql.Should().Contain("regr_avgy(id, id)");
        sql.Should().Contain("regr_sxx(id, id)");
        sql.Should().Contain("regr_sxy(id, id)");
        sql.Should().Contain("regr_syy(id, id)");
    }

    /// <summary>
    /// The PostgreSQL 17 <c>any_value</c> aggregate of #281 (#347 D4) is <c>anyelement → anyelement</c>,
    /// so it is rendered as the bare native aggregate over a column (no cast: an untyped constant would
    /// have no target type) and refuses a result shape the row materialiser cannot read back.
    /// </summary>
    [Fact]
    [Trait("Issue", "281")]
    public void AnyValueAggregate_ShouldEmitAndRefuseNonScalarResults()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.any_value(x.Int) }));

        sql.Should().Contain("any_value(nullableint)");
        sql.Should().NotContain("cast(", "anyelement takes the column's own type, so no cast is emitted");

        // The aggregate is polymorphic: the CLR result type is the only read-back contract, so a shape
        // outside the single-column set is refused before any SQL or parameter is produced.
        var act = () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.any_value<object>(x) }));

        act.Should().Throw<NotSupportedException>().WithMessage("*any_value*polymorphic*");
    }

    /// <summary>
    /// The #281 (#347 D4) group-2 aggregates render natively and, for <c>xmlagg</c>, in the only form
    /// PostgreSQL has: <c>xmlagg(xml)</c>. The operand is cast to <c>xml</c> because there is no
    /// <c>xmlagg(text)</c>/<c>xmlagg(integer)</c> overload (measured <c>42883</c>), so the rendered call
    /// is the one that resolves; the JSON aggregates take their arguments uncast (<c>anyelement</c> and
    /// <c>"any"</c>).
    /// </summary>
    [Fact]
    [Trait("Issue", "281")]
    public void XmlAndStrictJsonAggregates_ShouldEmitResolvableForms()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            X = SqlFunctions.Postgres.xmlagg(x.String),
            A = SqlFunctions.Postgres.json_agg_strict(x.Int),
            B = SqlFunctions.Postgres.jsonb_agg_strict(x.Int),
            U = SqlFunctions.Postgres.json_object_agg_unique(x.String, x.Int),
            S = SqlFunctions.Postgres.json_object_agg_unique_strict(x.String, x.Int)
        }));

        // xmlagg has exactly one overload, xmlagg(xml) -> xml, so the operand is cast and the emitted
        // call is the resolvable one: the uncast form was measured as 42883 "function xmlagg(text)".
        sql.Should().Contain("xmlagg(cast(somestring as xml))");
        sql.Should().NotContain("xmlagg(somestring)", "xmlagg has no text overload: the uncast call is 42883");

        sql.Should().Contain("json_agg_strict(nullableint)");
        sql.Should().Contain("jsonb_agg_strict(nullableint)");
        sql.Should().Contain("json_object_agg_unique(somestring, nullableint)");
        sql.Should().Contain("json_object_agg_unique_strict(somestring, nullableint)");
    }

    /// <summary>
    /// The #281 (#347 D4) group-3 SQL/JSON aggregates render the forms the builder can express
    /// faithfully. PostgreSQL 17 admits exactly one <c>key VALUE value</c> pair per
    /// <c>json_objectagg</c> call (the two-pair comma form is <c>42601</c>, measured), so the pair is
    /// emitted with the <c>VALUE</c> keyword and no cast (the server coerces the key to text); the
    /// <c>RETURNING jsonb</c> variants ride their own members, and the <c>WITH UNIQUE KEYS</c> clause is
    /// its own member too, because an aggregate's internal argument list has no clause slot in the
    /// builder. Neither <c>ORDER BY</c> nor the <c>ABSENT|NULL ON NULL</c> clause can be expressed, so
    /// nothing of the sort may appear in the rendered SQL.
    /// </summary>
    [Fact]
    [Trait("Issue", "281")]
    public void SqlJsonAggregates_ShouldEmitTheExpressibleForms()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.json_arrayagg(x.Int),
            B = SqlFunctions.Postgres.jsonb_arrayagg(x.Int),
            C = SqlFunctions.Postgres.json_objectagg(x.String, x.Int),
            D = SqlFunctions.Postgres.json_objectagg_unique(x.String, x.Int),
            E = SqlFunctions.Postgres.jsonb_objectagg(x.String, x.Int)
        }));

        sql.Should().Contain("json_arrayagg(nullableint)");
        sql.Should().Contain("json_arrayagg(nullableint returning jsonb)");
        sql.Should().Contain("json_objectagg(somestring value nullableint)");
        sql.Should().Contain("json_objectagg(somestring value nullableint with unique keys)");
        sql.Should().Contain("json_objectagg(somestring value nullableint returning jsonb)");

        sql.Should().NotContain("order by", "an aggregate's ORDER BY has no clause slot in the builder");
        sql.Should().NotContain("on null", "the ABSENT/NULL ON NULL clause has no clause slot in the builder");
        sql.Should().NotContain("json_objectagg(somestring, nullableint)",
            "PostgreSQL 17 takes one key VALUE value pair; the comma form is 42601");
    }

    /// <summary>
    /// The <c>grouping</c> grouping function renders over the rollup grouping list. The query builder
    /// can emit the ANSI super-aggregate grouping (<c>GroupByRollup</c> → <c>group by rollup (...)</c>,
    /// <c>PostgresDialect.SupportsRollup</c> is <c>true</c>), so the function is delivered rather than
    /// refused; its one argument is the grouping expression itself.
    /// </summary>
    [Fact]
    [Trait("Issue", "281")]
    public void GroupingOverRollup_ShouldRenderInsideTheSuperAggregateQuery()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .GroupByRollup(x => new { x.Int })
            .Select(x => new { x.Int, G = SqlFunctions.Postgres.grouping(x.Int) }));

        sql.Should().Contain("group by rollup (nullableint)");
        sql.Should().Contain("grouping(nullableint)");
    }

    [Fact]
    public void OrderedSetAggregates_ShouldEmitWithinGroup()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.percentile_cont(0.5, () => (double)x.Id),
            B = SqlFunctions.Postgres.percentile_disc(0.5, () => x.Id),
            C = SqlFunctions.Postgres.mode(() => x.String)
        }));

        sql.Should().Contain("percentile_cont(0.5) within group (order by cast(id as double precision))");
        sql.Should().Contain("percentile_disc(0.5) within group (order by id)");
        sql.Should().Contain("mode() within group (order by somestring)");
    }

    [Fact]
    public void ExtendedMathFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.asin(x.Int),
            B = SqlFunctions.Postgres.atan2(x.Int, x.Int),
            C = SqlFunctions.Postgres.cbrt(x.Int),
            D = SqlFunctions.Postgres.sinh(x.Int),
            E = SqlFunctions.Postgres.degrees(x.Int),
            F = SqlFunctions.Postgres.pi(),
            G = SqlFunctions.Postgres.random(),
            I = SqlFunctions.Postgres.gcd(x.Id, 2L),
            J = SqlFunctions.Postgres.lcm(x.Id, 2L),
            K = SqlFunctions.Postgres.factorial(x.Id),
            L = SqlFunctions.Postgres.width_bucket(x.Int, 0.0, 10.0, 5)
        }));

        sql.Should().Contain("asin(");
        sql.Should().Contain("atan2(");
        sql.Should().Contain("cbrt(");
        sql.Should().Contain("sinh(");
        sql.Should().Contain("degrees(");
        sql.Should().Contain("pi()");
        sql.Should().Contain("random()");
        sql.Should().Contain("gcd(id, 2)");
        sql.Should().Contain("lcm(id, 2)");
        sql.Should().Contain("factorial(id)");
        sql.Should().Contain("width_bucket(");
    }

    [Fact]
    public void SetSeed_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { S = SqlFunctions.Postgres.setseed(0.5) }))
            .Should().Contain("setseed(0.5)");
    }

    [Fact]
    public void CryptoHash_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.digest("abc", "sha256"),
            B = SqlFunctions.Postgres.digest(SqlFunctions.Parameter<byte[]>(0), "sha1"),
            C = SqlFunctions.Postgres.sha256(SqlFunctions.Parameter<byte[]>(1))
        }));

        sql.Should().Contain("digest(E'abc', E'sha256')");
        sql.Should().Contain("digest(@norm_p0, E'sha1')");
        sql.Should().Contain("sha256(@norm_p1)");
    }

    [Fact]
    public void ExtendedLogFunction_ShouldEmitTwoArgumentLog()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // PostgreSQL only has log(numeric, numeric); both operands are cast to select it.
        SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.log(2.0, x.Int) }))
            .Should().Contain("log((2)::numeric, (cast(nullableint as double precision))::numeric)");
    }

    [Fact]
    public void ExtendedLogFunction_ShouldCastLiteralOperandShapesToNumeric()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Ints = SqlFunctions.Postgres.log(2, 8),
            Longs = SqlFunctions.Postgres.log(2L, 8L),
            Doubles = SqlFunctions.Postgres.log(2.0, 8.0),
            Converted = SqlFunctions.Postgres.log((double?)2m, (double?)8m)
        }));

        // Integral operands are widened to double precision by the facade, then cast to numeric.
        sql.Should().Contain(
            "log((cast(2 as double precision))::numeric, (cast(8 as double precision))::numeric) as \"Ints\"");
        sql.Should().Contain(
            "log((cast(2 as double precision))::numeric, (cast(8 as double precision))::numeric) as \"Longs\"");
        // double and explicitly converted decimal operands are already double precision.
        sql.Should().Contain("log((2)::numeric, (8)::numeric) as \"Doubles\"");
        sql.Should().Contain("log((2)::numeric, (8)::numeric) as \"Converted\"");
    }

    [Fact]
    public void ExtendedLogFunction_ShouldCastParameterOperandsToNumeric()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Doubles = SqlFunctions.Postgres.log(
                SqlFunctions.Parameter<double?>(0), SqlFunctions.Parameter<double?>(1)),
            Ints = SqlFunctions.Postgres.log(
                SqlFunctions.Parameter<int>(0), SqlFunctions.Parameter<int>(1)),
            Longs = SqlFunctions.Postgres.log(
                SqlFunctions.Parameter<long>(0), SqlFunctions.Parameter<long>(1))
        }));

        sql.Should().Contain("log((@norm_p0)::numeric, (@norm_p1)::numeric) as \"Doubles\"");
        // Integral parameters are widened to double precision before the numeric cast.
        sql.Should().Contain(
            "log((cast(@norm_p0 as double precision))::numeric, (cast(@norm_p1 as double precision))::numeric) as \"Ints\"");
        sql.Should().Contain(
            "log((cast(@norm_p0 as double precision))::numeric, (cast(@norm_p1 as double precision))::numeric) as \"Longs\"");
    }

    [Fact]
    public void ExtendedStringFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.split_part(x.String, ",", 1),
            B = SqlFunctions.Postgres.strpos(x.String, "a"),
            C = SqlFunctions.Postgres.left(x.String, 2),
            D = SqlFunctions.Postgres.right(x.String, 2),
            E = SqlFunctions.Postgres.lpad(x.String, 5, "0"),
            F = SqlFunctions.Postgres.rpad(x.String, 5, "0"),
            G = SqlFunctions.Postgres.repeat(x.String, 3),
            H = SqlFunctions.Postgres.reverse(x.String),
            I = SqlFunctions.Postgres.initcap(x.String),
            J = SqlFunctions.Postgres.translate(x.String, "a", "b"),
            K = SqlFunctions.Postgres.overlay(x.String, "XX", 2, 2),
            L = SqlFunctions.Postgres.concat_ws(",", x.String, x.Id),
            M = SqlFunctions.Postgres.format("%s", x.String),
            N = SqlFunctions.Postgres.md5(x.String)
        }));

        sql.Should().Contain("split_part(somestring, E',', 1)");
        sql.Should().Contain("strpos(somestring, E'a')");
        sql.Should().Contain("left(somestring, 2)");
        sql.Should().Contain("right(somestring, 2)");
        sql.Should().Contain("lpad(somestring, 5, E'0')");
        sql.Should().Contain("rpad(somestring, 5, E'0')");
        sql.Should().Contain("repeat(somestring, 3)");
        sql.Should().Contain("reverse(somestring)");
        sql.Should().Contain("initcap(somestring)");
        sql.Should().Contain("translate(somestring, E'a', E'b')");
        sql.Should().Contain("overlay(somestring, E'XX', 2, 2)");
        sql.Should().Contain("concat_ws(E',', somestring, id)");
        sql.Should().Contain("format(E'%s', somestring)");
        sql.Should().Contain("md5(somestring)");
    }

    [Fact]
    public void RegexFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.regexp_split_to_array(x.String, ",") != null)
            .Select(x => new
            {
                A = SqlFunctions.Postgres.regexp_replace(x.String, "a", "b"),
                B = SqlFunctions.Postgres.regexp_like(x.String, "^a"),
                D = SqlFunctions.Postgres.regexp_count(x.String, "a"),
                E = SqlFunctions.Postgres.regexp_instr(x.String, "a")
            }));

        sql.Should().Contain("regexp_replace(somestring, E'a', E'b')");
        sql.Should().Contain("regexp_like(somestring, E'^a')");
        sql.Should().Contain("regexp_split_to_array(somestring, E',')");
        sql.Should().Contain("regexp_count(somestring, E'a')");
        sql.Should().Contain("regexp_instr(somestring, E'a')");
    }

    [Fact]
    public void ExtendedDateFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.justify_days(SqlFunctions.Parameter<TimeSpan>(0)) != null)
            .Where(x => SqlFunctions.Postgres.current_time() != null)
            .Where(x => SqlFunctions.Postgres.localtime() != null)
            .Select(x => new
            {
                D = SqlFunctions.Postgres.to_char(x.Datetime, "YYYY"),
                E = SqlFunctions.Postgres.to_date("2020-01-01", "YYYY-MM-DD"),
                F = SqlFunctions.Postgres.to_number("1", "999"),
                G = SqlFunctions.Postgres.to_timestamp(0.0),
                H = SqlFunctions.Postgres.timezone("UTC", x.Datetime),
                J = SqlFunctions.Postgres.current_date(),
                M = SqlFunctions.Postgres.localtimestamp()
            }));

        sql.Should().Contain("justify_days(@norm_p0)");
        sql.Should().Contain("to_char(dt, E'YYYY')");
        sql.Should().Contain("to_date(E'2020-01-01', E'YYYY-MM-DD')");
        sql.Should().Contain("to_number(E'1', E'999')");
        sql.Should().Contain("to_timestamp(0)");
        sql.Should().Contain("timezone(E'UTC', dt)");
        sql.Should().Contain("current_date");
        sql.Should().Contain("current_time");
        sql.Should().Contain("localtime");
        sql.Should().Contain("localtimestamp");
    }

    [Fact]
    public void MakeIntervalAndJustify_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.make_interval(0, 1, 2, 3, 4, 5.0) != null)
            .Where(x => SqlFunctions.Postgres.justify_hours(SqlFunctions.Parameter<TimeSpan>(1)) != null)
            .Select(x => new { x.Id }));

        sql.Should().Contain("make_interval(0, 1, 0, 2, 3, 4, 5)");
        sql.Should().Contain("justify_hours(@norm_p1)");
    }

    [Fact]
    public void Sha224_384_512_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.sha224(SqlFunctions.Parameter<byte[]>(0)),
            B = SqlFunctions.Postgres.sha384(SqlFunctions.Parameter<byte[]>(1)),
            C = SqlFunctions.Postgres.sha512(SqlFunctions.Parameter<byte[]>(2))
        }));

        sql.Should().Contain("sha224(@norm_p0)");
        sql.Should().Contain("sha384(@norm_p1)");
        sql.Should().Contain("sha512(@norm_p2)");
    }

    [Fact]
    public void RegexpSubstr_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.regexp_substr(x.String, "\\d+"),
            B = SqlFunctions.Postgres.regexp_substr(x.String, "\\d+", "i")
        }));

        sql.Should().Contain("regexp_substr(somestring, E'\\\\d+')");
        sql.Should().Contain("regexp_substr(somestring, E'\\\\d+', E'i')");
    }

    [Fact]
    public void MakeTimeAndTimestamp_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            T = SqlFunctions.Postgres.make_time(12, 30, 15.0),
            S = SqlFunctions.Postgres.make_timestamp(2020, 1, 2, 3, 4, 5.0)
        }));

        sql.Should().Contain("make_time(12, 30, 15)");
        sql.Should().Contain("make_timestamp(2020, 1, 2, 3, 4, 5)");
    }

    [Fact]
    public void AgeAndDateBin_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.age(x.Datetime, x.Datetime),
            B = SqlFunctions.Postgres.date_bin("1 hour", x.Datetime, x.Datetime)
        }));

        sql.Should().Contain("age(dt, dt)");
        sql.Should().Contain("date_bin(cast(E'1 hour' as interval), dt, dt)");
    }

    [Fact]
    public void CurrentSettingAndSetConfig_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.current_setting("app.name"),
            B = SqlFunctions.Postgres.current_setting("app.name", true),
            C = SqlFunctions.Postgres.set_config("app.name", "1", false)
        }));

        sql.Should().Contain("current_setting(E'app.name')");
        sql.Should().Contain("current_setting(E'app.name', true)");
        sql.Should().Contain("set_config(E'app.name', E'1', false)");
    }

    [Fact]
    public void SequenceFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.nextval("my_seq"),
            B = SqlFunctions.Postgres.setval("my_seq", 5L),
            C = SqlFunctions.Postgres.currval("my_seq"),
            D = SqlFunctions.Postgres.lastval()
        }));

        sql.Should().Contain("nextval(cast(E'my_seq' as regclass))");
        sql.Should().Contain("setval(cast(E'my_seq' as regclass), 5)");
        sql.Should().Contain("currval(cast(E'my_seq' as regclass))");
        sql.Should().Contain("lastval()");
    }

    [Fact]
    public void SqlJsonArrayConstructors_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.json_array(1, true, "x"),
            B = SqlFunctions.Postgres.jsonb_array(1, 2)
        }));

        sql.Should().Contain("json_array(1, true, E'x')");
        sql.Should().Contain("json_array(1, 2 returning jsonb)");
    }

    [Fact]
    public void SqlJsonQueryFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.json_value(SqlFunctions.Parameter<JsonDocument>(0), "$.a"),
            B = SqlFunctions.Postgres.json_query(SqlFunctions.Parameter<JsonDocument>(1), "$.b"),
            C = SqlFunctions.Postgres.json_exists(SqlFunctions.Parameter<JsonDocument>(2), "$.c", true)
        }));

        sql.Should().Contain("json_value(@norm_p0, cast(E'$.a' as jsonpath))");
        sql.Should().Contain("json_query(@norm_p1, cast(E'$.b' as jsonpath))");
        sql.Should().Contain("json_exists(@norm_p2, cast(E'$.c' as jsonpath))");
    }

    [Fact]
    public void NumNullsFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.num_nulls(x.Int, x.String),
            B = SqlFunctions.Postgres.num_nonnulls(x.Int)
        }));

        sql.Should().Contain("num_nulls(nullableint, somestring)");
        sql.Should().Contain("num_nonnulls(nullableint)");
    }

    [Fact]
    public void ArrayFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.array_append(SqlFunctions.Parameter<long[]>(0), x.Id) != null)
            .Where(x => SqlFunctions.Postgres.array_prepend(x.Id, SqlFunctions.Parameter<long[]>(1)) != null)
            .Where(x => SqlFunctions.Postgres.array_cat(SqlFunctions.Parameter<long[]>(2), SqlFunctions.Parameter<long[]>(3)) != null)
            .Where(x => SqlFunctions.Postgres.array_remove(SqlFunctions.Parameter<long[]>(4), x.Id) != null)
            .Where(x => SqlFunctions.Postgres.array_replace(SqlFunctions.Parameter<long[]>(5), x.Id, x.Id) != null)
            .Where(x => SqlFunctions.Postgres.array_fill(x.Id, 2, 3) != null)
            .Where(x => SqlFunctions.Postgres.array_positions(SqlFunctions.Parameter<long[]>(7), x.Id) != null)
            .Where(x => SqlFunctions.Postgres.string_to_array(x.String, ",") != null)
            .Select(x => new
            {
                G = SqlFunctions.Postgres.array_dims(SqlFunctions.Parameter<long[]>(6))
            }));

        sql.Should().Contain("array_append(@norm_p0, id)");
        sql.Should().Contain("array_prepend(id, @norm_p1)");
        sql.Should().Contain("array_cat(@norm_p2, @norm_p3)");
        sql.Should().Contain("array_remove(@norm_p4, id)");
        sql.Should().Contain("array_replace(@norm_p5, id, id)");
        sql.Should().Contain("array_fill(id, @");
        sql.Should().Contain("array_dims(@norm_p6)");
        sql.Should().Contain("array_positions(@norm_p7, id)");
        sql.Should().Contain("string_to_array(somestring, E',')");
    }

    [Fact]
    public void ArrayShuffleSample_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.array_shuffle(SqlFunctions.Parameter<long[]>(0)) != null)
            .Where(x => SqlFunctions.Postgres.array_sample(SqlFunctions.Parameter<long[]>(1), 3) != null)
            .Select(x => new { x.Id }));

        sql.Should().Contain("array_shuffle(@norm_p0)");
        sql.Should().Contain("array_sample(@norm_p1, 3)");
    }

    [Fact]
    public void FullTextConstructors_ShouldEmitCastsAndTextResult()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A2T = SqlFunctions.Postgres.array_to_tsvector(SqlFunctions.Parameter<string?[]>(0)),
            Json2Ts = SqlFunctions.Postgres.json_to_tsvector("{\"a\":1}", "[\"numeric\"]"),
            Json2TsCfg = SqlFunctions.Postgres.json_to_tsvector("english", "{\"a\":1}", "[\"string\"]"),
            Jsonb2Ts = SqlFunctions.Postgres.jsonb_to_tsvector("{\"a\":1}", "[\"numeric\"]"),
            Jsonb2TsCfg = SqlFunctions.Postgres.jsonb_to_tsvector("english", "{\"a\":1}", "[\"string\"]"),
            CurrentCfg = SqlFunctions.Postgres.get_current_ts_config(),
            Nodes = SqlFunctions.Postgres.numnode(SqlFunctions.Parameter<string>(1)),
        }));

        sql.Should().Contain("cast(array_to_tsvector(@norm_p0) as text)");
        sql.Should().Contain("cast(json_to_tsvector(cast(E'{\"a\":1}' as json), cast(E'[\"numeric\"]' as jsonb)) as text)");
        sql.Should().Contain("cast(json_to_tsvector(cast(E'english' as regconfig), cast(E'{\"a\":1}' as json), cast(E'[\"string\"]' as jsonb)) as text)");
        sql.Should().Contain("cast(jsonb_to_tsvector(cast(E'{\"a\":1}' as jsonb), cast(E'[\"numeric\"]' as jsonb)) as text)");
        sql.Should().Contain("cast(jsonb_to_tsvector(cast(E'english' as regconfig), cast(E'{\"a\":1}' as jsonb), cast(E'[\"string\"]' as jsonb)) as text)");
        sql.Should().Contain("cast(get_current_ts_config() as text)");
        sql.Should().Contain("numnode(cast(@norm_p1 as tsquery))");
    }

    [Fact]
    public void FullTextQueryTreeAndVectorFamily_ShouldEmitCastsAndTextResult()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Tree = SqlFunctions.Postgres.querytree(SqlFunctions.Parameter<string>(0)),
            Weighted = SqlFunctions.Postgres.setweight(SqlFunctions.Parameter<string>(1), SqlFunctions.Parameter<string>(2)),
            WeightedLex = SqlFunctions.Postgres.setweight(SqlFunctions.Parameter<string>(3), SqlFunctions.Parameter<string>(4), SqlFunctions.Parameter<string?[]>(5)),
            Stripped = SqlFunctions.Postgres.strip(SqlFunctions.Parameter<string>(6)),
            Deleted = SqlFunctions.Postgres.ts_delete(SqlFunctions.Parameter<string>(7), SqlFunctions.Parameter<string>(8)),
            DeletedMany = SqlFunctions.Postgres.ts_delete(SqlFunctions.Parameter<string>(9), SqlFunctions.Parameter<string?[]>(10)),
            Filtered = SqlFunctions.Postgres.ts_filter(SqlFunctions.Parameter<string>(11), SqlFunctions.Parameter<string?[]>(12)),
        }));

        sql.Should().Contain("querytree(cast(@norm_p0 as tsquery))");
        sql.Should().Contain("cast(setweight(cast(@norm_p1 as tsvector), cast(@norm_p2 as \"char\")) as text)");
        sql.Should().Contain("cast(setweight(cast(@norm_p3 as tsvector), cast(@norm_p4 as \"char\"), cast(@norm_p5 as text[])) as text)");
        sql.Should().Contain("cast(strip(cast(@norm_p6 as tsvector)) as text)");
        sql.Should().Contain("cast(ts_delete(cast(@norm_p7 as tsvector), @norm_p8) as text)");
        sql.Should().Contain("cast(ts_delete(cast(@norm_p9 as tsvector), @norm_p10) as text)");
        sql.Should().Contain("cast(ts_filter(cast(@norm_p11 as tsvector), cast(@norm_p12 as \"char\"[])) as text)");
    }

    [Fact]
    public void FullTextRewritePhraseAndArrayFamily_ShouldEmitCasts()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Rewritten = SqlFunctions.Postgres.ts_rewrite(SqlFunctions.Parameter<string>(0), SqlFunctions.Parameter<string>(1)),
            RewrittenPair = SqlFunctions.Postgres.ts_rewrite(
                SqlFunctions.Parameter<string>(2), SqlFunctions.Parameter<string>(3), SqlFunctions.Parameter<string>(4)),
            Phrase = SqlFunctions.Postgres.tsquery_phrase(SqlFunctions.Parameter<string>(5), SqlFunctions.Parameter<string>(6)),
            PhraseDistance = SqlFunctions.Postgres.tsquery_phrase(
                SqlFunctions.Parameter<string>(7), SqlFunctions.Parameter<string>(8), SqlFunctions.Parameter<int>(9)),
            Lexemes = SqlFunctions.Postgres.tsvector_to_array(SqlFunctions.Parameter<string>(10)),
            Stemmed = SqlFunctions.Postgres.ts_lexize(SqlFunctions.Parameter<string>(11), SqlFunctions.Parameter<string>(12)),
        }));

        sql.Should().Contain("cast(ts_rewrite(cast(@norm_p0 as tsquery), @norm_p1) as text)");
        sql.Should().Contain("cast(ts_rewrite(cast(@norm_p2 as tsquery), cast(@norm_p3 as tsquery), cast(@norm_p4 as tsquery)) as text)");
        sql.Should().Contain("cast(tsquery_phrase(cast(@norm_p5 as tsquery), cast(@norm_p6 as tsquery)) as text)");
        sql.Should().Contain("cast(tsquery_phrase(cast(@norm_p7 as tsquery), cast(@norm_p8 as tsquery), @norm_p9) as text)");
        sql.Should().Contain("tsvector_to_array(cast(@norm_p10 as tsvector))");
        sql.Should().Contain("ts_lexize(cast(@norm_p11 as regdictionary), @norm_p12)");
    }

    [Fact]
    public void TrimArray_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            T = SqlFunctions.Postgres.trim_array(SqlFunctions.Parameter<long[]>(0), 2)
        }));

        sql.Should().Contain("trim_array(@norm_p0, 2)");
    }

    [Fact]
    public void StringJoinAndSplit_ShouldUseArrayToStringAndStringToArray()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = string.Join(",", x.String!.Split(',')) }))
            .Should().Contain("array_to_string(string_to_array(somestring, E','), E',')");

        // A Split result is an array operand for the other array functions too.
        SqlOf(ctx, e.Select(x => new { V = SqlFunctions.Postgres.array_position(x.String!.Split(','), "a") }))
            .Should().Contain("array_position(string_to_array(somestring, E','), E'a')");
    }

    [Fact]
    public void ArrayOperators_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.array_contained_by(SqlFunctions.Parameter<long[]>(0), SqlFunctions.Parameter<long[]>(1)))
            .Where(x => SqlFunctions.Postgres.array_concat(SqlFunctions.Parameter<long[]>(2), SqlFunctions.Parameter<long[]>(3)) != null)
            .Select(x => new { x.Id }));

        sql.Should().Contain("(@norm_p0 <@ @norm_p1)");
        sql.Should().Contain("(@norm_p2 || @norm_p3)");
    }

    [Fact]
    public void JsonFunctions_ShouldEmit()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.jsonb_set(SqlFunctions.Parameter<JsonDocument>(0), new[] { "a" }, 1),
            B = SqlFunctions.Postgres.jsonb_insert(SqlFunctions.Parameter<JsonDocument>(1), new[] { "a" }, 1, true),
            C = SqlFunctions.Postgres.jsonb_strip_nulls(SqlFunctions.Parameter<JsonDocument>(2)),
            D = SqlFunctions.Postgres.jsonb_pretty(SqlFunctions.Parameter<JsonDocument>(3)),
            E = SqlFunctions.Postgres.jsonb_delete(SqlFunctions.Parameter<JsonDocument>(4), "a"),
            F = SqlFunctions.Postgres.jsonb_delete(SqlFunctions.Parameter<JsonDocument>(5), 0),
            G = SqlFunctions.Postgres.row_to_json(SqlFunctions.Parameter<object>(6)),
            H = SqlFunctions.Postgres.array_to_json(SqlFunctions.Parameter<long[]>(7)),
            I = SqlFunctions.Postgres.json_concat(SqlFunctions.Parameter<JsonDocument>(8), SqlFunctions.Parameter<JsonDocument>(9))
        }));

        sql.Should().Contain("jsonb_set(@norm_p0, @");
        sql.Should().Contain("jsonb_insert(@norm_p1, @");
        sql.Should().Contain("jsonb_strip_nulls(@norm_p2)");
        sql.Should().Contain("jsonb_pretty(@norm_p3)");
        sql.Should().Contain("(@norm_p4 - E'a')");
        sql.Should().Contain("(@norm_p5 - 0)");
        sql.Should().Contain("row_to_json(@norm_p6)");
        sql.Should().Contain("array_to_json(@norm_p7)");
        sql.Should().Contain("(@norm_p8 || @norm_p9)");
    }

    [Fact]
    public void JsonPathFunctions_ShouldCastPathToJsonpath()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            A = SqlFunctions.Postgres.jsonb_path_exists(SqlFunctions.Parameter<JsonDocument>(0), "$.a"),
            B = SqlFunctions.Postgres.jsonb_path_match(SqlFunctions.Parameter<JsonDocument>(1), "$.a == 1"),
            C = SqlFunctions.Postgres.jsonb_path_query_first(SqlFunctions.Parameter<JsonDocument>(2), "$.a"),
            D = SqlFunctions.Postgres.jsonb_path_query_array(SqlFunctions.Parameter<JsonDocument>(3), "$.a")
        }));

        sql.Should().Contain("jsonb_path_exists(@norm_p0, cast(E'$.a' as jsonpath))");
        sql.Should().Contain("jsonb_path_match(@norm_p1, cast(E'$.a == 1' as jsonpath))");
        sql.Should().Contain("jsonb_path_query_first(@norm_p2, cast(E'$.a' as jsonpath))");
        sql.Should().Contain("jsonb_path_query_array(@norm_p3, cast(E'$.a' as jsonpath))");
    }

    [Fact]
    public void FullTextPredicates_ShouldUseTsvectorMatch()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Where(x => SqlFunctions.Sql.contains(x.String, "foo")).Select(x => new { x.Id }))
            .Should().Contain("where to_tsvector(somestring) @@ plainto_tsquery(E'foo')");

        SqlOf(ctx, e.Where(x => SqlFunctions.Sql.freetext(x.String, "foo")).Select(x => new { x.Id }))
            .Should().Contain("where to_tsvector(somestring) @@ websearch_to_tsquery(E'foo')");
    }

    [Fact]
    public void IndexOfLastIndexOf_ShouldUseStrpos()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.IndexOf("b") }))
            .Should().Contain("case when (strpos(somestring, E'b')) = 0 then -1 else (strpos(somestring, E'b')) - 1 end");
        SqlOf(ctx, e.Select(x => new { V = x.String!.IndexOf("b", 1) }))
            .Should().Contain("strpos(substring(somestring, 1 + 1, length(somestring) - (1)), E'b')");
        SqlOf(ctx, e.Select(x => new { V = x.String!.LastIndexOf("b") }))
            .Should().Contain("case when (strpos(reverse(somestring), reverse(E'b'))) = 0 then -1 else length(somestring) - (strpos(reverse(somestring), reverse(E'b'))) - (length(E'b')) + 1 end");
    }

    [Fact]
    public void PadLeftRight_ShouldUseRepeat()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.PadLeft(5, '0') }))
            .Should().Contain("case when length(somestring) >= (5) then somestring else repeat(E'0', (5) - length(somestring))||somestring end");
        SqlOf(ctx, e.Select(x => new { V = x.String!.PadRight(5) }))
            .Should().Contain("case when length(somestring) >= (5) then somestring else somestring||repeat(E' ', (5) - length(somestring)) end");
    }

    [Fact]
    public void RemoveInsertAndNewString_ShouldUseOverlayAndRepeat()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.Select(x => new { V = x.String!.Remove(2) }))
            .Should().Contain("substring(somestring, 0 + 1, 2)");
        SqlOf(ctx, e.Select(x => new { V = x.String!.Remove(2, 1) }))
            .Should().Contain("overlay(somestring placing '' from 2 + 1 for 1)");
        SqlOf(ctx, e.Select(x => new { V = x.String!.Insert(2, "x") }))
            .Should().Contain("overlay(somestring placing E'x' from 2 + 1 for 0)");
        SqlOf(ctx, e.Select(x => new { V = new string('*', 4) }))
            .Should().Contain("repeat(E'*', 4)");
    }

    [Fact]
    public void CorrelatedScalarInSelect_ShouldReferenceOuterAlias()
    {
        using var ctx = PostgresTestContext.Create();
        var outer = ctx.From<IComplexEntity>();
        var inner = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, outer.Select(it => new
        {
            it.Id,
            sid = inner.Where(s => s.Id == it.Id).Select(s => s.Id).First()
        }));

        sql.Should().Contain("= t1.id");
        sql.Should().Contain("from complex_entity as \"t1\"");
    }

    /// <summary>
    /// An aggregate terminal inside a correlated subquery is rewritten to the equivalent aggregate
    /// projection instead of being rejected.
    /// </summary>
    [Fact]
    public void CorrelatedAggregateTerminalInSelect_ShouldRenderAggregateSubquery()
    {
        using var ctx = PostgresTestContext.Create();
        var outer = ctx.From<IComplexEntity>();
        var inner = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, outer.Select(it => new
        {
            it.Id,
            c = inner.Where(s => s.Id == it.Id).Count()
        }));

        sql.Should().Contain("(select count(*)\n from simple_entity");
        sql.Should().Contain("= t1.id");
    }

    [Fact]
    public void CorrelatedStatisticalAggregateTerminalInSelect_ShouldRenderAggregateSubquery()
    {
        using var ctx = PostgresTestContext.Create();
        var outer = ctx.From<IComplexEntity>();
        var inner = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, outer.Select(it => new
        {
            it.Id,
            sd = inner.Where(s => s.Id == it.Id).Stdev(s => s.Id),
            vr = inner.Where(s => s.Id == it.Id).Var(s => s.Id)
        }));

        sql.Should().Contain("stddev(");
        sql.Should().Contain("variance(");
    }

    [Fact]
    public void ClickHouseArrayFunctions_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var arrayFunction = () => SqlOf(ctx, e.Select(x => new { N = SqlFunctions.ClickHouse.length(x.Tags) }));
        arrayFunction.Should().Throw<NotSupportedException>().WithMessage("*array functions*");

        var arrayJoin = () => SqlOf(ctx, e.Select(x => new { Tag = SqlFunctions.ClickHouse.array_join(x.Tags) }));
        arrayJoin.Should().Throw<NotSupportedException>().WithMessage("*arrayJoin*");
    }

    [Fact]
    public void ClickHouseArrayScalarFunctions_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var range = () => SqlOf(ctx, e.Select(x => new { N = SqlFunctions.ClickHouse.length(SqlFunctions.ClickHouse.range(1, 5)) }));
        range.Should().Throw<NotSupportedException>().WithMessage("*array functions*");

        var slice = () => SqlOf(ctx, e.Select(x => new { S = SqlFunctions.ClickHouse.array_string_concat(SqlFunctions.ClickHouse.array_slice(x.Tags, 1), ",") }));
        slice.Should().Throw<NotSupportedException>().WithMessage("*array functions*");

        var push = () => SqlOf(ctx, e.Select(x => new { S = SqlFunctions.ClickHouse.array_string_concat(SqlFunctions.ClickHouse.array_push_back(x.Tags, "z"), ",") }));
        push.Should().Throw<NotSupportedException>().WithMessage("*array functions*");
    }

    [Fact]
    public void ClickHouseSequenceAggregates_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var funnel = () => SqlOf(ctx, e.Select(x => new { F = SqlFunctions.ClickHouse.window_funnel(10, x.Id, x.Id >= 1, x.Id >= 5) }));
        funnel.Should().Throw<NotSupportedException>().WithMessage("*windowFunnel*");

        var match = () => SqlOf(ctx, e.Select(x => new { M = SqlFunctions.ClickHouse.sequence_match("(?1)(?2)", x.Id, x.Id >= 1, x.Id >= 5) }));
        match.Should().Throw<NotSupportedException>().WithMessage("*windowFunnel*");

        var retention = () => SqlOf(ctx, e.Select(x => new { M = SqlFunctions.ClickHouse.retention(x.Id >= 1, x.Id >= 5) }));
        retention.Should().Throw<NotSupportedException>().WithMessage("*windowFunnel*");
    }

    [Fact]
    public void ClickHouseMultiIf_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new
        {
            B = SqlFunctions.ClickHouse.multi_if(
                SqlFunctions.ClickHouse.when(x.Id == 1, "one"),
                SqlFunctions.ClickHouse.otherwise("many"))
        }));

        act.Should().Throw<NotSupportedException>().WithMessage("*multiIf*");
    }

    [Fact]
    public void ClickHouseInFrameWindowFunctions_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var lag = () => SqlOf(ctx, e.Select(x => new
        {
            P = SqlFunctions.ClickHouse.lag_in_frame(x.Id, 1).Over(SqlFunctions.Sql.asc(() => x.Id))
        }));
        lag.Should().Throw<NotSupportedException>().WithMessage("*lagInFrame*");

        var lead = () => SqlOf(ctx, e.Select(x => new
        {
            N = SqlFunctions.ClickHouse.lead_in_frame(x.Id, 1).Over(SqlFunctions.Sql.asc(() => x.Id))
        }));
        lead.Should().Throw<NotSupportedException>().WithMessage("*leadInFrame*");
    }

    [Fact]
    public void ArrayJoinClause_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var act = () => SqlOf(ctx, e.ArrayJoin(x => x.Tags).Select(x => new { x.Id }));

        act.Should().Throw<NotSupportedException>().WithMessage("*ARRAY JOIN*");
    }

    [Fact]
    public void ArrayJoinElement_UnsupportedByProvider_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IArrayEntity>();

        var act = () => SqlOf(ctx, e.ArrayJoinElement(x => x.Tags).Select(p => new { p.Item1.Id, Tag = p.Element }));

        act.Should().Throw<NotSupportedException>().WithMessage("*ARRAY JOIN*");
    }

    [Fact]
    public void DistinctOn_ShouldEmitDistinctOnPrefix()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.DistinctOn(x => x.Id).Select(x => new { x.Id }))
            .Should().Be("select distinct on (id) id\n from simple_entity");
    }

    [Fact]
    public void DistinctOn_WithMultipleKeys_ShouldEmitAllColumns()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.DistinctOn(x => new { x.Int, x.String }).Select(x => new { x.Id }))
            .Should().StartWith("select distinct on (nullableint, somestring) id\n from complex_entity");
    }

    [Fact]
    public void DistinctOn_WithOrderBy_ShouldKeepBoth()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.DistinctOn(x => x.Id).OrderBy(x => x.Id).Select(x => new { x.Id }));

        sql.Should().StartWith("select distinct on (id) id\n from simple_entity");
        sql.Should().Contain("order by");
    }

    [Fact]
    public void DistinctOn_CombinedWithDistinct_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => e.Distinct().DistinctOn(x => x.Id);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void TableSample_ShouldEmitSystemSample()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>(o => o.TableSample(10));

        SqlOf(ctx, e.Select(x => x.Id))
            .Should().Be("select id\n from simple_entity tablesample system (10)");
    }

    [Fact]
    public void TableSample_WithSeed_ShouldEmitRepeatable()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>(o => o.TableSample(10, TableSampleMethod.System, 42));

        SqlOf(ctx, e.Select(x => x.Id))
            .Should().EndWith("tablesample system (10) repeatable (42)");
    }

    [Fact]
    public void TableSample_Bernoulli_ShouldEmitBernoulliMethod()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>(o => o.TableSample(5, TableSampleMethod.Bernoulli));

        SqlOf(ctx, e.Select(x => x.Id))
            .Should().EndWith("tablesample bernoulli (5)");
    }

    [Fact]
    public void TableSample_WithInvalidPercent_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var act = () => ctx.From<ISimpleEntity>(o => o.TableSample(0));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void WithTies_ShouldUseFetchFirstWithTies()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Limit(5).WithTies().OrderBy(x => x.Id).Select(x => x.Id))
            .Should().EndWith("fetch first 5 rows with ties");
    }

    [Fact]
    public void WithTies_WithOffset_ShouldEmitOffsetBeforeFetch()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Page(5, 3).WithTies().OrderBy(x => x.Id).Select(x => x.Id))
            .Should().EndWith("offset 3 fetch first 5 rows with ties");
    }

    [Fact]
    public void WithTies_WithoutLimit_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e.WithTies().Select(x => x.Id));

        act.Should().Throw<BuildSqlCommandException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithTies_WithDistinct_InBothCallOrders_ShouldRejectCombination(bool withTiesFirst)
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var query = withTiesFirst
            ? e.Limit(2).WithTies().Distinct().OrderBy(x => x.Id).Select(x => x.Id)
            : e.Limit(2).Distinct().WithTies().OrderBy(x => x.Id).Select(x => x.Id);

        var act = () => SqlOf(ctx, query);

        act.Should().Throw<BuildSqlCommandException>()
            .WithMessage("WITH TIES cannot be combined with DISTINCT or DISTINCT ON.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithTies_WithDistinctOn_InBothCallOrders_ShouldRejectCombination(bool withTiesFirst)
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var query = withTiesFirst
            ? e.Limit(2).WithTies().DistinctOn(x => x.Id).OrderBy(x => x.Id).Select(x => new { x.Id })
            : e.Limit(2).DistinctOn(x => x.Id).WithTies().OrderBy(x => x.Id).Select(x => new { x.Id });

        var act = () => SqlOf(ctx, query);

        act.Should().Throw<BuildSqlCommandException>()
            .WithMessage("WITH TIES cannot be combined with DISTINCT or DISTINCT ON.");
    }

    [Fact]
    public void ForUpdate_ShouldEmitForUpdate()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.ForUpdate().Select(x => x.Id)).Should().EndWith("for update");
    }

    [Fact]
    public void ForShare_ShouldEmitForShare()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.ForShare().Select(x => x.Id)).Should().EndWith("for share");
    }

    [Fact]
    public void ForUpdate_NoWait_ShouldEmitNowait()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.ForUpdate(LockWaitMode.NoWait).Select(x => x.Id)).Should().EndWith("for update nowait");
    }

    [Fact]
    public void ForShare_SkipLocked_ShouldEmitSkipLocked()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.ForShare(LockWaitMode.SkipLocked).Select(x => x.Id)).Should().EndWith("for share skip locked");
    }

    [Fact]
    public void KeywordCase_Upper_ShouldUppercaseDialectClauses()
    {
        using var ctx = PostgresTestContext.CreateUppercase();
        var e = ctx.From<IComplexEntity>();

        SqlOf(ctx, e.DistinctOn(x => x.Int).Select(x => new { x.Int }))
            .Should().Contain("SELECT DISTINCT ON (nullableint)");

        SqlOf(ctx, ctx.From<IComplexEntity>(o => o.TableSample(10, TableSampleMethod.System, 3)).Select(x => x.Int))
            .Should().Contain(" TABLESAMPLE system (10) REPEATABLE (3)");

        SqlOf(ctx, e.ForUpdate().Select(x => x.Int)).Should().EndWith("FOR UPDATE");
        SqlOf(ctx, e.ForShare().Select(x => x.Int)).Should().EndWith("FOR SHARE");
        SqlOf(ctx, e.ForUpdate(LockWaitMode.SkipLocked).Select(x => x.Int)).Should().EndWith("FOR UPDATE SKIP LOCKED");
    }

    [Fact]
    public void ForUpdate_WithPaging_ShouldFollowPaging()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        SqlOf(ctx, e.Limit(5).ForUpdate().Select(x => x.Id))
            .Should().EndWith("limit 5\n for update");
    }

    // scenario label: source/primary, alias/default (V-01/V-07): a source lock forces an alias and
    // renders a targeted FOR UPDATE OF <alias> (not a whole-query clause).
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_Primary_ShouldEmitForUpdateOfAlias()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForUpdate()).Select(x => x.Id));

        sql.Should().EndWith("for update of \"t1\"");
    }

    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_Primary_ShareNoWait_ShouldEmitForShareOfAliasNowait()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForShare(LockWaitMode.NoWait)).Select(x => x.Id));

        sql.Should().EndWith("for share of \"t1\" nowait");
    }

    // scenario label: source/join, alias/explicit (V-03/V-08): the lock targets the join's own alias and
    // must not leak to the primary source.
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_OnJoin_ShouldTargetJoinAliasOnly()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id, j => j.ForUpdate())
            .Select(p => new { p.Item1.Id }));

        sql.Should().EndWith("for update of \"t2\"");
        sql.Should().NotContain("for update of \"t1\"");
    }

    // scenario label: reject/whole+source (V-19): the two scopes are mutually exclusive and fail fast.
    [Fact]
    [Trait("PDCA", "T216")]
    public void WholeAndSourceLock_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForUpdate()).ForUpdate().Select(x => x.Id));

        act.Should().Throw<InvalidOperationException>();
    }

    // scenario label: reject/subquery-query (V-05): a source lock is physical-table only.
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_OnDerivedQuery_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var inner = ctx.From<ISimpleEntity>().Select(x => new { x.Id });

        var act = () => SqlOf(ctx, ctx.From(inner, o => o.ForUpdate()).Select(t => new { t.Id }));

        act.Should().Throw<NotSupportedException>();
    }

    // scenario label: source/primary, alias quoting on a physical From(string) (V-02).
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_OnPhysicalFromString_ShouldEmitOfAlias()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From("simple_entity", o => o.ForUpdate()).Select(t => new { Id = t.GetInt32("id") }));

        sql.Should().EndWith("for update of \"t1\"");
    }

    // scenario labels: source/multiple, renderer mode-wait-target (V-20/V-09/V-03): each locked source
    // keeps its own mode/wait and no target is lost or duplicated.
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_MultipleSources_DifferentModes_ShouldEmitEachTarget()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForUpdate(LockWaitMode.SkipLocked))
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id, j => j.ForShare())
            .Select(p => new { p.Item1.Id }));

        sql.Should().Contain("for update of \"t1\" skip locked");
        sql.Should().Contain("for share of \"t2\"");
    }

    // scenario label: reject/extreme (V-23): a source-only lock must not bypass the extreme-row guard.
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_WithExtremeRow_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForUpdate())
            .SelectWhereMaxOld(x => x.Id).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>();
    }

    // scenario label: renderer/empty-target (V-17): a whitespace target is an argument error.
    [Fact]
    [Trait("PDCA", "T216")]
    public void LockRenderer_EmptyTarget_ShouldThrowArgumentException()
    {
        var renderer = PostgresTestContext.CreatePostgres().Dialect.Lock!;

        var act = () => renderer.Render(LockMode.Update, LockWaitMode.Wait, KeywordCase.Lower, " ");

        act.Should().Throw<ArgumentException>();
    }

    // D216-ALIAS-CASE regression: under KeywordCase.Upper the keyword prefix/suffix are case-folded but
    // the resolved, quoted alias must stay verbatim, otherwise `OF "T1"` targets a non-existent alias.
    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_Upper_DefaultAlias_ShouldPreserveAliasCase()
    {
        using var ctx = PostgresTestContext.CreateUppercase();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForUpdate()).Select(x => x.Id));

        sql.Should().Contain("FOR UPDATE OF \"t1\"");
        sql.Should().NotContain("\"T1\"");
    }

    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_Upper_ShareNoWait_ShouldPreserveAliasCase()
    {
        using var ctx = PostgresTestContext.CreateUppercase();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>(o => o.ForShare(LockWaitMode.NoWait)).Select(x => x.Id));

        sql.Should().Contain("FOR SHARE OF \"t1\" NOWAIT");
        sql.Should().NotContain("\"T1\"");
    }

    [Fact]
    [Trait("PDCA", "T216")]
    public void SourceLock_Upper_OnJoin_ShouldTargetOnlyTheJoinAliasCase()
    {
        using var ctx = PostgresTestContext.CreateUppercase();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id, j => j.ForUpdate())
            .Select(p => new { p.Item1.Id }));

        sql.Should().Contain("FOR UPDATE OF \"t2\"");
        sql.Should().NotContain("\"T2\"");
        sql.Should().NotContain("OF \"t1\"");
    }

    [Fact]
    public void TextSearchRank_ShouldRenderTsRankOverTsvectorQuery()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Rank = SqlFunctions.Postgres.ts_rank(
                SqlFunctions.Postgres.to_tsvector(x.String!),
                SqlFunctions.Postgres.to_tsquery("cat"))
        }));

        sql.Should().Contain("ts_rank(to_tsvector(somestring), to_tsquery(E'cat'))");
    }

    [Fact]
    public void TextSearchRankCd_ShouldRenderTsRankCd()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Rank = SqlFunctions.Postgres.ts_rank_cd(
                SqlFunctions.Postgres.to_tsvector(x.String!),
                SqlFunctions.Postgres.to_tsquery("cat"))
        }));

        sql.Should().Contain("ts_rank_cd(to_tsvector(somestring), to_tsquery(E'cat'))");
    }

    [Fact]
    public void TextSearchMatch_ShouldRenderAtAtOperator()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e
            .Where(x => SqlFunctions.Postgres.ts_match(
                SqlFunctions.Postgres.to_tsvector(x.String!),
                SqlFunctions.Postgres.websearch_to_tsquery("cat & dog")))
            .Select(x => new { x.Id }));

        sql.Should().Contain("(to_tsvector(somestring) @@ websearch_to_tsquery(E'cat & dog'))");
    }

    [Fact]
    public void TextSearchQueryVariants_ShouldUseTheirNativeNames()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            P = SqlFunctions.Postgres.plainto_tsquery("a b"),
            H = SqlFunctions.Postgres.phraseto_tsquery("a b"),
            T = SqlFunctions.Postgres.to_tsquery("a & b")
        }));

        sql.Should().Contain("plainto_tsquery(E'a b')");
        sql.Should().Contain("phraseto_tsquery(E'a b')");
        sql.Should().Contain("to_tsquery(E'a & b')");
    }

    [Fact]
    public void TextSearchHeadline_ShouldRenderTsHeadline()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Select(x => new
        {
            Head = SqlFunctions.Postgres.ts_headline(x.String!, SqlFunctions.Postgres.to_tsquery("cat"))
        }));

        sql.Should().Contain("ts_headline(somestring, to_tsquery(E'cat'))");
    }

    [Fact]
    public void XmlMethods_ShouldThrowBecauseOnlySqlServerHasThem()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Select(x => new { V = SqlFunctions.SqlServer.xml_query(x.String, "/root") }));

        act.Should().Throw<NotSupportedException>().WithMessage("*XML data-type methods*");
    }

    [Fact]
    public void XmlNodes_ShouldThrowBecauseOnlySqlServerHasThem()
    {
        using var ctx = PostgresTestContext.Create();

        var act = () => SqlOf(ctx, ctx.From<IComplexEntity>()
            .CrossApply(x => SqlFunctions.SqlServer.xml_nodes(x.String, "/root/item"))
            .Select(p => new { p.Item2.Value }));

        act.Should().Throw<NotSupportedException>().WithMessage("*xml.nodes*");
    }

    private static Expression<Func<IComplexEntity, string>> SwitchOfId(string @default, params (long Test, string Result)[] cases)
    {
        var p = Expression.Parameter(typeof(IComplexEntity), "x");
        var switchCases = cases
            .Select(c => Expression.SwitchCase(Expression.Constant(c.Result), Expression.Constant(c.Test)))
            .ToArray();
        var body = Expression.Switch(Expression.Property(p, nameof(IComplexEntity.Id)), Expression.Constant(@default), switchCases);

        return Expression.Lambda<Func<IComplexEntity, string>>(body, p);
    }

    [Fact]
    public void DerivedSourceThenJoin_ShouldRenderDerivedTable()
    {
        using var ctx = PostgresTestContext.Create();
        var derived = ctx.From<IComplexEntity>()
            .Where(c => c.Id > 0)
            .Select(c => new { c.Id, c.String });

        var sql = SqlOf(ctx, ctx.From(derived)
            .Join(ctx.From<ISimpleEntity>(), (d, s) => d.Id == s.Id)
            .Select(p => new { p.Item1.Id, SId = p.Item2.Id, p.Item1.String }));

        sql.Should().Be("select t1.id, t2.id as \"SId\", t1.\"String\"\n from (select id, somestring as \"String\"\n from complex_entity\n where (id > 0)) as \"t1\"\n join simple_entity as \"t2\" on t1.id = cast(t2.id as bigint)");
    }

    [Fact]
    public void DerivedSourceWithJoinThenJoin_ShouldResolveTheOuterAlias()
    {
        using var ctx = PostgresTestContext.Create();
        var derived = ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id)
            .Select(p => new { OrderId = p.Item1.Id, CustomerName = p.Item2.String });

        var sql = SqlOf(ctx, ctx.From(derived)
            .Join(ctx.From<IComplexEntity>(), (d, c2) => d.OrderId == c2.Id)
            .Select(p => new { p.Item1.OrderId, p.Item1.CustomerName, Third = p.Item2.Id }));

        sql.Should().Be("select t3.\"OrderId\", t3.\"CustomerName\", t4.id as \"Third\"\n from (select t1.id as \"OrderId\", t2.somestring as \"CustomerName\"\n from simple_entity as \"t1\"\n join complex_entity as \"t2\" on cast(t1.id as bigint) = t2.id) as \"t3\"\n join complex_entity as \"t4\" on cast(t3.\"OrderId\" as bigint) = t4.id");
    }

    [Fact]
    public void DerivedSource_JoinOnFilteredPrimary_ShouldReferenceExposedColumnName()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<IComplexEntity>()
            .Where(c => c.Int > 0)
            .Join(ctx.From<ISimpleEntity>(), (c, s) => c.Int == (int?)s.Id)
            .Select(p => new { A = p.Item1.Id, B = p.Item2.Id }));

        sql.Should().Contain("nullableint as \"Int\"");
        sql.Should().Contain("on t1.\"Int\" = ");
        sql.Should().NotContain("t1.nullableint");
    }

    [Fact]
    public void DerivedSourceAndPhysicalSourceOfSameType_ShouldResolveTheirOwnColumns()
    {
        using var ctx = PostgresTestContext.Create();

        var derived = ctx.From<IComplexEntity>().Where(c => c.Id > 1).ToCommand();

        var sql = SqlOf(ctx, ctx.From(derived)
            .Join(ctx.From<IComplexEntity>(), (d, c) => d.Int == c.Int)
            .Select(p => new { A = p.Item1.Id, B = p.Item2.Id }));

        sql.Should().Contain("nullableint as \"Int\"");
        sql.Should().Contain("on t1.\"Int\" = t2.nullableint");
    }

    [Fact]
    public void ProjectedCommand_OrderByDescendingAndPage_ShouldResolveProjectionExpression()
    {
        using var ctx = PostgresTestContext.Create();

        var grouped = ctx.From<IComplexEntity>()
            .GroupBy(x => x.Int)
            .Select(x => new { x.Int, Cnt = SqlFunctions.Sql.count() });

        var sql = SqlOf(ctx, grouped.OrderByDescending(x => x.Cnt).Page(20, 1));

        sql.Should().Contain("group by nullableint");
        sql.Should().Contain("order by count(*) desc");
        sql.Should().Contain("limit 20 offset 1");
    }

    [Fact]
    public void ProjectedCommand_OrderByAndLimit_ShouldResolveSourceColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var projected = ctx.From<IComplexEntity>().Select(x => new { x.Id, Name = x.String });

        var sql = SqlOf(ctx, projected.OrderBy(x => x.Name).Limit(5).Offset(2));

        sql.Should().Contain("order by somestring");
        sql.Should().Contain("limit 5 offset 2");
    }

    [Fact]
    public void DerivedSourceWhereThenJoin_ShouldPushTheFilterOntoTheProjection()
    {
        using var ctx = PostgresTestContext.Create();
        var derived = ctx.From<IComplexEntity>()
            .Select(c => new { c.Id, c.String });

        var sql = SqlOf(ctx, ctx.From(derived)
            .Where(d => d.Id > 5)
            .Join(ctx.From<ISimpleEntity>(), (d, s) => d.Id == s.Id)
            .Select(p => new { p.Item1.Id, SId = p.Item2.Id }));

        sql.Should().Be("select t1.id, t2.id as \"SId\"\n from (select id, somestring as \"String\"\n from complex_entity) as \"t1\"\n join simple_entity as \"t2\" on t1.id = cast(t2.id as bigint)\n where (t1.id > 5)");
    }

    [Fact]
    public void AsThenJoin_ShouldRenderDerivedTable()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id)
            .As(p => new { OrderId = p.Item1.Id, CustomerName = p.Item2.String })
            .Join(ctx.From<IComplexEntity>(), (d, c2) => d.OrderId == c2.Id)
            .Select(p => new { p.Item1.OrderId, p.Item1.CustomerName, Third = p.Item2.Id }));

        sql.Should().Be("select t3.\"OrderId\", t3.\"CustomerName\", t4.id as \"Third\"\n from (select t1.id as \"OrderId\", t2.somestring as \"CustomerName\"\n from simple_entity as \"t1\"\n join complex_entity as \"t2\" on cast(t1.id as bigint) = t2.id) as \"t3\"\n join complex_entity as \"t4\" on cast(t3.\"OrderId\" as bigint) = t4.id");
    }

    [Fact]
    public void AsThenWhere_ShouldFilterDerivedTable()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id)
            .As(p => new { OrderId = p.Item1.Id, CustomerName = p.Item2.String })
            .Where(d => d.OrderId > 0)
            .Select(d => new { d.OrderId, d.CustomerName }));

        sql.Should().Contain("from (select t1.id as");
        sql.Should().Contain("where (t3");
        sql.Should().Contain("OrderId");
        sql.Should().Contain("CustomerName");
    }

    [Fact]
    public void AsThenJoin_SameTypedSources_ShouldUseDistinctAliases()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>()
            .Join(ctx.From<ISimpleEntity>(), (a, b) => a.Id == b.Id)
            .As(p => new { A = p.Item1.Id, B = p.Item2.Id })
            .Join(ctx.From<ISimpleEntity>(), (d, s3) => d.B == s3.Id)
            .Select(p => new { p.Item1.A, p.Item1.B, Third = p.Item2.Id }));

        sql.Should().Be("select t3.\"A\", t3.\"B\", t4.id as \"Third\"\n from (select t1.id as \"A\", t2.id as \"B\"\n from simple_entity as \"t1\"\n join simple_entity as \"t2\" on t1.id = t2.id) as \"t3\"\n join simple_entity as \"t4\" on t3.\"B\" = t4.id");
    }

    [Fact]
    public void DerivedSourceOverDerivedWithWindow_ShouldResolvePassThroughColumns()
    {
        using var ctx = PostgresTestContext.Create();

        // The middle derived query projects pass-through columns of another derived query plus a
        // window function. The outer query must resolve the pass-through columns against the source
        // the middle query was built from, not lose them to the source-scope boundary.
        var revenue = ctx.From<IComplexEntity>()
            .GroupBy(x => new { DepartureCity = x.String, Route = x.String + " -> " + x.String })
            .Select(x => new
            {
                DepartureCity = x.String,
                Route = x.String + " -> " + x.String,
                Revenue = SqlFunctions.Sql.sum(x.Id)
            });

        var ranked = ctx.From(revenue)
            .Select(r => new
            {
                r.DepartureCity,
                r.Route,
                r.Revenue,
                Place = SqlFunctions.Sql.rank().Over(
                    partitionBy: new Expression<Func<object?>>[] { () => r.DepartureCity },
                    orderBy: new[] { SqlFunctions.Sql.desc(() => r.Revenue) })
            });

        var sql = SqlOf(ctx, ctx.From(ranked)
            .Where(r => r.Place <= 3)
            .OrderBy(r => r.DepartureCity)
            .Select(r => new { r.DepartureCity, r.Place, r.Route, r.Revenue }));

        sql.Should().NotContain("select ,");
        sql.Should().Contain("select \"DepartureCity\", \"Place\", \"Route\", \"Revenue\"");
        sql.Should().Contain("order by t2.\"DepartureCity\"");
    }

    [Fact]
    public void FromSql_ShouldRenderDerivedTableWithNamedParameters()
    {
        using var ctx = PostgresTestContext.Create();
        var min = 1;

        var command = Prepare(ctx, ctx
            .FromSql("select id from complex_entity where id > @min", new { min })
            .Select(t => new { Id = t["id"].AsInt }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Be("select t1.id\n from (select id from complex_entity where id > @min) as \"t1\"");
        command.DbCommandParams.Cast<DbParameter>().Select(p => p.ParameterName).Should().Equal("min");
    }

    [Fact]
    public void FromSql_AsJoinedSource_ShouldRenderDerivedTableAndResolveColumns()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx
            .From<ISimpleEntity>()
            .Join(ctx.FromSql("select id from complex_entity"), (s, r) => s.Id == r["id"].AsInt)
            .Select(p => new { p.Item1.Id, R = p.Item2["id"].AsInt }));

        sql.Should().Contain("join (select id from complex_entity) as \"t2\"");
        sql.Should().Contain("on t1.id = t2.id");
    }

    [Fact]
    public void FromSql_CollidingParameterName_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var min = 1;

        var act = () => Prepare(ctx, ctx
            .FromSql("select id from complex_entity where id > @min", new { min })
            .Where(t => t["id"].AsInt > min)
            .Select(t => new { Id = t["id"].AsInt }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*two parameters named 'min'*");
    }

    [Fact]
    public void RangeOverlaps_ColumnAndCapturedRange_ShouldEmitAndOperator()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();
        var window = new Range<int>(1, 10);

        var command = Prepare(ctx, e.Where(x => SqlFunctions.Postgres.overlaps(x.During, window)).Select(x => new { x.Id }));

        Normalize(command.DbCommand.CommandText).Should().Contain("(during && @");
        command.DbCommandParams.Cast<DbParameter>().Should().ContainSingle()
            .Which.Value.Should().BeOfType<NpgsqlRange<int>>();
    }

    [Fact]
    public void RangeContains_ValueAndRangeAndContainedBy_ShouldEmitContainmentOperators()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();
        var other = new Range<int>(5, 20);

        var command = Prepare(ctx, e
            .Where(x => SqlFunctions.Postgres.range_contains(x.During, 3))
            .Where(x => SqlFunctions.Postgres.range_contains(x.During, other))
            .Where(x => SqlFunctions.Postgres.range_contained_by(x.During, other))
            .Select(x => new { x.Id }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("(during @> 3)");
        sql.Should().Contain("(during @> @");
        sql.Should().Contain("(during <@ @");
    }

    [Fact]
    public void RangeOperators_ShouldEmitNativeOperators()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();
        var a = new Range<int>(1, 10);
        var b = new Range<int>(5, 20);

        var command = Prepare(ctx, e.Select(x => new
        {
            U = SqlFunctions.Postgres.range_union(a, b),
            I = SqlFunctions.Postgres.range_intersection(a, b),
            D = SqlFunctions.Postgres.range_difference(a, b),
            Adj = SqlFunctions.Postgres.range_adjacent(a, b),
            L = SqlFunctions.Postgres.range_strictly_left_of(a, b),
            R = SqlFunctions.Postgres.range_strictly_right_of(a, b),
            Nr = SqlFunctions.Postgres.range_not_extend_right_of(a, b),
            Nl = SqlFunctions.Postgres.range_not_extend_left_of(a, b)
        }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("+ @");
        sql.Should().Contain("* @");
        sql.Should().Contain(" - @");
        sql.Should().Contain("-|- @");
        sql.Should().Contain("<< @");
        sql.Should().Contain(">> @");
        sql.Should().Contain("&< @");
        sql.Should().Contain("&> @");
    }

    [Fact]
    public void RangeConstructors_ShouldEmitNativeCalls()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();

        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.int4range(1, 10) }))
            .Should().Contain("int4range(1, 10)");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.int4range(1, 10, "[]") }))
            .Should().Contain("int4range(1, 10, E'[]')");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.int4range(null, null) }))
            .Should().Contain("int4range(null, null)");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.empty_range<int>() }))
            .Should().Contain("'empty'::int4range");
    }

    [Fact]
    public void RangeFunctions_ShouldEmitNativeCalls()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();
        var window = new Range<int>(1, 10);

        var command = Prepare(ctx, e.Select(x => new
        {
            E = SqlFunctions.Postgres.isempty(x.During),
            L = SqlFunctions.Postgres.lower(window),
            U = SqlFunctions.Postgres.upper(window),
            Li = SqlFunctions.Postgres.lower_inc(window),
            Ui = SqlFunctions.Postgres.upper_inc(window),
            Lf = SqlFunctions.Postgres.lower_inf(window),
            Uf = SqlFunctions.Postgres.upper_inf(window)
        }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("isempty(during)");
        sql.Should().Contain("lower(@");
        sql.Should().Contain("upper(@");
        sql.Should().Contain("lower_inc(@");
        sql.Should().Contain("upper_inc(@");
        sql.Should().Contain("lower_inf(@");
        sql.Should().Contain("upper_inf(@");
    }

    [Fact]
    public void MultirangeOperators_ShouldEmitNativeOperators()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();

        var command = Prepare(ctx, e.Select(x => new
        {
            Overlap = SqlFunctions.Postgres.overlaps(
                new[] { new Range<int>(1, 5) },
                new[] { new Range<int>(4, 8) }),
            Union = SqlFunctions.Postgres.range_union(
                new[] { new Range<int>(1, 5) },
                new[] { new Range<int>(4, 8) }),
            Intersection = SqlFunctions.Postgres.range_intersection(
                new[] { new Range<int>(1, 5) },
                new[] { new Range<int>(4, 8) }),
            Difference = SqlFunctions.Postgres.range_difference(
                new[] { new Range<int>(1, 5) },
                new[] { new Range<int>(4, 8) }),
            Adjacent = SqlFunctions.Postgres.range_adjacent(
                new[] { new Range<int>(1, 2) },
                new[] { new Range<int>(2, 3) })
        }));

        var sql = Normalize(command.DbCommand.CommandText);
        sql.Should().Contain("&& @");
        sql.Should().Contain(" + @");
        sql.Should().Contain(" * @");
        sql.Should().Contain(" - @");
        sql.Should().Contain("-|- @");
    }

    [Fact]
    public void MultirangeFunctionsAndAggregates_ShouldEmitNativeCalls()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IRangeEntity>();

        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.multirange(new Range<int>(1, 5)) }))
            .Should().Contain("multirange(@");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.range_merge(new[] { new Range<int>(1, 2), new Range<int>(5, 6) }) }))
            .Should().Contain("range_merge(@");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.range_agg(x.During) }))
            .Should().Contain("range_agg(during)");
        SqlOf(ctx, e.Select(x => new { R = SqlFunctions.Postgres.range_intersect_agg(x.During) }))
            .Should().Contain("range_intersect_agg(during)");
    }

    // --- SelectWhereMax / SelectWhereMin: the window-rank lowering and its guards ---
    //
    // PostgreSQL has a native extreme-row strategy for direct integral keys (see
    // ExtremeRowNativeSqlGenerationTests). The global cases below deliberately use a non-integral
    // (DateTime?) key so they keep exercising the portable window-rank lowering; an integral key would
    // now dispatch into the native branch.

    private static string Dequoted(string sql) => sql
        .Replace("\r\n", " ")
        .Replace('\n', ' ')
        .Replace("\"", string.Empty)
        .Replace("[", string.Empty)
        .Replace("]", string.Empty)
        .Replace("`", string.Empty);

    private static string OuterSelectList(string sql)
    {
        const string marker = "select ";
        var start = sql.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return sql;
        start += marker.Length;
        var end = sql.IndexOf(" from ", start, StringComparison.Ordinal);
        return end < 0 ? sql[start..] : sql[start..end];
    }

    [Fact]
    public void SelectWhereMax_GlobalOne_ShouldRenderRowNumberFilteredToTheSingleExtreme()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Datetime).Select(x => new { x.Id })));

        norm.Should().Contain("row_number() over (order by dt desc)");
        norm.Should().Contain("where ").And.Contain("= 1");
        norm.Should().Contain("dt is not null");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_GroupedOne_ShouldPartitionByTheGroupKey()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e
            .SelectWhereMaxOld(x => x.Int, ExtremeRowTies.One, x => x.String)
            .Select(x => new { x.Id })));

        norm.Should().Contain("row_number() over (partition by somestring order by nullableint desc)");
        norm.Should().Contain("= 1");
        norm.Should().Contain("nullableint is not null");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_GroupedAll_ShouldLowerToAggregateJoin()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e
            .SelectWhereMaxOld(x => x.Int, ExtremeRowTies.All, x => x.String)
            .Select(x => new { x.Id })));

        norm.Should().Contain("max(nullableint) as __nextorm_ext_1_0");
        norm.Should().Contain("group by somestring");
        norm.Should().Contain("__nextorm_ext_1_1");
        norm.Should().Contain("nullableint is not null");
        norm.Should().Contain(" or ");
        norm.Should().NotContain("rank()");
        norm.Should().NotContain("row_number()");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_Projection_ShouldProjectTheExtremeRowAndDropTheRank()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Datetime, x => new { x.Id, x.String })));

        norm.Should().Contain("row_number() over (order by dt desc)");
        norm.Should().Contain("= 1");
        norm.Should().Contain("dt is not null");
        OuterSelectList(norm).Should().Contain("id").And.Contain("somestring");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMin_Projection_ShouldOrderTheValueAscending()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMinOld(x => x.Datetime, x => new { x.Id, x.String })));

        norm.Should().Contain("row_number() over (order by dt)");
        norm.Should().NotContain("dt desc");
        norm.Should().Contain("dt is not null");
        norm.Should().Contain("= 1");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_WithWhere_ShouldAndTheNotNullFilterWithTheCondition()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.Where(x => x.Id > 0).SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id })));

        norm.Should().Contain("nullableint is not null and");
        norm.Should().Contain("id >");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithDistinctOn_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.DistinctOn(x => x.Id).SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*DISTINCT ON*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithGroupBy_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.GroupBy(x => x.Int).SelectWhereMaxOld(x => x.Int).Select(x => new { x.Int }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*GROUP BY*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithJoin_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var joined = ctx.From<ISimpleEntity>().Join(ctx.From<IComplexEntity>(), (s, c) => s.Id == c.Id);

        var act = () => SqlOf(ctx, joined.SelectWhereMaxOld(p => p.Item2.Int, p => new { p.Item1.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*joins*");
    }

    [Fact]
    public void SelectWhereMax_WholeRow_ShouldRenderExplicitColumnsAndDropTheRank()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<SimpleEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Id).ToCommand()));

        var outer = OuterSelectList(norm);
        outer.Should().Contain("id");
        outer.Should().NotContain("__nextorm_rn");
        outer.Should().NotContain("*");
    }

    // --- grouped whole-row form --------------------------------------------------------------

    [Fact]
    public void SelectWhereMax_GroupedWholeRowOne_ShouldPartitionAndProjectExplicitColumns()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<SimpleEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Id, ExtremeRowTies.One, x => x.Id).ToCommand()));

        norm.Should().Contain("row_number() over (partition by id order by id desc)");
        norm.Should().Contain("id is not null");
        norm.Should().Contain("= 1");
        var outer = OuterSelectList(norm);
        outer.Should().Contain("id");
        outer.Should().NotContain("__nextorm_rn");
        outer.Should().NotContain("*");
    }

    [Fact]
    public void SelectWhereMin_GroupedWholeRowOne_ShouldPartitionAndOrderAscending()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<SimpleEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMinOld(x => x.Id, ExtremeRowTies.One, x => x.Id).ToCommand()));

        norm.Should().Contain("row_number() over (partition by id order by id)");
        norm.Should().NotContain("id desc");
        norm.Should().Contain("= 1");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    // --- projection grouped / global ---------------------------------------------------------

    [Fact]
    public void SelectWhereMax_ProjectionGroupedOne_ShouldProjectPerGroupWinner()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int, x => new { x.Id, x.String }, ExtremeRowTies.One, x => x.String)));

        norm.Should().Contain("row_number() over (partition by somestring order by nullableint desc)");
        norm.Should().Contain("= 1");
        norm.Should().Contain("nullableint is not null");
        OuterSelectList(norm).Should().Contain("id").And.Contain("somestring").And.NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMin_ProjectionGroupedOne_ShouldProjectPerGroupWinner()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMinOld(x => x.Int, x => new { x.Id, x.String }, ExtremeRowTies.One, x => x.String)));

        norm.Should().Contain("row_number() over (partition by somestring order by nullableint)");
        norm.Should().NotContain("nullableint desc");
        norm.Should().Contain("= 1");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_ProjectionGroupedAll_ShouldLowerToAggregateJoin()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int, x => new { x.Id, x.String }, ExtremeRowTies.All, x => x.String)));

        norm.Should().Contain("max(nullableint) as __nextorm_ext_1_0");
        norm.Should().Contain("group by somestring");
        norm.Should().Contain("__nextorm_ext_1_1");
        norm.Should().Contain(" or ");
        norm.Should().NotContain("rank()");
        norm.Should().NotContain("row_number()");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_ProjectionGlobalAll_ShouldLowerToAggregateJoin()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int, x => new { x.Id }, ExtremeRowTies.All)));

        norm.Should().Contain("max(nullableint) as __nextorm_ext_1_0");
        norm.Should().Contain("join (select max(nullableint)");
        norm.Should().Contain("on t1.nullableint = __nextorm_ext_1_0");
        norm.Should().NotContain("rank()");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void SelectWhereMax_CompositeGroupKey_ShouldPartitionByEveryComponent()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int, x => new { x.Id }, ExtremeRowTies.One, x => new { x.String, x.Boolean })));

        norm.Should().Contain("partition by somestring, b");
        norm.Should().Contain("= 1");
    }

    [Fact]
    public void SelectWhereMax_Singleton_ShouldRenderTheSingleRowUpperBound()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.Where(x => x.Id == 1L).SelectWhereMaxOld(x => x.Datetime).Select(x => new { x.Id })));

        norm.Should().Contain("row_number() over (order by dt desc)");
        norm.Should().Contain("id = ");
        norm.Should().Contain("= 1");
    }

    [Fact]
    public void SelectWhereMax_WithDistinct_ShouldKeepTheDistinctOnTheOuterSelect()
    {
        // DISTINCT is one of the few modifiers the lowering can compose: it is applied to the surviving
        // projection after the rank filter, so the keyword must survive on the outer statement.
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var norm = Dequoted(SqlOf(ctx, e.Distinct().SelectWhereMaxOld(x => x.Datetime, x => new { x.Id })));

        norm.Should().Contain("select distinct ");
        norm.Should().Contain("= 1");
        OuterSelectList(norm).Should().NotContain("__nextorm_rn");
    }

    // --- C4 modifier guards ------------------------------------------------------------------

    [Fact]
    public void SelectWhereMax_CombinedWithCte_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var scope = ctx.With("c", ctx.From<ISimpleEntity>().Where(x => x.Id > 0).Select(x => new { x.Id }));

        var act = () => SqlOf(ctx, scope.From("c").SelectWhereMaxOld(t => t["id"].AsInt).Select(t => t["id"].AsInt));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*common table expressions*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithWindowFunction_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int)
            .Select(x => new { R = SqlFunctions.Sql.row_number().Over(partitionBy: () => x.Int) }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*window functions*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithHaving_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.Having(x => x.Id > 0).SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*HAVING*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithTableSample_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>(o => o.TableSample(10));

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*TABLESAMPLE*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithTemporal_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.ForSystemTime(TemporalClause.All()).SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*FOR SYSTEM_TIME*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithRowLock_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.ForUpdate().SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*row locking*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithTableHint_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>(o => o.WithTableHint("SeqScan(t1)"));

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*table hints*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithIndexHint_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>(o => o.WithIndex("idx_id"));

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*index hints*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithTablesInScopeHint_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>().WithTablesInScopeHint("SeqScan(t1)");

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*tables-in-scope hints*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithQueryHint_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id }).Hint("SeqScan(t1)"));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*query hints*");
    }

    [Fact]
    public void SelectWhereMax_CombinedWithSetOperation_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var act = () => SqlOf(ctx, e.SelectWhereMaxOld(x => x.Int).Select(x => new { x.Id })
            .UnionAll(ctx.From<IComplexEntity>().Select(x => new { x.Id })));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*set operation*");
    }

    [Fact]
    public void SelectWhereMax_OverDerivedSource_ShouldThrowBeforeSql()
    {
        using var ctx = PostgresTestContext.Create();
        var derived = ctx.From(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => SqlOf(ctx, derived.SelectWhereMaxOld(x => x.Id, x => x.Id));

        act.Should().Throw<BuildSqlCommandException>().WithMessage("*single physical-table source*");
    }
    [Fact]
    public void T292_VariabilityAggregateNames_ShouldRenderProviderSpelling()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        // T292 (#292): the eight variability facade forms keep their postgres spelling with the
        // structurally nullable result; the DISTINCT forms keep the SQL DISTINCT keyword.
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.stdev((double)x.Id)))
            .Should().Contain("stddev(");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.stdev_distinct((double)x.Id)))
            .Should().Contain("stddev(distinct ");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.stdevp((double)x.Id)))
            .Should().Contain("stddev_pop(");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.stdevp_distinct((double)x.Id)))
            .Should().Contain("stddev_pop(distinct ");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.var((double)x.Id)))
            .Should().Contain("variance(");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.var_distinct((double)x.Id)))
            .Should().Contain("variance(distinct ");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.varp((double)x.Id)))
            .Should().Contain("var_pop(");
        SqlOf(ctx, e.Select(x => SqlFunctions.Sql.varp_distinct((double)x.Id)))
            .Should().Contain("var_pop(distinct ");
    }
    [Fact]
    public void Union_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).Union<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).Union(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
    }

    [Fact]
    public void UnionAll_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).UnionAll<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).UnionAll(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
    }

    [Fact]
    public void Intersect_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).Intersect<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).Intersect(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
    }

    [Fact]
    public void Except_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).Except<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).Except(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
    }

    [Fact]
    public void IntersectAll_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).IntersectAll<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).IntersectAll(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
        // Pinned portability matrix (O-AC3): PostgreSQL emits INTERSECT ALL on both forms.
        selectorSql.Should().Contain("intersect all");
        explicitSql.Should().Contain("intersect all");
    }

    [Fact]
    public void ExceptAll_Selector_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id).ExceptAll<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id).ExceptAll(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
        // Pinned portability matrix (O-AC3): PostgreSQL emits EXCEPT ALL on both forms.
        selectorSql.Should().Contain("except all");
        explicitSql.Should().Contain("except all");
    }

    [Fact]
    public void SetOperations_Selector_Chain_ShouldMatchExplicitForm()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var selectorSql = RawSqlOf(ctx, e.Select(x => x.Id)
            .Except<IComplexEntity>(it => (int)it.Id)
            .Union<IComplexEntity>(it => (int)it.Id));
        var explicitSql = RawSqlOf(ctx, e.Select(x => x.Id)
            .Except(ctx.From<IComplexEntity>().Select(it => (int)it.Id))
            .Union(ctx.From<IComplexEntity>().Select(it => (int)it.Id)));
        selectorSql.Should().Be(explicitSql);
    }

}
