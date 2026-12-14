using System.Data.Common;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using FluentAssertions;
using FluentAssertions.Execution;
using Microsoft.Data.Sqlite;
using NextORM.Extensions;
using NextORM.QueryComponents;
using NextORM.Sqlite;
using NextORM.Tests;

namespace NextORM.Integration.Tests;

[Collection("Query plan cache")]
public sealed class SqliteSelectGroupPlanOwnershipTests
{
    [Fact]
    public void NormalizedPlan_DoesNotRetainAnExternalExtremaComponent()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        Seed(connection);
        var tap = new BindingTap();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(tap));

        var (plan, liveQuery, firstComponent, firstContext) = ExecuteAcrossContexts(context);
        tap.Parameters.Should().Equal((0, "target", 2));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var assertions = new AssertionScope();
        firstComponent.IsAlive.Should().BeFalse("the normalized key must not own the external component");
        firstContext.IsAlive.Should().BeFalse("a matching command must not keep the earlier descriptor and context alive");

        var (_, warm) = Execute(context, 1);
        warm.Should().BeSameAs(plan, "the live second command can still verify descriptor equality");
        tap.Parameters.Should().Equal((0, "target", 1));
        GC.KeepAlive(liveQuery);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, QueryCommand<int> LiveQuery, WeakReference Component, WeakReference Context)
            ExecuteAcrossContexts(SqliteDataContext second)
        {
            using var firstConnection = new SqliteConnection("Data Source=:memory:");
            Seed(firstConnection);
            var firstTap = new BindingTap();
            using var first = new SqliteDataContext(firstConnection, new DataContextBuilder().AddInterceptor(firstTap));
            var (firstQuery, firstPlan) = Execute(first, 1);
            var (secondQuery, secondPlan) = Execute(second, 2);
            secondPlan.Should().BeSameAs(firstPlan, "equivalent live descriptors describe one plan");
            firstTap.Parameters.Should().Equal((0, "target", 1));
            return (firstPlan, secondQuery, new WeakReference(firstQuery.Components!.Single()), new WeakReference(first));
        }

        static (QueryCommand<int> Query, DbPreparedQueryCommand<int> Plan) Execute(SqliteDataContext ctx, int target)
        {
            var query = ctx.From<GroupRow>().WithTag("external extrema ownership")
                .Where(row => row.Id >= target).ExternalSelectWhereMin(row => row.Id, row => row.Id);
            var token = TestContext.Current.CancellationToken;
            query.PrepareCommand(token);
            query.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            var invocation = ctx.GetPreparedQueryCommand(query, false, true, token);
            invocation.ToList(ctx).Should().Equal(target);
            return (query, PreparedPlanObservation.GetPlan(invocation));
        }
    }

    [Fact]
    public void NormalizedPlan_RebindsHavingWithoutRetainingTheFirstComponent()
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        var firstTap = new BindingTap();
        var secondTap = new BindingTap();
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder().AddInterceptor(firstTap));
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder().AddInterceptor(secondTap));

        var (firstPlan, firstComponent, firstOwner) = Execute(first, 1);
        var (secondPlan, _, _) = Execute(second, 2);
        secondPlan.Should().BeSameAs(firstPlan, "captured scalar values are invocation inputs, not plan keys");
        firstTap.Parameters.Should().Equal((0, "Target", 1));
        secondTap.Parameters.Should().Equal((0, "Target", 2));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var assertions = new AssertionScope();
        firstComponent.IsAlive.Should().BeFalse("the normalized key must not own the original component");
        firstOwner.IsAlive.Should().BeFalse("the normalized key must not own the HAVING capture");
        GC.KeepAlive(firstPlan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Component, WeakReference Owner) Execute(
            SqliteDataContext context, int target)
        {
            var owner = new HavingOwner(target);
            var command = context.From<GroupRow>()
                .WithTag("normalized select group ownership")
                .SelectGroupHaving(row => row.Id, id => id == owner.Target);
            var token = TestContext.Current.CancellationToken;
            // Every fresh command prepares once; its prepared IR is then matched to the retained plan.
            command.PrepareCommand(token);
            command.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            var invocation = context.GetPreparedQueryCommand(command, false, true, token);
            invocation.ToList(context).Should().Equal(target);
            return (PreparedPlanObservation.GetPlan(invocation), new WeakReference(command.Components!.Single()),
                new WeakReference(owner));
        }
    }

    [Fact]
    public void RawRecipe_ReusesGroupingWithoutRetainingTheFirstComponent()
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder());
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder());

        var (firstPlan, firstComponent, _) = Execute(first);
        var (secondPlan, _, keptFreshComponent) = Execute(second);
        secondPlan.Should().BeSameAs(firstPlan,
            "the second fresh command prepares once and its equivalent IR matches the same retained plan");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var assertions = new AssertionScope();
        firstComponent.IsAlive.Should().BeFalse("neither the retained IR shape nor the shared plan should own the first component");
        keptFreshComponent.Should().BeTrue("preparation must preserve the current command's live component");
        GC.KeepAlive(firstPlan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Component, bool KeptOwnComponent) Execute(SqliteDataContext context)
        {
            var command = context.From<GroupRow>()
                .WithTag("raw select group ownership")
                .SelectGroupHaving(row => row.Id, id => id > 1);
            var component = command.Components!.Single();
            var token = TestContext.Current.CancellationToken;
            command.PrepareCommand(token);
            command.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            var invocation = context.GetPreparedQueryCommand(command, false, true, token);
            invocation.ToList(context).Should().Equal(2);
            return (PreparedPlanObservation.GetPlan(invocation), new WeakReference(component),
                ReferenceEquals(command.Components!.Single(), component));
        }
    }

    [Fact]
    public void RawRecipe_DoesNotRetainTheUnusedGroupingProjection()
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder());
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder());

        var (firstPlan, owner) = Execute(first);
        var (secondPlan, _) = Execute(second);
        secondPlan.Should().BeSameAs(firstPlan,
            "the second fresh command prepares once and its equivalent IR matches the same retained plan");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        owner.IsAlive.Should().BeFalse("the component's fallback selector is unused when the command supplies a projection, so the retained IR and plan must not own its capture");
        GC.KeepAlive(firstPlan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Owner) Execute(SqliteDataContext context)
        {
            var owner = new HavingOwner(100);
            Expression<Func<GroupRow, int>> fallback = row => row.Id + owner.Target;
            var command = context.From<GroupRow>().WithTag("unused grouping projection")
                .WithComponent(new SelectGroupComponent<GroupRow>(fallback)).Select(row => row.Id);
            var token = TestContext.Current.CancellationToken;
            command.PrepareCommand(token);
            command.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            var invocation = context.GetPreparedQueryCommand(command, false, true, token);
            invocation.ToList(context).Should().BeEquivalentTo(new[] { 1, 2 });
            return (PreparedPlanObservation.GetPlan(invocation), new WeakReference(owner));
        }
    }

    [Fact]
    public void RawRecipe_RebindsHavingWithoutRetainingItsCapture()
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        var firstTap = new BindingTap();
        var secondTap = new BindingTap();
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder().AddInterceptor(firstTap));
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder().AddInterceptor(secondTap));

        var (plan, capture) = Warm(first, second);
        firstTap.Parameters.Should().Equal((0, "Target", 1));
        secondTap.Parameters.Should().Equal((0, "Target", 2));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        capture.IsAlive.Should().BeFalse("neither the retained IR selector shape nor the shared plan should own the HAVING capture");
        GC.KeepAlive(plan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Capture) Warm(SqliteDataContext first, SqliteDataContext second)
        {
            var owner = new HavingOwner(1);
            var token = TestContext.Current.CancellationToken;
            QueryCommand<int> Build(SqliteDataContext context) => context.From<GroupRow>()
                .WithTag("captured raw select group ownership")
                .SelectGroupHaving(row => row.Id, id => id == owner.Target);

            var coldCmd = Build(first);
            coldCmd.PrepareCommand(token);
            coldCmd.IsPrepared.Should().BeTrue("the cold fresh command prepares once before plan matching");
            var cold = first.GetPreparedQueryCommand(coldCmd, false, true, token);
            cold.ToList(first).Should().Equal(1);
            owner.Target = 2;
            var warmCmd = Build(second);
            warmCmd.PrepareCommand(token);
            warmCmd.IsPrepared.Should().BeTrue("the warm fresh command prepares once before plan matching");
            var warm = second.GetPreparedQueryCommand(warmCmd, false, true, token);
            warm.ToList(second).Should().Equal(2);
            var plan = PreparedPlanObservation.GetPlan(cold);
            PreparedPlanObservation.GetPlan(warm).Should().BeSameAs(plan);
            return (plan, new WeakReference(owner));
        }
    }

    [Fact]
    public void RawRecipe_ReusesUnionWithoutRetainingTheFirstOperandsComponent()
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder());
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder());

        var (firstPlan, firstComponent, _) = Execute(first);
        var (secondPlan, _, keptFreshComponent) = Execute(second);
        secondPlan.Should().BeSameAs(firstPlan,
            "the second fresh command prepares once and its equivalent IR matches the same retained plan");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var assertions = new AssertionScope();
        firstComponent.IsAlive.Should().BeFalse("the retained IR plan must not own the first operand's component");
        keptFreshComponent.Should().BeTrue("preparation must preserve the component of the current operand");
        GC.KeepAlive(firstPlan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Component, bool KeptOwnComponent) Execute(SqliteDataContext context)
        {
            var right = context.From<GroupRow>().SelectGroupHaving(row => row.Id, id => id > 1);
            var component = right.Components!.Single();
            var command = context.From<GroupRow>()
                .WithTag("raw union grouping ownership")
                .Where(row => row.Id == 1)
                .Select(row => row.Id)
                .UnionAll(right);
            var token = TestContext.Current.CancellationToken;
            command.PrepareCommand(token);
            command.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            right.IsPrepared.Should().BeTrue("the nested operand command prepares as part of the fresh command");
            var invocation = context.GetPreparedQueryCommand(command, false, true, token);
            invocation.ToList(context).Should().BeEquivalentTo(new[] { 1, 2 });
            return (PreparedPlanObservation.GetPlan(invocation), new WeakReference(component),
                ReferenceEquals(command.UnionQuery!.Components!.Single(), component));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RawRecipe_ReusesCteWithoutRetainingTheFirstBodyComponent(bool withSibling)
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder());
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder());

        var (firstPlan, firstComponent, _) = Execute(first, withSibling);
        var (secondPlan, _, keptFreshComponent) = Execute(second, withSibling);
        secondPlan.Should().BeSameAs(firstPlan,
            "the second fresh command prepares once and its equivalent IR matches the same retained plan");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var assertions = new AssertionScope();
        firstComponent.IsAlive.Should().BeFalse("the retained IR plan must not own the first definition's component");
        keptFreshComponent.Should().BeTrue("preparation must preserve the component of the current CTE body");
        GC.KeepAlive(firstPlan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Component, bool KeptOwnComponent) Execute(
            SqliteDataContext context, bool withSibling)
        {
            const string name = "issue16_owned_group";
            var body = context.From<GroupRow>().SelectGroupHaving(row => row.Id, id => id > 1);
            var component = body.Components!.Single();
            var ctes = withSibling
                ? context.With("issue16_other_group", context.From<GroupRow>().Select(row => row.Id)).With(name, body)
                : context.With(name, body);
            var command = ctes.From(name).Select(row => row["Id"].AsInt);
            var token = TestContext.Current.CancellationToken;
            command.PrepareCommand(token);
            command.IsPrepared.Should().BeTrue("the fresh command prepares once before plan matching");
            body.IsPrepared.Should().BeTrue("the CTE body command prepares as part of the fresh command");
            var invocation = context.GetPreparedQueryCommand(command, false, true, token);
            invocation.ToList(context).Should().Equal(2);
            var preparedBody = command.Ctes!.Single(definition => definition.Name == name).Query;
            return (PreparedPlanObservation.GetPlan(invocation), new WeakReference(component),
                ReferenceEquals(preparedBody.Components!.Single(), component));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RawRecipe_RebindsNestedHavingWithoutRetainingItsCapture(bool useCte)
    {
        using var firstConnection = new SqliteConnection("Data Source=:memory:");
        using var secondConnection = new SqliteConnection("Data Source=:memory:");
        Seed(firstConnection);
        Seed(secondConnection);
        var firstTap = new BindingTap();
        var secondTap = new BindingTap();
        using var first = new SqliteDataContext(firstConnection, new DataContextBuilder().AddInterceptor(firstTap));
        using var second = new SqliteDataContext(secondConnection, new DataContextBuilder().AddInterceptor(secondTap));

        var (plan, capture) = Warm(first, second, useCte);
        var targetOrdinal = useCte ? 0 : 1;
        firstTap.Parameters.Should().Contain((targetOrdinal, "Target", 2));
        secondTap.Parameters.Should().Contain((targetOrdinal, "Target", 1));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        capture.IsAlive.Should().BeFalse("the retained nested IR shape and shared plan must release the HAVING capture");
        GC.KeepAlive(plan);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (DbPreparedQueryCommand<int> Plan, WeakReference Capture) Warm(
            SqliteDataContext first, SqliteDataContext second, bool useCte)
        {
            var owner = new HavingOwner(2);
            Expression<Func<int, bool>> having = id => id == owner.Target;
            // Use a separate receiver so the outer WHERE binds through the invocation
            // without also keeping the nested capture alive.
            var (entityFilter, cteFilter) = OuterFilters(new OuterFilter(1, 0));
            var token = TestContext.Current.CancellationToken;

            QueryCommand<int> Build(SqliteDataContext context)
            {
                var body = context.From<GroupRow>().SelectGroupHaving(row => row.Id, having);
                if (useCte)
                {
                    const string name = "issue16_captured_group";
                    return context.With(name, body).From(name).Where(cteFilter).Select(row => row["Id"].AsInt);
                }

                return context.From<GroupRow>()
                    .WithTag("nested raw having ownership")
                    .Where(entityFilter)
                    .Select(row => row.Id)
                    .UnionAll(body);
            }

            var coldCmd = Build(first);
            coldCmd.PrepareCommand(token);
            coldCmd.IsPrepared.Should().BeTrue("the cold fresh command prepares once before plan matching");
            var cold = first.GetPreparedQueryCommand(coldCmd, false, true, token);
            cold.ToList(first).Should().BeEquivalentTo(useCte ? [2] : new[] { 1, 2 });
            owner.Target = 1;
            var warmCmd = Build(second);
            warmCmd.PrepareCommand(token);
            warmCmd.IsPrepared.Should().BeTrue("the warm fresh command prepares once before plan matching");
            var warm = second.GetPreparedQueryCommand(warmCmd, false, true, token);
            warm.ToList(second).Should().BeEquivalentTo(useCte ? [1] : new[] { 1, 1 });
            var plan = PreparedPlanObservation.GetPlan(cold);
            PreparedPlanObservation.GetPlan(warm).Should().BeSameAs(plan);
            return (plan, new WeakReference(owner));
        }
    }

    private static (Expression<Func<GroupRow, bool>>, Expression<Func<TableAlias, bool>>) OuterFilters(OuterFilter filter)
        => (row => row.Id == filter.RootId, row => row["Id"].AsInt > filter.LowerBound);

    private sealed record OuterFilter(int RootId, int LowerBound);

    private static void Seed(SqliteConnection connection)
    {
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create table issue16_group_rows (Id integer not null); insert into issue16_group_rows values (1), (2);";
        command.ExecuteNonQuery();
    }

    private sealed class BindingTap : IQueryInterceptor
    {
        internal (int Ordinal, string Name, int Value)[]? Parameters { get; private set; }

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            Parameters = command.Parameters.Cast<DbParameter>()
                .Select((parameter, ordinal) => (ordinal, parameter.ParameterName, (int)parameter.Value!))
                .ToArray();
        }
    }

    private sealed class HavingOwner(int target)
    {
        internal int Target { get; set; } = target;
    }

    [SqlTable("issue16_group_rows")]
    public sealed class GroupRow
    {
        public int Id { get; set; }
    }
}
