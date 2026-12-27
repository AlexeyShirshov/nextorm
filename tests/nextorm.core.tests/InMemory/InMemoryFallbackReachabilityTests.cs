using System.Collections;
using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// #559 B-04 reachability measurement for IR fallback sites: each public input is
/// executed once and the TOTAL fallback-counter delta across every site must be
/// zero on the standard IR route (results asserted independently). A nonzero
/// delta names the firing site(s) via the snapshot dump in the failure message.
/// </summary>
public class InMemoryFallbackReachabilityTests
{
    private readonly InMemoryRepository _sut;

    public InMemoryFallbackReachabilityTests(InMemoryRepository sut)
    {
        _sut = sut;
        _sut.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        });
        InMemoryIrFallbackCounters.Reset();
    }

    private static long TotalFallbacks()
    {
        var field = typeof(InMemoryIrFallbackCounters).GetField("Counts", BindingFlags.Static | BindingFlags.NonPublic)!;
        var dict = (IDictionary)field.GetValue(null)!;
        long total = 0;
        foreach (DictionaryEntry entry in dict)
        {
            total += (long)entry.Value!;
        }
        return total;
    }

    private static string DumpFallbacks()
    {
        var field = typeof(InMemoryIrFallbackCounters).GetField("Counts", BindingFlags.Static | BindingFlags.NonPublic)!;
        var dict = (IDictionary)field.GetValue(null)!;
        var parts = new List<string>();
        foreach (DictionaryEntry entry in dict)
            parts.Add($"{entry.Key}={entry.Value}");
        return string.Join(",", parts);
    }

    private static void Obs(string line) => Console.Out.WriteLine(line);

    private void AssertIrRoute(string label)
    {
        var total = TotalFallbacks();
        total.Should().Be(0, $"{label} must run the standard IR route without any legacy fallback (sites: {DumpFallbacks()})");
    }

    [Fact]
    public void ProjectAndFilter_StayOnIrRoute()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id > 0 && x.Id < 3)
            .Select(x => new { x.Id, D = x.Id * 2 + 1 })
            .ToList();
        r.Should().Equal(new { Id = 1, D = 3 }, new { Id = 2, D = 5 });
        AssertIrRoute("project/filter");
    }

    [Fact]
    public void GroupAndAggregate_StayOnIrRoute()
    {
        var grouped = _sut.SimpleEntity
            .GroupBy(e => e.Id % 2)
            .Select(e => new { Parity = e.Id % 2, Count = SqlFunctions.Sql.count(), Total = SqlFunctions.Sql.sum(e.Id) })
            .ToList();
        grouped.Should().HaveCount(2);

        _sut.SimpleEntity.Sum(x => x.Id).Should().Be(6);
        _sut.SimpleEntity.Min(x => x.Id).Should().Be(1);
        _sut.SimpleEntity.Max(x => x.Id).Should().Be(3);
        AssertIrRoute("group/aggregate");
    }

    [Fact]
    public void Join_AndLinqSource_StayOnIrRoute()
    {
        var outer = _sut.DataProvider.From<JoinOuter>();
        outer.WithData(new[] { new JoinOuter { Id = 1 }, new JoinOuter { Id = 2 } });
        var inner = _sut.DataProvider.From<JoinInner>();
        inner.WithData(new[]
        {
            new JoinInner { OuterId = 1, Name = "keep" },
            new JoinInner { OuterId = 1, Name = "exclude" },
        });

        var native = outer.AsQueryable().Join(inner.AsQueryable(),
            row => row.Id, row => row.OuterId, (row, match) => new { row.Id, match.Name });
        native.ToArray().Should().HaveCount(2);

        _sut.SimpleEntity.AsQueryable().Where(x => x.Id > 1).Select(x => x.Id).ToList()
            .Should().Equal(2, 3);
        AssertIrRoute("join/linqsrc");
    }

    [Fact]
    public void NativeJoin_AppliesRightOperandFilter()
    {
        var outer = _sut.DataProvider.From<JoinOuter>();
        outer.WithData(new[] { new JoinOuter { Id = 1 }, new JoinOuter { Id = 2 } });
        var inner = _sut.DataProvider.From<JoinInner>();
        inner.WithData(new[]
        {
            new JoinInner { OuterId = 1, Name = "keep" },
            new JoinInner { OuterId = 1, Name = "exclude" },
        });
        var excluded = "exclude";
        var query = outer.AsQueryable().Join(inner.AsQueryable().Where(row => row.Name != excluded),
            left => left.Id, right => right.OuterId, (left, right) => new { left.Id, right.Name });

        query.ToArray().Should().Equal(new { Id = 1, Name = "keep" });
        excluded = "keep";
        query.ToArray().Should().Equal(new { Id = 1, Name = "exclude" });
    }

    [Fact]
    public void Sort_StayOnIrRoute()
    {
        _sut.SimpleEntity.OrderBy(x => x.Id % 2).ThenByDescending(x => x.Id)
            .Select(x => x.Id).ToList().Should().Equal(2, 3, 1);
        AssertIrRoute("sort");
    }

    [Fact]
    public void CorrelatedSubquery_StayOnIrRoute()
    {
        var r = _sut.SimpleEntity
            .Where(row => row.Id == _sut.SimpleEntity.Where(inner => inner.Id == row.Id).Select(inner => inner.Id).First())
            .Select(x => x.Id)
            .ToList();
        r.Should().Equal(1, 2, 3);
        AssertIrRoute("correlated");
    }

    [Fact]
    public void ScalarFunctions_StayOnIrRoute()
    {
        var r = _sut.SimpleEntity
            .Select(it => new { L = SqlFunctions.Sql.left("abcdef", 2), P = SqlFunctions.Sql.lpad("7", 3, "0") })
            .ToList();
        r.Should().OnlyContain(x => x.L == "ab" && x.P == "007");
        AssertIrRoute("sqlfunction");
    }

    [Fact]
    public void EagerAndCollectionSlot_StayOnIrRoute()
    {
        var parents = _sut.DataProvider.From<ReachParent>();
        parents.WithData(new[]
        {
            new ReachParent { Id = 1 },
            new ReachParent { Id = 2 },
        });
        var children = _sut.DataProvider.From<ReachChild>();
        children.WithData(new[]
        {
            new ReachChild { Id = 10, ParentId = 1 },
            new ReachChild { Id = 11, ParentId = 1 },
            new ReachChild { Id = 12, ParentId = 2 },
        });

        var r = parents.LoadWith(p => p.Children, c => c.From<ReachChild>(), p => p.Id, c => c.ParentId)
            .OrderBy(p => p.Id).ToList();
        r.Should().HaveCount(2);
        r[0].Children.Should().HaveCount(2);
        r[1].Children.Should().HaveCount(1);
        AssertIrRoute("eager/collectionslot");
    }

    [Fact]
    public void JoinInto_StayOnIrRoute()
    {
        var parents = _sut.DataProvider.From<ReachParent>(b => b.HasMany(p => p.Children, c => c.ParentId));
        parents.WithData(new[] { new ReachParent { Id = 1 }, new ReachParent { Id = 2 } });
        var children = _sut.DataProvider.From<ReachChild>();
        children.WithData(new[]
        {
            new ReachChild { Id = 10, ParentId = 1 },
            new ReachChild { Id = 12, ParentId = 2 },
        });

        var r = parents.JoinInto(children, (p, c) => p.Id == c.ParentId, p => p.Children).ToList();
        r.Should().HaveCount(2);
        AssertIrRoute("joininto");
    }

    // #559 B-04 round 2: decoder-gap shapes (MemberInit / ListInit / Invoke) and
    // fluent Having reachability measured against the total fallback delta.
    [Fact]
    public void MemberInitProjection_Reachability()
    {
        var r = _sut.SimpleEntity
            .Select(x => new ReachParent { Id = x.Id * 10 })
            .ToList();
        r.Select(p => p.Id).Should().Equal(10, 20, 30);
        AssertIrRoute("memberinit-project");
    }

    [Fact]
    public void ListInitProjection_Reachability()
    {
        var r = _sut.SimpleEntity
            .Select(x => new Reachbox { Values = new List<int> { x.Id, x.Id + 10 } })
            .ToList();
        r.Select(b => string.Join(",", b.Values)).Should().Equal("1,11", "2,12", "3,13");
        AssertIrRoute("listinit-project");
    }

    [Fact]
    public void InvokeDelegateProjection_Reachability()
    {
        Func<int, int> doubler = v => v * 2;
        var r = _sut.SimpleEntity.Select(x => doubler(x.Id)).ToList();
        r.Should().Equal(2, 4, 6);
        AssertIrRoute("invoke-project");
    }

    [Fact]
    public void GroupHaving_Fluent_Reachability()
    {
        var r = _sut.SimpleEntity
            .GroupBy(e => e.Id % 2)
            .Having(e => SqlFunctions.Sql.count() > 1)
            .Select(e => new { Parity = e.Id % 2, Count = SqlFunctions.Sql.count() })
            .ToList();
        r.Should().ContainSingle().Which.Parity.Should().Be(1);
        AssertIrRoute("group-having");
    }

    [Fact]
    public void UserMethodProjectFilter_Reachability()
    {
        var r = _sut.SimpleEntity
            .Where(x => ReachMath.IsBig(x.Id))
            .Select(x => ReachMath.Double(x.Id))
            .ToList();
        r.Should().Equal(4, 6);
        AssertIrRoute("user-method");
    }

    private static class ReachMath
    {
        public static bool IsBig(int v) => v > 1;
        public static int Double(int v) => v * 2;
    }

    private sealed class Reachbox
    {
        public List<int> Values { get; set; } = [];
    }

    [Fact]
    public void DateAndLikeFunctions_StayOnIrRoute()
    {
        var when = new DateTime(2024, 3, 15, 13, 45, 30);
        var r = _sut.SimpleEntity
            .Select(it => new
            {
                TruncMonth = SqlFunctions.Sql.date_trunc("month", when),
                TruncYear = SqlFunctions.Sql.date_trunc("year", when),
                Added = SqlFunctions.Sql.date_add("day", 2, when),
                DiffDays = SqlFunctions.Sql.date_diff("day", new DateTime(2024, 3, 10), when),
                Eom = SqlFunctions.Sql.end_of_month(when),
                FromParts = SqlFunctions.Sql.date_from_parts(2025, 1, 31),
                Year = SqlFunctions.Sql.extract("year", when),
                Month = SqlFunctions.Sql.extract("month", when),
                Part = SqlFunctions.Sql.date_part("hour", when),
                Like = SqlFunctions.Sql.like("hello", "h%o"),
                NotLike = SqlFunctions.Sql.like("hello", "h%z")
            })
            .ToList();
        r.Should().OnlyContain(x =>
            x.TruncMonth == new DateTime(2024, 3, 1)
            && x.TruncYear == new DateTime(2024, 1, 1)
            && x.Added == when.AddDays(2)
            && x.DiffDays == 5
            && x.Eom == new DateTime(2024, 3, 31, 23, 59, 59)
            && x.FromParts == new DateTime(2025, 1, 31)
            && x.Year == 2024 && x.Month == 3 && x.Part == 13
            && x.Like && !x.NotLike);
        AssertIrRoute("date/like functions");
    }

    // #559 B-04 round 4 corrective oracle (ESCALATE msg1/msg2): proven session/UUID
    // markers must refuse contractually (NotSupportedException, no sqlfunction counter
    // entry), including through the non-null SqlFunctions.Postgres receiver; portable
    // binary / inet / connection stay contractual refusals.
    [Fact]
    public void ScalarMarkers_ContractualRefusals()
    {
        var before = TotalFallbacks();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.current_user()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.gen_random_uuid()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.version()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.session_user()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.current_schema()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.current_database()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.uuidv7()).First())
            .Should().Throw<NotSupportedException>();
        // Inherited Common marker through the non-null Postgres receiver: must still
        // refuse explicitly, not silently return the marker default.
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Postgres.current_user()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.base64_encode(new byte[] { 1, 2, 3 })).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.inet_client_addr()).First())
            .Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Sql.connection_id()).First())
            .Should().Throw<NotSupportedException>();
        (TotalFallbacks() - before).Should().Be(0,
            "contractual refusals happen in the resolver, before any sqlfunction fallback invoke");
        Obs($"MARKERFIX totalFallbackDelta={TotalFallbacks() - before} sites={DumpFallbacks()}");
    }

    // #559 B-04 round 4 (ESCALATE msg2/msg3): Parameter<T> literal index rides the
    // standard ReadPositional route; non-literal index must bind the current invocation
    // value (or refuse explicitly) — never a silent default(T). Column<T> keeps its
    // explicit contractual refusal from the marker body.
    [Fact]
    public void ParameterAndColumn_Disposition()
    {
        // Literal index (canonical Where placeholder shape, cf. Feature627): the decoded
        // PositionalParameter rides ReadPositional with the invocation values.
        var literalCmd = _sut.SimpleEntity.AsQueryable()
            .Where(it => it.Id > SqlFunctions.Parameter<int>(0)).Select(it => it.Id).ToQueryCommand();
        literalCmd.ToList(new object?[] { 1 }).Should().Equal(new[] { 2, 3 });

        // Non-literal index: public reachability established (captured variable reaches
        // the interpreter as an ordinary Call, IrOperationDecoder.cs:543-570); the SQL
        // translator contract refuses a non-constant index (NormSqlTranslator.cs:163-164),
        // so InMemory refuses explicitly too — never a silent default(T).
        var idx = 0;
        FluentActions.Invoking(() => _sut.SimpleEntity.AsQueryable()
                .Where(it => it.Id > SqlFunctions.Parameter<int>(idx)).Select(it => it.Id).ToQueryCommand()
                .ToList(new object?[] { 1 }))
            .Should().Throw<NotSupportedException>(
                "a non-constant Parameter index has no positional-parameter contract and must not silently materialize default(T)");

        FluentActions.Invoking(() => _sut.SimpleEntity.Select(it => SqlFunctions.Column<int>(it, "Id")).ToList())
            .Should().Throw<NotSupportedException>("Column<T> has an explicit contractual refusal in its body");
        AssertIrRoute("parameter/column");
    }

    [Fact]
    public void MemberInitListBinding_RefusesDuringPreparation()
    {
        var before = TotalFallbacks();
        FluentActions.Invoking(() => _sut.SimpleEntity
                .Select(x => new Reachbox { Values = { x.Id, x.Id + 10 } }).ToList())
            .Should().ThrowExactly<NotSupportedException>().WithMessage("*ListBinding*Values*");
        (TotalFallbacks() - before).Should().Be(0);
    }

    [Fact]
    public void MemberInitMemberBinding_RefusesDuringPreparation()
    {
        var before = TotalFallbacks();
        FluentActions.Invoking(() => _sut.SimpleEntity
                .Select(x => new ReachOuter { Inner = { X = x.Id * 3 } }).ToList())
            .Should().ThrowExactly<NotSupportedException>().WithMessage("*MemberBinding*Inner*");
        (TotalFallbacks() - before).Should().Be(0);
    }

    [Theory]
    [InlineData(41)]
    [InlineData(73)]
    public void PositionalProjection_UsesCurrentInvocationOnPreparedPlan(int value)
    {
        var context = (InMemoryDataContext)_sut.DataProvider;
        var command = _sut.SimpleEntity.AsQueryable()
            .Select(_ => SqlFunctions.Parameter<int>(0)).ToQueryCommand();
        var prepared = context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        context.ToList(prepared, new object[] { value }).Should().Equal(value, value, value);
        context.ToList(prepared, new object[] { value + 10 }).Should().Equal(value + 10, value + 10, value + 10);

        var hit = context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        hit.Should().BeSameAs(prepared);
        context.ToList(hit, new object[] { value + 20 }).Should().Equal(value + 20, value + 20, value + 20);
        var uncached = context.GetPreparedQueryCommand(command, false, false, CancellationToken.None);
        uncached.Should().NotBeSameAs(prepared);
        context.ToList(uncached, new object[] { value + 30 }).Should().Equal(value + 30, value + 30, value + 30);
        AssertIrRoute("positional projection");
    }

    [Fact]
    public void PositionalProjection_PreservesNullableValue()
    {
        var context = (InMemoryDataContext)_sut.DataProvider;
        var command = _sut.SimpleEntity.AsQueryable()
            .Select(_ => SqlFunctions.Parameter<int?>(0)).ToQueryCommand();
        var prepared = context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        context.ToList(prepared, new object?[] { null }).Should().Equal(new int?[] { null, null, null });
        context.ToList(prepared, new object?[] { 41 }).Should().Equal(new int?[] { 41, 41, 41 });
    }

    private sealed class ReachOuter
    {
        public ReachInner Inner { get; } = new();
    }

    private sealed class ReachInner
    {
        public int X { get; set; }
    }

    private sealed class ReachParent
    {
        public int Id { get; set; }
        public List<ReachChild> Children { get; set; } = [];
    }

    private sealed class ReachChild
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
    }
}
