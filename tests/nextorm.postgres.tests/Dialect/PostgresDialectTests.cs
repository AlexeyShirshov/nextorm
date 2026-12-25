using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using NpgsqlTypes;

namespace NextORM.Postgres.Tests;

/// <summary>
/// Direct assertions on the PostgreSQL dialect hooks. The aggregate remapping (stdevp/var) and the
/// capability flags are not exercised by the existing query-level tests.
/// </summary>
public class PostgresDialectTests
{
    private static readonly ISqlDialect Dialect = PostgresDialect.Instance;

    [Fact]
    public void SupportsTableValuedParameters_IsTrue()
        => Dialect.SupportsTableValuedParameters.Should().BeTrue();

    [Fact]
    public void DurationHooks_ShouldUseNativeInterval()
    {
        Dialect.SupportsNativeDuration.Should().BeTrue();
        Dialect.MakeDurationType(null).Should().Be("interval");
        Dialect.MakeDurationType(DurationUnit.Seconds, 3).Should().Be("interval(3)");
        Dialect.MakeNullableDurationType(DurationUnit.Seconds, 3).Should().Be("interval(3)");
        Dialect.MakeTypeName(typeof(TimeSpan)).Should().Be("interval");
    }

    [Fact]
    public void MergeHooks_ShouldMatchPostgres()
    {
        Dialect.SupportsMergeStatement.Should().BeTrue();
        Dialect.SupportsMergeDelete.Should().BeTrue();
        Dialect.SupportsMergeDoNothing.Should().BeTrue();
        Dialect.SupportsMergeBySourceDelete.Should().BeFalse();
        Dialect.SupportsMergeTargetQualification.Should().BeFalse();
    }

