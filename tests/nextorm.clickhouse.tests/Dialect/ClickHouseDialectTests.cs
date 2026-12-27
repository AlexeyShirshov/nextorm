using System.Text;
using FluentAssertions;
using NextORM.Core;
using NextORM.ClickHouse;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// Direct assertions on the ClickHouse dialect hooks that the query-level tests do not exercise.
/// </summary>
public class ClickHouseDialectTests
{
    private static readonly ISqlDialect Dialect = ClickHouseDialect.Instance;

    [Fact]
    public void DurationHooks_ShouldUseIntegerStorage()
    {
        Dialect.SupportsNativeDuration.Should().BeFalse();
        Dialect.MakeDurationType(DurationUnit.Milliseconds).Should().Be("Int64");
        Dialect.MakeNullableDurationType(DurationUnit.Milliseconds).Should().Be("Nullable(Int64)");
        Dialect.MakeTypeName(typeof(TimeSpan)).Should().Be("Int64");
    }

    [Fact]
    public void MakeConcat_ShouldUseConcatFunction()
    {
        Dialect.MakeConcat(["a", "b"]).Should().Be("concat(a, b)");
        Dialect.MakeConcat(["a", "b", "c"]).Should().Be("concat(a, b, c)");
    }

    [Fact]
    public void MakeLikeEscape_ShouldOmitTheClauseAndRejectCustomCharacters()
    {
        // ClickHouse rejects the ESCAPE clause in every spelling (measured live); the default LIKE
        // backslash escaping already covers the escaped wildcards of the pattern literal.
        Dialect.MakeLikeEscape("\\").Should().BeEmpty();

        var act = () => Dialect.MakeLikeEscape("!");

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*ClickHouse*")
            .WithMessage("*ESCAPE*");
    }

    [Fact]
    public void IdentifierAndScalarFunctionHooks_ShouldUseClickHouseForms()
    {
        Dialect.Escape("t1").Should().Be("`t1`");
        Dialect.MakeColumnReference("t1").Should().Be("`t1`");
        Dialect.QuoteIdentifier("id").Should().Be("`id`");
        Dialect.QuoteIdentifier("a`b").Should().Be("`a``b`");
        Dialect.MakeParam("p0").Should().Be("@p0");
        Dialect.MakeCoalesce("a", "b").Should().Be("coalesce(a, b)");
        Dialect.MakeBool(true).Should().Be("true");
        Dialect.MakeBool(false).Should().Be("false");
        Dialect.MakeStringLength("x").Should().Be("lengthUTF8(x)");
        Dialect.MakeTrim("x", StringTrimKind.Both).Should().Be("trimBoth(x)");
        Dialect.MakeTrim("x", StringTrimKind.Start).Should().Be("trimLeft(x)");
        Dialect.MakeTrim("x", StringTrimKind.End).Should().Be("trimRight(x)");
        Dialect.MakeNow(true).Should().Be("now('UTC')");
        Dialect.MakeNow(false).Should().Be("now()");
    }

