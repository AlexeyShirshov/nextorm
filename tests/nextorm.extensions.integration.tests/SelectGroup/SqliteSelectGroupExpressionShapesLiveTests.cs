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

    private sealed class ShapeRow
    {
        public List<int> Scores { get; set; } = [];
    }
}
