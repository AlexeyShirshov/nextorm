using FluentAssertions;
using NextORM.Extensions;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class SqliteSelectGroupExpressionShapesLiveTests : ProviderTestSuite
{
    private EntityBuilder<ExtremaEntity> Extrema => _sut.DataProvider.From<ExtremaEntity>();

    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    [Fact]
    public void SelectGroup_ConditionalAndConvertedKeys_ExactGroups()
    {
        var rows = Extrema.SelectGroup(
            x => new
            {
                Category = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
                Parity = (long)(x.Id % 2),
                Rows = SqlFunctions.Sql.count(x.Id)
            }).ToList();

        rows.OrderBy(row => row.Category, StringComparer.Ordinal)
            .ThenBy(row => row.Parity)
            .Select(row => (row.Category, row.Parity, row.Rows))
            .Should().Equal(
                ("(unknown)", 0L, 1),
                ("(unknown)", 1L, 1),
                ("A", 0L, 2),
                ("A", 1L, 2),
                ("B", 0L, 2),
                ("B", 1L, 1),
                ("C", 1L, 1),
                ("D", 1L, 1));
    }

    [Fact]
    public void SelectGroupHaving_ComputedKeysAndMatchingSourceHaving_ExactGroup()
    {
        var rows = Extrema
            .Having(x =>
                (long)(x.Id % 2) == 1
                && (x.Category == null ? "(unknown)" : x.Category.ToUpper()) != "B")
            .SelectGroupHaving(
                x => new
                {
                    Category = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
                    Parity = (long)(x.Id % 2),
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => group.Category == "A" && group.Rows > 1)
            .ToList();

        rows.Select(row => (row.Category, row.Parity, row.Rows))
            .Should().Equal(("A", 1L, 2));
    }

    [Fact]
    public void SelectGroupHaving_StaticMethodCallModuloKeys_ExactGroup()
    {
        var rows = Extrema
            .Having(x => Math.Abs(x.Id % 2) == 1)
            .SelectGroupHaving(
                x => new
                {
                    Odd = Math.Abs(x.Id % 2),
                    OddAgain = Math.Abs(x.Id % 2),
                    ModThree = Math.Abs(x.Id % 3),
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => group.ModThree == 0 && group.Rows > 1)
            .ToList();

        rows.Select(row => (row.Odd, row.OddAgain, row.ModThree, row.Rows))
            .Should().Equal((1, 1, 0, 2));
    }

    [Fact]
    public void SelectGroupHaving_CoalesceKeyAndMatchingSourceHaving_ExactGroup()
    {
        var rows = Extrema
            .Having(x => (x.Score ?? 0) >= 1)
            .SelectGroupHaving(
                x => new
                {
                    Score = x.Score ?? 0,
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => group.Score > 1 && group.Rows > 1)
            .ToList();

        rows.Select(row => (row.Score, row.Rows))
            .Should().Equal((9, 2));
    }

    [Fact]
    public void SelectGroupHaving_SubstringKeys_DistinctArgumentsRepeatedKeyAndNullGroup()
    {
        var rows = Extrema
            .Having(x => x.Category == null || x.Category!.Substring(0, 2) != "b")
            .SelectGroupHaving(
                x => new
                {
                    Category = x.Category,
                    First = x.Category!.Substring(0, 1),
                    Prefix = x.Category!.Substring(0, 2),
                    FirstAgain = x.Category!.Substring(0, 1),
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => (group.First == null || group.First != "d") && group.Rows > 1)
            .ToList();

        rows.Should().HaveCount(2);

        var nullGroup = rows.Single(row => row.Category == null);
        nullGroup.First.Should().BeNull();
        nullGroup.Prefix.Should().BeNull();
        nullGroup.FirstAgain.Should().BeNull();
        nullGroup.Rows.Should().Be(2);

        var categoryA = rows.Single(row => row.Category == "a");
        (categoryA.First, categoryA.Prefix, categoryA.FirstAgain, categoryA.Rows)
            .Should().Be(("a", "a", "a", 4));
    }

    [Fact]
    public void SelectGroup_AggregateInsideNegation_ShouldInferTheHiddenGroupingKey()
    {
        var rows = Extrema.OrderBy(x => x.Id % 2)
            .SelectGroup(x => new { Value = -(SqlFunctions.Sql.count(x.Id) + x.Id % 2) })
            .ToList();

        rows.Select(row => row.Value).Should().Equal(-5, -7);
    }

    [Fact]
    public void SelectGroupHaving_AggregatesInConditionalArms_ShouldKeepTheInferredGroups()
    {
        var rows = Extrema.OrderBy(x => x.Id % 2 == 1)
            .SelectGroupHaving(
                x => new
                {
                    Value = x.Id % 2 == 1
                        ? SqlFunctions.Sql.count(x.Score)
                        : SqlFunctions.Sql.count(x.Id) + 10
                },
                result => result.Value < 10)
            .ToList();

        rows.Should().ContainSingle().Which.Value.Should().Be(3);
    }

    [Fact]
    public void SelectGroup_DuplicateVariedKeys_GroupCountMatchesUngroupedDistinct()
    {
        var grouped = Extrema.SelectGroup(x => new
        {
            Cond = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
            Cond2 = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
            Conv = (long)(x.Id % 2),
            Mod = x.Id % 2,
            ModThree = x.Id % 3,
            ModAgain = x.Id % 2,
            ScoreOrZero = x.Score ?? 0,
            CatOrLabel = x.Category ?? x.Label,
            Len = (int?)x.Category!.Length,
            Len2 = (int?)x.Category!.Length,
            Sub1 = x.Category!.Substring(0, 1),
            Sub2 = x.Category!.Substring(0, 2),
            SubShort = x.Category!.Substring(1),
            IsNullCat = x.Category == null,
            IsNullCat2 = x.Category == null,
            Rows = SqlFunctions.Sql.count(x.Id)
        }).ToList();

        var plain = Extrema.Select(x => new
        {
            Cond = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
            Cond2 = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
            Conv = (long)(x.Id % 2),
            Mod = x.Id % 2,
            ModThree = x.Id % 3,
            ModAgain = x.Id % 2,
            ScoreOrZero = x.Score ?? 0,
            CatOrLabel = x.Category ?? x.Label,
            Len = (int?)x.Category!.Length,
            Len2 = (int?)x.Category!.Length,
            Sub1 = x.Category!.Substring(0, 1),
            Sub2 = x.Category!.Substring(0, 2),
            SubShort = x.Category!.Substring(1),
            IsNullCat = x.Category == null,
            IsNullCat2 = x.Category == null
        }).ToList();

        grouped.Sum(row => row.Rows).Should().Be(11);
        grouped.Should().HaveCount(plain.Distinct().Count());
    }

    [Fact]
    public void SelectGroup_StaticAndUnaryDuplicateKeys_GroupCountMatchesUngroupedDistinct()
    {
        var grouped = Extrema.SelectGroup(x => new
        {
            AbsScore = Math.Abs(x.Score ?? 0),
            AbsScore2 = Math.Abs(x.Score ?? 0),
            NegScore = -x.Score,
            NegScore2 = -x.Score,
            NotNull = !(x.Category == null),
            Rows = SqlFunctions.Sql.count(x.Id)
        }).ToList();

        var plain = Extrema.Select(x => new
        {
            AbsScore = Math.Abs(x.Score ?? 0),
            AbsScore2 = Math.Abs(x.Score ?? 0),
            NegScore = -x.Score,
            NegScore2 = -x.Score,
            NotNull = !(x.Category == null)
        }).ToList();

        grouped.Sum(row => row.Rows).Should().Be(11);
        grouped.Should().HaveCount(plain.Distinct().Count());
    }

    [Fact]
    public void SelectGroupHaving_TypeBinaryKey_RefusesAtTranslation()
    {
        // The analyzer accepts the type-test key and the matching source HAVING, but the
        // SQL translator deliberately refuses TypeIs/TypeEqual rendering.
        var query = Extrema
            .Having(x => x.Category is string)
            .SelectGroupHaving(
                x => new { IsText = x.Category is string, Rows = SqlFunctions.Sql.count(x.Id) },
                group => group.IsText);

        FluentActions.Invoking(() => query.ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*SQL translation of type-test expressions*");
    }

    [Fact]
    public void SelectGroup_OrderByConditionalKey_ExactGroupsInOrder()
    {
        var rows = Extrema
            .OrderBy(x => x.Category == null ? "(unknown)" : x.Category.ToUpper())
            .SelectGroup(x => new
            {
                Category = x.Category == null ? "(unknown)" : x.Category.ToUpper(),
                Rows = SqlFunctions.Sql.count(x.Id)
            })
            .ToList();

        rows.Sum(row => row.Rows).Should().Be(11);
        rows.Should().HaveCount(5);
        rows[0].Category.Should().Be("(unknown)");
        rows.Select(row => row.Category).Should().Equal("(unknown)", "A", "B", "C", "D");
    }

    [Fact]
    public void SelectGroup_UnsupportedShapes_RefuseAtPreparation()
    {
        var ctx = _sut.DataProvider;
        var e = ctx.From<ExtremaEntity>();
        var token = TestContext.Current.CancellationToken;

        var identity = e.SelectGroup(x => x);
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(identity, false, true, token))
            .Should().Throw<QueryPreparationException>().WithMessage("*identity projection*");

        var nonScalar = e.SelectGroup(x => new { Whole = x });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(nonScalar, false, true, token))
            .Should().Throw<QueryPreparationException>().WithMessage("*non-scalar*");

        var listBinding = e.SelectGroup(x => new ShapeRow { Scores = { x.Id } });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(listBinding, false, true, token))
            .Should().Throw<QueryPreparationException>().WithMessage("*list/member binding*");

        var uncoveredHaving = e.Having(x => x.Label.Length > 0)
            .SelectGroup(x => new { x.Category, Rows = SqlFunctions.Sql.count(x.Id) });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(uncoveredHaving, false, true, token))
            .Should().Throw<QueryPreparationException>()
            .WithMessage("*HAVING references a row expression not covered*");

        var uncoveredOrder = e.OrderBy(x => x.Label)
            .SelectGroup(x => new { x.Category, Rows = SqlFunctions.Sql.count(x.Id) });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(uncoveredOrder, false, true, token))
            .Should().Throw<QueryPreparationException>()
            .WithMessage("*ORDER BY references a row expression not covered*");

        var window = e.SelectGroup(x => new { R = SqlFunctions.Sql.row_number().Over() });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(window, false, true, token))
            .Should().Throw<QueryPreparationException>().WithMessage("*window*");
    }

    [Fact]
    public void SelectGroup_NestedCapturedMemberKey_RefusesAtPreparation()
    {
        // #505: a grouping key that contains a nested captured member (`low.Limit`, not a
        // plain captured local) is refused at preparation with a diagnostic naming the nested
        // member, instead of failing at execution with an unbound $Limit parameter. Binding
        // the nested value to a local first (see the simple-capture fact below) keeps working.
        var low = new Threshold(5);
        var query = Extrema.Where(x => x.Score != null)
            .SelectGroup(x => new
            {
                Above = x.Score > low.Limit,
                Rows = SqlFunctions.Sql.count(x.Id)
            });

        var ctx = _sut.DataProvider;
        var token = TestContext.Current.CancellationToken;
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(query, false, true, token))
            .Should().Throw<QueryPreparationException>()
            .WithMessage("*nested captured member*Limit*");

        // Output order is irrelevant: the same nested-key expression as a later output is
        // the same authorized SelectGroup form and is refused the same way.
        var secondOutput = Extrema.Where(x => x.Score != null)
            .SelectGroup(x => new
            {
                Rows = SqlFunctions.Sql.count(x.Id),
                Above = x.Score > low.Limit
            });
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(secondOutput, false, true, token))
            .Should().Throw<QueryPreparationException>()
            .WithMessage("*nested captured member*Limit*");
    }

    [Fact]
    public void Select_NestedCapturedMember_BindsValueAndExactRows()
    {
        // #505 (505-2): the same expression in a plain projection binds the nested captured
        // member and reports the same three above-threshold rows (scores 9, 9, 7).
        var low = new Threshold(5);

        var rows = Extrema.Where(x => x.Score != null)
            .Select(x => new { Above = x.Score > low.Limit }).ToList();

        rows.Should().HaveCount(8);
        rows.Count(row => row.Above).Should().Be(3);
    }

    [Fact]
    public void SelectGroup_SimpleCapturedLocalKey_StillBindsValueAndExactGroups()
    {
        // #505 (505-2): a plain captured local in the grouping key keeps working unchanged.
        var limit = 5;

        var rows = Extrema.Where(x => x.Score != null)
            .SelectGroup(x => new
            {
                Above = x.Score > limit,
                Rows = SqlFunctions.Sql.count(x.Id)
            }).ToList();

        rows.Sum(row => row.Rows).Should().Be(8);
        rows.Where(row => row.Above).Should().ContainSingle()
            .Which.Rows.Should().Be(3, "only scores 9, 9 and 7 are above the limit 5");
        rows.Where(row => !row.Above).Should().ContainSingle()
            .Which.Rows.Should().Be(5);
    }

    [Fact]
    public void SelectGroupHaving_NestedCapturedMemberKey_BindsValueAndExactGroups()
    {
        // #505 corrective (CHECK 505-COMPAT): the preparation refusal is authorized only for
        // the reported SelectGroup form. SelectGroupHaving with the same nested captured
        // member in the inferred key worked at baseline (3 rows above the threshold) and
        // must keep working.
        var low = new Threshold(5);

        var rows = Extrema.Where(x => x.Score != null)
            .SelectGroupHaving(
                x => new
                {
                    Above = x.Score > low.Limit,
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => group.Above)
            .ToList();

        rows.Should().ContainSingle()
            .Which.Above.Should().BeTrue();
        rows[0].Rows.Should().Be(3, "only scores 9, 9 and 7 are above the limit 5");
    }

    [Fact]
    public void SelectGroup_NestedCapturedMemberInNonKeyOutput_StillBindsValue()
    {
        // #505 corrective (505-2): a nested captured member that is not part of any grouping
        // key (constant output) is never refused; it binds as in a plain projection.
        var low = new Threshold(5);

        var rows = Extrema
            .SelectGroup(x => new
            {
                x.Category,
                LimitCopy = low.Limit,
                Rows = SqlFunctions.Sql.count(x.Id)
            }).ToList();

        rows.Should().HaveCount(5);
        rows.Sum(row => row.Rows).Should().Be(11);
        rows.Should().OnlyContain(row => row.LimitCopy == 5);
    }

    [Fact]
    public void SelectGroupHaving_NestedCapturedMemberInConditionOnly_StillBindsValue()
    {
        // #505 corrective (505-2): a nested captured member used only in the HAVING
        // condition, not in the grouping key, keeps binding as before.
        var low = new Threshold(5) { MinRows = 1 };

        var rows = Extrema
            .SelectGroupHaving(
                x => new
                {
                    x.Category,
                    Rows = SqlFunctions.Sql.count(x.Id)
                },
                group => group.Rows > low.MinRows)
            .ToList();

        rows.Should().HaveCount(3);
        rows.Sum(row => row.Rows).Should().Be(9);
        rows.Should().OnlyContain(row => row.Rows > 1);
    }

    private sealed class Threshold(int limit)
    {
        public int Limit { get; set; } = limit;

        public int MinRows { get; set; }
    }

    private sealed class ShapeRow
    {
        public List<int> Scores { get; set; } = [];
    }
}