    [Fact]
    public void MergeCapability_IsVersionIndependent_WithoutClientRefusal()
    {
        // #123 amendment: `SupportsMergeStatement` is a static capability (PG15+ is a server prerequisite,
        // not a client guard). There is no version discovery, connection or configuration read: reading the
        // dialect property must not throw and must not require a server. The dialect exposes no minimum
        // version knob, so a library-side PG<15 refusal is deliberately not part of the contract.
        Dialect.SupportsMergeStatement.Should().BeTrue(
            "the capability is unconditional and decided without a connection or a server round-trip");
        Dialect.GetType().GetProperties()
            .Select(p => p.Name)
            .Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "(^|[A-Z])Version")
                || n.Contains("MinMerge", StringComparison.OrdinalIgnoreCase))
            .Should().BeEmpty("the dialect exposes no version-gated MERGE switch to read");
    }

    [Fact]
    public void MakeTypeName_String_ShouldBeText()
    {
        Dialect.MakeTypeName(typeof(string)).Should().Be("text");
    }

    [Fact]
    public void MakeTypeName_UInt_ShouldBeXid()
    {
        // PostgreSQL's xid/xmin system columns are 32-bit unsigned and surfaced as System.UInt32,
        // so the dialect names the CLR type after the native xid type.
        Dialect.MakeTypeName(typeof(uint)).Should().Be("xid");
    }

    [Fact]
    public void QuoteIdentifier_ShouldUseDoubleQuotes()
    {
        Dialect.QuoteIdentifier("id").Should().Be("\"id\"");
        Dialect.QuoteIdentifier("a\"b").Should().Be("\"a\"\"b\"");
    }

    [Fact]
    public void QueryModifierHooks_ShouldUsePostgresForms()
    {
        Dialect.DistinctOn.Should().NotBeNull();
        Dialect.DistinctOn!.Render(["a", "b"]).Should().Be("distinct on (a, b) ");

        Dialect.TableSample.Should().NotBeNull();
        Dialect.TableSample!.Supports(TableSampleMethod.System).Should().BeTrue();
        Dialect.TableSample!.Supports(TableSampleMethod.Bernoulli).Should().BeTrue();
        Dialect.TableSample!.Render(TableSampleMethod.System, 10, null).Should().Be(" tablesample system (10)");
        Dialect.TableSample!.Render(TableSampleMethod.Bernoulli, 5, 7).Should().Be(" tablesample bernoulli (5) repeatable (7)");

        Dialect.SupportsWithTies.Should().BeTrue();
        Dialect.Lock.Should().NotBeNull();
        Dialect.Lock!.Render(LockMode.Update).Should().Be(" for update");
        Dialect.Lock!.Render(LockMode.Share).Should().Be(" for share");
        Dialect.Lock!.Render(LockMode.Update, LockWaitMode.NoWait).Should().Be(" for update nowait");
        Dialect.Lock!.Render(LockMode.Share, LockWaitMode.SkipLocked).Should().Be(" for share skip locked");

        Dialect.SupportsTextSearchFunctions.Should().BeTrue();
    }

    [Fact]
    public void MakeJsonExtract_ShouldDefaultToPlainCall()
    {
        Dialect.MakeJsonExtract("json_extract_string", ["json", "'s'"]).Should().Be("json_extract_string(json, 's')");
    }

    [Theory]
    [InlineData("stdev", "stddev")]
    [InlineData("stdevp", "stddev_pop")]
    [InlineData("var", "variance")]
    [InlineData("varp", "var_pop")]
    [InlineData("sum", "sum")]
    public void MakeAggregate_ShouldMapProviderNames(string name, string expected)
    {
        Dialect.MakeAggregate(name).Should().Be(expected);
    }

    [Fact]
    public void ScalarFunctionHooks_ShouldUsePostgresForms()
    {
        Dialect.MakeStringLength("x").Should().Be("length(x)");
        Dialect.MakeMathFunction("log", ["x"]).Should().Be("ln(x)");
        Dialect.MakeMathFunction("round", ["x", "2"]).Should().Be("round(x, 2)");
        Dialect.MakeMathFunction("round", ["x", "2"], [typeof(double)]).Should().Be("round((x)::numeric, 2)");
        Dialect.MakeMathFunction("round", ["x", "2"], [typeof(double?)]).Should().Be("round((x)::numeric, 2)");
        Dialect.MakeMathFunction("round", ["x", "2"], [typeof(float)]).Should().Be("round((x)::numeric, 2)");
        Dialect.MakeMathFunction("round", ["x", "2"], [typeof(decimal)]).Should().Be("round(x, 2)");
        Dialect.MakeMathFunction("log", ["x"], [typeof(double)]).Should().Be("ln(x)");
        Dialect.MakeFunction("fn", "app").Should().Be("app.fn");
        Dialect.MakeFunction("fn", null).Should().Be("fn");
        Dialect.MakeBoolCoalesce("a", "b").Should().Be("coalesce(a, b)");
        Dialect.MakeBool(true).Should().Be("true");
        Dialect.MakeBool(false).Should().Be("false");
        Dialect.ConcatStringOperator.Should().Be("||");
    }

    [Fact]
    public void DatePartHooks_ShouldSupportExtendedParts()
    {
        Dialect.SupportsDatePart("year").Should().BeTrue();
        Dialect.SupportsDatePart("quarter").Should().BeTrue();
        Dialect.SupportsDatePart("week").Should().BeTrue();
        Dialect.SupportsDatePart("dow").Should().BeTrue();
        Dialect.SupportsDatePart("isodow").Should().BeTrue();
        Dialect.SupportsDatePart("epoch").Should().BeTrue();
        Dialect.SupportsDatePart("nonsense").Should().BeFalse();

        Dialect.MakeDatePart("quarter", "dt").Should().Be("extract(quarter from dt)");
        Dialect.MakeDatePart("week", "dt").Should().Be("extract(week from dt)");
        Dialect.MakeDatePart("dow", "dt").Should().Be("extract(dow from dt)");
        Dialect.MakeDatePart("isodow", "dt").Should().Be("extract(isodow from dt)");
        Dialect.MakeDatePart("epoch", "dt").Should().Be("cast(extract(epoch from dt) as double precision)");
    }

    [Fact]
    public void CteHooks_ShouldUseRecursiveKeywordAndNoMaxRecursion()
    {
        Dialect.MakeWith(true).Should().Be("with recursive ");
        Dialect.MakeWith(false).Should().Be("with ");
        Dialect.MakeMaxRecursion(50).Should().BeNull();
    }

    [Fact]
    public void ApplyHooks_ShouldUseLateralJoin()
    {
        Dialect.SupportsApply.Should().BeTrue();
        Dialect.MakeApply(JoinType.CrossApply, "src").Should().Be(" cross join lateral src");
        Dialect.MakeApply(JoinType.OuterApply, "src").Should().Be(" left join lateral src on true");
    }

    [Fact]
    public void CapabilityFlags_ShouldMatchPostgres()
    {
        Dialect.RequireSubqueryAlias.Should().BeTrue();
        Dialect.SupportsRightFullJoin.Should().BeTrue();
        Dialect.SupportsIntersectExceptAll.Should().BeTrue();
        Dialect.SupportsSequentialAccess.Should().BeTrue();
        // No trailing locator: Npgsql streams the payload without a rowid, so no "<payload>, rowid" SQL.
        Dialect.LobLocatorColumn.Should().BeNull();
        Dialect.SupportsSavepoints.Should().BeTrue();
        Dialect.SupportsApply.Should().BeTrue();
        Dialect.SupportsQueryHints.Should().BeTrue();
        Dialect.SupportsArrays.Should().BeTrue();
        Dialect.SupportsJson.Should().BeTrue();
        Dialect.AggregateFilterStyle.Should().Be(AggregateFilterStyle.AnsiFilter);
        Dialect.SupportsGreatestLeast.Should().BeTrue();
        Dialect.SupportsDateTrunc.Should().BeTrue();
        Dialect.SupportsDateArithmetic.Should().BeTrue();
        Dialect.SupportsStringArrayAggregates.Should().BeTrue();
        Dialect.SupportsFullText.Should().BeTrue();
        Dialect.SupportsRandomSeed.Should().BeTrue();
        Dialect.SupportsCryptoFunctions.Should().BeTrue();
        Dialect.SupportsTableFunction("generate_series").Should().BeTrue();
        Dialect.SupportsTableFunction("unnest").Should().BeTrue();
        Dialect.SupportsTableFunction("regexp_matches").Should().BeTrue();
        Dialect.SupportsTableFunction("regexp_split_to_table").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_array_elements").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_array_elements_text").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_each").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_each_text").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_object_keys").Should().BeTrue();
        Dialect.SupportsTableFunction("jsonb_path_query").Should().BeTrue();
        Dialect.SupportsTableFunction("ts_stat").Should().BeTrue();
        Dialect.SupportsTableFunction("string_split").Should().BeFalse();
        Dialect.SupportsAnyValueAggregate.Should().BeFalse();
        Dialect.SupportsPercentileWindow.Should().BeFalse();
    }

    [Fact]
    public void FullTextHooks_ShouldUseTsvectorMatch()
    {
        Dialect.MakeFullText("contains", "c", "@p")
            .Should().Be("to_tsvector(c) @@ plainto_tsquery(@p)");
        Dialect.MakeFullText("freetext", "c", "@p")
            .Should().Be("to_tsvector(c) @@ websearch_to_tsquery(@p)");
    }

    [Fact]
    public void BuiltinFunctionHooks_ShouldUsePostgresForms()
    {
        Dialect.MakeNullIf("x", "y").Should().Be("nullif(x, y)");
        Dialect.MakeGreatest(["a", "b"]).Should().Be("greatest(a, b)");
        Dialect.MakeLeast(["a", "b"]).Should().Be("least(a, b)");
        Dialect.MakeDateTrunc("month", "x").Should().Be("date_trunc('month', x)");
        Dialect.MakeDateAdd("day", "n", "x").Should().Be("x + (n * interval '1 day')");
        Dialect.MakeDateDiff("day", "a", "b").Should().Be("(cast(b as date) - cast(a as date))");
        Dialect.MakeDateDiff("milliseconds", "a", "b").Should().Be("cast(trunc(extract(epoch from (b - a)) * 1000) as integer)");
        Dialect.MakeDateDiffBig("milliseconds", "a", "b").Should().Be("cast(trunc(extract(epoch from (b - a)) * 1000) as bigint)");
        Dialect.PromoteDateOperand("milliseconds", "x").Should().Be("x");
        Dialect.MakeEndOfMonth("x").Should().Be("(date_trunc('month', x) + interval '1 month - 1 day')");
        Dialect.MakeDateFromParts("y", "m", "d").Should().Be("make_date(y, m, d)");
        Dialect.MakeStringAgg("x", "','").Should().Be("string_agg(x, ',')");
        Dialect.MakeArrayAgg("x").Should().Be("array_agg(x)");
    }

    [Fact]
    public void SessionInfoHooks_ShouldUsePostgresForms()
    {
        Dialect.SessionInfoFunctions.Should().NotBeNull();
        Dialect.SessionInfoFunctions!.Supports("current_user").Should().BeTrue();
        Dialect.SessionInfoFunctions!.Supports("current_database").Should().BeTrue();
        Dialect.SessionInfoFunctions!.Render("current_user").Should().Be("current_user");
        Dialect.SessionInfoFunctions!.Render("session_user").Should().Be("session_user");
        Dialect.SessionInfoFunctions!.Render("current_schema").Should().Be("current_schema");
        Dialect.SessionInfoFunctions!.Render("current_database").Should().Be("current_database()");
        Dialect.SessionInfoFunctions!.Render("version").Should().Be("version()");
    }

    [Fact]
    public void UuidHooks_ShouldUsePostgresForms()
    {
        Dialect.UuidGenerators.Should().NotBeNull();
        Dialect.UuidGenerators!.Supports("gen_random_uuid").Should().BeTrue();
        Dialect.UuidGenerators!.Render("gen_random_uuid").Should().Be("gen_random_uuid()");

        // T260 (#260): uuidv7() arrived in PostgreSQL 18. The unversioned shared dialect must refuse it
        // (capability and renderer agree) instead of emitting SQL the server rejects with 42883.
        Dialect.UuidGenerators!.Supports("uuidv7").Should().BeFalse();
        var unset = () => Dialect.UuidGenerators!.Render("uuidv7");
        unset.Should().Throw<NotSupportedException>()
            .WithMessage("The uuidv7 function is not supported by this provider.");

        var pg18 = new PostgresDialect(new Version(18, 0));
        pg18.UuidGenerators!.Supports("uuidv7").Should().BeTrue();
        pg18.UuidGenerators!.Render("uuidv7").Should().Be("uuidv7()");
    }

    [Fact]
    public void QueryHintHooks_ShouldUseInlineComment()
    {
        Dialect.SupportsQueryHints.Should().BeTrue();
        Dialect.RenderQueryHints("select 1", ["recompile"], null).Should().Be("select /*+ recompile */ 1");
        Dialect.RenderQueryHints("select 1", ["IndexScan(t)", "HashJoin(u v)"], null)
            .Should().Be("select /*+ IndexScan(t) HashJoin(u v) */ 1");
        Dialect.RenderQueryHints("with recent as (select 1) select recent.* from recent", ["SeqScan(recent)"], null)
            .Should().Be("with recent as (select 1) select /*+ SeqScan(recent) */ recent.* from recent");
        Dialect.RenderQueryHints("with selected as (select 1) select selected.* from selected", ["h"], null)
            .Should().Be("with selected as (select 1) select /*+ h */ selected.* from selected");
    }

    [Fact]
    public void CreateParam_JsonDocument_ShouldBindAsJsonb()
    {
        using var ctx = PostgresTestContext.CreatePostgres();
        using var document = JsonDocument.Parse("{\"a\":1}");

        var parameter = (NpgsqlParameter)ctx.CreateParam("p", document);

        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.Jsonb);
    }

    [Fact]
    public void CreateParam_PlainString_ShouldStayText()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        var parameter = (NpgsqlParameter)ctx.CreateParam("p", "{\"a\":1}");

        parameter.NpgsqlDbType.Should().NotBe(NpgsqlDbType.Jsonb);
    }

    [Fact]
    public void CreateParam_UInt_ShouldBindAsXid()
    {
        // Npgsql cannot infer a type for a CLR uint and rejects the parameter outright; binding it as
        // xid makes a guarded update such as "where ... and xmin = @token" work without an explicit cast.
        using var ctx = PostgresTestContext.CreatePostgres();

        var parameter = (NpgsqlParameter)ctx.CreateParam("token", 42u);

        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.Xid);
    }

    [Fact]
    public void CreateParam_NullUInt_ShouldNotForceXid()
    {
        // A null uint? arrives here as DBNull, not a boxed uint, so it must stay untyped rather than
        // be forced to xid; Npgsql then sends an untyped null that PostgreSQL resolves from context.
        using var ctx = PostgresTestContext.CreatePostgres();

        var parameter = (NpgsqlParameter)ctx.CreateParam("token", (uint?)null);

        parameter.NpgsqlDbType.Should().NotBe(NpgsqlDbType.Xid);
        parameter.Value.Should().Be(DBNull.Value);
    }

    [Fact]
    public void RangeHooks_ShouldUseNativeTypes()
    {
        Dialect.SupportsRanges.Should().BeTrue();
        Dialect.MakeTypeName(typeof(Range<int>)).Should().Be("int4range");
        Dialect.MakeTypeName(typeof(Range<long>)).Should().Be("int8range");
        Dialect.MakeTypeName(typeof(Range<decimal>)).Should().Be("numrange");
        Dialect.MakeTypeName(typeof(Range<DateTime>)).Should().Be("tsrange");
        Dialect.MakeTypeName(typeof(Range<DateTimeOffset>)).Should().Be("tstzrange");
        Dialect.MakeTypeName(typeof(Range<DateOnly>)).Should().Be("daterange");
    }

    [Fact]
    public void CreateParam_RangeTypes_ShouldBindToNativeRange()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        (object Value, NpgsqlDbType Type)[] cases =
        [
            (new Range<int>(1, 10), NpgsqlDbType.IntegerRange),
            (new Range<long>(1, 10), NpgsqlDbType.BigIntRange),
            (new Range<decimal>(1, 10), NpgsqlDbType.NumericRange),
            (new Range<DateTime>(new DateTime(2023, 1, 1), new DateTime(2023, 1, 2)), NpgsqlDbType.TimestampRange),
            (new Range<DateTimeOffset>(new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2023, 1, 2, 0, 0, 0, TimeSpan.Zero)), NpgsqlDbType.TimestampTzRange),
            (new Range<DateOnly>(new DateOnly(2023, 1, 1), new DateOnly(2023, 1, 2)), NpgsqlDbType.DateRange)
        ];

        foreach (var (value, type) in cases)
        {
            var parameter = (NpgsqlParameter)ctx.CreateParam("p", value);

            parameter.NpgsqlDbType.Should().Be(type);
        }
    }

    [Fact]
    public void CreateParam_EmptyRange_ShouldBindAsEmpty()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        var parameter = (NpgsqlParameter)ctx.CreateParam("p", Range<int>.Empty);

        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.IntegerRange);
        ((NpgsqlRange<int>)parameter.Value!).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void CreateParam_MultirangeTypes_ShouldBindToNativeMultirange()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        (object Value, NpgsqlDbType Type)[] cases =
        [
            (new[] { new Range<int>(1, 5), new Range<int>(10, 20) }, NpgsqlDbType.IntegerMultirange),
            (new[] { new Range<long>(1, 5), new Range<long>(10, 20) }, NpgsqlDbType.BigIntMultirange),
            (new[] { new Range<decimal>(1, 5), new Range<decimal>(10, 20) }, NpgsqlDbType.NumericMultirange),
            (new[] { new Range<DateTime>(new DateTime(2023, 1, 1), new DateTime(2023, 1, 2)), new Range<DateTime>(new DateTime(2023, 2, 1), new DateTime(2023, 2, 2)) }, NpgsqlDbType.TimestampMultirange),
            (new[] { new Range<DateTimeOffset>(new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2023, 1, 2, 0, 0, 0, TimeSpan.Zero)), new Range<DateTimeOffset>(new DateTimeOffset(2023, 2, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2023, 2, 2, 0, 0, 0, TimeSpan.Zero)) }, NpgsqlDbType.TimestampTzMultirange),
            (new[] { new Range<DateOnly>(new DateOnly(2023, 1, 1), new DateOnly(2023, 1, 2)), new Range<DateOnly>(new DateOnly(2023, 2, 1), new DateOnly(2023, 2, 2)) }, NpgsqlDbType.DateMultirange)
        ];

        foreach (var (value, type) in cases)
        {
            var parameter = (NpgsqlParameter)ctx.CreateParam("p", value);

            parameter.NpgsqlDbType.Should().Be(type);
            ((Array)parameter.Value!).Length.Should().Be(2);
        }

        var intParameter = (NpgsqlParameter)ctx.CreateParam("p", new[] { new Range<int>(1, 5), Range<int>.Empty, new Range<int>(10, 20) });
        var driverRanges = (NpgsqlRange<int>[])intParameter.Value!;
        driverRanges[0].LowerBound.Should().Be(1);
        driverRanges[0].UpperBound.Should().Be(5);
        driverRanges[1].IsEmpty.Should().BeTrue();
        driverRanges[2].LowerBound.Should().Be(10);
        driverRanges[2].UpperBound.Should().Be(20);
    }

    [Fact]
    public void CreateParam_MultirangeUnsupportedBound_ShouldRefuseWithNotSupported()
    {
        using var ctx = PostgresTestContext.CreatePostgres();

        var act = () => ctx.CreateParam("p", new[] { new Range<Guid>(Guid.NewGuid(), Guid.NewGuid()) });

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*has no PostgreSQL multirange type*");
    }
}