    [Theory]
    [InlineData(@"a`b", @"`a``b`")]
    [InlineData(@"a\b", @"`a\\b`")]
    [InlineData(@"a`b\", @"`a``b\\`")]
    [InlineData(@"a\\b", @"`a\\\\b`")]
    [InlineData(@"a`\`b", @"`a``\\``b`")]
    [InlineData("", @"``")]
    [InlineData("id", @"`id`")]
    public void QuoteIdentifier_EscapesIdentifierCharacters(string input, string expected)
    {
        Dialect.QuoteIdentifier(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"a`b", @"`a``b`")]
    [InlineData(@"a\b", @"`a\\b`")]
    [InlineData(@"a`b\", @"`a``b\\`")]
    [InlineData(@"a\\b", @"`a\\\\b`")]
    [InlineData(@"a`\`b", @"`a``\\``b`")]
    [InlineData("", @"``")]
    [InlineData("id", @"`id`")]
    public void Escape_EscapesIdentifierCharacters(string input, string expected)
    {
        Dialect.Escape(input).Should().Be(expected);
    }

    [Fact]
    public void QuoteIdentifier_Null_PreservesExistingException()
    {
        var act = () => Dialect.QuoteIdentifier(null!);

        act.Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void Escape_Null_PreservesEmptyQuotedIdentifier()
    {
        Dialect.Escape(null!).Should().Be(@"``");
    }

    [Fact]
    public void ArrayCapabilities_ShouldBeEnabled()
    {
        Dialect.SupportsArrayFunctions.Should().BeTrue();
        Dialect.SupportsArrayJoin.Should().BeTrue();
        Dialect.StringSplit.Should().NotBeNull();
    }

    [Fact]
    public void MakeStringSplit_ShouldRenderSplitByChar()
    {
        Dialect.StringSplit!.Render("','", "somestring").Should().Be("splitByChar(',', somestring)");
    }

    [Fact]
    public void JoinStrictness_ShouldRenderClickHouseModifiers()
    {
        Dialect.SupportsJoinStrictness.Should().BeTrue();
        Dialect.SupportsGlobalJoin.Should().BeTrue();

        Dialect.MakeJoinKeyword(JoinType.Inner, JoinStrictness.Default, false).Should().Be(" join ");
        Dialect.MakeJoinKeyword(JoinType.Left, JoinStrictness.Default, false).Should().Be(" left join ");
        Dialect.MakeJoinKeyword(JoinType.Right, JoinStrictness.Default, false).Should().Be(" right join ");
        Dialect.MakeJoinKeyword(JoinType.Full, JoinStrictness.Default, false).Should().Be(" full join ");
        Dialect.MakeJoinKeyword(JoinType.Cross, JoinStrictness.Default, false).Should().Be(" cross join ");
        Dialect.MakeJoinKeyword(JoinType.Left, JoinStrictness.Any, false).Should().Be(" left any join ");
        Dialect.MakeJoinKeyword(JoinType.Right, JoinStrictness.All, false).Should().Be(" right all join ");
        Dialect.MakeJoinKeyword(JoinType.Inner, JoinStrictness.Any, false).Should().Be(" any join ");
        Dialect.MakeJoinKeyword(JoinType.Inner, JoinStrictness.All, false).Should().Be(" all join ");
        Dialect.MakeJoinKeyword(JoinType.Inner, JoinStrictness.Asof, false).Should().Be(" asof join ");
        Dialect.MakeJoinKeyword(JoinType.Left, JoinStrictness.Asof, false).Should().Be(" left asof join ");
        Dialect.MakeJoinKeyword(JoinType.Inner, JoinStrictness.Default, true).Should().Be(" global join ");
        Dialect.MakeJoinKeyword(JoinType.Left, JoinStrictness.Any, true).Should().Be(" global left any join ");
    }

    [Fact]
    public void SemiAntiPasteJoins_ShouldRenderClickHouseKeywords()
    {
        Dialect.SupportsSemiAntiJoin.Should().BeTrue();
        Dialect.SupportsPasteJoin.Should().BeTrue();

        Dialect.MakeJoinKeyword(JoinType.Semi, JoinStrictness.Default, false).Should().Be(" left semi join ");
        Dialect.MakeJoinKeyword(JoinType.Anti, JoinStrictness.Default, false).Should().Be(" left anti join ");
        Dialect.MakeJoinKeyword(JoinType.Paste, JoinStrictness.Default, false).Should().Be(" paste join ");
    }

    [Theory]
    [InlineData("stdev", "stddevSamp")]
    [InlineData("stdevp", "stddevPop")]
    [InlineData("var", "varSamp")]
    [InlineData("varp", "varPop")]
    [InlineData("covar_pop", "covarPop")]
    [InlineData("covar_samp", "covarSamp")]
    [InlineData("bit_and", "groupBitAnd")]
    [InlineData("bit_or", "groupBitOr")]
    [InlineData("bit_xor", "groupBitXor")]
    [InlineData("arg_min", "argMin")]
    [InlineData("arg_max", "argMax")]
    [InlineData("uniq", "uniq")]
    [InlineData("uniq_exact", "uniqExact")]
    [InlineData("uniq_combined", "uniqCombined")]
    [InlineData("uniq_hll12", "uniqHLL12")]
    [InlineData("quantile_exact", "quantileExact")]
    [InlineData("quantile_timing", "quantileTiming")]
    [InlineData("top_k", "topK")]
    [InlineData("top_k_weighted", "topKWeighted")]
    [InlineData("any_agg", "any")]
    [InlineData("any_last", "anyLast")]
    [InlineData("sum", "sum")]
    public void MakeAggregate_ShouldMapProviderNames(string name, string expected)
    {
        Dialect.MakeAggregate(name).Should().Be(expected);
    }

    [Fact]
    public void MakeUniqAggregate_ShouldCastToInt64()
    {
        Dialect.UniqAggregates!.Render("uniq_exact", "x").Should().Be("toInt64(uniqExact(x))");
    }

    [Fact]
    public void MakeSequenceAggregate_ShouldMapProviderNames()
    {
        Dialect.SequenceAggregates.Should().NotBeNull();

        Dialect.SequenceAggregates!.Render("window_funnel", "3600", "dt, id <= 2")
            .Should().Be("toInt32(windowFunnel(3600)(dt, id <= 2))");
        Dialect.SequenceAggregates!.Render("sequence_match", "'(?1)(?2)'", "dt, id <= 1")
            .Should().Be("toInt32(sequenceMatch('(?1)(?2)')(dt, id <= 1))");
        Dialect.SequenceAggregates!.Render("retention", null, "id <= 2, id <= 5")
            .Should().Be("retention(id <= 2, id <= 5)");
    }

    [Fact]
    public void MakeMultiIf_ShouldRenderMultiIfCallAndCastNumericResult()
    {
        Dialect.MultiIf.Should().NotBeNull();

        Dialect.MultiIf!.Render(["id = 1", "'one'", "id = 2", "'two'", "'many'"], typeof(string))
            .Should().Be("multiIf(id = 1, 'one', id = 2, 'two', 'many')");
        Dialect.MultiIf!.Render(["id = 1", "1", "2"], typeof(long))
            .Should().Be("cast(multiIf(id = 1, 1, 2) as Int64)");
    }

    [Fact]
    public void WrapCount_ShouldCastToClrInteger()
    {
        Dialect.WrapsCountResult.Should().BeTrue();
        Dialect.WrapCount("count(*)", big: false).Should().Be("toInt32(count(*))");
        Dialect.WrapCount("count(*)", big: true).Should().Be("toInt64(count(*))");
        Dialect.WrapCount("countIf(x)", big: false).Should().Be("toInt32(countIf(x))");
    }

    [Fact]
    public void MakeArrayFunction_ShouldCastLengthAndIndexOfToInt64()
    {
        Dialect.MakeArrayFunction("length", "length(x)").Should().Be("toInt64(length(x))");
        Dialect.MakeArrayFunction("indexOf", "indexOf(x, 'a')").Should().Be("toInt64(indexOf(x, 'a'))");
        Dialect.MakeArrayFunction("arrayStringConcat", "arrayStringConcat(x, ',')").Should().Be("arrayStringConcat(x, ',')");
    }

    [Fact]
    public void MakeArrayResult_ShouldCastOnlyTheTargetedFacades()
    {
        // The seven targeted facades normalise their result to the closed declared CLR array type.
        Dialect.MakeArrayResult("top_k", "topK(3)(x)", typeof(int[]))
            .Should().Be("cast(topK(3)(x) as Array(Int32))");
        Dialect.MakeArrayResult("top_k_weighted", "topKWeighted(2)(x, w)", typeof(int[]))
            .Should().Be("cast(topKWeighted(2)(x, w) as Array(Int32))");
        Dialect.MakeArrayResult("group_array", "groupArray(nullableint)", typeof(int?[]))
            .Should().Be("cast(groupArray(nullableint) as Array(Nullable(Int32)))");
        Dialect.MakeArrayResult("group_uniq_array", "groupUniqArray(id)", typeof(long[]))
            .Should().Be("cast(groupUniqArray(id) as Array(Int64))");
        Dialect.MakeArrayResult("retention", "retention((id <= 2), (id <= 5))", typeof(int[]))
            .Should().Be("cast(retention((id <= 2), (id <= 5)) as Array(Int32))");
        Dialect.MakeArrayResult("array_map", "arrayMap(v -> (v * 2), nums)", typeof(int[]))
            .Should().Be("cast(arrayMap(v -> (v * 2), nums) as Array(Int32))");
        Dialect.MakeArrayResult("range", "range(3)", typeof(long[]))
            .Should().Be("cast(range(3) as Array(Int64))");

        // A reference element is declared Nullable(...) unconditionally and a nested one-dimensional
        // array recurses. The CLR nullable annotation is erased at runtime, so string[] and string?[]
        // emit identical text: no NRT distinction is ever consulted.
        Dialect.MakeArrayResult("group_array", "groupArray(s)", typeof(string[]))
            .Should().Be("cast(groupArray(s) as Array(Nullable(String)))");
        Dialect.MakeArrayResult("group_array", "groupArray(s)", typeof(string?[]))
            .Should().Be("cast(groupArray(s) as Array(Nullable(String)))");
        Dialect.MakeArrayResult("group_array", "groupArray(tags)", typeof(string[][]))
            .Should().Be("cast(groupArray(tags) as Array(Array(Nullable(String))))");

        // Value-type elements keep their declaration unchanged: byte stays UInt8, decimal keeps its
        // provider default precision/scale, and neither becomes Nullable(...).
        Dialect.MakeArrayResult("group_array", "groupArray(bytes)", typeof(byte[]))
            .Should().Be("cast(groupArray(bytes) as Array(UInt8))");
        Dialect.MakeArrayResult("group_array", "groupArray(amount)", typeof(decimal[]))
            .Should().Be("cast(groupArray(amount) as Array(Decimal(38, 10)))");

        // Every other facade result is the identity, without inspecting the result type.
        Dialect.MakeArrayResult("array_sort", "arraySort(nums)", typeof(long[]))
            .Should().Be("arraySort(nums)");
        Dialect.MakeArrayResult("array_filter", "arrayFilter(v -> (v > 1), nums)", typeof(long[]))
            .Should().Be("arrayFilter(v -> (v > 1), nums)");
    }

    [Fact]
    public void MakeJsonExtract_ShouldMapNamesAndCastLength()
    {
        Dialect.MakeJsonExtract("json_extract_string", ["json", "'s'"]).Should().Be("JSONExtractString(json, 's')");
        Dialect.MakeJsonExtract("json_has", ["json", "'s'"]).Should().Be("JSONHas(json, 's')");
        Dialect.MakeJsonExtract("json_length", ["json", "'a'"]).Should().Be("toInt64(JSONLength(json, 'a'))");
    }

    [Fact]
    public void MakeJsonExtract_ShouldMapJsonPathNames()
    {
        Dialect.SupportsJsonExtract.Should().BeTrue();
        Dialect.MakeJsonExtract("json_value", ["json", "'$.a'"]).Should().Be("JSON_VALUE(json, '$.a')");
        Dialect.MakeJsonExtract("json_query", ["json", "'$.a'"]).Should().Be("JSON_QUERY(json, '$.a')");
        Dialect.MakeJsonExtract("json_exists", ["json", "'$.a'"]).Should().Be("JSON_EXISTS(json, '$.a')");
    }

    [Fact]
    public void MakeJsonExtract_ShouldMapNativeJsonNames()
    {
        Dialect.MakeJsonExtract("json_all_paths", ["json"]).Should().Be("JSONAllPaths(json)");
        Dialect.MakeJsonExtract("json_all_paths_with_types", ["json"]).Should().Be("JSONAllPathsWithTypes(json)");
        Dialect.MakeJsonExtract("to_json_string", ["x"]).Should().Be("toJSONString(x)");
    }

    [Fact]
    public void MakeGroupByTotals_ShouldAppendTotals()
    {
        Dialect.MakeGroupByTotals("nullableint").Should().Be("nullableint with totals");
        Dialect.SupportsGroupByWithTotals.Should().BeTrue();
    }

    [Fact]
    public void SupportsTableFunction_ShouldMatchClickHouse()
    {
        Dialect.SupportsTableFunction("numbers").Should().BeTrue();
        Dialect.SupportsTableFunction("numbers_mt").Should().BeTrue();
        Dialect.SupportsTableFunction("zeros").Should().BeTrue();
        Dialect.SupportsTableFunction("zeros_mt").Should().BeTrue();
        Dialect.SupportsTableFunction("generateRandom").Should().BeTrue();
        Dialect.SupportsTableFunction("url").Should().BeTrue();
        Dialect.SupportsTableFunction("s3").Should().BeTrue();
        Dialect.SupportsTableFunction("file").Should().BeTrue();
        Dialect.SupportsTableFunction("remote").Should().BeTrue();
        Dialect.SupportsTableFunction("remoteSecure").Should().BeTrue();
        Dialect.SupportsTableFunction("cluster").Should().BeTrue();
        Dialect.SupportsTableFunction("clusterAllReplicas").Should().BeTrue();
        Dialect.SupportsTableFunction("arrayJoin").Should().BeTrue();
        Dialect.SupportsTableFunction("merge").Should().BeFalse();
        Dialect.SupportsTableFunction("format").Should().BeFalse();
        Dialect.SupportsTableFunction("input").Should().BeFalse();
        Dialect.SupportsTableFunction("generate_series").Should().BeFalse();
    }

    [Fact]
    public void WrapTableFunction_ShouldCastNumbersButNotZeros()
    {
        Dialect.WrapTableFunction("numbers", "numbers(3)")
            .Should().Be("(select toInt64(number) as number\n from numbers(3))");
        Dialect.WrapTableFunction("numbers_mt", "numbers_mt(3)")
            .Should().Be("(select toInt64(number) as number\n from numbers_mt(3))");
        Dialect.WrapTableFunction("zeros", "zeros(3)").Should().Be("zeros(3)");
        Dialect.WrapTableFunction("zeros_mt", "zeros_mt(3)").Should().Be("zeros_mt(3)");
        Dialect.WrapTableFunction("generateRandom", "generateRandom()")
            .Should().Be("(select toInt64(id) as id, value, name\n from generateRandom('id UInt64, value Float64, name String'))");
        Dialect.WrapTableFunction("generateRandom", "generateRandom(@seed)")
            .Should().Be("(select toInt64(id) as id, value, name\n from generateRandom('id UInt64, value Float64, name String', @seed))");
        Dialect.WrapTableFunction("arrayJoin", "arrayJoin(@ids)")
            .Should().Be("(select arrayJoin(@ids) as value)");
    }

    [Fact]
    public void MakeQueryModifiers_ShouldRender()
    {
        Dialect.SupportsFinal.Should().BeTrue();
        Dialect.SupportsSample.Should().BeTrue();
        Dialect.SupportsPreWhere.Should().BeTrue();
        Dialect.SupportsSettings.Should().BeTrue();
        Dialect.MakeFinal().Should().Be(" final");
        Dialect.MakeSample(0.1, 0).Should().Be(" sample 0.1");
        Dialect.MakeSample(0.1, 0.5).Should().Be(" sample 0.1 offset 0.5");
        Dialect.MakeSettings([new KeyValuePair<string, string>("max_threads", "2")]).Should().Be(" settings max_threads = 2");
    }

    [Fact]
    public void MakeLimitBy_ShouldRenderClause()
    {
        Dialect.LimitBy.Should().NotBeNull();

        var sb = new StringBuilder();
        sb.Append(Dialect.LimitBy!.Render(5, 0, ["a", "b"]));
        sb.ToString().Should().Be("limit 5 by a, b");

        sb.Clear();
        sb.Append(Dialect.LimitBy!.Render(5, 2, ["a"]));
        sb.ToString().Should().Be("limit 2, 5 by a");
    }

    [Fact]
    public void MakeDictionaryFunction_ShouldMapNames()
    {
        Dialect.MakeDictionaryFunction("dict_get", ["'d'", "'a'", "id"]).Should().Be("dictGet('d', 'a', id)");
        Dialect.MakeDictionaryFunction("dict_get_or_default", ["'d'", "'a'", "id", "0"]).Should().Be("dictGetOrDefault('d', 'a', id, 0)");
        Dialect.MakeDictionaryFunction("dict_has", ["'d'", "id"]).Should().Be("dictHas('d', id)");
        Dialect.MakeDictionaryFunction("dict_get_hierarchy", ["'d'", "id"]).Should().Be("dictGetHierarchy('d', id)");
        Dialect.MakeDictionaryFunction("dict_get_children", ["'d'", "id"]).Should().Be("dictGetChildren('d', id)");
        Dialect.MakeDictionaryFunction("dict_is_in", ["'d'", "child", "ancestor"]).Should().Be("dictIsIn('d', child, ancestor)");
    }

    [Fact]
    public void MakeQuantile_ShouldUseDoubleParenthesesAndCastToFloat64()
    {
        Dialect.QuantileAggregates!.Render("quantile", "0.5", "x").Should().Be("toFloat64(quantile(0.5)(x))");
        Dialect.QuantileAggregates!.Render("quantile_exact", "0.9", "x").Should().Be("toFloat64(quantileExact(0.9)(x))");
        Dialect.QuantileAggregates!.RenderLevels("quantiles", "0.25, 0.5, 0.75", "x").Should().Be("quantiles(0.25, 0.5, 0.75)(x)");
        Dialect.QuantileAggregates!.RenderMedian("x").Should().Be("toFloat64(median(x))");
    }

    [Fact]
    public void MakeTopK_ShouldUseDoubleParentheses()
    {
        Dialect.TopKAggregates!.Render("top_k", "3", "x").Should().Be("topK(3)(x)");
        Dialect.TopKAggregates!.RenderWeighted("top_k_weighted", "2", "x", "w").Should().Be("topKWeighted(2)(x, w)");
    }

    [Fact]
    public void DateAndStringHooks_ShouldUseClickHouseForms()
    {
        Dialect.MakeDateTrunc("month", "dt").Should().Be("dateTrunc('month', dt)");
        Dialect.MakeDateTrunc("milliseconds", "dt").Should().Be("dateTrunc('millisecond', dt)");
        Dialect.MakeDateAdd("day", "2", "dt").Should().Be("addDays(dt, 2)");
        Dialect.MakeDateAdd("decade", "2", "dt").Should().Be("addYears(toDateTime64(dt, 6), (2) * 10)");
        Dialect.MakeDateDiff("milliseconds", "a", "b").Should().Be("toInt32(dateDiff('millisecond', a, b))");
        Dialect.MakeDateDiffBig("milliseconds", "a", "b").Should().Be("dateDiff('millisecond', a, b)");
        Dialect.PromoteDateOperand("day", "dt").Should().Be("dt");
        Dialect.PromoteDateOperand("second", "dt").Should().Be("toDateTime(dt)");
        Dialect.PromoteDateOperand("milliseconds", "dt").Should().Be("toDateTime64(dt, 3)");
        Dialect.PromoteDateOperand("microseconds", "dt").Should().Be("toDateTime64(dt, 6)");
        Dialect.MakeEndOfMonth("dt").Should().Be("toLastDayOfMonth(dt)");
        Dialect.MakeDatePart("year", "dt").Should().Be("toInt32(toYear(dt))");
        Dialect.MakeDatePart("month", "dt").Should().Be("toInt32(toMonth(dt))");
        Dialect.MakeDatePart("dow", "dt").Should().Be("toInt32(toDayOfWeek(dt) % 7)");
        Dialect.MakeDatePart("isodow", "dt").Should().Be("toInt32(toDayOfWeek(dt))");
        Dialect.MakeDatePart("week", "dt").Should().Be("toInt32(toISOWeek(dt))");
        Dialect.MakeDatePart("epoch", "dt").Should().Be("toFloat64(toUnixTimestamp(dt))");
        Dialect.MakeDatePart("doy", "dt").Should().Be("toInt32(toDayOfYear(dt))");
        Dialect.MakeStringAgg("somestring", "','").Should().Be("arrayStringConcat(groupArray(somestring), ',')");
        Dialect.MakeFilteredStringAgg("somestring", "','", "(id > 0)").Should().Be("arrayStringConcat(groupArrayIf(somestring, (id > 0)), ',')");
    }

    /// <summary>
    /// The narrow <c>date_diff</c> renderer casts ClickHouse's native <c>Int64</c> down to the declared
    /// <c>int?</c> result, while <c>date_diff_big</c> keeps the native width and must never inherit the
    /// narrowing (issue #255).
    /// </summary>
    [Theory]
    [InlineData("microseconds", "microsecond")]
    [InlineData("milliseconds", "millisecond")]
    [InlineData("second", "second")]
    [InlineData("minute", "minute")]
    [InlineData("hour", "hour")]
    [InlineData("day", "day")]
    [InlineData("week", "week")]
    [InlineData("month", "month")]
    [InlineData("quarter", "quarter")]
    [InlineData("year", "year")]
    public void MakeDateDiff_ShouldNarrowOnlyTheThirtyTwoBitForm(string field, string unit)
    {
        Dialect.MakeDateDiff(field, "a", "b").Should().Be($"toInt32(dateDiff('{unit}', a, b))");
        Dialect.MakeDateDiffBig(field, "a", "b").Should().Be($"dateDiff('{unit}', a, b)");
        Dialect.MakeDateDiffBig(field, "a", "b").Should().NotContain("toInt32");
    }

    [Fact]
    public void MakeDateDiff_ShouldPreserveArgumentRendering()
    {
        // Zero span, a positive span and a negative span share the same renderer: both operands are
        // spliced verbatim, so nulls, composed expressions and signed spans are untouched by the cast.
        Dialect.MakeDateDiff("second", "dt", "dt").Should().Be("toInt32(dateDiff('second', dt, dt))");
        Dialect.MakeDateDiff("second", "null", "dt").Should().Be("toInt32(dateDiff('second', null, dt))");
        Dialect.MakeDateDiffBig("second", "null", "dt").Should().Be("dateDiff('second', null, dt)");
        Dialect.MakeDateDiffBig("second", "dt", "null").Should().Be("dateDiff('second', dt, null)");
    }

    [Theory]
    [InlineData("decade")]
    [InlineData("century")]
    [InlineData("millennium")]
    public void DateDiff_WithUnsupportedField_ShouldBeRejectedByTheCapabilityGuard(string field)
    {
        Dialect.SupportsDateDiffField(field).Should().BeFalse();
        Dialect.SupportsDateDiffField("day").Should().BeTrue();
    }

    [Fact]
    public void MakeDateConversion_ShouldMapToClickHouseNames()
    {
        Dialect.DateConversion.Should().NotBeNull();

        Dialect.DateConversion!.Render("to_date", ["s"]).Should().Be("toDate(s)");
        Dialect.DateConversion!.Render("to_date_time", ["s"]).Should().Be("toDateTime(s)");
        Dialect.DateConversion!.Render("to_date32", ["s"]).Should().Be("toDate32(s)");
        Dialect.DateConversion!.Render("to_start_of_year", ["dt"]).Should().Be("toStartOfYear(dt)");
        Dialect.DateConversion!.Render("to_start_of_month", ["dt"]).Should().Be("toStartOfMonth(dt)");
        Dialect.DateConversion!.Render("to_start_of_week", ["dt"]).Should().Be("toStartOfWeek(dt)");
        Dialect.DateConversion!.Render("to_monday", ["dt"]).Should().Be("toMonday(dt)");
        Dialect.DateConversion!.Render("to_yyyymm", ["dt"]).Should().Be("toInt32(toYYYYMM(dt))");
        Dialect.DateConversion!.Render("to_yyyymmdd", ["dt"]).Should().Be("toInt32(toYYYYMMDD(dt))");
        Dialect.DateConversion!.Render("to_day_of_week", ["dt"]).Should().Be("toInt32(toDayOfWeek(dt))");
        Dialect.DateConversion!.Render("to_unix_timestamp", ["dt"]).Should().Be("toInt64(toUnixTimestamp(dt))");
    }

    [Theory]
    [InlineData("decade")]
    [InlineData("century")]
    [InlineData("millennium")]
    public void DateTrunc_WithUnsupportedField_ShouldThrow(string field)
    {
        Action act = () => Dialect.MakeDateTrunc(field, "dt");

        act.Should().Throw<NotSupportedException>();
    }

    [Theory]
    [InlineData(typeof(int), "Int32")]
    [InlineData(typeof(uint), "UInt32")]
    [InlineData(typeof(long), "Int64")]
    [InlineData(typeof(double), "Float64")]
    [InlineData(typeof(decimal), "Decimal(38, 10)")]
    public void MakeTypeName_ShouldUseClickHouseNames(Type type, string expected)
    {
        Dialect.MakeTypeName(type).Should().Be(expected);
    }

    [Fact]
    public void CteHooks_ShouldOmitRecursiveKeyword()
    {
        Dialect.MakeWith(true).Should().Be("with ");
        Dialect.MakeWith(false).Should().Be("with ");
        Dialect.MakeMaxRecursion(50).Should().BeNull();
    }

    [Fact]
    public void Paging_WithOffsetOnly_ShouldUseMaximumLimit()
    {
        var sb = new StringBuilder();

        Dialect.MakePage(new Paging { Offset = 10 }, sb);

        sb.ToString().Should().Be("limit 18446744073709551615 offset 10");
    }

    [Fact]
    public void CapabilityFlags_ShouldMatchClickHouse()
    {
        Dialect.RequireSubqueryAlias.Should().BeTrue();
        Dialect.SupportsRightFullJoin.Should().BeTrue();
        Dialect.SupportsIntersectExceptAll.Should().BeTrue();
        Dialect.SupportsSequentialAccess.Should().BeFalse();
        Dialect.SupportsSavepoints.Should().BeFalse();
        Dialect.SupportsApply.Should().BeFalse();
        Dialect.SupportsQueryHints.Should().BeFalse();
        Dialect.SupportsDateTrunc.Should().BeTrue();
        Dialect.SupportsDateArithmetic.Should().BeTrue();
        Dialect.DateConversion.Should().NotBeNull();
        Dialect.SupportsStringAgg.Should().BeTrue();
        Dialect.SupportsArrayAgg.Should().BeFalse();
        Dialect.StringSplit.Should().NotBeNull();
        Dialect.SupportsBitAggregates.Should().BeTrue();
        Dialect.SupportsStatisticalAggregates.Should().BeTrue();
        Dialect.SupportsRegressionAggregates.Should().BeFalse();
        Dialect.SupportsArgMinMax.Should().BeTrue();
        Dialect.AggregateFilterStyle.Should().Be(AggregateFilterStyle.IfCombinator);
        Dialect.UniqAggregates.Should().NotBeNull();
        Dialect.QuantileAggregates.Should().NotBeNull();
        Dialect.SupportsAnyLastAggregate.Should().BeTrue();
        Dialect.SupportsAnyValueAggregate.Should().BeTrue();
        Dialect.SupportsPercentileWindow.Should().BeFalse();
        Dialect.SupportsPercentRankCumeDist.Should().BeTrue();
        Dialect.SupportsInFrameWindowFunctions.Should().BeTrue();
        Dialect.MultiIf.Should().NotBeNull();
        Dialect.SupportsJsonExtract.Should().BeTrue();
        Dialect.SupportsDictionaries.Should().BeTrue();
        Dialect.SupportsGroupByWithTotals.Should().BeTrue();
        Dialect.SupportsGlobalPredicates.Should().BeTrue();
        Dialect.LimitBy.Should().NotBeNull();
        Dialect.SupportsFinal.Should().BeTrue();
        Dialect.SupportsSample.Should().BeTrue();
        Dialect.SupportsPreWhere.Should().BeTrue();
        Dialect.SupportsSettings.Should().BeTrue();
    }

    [Fact]
    public void SessionInfoHooks_ShouldUseClickHouseForms()
    {
        Dialect.SessionInfoFunctions.Should().NotBeNull();
        Dialect.SessionInfoFunctions!.Supports("current_user").Should().BeTrue();
        Dialect.SessionInfoFunctions!.Supports("current_database").Should().BeTrue();
        Dialect.SessionInfoFunctions!.Supports("version").Should().BeTrue();
        Dialect.SessionInfoFunctions!.Supports("session_user").Should().BeFalse();
        Dialect.SessionInfoFunctions!.Supports("current_schema").Should().BeFalse();
        Dialect.SessionInfoFunctions!.Render("current_user").Should().Be("currentUser()");
        Dialect.SessionInfoFunctions!.Render("current_database").Should().Be("currentDatabase()");
        Dialect.SessionInfoFunctions!.Render("version").Should().Be("version()");
    }

    [Fact]
    public void UuidHooks_ShouldUseClickHouseForms()
    {
        Dialect.UuidGenerators.Should().NotBeNull();
        Dialect.UuidGenerators!.Supports("gen_random_uuid").Should().BeTrue();
        Dialect.UuidGenerators!.Supports("uuidv7").Should().BeTrue();
        Dialect.UuidGenerators!.Render("gen_random_uuid").Should().Be("generateUUIDv4()");
        Dialect.UuidGenerators!.Render("uuidv7").Should().Be("generateUUIDv7()");
    }

    [Fact]
    public void MakeArrayResult_TupleElement_ShouldRenderTupleWithoutNullableWrapperOrClrArity()
    {
        // reference tuple element
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(Tuple<int, string>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");

        // value tuple element
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof((int, string)[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");

        // nested tuple with a nullable value field
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(Tuple<Tuple<int?, string>, (long, (byte, byte?))>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Tuple(Nullable(Int32), String), Tuple(Int64, Tuple(UInt8, Nullable(UInt8))))))");

        // non-tuple guard: string array rendering is unchanged
        Dialect.MakeArrayResult("group_array", "groupArray(s)", typeof(string[]))
            .Should().Be("cast(groupArray(s) as Array(Nullable(String)))");
    }

    [Fact]
    public void MakeArrayResult_GroupArrayRetentionTuple_ShouldUseWellFormedClickHouseTupleType()
    {
        var sql = Dialect.MakeArrayResult(
            "group_array",
            "groupArray(tuple(week, retention))",
            typeof(Tuple<byte, double>[]));

        sql.Should().Be("cast(groupArray(tuple(week, retention)) as Array(Tuple(UInt8, Float64)))");
        sql.Should().NotContain("`");
        sql.Should().NotContain("Tuple`2");
    }

    [Fact]
    public void MakeArrayResult_NullableTupleElement_ShouldRenderTupleWithoutNullableWrapper()
    {
        // (a) nullable value-tuple element: no Nullable(...) wrapper around the tuple
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(Nullable<(int, string)>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");

        // (b) nullable fields inside the tuple still render Nullable(T)
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(Nullable<(int?, string)>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Nullable(Int32), String)))");

        // nested tuple whose nullable fields still render Nullable(T)
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(Tuple<Tuple<int?, string>, (long, (byte, byte?))>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Tuple(Nullable(Int32), String), Tuple(Int64, Tuple(UInt8, Nullable(UInt8))))))");
    }

    [Fact]
    public void MakeArrayResult_HighArityTupleElement_ShouldRenderTupleWithoutClrArity()
    {
        // (c) arity-8 / nested rest: valid Tuple(...), no Tuple`8
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof((int, int, int, int, int, int, int, int)[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, Int32, Int32, Int32, Int32, Int32, Int32, Tuple(Int32))))");
    }

    [Fact]
    public void MakeArrayResult_NonGenericITupleElement_ShouldRenderTupleWithoutNullableWrapperOrClrArity()
    {
        // non-generic reference type implementing ITuple (subclass of Tuple<int,string>)
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(NonGenericTuple[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");
    }

    [Fact]
    public void MakeArrayResult_TaggedTupleElement_ShouldResolveBaseTupleComponents()
    {
        // generic ITuple subclass whose own generic parameter list is NOT the component list:
        // TaggedTuple<long> : Tuple<int, string> must render the base tuple's components.
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(TaggedTuple<long>[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");

        // standalone (non-array) rendering via the shared tuple-aware renderer.
        ClickHouseDialect.TypeName(ClickHouseDialect.Instance, typeof(TaggedTuple<long>))
            .Should().Be("Tuple(Int32, String)");
    }

    [Fact]
    public void TypeName_TaggedTuple_ShouldResolveBaseTupleComponents()
    {
        ClickHouseDialect.TypeName(ClickHouseDialect.Instance, typeof(TaggedTuple<int>))
            .Should().Be("Tuple(Int32, String)");
    }

    [Fact]
    public void MakeArrayResult_CustomItupleWithItems_ShouldResolveFromItemMembers()
    {
        // custom ITuple (not inheriting Tuple/ValueTuple) exposing Item1..ItemN.
        Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(CustomItemTuple[]))
            .Should().Be("cast(groupArray(t) as Array(Tuple(Int32, String)))");

        ClickHouseDialect.TypeName(ClickHouseDialect.Instance, typeof(CustomItemTuple))
            .Should().Be("Tuple(Int32, String)");
    }

    [Fact]
    public void MakeArrayResult_BareItuple_ShouldThrowNotSupportedException()
    {
        var act = () => Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(System.Runtime.CompilerServices.ITuple[]));
        act.Should().Throw<NotSupportedException>();

        var act2 = () => ClickHouseDialect.TypeName(ClickHouseDialect.Instance, typeof(System.Runtime.CompilerServices.ITuple));
        act2.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void MakeArrayResult_EmptyItuple_ShouldThrowNotSupportedException()
    {
        var act = () => Dialect.MakeArrayResult("group_array", "groupArray(t)", typeof(EmptyItuple[]));
        act.Should().Throw<NotSupportedException>();

        var act2 = () => ClickHouseDialect.TypeName(ClickHouseDialect.Instance, typeof(EmptyItuple));
        act2.Should().Throw<NotSupportedException>();
    }

    private sealed class NonGenericTuple : Tuple<int, string>
    {
        public NonGenericTuple(int item1, string item2) : base(item1, item2) { }
    }

    private sealed class TaggedTuple<T> : Tuple<int, string>
    {
        public T Tag { get; }
        public TaggedTuple(int item1, string item2, T tag) : base(item1, item2) { Tag = tag; }
    }

    private sealed class CustomItemTuple : System.Runtime.CompilerServices.ITuple
    {
        public int Item1 { get; }
        public string Item2 { get; } = string.Empty;
        public int Length => 2;
        public object? this[int index] => index == 0 ? Item1 : Item2;
    }

    private sealed class EmptyItuple : System.Runtime.CompilerServices.ITuple
    {
        public int Length => 0;
        public object? this[int index] => throw new IndexOutOfRangeException();
    }
}
