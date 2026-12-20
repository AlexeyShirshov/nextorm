using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// #537 (IR/C2): the emitted IR program carries typed operations with sufficient operands —
/// operators (with their exact overloads and lifted flags), types/conversions, columns and
/// sources (including alias ordinals), calls (exact symbols), literals and capture-slot
/// references — and the SQL compiler distinguishes those operations by decoding the program,
/// without walking the source expression node. Decoding reads only the packed program and the
/// slot layout; it never evaluates a capture.
/// </summary>
[Collection("Query cache controls")]
public sealed class IrTypedOperationTests
{
    private static SqliteDataContext CreateContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static QueryAnalysis Prepare(QueryCommand command)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        return command.Prep!.Analysis!;
    }

    private static IrOperation[] Decode(QueryAnalysis analysis, Expression root)
    {
        IrOperationDecoder.TryDecode(analysis, root, out var operations).Should().BeTrue(
            "the prepared program carries a decodable typed-operation stream for every supported root");
        return operations;
    }

    private static IrOperation[] DecodeWhere(QueryAnalysis analysis, QueryCommand command)
    {
        var where = analysis.Roots.Where;
        where.Should().NotBeNull();
        // Detach the command roots after preparation: decoding must read the program, not the
        // command's current expression fields.
        command.PreparedCondition = null;
        return Decode(analysis, where!);
    }

    [Fact]
    public void OperatorsAndTypes_ShouldDecodeWithLiftedFlagsAndColumnOperands()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => x.Amount > 5 && x.Id + 1 < 10)
            .Select(x => x.Id);
        var analysis = Prepare(command);

        var ops = DecodeWhere(analysis, command);

        var greater = ops.Single(op => op.NodeType == ExpressionType.GreaterThan
            && op.ResultType == typeof(bool));
        greater.IsLifted.Should().BeTrue("a nullable comparison is a lifted typed operator");
        greater.OperatorMethod.Should().BeNull("built-in lifted operators carry no method symbol");

        var amountColumn = ops.Single(op =>
            op.Operand.Kind == IrOperandKind.Column && op.Operand.Member?.Name == nameof(TypedOpEntity.Amount));
        amountColumn.Operand.SourceType.Should().Be(typeof(TypedOpEntity));
        amountColumn.Operand.AliasOrdinal.Should().Be(-1);
        amountColumn.ResultType.Should().Be(typeof(int?));

        ops.Any(op => op.NodeType == ExpressionType.Add && op.ResultType == typeof(int)).Should().BeTrue();
        ops.Any(op => op.NodeType == ExpressionType.AndAlso).Should().BeTrue();
        ops.Any(op => op.Operand.Kind == IrOperandKind.Literal
            && op.Operand.LiteralValue is int five && five == 5).Should().BeTrue();
        ops.Any(op => op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && op.ConversionSourceType == typeof(int) && op.ResultType == typeof(int?)).Should().BeTrue(
            "the lifted literal converts int to int? as a typed conversion operation");
    }

    [Fact]
    public void OverloadsAndProviderCalls_ShouldBeDistinguishedByExactSymbol()
    {
        using var ctx = CreateContext();
        var prefix = "al";

        var oneArg = ctx.From<TypedOpEntity>().Where(x => x.Name!.StartsWith(prefix)).Select(x => x.Id);
        var oneArgOps = DecodeWhere(Prepare(oneArg), oneArg);
        var twoArgs = ctx.From<TypedOpEntity>()
            .Where(x => x.Name!.StartsWith(prefix, StringComparison.Ordinal)).Select(x => x.Id);
        var twoArgsOps = DecodeWhere(Prepare(twoArgs), twoArgs);

        var oneCall = (MethodInfo)oneArgOps.Single(op => op.NodeType == ExpressionType.Call).Symbol!;
        var twoCall = (MethodInfo)twoArgsOps.Single(op => op.NodeType == ExpressionType.Call).Symbol!;
        oneCall.Equals(twoCall).Should().BeFalse("the typed call operand is the exact overload, not just the method name");
        oneCall.GetParameters().Should().HaveCount(1);
        twoCall.GetParameters().Should().HaveCount(2);
        oneCall.DeclaringType.Should().Be(typeof(string));
        var one = oneArgOps.Single(op => op.NodeType == ExpressionType.Call);
        var two = twoArgsOps.Single(op => op.NodeType == ExpressionType.Call);
        one.HasCallReceiver.Should().BeTrue();
        two.HasCallReceiver.Should().BeTrue();
        one.CallOperands!.Select(i => oneArgOps[i].Operand.Kind).Should()
            .Equal(IrOperandKind.Column, IrOperandKind.CaptureSlot);
        two.CallOperands!.Select(i => twoArgsOps[i].Operand.Kind).Should()
            .Equal(IrOperandKind.Column, IrOperandKind.CaptureSlot, IrOperandKind.Literal);

        var intPositional = ctx.From<TypedOpEntity>()
            .Select(x => x.Id + SqlFunctions.Parameter<int>(3));
        var intOps = Decode(Prepare(intPositional), intPositional.Prep!.Analysis!.Roots.Projection![0].Expression!);
        var longPositional = ctx.From<TypedOpEntity>()
            .Select(x => (long)x.Id + SqlFunctions.Parameter<long>(3));
        var longOps = Decode(Prepare(longPositional), longPositional.Prep!.Analysis!.Roots.Projection![0].Expression!);

        var intCall = intOps.Single(op => op.NodeType == ExpressionType.Call);
        var longCall = longOps.Single(op => op.NodeType == ExpressionType.Call);
        intCall.Symbol!.Equals(longCall.Symbol).Should().BeFalse();
        ((MethodInfo)intCall.Symbol).GetGenericArguments()
            .Should().Equal(typeof(int));
        ((MethodInfo)longCall.Symbol!).GetGenericArguments()
            .Should().Equal(typeof(long));
        intCall.Operand.Kind.Should().Be(IrOperandKind.PositionalParameter);
        intCall.Operand.PositionalIndex.Should().Be(3);
        longCall.Operand.Kind.Should().Be(IrOperandKind.PositionalParameter);
        longCall.Operand.ValueType.Should().Be(typeof(long));
    }

    [Fact]
    public void Conversions_ShouldDecodeWithSourceAndTargetTypes()
    {
        using var ctx = CreateContext();

        var widened = ctx.From<TypedOpEntity>().Select(x => (long)x.Id);
        var widenedOps = Decode(Prepare(widened), widened.Prep!.Analysis!.Roots.Projection![0].Expression!);
        widenedOps.Where(op =>
            op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && op.ConversionSourceType == typeof(int) && op.ResultType == typeof(long)).Should().HaveCount(1);

        var nullable = ctx.From<TypedOpEntity>().Select(x => (int?)x.Id);
        var nullableOps = Decode(Prepare(nullable), nullable.Prep!.Analysis!.Roots.Projection![0].Expression!);
        nullableOps.Where(op =>
            op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && op.ConversionSourceType == typeof(int) && op.ResultType == typeof(int?)).Should().HaveCount(1);

        var boxed = ctx.From<TypedOpEntity>().Select(x => (object)x.Id);
        var boxedOps = Decode(Prepare(boxed), boxed.Prep!.Analysis!.Roots.Projection![0].Expression!);
        boxedOps.Where(op =>
            op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
            && op.ConversionSourceType == typeof(int) && op.ResultType == typeof(object)).Should().HaveCount(1);
    }

    [Fact]
    public void ColumnsAndSources_ShouldBeDistinguishedIncludingJoinAliases()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Join<TypedOpOtherEntity>((a, b) => a.ParentId == b.Id)
            .Select(p => p.Item1.Id);
        var analysis = Prepare(command);
        var joinRoot = analysis.Roots.Joins![0].JoinCondition;
        joinRoot.Should().NotBeNull();

        var ops = Decode(analysis, joinRoot!);
        var columns = ops.Where(op => op.Operand.Kind == IrOperandKind.Column).ToList();
        columns.Should().HaveCount(2);
        columns.Any(op => op.Operand.Member?.Name == nameof(TypedOpEntity.ParentId)
            && op.Operand.SourceType == typeof(TypedOpEntity)).Should().BeTrue();
        columns.Any(op => op.Operand.Member?.Name == nameof(TypedOpOtherEntity.Id)
            && op.Operand.SourceType == typeof(TypedOpOtherEntity)).Should().BeTrue(
            "same-named members of different sources are distinct typed column operands");
    }

    [Fact]
    public void SameTypeJoin_ShouldDecodeDistinctProjectionSlots()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Join(ctx.From<TypedOpEntity>(), (left, right) => left.ParentId == right.Id)
            .Where(pair => pair.Item1.Name == pair.Item2.Name)
            .Select(pair => pair.Item1.Id);
        var operations = DecodeWhere(Prepare(command), command);
        operations.Where(op => op.Operand.Member?.Name == nameof(TypedOpEntity.Name))
            .Select(op => op.Operand.ProjectionSlot).Should().Equal(1, 2);
    }

    [Fact]
    public void PreparingLikeFamilyComputedPattern_ShouldReuseTheSharedBindingSource()
    {
        using var ctx = CreateContext();
        foreach (var endsWith in new[] { false, true })
        {
            DbPreparedQueryCommand<int>? firstPlan = null;
            foreach (var prefix in new[] { "al", "nd" })
            {
                var probe = new PatternSourceProbe(prefix);
                var command = endsWith
                    ? ctx.From<TypedOpEntity>().Where(row => row.Name!.EndsWith(probe.GetPrefix())).Select(row => row.Id)
                    : ctx.From<TypedOpEntity>().Where(row => row.Name!.Contains(probe.GetPrefix())).Select(row => row.Id);
                var direct = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        direct++;
                });
                var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
                var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
                if (firstPlan is null)
                    direct.Should().Be(1);
                else
                {
                    direct.Should().Be(0);
                    plan.Should().BeSameAs(firstPlan);
                }
                firstPlan ??= plan;
                var values = prepared is BoundQueryInvocation<int> bound
                    ? bound.Values
                    : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value).ToArray();
                values.Should().Contain(prefix);
                probe.Reads.Should().Be(1);
            }
        }
    }

    [Fact]
    public void PreparingContainsAndEndsWithComputedPattern_ShouldShareMissHitBindingPath()
    {
        using var ctx = CreateContext();
        foreach (var endsWith in new[] { false, true })
        {
            DbPreparedQueryCommand<int>? firstPlan = null;
            foreach (var prefix in new[] { "ab", "cd" })
            {
                var probe = new PatternSourceProbe(prefix);
                var command = endsWith
                    ? ctx.From<TypedOpEntity>().Where(row => row.Name!.EndsWith(probe.GetPrefix())).Select(row => row.Id)
                    : ctx.From<TypedOpEntity>().Where(row => row.Name!.Contains(probe.GetPrefix())).Select(row => row.Id);
                var direct = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        direct++;
                });
                var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
                var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
                if (firstPlan is null)
                    direct.Should().Be(1);
                else
                {
                    direct.Should().Be(0);
                    plan.Should().BeSameAs(firstPlan);
                }
                firstPlan ??= plan;
                var values = prepared is BoundQueryInvocation<int> bound
                    ? bound.Values
                    : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value).ToArray();
                values.Should().Contain(prefix);
                probe.Reads.Should().Be(1);
            }
        }
    }

    [Fact]
    public void PreparingStartsWithComputedPattern_ShouldReusePlanAndCurrentValue()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? firstPlan = null;
        foreach (var prefix in new[] { "al", "be" })
        {
            var probe = new PatternSourceProbe(prefix);
            var command = ctx.From<TypedOpEntity>().Where(row => row.Name!.StartsWith(probe.GetPrefix()))
                .Select(row => row.Id);
            var direct = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    direct++;
            });
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
            if (firstPlan is null)
                direct.Should().Be(1);
            else
            {
                direct.Should().Be(0);
                plan.Should().BeSameAs(firstPlan);
            }
            firstPlan ??= plan;
            var values = prepared is BoundQueryInvocation<int> bound
                ? bound.Values
                : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value).ToArray();
            values.Should().Contain(prefix);
            probe.Reads.Should().Be(1);
            plan.DbCommand.CommandText.Should().Be(firstPlan.DbCommand.CommandText);
        }
    }

    private sealed class PatternSourceProbe(string prefix)
    {
        public int Reads { get; private set; }
        public string GetPrefix() { Reads++; return prefix; }
    }

    [Fact]
    public void PreparingCapturedStringJoin_ShouldBindCurrentFoldedValueOnCacheHit()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<string>? first = null;
        foreach (var value in new[] { "first", "second" })
        {
            var probe = new CapturedJoinProbe(value);
            var command = ctx.From<TypedOpEntity>().Select(_ => string.Concat(
                string.Join(probe.Separator, probe.Values), "!"));
            var calls = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    calls++;
            });
            var invocation = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<string>.GetPlan(invocation)!;
            var diagnosticAnalysis = command.Prep!.Analysis!;
            var decoded = Decode(diagnosticAnalysis, diagnosticAnalysis.Roots.Projection![0].Expression!);
            var joinOperation = decoded.Single(operation => operation.Symbol?.Name == nameof(string.Join));
            var joinSource = diagnosticAnalysis.FindComputedSource(joinOperation.InstructionIndex);
            var sourceResolved = joinSource is not null && InvocationSlotBinder.TryResolveSourceHandles(
                joinSource, diagnosticAnalysis.Captures, diagnosticAnalysis.Handles, out _);
            if (first is null)
                calls.Should().Be(1, "the miss composes the folded Join operand directly");
            else
                calls.Should().Be(0, "the cache hit binds the current source without rerendering");
            joinSource.Should().NotBeNull("decoded operation is associated with its computed binding source");
            sourceResolved.Should().BeTrue("the source's closure-free slots resolve to this command's handles");
            probe.Reads.Should().Equal("separator", "values");
            if (first is not null)
                plan.Should().BeSameAs(first);
            first ??= plan;
            var current = invocation is BoundQueryInvocation<string> bound
                ? bound.Values.Should().ContainSingle().Which
                : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Single().Value;
            current.Should().Be(value + "|" + "tail" + "!");
        }
    }

    private sealed class CapturedJoinProbe(string value)
    {
        public List<string> Reads { get; } = [];
        public string Separator { get { Reads.Add("separator"); return "|"; } }
        public string[] Values { get { Reads.Add("values"); return [value, "tail"]; } }
    }

    [Fact]
    public void PreparingNestedFoldedCalls_ShouldKeepInvocationClosureOutOfPublishedPlan()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? firstPlan = null;
        foreach (var input in new[] { 4, 9 })
        {
            var probe = new ComputedInstanceProbe(input);
            var command = ctx.From<TypedOpEntity>().Select(row =>
                row.Id + probe.Receiver.Combine(probe.Left, probe.Right));
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
            var invocation = (BoundQueryInvocation<int>)prepared;
            invocation.Values.Should().ContainSingle().Which.Should().Be(input * 10 + 3);
            probe.Reads.Should().Equal("receiver", "left", "right");
            if (firstPlan is null)
                firstPlan = plan;
            else
                plan.Should().BeSameAs(firstPlan);
        }
    }

    [Theory]
    [InlineData(false, true, "t1.")]
    [InlineData(true, true, "t2.")]
    [InlineData(false, false, "t1.")]
    [InlineData(true, false, "t2.")]
    public void SqlCompiler_ShouldRenderStartsWithAgainstTheRequestedFrameSlot(bool second, bool applyFrame, string alias)
    {
        using var ctx = CreateContext();
        var join = ctx.From<TypedOpEntity>()
            .Join(ctx.From<TypedOpEntity>(), (left, right) => left.ParentId == right.Id);
        var command = second
            ? join.Where(pair => pair.Item2.Name!.StartsWith("a")).Select(pair => pair.Item1.Id)
            : join.Where(pair => pair.Item1.Name!.StartsWith("a")).Select(pair => pair.Item1.Id);
        var root = (LambdaExpression)Prepare(command).Roots.Where!;
        var build = CreateBuild(command);
        var columns = build.ColumnsProvider;
        var frame = (IOuterSlotSourceRegistry)columns;
        columns.PushSourceScope();
        columns.Add(typeof(TypedOpEntity), false);
        columns.Add(typeof(TypedOpEntity), false);
        var aliases = build.AliasProvider ?? throw new InvalidOperationException("The test frame requires an alias provider.");
        aliases.GetNextAlias(command);
        aliases.GetNextAlias(command);
        var projection = root.Parameters[0];
        frame.BindFrameProjection(projection.Type);
        if (applyFrame)
        {
            frame.PushOuterSlotSource(projection, 1, 0);
            frame.PushOuterSlotSource(projection, 2, 1);
        }
        using var visitor = build.CreateWhereVisitor(projection.Type, 0, false);
        IrSqlCompiler.TryEmit(visitor, root, predicate: true).Should().BeTrue();
        visitor.ToString().Should().StartWith(alias).And.Contain(" like ");
    }

    [Fact]
    public void SqlCompiler_ShouldCompareIntegralMembersOfDistinctSameTypeJoinSources()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Join(ctx.From<TypedOpEntity>(), (left, right) => left.ParentId == right.Id)
            .Where(pair => pair.Item1.Id < pair.Item2.Id).Select(pair => pair.Item1.Id);
        var root = (LambdaExpression)Prepare(command).Roots.Where!;
        var actual = Render(true);
        actual.Should().Be(Render(false)).And.Contain("t1.id < t2.id");

        string Render(bool ir)
        {
            var build = CreateBuild(command);
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            build.AliasProvider!.GetNextAlias(command);
            build.AliasProvider!.GetNextAlias(command);
            using var visitor = build.CreateWhereVisitor(root.Parameters[0].Type, 0, false);
            if (ir)
                IrSqlCompiler.TryEmit(visitor, root, predicate: true).Should().BeTrue();
            else
                visitor.VisitCondition(root);
            return visitor.ToString();
        }
    }

    [Theory]
    [InlineData(true, "Name")]
    [InlineData(false, "name")]
    public void WhereRenderer_ShouldUseResolvedDerivedOutputThroughDecodedCall(bool declared, string output)
    {
        using var ctx = CreateContext();
        var shape = ctx.From<TypedOpEntity>().Select(row => new { row.Name });
        Prepare(shape);
        var derived = ctx.From<TypedOpEntity>().Select(row => new { row.Name });
        Prepare(derived);
        if (declared)
            derived.From = new FromExpression("declared_source", shape);

        var command = ctx.From<TypedOpEntity>()
            .Join(ctx.From<TypedOpEntity>(), (a, b) => a.ParentId == b.Id)
            .Where(pair => pair.Item2.Name!.StartsWith("al"))
            .Select(pair => pair.Item1.Id);
        var root = (LambdaExpression)Prepare(command).Roots.Where!;
        var build = BuildFrame();

        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var sql = new System.Text.StringBuilder();
        SqlSourceRenderer.MakeWhere(in build, sql, root.Parameters[0].Type, root, 0, false);
        if (!declared)
        {
            calls.Should().Be(1);
        }
        else
            calls.Should().Be(1);
        sql.ToString().Should().Contain("t2.").And.Contain(output).And.Contain(" like ");
        var legacyBuild = BuildFrame();
        using var legacyVisitor = legacyBuild.CreateWhereVisitor(root.Parameters[0].Type, 0, false);
        legacyVisitor.VisitCondition(root);
        sql.ToString().Should().Be(legacyVisitor.ToString());

        SqlBuildContext BuildFrame()
        {
            var current = CreateBuild(command);
            var columns = current.ColumnsProvider;
            columns.PushSourceScope();
            columns.Add(typeof(TypedOpEntity), false);
            columns.Add(derived, false);
            var provider = current.AliasProvider ?? throw new InvalidOperationException("Expected an alias provider.");
            provider.GetNextAlias(command);
            provider.GetNextAlias(derived);
            var frame = (IOuterSlotSourceRegistry)columns;
            frame.BindFrameProjection(root.Parameters[0].Type);
            frame.PushOuterSlotSource(root.Parameters[0], 2, 1);
            return current;
        }
    }

    [Fact]
    public void PreparingNavigationComparison_ShouldEmitDecodedPredicateWithNullSemantics()
    {
        using var ctx = CreateContext();
        ctx.From<TypedOpParent>();
        ctx.From<TypedOpChild>(b => b.HasOne(c => c.Parent, c => c.ParentId));
        var threshold = 5;
        var command = ctx.From<TypedOpChild>()
            .Where(c => c.Parent!.Age > threshold && c.Parent!.Score == null).Select(c => c.Id);
        var predicates = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                predicates++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        predicates.Should().Be(1);
        prepared.DbCommand.CommandText.Should().Contain("t2.age >").And.Contain("t2.score is null");
        prepared.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value).Should().Equal(5);
    }

    [Fact]
    public void PreparingNavigationPredicate_ShouldEmitDecodedCallWithJoinedAlias()
    {
        using var ctx = CreateContext();
        ctx.From<TypedOpParent>();
        ctx.From<TypedOpChild>(b => b.HasOne(c => c.Parent, c => c.ParentId));
        var command = ctx.From<TypedOpChild>()
            .Where(c => c.Parent!.Name!.StartsWith("al")).Select(c => c.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Contain("t2.name like");
    }

    [Fact]
    public void NavigationAlias_ShouldDecodeAsAliasedSourceOperand()
    {
        using var ctx = CreateContext();
        ctx.From<TypedOpParent>();
        ctx.From<TypedOpChild>(b => b.HasOne(c => c.Parent, c => c.ParentId));
        var command = ctx.From<TypedOpChild>()
            .Where(c => c.Parent!.Age > 15)
            .Select(c => c.Id);
        var analysis = Prepare(command);

        var ops = DecodeWhere(analysis, command);
        var age = ops.Single(op => op.Operand.Member?.Name == nameof(TypedOpParent.Age));
        age.Operand.Kind.Should().Be(IrOperandKind.Column);
        age.Operand.SourceType.Should().Be(typeof(TypedOpParent),
            "the column operand names the navigated source, not the root entity");
        ops.Any(op => op.Operand.Kind == IrOperandKind.NavigationAlias
            || (op.Operand.Kind == IrOperandKind.Column && op.Operand.AliasOrdinal >= 0)).Should().BeTrue(
            "the navigated source occurrence is coded as an alias operand");
    }

    [Fact]
    public void PreparingLookup_ShouldRenderDecodedSiteWithoutReadingGetterAgain()
    {
        using var ctx = CreateContext();
        var probe = new LookupRefreshProbe();
        var command = ctx.From<TypedOpEntity>().Where(row => probe.First[row.Id] == "a").Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var token = TestContext.Current.CancellationToken;
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0);
        probe.Reads.Should().Equal("first");
        prepared.DbCommand.CommandText.Should().Contain("case when");
        prepared.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>()
            .Select(parameter => parameter.Value).Should().Contain("a");

        probe.Value = "refreshed";
        probe.Reads.Clear();
        calls = 0;
        var state = command.Prep!;
        state.Analysis = null;
        var refreshed = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0, "a rebuilt program must still address the prepared lookup site");
        probe.Reads.Should().Equal("first");
        refreshed.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>()
            .Select(parameter => parameter.Value).Should().Contain("refreshed");
    }

    [Fact]
    public void PreparingComputedDerivedSource_ShouldUseItsCaseOutputName()
    {
        using var ctx = CreateContext();
        var inner = ctx.From<TypedOpEntity>().Select(row => new
        {
            row.Id,
            Display = row.Id > 2 ? row.Name : "unknown",
        });
        var query = ctx.From(inner).Where(row => row.Display!.StartsWith("al")).Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, query) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            query, false, false, TestContext.Current.CancellationToken);
        calls.Should().Be(1);
        prepared.DbCommand.CommandText.Should().Contain("case when").And.Contain("Display").And.Contain(" like ");
    }

    [Fact]
    public void PreparingJoinedDynamicIndexers_ShouldQualifyEachProjectionOccurrence()
    {
        using var ctx = CreateContext();
        IDataContext db = ctx;
        var left = db.From("dynamic_left").BindEntity<TypedDynamicRow>(["id", "extra-key"]);
        var right = db.From("dynamic_right").BindEntity<TypedDynamicRow>(["id", "extra-key"]);
        var command = left.Join(right, (a, b) => a.Id == b.Id).Select(pair => new
        {
            Left = (string?)pair.Item1.Extra["extra-key"],
            Right = (string?)pair.Item2.Extra["extra-key"],
        });
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var sql = PrepareSql(command);
        calls.Should().Be(2);
        sql.Should().Contain("t1.\"extra-key\"").And.Contain("t2.\"extra-key\"");

        string PrepareSql<T>(QueryCommand<T> query) => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(
            query, false, false, TestContext.Current.CancellationToken)).DbCommand.CommandText;
    }

    [Fact]
    public void SqlCompiler_ShouldQualifyDynamicIndexerFromActiveSource()
    {
        using var ctx = CreateContext();
        IDataContext db = ctx;
        var command = db.From("typed_dynamic").BindEntity<TypedDynamicRow>(["id", "extra-key"])
            .Select(row => new { Value = (string?)row.Extra["extra-key"] });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var typed = Render(true);
        typed.Should().Be(Render(false)).And.Contain("t1.\"extra-key\"");

        string Render(bool ir)
        {
            var build = CreateBuild(command);
            build.ColumnsProvider.Add(typeof(TypedDynamicRow), false);
            build.AliasProvider!.GetNextAlias(command);
            using var visitor = build.CreateColumnVisitor(typeof(TypedDynamicRow), 0, false);
            if (ir)
                IrSqlCompiler.TryEmit(visitor, root, predicate: false).Should().BeTrue();
            else
                visitor.Visit(root);
            return visitor.ToString();
        }
    }

    [Fact]
    public void PreparingDynamicStoreIndexerAndCount_ShouldEmitDecodedValues()
    {
        using var ctx = CreateContext();
        IDataContext db = ctx;
        var command = db.From("typed_dynamic").BindEntity<TypedDynamicRow>(["id", "extra"])
            .Where(row => row.Extra.Count > 0).Select(row => new { Value = (string?)row.Extra["extra"] });
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = ReadSql(command);
        calls.Should().BeGreaterThanOrEqualTo(2, "SQL was {0}", prepared);
        prepared.Should().Contain("\"extra\"").And.Contain("1 > 0");

        string ReadSql<T>(QueryCommand<T> query)
            => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(
                query, false, false, TestContext.Current.CancellationToken)).DbCommand.CommandText;
    }

    [Fact]
    public void PreparingUncachedHaving_ShouldRenderUnkeyedMembershipOnce()
    {
        using var ctx = CreateContext();
        var probe = new LookupRefreshProbe();
        var command = ctx.From<TypedOpEntity>().GroupBy(row => row.Id)
            .Having(row => Enumerable.Contains(probe.Numbers, row.Id)).Select(row => row.Id);
        command.Cache = false;
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        var analysis = command.Prep!.Analysis!;
        var having = analysis.Roots.PreparedHaving ?? analysis.Roots.Having!;
        var decoded = IrOperationDecoder.TryDecode(analysis, having, out var operations);
        calls.Should().BeGreaterThan(0, "SQL was {0}, cache={1}, decoded={2}: {3}",
            prepared.DbCommand.CommandText, command.Cache, decoded,
            string.Join("; ", operations.Select(op => $"{op.NodeType}/{op.Symbol}/{op.Operand.Kind}/{op.Operand.SlotIndex}")));
        probe.Reads.Should().Equal("numbers");
        prepared.DbCommand.CommandText.Should().Contain("having");
    }

    [Fact]
    public void PreparingProjectedDynamicStores_ShouldResolveEachSlotAliasDirectly()
    {
        using var ctx = CreateContext();
        IDataContext db = ctx;
        var left = db.From("dynamic_left").BindEntity<TypedDynamicRow>(["id", "extra-key"]);
        var right = db.From("dynamic_right").BindEntity<TypedDynamicRow>(["id", "extra-key"]);
        var command = left.Join(right, (a, b) => a.Id == b.Id).Select(pair => new
        {
            Left = (string?)pair.Item1.Extra["extra-key"],
            Right = (string?)pair.Item2.Extra["extra-key"],
        });
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = ctx.GetPreparedQueryCommand(command, false, false, TestContext.Current.CancellationToken);
        calls.Should().Be(2);
        var plan = prepared.GetType().GetProperty("Plan", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(prepared)
            ?? prepared;
        var dbCommand = plan.GetType().GetProperty("DbCommand", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(plan) as System.Data.Common.DbCommand;
        dbCommand!.CommandText.Should().Contain("t1.\"extra-key\"").And.Contain("t2.\"extra-key\"");
    }

    [Fact]
    public void PreparingBoundDynamicColumnMembership_ShouldUseDeclaredShapeWithoutFallback()
    {
        using var ctx = CreateContext();
        IDataContext db = ctx;
        var command = db.From("typed_dynamic").BindEntity<TypedDynamicRow>(["id", "extra"])
            .Where(row => row.Extra.ContainsKey("extra")).Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Contain("1 = 1");
    }

    public sealed class TypedDynamicRow
    {
        [Column("id")]
        public int Id { get; set; }

        [DynamicColumns]
        public Dictionary<string, object?> Extra { get; set; } = [];
    }

    [Fact]
    public void PreparingCompositeMembership_ShouldUsePreparedTupleRowsAndRefresh()
    {
        using var ctx = CreateContext();
        var probe = new LookupRefreshProbe();
        var command = ctx.From<TypedOpEntity>()
            .Where(row => Enumerable.Contains(probe.CompositeRows, Tuple.Create(row.Id, row.Name)))
            .Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var token = TestContext.Current.CancellationToken;
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0);
        probe.Reads.Should().Equal("composite");
        prepared.DbCommand.CommandText.Should().Contain(" is null");

        probe.Number = 7;
        probe.Reads.Clear();
        calls = 0;
        command.Prep!.Analysis = null;
        var refreshed = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0);
        probe.Reads.Should().Equal("composite");
        refreshed.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>()
            .Select(parameter => parameter.Value).Should().Contain(7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparingCapturedMembership_ShouldReusePartitionAndRefreshScalarValues(bool computed)
    {
        using var ctx = CreateContext();
        var probe = new LookupRefreshProbe();
        var command = computed
            ? ctx.From<TypedOpEntity>().Where(row => Enumerable.Contains(probe.ReadNumbers(), row.Id)).Select(row => row.Id)
            : ctx.From<TypedOpEntity>().Where(row => Enumerable.Contains(probe.Numbers, row.Id)).Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var token = TestContext.Current.CancellationToken;
        var first = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0);
        probe.Reads.Should().Equal("numbers");
        first.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value).Should().Contain(1);

        probe.Number = 7;
        probe.Reads.Clear();
        calls = 0;
        command.Prep!.Analysis = null;
        var next = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(command, false, false, token);
        calls.Should().BeGreaterThan(0);
        probe.Reads.Should().Equal("numbers");
        next.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value).Should().Contain(7);
    }

    [Fact]
    public void PreparingArrayLookup_ShouldUseTheDecodedIndexOperand()
    {
        using var ctx = CreateContext();
        var values = new[] { "a", "b" };
        var command = ctx.From<TypedOpEntity>().Where(row => values[row.Id] == "a").Select(row => row.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Contain("case when");
    }

    [Fact]
    public void PreparedLookupInstruction_ShouldResolveClauseLocalOrdinal()
    {
        using var ctx = CreateContext();
        var dictionary = new Dictionary<int, string> { [1] = "a" };
        var command = ctx.From<TypedOpEntity>()
            .Where(row => dictionary[row.Id] == "a" && dictionary[row.ParentId] == "a")
            .Select(row => row.Id);
        var analysis = Prepare(command);
        var runtime = command.Prep!.WhereValueRuntime!;
        var lookups = Decode(analysis, analysis.Roots.Where!)
            .Where(op => op.Symbol?.Name == "get_Item" || op.NodeType == ExpressionType.Index)
            .Select(op => runtime.FindLookupOrdinal(op.InstructionIndex));
        lookups.Should().Equal(0, 1);
    }

    [Fact]
    public void PreparedLookupOrdinals_ShouldKeepGetterOrderAndRefreshEntries()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => row.Id);
        var probe = new LookupRefreshProbe();
        Expression<Func<Dictionary<int, string>>> first = () => probe.First;
        Expression<Func<Dictionary<int, string>>> second = () => probe.Second;
        var runtime = InValuesRefreshRuntime.Build(command,
        [
            new InValues.ValueSite(true, first.Body, first.Body, null, false),
            new InValues.ValueSite(true, second.Body, second.Body, null, false),
        ])!;
        probe.Reads.Should().BeEmpty();

        var initial = runtime.Evaluate(false);
        probe.Reads.Should().Equal("first", "second");
        initial.TryGetLookup(0, out var firstSite).Should().BeTrue();
        initial.TryGetLookup(1, out var secondSite).Should().BeTrue();
        firstSite.Entries.Should().ContainSingle().Which.Value.Should().Be("a");
        secondSite.Entries.Should().ContainSingle().Which.Value.Should().Be("b");
        firstSite.Binding.Should().NotBeNull();

        probe.Value = "new";
        probe.Reads.Clear();
        var refreshed = runtime.Evaluate(false);
        probe.Reads.Should().Equal("first", "second");
        refreshed.TryGetLookup(0, out var refreshedSite).Should().BeTrue();
        refreshedSite.Entries.Should().ContainSingle().Which.Value.Should().Be("new");
        refreshedSite.Binding.Should().BeSameAs(firstSite.Binding);
    }

    private sealed class LookupRefreshProbe
    {
        public List<string> Reads { get; } = [];
        public string Value { get; set; } = "a";
        public int Number { get; set; } = 1;
        public int[] Numbers { get { Reads.Add("numbers"); return [Number]; } }
        public int[] ReadNumbers() => Numbers;
        public Tuple<int, string?>[] CompositeRows
        {
            get { Reads.Add("composite"); return [Tuple.Create(Number, (string?)null), Tuple.Create<int, string?>(2, "b")]; }
        }
        public Dictionary<int, string> First { get { Reads.Add("first"); return new() { [1] = Value }; } }
        public Dictionary<int, string> Second { get { Reads.Add("second"); return new() { [2] = "b" }; } }
    }

    [Fact]
    public void LiteralsAndSlots_ShouldDecodeFromProgramWithoutEvaluatingCaptures()
    {
        using var ctx = CreateContext();
        var probe = new CountingProbe(10);
        var command = ctx.From<TypedOpEntity>()
            .Where(x => x.Id > probe.Threshold && x.Id < probe.Nested.Value)
            .Select(x => x.Id + 7);
        var analysis = Prepare(command);
        probe.Reset();

        var whereOps = DecodeWhere(analysis, command);
        probe.Reads.Should().Be(0, "decoding a slot operand reads the slot layout, never the captured value");
        probe.Nested.Reads.Should().Be(0);

        var slots = whereOps.Where(op => op.Operand.Kind == IrOperandKind.CaptureSlot).ToList();
        slots.Should().HaveCount(2);
        slots[0].Operand.SlotIndex.Should().Be(0);
        slots[0].Operand.SlotName.Should().Be(nameof(CountingProbe.Threshold));
        slots[0].Operand.ValueType.Should().Be(typeof(int));
        slots[1].Operand.SlotIndex.Should().Be(1);
        slots[1].Operand.SlotName.Should().Be(nameof(NestedProbe.Value));

        var projectionOps = Decode(analysis, analysis.Roots.Projection![0].Expression!);
        projectionOps.Where(op => op.Operand.Kind == IrOperandKind.Literal
            && op.Operand.LiteralValue is int seven && seven == 7).Should().HaveCount(1);
    }

    private static (string Sql, List<Parameter> Parameters) RenderWith(SqlBuildContext build,
        Expression root, bool predicate, bool ir)
        => RenderWith(build, root, predicate, ir, typeof(TypedOpEntity));

    private static (string Sql, List<Parameter> Parameters) RenderWith(SqlBuildContext build,
        Expression root, bool predicate, bool ir, Type entityType)
    {
        using var visitor = predicate
            ? build.CreateWhereVisitor(entityType, 0, true)
            : build.CreateColumnVisitor(entityType, 0, true);
        if (ir)
        {
            IrSqlCompiler.TryEmit(visitor, root, predicate).Should().BeTrue(
                "the expanded typed-operation compiler covers this supported form");
        }
        else if (predicate)
        {
            visitor.VisitCondition(root);
        }
        else
        {
            visitor.Visit(root);
        }

        return (visitor.ToString(), build.Params);
    }

    private static SqlBuildContext CreateBuild(QueryCommand command)
        => new()
        {
            Dialect = SqliteDialect.Instance,
            Params = [],
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
        };

    private static void AssertIrMatchesLegacy(QueryCommand command, Expression root, bool predicate)
    {
        var analysis = Prepare(command);

        var irBuild = CreateBuild(command);
        irBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var ir = RenderWith(irBuild, root, predicate, ir: true);

        var legacyBuild = CreateBuild(command);
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate, ir: false);

        _ = analysis;
        ir.Sql.Should().Be(legacy.Sql);
        SerializeParameters(ir.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    private static string SerializeParameters(List<Parameter> parameters)
        => JsonSerializer.Serialize(parameters.Select(static p => new { p.Name, p.Value }));

    [Fact]
    public void PreparingQuery_ShouldRenderNestedAttributedCallsThroughTheDecoder()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(x => UpperSql(TrimSql(x.Name!)));
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<string>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Match("*upper(trim(*name))*");
    }

    [SqlFunction("upper")]
    private static string UpperSql(string value) => throw new NotSupportedException();

    [SqlFunction("trim")]
    private static string TrimSql(string value) => throw new NotSupportedException();

    [SqlFunction("length")]
    private static int LengthSql(string value) => throw new NotSupportedException();

    [SqlFunction("abs")]
    private static int AbsSql(int value) => throw new NotSupportedException();

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresToJsonbWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_jsonb(row.Id));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.to_jsonb) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(2, "the receiver precedes the one declared argument");
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);

        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresToJsonWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_json(row.Id));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.to_json) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(2);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonIntrospectionWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_array_length(row.Name)), nameof(PostgresFunctions.json_array_length)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_array_length(row.Name)), nameof(PostgresFunctions.jsonb_array_length)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_typeof(row.Name)), nameof(PostgresFunctions.json_typeof)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_typeof(row.Name)), nameof(PostgresFunctions.jsonb_typeof)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonTransformationsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_strip_nulls(row.Name)), nameof(PostgresFunctions.jsonb_strip_nulls)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_pretty(row.Name)), nameof(PostgresFunctions.jsonb_pretty)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVariadicJsonArraysWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_build_array(row.Id, row.Name)), nameof(PostgresFunctions.json_build_array)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_build_array(row.Id, row.Name)), nameof(PostgresFunctions.jsonb_build_array)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            decoded[call.CallOperands![1]].ArrayElements.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonObjectAndArrayConstructorsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_build_object(row.Name, row.Id)), nameof(PostgresFunctions.json_build_object)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_build_object(row.Name, row.Id)), nameof(PostgresFunctions.jsonb_build_object)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_array(row.Id, row.Name)), nameof(PostgresFunctions.json_array)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            decoded[call.CallOperands![1]].ArrayElements.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonNamedAndCastFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_scalar(row.Id)), nameof(PostgresFunctions.json_scalar)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.row_to_json(row.Name)), nameof(PostgresFunctions.row_to_json)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_cast(row.Name)), nameof(PostgresFunctions.json_cast)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonTextConstructorsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json(row.Name)), nameof(PostgresFunctions.json)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_serialize(row.Name)), nameof(PostgresFunctions.json_serialize)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonPathFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_exists(row.Name, "$.a")), nameof(PostgresFunctions.jsonb_path_exists)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_match(row.Name, "$.a == 1")), nameof(PostgresFunctions.jsonb_path_match)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_query_first(row.Name, "$.a")), nameof(PostgresFunctions.jsonb_path_query_first)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_query_array(row.Name, "$.a")), nameof(PostgresFunctions.jsonb_path_query_array)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_value(row.Name, "$.a")), nameof(PostgresFunctions.json_value)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_query(row.Name, "$.a")), nameof(PostgresFunctions.json_query)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonpath("$.a")), nameof(PostgresFunctions.jsonpath)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(method == nameof(PostgresFunctions.jsonpath) ? 2 : 3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonbArrayWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_array(row.Id, row.Name));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.jsonb_array) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(2);
        decoded[call.CallOperands![1]].ArrayElements.Should().HaveCount(2);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonOperatorsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_contains(row.Name, row.Name)), nameof(PostgresFunctions.json_contains)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_exists(row.Name, "a")), nameof(PostgresFunctions.json_exists)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_delete(row.Name, "a")), nameof(PostgresFunctions.jsonb_delete)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_delete(row.Name, 1)), nameof(PostgresFunctions.jsonb_delete)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_concat(row.Name, row.Name)), nameof(PostgresFunctions.json_concat)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonOperatorCapturedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedJson = "{}";
        var key = "a";
        var index = 1;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_contains(capturedJson, row.Name) }),
                "json_contains-captured-left"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_exists(row.Name, key) }),
                "json_exists-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_delete(row.Name, key) }),
                "jsonb_delete-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_delete(row.Name, index) }),
                "jsonb_delete-captured-index"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_concat(row.Name, row.Name + key) }),
                "json_concat-computed-right"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_agg(row.Name)), nameof(PostgresFunctions.json_agg)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_agg(row.Name)), nameof(PostgresFunctions.jsonb_agg)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_object_agg(row.Name, row.Name)), nameof(PostgresFunctions.json_object_agg)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_object_agg(row.Name, row.Name)), nameof(PostgresFunctions.jsonb_object_agg)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(method is nameof(PostgresFunctions.json_object_agg) or nameof(PostgresFunctions.jsonb_object_agg) ? 3 : 2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonAggregateAndBuilderCapturedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var value = "v";
        var key = "k";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_build_array(row.Id, value) }),
                "json_build_array-captured-element"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_build_array(value, row.Name + key) }),
                "jsonb_build_array-concat-element"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_build_object(row.Name, value) }),
                "json_build_object-captured-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_agg(row.Name + key) }),
                "json_agg-concat-argument"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_object_agg(row.Name + key, value) }),
                "json_object_agg-captured-and-concat-arguments"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_object_agg(row.Name, value) }),
                "jsonb_object_agg-captured-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonExistsPathWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_exists(row.Name, "$.a", true));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.json_exists) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(4);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonPathCapturedScalarOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = "$.a";
        var variables = "{\"x\":1}";
        bool silent = false;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_exists(row.Name, path) }),
                "jsonb_path_exists-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_match(row.Name, path) }),
                "jsonb_path_match-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_query_first(row.Name, path) }),
                "jsonb_path_query_first-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_query_array(row.Name, path) }),
                "jsonb_path_query_array-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_value(row.Name, path) }),
                "json_value-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_query(row.Name, path) }),
                "json_query-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonpath(path) }),
                "jsonpath-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_exists_tz(row.Name, path, variables, silent) }),
                "jsonb_path_exists_tz-captured-operands"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_path_match_tz(row.Name, path, variables, silent) }),
                "jsonb_path_match_tz-captured-operands"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonPathTzFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_exists_tz(row.Name, "$.a", row.Name, false)), nameof(PostgresFunctions.jsonb_path_exists_tz)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_match_tz(row.Name, "$.a == 1", row.Name, false)), nameof(PostgresFunctions.jsonb_path_match_tz)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_query_array_tz(row.Name, "$.a", row.Name, false)), nameof(PostgresFunctions.jsonb_path_query_array_tz)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_path_query_first_tz(row.Name, "$.a", row.Name, false)), nameof(PostgresFunctions.jsonb_path_query_first_tz)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(5);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerTextJsonWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.json_value(row.Name, "$.a")), nameof(SqlServerFunctions.json_value)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.json_query(row.Name, "$.a")), nameof(SqlServerFunctions.json_query)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.json_modify(row.Name, "$.a", row.Name)), nameof(SqlServerFunctions.json_modify)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.isjson(row.Name)), nameof(SqlServerFunctions.isjson)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(method == nameof(SqlServerFunctions.json_modify) ? 4 : method == nameof(SqlServerFunctions.isjson) ? 2 : 3);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerTextJsonCapturedAndValueOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = "$.a";
        var value = "1";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_value(row.Name, path) }),
                "json_value-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_query(row.Name, path) }),
                "json_query-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_modify(row.Name, path, value) }),
                "json_modify-captured-path-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerXmlMethodsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.xml_value<string>(row.Name, "/a", "nvarchar(max)")), nameof(SqlServerFunctions.xml_value)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.xml_query(row.Name, "/a")), nameof(SqlServerFunctions.xml_query)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.SqlServer.xml_exist(row.Name, "/a")), nameof(SqlServerFunctions.xml_exist)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(method == nameof(SqlServerFunctions.xml_value) ? 4 : 3);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerXmlCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var value = "<a/>";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.xml_value<string>(row.Name + value, "/a", "nvarchar(max)") }),
                "xml_value-concat-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.xml_query(row.Name + value, "/a") }),
                "xml_query-concat-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.xml_exist(row.Name + value, "/root") }),
                "xml_exist-concat-receiver"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var predicateCommand = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.SqlServer.xml_exist(row.Name + value, "/root"))
            .Select(row => row.Id);
        var predicateRoot = Prepare(predicateCommand).Roots.Where!;
        var predicateDirectBuild = CreateBuild(predicateCommand) with { Dialect = SqlServerDialect.Instance };
        predicateDirectBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var predicateVisitor = predicateDirectBuild.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(predicateVisitor, predicateRoot, predicate: true).Should().BeTrue("xml_exist-predicate");
        var predicateSql = predicateVisitor.ToString();
        var predicateParameters = predicateDirectBuild.Params;
        var predicateLegacyBuild = CreateBuild(predicateCommand) with { Dialect = SqlServerDialect.Instance };
        predicateLegacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var predicateLegacy = RenderWith(predicateLegacyBuild, predicateRoot, predicate: true, ir: false);
        predicateSql.Should().Be(predicateLegacy.Sql, "xml_exist-predicate");
        SerializeParameters(predicateParameters).Should().Be(SerializeParameters(predicateLegacy.Parameters), "xml_exist-predicate");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderXmlNodesApplyOperandWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True",
            new DataContextBuilder());
        var command = ctx.From<TypedOpEntity>()
            .CrossApply(x => SqlFunctions.SqlServer.xml_nodes(x.Name, "/root/item"))
            .Select(p => p.Item1.Id);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlOuterMarkerEmitted)
                emitted++;
        });

        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        var sql = prepared.DbCommand.CommandText;

        emitted.Should().Be(1, "the xml_nodes operand is emitted from its decoded outer-marker operation");
        sql.Should().Contain("cross apply t1.name.nodes(N'/root/item') as [t2](value)");
        sql.Should().Contain("select t1.id");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonAccessWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get(row.Name, "a")), nameof(PostgresFunctions.json_get)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get(row.Name, 1)), nameof(PostgresFunctions.json_get)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get_text(row.Name, "a")), nameof(PostgresFunctions.json_get_text)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get_text(row.Name, 1)), nameof(PostgresFunctions.json_get_text)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get_path(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_get_path)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_get_path_text(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_get_path_text)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonExtractPathWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_extract_path(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_extract_path)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_extract_path_text(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_extract_path_text)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_extract_path(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.jsonb_extract_path)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_extract_path_text(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.jsonb_extract_path_text)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonAccessAndExtractCapturedDocumentOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedJson = "{}";
        var key = "k";
        var path = new[] { "a", "b" };
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get(capturedJson, row.Id) }),
                "json_get-captured-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_text(capturedJson, row.Id) }),
                "json_get_text-captured-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get(row.Name + key, "a") }),
                "json_get-computed-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_path(row.Name + key, path) }),
                "json_get_path-computed-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_extract_path(row.Name + key, path) }),
                "json_extract_path-computed-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_extract_path(capturedJson, path) }),
                "json_extract_path-captured-document"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonbSetInsertWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_set(row.Name, new[] { "a" }, row.Name)), nameof(PostgresFunctions.jsonb_set)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_insert(row.Name, new[] { "a" }, row.Name)), nameof(PostgresFunctions.jsonb_insert)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(4);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonExistsArrayKeysWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_exists_any(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_exists_any)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_exists_all(row.Name, new[] { "a", "b" })), nameof(PostgresFunctions.json_exists_all)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonbSetInsertFlagsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_set(row.Name, new[] { "a" }, row.Name, false)), nameof(PostgresFunctions.jsonb_set)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_insert(row.Name, new[] { "a" }, row.Name, true)), nameof(PostgresFunctions.jsonb_insert)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(5);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonbSetLaxWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.jsonb_set_lax(row.Name, new[] { "a" }, row.Name, true, "use_json_null"));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.jsonb_set_lax) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(6);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresArrayToJsonWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(_ => SqlFunctions.Postgres.array_to_json(new[] { "a", "b" }));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_to_json) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(2);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonExtractPlainWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_extract_string(row.Name, "$.a")), nameof(ClickHouseFunctions.json_extract_string)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_extract_int(row.Name, "$.a")), nameof(ClickHouseFunctions.json_extract_int)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_extract_float(row.Name, "$.a")), nameof(ClickHouseFunctions.json_extract_float)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_extract_bool(row.Name, "$.a")), nameof(ClickHouseFunctions.json_extract_bool)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_extract_raw(row.Name, "$.a")), nameof(ClickHouseFunctions.json_extract_raw)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_has(row.Name, "$.a")), nameof(ClickHouseFunctions.json_has)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_length(row.Name, "$.a")), nameof(ClickHouseFunctions.json_length)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_type(row.Name, "$.a")), nameof(ClickHouseFunctions.json_type)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonExtractCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var key = "a";
        var path = "$.a";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_string(row.Name, key) }),
                "json_extract_string-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_string(row.Name, key) }),
                "simple_json_extract_string-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_value(row.Name, path) }),
                "json_value-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_exists(row.Name, path) }),
                "json_exists-captured-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_key(row.Name, key) }),
                "json_key-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_valid_json(row.Name + key) }),
                "is_valid_json-computed-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_array_length(row.Name + key) }),
                "json_array_length-computed-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_json_string(row.Name + key) }),
                "to_json_string-computed-concat"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonExtractPathAndChecksWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_value(row.Name, "$.a")), nameof(ClickHouseFunctions.json_value)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_query(row.Name, "$.a")), nameof(ClickHouseFunctions.json_query)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_exists(row.Name, "$.a")), nameof(ClickHouseFunctions.json_exists)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.is_valid_json(row.Name)), nameof(ClickHouseFunctions.is_valid_json)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.json_array_length(row.Name)), nameof(ClickHouseFunctions.json_array_length)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            var oneArg = method is nameof(ClickHouseFunctions.is_valid_json) or nameof(ClickHouseFunctions.json_array_length);
            call.CallOperands.Should().HaveCount(oneArg ? 2 : 3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseNativeJsonFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_all_paths(row.Name) }), nameof(ClickHouseFunctions.json_all_paths)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_all_paths_with_types(row.Name) }), nameof(ClickHouseFunctions.json_all_paths_with_types)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_json_string(row.Name) }), nameof(ClickHouseFunctions.to_json_string)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_dynamic_paths(row.Name) }), nameof(ClickHouseFunctions.json_dynamic_paths)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_dynamic_paths_with_types(row.Name) }), nameof(ClickHouseFunctions.json_dynamic_paths_with_types)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_shared_data_paths(row.Name) }), nameof(ClickHouseFunctions.json_shared_data_paths)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_shared_data_paths_with_types(row.Name) }), nameof(ClickHouseFunctions.json_shared_data_paths_with_types)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseDictionaryAndRegionCapturedComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var dict = "d";
        var attribute = "name";
        var key = 2;
        var region = 2u;
        var otherRegion = 3u;
        var lang = "en";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_or_null<string, long>(dict, attribute, row.Id) }),
                "dict_get_or_null-captured-dict-attribute"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_has<int>(dict, key) }),
                "dict_has-captured-key"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_is_in<int>(dict, key, key) }),
                "dict_is_in-captured-keys"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get<string, string>(dict, row.Name + attribute, attribute) }),
                "dict_get-computed-attribute"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_name(region, lang) }),
                "region_to_name-captured-operands"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_in(region, otherRegion, lang) }),
                "region_in-captured-operands"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_name(2u, row.Name + lang) }),
                "region_to_name-computed-language"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseDictionaryFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get<string, string>(row.Name, row.Name, row.Name) }), nameof(ClickHouseFunctions.dict_get)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_or_default<string, string>(row.Name, row.Name, row.Name, row.Name) }), nameof(ClickHouseFunctions.dict_get_or_default)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_or_null<string, string>(row.Name, row.Name, row.Name) }), nameof(ClickHouseFunctions.dict_get_or_null)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_all<string, string>(row.Name, row.Name, row.Name) }), nameof(ClickHouseFunctions.dict_get_all)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_all<string, string>(row.Name, row.Name, row.Name, 10UL) }), nameof(ClickHouseFunctions.dict_get_all)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_descendants<int>(row.Name, row.Id) }), nameof(ClickHouseFunctions.dict_get_descendants)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_has<int>(row.Name, row.Id) }), nameof(ClickHouseFunctions.dict_has)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_hierarchy<int>(row.Name, row.Id) }), nameof(ClickHouseFunctions.dict_get_hierarchy)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_get_children<int>(row.Name, row.Id) }), nameof(ClickHouseFunctions.dict_get_children)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dict_is_in<int>(row.Name, row.Id, row.Id) }), nameof(ClickHouseFunctions.dict_is_in)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseRegionFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_name(1u) }), nameof(ClickHouseFunctions.region_to_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_name(1u, "en") }), nameof(ClickHouseFunctions.region_to_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_city(1u) }), nameof(ClickHouseFunctions.region_to_city)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_area(1u) }), nameof(ClickHouseFunctions.region_to_area)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_district(1u) }), nameof(ClickHouseFunctions.region_to_district)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_country(1u) }), nameof(ClickHouseFunctions.region_to_country)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_continent(1u) }), nameof(ClickHouseFunctions.region_to_continent)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_top_continent(1u) }), nameof(ClickHouseFunctions.region_to_top_continent)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_to_population(1u) }), nameof(ClickHouseFunctions.region_to_population)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_hierarchy(1u) }), nameof(ClickHouseFunctions.region_hierarchy)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_in(1u, 2u) }), nameof(ClickHouseFunctions.region_in)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.region_in(1u, 2u, "en") }), nameof(ClickHouseFunctions.region_in)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonExtractParamAndSimpleWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.visit_param_extract_string(row.Name, "a") }), nameof(ClickHouseFunctions.visit_param_extract_string)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.visit_param_extract_int(row.Name, "a") }), nameof(ClickHouseFunctions.visit_param_extract_int)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.visit_param_extract_float(row.Name, "a") }), nameof(ClickHouseFunctions.visit_param_extract_float)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.visit_param_extract_bool(row.Name, "a") }), nameof(ClickHouseFunctions.visit_param_extract_bool)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.visit_param_extract_raw(row.Name, "a") }), nameof(ClickHouseFunctions.visit_param_extract_raw)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_uint(row.Name, "a") }), nameof(ClickHouseFunctions.json_extract_uint)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_raw(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_raw)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_string(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_string)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_int(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_int)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_uint(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_uint)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_float(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_float)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_json_extract_bool(row.Name, "a") }), nameof(ClickHouseFunctions.simple_json_extract_bool)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonKeyAndMergePatchWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_key(row.Name) }), nameof(ClickHouseFunctions.json_key)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_key(row.Name, row.Name) }), nameof(ClickHouseFunctions.json_key)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_key(row.Name, 1) }), nameof(ClickHouseFunctions.json_key)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_merge_patch(row.Name, row.Name) }), nameof(ClickHouseFunctions.json_merge_patch)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_merge_patch(row.Name, row.Name, row.Name) }), nameof(ClickHouseFunctions.json_merge_patch)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseJsonExtractKeysArraysWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys(row.Name) }), nameof(ClickHouseFunctions.json_extract_keys)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys(row.Name, "a") }), nameof(ClickHouseFunctions.json_extract_keys)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_array_raw(row.Name) }), nameof(ClickHouseFunctions.json_extract_array_raw)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_array_raw(row.Name, "a") }), nameof(ClickHouseFunctions.json_extract_array_raw)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys_and_values<int>(row.Name) }), nameof(ClickHouseFunctions.json_extract_keys_and_values)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys_and_values<int>(row.Name, "a") }), nameof(ClickHouseFunctions.json_extract_keys_and_values)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys_and_values_raw(row.Name) }), nameof(ClickHouseFunctions.json_extract_keys_and_values_raw)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.json_extract_keys_and_values_raw(row.Name, "a") }), nameof(ClickHouseFunctions.json_extract_keys_and_values_raw)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedJsonPathArrayWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = new[] { "a", "b" };
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.json_extract_path(row.Name, path));
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.json_extract_path) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(3);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonbMutationCapturedValueOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = new[] { "a", "b" };
        var value = "1";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_set(row.Name, path, value) }),
                "jsonb_set-captured-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_set(row.Name, path, value, false) }),
                "jsonb_set-flag-captured-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_insert(row.Name, path, row.Name + value) }),
                "jsonb_insert-concat-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_insert(row.Name, path, value, true) }),
                "jsonb_insert-flag-captured-value"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.jsonb_set_lax(row.Name, path, value, true, "use_json_null")
            }), "jsonb_set_lax-captured-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonArrayKeyOperatorComputedDocumentOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var key = "_suffix";
        var path = new[] { "a", "b" };
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_exists_any(row.Name + key, path) }),
                "json_exists_any-computed-document"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_exists_all(row.Name + key, path) }),
                "json_exists_all-computed-document"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedJsonPathArrayAcrossCallFamiliesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = new[] { "a", "b" };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_set(row.Name, path, row.Name) }), nameof(PostgresFunctions.jsonb_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_set(row.Name, path, row.Name, false) }), nameof(PostgresFunctions.jsonb_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_insert(row.Name, path, row.Name) }), nameof(PostgresFunctions.jsonb_insert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_insert(row.Name, path, row.Name, true) }), nameof(PostgresFunctions.jsonb_insert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_set_lax(row.Name, path, row.Name, true, "use_json_null") }), nameof(PostgresFunctions.jsonb_set_lax)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_exists_any(row.Name, path) }), nameof(PostgresFunctions.json_exists_any)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_exists_all(row.Name, path) }), nameof(PostgresFunctions.json_exists_all)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_to_json(path) }), nameof(PostgresFunctions.array_to_json)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresArrayScalarCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var dimensions = new[] { 2 };
        var delimiter = ",";
        var element = 2;
        var index = 1;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_to_string(values, delimiter) }),
                "array_to_string-captured-delimiter"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_position(values, element) }),
                "array_position-captured-element"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_positions(values, element) }),
                "array_positions-captured-element"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_append(values, element) }),
                "array_append-captured-element"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_fill(element, dimensions) }),
                "array_fill-captured-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.string_to_array(row.Name, delimiter) }),
                "string_to_array-captured-delimiter"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_to_string(values, row.Name + delimiter) }),
                "array_to_string-computed-delimiter"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(values, index) }),
                "array_element-captured-index"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(values, index + 1) }),
                "array_element-computed-index"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedPostgresArrayFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.cardinality(values) }), nameof(PostgresFunctions.cardinality)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_length(values, 1) }), nameof(PostgresFunctions.array_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_ndims(values) }), nameof(PostgresFunctions.array_ndims)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_lower(values, 1) }), nameof(PostgresFunctions.array_lower)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_upper(values, 1) }), nameof(PostgresFunctions.array_upper)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_to_string(values, ",") }), nameof(PostgresFunctions.array_to_string)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedPostgresArrayFamilyWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var dimensions = new[] { 2 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_position(values, 2) }), nameof(PostgresFunctions.array_position)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_append(values, 4) }), nameof(PostgresFunctions.array_append)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_prepend(0, values) }), nameof(PostgresFunctions.array_prepend)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_cat(values, values) }), nameof(PostgresFunctions.array_cat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_remove(values, 2) }), nameof(PostgresFunctions.array_remove)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_replace(values, 2, 3) }), nameof(PostgresFunctions.array_replace)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_fill(0, dimensions) }), nameof(PostgresFunctions.array_fill)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_dims(values) }), nameof(PostgresFunctions.array_dims)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_positions(values, 2) }), nameof(PostgresFunctions.array_positions)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_shuffle(values) }), nameof(PostgresFunctions.array_shuffle)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_sample(values, 2) }), nameof(PostgresFunctions.array_sample)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.trim_array(values, 2) }), nameof(PostgresFunctions.trim_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.string_to_array(row.Name!, ",")! }), nameof(PostgresFunctions.string_to_array)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedPostgresArrayOperatorsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_contains(values, values) }), nameof(PostgresFunctions.array_contains)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_contained_by(values, values) }), nameof(PostgresFunctions.array_contained_by)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_overlaps(values, values) }), nameof(PostgresFunctions.array_overlaps)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_concat(values, values) }), nameof(PostgresFunctions.array_concat)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedReferencePostgresArrayElementWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { "a", "b", "c" };
        var grid = new[,] { { "a", "b" }, { "c", "d" } };
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(values, 1) }),
                "array_element-reference-rank1"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(grid, 1, 2) }),
                "array_element-reference-rank2"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element) });
            var method = (MethodInfo)call.Symbol!;
            method.DeclaringType.Should().Be(typeof(PostgresArrayElementExtensions), label);
            method.IsStatic.Should().BeTrue(label);
            call.HasCallReceiver.Should().BeFalse(label);
            call.CallOperands.Should().HaveCount(method.GetParameters().Length, label);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            directParameters.Should().BeEquivalentTo(legacy.Parameters, label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedPostgresArrayElementWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var command = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(values, 1) });
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(3);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderAndGuardPostgresArraySortAndReverse()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };

        var sortCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_sort(values) });
        var sortAnalysis = Prepare(sortCommand);
        var sortRoot = sortAnalysis.Roots.Projection![0].Expression!;
        var sortDialect = new NextORM.Postgres.PostgresDialect(new Version(18, 0));
        var sortDirectBuild = CreateBuild(sortCommand) with { Dialect = sortDialect };
        sortDirectBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, sortCommand) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        }))
        {
            var direct = RenderWith(sortDirectBuild, sortRoot, predicate: false, ir: true);
            var legacyBuild = CreateBuild(sortCommand) with { Dialect = sortDialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, sortRoot, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }

        var reverseCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_reverse(values) });
        var reverseAnalysis = Prepare(reverseCommand);
        var reverseRoot = reverseAnalysis.Roots.Projection![0].Expression!;
        var reverseDirectBuild = CreateBuild(reverseCommand) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        reverseDirectBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var reverseLegacyBuild = CreateBuild(reverseCommand) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        reverseLegacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var directMessage = FluentActions.Invoking(() => RenderWith(reverseDirectBuild, reverseRoot, predicate: false, ir: true))
            .Should().Throw<NotSupportedException>().Which.Message;
        var legacyMessage = FluentActions.Invoking(() => RenderWith(reverseLegacyBuild, reverseRoot, predicate: false, ir: false))
            .Should().Throw<NotSupportedException>().Which.Message;
        directMessage.Should().Be(legacyMessage);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedInlineLiteralPostgresArrayElementWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(row => new { V = SqlFunctions.Postgres.array_element(new[] { 1, 2, 3 }, 1) });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("inline literal Postgres array_element");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        directSql.Should().Be(legacy.Sql);
        directParameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresAnyAllArrayQuantifiersWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Where(row => SqlFunctions.Postgres.any(row.Id, values)), "any-predicate"),
            (ctx.From<TypedOpEntity>().Where(row => SqlFunctions.Postgres.all(row.Id, values)), "all-predicate"),
            (ctx.From<TypedOpEntity>().Where(row => row.Id == SqlFunctions.Postgres.any(values)), "any-value"),
            (ctx.From<TypedOpEntity>().Where(row => row.Id == SqlFunctions.Postgres.all(values)), "all-value"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Where!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var direct = RenderWith(directBuild, root, predicate: true, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: true, ir: false);
            direct.Sql.Should().Be(legacy.Sql, label);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters, label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderMappedPostgresArrayElementColumnsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(row.Values, 1) }),
                "array_element-value-column"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(row.Keys, 1) }),
                "array_element-reference-column"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(SqlFunctions.Column<int[]>(row, "values"), 1) }),
                "array_element-marker-column"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element) });
            var method = (MethodInfo)call.Symbol!;
            method.Name.Should().Be(nameof(PostgresFunctions.array_element), label);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpMapEntity));
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedHighRankPostgresArrayElementWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var rank5 = new int[1, 1, 1, 1, 1];
        var rank6 = new int[1, 1, 1, 1, 1, 1];
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(rank5, 1, 1, 1, 1, 1) }),
                "array_element-rank5"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(rank6, 1, 1, 1, 1, 1, 1) }),
                "array_element-rank6"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element) });
            var method = (MethodInfo)call.Symbol!;
            method.DeclaringType.Should().Be(typeof(PostgresFunctions), label);
            method.IsStatic.Should().BeFalse(label);
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(method.GetParameters().Length + 1, label);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            directParameters.Should().BeEquivalentTo(legacy.Parameters, label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedTwoDimensionalArrayElementWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var grid = new[,] { { 1, 2 }, { 3, 4 } };
        var command = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(grid, 1, 2) });
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo { Name: nameof(PostgresFunctions.array_element) });
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(4);
        var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedJsonAccessKeysWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var stringKey = "a";
        var intKey = 1;
        var path = new[] { "a", "b" };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get(row.Name, stringKey) }), nameof(PostgresFunctions.json_get)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get(row.Name, intKey) }), nameof(PostgresFunctions.json_get)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_text(row.Name, stringKey) }), nameof(PostgresFunctions.json_get_text)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_text(row.Name, intKey) }), nameof(PostgresFunctions.json_get_text)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_path(row.Name, path) }), nameof(PostgresFunctions.json_get_path)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_get_path_text(row.Name, path) }), nameof(PostgresFunctions.json_get_path_text)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderCapturedClickHouseArrayFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.length(values) }), nameof(ClickHouseFunctions.length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.has(values, 2) }), nameof(ClickHouseFunctions.has)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.index_of(values, 2) }), nameof(ClickHouseFunctions.index_of)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.has_any(values, values) }), nameof(ClickHouseFunctions.has_any)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.has_all(values, values) }), nameof(ClickHouseFunctions.has_all)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.starts_with(values, values) }), nameof(ClickHouseFunctions.starts_with)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ends_with(values, values) }), nameof(ClickHouseFunctions.ends_with)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.has_substr(values, values) }), nameof(ClickHouseFunctions.has_substr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_distinct(values) }), nameof(ClickHouseFunctions.array_distinct)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            direct.Parameters.Should().BeEquivalentTo(legacy.Parameters);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldDispatchSessionAndUuidFunctionsFromSymbols()
    {
        using var ctx = CreateContext();
        var session = ctx.From<TypedOpEntity>().Select(_ => SqlFunctions.Sql.current_user());
        var uuid = ctx.From<TypedOpEntity>().Select(_ => SqlFunctions.Sql.gen_random_uuid());
        var sessionRoot = Prepare(session).Roots.Projection![0].Expression!;
        var sessionBuild = CreateBuild(session) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        sessionBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var sessionDirect = RenderWith(sessionBuild, sessionRoot, predicate: false, ir: true);
        var sessionLegacyBuild = CreateBuild(session) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        sessionLegacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        sessionDirect.Sql.Should().Be(RenderWith(sessionLegacyBuild, sessionRoot, predicate: false, ir: false).Sql);

        var uuidRoot = Prepare(uuid).Roots.Projection![0].Expression!;
        var uuidBuild = CreateBuild(uuid) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        uuidBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var uuidDirect = RenderWith(uuidBuild, uuidRoot, predicate: false, ir: true);
        var uuidLegacyBuild = CreateBuild(uuid) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        uuidLegacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        uuidDirect.Sql.Should().Be(RenderWith(uuidLegacyBuild, uuidRoot, predicate: false, ir: false).Sql);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeDecodedDateArithmeticWithMath()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(x => x.Created.AddDays(Math.Abs(2.0)).AddHours(3));
        var analysis = Prepare(command);
        AssertIrMatchesLegacy(command, analysis.Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void PreparingQuery_ShouldRenderNestedMathThroughDialectDispatch()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => Math.Sign(Math.Abs(x.Id)));
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Contain("sign(abs(");
    }

    [Fact]
    public void SqlCompiler_ShouldComposeDecodedCallsWithArithmeticAndComparison()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => Math.Abs(x.Id) + 1 > AbsSql(LengthSql(x.Name!)))
            .Select(x => x.Id);
        var root = Prepare(command).Roots.Where!;
        AssertIrMatchesLegacy(command, root, predicate: true);
    }

    [Fact]
    public void PreparingQuery_ShouldRenderNestedAttributedCallWithNumericResult()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => AbsSql(LengthSql(x.Name!)));
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0);
        prepared.DbCommand.CommandText.Should().Match("*abs(length(*name))*");
    }

    [Fact]
    public void SqlCompiler_ShouldEmitStartsWithOverloadsDirectly()
    {
        using var ctx = CreateContext();
        var simple = ctx.From<TypedOpEntity>().Where(x => x.Name!.StartsWith("a%")).Select(x => x.Id);
        var ordinal = ctx.From<TypedOpEntity>()
            .Where(x => x.Name!.StartsWith("a%", StringComparison.OrdinalIgnoreCase)).Select(x => x.Id);
        AssertIrMatchesLegacy(simple, Prepare(simple).Roots.Where!, predicate: true);
        AssertIrMatchesLegacy(ordinal, Prepare(ordinal).Roots.Where!, predicate: true);
    }

    [Fact]
    public void PreparingQuery_ShouldEmitCapturedPatternThroughDecodedCall()
    {
        using var ctx = CreateContext();
        var prefix = "al";
        var command = ctx.From<TypedOpEntity>().Where(x => x.Name!.StartsWith(prefix)).Select(x => x.Id);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        calls.Should().BeGreaterThan(0, "legacy fallback does not emit a decoded call");
        prepared.DbCommand.CommandText.Should().Contain("like");
    }

    [Fact]
    public void SqlCompiler_ShouldBindCapturedStartsWithPatternDirectly()
    {
        using var ctx = CreateContext();
        var prefix = "al";
        var command = ctx.From<TypedOpEntity>().Where(x => x.Name!.StartsWith(prefix)).Select(x => x.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedRegexComputedAndCapturedInputOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label, bool Predicate)[]
        {
            (ctx.From<TypedOpEntity>()
                .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.Name! + suffix, "^a"))
                .Select(x => x.Id), "regex-ismatch-computed-input", true),
            (ctx.From<TypedOpEntity>()
                .Select(x => System.Text.RegularExpressions.Regex.Replace(x.Name! + suffix, "a", "b")),
                "regex-replace-computed-input", false),
            (ctx.From<TypedOpEntity>()
                .Where(x => new System.Text.RegularExpressions.Regex("^a").IsMatch(x.Name! + suffix))
                .Select(x => x.Id), "regex-instance-ismatch-computed-input", true),
        };
        foreach (var (command, label, predicate) in commands)
        {
            var analysis = Prepare(command);
            var root = predicate ? analysis.Roots.Where! : analysis.Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = predicate
                ? directBuild.CreateWhereVisitor(typeof(TypedOpEntity), 0, true)
                : directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhereRenderer_ShouldDispatchNestedRegexThroughPostgresDialect(bool instance)
    {
        using var ctx = CreateContext();
        var command = instance
            ? ctx.From<TypedOpEntity>()
                .Where(x => new System.Text.RegularExpressions.Regex("^b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    .IsMatch(new System.Text.RegularExpressions.Regex("a").Replace(x.Name!, "b")))
                .Select(x => x.Id)
            : ctx.From<TypedOpEntity>()
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(
                System.Text.RegularExpressions.Regex.Replace(x.Name!, "a", "b"), "^b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(x => x.Id);
        var root = Prepare(command).Roots.Where!;
        var build = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(CreatePostgresRegexBuild(command), root, predicate: true, ir: false);
        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var sql = new System.Text.StringBuilder();
        SqlSourceRenderer.MakeWhere(in build, sql, typeof(TypedOpEntity), root, 0, true);
        calls.Should().Be(1, "decoded operations: {0}", string.Join("; ",
            Decode(command.Prep!.Analysis!, root).Select(op =>
                $"{op.NodeType}/{op.ResultType.Name}/{op.Symbol?.Name}/{op.Operand.Kind}/{op.Operand.LiteralValue?.GetType().Name}")));
        sql.ToString().Should().Be(legacy.Sql);
    }

    private static SqlBuildContext CreatePostgresRegexBuild(QueryCommand command)
    {
        var build = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        return build;
    }

    [Fact]
    public void PreparingComputedWindowFraction_ShouldValidateCurrentValueOnPlanHit()
    {
        using var ctx = new SqlServerDataContext("Server=localhost", new DataContextBuilder());
        DbPreparedQueryCommand<int>? first = null;
        foreach (var fraction in new[] { 0.25, 0.75, double.NaN })
        {
            var probe = new WindowFractionProbe(fraction);
            var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.percentile_cont(
                ComputeWindowFraction(probe.Fraction), row.Id).Over(
                    () => row.ParentId, (Expression<Func<object?>>?)null, null));
            var calls = 0;
            var lookups = 0;
            var publications = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (!ReferenceEquals(item.Command, command))
                    return;
                if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted) calls++;
                if (item.Stage == QueryIrDiagnostics.Stage.PlanLookup) lookups++;
                if (item.Stage == QueryIrDiagnostics.Stage.PlanPublish) publications++;
            });
            var prepare = () => ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            if (double.IsNaN(fraction))
            {
                prepare.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("fraction")
                    .WithMessage("The fraction for percentile_cont on SQL Server must be finite and between 0 and 1 inclusive.*");
                calls.Should().Be(0);
                lookups.Should().Be(0, "the unsafe fraction must be rejected before plan lookup");
            }
            else
            {
                var invocation = prepare();
                var plan = BoundQueryInvocation<int>.GetPlan(invocation)!;
                command.HasUnkeyedSqlShape.Should().BeTrue();
                calls.Should().Be(1, "the baseline validates the current fraction during shape rendering before lookup");
                lookups.Should().Be(1);
                if (first is null)
                    publications.Should().Be(1);
                else
                {
                    plan.Should().BeSameAs(first);
                    publications.Should().Be(0);
                }
                first ??= plan;
                var value = invocation is BoundQueryInvocation<int> bound
                    ? bound.Values.Should().ContainSingle().Which
                    : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Should().ContainSingle().Which.Value;
                value.Should().Be(fraction);
                plan.DbCommand.CommandText.Should().Contain("within group");
            }
            probe.Reads.Should().Be(1);
        }
    }

    private static double ComputeWindowFraction(double value) => value;

    private sealed class WindowFractionProbe(double fraction)
    {
        public int Reads { get; private set; }
        public double Fraction { get { Reads++; return fraction; } }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderOrderedSetWindowsWithoutFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            Percentile = SqlFunctions.Sql.percentile_cont(0.25, row.Id).Over(
                () => row.ParentId, (Expression<Func<object?>>?)null, null),
            Median = SqlFunctions.SqlServer.median(row.Id).Over(
                () => row.ParentId, (Expression<Func<object?>>?)null, null),
        });
        foreach (var column in Prepare(command).Roots.Projection!)
        {
            var root = column.Expression!;
            var ir = RenderWith(Build(), root, predicate: false, ir: true);
            var legacy = RenderWith(Build(), root, predicate: false, ir: false);
            ir.Sql.Should().Be(legacy.Sql).And.Contain("within group");
            SerializeParameters(ir.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        SqlBuildContext Build()
        {
            var build = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            return build;
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderParameterizedProviderWindowWithoutFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row =>
            SqlFunctions.ClickHouse.exponential_time_decayed_sum(60L, row.Id, row.Created)
                .Over(() => row.ParentId, () => row.Created, null));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var typed = Render(true);
        var legacy = Render(false);
        typed.Sql.Should().Be(legacy.Sql).And.Contain("exponentialTimeDecayedSum(60)(");
        SerializeParameters(typed.Parameters).Should().Be(SerializeParameters(legacy.Parameters));

        (string Sql, List<Parameter> Parameters) Render(bool ir)
        {
            var build = CreateBuild(command) with { Dialect = NextORM.ClickHouse.ClickHouseDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            return RenderWith(build, root, predicate: false, ir);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderNamedNullTreatmentAndProviderAverageWithoutFallback()
    {
        using var ctx = CreateContext();
        var named = ctx.From<TypedOpEntity>()
            .Select(row => SqlFunctions.Sql.lag(row.Id).IgnoreNulls().Over("w"));
        var respect = ctx.From<TypedOpEntity>()
            .Select(row => SqlFunctions.Sql.lag(row.Id).RespectNulls().Over("w"));
        var average = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.avg_over(row.Id)
            .Over(() => row.ParentId, () => row.Id, WindowFrame.Rows(2, 1)));
        Compare(named, new NextORM.Postgres.PostgresDialect(new Version(19, 0)));
        Compare(respect, new NextORM.Postgres.PostgresDialect(new Version(19, 0)));
        Compare(average, NextORM.ClickHouse.ClickHouseDialect.Instance);

        static void Compare(QueryCommand command, ISqlDialect dialect)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var current = Render(true);
            var legacy = Render(false);
            current.Sql.Should().Be(legacy.Sql);
            SerializeParameters(current.Parameters).Should().Be(SerializeParameters(legacy.Parameters));

            (string Sql, List<Parameter> Parameters) Render(bool ir)
            {
                var build = CreateBuild(command) with { Dialect = dialect };
                build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                return RenderWith(build, root, predicate: false, ir);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparingFoldedValue_ShouldBindCurrentGetterValuesOnCacheHit(bool useCall)
    {
        using var ctx = CreateContext();
        foreach (var cached in new[] { false, true })
        {
            DbPreparedQueryCommand<DateTime>? first = null;
            DateTime? firstValue = null;
            foreach (var year in new[] { 2025, 2026 })
            {
                var probe = new ComputedDateProbe(year);
                var command = useCall
                    ? ctx.From<TypedOpEntity>().Select(_ => ComputeDate(probe.Year, probe.Month))
                    : ctx.From<TypedOpEntity>().Select(_ => new DateTime(probe.Year, probe.Month, 1));
                var calls = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted && ReferenceEquals(item.Command, command))
                        calls++;
                });
                var prepared = ctx.GetPreparedQueryCommand(command, false, cached, TestContext.Current.CancellationToken);
                var plan = BoundQueryInvocation<DateTime>.GetPlan(prepared)!;
                if (cached && first is not null)
                {
                    plan.Should().BeSameAs(first);
                    calls.Should().Be(0);
                }
                else
                    calls.Should().Be(1);
                first ??= plan;
                firstValue ??= new DateTime(year, 3, 1);
                plan.DbCommand.CommandText.Should().Be(first.DbCommand.CommandText);
                var value = prepared is BoundQueryInvocation<DateTime> invocation
                    ? invocation.Values.Should().ContainSingle().Which
                    : cached ? firstValue
                        : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Should().ContainSingle().Which.Value;
                value.Should().Be(new DateTime(year, 3, 1),
                    "published cache hits carry invocation values; uncached plans carry current local seeds");
                probe.Reads.Should().Equal("year", "month");
            }
        }
    }

    private static DateTime ComputeDate(int year, int month) => new(year, month, 1);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void PreparingNestedInstanceFold_ShouldPreserveReceiverAndArgumentReadsOnHitAndMiss(int sqlCall)
    {
        using var ctx = CreateContext();
        foreach (var cache in new[] { false, true })
        {
            DbPreparedQueryCommand<int>? first = null;
            foreach (var input in new[] { 7, 19 })
            {
                var probe = new ComputedInstanceProbe(input);
                var command = sqlCall switch
                {
                    1 => ctx.From<TypedOpEntity>().Select(row => row.Id + Math.Abs(probe.Receiver.Combine(probe.Left, probe.Right))),
                    2 => ctx.From<TypedOpEntity>().Select(row => row.Id + AbsSql(probe.Receiver.Combine(probe.Left, probe.Right))),
                    _ => ctx.From<TypedOpEntity>().Select(row => row.Id + probe.Receiver.Combine(probe.Left, probe.Right)),
                };
                var direct = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        direct++;
                });
                var invocation = ctx.GetPreparedQueryCommand(command, false, cache, TestContext.Current.CancellationToken);
                var plan = BoundQueryInvocation<int>.GetPlan(invocation)!;
                if (cache && first is not null)
                {
                    plan.Should().BeSameAs(first);
                    direct.Should().Be(0);
                }
                else
                    direct.Should().Be(1);
                first ??= plan;
                plan.DbCommand.CommandText.Should().Be(first.DbCommand.CommandText);
                if (sqlCall != 0)
                    plan.DbCommand.CommandText.Should().Contain("abs(");
                var value = invocation is BoundQueryInvocation<int> bound
                    ? bound.Values.Should().ContainSingle().Which
                    : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Should().ContainSingle().Which.Value;
                value.Should().Be(input * 10 + 3);
                probe.Reads.Should().Equal("receiver", "left", "right");
            }
        }
    }

    private sealed class ComputedInstanceProbe(int input)
    {
        public List<string> Reads { get; } = [];
        public InstanceCalculator Receiver { get { Reads.Add("receiver"); return new(); } }
        public int Left { get { Reads.Add("left"); return input; } }
        public int Right { get { Reads.Add("right"); return 3; } }
    }

    private sealed class InstanceCalculator
    {
        public int Combine(int left, int right) => left * 10 + right;
    }

    private sealed class ComputedDateProbe(int year)
    {
        public List<string> Reads { get; } = [];
        public int Year { get { Reads.Add("year"); return year; } }
        public int Month { get { Reads.Add("month"); return 3; } }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedAggregateWindowsWithScalarOperands()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            Sum = SqlFunctions.Sql.sum_over(Math.Abs(row.Id)).Over(
                () => row.ParentId, () => row.Id, WindowFrame.Rows(2, 1)),
            Count = SqlFunctions.Sql.count_over().Over(null, (Expression<Func<object?>>?)null, null),
        });
        var projection = Prepare(command).Roots.Projection!;
        projection.Should().HaveCount(2);
        foreach (var column in projection)
            AssertIrMatchesLegacy(command, column.Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedWindowComputedAndCapturedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 1;
        var buckets = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.sum_over(row.Id + 1).Over() }),
                "aggregate-arithmetic-argument"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.lag(row.Id, offset).Over() }),
                "window-captured-offset-argument"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.ntile(buckets).Over() }),
                "ranking-captured-argument"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.row_number().Over(
                    () => row.ParentId + offset,
                    () => row.Id * 2,
                    null)
            }), "inline-computed-key-arithmetic"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void PreparingCapturedWindowName_ShouldUseCurrentValidatedIdentifierAndPlan()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? first = null;
        foreach (var name in new[] { "w_first", "w_second", "w_first", "invalid name" })
        {
            var probe = new WindowNameProbe(name);
            var rows = ctx.From<TypedOpEntity>();
            var command = rows.Window("w_first", orderBy: [rows.Asc(row => row.Id)])
                .Window("w_second", orderBy: [rows.Asc(row => row.ParentId)])
                .Select(_ => SqlFunctions.Sql.row_number().Over(probe.Name));
            var calls = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    calls++;
            });
            var prepare = () => ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            if (name == "invalid name")
            {
                prepare.Should().Throw<ArgumentException>().WithParameterName("node");
                calls.Should().Be(0);
            }
            else
            {
                var prepared = prepare();
                var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
                calls.Should().Be(1);
                plan.DbCommand.CommandText.Should().Contain($"over {name}");
                plan.DbCommand.Parameters.Count.Should().Be(0);
                if (first is null)
                    first = plan;
                else if (name == "w_first")
                    plan.Should().BeSameAs(first);
                else
                    plan.Should().NotBeSameAs(first);
            }
            probe.Reads.Should().Be(1);
        }
    }

    private sealed class WindowNameProbe(string name)
    {
        public int Reads { get; private set; }
        public string Name { get { Reads++; return name; } }
    }

    [Fact]
    public void PreparingCapturedWindowOrder_ShouldLowerCurrentBodyAndReuseMatchingPlan()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? first = null;
        foreach (var variant in new[] { 1, 2, 1, 3 })
        {
            var captured = variant == 3 ? 17 : 5;
            Expression<Func<object?>> body = variant switch
            {
                1 => () => 1,
                2 => () => 2,
                _ => () => captured / 2,
            };
            var probe = new WindowOrderProbe(new WindowOrder(body, OrderDirection.Desc));
            var command = ctx.From<TypedOpEntity>().Select(_ => SqlFunctions.Sql.row_number().Over(probe.Order, null));
            var calls = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    calls++;
            });
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
            probe.Reads.Should().Be(1);
            if (variant == 3)
            {
                calls.Should().Be(1, "integral division is emitted from the decoded key tree");
                plan.DbCommand.CommandText.Should().Contain("order by ").And.Contain(" / 2").And.Contain(" desc");
                var bound = prepared as BoundQueryInvocation<int>;
                bound.Should().NotBeNull();
                bound!.Values.Select(value => (int)value!).Should().Contain(17);
                continue;
            }
            var analysis = command.Prep!.Analysis!;
            var decoded = Decode(analysis, analysis.Roots.Projection![0].Expression!);
            calls.Should().Be(1, "variant={0}; decoded operations: {1}; SQL={2}", variant,
                string.Join("; ", decoded.Select(op => $"{op.NodeType}/{op.Operand.Kind}/{op.Operand.SlotIndex}/{op.Symbol?.Name}")),
                plan.DbCommand.CommandText);
            plan.DbCommand.CommandText.Should().Contain($"order by {variant} desc");
            plan.DbCommand.Parameters.Count.Should().Be(0);
            if (first is null)
                first = plan;
            else if (variant == 1)
                plan.Should().BeSameAs(first);
            else
                plan.Should().NotBeSameAs(first);
        }
    }

    private sealed class WindowOrderProbe(WindowOrder order)
    {
        public int Reads { get; private set; }
        public WindowOrder Order { get { Reads++; return order; } }
    }

    [Fact]
    public void PreparingTwoCapturedWindowSpecifications_ShouldBindCurrentKeysInClauseOrder()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? first = null;
        foreach (var input in new[] { 5, 17 })
        {
            var probe = new BoundWindowKeyProbe(input);
            var command = ctx.From<TypedOpEntity>().Select(_ =>
                SqlFunctions.Sql.row_number().Over(probe.Partitions, probe.Orders, probe.Frame));
            var calls = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    calls++;
            });
            var invocation = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<int>.GetPlan(invocation)!;
            calls.Should().Be(1);
            if (first is not null)
                plan.Should().BeSameAs(first);
            first ??= plan;
            var values = invocation is BoundQueryInvocation<int> bound
                ? bound.Values
                : plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value).ToArray();
            values.Should().HaveCount(2);
            values[0].Should().Be(input,
                $"SQL carries the +2 expression over the live bound leaf; input={input}, prepared={invocation.GetType().Name}, getters={string.Join(",", probe.Reads)}, SQL={plan.DbCommand.CommandText}");
            values[1].Should().Be(input + 1);
            plan.DbCommand.CommandText.Should().Contain(" + 2)").And.Contain("rows between 2 preceding and 0 following");
            probe.Reads.Should().Equal("partitions", "orders", "frame", "partition-key", "order-key");

            probe.Reads.Clear();
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, command.Prep!.Analysis!.Roots.Projection![0].Expression!, predicate: false, ir: false);
            legacy.Parameters.Select(p => p.Value).Should().Equal(values);
            probe.Reads.Should().Equal("partitions", "orders", "frame", "partition-key", "order-key");
            var expected = legacy.Sql;
            var actual = plan.DbCommand.CommandText;
            for (var i = 0; i < legacy.Parameters.Count; i++)
            {
                var marker = $"<binding{i}>";
                expected = expected.Replace(SqliteDialect.Instance.MakeParam(legacy.Parameters[i].Name), marker, StringComparison.Ordinal);
                actual = actual.Replace(SqliteDialect.Instance.MakeParam(plan.DbCommand.Parameters[i].ParameterName),
                    marker, StringComparison.Ordinal);
            }
            actual.Should().Contain(expected);
        }
    }

    private sealed class BoundWindowKeyProbe(int input)
    {
        public List<string> Reads { get; } = [];
        public int PartitionValue { get { Reads.Add("partition-key"); return input; } }
        public int OrderValue { get { Reads.Add("order-key"); return input + 1; } }
        public Expression<Func<object?>>[] Partitions
        {
            get { Reads.Add("partitions"); return [() => PartitionValue + 2]; }
        }
        public WindowOrder[] Orders
        {
            get { Reads.Add("orders"); return [new WindowOrder(() => OrderValue + 2, OrderDirection.Desc)]; }
        }
        public WindowFrame Frame
        {
            get { Reads.Add("frame"); return WindowFrame.Rows(2, 0); }
        }
    }

    [Fact]
    public void PreparingCapturedWindowFrame_ShouldUseCurrentShapeAndReadGetterOnce()
    {
        using var ctx = CreateContext();
        DbPreparedQueryCommand<int>? first = null;
        foreach (var preceding in new[] { 1, 2, 1 })
        {
            var probe = new WindowFrameProbe(preceding);
            var command = ctx.From<TypedOpEntity>().Select(row =>
                SqlFunctions.Sql.sum_over(row.Id).Over(SqlFunctions.Sql.asc(() => row.ParentId), probe.Frame));
            var calls = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    calls++;
            });
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);
            var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
            calls.Should().Be(1);
            probe.Reads.Should().Be(1);
            command.HasUnkeyedSqlShape.Should().BeTrue();
            plan.DbCommand.CommandText.Should().Contain($"rows between {preceding} preceding and 0 following");
            plan.DbCommand.Parameters.Count.Should().Be(0);
            if (first is null)
                first = plan;
            else if (preceding == 1)
                plan.Should().BeSameAs(first);
            else
                plan.Should().NotBeSameAs(first);
            var root = command.Prep!.Analysis!.Roots.Projection![0].Expression!;
            AssertIrMatchesLegacy(command, root, predicate: false);
            probe.Reads.Should().Be(3, "the direct and legacy comparison each reads the frame once");
        }
    }

    private sealed class WindowFrameProbe(int preceding)
    {
        public int Reads { get; private set; }
        public WindowFrame Frame { get { Reads++; return WindowFrame.Rows(preceding, 0); } }
    }

    [Fact]
    public void PreparingWindowFrameFactories_ShouldUseDecodedBoundsAndExclusion()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            Groups = SqlFunctions.Sql.sum_over(row.Id).Over(
                SqlFunctions.Sql.asc(() => row.ParentId),
                WindowFrame.Groups(WindowFrameBound.Preceding(2), WindowFrameBound.CurrentRow)
                    .WithExclusion(WindowFrameExclusion.NoOthers)),
            Range = SqlFunctions.Sql.sum_over(row.Id).Over(
                SqlFunctions.Sql.asc(() => row.ParentId), WindowFrame.RangeUnboundedPrecedingToCurrentRow),
        });

        var calls = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                calls++;
        });
        var sql = ReadSql(command);
        calls.Should().Be(2);
        sql.Should().Contain("order by parent_id groups between 2 preceding and current row exclude no others")
            .And.Contain("order by parent_id range between unbounded preceding and current row");
        foreach (var projection in command.Prep!.Analysis!.Roots.Projection!)
            AssertIrMatchesLegacy(command, projection.Expression!, predicate: false);

        string ReadSql<T>(QueryCommand<T> query) => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(
            query, false, false, TestContext.Current.CancellationToken)).DbCommand.CommandText;
    }

    [Fact]
    public void SqlCompiler_ShouldDispatchOrderOnlyOverloadsByDescriptor()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            Single = SqlFunctions.Sql.row_number().Over(SqlFunctions.Sql.desc(() => row.Id), null),
            Array = SqlFunctions.Sql.row_number().Over(
                new[] { SqlFunctions.Sql.desc(() => row.Id), SqlFunctions.Sql.asc(() => row.ParentId) },
                WindowFrame.Rows(2, 1)),
        });
        foreach (var projection in Prepare(command).Roots.Projection!)
            AssertIrMatchesLegacy(command, projection.Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedWindowKeyArraysDirectionsAndRows()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => SqlFunctions.Sql.row_number().Over(
            new Expression<Func<object?>>[] { () => x.ParentId, () => x.Name },
            new[] { SqlFunctions.Sql.desc(() => x.Id), SqlFunctions.Sql.asc(() => x.ParentId) },
            WindowFrame.Rows(2, 1)));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedWindowKeysAndFrame()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x =>
            SqlFunctions.Sql.row_number().Over(() => x.ParentId, () => x.Id, WindowFrame.RowsUnboundedPrecedingToCurrentRow));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
    }

    [Fact]
    public void WhereRenderer_ShouldComposeDecodedRowComparisonWithoutFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => Tuple.Create(x.Id, x.ParentId) == Tuple.Create(1, 2)).Select(x => x.Id);
        var root = Prepare(command).Roots.Where!;
        AssertIrMatchesLegacy(command, root, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldUseDecodedInlineTupleElement()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Where(x => Tuple.Create(x.Id, x.ParentId).Item2 > 1)
            .Select(x => x.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderRankingWindowFromDecodedReceiver()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(_ => SqlFunctions.Sql.row_number().Over(null, (Expression<Func<object?>>?)null, null));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
    }

    [SqlFunction("row_to_json")]
    private static string RowJson(Tuple<int, string?> value) => throw new NotSupportedException();

    [Fact]
    public void SqlCompiler_ShouldRenderStructuredTupleOperandThroughDialect()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => RowJson(Tuple.Create(x.Id, x.Name)));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var typed = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: true);
        var legacy = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: false);
        typed.Sql.Should().Be(legacy.Sql);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedTupleOperandsWithCapturedAndComputedFieldsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var suffix = "z";
        var projection = ctx.From<TypedOpEntity>()
            .Select(row => new { V = RowJson(Tuple.Create(row.Id + offset, (string?)(row.Name + suffix))) });
        var projectionRoot = Prepare(projection).Roots.Projection![0].Expression!;
        var postgresDirect = CreateBuild(projection) with { Dialect = PostgresDialect.Instance };
        postgresDirect.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var postgresDirectVisitor = postgresDirect.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(postgresDirectVisitor, projectionRoot, predicate: false).Should().BeTrue("structured tuple operand");
        var postgresLegacy = CreateBuild(projection) with { Dialect = PostgresDialect.Instance };
        postgresLegacy.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var postgresRendered = RenderWith(postgresLegacy, projectionRoot, predicate: false, ir: false);
        postgresDirectVisitor.ToString().Should().Be(postgresRendered.Sql);
        SerializeParameters(postgresDirect.Params).Should().Be(SerializeParameters(postgresRendered.Parameters));

        var tupleElement = ctx.From<TypedOpEntity>()
            .Select(row => Tuple.Create(row.Id, row.ParentId + offset).Item2);
        var elementRoot = Prepare(tupleElement).Roots.Projection![0].Expression!;
        var elementDirect = CreateBuild(tupleElement);
        elementDirect.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var elementVisitor = elementDirect.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(elementVisitor, elementRoot, predicate: false).Should().BeTrue("inline tuple element");
        var elementLegacy = CreateBuild(tupleElement);
        elementLegacy.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var elementRendered = RenderWith(elementLegacy, elementRoot, predicate: false, ir: false);
        elementVisitor.ToString().Should().Be(elementRendered.Sql);
        SerializeParameters(elementDirect.Params).Should().Be(SerializeParameters(elementRendered.Parameters));

        var comparison = ctx.From<TypedOpEntity>()
            .Where(row => Tuple.Create(row.Id + offset, row.ParentId) == Tuple.Create(1, 2))
            .Select(row => row.Id);
        var comparisonRoot = Prepare(comparison).Roots.Where!;
        var comparisonDirect = CreateBuild(comparison);
        comparisonDirect.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var comparisonVisitor = comparisonDirect.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(comparisonVisitor, comparisonRoot, predicate: true).Should().BeTrue("tuple comparison");
        var comparisonLegacy = CreateBuild(comparison);
        comparisonLegacy.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var comparisonRendered = RenderWith(comparisonLegacy, comparisonRoot, predicate: true, ir: false);
        comparisonVisitor.ToString().Should().Be(comparisonRendered.Sql);
        SerializeParameters(comparisonDirect.Params).Should().Be(SerializeParameters(comparisonRendered.Parameters));

        var clickHouseTuple = ctx.From<TypedOpTupleEntity>()
            .Select(row => new
            {
                V = SqlFunctions.ClickHouse.flatten_tuple(Tuple.Create(
                    row.Id + offset, Tuple.Create(row.Same.Item1 * offset, row.Same.Item2)))
            });
        var clickHouseRoot = Prepare(clickHouseTuple).Roots.Projection![0].Expression!;
        var clickHouseDirect = CreateBuild(clickHouseTuple) with { Dialect = ClickHouseDialect.Instance };
        clickHouseDirect.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
        using var clickHouseDirectVisitor = clickHouseDirect.CreateColumnVisitor(typeof(TypedOpTupleEntity), 0, true);
        IrSqlCompiler.TryEmit(clickHouseDirectVisitor, clickHouseRoot, predicate: false).Should().BeTrue("clickhouse tuple function");
        var clickHouseLegacy = CreateBuild(clickHouseTuple) with { Dialect = ClickHouseDialect.Instance };
        clickHouseLegacy.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
        var clickHouseRendered = RenderWith(clickHouseLegacy, clickHouseRoot, predicate: false, ir: false, typeof(TypedOpTupleEntity));
        clickHouseDirectVisitor.ToString().Should().Be(clickHouseRendered.Sql);
        SerializeParameters(clickHouseDirect.Params).Should().Be(SerializeParameters(clickHouseRendered.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresRangeComputedScalarBoundsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.int4range(row.Id + offset, offset + 10)
            }), "int4range-computed-bounds"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.int4range(row.Id * offset, offset + 10, "[]")
            }), "int4range-computed-bounds-with-bounds-argument"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedNullSafeComparisonComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.is_distinct_from(row.Id + offset, row.ParentId)
            }), "distinct-arithmetic-operand"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.is_not_distinct_from(row.Name + suffix, "x")
            }), "not-distinct-concat-operand"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedProviderScalarComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var start = 1;
        var length = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.normalize(row.Name!.Substring(start, length), "NFD")
            }), "postgres-normalize-computed-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.concat_ws("-", row.Name!.Substring(start, length), row.Id)
            }), "concat-ws-computed-element"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresJsonAccessComputedKeysWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "z";
        var offset = 1;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.json_get(row.Name, row.Name + suffix)
            }), "json-get-computed-string-key"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.json_get_text(row.Name, row.ParentId + offset)
            }), "json-get-text-computed-integer-key"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVectorComputedScalarOperandsWithoutSourceFallback()
    {
        using var ctx = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=postgres;Password=postgres",
            new DataContextBuilder());
        var offset = 1;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpVectorEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.subvector(row.Value, 2 + offset, 3)
            }), "subvector-computed-start"),
            (ctx.From<TypedOpVectorEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.subvector(row.Value, 2, 2 + offset)
            }), "subvector-computed-count"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpVectorEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpVectorEntity));
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlScalarComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var start = 1;
        var length = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.MySql.substring_index(row.Name!.Substring(start, length), ".", 2)
            }), "mysql-substring-index-computed-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.MySql.find_in_set(row.Name + suffix, "a,b,c")
            }), "mysql-find-in-set-computed-concat"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseScalarComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "z";
        var command = ctx.From<TypedOpStringEntity>()
            .Select(row => new { V = SqlFunctions.ClickHouse.overlay(row.Text + suffix, "XY", 2) });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpStringEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("clickhouse overlay computed input");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpStringEntity));
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseDateComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var days = 2;
        var command = ctx.From<TypedOpEntity>()
            .Select(row => new { V = SqlFunctions.ClickHouse.to_day_of_year(row.Created.AddDays(days)) });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("clickhouse date computed input");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteScalarComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var start = 1;
        var length = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sqlite.hex(row.Name + suffix)
            }), "sqlite-hex-computed-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sqlite.printf("%s", row.Name!.Substring(start, length))
            }), "sqlite-printf-computed-element"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerScalarComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var start = 1;
        var length = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.SqlServer.quotename(row.Name + suffix)
            }), "sqlserver-quotename-computed-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.SqlServer.patindex("%a%", row.Name!.Substring(start, length))
            }), "sqlserver-patindex-computed-receiver"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedDateBuiltinComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var days = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.date_trunc("month", row.Created.AddDays(days))
            }), "date-trunc-computed-value"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.date_add("day", 3, row.Created.AddDays(days))
            }), "date-add-computed-value"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.date_part("epoch", row.Created.AddDays(days))
            }), "date-part-computed-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedConditionalBuiltinComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 1;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.nullif(row.Name + suffix, row.Name)
            }), "nullif-computed-value"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.iif(row.Id > offset, row.Name + suffix, "no")
            }), "iif-computed-branch"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.greatest(row.Id + offset, row.Id)
            }), "greatest-computed-element"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPortableBinaryComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.crypt_gen_random(row.Id + offset)
            }), "crypt-gen-random-computed-length"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Sql.base64_decode(row.Name + suffix)
            }), "base64-decode-computed-concat"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresNestedRangeOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.lower(SqlFunctions.Postgres.int4range(1, 10))
            }), "lower-nested-int4range"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.Postgres.isempty(SqlFunctions.Postgres.int4range(1, 10))
            }), "isempty-nested-int4range"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteFtsComputedQueryOperandWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "z";
        var command = ctx.From<TypedOpEntity>()
            .Select(row => new { V = SqlFunctions.Sqlite.Match("docs_fts", row.Name + suffix) });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("sqlite fts computed query");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldThrowExactSqlServerRefusalDiagnosticsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Name, string Token)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.SqlServer.session_context("k")
            }), "session_context", "SESSION_CONTEXT"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.SqlServer.error_number()
            }), "error_number", "ERROR_NUMBER"),
        };
        foreach (var (command, name, token) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>()
                .WithMessage($"SqlFunctions.SqlServer.{name} ({token}) is refused:*");
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseFoldComputedAccumulatorWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var seed = 10L;
        var delta = 2L;
        var command = ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.array_fold((acc, item) => acc + item, row.Values, seed + delta)
        });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("clickhouse array_fold computed accumulator");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpHigherOrderArrayEntity));
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseNestedTupleOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpTupleEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.tuple_names(
                SqlFunctions.ClickHouse.tuple_plus(row.Same, row.Same))
        });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpTupleEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("clickhouse nested tuple operand");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpTupleEntity));
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerChooseComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 1;
        var suffix = "z";
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.SqlServer.choose(row.Id + offset, row.Name + suffix, "no")
        });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("sqlserver choose computed operands");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMultiIfComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var threshold = 1;
        var suffix = "z";
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.multi_if(
                SqlFunctions.ClickHouse.when(row.Id > threshold, row.Name + suffix),
                SqlFunctions.ClickHouse.otherwise("no"))
        });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("clickhouse multi_if computed operands");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVectorNestedCallOperandsWithoutSourceFallback()
    {
        using var ctx = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=postgres;Password=postgres",
            new DataContextBuilder());
        var command = ctx.From<TypedOpVectorEntity>().Select(row => new
        {
            V = SqlFunctions.Postgres.vector_dims(
                SqlFunctions.Postgres.l2_normalize(row.Value))
        });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpVectorEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("postgres vector nested call");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpVectorEntity));
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseGlobalInValueListWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new List<int> { 1, 2 };
        var tuples = new List<(int, int)> { (1, 2) };
        var scalar = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.ClickHouse.global_in(row.Id, values))
            .Select(row => row.Id);
        var tuple = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.ClickHouse.global_in(new ValueTuple<int, int>(row.Id, row.ParentId), tuples))
            .Select(row => row.Id);
        AssertGlobalIn(scalar, "scalar");
        AssertGlobalIn(tuple, "tuple");

        void AssertGlobalIn(QueryCommand command, string label)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Where!;
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: true).Should().BeTrue($"clickhouse global_in {label}");
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: true, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArrayJoinExpressionWithoutSourceFallback()
    {
        using var ctx = new ClickHouseDataContext(
            "Host=localhost;Port=8123;Username=default;Password=nextorm;Database=nextorm",
            new DataContextBuilder());
        var command = ctx.From<TypedOpArrayEntity>()
            .ArrayJoin(row => SqlFunctions.ClickHouse.array_slice(row.Values, 1, 2))
            .Select(row => new { row.Id });
        var analysis = Prepare(command);
        var expression = analysis.Roots.ArrayJoinExpressions!.Single();
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var directSql = SqlSourceRenderer.MakeArrayJoin(in directBuild, typeof(TypedOpArrayEntity), expression);
        emitted.Should().Be(1);
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
        using var legacyVisitor = legacyBuild.CreateColumnVisitor(typeof(TypedOpArrayEntity), 0, false);
        legacyVisitor.Visit(expression);
        directSql.Should().Be(legacyVisitor.ToString());
        SerializeParameters(directBuild.Params).Should().Be(SerializeParameters(legacyBuild.Params));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlFunctionsColumnMarkerWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(row => new { C = SqlFunctions.Column<string>(row, "name") });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("SqlFunctions.Column marker");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlFunctionsColumnMarkerOverProjectedSourceWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Join(ctx.From<TypedOpEntity>(), (left, right) => left.ParentId == right.Id)
            .Select(pair => new { C = SqlFunctions.Column<string>(pair.Item2, "name") });
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        directBuild.AliasProvider!.GetNextAlias(command);
        directBuild.AliasProvider!.GetNextAlias(command);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(Projection<TypedOpEntity, TypedOpEntity>), 0, false);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("projected SqlFunctions.Column marker");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        legacyBuild.AliasProvider!.GetNextAlias(command);
        legacyBuild.AliasProvider!.GetNextAlias(command);
        using var legacyVisitor = legacyBuild.CreateColumnVisitor(typeof(Projection<TypedOpEntity, TypedOpEntity>), 0, false);
        legacyVisitor.Visit(root);
        directSql.Should().Be(legacyVisitor.ToString());
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacyBuild.Params));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPivotMarkerWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext("Server=localhost", new DataContextBuilder());
        var pivot = new PivotValues();
        var command = ctx.From<TypedOpEntity>()
            .Pivot(PivotAggregate.Sum, row => row.Amount, row => row.ParentId, PivotValue.Create("1"))
            .Select(_ => pivot.Value<int?>("1"));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TableAlias), false);
        directBuild.AliasProvider!.GetNextAlias(command);
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TableAlias), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("PIVOT marker");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TableAlias), false);
        legacyBuild.AliasProvider!.GetNextAlias(command);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TableAlias));
        directSql.Should().Be(legacy.Sql);
        SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedUnpivotMarkersWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext("Server=localhost", new DataContextBuilder());
        var unpivot = new UnpivotValues();
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>()
                .Unpivot("val", "qtr", UnpivotColumn.Create("name"), UnpivotColumn.Create("amount"))
                .Select(_ => unpivot.Name<string>("qtr")), "unpivot-name"),
            (ctx.From<TypedOpEntity>()
                .Unpivot("val", "qtr", UnpivotColumn.Create("name"), UnpivotColumn.Create("amount"))
                .Select(_ => unpivot.Value<int?>("val")), "unpivot-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TableAlias), false);
            directBuild.AliasProvider!.GetNextAlias(command);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TableAlias), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TableAlias), false);
            legacyBuild.AliasProvider!.GetNextAlias(command);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TableAlias));
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerPivotColumnsWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext("Server=localhost", new DataContextBuilder());
        var pivot = new PivotValues();
        var command = ctx.From<TypedOpEntity>()
            .Pivot(PivotAggregate.Sum,
                row => SqlFunctions.Column<string>(row, "name"),
                row => SqlFunctions.Column<string>(row, "name"),
                PivotValue.Create("1"))
            .Select(_ => pivot.Value<int?>("1"));
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var prepared = (DbPreparedQueryCommand<int?>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        emitted.Should().BeGreaterThanOrEqualTo(3);
        prepared.DbCommand.CommandText.Should().Contain("pivot (sum([name]) for [name] in ([1]))");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerSpatialCapturedOperandInPredicateWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var other = new SqlServerGeometry(new NetTopologySuite.Geometries.Point(1, 2) { SRID = 0 });
        QueryCommand command = ctx.From<TypedSpatialEntity>().Where(x => x.Left.Distance(other) > 0);
        var root = Prepare(command).Roots.Where!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        using var directVisitor = directBuild.CreateWhereVisitor(typeof(TypedSpatialEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: true).Should().BeTrue("captured spatial operand in predicate");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: true, ir: false, typeof(TypedSpatialEntity));
        directSql.Should().Be(legacy.Sql);
        directParameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedWindowFrameCapturedValueOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var preceding = WindowFrameBound.Preceding(2);
        var current = WindowFrameBound.CurrentRow;
        var exclusion = WindowFrameExclusion.NoOthers;
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.sum_over(row.Id)
            .Over(() => row.ParentId, () => row.Id, WindowFrame.Rows(preceding, current).WithExclusion(exclusion)));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command);
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("captured window frame bound/exclusion values");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command);
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        directSql.Should().Be(legacy.Sql);
        directParameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedWindowFrameCapturedBoundOffsetWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var preceding = 2;
        var command = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.sum_over(row.Id)
            .Over(() => row.ParentId, () => row.Id, WindowFrame.Rows(preceding, 0)));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command);
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("captured window frame bound offset");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command);
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        directSql.Should().Be(legacy.Sql);
        directParameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringJoinAndSplitArrayOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var cases = new (QueryCommand Command, string Label, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Join(",", row.Name!.Split(',')) }),
                "postgres-string-join-split", NextORM.Postgres.PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_position(row.Name!.Split(','), "a") }),
                "postgres-array-position-split", NextORM.Postgres.PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.length(row.Name!.Split(',')) }),
                "clickhouse-length-split", NextORM.ClickHouse.ClickHouseDialect.Instance),
        };
        foreach (var (command, label, dialect) in cases)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            directParameters.Should().BeEquivalentTo(legacy.Parameters, label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerSpatialCapturedOperandWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var other = new SqlServerGeometry(new NetTopologySuite.Geometries.Point(1, 2) { SRID = 0 });
        var command = ctx.From<TypedSpatialEntity>().Select(x => x.Left.Distance(other));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedSpatialEntity), 0, true);
        IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue("captured SQL Server spatial operand");
        var directSql = directVisitor.ToString();
        var directParameters = directBuild.Params;
        var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedSpatialEntity));
        emitted.Should().Be(1);
        directSql.Should().Be(legacy.Sql);
        directParameters.Should().BeEquivalentTo(legacy.Parameters);
    }

    [Fact]
    public void SqlCompiler_ShouldDispatchSpatialOverMappedColumnsWithProviderGuard()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedSpatialEntity>().Select(x => x.Left.Distance(x.Right));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var sqlServer = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
        sqlServer.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        using var visitor = sqlServer.CreateColumnVisitor(typeof(TypedSpatialEntity), 0, true);
        IrSqlCompiler.TryEmit(visitor, root, predicate: false).Should().BeTrue();
        visitor.ToString().Should().Contain(".STDistance(");

        var sqlite = CreateBuild(command);
        sqlite.ColumnsProvider.Add(typeof(TypedSpatialEntity), false);
        using var unsupported = sqlite.CreateColumnVisitor(typeof(TypedSpatialEntity), 0, true);
        IrSqlCompiler.TryEmit(unsupported, root, predicate: false).Should().BeFalse();
        unsupported.ToString().Should().BeEmpty();
    }

    [SqlTable("ir_spatial")]
    public sealed class TypedSpatialEntity
    {
        [Column("left_geo")]
        public SqlServerGeometry? Left { get; set; }

        [Column("right_geo")]
        public SqlServerGeometry? Right { get; set; }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedOrdinalComparisonsCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "alpha";
        var other = "beta";
        var commands = new (QueryCommand Command, string Label, bool Predicate)[]
        {
            (ctx.From<TypedOpEntity>().Where(x => string.Equals(x.Name, suffix, StringComparison.Ordinal)).Select(x => x.Id),
                "ordinal-equals-captured-right", true),
            (ctx.From<TypedOpEntity>().Where(x => string.Equals(x.Name + suffix, other, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id),
                "ordinal-equals-computed-left-ignorecase", true),
            (ctx.From<TypedOpEntity>().Select(x => string.Compare(x.Name, suffix, StringComparison.Ordinal)),
                "ordinal-compare-captured-right", false),
            (ctx.From<TypedOpEntity>().Select(x => string.CompareOrdinal(x.Name + suffix, other)),
                "ordinal-compareordinal-computed-left", false),
        };
        foreach (var (command, label, predicate) in commands)
        {
            var analysis = Prepare(command);
            var root = predicate ? analysis.Roots.Where! : analysis.Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = predicate
                ? directBuild.CreateWhereVisitor(typeof(TypedOpEntity), 0, true)
                : directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldDispatchOrdinalEqualityAndSignedComparison()
    {
        using var ctx = CreateContext();
        var equality = ctx.From<TypedOpEntity>()
            .Where(x => string.Equals(x.Name, "alpha", StringComparison.OrdinalIgnoreCase)).Select(x => x.Id);
        var compare = ctx.From<TypedOpEntity>()
            .Where(x => string.CompareOrdinal(x.Name, "alpha") > 0).Select(x => x.Id);
        AssertIrMatchesLegacy(equality, Prepare(equality).Roots.Where!, predicate: true);
        AssertIrMatchesLegacy(compare, Prepare(compare).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldUseSharedPatternPolicyForContainsAndEndsWith()
    {
        using var ctx = CreateContext();
        var suffix = "Z";
        var contains = ctx.From<TypedOpEntity>().Where(x => x.Name!.Contains("a_%")).Select(x => x.Id);
        var endsWith = ctx.From<TypedOpEntity>()
            .Where(x => x.Name!.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id);
        AssertIrMatchesLegacy(contains, Prepare(contains).Roots.Where!, predicate: true);
        AssertIrMatchesLegacy(endsWith, Prepare(endsWith).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeDecodedStringTransformations()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => x.Name!.Trim().Replace("a", "b").Substring(1, 2).ToUpper()
                .Remove(0, 1).Insert(0, "x").StartsWith("x"))
            .Select(x => x.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeConcatAndEscapedLike()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => SqlFunctions.Sql.like(string.Concat(x.Name, "suffix"), "a!%suffix", "!"))
            .Select(x => x.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringLikeComputedReceiversWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var suffix = "z";
        var pattern = "a%";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Where(row => (row.Name + suffix).StartsWith("al")).Select(row => row.Id),
                "starts-with-computed-receiver"),
            (ctx.From<TypedOpEntity>().Where(row => ("pre-" + row.Name).Contains(pattern)).Select(row => row.Id),
                "contains-computed-receiver"),
            (ctx.From<TypedOpEntity>().Where(row => SqlFunctions.Sql.like(row.Name + suffix, pattern))
                .Select(row => row.Id), "like-computed-value"),
        };
        foreach (var (command, _) in commands)
        {
            var root = Prepare(command).Roots.Where!;
            AssertIrMatchesLegacy(command, root, predicate: true);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringSimpleMethodsCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var start = 1;
        var length = 2;
        var oldValue = "a";
        var suffix = "z";
        var width = 5;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.Substring(start, length) }),
                "substring-captured-start-length"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.Remove(start, length) }),
                "remove-captured-start-length"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.Insert(start, suffix) }),
                "insert-captured-start-suffix"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.Replace(oldValue, row.Name + suffix) }),
                "replace-captured-old-computed-new"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.PadLeft(width) }),
                "padleft-captured-width"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = (row.Name + suffix).ToUpper(CultureInfo.InvariantCulture) }),
                "toupper-computed-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.IsNullOrEmpty(row.Name + suffix) }),
                "isnullorempty-computed-argument"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMathConvertCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var factor = 1.5;
        var exponent = 2.0;
        var digits = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = Math.Abs(row.Id + offset) }),
                "math-abs-computed-operand"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = Math.Sqrt(row.Score!.Value + factor) }),
                "math-sqrt-computed-captured-operand"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = Math.Pow(row.Score!.Value, exponent) }),
                "math-pow-captured-operand"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = Math.Round(row.Score!.Value, digits) }),
                "math-round-captured-digits"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = Convert.ToInt64(row.Id + offset) }),
                "convert-computed-operand"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringConcatCapturedArgumentsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var value = "tail";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => string.Concat(row.Name, value)), "root-string-concat"),
            (ctx.From<TypedOpEntity>().Select(row => row.Name + value), "root-operator-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.isjson(row.Name + value) }),
                "nested-textjson-concat"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.lag(row.Name + value).Over() }),
                "nested-window-concat"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldComposeConvertMethodWithMath()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => Math.Abs(Convert.ToInt64(x.Id)));
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldEmitProviderLikeAndCollateDirectly()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => SqlFunctions.Sql.like(SqlFunctions.Sql.collate(x.Name, "NOCASE"), "al%"))
            .Select(x => x.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SqlCompiler_ShouldApplyActiveConditionalConverterOnlyToBranchBindings(bool useSwitch)
    {
        using var ctx = CreateContext();
        var threshold = 7;
        var yes = 11;
        var no = 13;
        Expression<Func<TypedOpEntity, int>> selector = x => x.Id > threshold ? yes : no;
        if (useSwitch)
        {
            var conditional = (ConditionalExpression)selector.Body;
            var operands = (BinaryExpression)conditional.Test;
            selector = Expression.Lambda<Func<TypedOpEntity, int>>(
                Expression.Switch(operands.Right, conditional.IfFalse,
                    Expression.SwitchCase(conditional.IfTrue, operands.Left, Expression.Constant(9))),
                selector.Parameters);
        }
        var command = ctx.From<TypedOpEntity>().Select(selector);
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var typed = Render(true);
        var legacy = Render(false);
        typed.Sql.Should().Be(legacy.Sql);
        SerializeParameters(typed.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        typed.Parameters.Select(p => p.Value).Should().Equal(7, "converted:11", "converted:13");

        (string Sql, List<Parameter> Parameters) Render(bool ir)
        {
            var build = CreateBuild(command);
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            build.AliasProvider!.GetNextAlias(command);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var scope = new MemberTranslator.ResolvedConverter(new ConditionalBranchConverter(), typeof(int));
            visitor.ConverterContext = scope;
            if (ir)
                IrSqlCompiler.TryEmit(visitor, root, predicate: false).Should().BeTrue();
            else
                visitor.Visit(root);
            visitor.ConverterContext.Should().Be(scope);
            return (visitor.ToString(), build.Params);
        }
    }

    public sealed class ConditionalBranchConverter : ValueConverter<int, string>
    {
        public override string ConvertToProvider(int model) => $"converted:{model}";
        public override int ConvertFromProvider(string? provider) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparingConvertedCaseComparison_ShouldFoldBranchesBeforeBinding(bool useSwitch)
    {
        using var ctx = CreateContext();
        var threshold = 7;
        var yes = 11;
        var no = 13;
        Expression<Func<TypedOpEntity, bool>> filter =
            row => row.Converted == (row.Id > threshold ? yes + 2 : no + 3);
        if (useSwitch)
        {
            var comparison = (BinaryExpression)filter.Body;
            var conditional = (ConditionalExpression)comparison.Right;
            var test = (BinaryExpression)conditional.Test;
            filter = Expression.Lambda<Func<TypedOpEntity, bool>>(
                Expression.Equal(comparison.Left, Expression.Switch(test.Left, conditional.IfFalse,
                    Expression.SwitchCase(conditional.IfTrue, test.Right))), filter.Parameters);
        }
        var command = ctx.From<TypedOpEntity>().Where(filter).Select(row => row.Id);
        var predicates = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command) && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                predicates++;
        });
        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        predicates.Should().Be(1);
        prepared.DbCommand.CommandText.Should().Contain("case when");
        prepared.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(parameter => parameter.Value)
            .Should().Equal(useSwitch ? new object[] { "converted:13", 7, "converted:16" }
                : new object[] { 7, "converted:13", "converted:16" });
        AssertIrMatchesLegacy(command, command.Prep!.Analysis!.Roots.Where!, predicate: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SqlCompiler_ShouldRenderBooleanCaseProjectionWithoutFallback(bool capture)
    {
        using var ctx = CreateContext();
        var threshold = 7;
        var yes = true;
        var no = false;
        var command = capture
            ? ctx.From<TypedOpEntity>().Select(x => x.Id > threshold ? yes : no)
            : ctx.From<TypedOpEntity>().Select(x => x.Id > 7 ? true : false);
        var root = Prepare(command).Roots.Projection![0].Expression!;
        (root is LambdaExpression lambda ? lambda.Body : root).NodeType.Should().Be(ExpressionType.Conditional);
        AssertIrMatchesLegacy(command, root, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderPresenceAndBareBooleanPredicatesDirectly()
    {
        using var ctx = CreateContext();
        var active = true;
        var present = ctx.From<TypedOpEntity>().Where(row => row.Amount.HasValue).Select(row => row.Id);
        var absent = ctx.From<TypedOpEntity>().Where(row => !row.Amount.HasValue).Select(row => row.Id);
        var bare = ctx.From<TypedOpEntity>().Where(_ => active).Select(row => row.Id);
        foreach (var command in new[] { present, absent, bare })
        {
            var root = Prepare(command).Roots.Where!;
            AssertIrMatchesLegacy(command, root, predicate: true);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldReplayBareBooleanInsideDialectPredicateWrapper()
    {
        using var ctx = CreateContext();
        var active = true;
        var command = ctx.From<TypedOpEntity>().Where(_ => active).Select(row => row.Id);
        var root = Prepare(command).Roots.Where!;
        var first = Render();
        active = false;
        var next = Render();

        first.Value.Should().Be(true);
        next.Value.Should().Be(false);
        next.Sql.Should().Be(first.Sql);
        first.Template.OccurrenceCount.Should().Be(1);
        first.Template.BindingCount.Should().Be(1);
        first.Template.Compose(new string?[] { null }).Should().Be(first.Sql);
        var occurrence = first.Template.Occurrences[0];
        var expected = first.Sql[..occurrence.Start] + "0"
            + first.Sql[(occurrence.Start + occurrence.Length)..];
        first.Template.Compose(new string?[] { "0" }).Should().Be(expected);
        first.Sql.Substring(occurrence.Start, occurrence.Length).Should().Contain("active");

        (string Sql, object? Value, SqlParameterTemplate Template) Render()
        {
            var capture = new SqlParameterTemplateCapture();
            var build = CreateBuild(command) with { Capture = capture, Dialect = SqlServerDialect.Instance };
            using var visitor = build.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(visitor, root, predicate: true).Should().BeTrue();
            var sql = capture.RegisterFragment(visitor.ToString(), visitor.Recorder!);
            var template = capture.Finalize(sql, build.Params);
            template.Should().NotBeNull();
            return (sql, build.Params.Single().Value, template!);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRebaseLogicalNotParameterTemplate()
    {
        using var ctx = CreateContext();
        var limit = 7;
        var command = ctx.From<TypedOpEntity>().Where(row => !(row.Id > limit)).Select(row => row.Id);
        var root = Prepare(command).Roots.Where!;
        var capture = new SqlParameterTemplateCapture();
        var build = CreateBuild(command) with { Capture = capture, Dialect = SqlServerDialect.Instance };
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var visitor = build.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        IrSqlCompiler.TryEmit(visitor, root, predicate: true).Should().BeTrue();
        var recorder = visitor.Recorder ?? throw new InvalidOperationException("Expected a parameter recorder.");
        var sql = capture.RegisterFragment(visitor.ToString(), recorder);
        var template = capture.Finalize(sql, build.Params);
        template.Should().NotBeNull();
        template!.OccurrenceCount.Should().Be(1);
        build.Params.Select(parameter => parameter.Value).Should().Equal(7);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderLogicalNotOverDecodedComparison()
    {
        using var ctx = CreateContext();
        var limit = 7;
        var projection = ctx.From<TypedOpEntity>().Select(row => !(row.Id > limit));
        AssertIrMatchesLegacy(projection, Prepare(projection).Roots.Projection![0].Expression!, predicate: false);
        var filter = ctx.From<TypedOpEntity>().Where(row => !(row.Id > limit)).Select(row => row.Id);
        AssertIrMatchesLegacy(filter, Prepare(filter).Roots.Where!, predicate: true);
    }

    [Fact]
    public void WhereRenderer_ShouldRenderBooleanCaseAndSwitchAsDialectPredicates()
    {
        using var ctx = CreateContext();
        var threshold = 7;
        var yes = true;
        var no = false;
        Expression<Func<TypedOpEntity, bool>> condition = row => row.Id > threshold ? yes : no;
        var conditional = (ConditionalExpression)condition.Body;
        var selector = ((BinaryExpression)conditional.Test).Left;
        var @switch = Expression.Lambda<Func<TypedOpEntity, bool>>(
            Expression.Switch(selector, conditional.IfFalse,
                Expression.SwitchCase(conditional.IfTrue, Expression.Constant(8), Expression.Constant(9))),
            condition.Parameters);

        foreach (var expression in new[] { condition, @switch })
        {
            var command = ctx.From<TypedOpEntity>().Where(expression).Select(row => row.Id);
            var root = Prepare(command).Roots.Where!;
            AssertIrMatchesLegacy(command, root, predicate: true);
            var typed = RenderWith(BuildSqlServer(), root, predicate: true, ir: true);
            var legacy = RenderWith(BuildSqlServer(), root, predicate: true, ir: false);
            typed.Sql.Should().Be(legacy.Sql);
            SerializeParameters(typed.Parameters).Should().Be(SerializeParameters(legacy.Parameters));

            SqlBuildContext BuildSqlServer()
            {
                var build = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
                build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                build.AliasProvider!.GetNextAlias(command);
                return build;
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldSkipDefaultOnlySwitchSelectorAndKeepDefaultSlot()
    {
        using var ctx = CreateContext();
        var probe = new ComputedInstanceProbe(7);
        Expression<Func<TypedOpEntity, int>> shape = row => row.Id > probe.Left ? probe.Right : 0;
        var conditional = (ConditionalExpression)shape.Body;
        var selector = ((BinaryExpression)conditional.Test).Right;
        var expression = Expression.Lambda<Func<TypedOpEntity, int>>(
            Expression.Switch(selector, conditional.IfTrue, Array.Empty<SwitchCase>()), shape.Parameters);
        var command = ctx.From<TypedOpEntity>().Select(expression);
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
        probe.Reads.Should().Equal("right", "right");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderConditionalDirectlyWithOrderedCaptureSlots()
    {
        using var ctx = CreateContext();
        var threshold = 7;
        var yes = 11;
        var no = 13;
        var command = ctx.From<TypedOpEntity>().Select(x => x.Id > threshold ? yes : no);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeOrdinalSearchAndPadding()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row =>
            row.Name!.IndexOf("al", 1, StringComparison.OrdinalIgnoreCase)
            + row.Name!.LastIndexOf("l", StringComparison.OrdinalIgnoreCase)
            + row.Name!.PadLeft(7, 'x').PadRight(9).Length);
        var root = Prepare(command).Roots.Projection![0].Expression!;
        var ir = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: true);
        var legacy = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: false);
        ir.Sql.Should().Be(legacy.Sql);
        SerializeParameters(ir.Parameters).Should().Be(SerializeParameters(legacy.Parameters));

        Action unsupportedIr = () => RenderWith(BuildSqlite(), root, predicate: false, ir: true);
        Action unsupportedLegacy = () => RenderWith(BuildSqlite(), root, predicate: false, ir: false);
        var error = unsupportedLegacy.Should().Throw<NotSupportedException>().Which;
        unsupportedIr.Should().Throw<NotSupportedException>().WithMessage(error.Message);

        SqlBuildContext BuildSqlite()
        {
            var build = CreateBuild(command);
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            return build;
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringFormatAndNumericFormatCall()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row => new
        {
            Formatted = string.Format("id={0:D4}", row.Id),
            Number = row.Id.ToString("D4"),
            Combined = string.Format("id={0:D4}", row.Id) + row.Id.ToString("D4"),
        });
        var analysis = Prepare(command);
        foreach (var projection in analysis.Roots.Projection!)
        {
            var root = projection.Expression!;
            var build = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var typed = RenderWith(build, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            typed.Sql.Should().Be(legacy.Sql);
            SerializeParameters(typed.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var culture = ctx.From<TypedOpEntity>()
            .Select(row => row.Name!.Trim().ToUpper(CultureInfo.InvariantCulture));
        AssertIrMatchesLegacy(culture, Prepare(culture).Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringFormatProviderAndParamsShapes()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0:F2}", row.Id) }), "no-provider"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format(CultureInfo.InvariantCulture, "{0:F2}", row.Id) }), "static-provider"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format((IFormatProvider)CultureInfo.InvariantCulture, "{0:F2}", row.Id) }), "convert-provider"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format((IFormatProvider?)null, "{0}-{1}", row.Id, row.Name!) }), "null-provider"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format(CultureInfo.InvariantCulture, "{0}/{1}", row.Id, row.Id) }), "fixed-two"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format(CultureInfo.InvariantCulture, "{0}{1}{2}{3}", new object[] { row.Id, 1, 2, 3 }) }), "params-array"),
            (ctx.From<TypedOpEntity>().Select(row => string.Format(CultureInfo.InvariantCulture, "{0:F2}", row.Id)), "scalar-static-provider"),
            (ctx.From<TypedOpEntity>().Select(row => string.Format((IFormatProvider)CultureInfo.InvariantCulture, "{0:F2}", row.Id)), "scalar-convert-provider"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var refusal = ctx.From<TypedOpEntity>()
            .Select(row => new { V = string.Format(CultureInfo.CurrentCulture, "{0}", row.Id) });
        var refusalRoot = Prepare(refusal).Roots.Projection![0].Expression!;
        var refusalBuild = CreateBuild(refusal) with { Dialect = SqlServerDialect.Instance };
        refusalBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var visitor = refusalBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var act = () => IrSqlCompiler.TryEmit(visitor, refusalRoot, predicate: false);
        act.Should().Throw<NotSupportedException>()
            .WithMessage("string.Format is only supported with CultureInfo.InvariantCulture; the current/other cultures have no portable SQL form.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringFormatWithComputedArguments()
    {
        using var ctx = CreateContext();
        var probe = new ComputedInstanceProbe(7);
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = string.Format("{0}:{1}", probe.Receiver.Combine(probe.Left, probe.Right), row.Id)
            }), "fixed-computed"),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = string.Format(CultureInfo.InvariantCulture, "{0}:{1}",
                    new object[] { probe.Receiver.Combine(probe.Left, probe.Right), row.Id })
            }), "params-computed"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringFormatComputedBodyOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var days = 2;
        var suffix = "z";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = (row.Id + offset).ToString("D4") }),
                "tostring-arithmetic-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0:D4}/{1}", row.Id + offset, row.Name + suffix) }),
                "format-arithmetic-and-concat-arguments"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddDays(days).ToString("yyyy-MM-dd") }),
                "tostring-datetime-call-receiver"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedCoalesceAndOnesComplementMapBodyOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0}", row.Amount ?? offset) }),
                "format-coalesce-captured-right"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0}", ~(row.Id + offset)) }),
                "format-onescomplement-computed-child"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringFormatNullableValueAndConvertedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Amount!.Value.ToString("D4") }),
                "tostring-nullable-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Score!.Value.ToString("F2") }),
                "tostring-nullable-double-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0:D4}", row.Amount!.Value) }),
                "format-nullable-value"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = ((double)row.Id).ToString("F2") }),
                "tostring-converted-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0:F2}", (double)row.Id) }),
                "format-converted-argument"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldPreserveStringFormatPlaceholderOrderAndArgumentProjection()
    {
        using var ctx = CreateContext();
        var prefix = "pre";
        var unused = "unused";
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{1}{0}{1}", row.Id, prefix) }), "reordered-repeat"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format("{0}", row.Id, unused) }), "unused-captured"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = string.Format(CultureInfo.InvariantCulture, "{1}/{0}/{1}", row.Id, prefix) }), "provider-reordered-repeat"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPortableBinaryFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.base64_encode(SqlFunctions.Parameter<byte[]>(0)) }), nameof(CommonFunctions.base64_encode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.base64_decode("AAEC/f7/") }), nameof(CommonFunctions.base64_decode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.base64_encode(null) }), nameof(CommonFunctions.base64_encode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.base64_decode(null) }), nameof(CommonFunctions.base64_decode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.crypt_gen_random(16) }), nameof(CommonFunctions.crypt_gen_random)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.crypt_gen_random(row.Id) }), nameof(CommonFunctions.crypt_gen_random)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.crypt_gen_random(null) }), nameof(CommonFunctions.crypt_gen_random)),
        };
        foreach (var dialect in new ISqlDialect[] { PostgresDialect.Instance, SqlServerDialect.Instance })
        {
            foreach (var (command, method) in commands)
            {
                var analysis = Prepare(command);
                var root = analysis.Roots.Projection![0].Expression!;
                var decoded = Decode(analysis, root);
                var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
                call.HasCallReceiver.Should().BeTrue(method);
                call.CallOperands.Should().HaveCount(2, method);
                var directBuild = CreateBuild(command) with { Dialect = dialect };
                directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var emitted = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command)
                        && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        emitted++;
                });
                var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                emitted.Should().Be(1, method);
                direct.Sql.Should().Be(legacy.Sql, method);
                SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), method);
            }
        }

        var zero = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.crypt_gen_random(0) });
        var zeroRoot = Prepare(zero).Roots.Projection![0].Expression!;
        var zeroBuild = CreateBuild(zero) with { Dialect = PostgresDialect.Instance };
        zeroBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var zeroVisitor = zeroBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var zeroAct = () => IrSqlCompiler.TryEmit(zeroVisitor, zeroRoot, predicate: false);
        zeroAct.Should().Throw<ArgumentOutOfRangeException>();

        var refused = new (QueryCommand Command, string Method)[]
        {
            commands[0],
            commands[1],
            commands[4],
        };
        foreach (var (command, method) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>()
                .WithMessage($"The {method} function is not supported by this provider.");
        }
    }

    [Fact]
    public void SqlCompiler_ShouldComposeNullOrEmptyAndIndexOf()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(row => string.IsNullOrEmpty(row.Name!.Trim()) || row.Name!.IndexOf("al", 1) >= 0)
            .Select(row => row.Id);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedDateArithmeticCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var days = 2;
        var hours = 3.5;
        var minutes = 4.0;
        var seconds = 5.0;
        var offset = 2.0;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddDays(days) }), "adddays-captured"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddHours(hours) }), "addhours-captured"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddMinutes(minutes) }), "addminutes-captured"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddSeconds(seconds + offset) }), "addseconds-computed"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.Postgres.PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedScalarMemberCapturedAndComputedReceiversWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var days = 2;
        var suffix = "z";
        var start = 1;
        var length = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Created.AddDays(days).Year }),
                "datetime-datepart-computed-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = (row.Name + suffix).Length }),
                "string-length-computed-concat-receiver"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = row.Name!.Substring(start, length).Length }),
                "string-length-captured-call-receiver"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderOffsetPartsAndServerClockWithoutFallback()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(row =>
            row.Recorded.Year + row.Recorded.AddHours(1).DayOfYear + DateTimeOffset.UtcNow.Month);
        var root = Prepare(command).Roots.Projection![0].Expression!;
        AssertIrMatchesLegacy(command, root, predicate: false);
        var postgres = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: true);
        var legacy = RenderWith(CreatePostgresRegexBuild(command), root, predicate: false, ir: false);
        postgres.Sql.Should().Be(legacy.Sql);
        postgres.Parameters.Should().BeEmpty();
        legacy.Parameters.Should().BeEmpty();
    }

    [Fact]
    public void SqlCompiler_ShouldComposeScalarMembersWithDecodedCallsAndOperators()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Select(row => Math.Abs(row.Name!.Trim().Length) + row.Created.AddDays(1).DayOfYear);
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeDecodedBitwiseOperatorsAndShifts()
    {
        using var ctx = CreateContext();
        var mask = 7;
        var shift = 1;
        var command = ctx.From<TypedOpEntity>()
            .Select(x => ((x.Id & mask) << shift) | (x.ParentId >> shift));
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldComposeCoalesceAndOnesComplement()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Select(x => ~(x.Amount ?? x.Id));
        AssertIrMatchesLegacy(command, Prepare(command).Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderLiteralNullComparisonInBothOperandOrders()
    {
        using var ctx = CreateContext();
        var equal = ctx.From<TypedOpEntity>().Where(x => x.Amount == null).Select(x => x.Id);
        var unequal = ctx.From<TypedOpEntity>().Where(x => null != x.Name).Select(x => x.Id);
        AssertIrMatchesLegacy(equal, Prepare(equal).Roots.Where!, predicate: true);
        AssertIrMatchesLegacy(unequal, Prepare(unequal).Roots.Where!, predicate: true);
    }

    [Fact]
    public void PreparingNullableEquality_ShouldKeepDirectSqlAndBindingAcrossNullTransitions()
    {
        using var ctx = CreateContext();
        var probe = new NullableComparisonProbe();
        var equal = ctx.From<TypedOpEntity>().Where(row => row.Amount == probe.Current).Select(row => row.Id);
        var unequal = ctx.From<TypedOpEntity>().Where(row => probe.Current != row.Amount).Select(row => row.Id);
        foreach (var command in new[] { equal, unequal })
        {
            var predicates = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                    predicates++;
            });
            string? initialSql = null;
            foreach (var input in new int?[] { 7, null, 13 })
            {
                probe.Value = input;
                var reads = probe.Reads;
                var before = predicates;
                var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
                    command, false, false, TestContext.Current.CancellationToken);
                predicates.Should().Be(before + 1);
                probe.Reads.Should().Be(reads + 1);
                initialSql ??= prepared.DbCommand.CommandText;
                prepared.DbCommand.CommandText.Should().Be(initialSql).And.Contain(" is null").And.Contain(" is not null");
                var parameter = prepared.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Should().ContainSingle().Which;
                (parameter.Value is DBNull ? null : parameter.Value).Should().Be(input);
                parameter.DbType.Should().Be(System.Data.DbType.Int32);
            }
        }
    }

    private sealed class NullableComparisonProbe
    {
        public int? Value { get; set; }
        public int Reads { get; private set; }
        public int? Current { get { Reads++; return Value; } }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparingNullableEquality_ShouldReusePlanAndBindEachInvocation(bool negate)
    {
        using var ctx = CreateContext();
        var token = TestContext.Current.CancellationToken;
        DbPreparedQueryCommand<int>? firstPlan = null;
        string? firstSql = null;
        foreach (var input in new int?[] { 7, null, 13 })
        {
            var probe = new NullableComparisonProbe { Value = input };
            var command = negate
                ? ctx.From<TypedOpEntity>().Where(row => probe.Current != row.Amount).Select(row => row.Id)
                : ctx.From<TypedOpEntity>().Where(row => row.Amount == probe.Current).Select(row => row.Id);
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command))
                    stages.Add(item.Stage);
            });
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);
            var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
            if (firstPlan is null)
            {
                stages.Should().Contain(QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted);
                stages.Should().Contain(QueryIrDiagnostics.Stage.PlanPublish);
                firstPlan = plan;
                firstSql = plan.DbCommand.CommandText;
            }
            else
            {
                stages.Should().Contain(QueryIrDiagnostics.Stage.PlanLookup);
                stages.Should().NotContain(QueryIrDiagnostics.Stage.PlanPublish);
                stages.Should().NotContain(QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted);
                plan.Should().BeSameAs(firstPlan);
            }

            probe.Reads.Should().Be(1);
            plan.DbCommand.CommandText.Should().Be(firstSql);
            var parameter = plan.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Should().ContainSingle().Which;
            parameter.DbType.Should().Be(System.Data.DbType.Int32);
            var value = prepared is BoundQueryInvocation<int> invocation
                ? invocation.Values.Should().ContainSingle().Which
                : parameter.Value;
            (value is DBNull ? null : value).Should().Be(input);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldUseNullSafeTemplateForCapturedStringInBothOperandOrders()
    {
        using var ctx = CreateContext();
        string? search = "alpha";
        var equal = ctx.From<TypedOpEntity>().Where(row => row.Name == search).Select(row => row.Id);
        var unequal = ctx.From<TypedOpEntity>().Where(row => search != row.Name).Select(row => row.Id);
        foreach (var command in new[] { equal, unequal })
        {
            var root = Prepare(command).Roots.Where!;
            foreach (var input in new[] { "alpha", null, "omega" })
            {
                search = input;
                AssertIrMatchesLegacy(command, root, predicate: true);
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldEmitLiftedComparisonFromTypedOperands()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Where(x => x.Amount > 5).Select(x => x.Id);
        var analysis = Prepare(command);
        AssertIrMatchesLegacy(command, analysis.Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldEmitStringEqualityWithOperatorOverloadFromTypedOperands()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Where(x => x.Name == "alpha").Select(x => x.Id);
        var analysis = Prepare(command);
        var ops = Decode(analysis, analysis.Roots.Where!);
        ops.Where(op => op.NodeType == ExpressionType.Equal
            && op.OperatorMethod is { Name: "op_Equality" }).Should().HaveCount(1,
            "string equality is a typed operator overload in the program");
        AssertIrMatchesLegacy(command, analysis.Roots.Where!, predicate: true);
    }

    [Fact]
    public void SqlCompiler_ShouldEmitNegateAndNumericConversionsFromTypedOperands()
    {
        using var ctx = CreateContext();

        var negate = ctx.From<TypedOpEntity>().Select(x => -x.Id);
        var negateAnalysis = Prepare(negate);
        AssertIrMatchesLegacy(negate, negateAnalysis.Roots.Projection![0].Expression!, predicate: false);

        var widened = ctx.From<TypedOpEntity>().Select(x => (long)x.Id);
        var widenedAnalysis = Prepare(widened);
        AssertIrMatchesLegacy(widened, widenedAnalysis.Roots.Projection![0].Expression!, predicate: false);

        var nullable = ctx.From<TypedOpEntity>().Select(x => (int?)x.Id);
        var nullableAnalysis = Prepare(nullable);
        AssertIrMatchesLegacy(nullable, nullableAnalysis.Roots.Projection![0].Expression!, predicate: false);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresAndCrossProviderScalarFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var bytes = new byte[] { 0x01, 0x41 };
        var uuid = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.split_part(row.Name, ",", 1)), nameof(PostgresFunctions.split_part)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.strpos(row.Name, "a")), nameof(PostgresFunctions.strpos)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.initcap(row.Name)), nameof(PostgresFunctions.initcap)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.overlay(row.Name, "x", 1, 2)), nameof(PostgresFunctions.overlay)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.md5(row.Name)), nameof(PostgresFunctions.md5)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.left(row.Name, 2)), nameof(CommonFunctions.left)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.right(row.Name, 2)), nameof(CommonFunctions.right)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.lpad(row.Name, 5, "0")), nameof(CommonFunctions.lpad)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.rpad(row.Name, 5, "0")), nameof(CommonFunctions.rpad)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.repeat(row.Name, 3)), nameof(CommonFunctions.repeat)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.reverse(row.Name)), nameof(CommonFunctions.reverse)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.space(3)), nameof(CommonFunctions.space)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.translate(row.Name, "a", "b")), nameof(CommonFunctions.translate)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.ascii(row.Name)), nameof(CommonFunctions.ascii)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.@char(65)), nameof(CommonFunctions.@char)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.bit_length(row.Name)), nameof(CommonFunctions.bit_length)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.octet_length(row.Name)), nameof(CommonFunctions.octet_length)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.starts_with(row.Name, "a")), nameof(PostgresFunctions.starts_with)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_ascii(row.Name, "LATIN1")), nameof(PostgresFunctions.to_ascii)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_hex(row.Id)), nameof(PostgresFunctions.to_hex)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_oct(row.Id)), nameof(PostgresFunctions.to_oct)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_bin(row.Id)), nameof(PostgresFunctions.to_bin)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.btrim(row.Name)), nameof(PostgresFunctions.btrim)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.btrim(row.Name, "xy")), nameof(PostgresFunctions.btrim)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.ltrim(row.Name, "xy")), nameof(PostgresFunctions.ltrim)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.rtrim(row.Name, "xy")), nameof(PostgresFunctions.rtrim)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.parse_ident("a.b", false)), nameof(PostgresFunctions.parse_ident)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.quote_ident("a b")), nameof(PostgresFunctions.quote_ident)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.quote_literal(row.Name)), nameof(PostgresFunctions.quote_literal)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.quote_nullable(row.Name)), nameof(PostgresFunctions.quote_nullable)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.unistr("a\\0441")), nameof(PostgresFunctions.unistr)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.convert_to(row.Name, "UTF8")), nameof(PostgresFunctions.convert_to)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.decode(row.Name, "hex")), nameof(PostgresFunctions.decode)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_match(row.Name, "(d)(a)")), nameof(PostgresFunctions.regexp_match)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_match(row.Name, "(d)(a)", "i")), nameof(PostgresFunctions.regexp_match)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.normalize(row.Name, "NFD")), nameof(PostgresFunctions.normalize)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.scale(12.34m)), nameof(PostgresFunctions.scale)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.min_scale(12.34m)), nameof(PostgresFunctions.min_scale)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.trim_scale(12.34m)), nameof(PostgresFunctions.trim_scale)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.cot(1.5)), nameof(CommonFunctions.cot)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.degrees(1.5)), nameof(CommonFunctions.degrees)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.radians(1.5)), nameof(CommonFunctions.radians)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Sql.pi()), nameof(CommonFunctions.pi)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.div(7m, 2m)), nameof(PostgresFunctions.div)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.erf(0.5)), nameof(PostgresFunctions.erf)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.erfc(0.5)), nameof(PostgresFunctions.erfc)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.random_normal(1.0, 2.0)), nameof(PostgresFunctions.random_normal)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.acosd(row.Score)), nameof(PostgresFunctions.acosd)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.asind(row.Score)), nameof(PostgresFunctions.asind)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.atand(row.Score)), nameof(PostgresFunctions.atand)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.atan2d(row.Score, 1.5)), nameof(PostgresFunctions.atan2d)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.cosd(row.Score)), nameof(PostgresFunctions.cosd)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.cotd(row.Score)), nameof(PostgresFunctions.cotd)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.sind(row.Score)), nameof(PostgresFunctions.sind)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.tand(row.Score)), nameof(PostgresFunctions.tand)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.convert_from(bytes, "UTF8")), nameof(PostgresFunctions.convert_from)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.encode(bytes, "hex")), nameof(PostgresFunctions.encode)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.get_bit(bytes, 1L)), nameof(PostgresFunctions.get_bit)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.set_bit(bytes, 1L, 1) }), nameof(PostgresFunctions.set_bit)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.get_byte(bytes, 0)), nameof(PostgresFunctions.get_byte)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.set_byte(bytes, 0, 1) }), nameof(PostgresFunctions.set_byte)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.bit_count(bytes)), nameof(PostgresFunctions.bit_count)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.clock_timestamp()), nameof(PostgresFunctions.clock_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.statement_timestamp()), nameof(PostgresFunctions.statement_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.transaction_timestamp()), nameof(PostgresFunctions.transaction_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.timeofday()), nameof(PostgresFunctions.timeofday)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.isfinite(row.Created)), nameof(PostgresFunctions.isfinite)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.uuid_extract_timestamp(uuid)), nameof(PostgresFunctions.uuid_extract_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.uuid_extract_version(uuid)), nameof(PostgresFunctions.uuid_extract_version)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_schemas(true) }), nameof(PostgresFunctions.current_schemas)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_replace(row.Name, "a", "b")), nameof(PostgresFunctions.regexp_replace)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_replace(row.Name, "a", "b", "g")), nameof(PostgresFunctions.regexp_replace)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_like(row.Name, "a")), nameof(PostgresFunctions.regexp_like)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_like(row.Name, "a", "i")), nameof(PostgresFunctions.regexp_like)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.regexp_split_to_array(row.Name, "a") }), nameof(PostgresFunctions.regexp_split_to_array)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_count(row.Name, "a")), nameof(PostgresFunctions.regexp_count)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_instr(row.Name, "a")), nameof(PostgresFunctions.regexp_instr)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_substr(row.Name, "a")), nameof(PostgresFunctions.regexp_substr)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.regexp_substr(row.Name, "a", "i")), nameof(PostgresFunctions.regexp_substr)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_char(row.Created, "YYYY-MM-DD")), nameof(PostgresFunctions.to_char)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_char(12.34m, "FM999")), nameof(PostgresFunctions.to_char)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_date(row.Name, "YYYY-MM-DD")), nameof(PostgresFunctions.to_date)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_number(row.Name, "999")), nameof(PostgresFunctions.to_number)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_timestamp(1.5)), nameof(PostgresFunctions.to_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.to_timestamp(row.Name, "YYYY-MM-DD")), nameof(PostgresFunctions.to_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.timezone("UTC", row.Created)), nameof(PostgresFunctions.timezone)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.make_time(1, 2, 3.5) }), nameof(PostgresFunctions.make_time)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.make_timestamp(2020, 1, 2, 3, 4, 5.5)), nameof(PostgresFunctions.make_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.current_setting("work_mem")), nameof(PostgresFunctions.current_setting)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.current_setting("work_mem", true)), nameof(PostgresFunctions.current_setting)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.set_config("work_mem", "64MB", true)), nameof(PostgresFunctions.set_config)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.date_subtract(row.Created, SqlFunctions.Parameter<TimeSpan>(0))), nameof(PostgresFunctions.date_subtract)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.date_subtract(row.Created, SqlFunctions.Parameter<TimeSpan>(1), "UTC")), nameof(PostgresFunctions.date_subtract)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.justify_interval(SqlFunctions.Parameter<TimeSpan>(2))), nameof(PostgresFunctions.justify_interval)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.make_timestamptz(2024, 1, 2, 3, 4, 5.5)), nameof(PostgresFunctions.make_timestamptz)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.make_timestamptz(2024, 1, 2, 3, 4, 5.5, "UTC")), nameof(PostgresFunctions.make_timestamptz)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.justify_days(SqlFunctions.Parameter<TimeSpan>(3)) }), nameof(PostgresFunctions.justify_days)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.justify_hours(SqlFunctions.Parameter<TimeSpan>(4)) }), nameof(PostgresFunctions.justify_hours)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.age(row.Created, row.Created) }), nameof(PostgresFunctions.age)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.scale(SqlFunctions.Parameter<decimal>(0)) }), nameof(PostgresFunctions.scale)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.convert_from(SqlFunctions.Parameter<byte[]>(6), "UTF8")), nameof(PostgresFunctions.convert_from)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.get_bit(SqlFunctions.Parameter<byte[]>(7), 1L)), nameof(PostgresFunctions.get_bit)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.btrim(SqlFunctions.Parameter<byte[]>(8), SqlFunctions.Parameter<byte[]>(9))), nameof(PostgresFunctions.btrim)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.uuid_extract_timestamp(SqlFunctions.Parameter<Guid>(10))), nameof(PostgresFunctions.uuid_extract_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.isfinite(SqlFunctions.Parameter<DateOnly>(11))), nameof(PostgresFunctions.isfinite)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_schemas(SqlFunctions.Parameter<bool>(12)) }), nameof(PostgresFunctions.current_schemas)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPositionalParametersAcrossPostgresCallFamiliesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.to_json(SqlFunctions.Parameter<int>(0)) }), nameof(PostgresFunctions.to_json)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_extract_path(SqlFunctions.Parameter<string>(1), SqlFunctions.Parameter<string[]>(2)) }), nameof(PostgresFunctions.json_extract_path)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.cardinality(SqlFunctions.Parameter<int[]>(3)) }), nameof(PostgresFunctions.cardinality)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_element(SqlFunctions.Parameter<int[]>(4), SqlFunctions.Parameter<int>(5)) }), nameof(PostgresFunctions.array_element)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.overlaps(SqlFunctions.Parameter<Range<int>>(6), SqlFunctions.Parameter<Range<int>>(7)) }), nameof(PostgresFunctions.overlaps)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresExtendedMathFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var v19 = new PostgresDialect(new Version(19, 0));
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.asin(row.Score)), nameof(PostgresFunctions.asin), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.acos(row.Score)), nameof(PostgresFunctions.acos), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.atan(row.Score)), nameof(PostgresFunctions.atan), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.atan2(row.Score, 1.5)), nameof(PostgresFunctions.atan2), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.cbrt(row.Score)), nameof(PostgresFunctions.cbrt), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.sinh(row.Score)), nameof(PostgresFunctions.sinh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.cosh(row.Score)), nameof(PostgresFunctions.cosh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.tanh(row.Score)), nameof(PostgresFunctions.tanh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.asinh(row.Score)), nameof(PostgresFunctions.asinh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.acosh(row.Score)), nameof(PostgresFunctions.acosh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.atanh(row.Score)), nameof(PostgresFunctions.atanh), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.log(10.0, row.Score)), nameof(PostgresFunctions.log), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.gcd(row.Id, 2)), nameof(PostgresFunctions.gcd), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.lcm(row.Id, 2)), nameof(PostgresFunctions.lcm), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.factorial(row.Id)), nameof(PostgresFunctions.factorial), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.width_bucket(row.Score, 0.0, 10.0, 5)), nameof(PostgresFunctions.width_bucket), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.random()), nameof(PostgresFunctions.random), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.Postgres.random(row.Created, row.Created)), nameof(PostgresFunctions.random), v19),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresKeywordFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_date() }), nameof(PostgresFunctions.current_date)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_time() }), nameof(PostgresFunctions.current_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.localtime() }), nameof(PostgresFunctions.localtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.localtimestamp() }), nameof(PostgresFunctions.localtimestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_role() }), nameof(PostgresFunctions.current_role)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.current_catalog() }), nameof(PostgresFunctions.current_catalog)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresTextSearchFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.to_tsvector(row.Name!) }), nameof(PostgresFunctions.to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.to_tsquery("cat") }), nameof(PostgresFunctions.to_tsquery)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.plainto_tsquery("cat") }), nameof(PostgresFunctions.plainto_tsquery)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.phraseto_tsquery("cat") }), nameof(PostgresFunctions.phraseto_tsquery)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.websearch_to_tsquery("cat") }), nameof(PostgresFunctions.websearch_to_tsquery)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rank(row.Name, row.Name) }), nameof(PostgresFunctions.ts_rank)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rank_cd(row.Name, row.Name) }), nameof(PostgresFunctions.ts_rank_cd)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_headline(row.Name!, row.Name) }), nameof(PostgresFunctions.ts_headline)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rank(SqlFunctions.Postgres.to_tsvector(row.Name!), SqlFunctions.Postgres.to_tsquery("cat")) }), nameof(PostgresFunctions.ts_rank)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rank_cd(SqlFunctions.Postgres.to_tsvector(row.Name!), SqlFunctions.Postgres.to_tsquery("cat")) }), nameof(PostgresFunctions.ts_rank_cd)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_headline(row.Name!, SqlFunctions.Postgres.to_tsquery("cat")) }), nameof(PostgresFunctions.ts_headline)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_match(SqlFunctions.Postgres.to_tsvector(row.Name!), SqlFunctions.Postgres.websearch_to_tsquery("cat & dog")) }), nameof(PostgresFunctions.ts_match)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var calls = decoded.Where(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method).ToArray();
            calls.Should().NotBeEmpty();
            calls[0].HasCallReceiver.Should().BeTrue();
            calls[0].CallOperands.Should().HaveCount(((MethodInfo)calls[0].Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var predicate = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.Postgres.ts_match(
                SqlFunctions.Postgres.to_tsvector(row.Name!),
                SqlFunctions.Postgres.websearch_to_tsquery("cat & dog")))
            .Select(row => row.Id);
        var predicateRoot = Prepare(predicate).Roots.Where!;
        var directPredicateBuild = CreateBuild(predicate) with { Dialect = PostgresDialect.Instance };
        directPredicateBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var directPredicate = RenderWith(directPredicateBuild, predicateRoot, predicate: true, ir: true);
        var legacyPredicateBuild = CreateBuild(predicate) with { Dialect = PostgresDialect.Instance };
        legacyPredicateBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacyPredicate = RenderWith(legacyPredicateBuild, predicateRoot, predicate: true, ir: false);
        directPredicate.Sql.Should().Be(legacyPredicate.Sql);
        SerializeParameters(directPredicate.Parameters).Should().Be(SerializeParameters(legacyPredicate.Parameters));

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The native text-search functions (to_tsvector/to_tsquery/ts_rank/ts_headline/@@) require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresSequenceAndHelperFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.nextval("my_seq") }), nameof(PostgresFunctions.nextval)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.setval("my_seq", 5L) }), nameof(PostgresFunctions.setval)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.currval("my_seq") }), nameof(PostgresFunctions.currval)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.lastval() }), nameof(PostgresFunctions.lastval)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.setseed(0.5) }), nameof(PostgresFunctions.setseed)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_typeof(row.Id) }), nameof(PostgresFunctions.pg_typeof)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_typeof("abc") }), nameof(PostgresFunctions.pg_typeof)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.date_bin("1 hour", row.Created, row.Created) }), nameof(PostgresFunctions.date_bin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.make_interval(0, 0, 1, 2, 3, 4.0) }), nameof(PostgresFunctions.make_interval)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");

        var seedCommand = commands[4].Command;
        var seedRoot = Prepare(seedCommand).Roots.Projection![0].Expression!;
        var seedBuild = CreateBuild(seedCommand) with { Dialect = SqliteDialect.Instance };
        seedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var seedGuard = seedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var seedAct = () => IrSqlCompiler.TryEmit(seedGuard, seedRoot, predicate: false);
        seedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The random seed function (setseed) requires PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVariadicFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.concat_ws(",", row.Name, row.Id) }), nameof(CommonFunctions.concat_ws)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.concat_ws(",", row.Name) }), nameof(CommonFunctions.concat_ws)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.format("%s-%s", row.Name, row.Id) }), nameof(PostgresFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.format("%s", row.Name) }), nameof(PostgresFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.num_nulls(row.Id, row.Name) }), nameof(PostgresFunctions.num_nulls)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.num_nulls() }), nameof(PostgresFunctions.num_nulls)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.num_nonnulls(row.Id) }), nameof(PostgresFunctions.num_nonnulls)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.format("%s", SqlFunctions.Postgres.concat_ws("-", row.Name, row.Name)) }), nameof(PostgresFunctions.format)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.First(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var formatCommand = commands[2].Command;
        var formatRoot = Prepare(formatCommand).Roots.Projection![0].Expression!;
        var formatBuild = CreateBuild(formatCommand) with { Dialect = SqliteDialect.Instance };
        formatBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var formatGuard = formatBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var formatAct = () => IrSqlCompiler.TryEmit(formatGuard, formatRoot, predicate: false);
        formatAct.Should().Throw<NotSupportedException>()
            .WithMessage("The extended scalar function library is not supported by this provider: these functions require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresCryptoHashFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        byte a = 0x61, b = 0x62;
        var data = new byte[] { 1, 2 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.digest("abc", "sha256") }), nameof(PostgresFunctions.digest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.digest(row.Name, "sha256") }), nameof(PostgresFunctions.digest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.digest(new byte[] { 0x61, 0x62, 0x63 }, "sha256") }), nameof(PostgresFunctions.digest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.sha256(new byte[] { 0x61, 0x62, 0x63 }) }), nameof(PostgresFunctions.sha256)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.sha224(new byte[0]) }), nameof(PostgresFunctions.sha224)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.sha384(data) }), nameof(PostgresFunctions.sha384)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.sha512(SqlFunctions.Parameter<byte[]>(0)) }), nameof(PostgresFunctions.sha512)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.sha256(new byte[] { a, b, 0x63 }) }), nameof(PostgresFunctions.sha256)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The cryptographic hash functions (digest/sha256/sha224/sha384/sha512) require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresCatalogIntrospectionFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_postmaster_start_time() }), nameof(PostgresFunctions.pg_postmaster_start_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_current_logfile() }), nameof(PostgresFunctions.pg_current_logfile)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_current_logfile("stderr") }), nameof(PostgresFunctions.pg_current_logfile)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_conf_load_time() }), nameof(PostgresFunctions.pg_conf_load_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_jit_available() }), nameof(PostgresFunctions.pg_jit_available)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_my_temp_schema() }), nameof(PostgresFunctions.pg_my_temp_schema)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_is_other_temp_schema("0") }), nameof(PostgresFunctions.pg_is_other_temp_schema)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_notification_queue_usage() }), nameof(PostgresFunctions.pg_notification_queue_usage)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_blocking_pids(row.Id) }), nameof(PostgresFunctions.pg_blocking_pids)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_safe_snapshot_blocking_pids(row.Id) }), nameof(PostgresFunctions.pg_safe_snapshot_blocking_pids)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_trigger_depth() }), nameof(PostgresFunctions.pg_trigger_depth)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_collation_is_visible("0") }), nameof(PostgresFunctions.pg_collation_is_visible)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_table_is_visible(row.Name) }), nameof(PostgresFunctions.pg_table_is_visible)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_function_arguments("1") }), nameof(PostgresFunctions.pg_get_function_arguments)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_indexdef("1") }), nameof(PostgresFunctions.pg_get_indexdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_indexdef("1", 2, true) }), nameof(PostgresFunctions.pg_get_indexdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_ruledef("1") }), nameof(PostgresFunctions.pg_get_ruledef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_ruledef("1", true) }), nameof(PostgresFunctions.pg_get_ruledef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_triggerdef("1") }), nameof(PostgresFunctions.pg_get_triggerdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_triggerdef("1", true) }), nameof(PostgresFunctions.pg_get_triggerdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_userbyid("1") }), nameof(PostgresFunctions.pg_get_userbyid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_viewdef("v") }), nameof(PostgresFunctions.pg_get_viewdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_viewdef("v", true) }), nameof(PostgresFunctions.pg_get_viewdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_viewdef("v", 2) }), nameof(PostgresFunctions.pg_get_viewdef)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_has_role("r", "USAGE") }), nameof(PostgresFunctions.pg_has_role)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_has_role("r", "m", "USAGE") }), nameof(PostgresFunctions.pg_has_role)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_current_snapshot() }), nameof(PostgresFunctions.pg_current_snapshot)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_current_xact_id() }), nameof(PostgresFunctions.pg_current_xact_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_current_xact_id_if_assigned() }), nameof(PostgresFunctions.pg_current_xact_id_if_assigned)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_snapshot_xmax("s") }), nameof(PostgresFunctions.pg_snapshot_xmax)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_snapshot_xmin("s") }), nameof(PostgresFunctions.pg_snapshot_xmin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_visible_in_snapshot("x", "s") }), nameof(PostgresFunctions.pg_visible_in_snapshot)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_xact_commit_timestamp("7") }), nameof(PostgresFunctions.pg_xact_commit_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_xact_status("x") }), nameof(PostgresFunctions.pg_xact_status)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_type_is_visible("0") }), nameof(PostgresFunctions.pg_type_is_visible)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_char_to_encoding("UTF8") }), nameof(PostgresFunctions.pg_char_to_encoding)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_encoding_to_char(6) }), nameof(PostgresFunctions.pg_encoding_to_char)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_basetype("int4") }), nameof(PostgresFunctions.pg_basetype)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_describe_object("1", "2", 0) }), nameof(PostgresFunctions.pg_describe_object)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_tablespace_location("1") }), nameof(PostgresFunctions.pg_tablespace_location)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_settings_get_flags("work_mem") }), nameof(PostgresFunctions.pg_settings_get_flags)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_index_has_property("i", "p") }), nameof(PostgresFunctions.pg_index_has_property)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_indexam_has_property("a", "p") }), nameof(PostgresFunctions.pg_indexam_has_property)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_index_column_has_property("i", 1, "p") }), nameof(PostgresFunctions.pg_index_column_has_property)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_input_is_valid("123", "integer") }), nameof(PostgresFunctions.pg_input_is_valid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.pg_get_serial_sequence("t", "c") }), nameof(PostgresFunctions.pg_get_serial_sequence)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The pg_postmaster_start_time function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresTsvectorHelperFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_to_tsvector(SqlFunctions.Parameter<string?[]>(0)) }), nameof(PostgresFunctions.array_to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_to_tsvector("{\"a\":1}", "[\"numeric\"]") }), nameof(PostgresFunctions.json_to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_to_tsvector("english", "{\"a\":1}", "[\"string\"]") }), nameof(PostgresFunctions.json_to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_to_tsvector("{\"a\":1}", "[\"numeric\"]") }), nameof(PostgresFunctions.jsonb_to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_to_tsvector("english", "{\"a\":1}", "[\"string\"]") }), nameof(PostgresFunctions.jsonb_to_tsvector)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.get_current_ts_config() }), nameof(PostgresFunctions.get_current_ts_config)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.numnode(row.Name) }), nameof(PostgresFunctions.numnode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.numnode(SqlFunctions.Postgres.to_tsquery("a & b")) }), nameof(PostgresFunctions.numnode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.querytree(row.Name) }), nameof(PostgresFunctions.querytree)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.setweight(row.Name, "A") }), nameof(PostgresFunctions.setweight)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.setweight(row.Name, "A", SqlFunctions.Parameter<string?[]>(1)) }), nameof(PostgresFunctions.setweight)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.strip(row.Name) }), nameof(PostgresFunctions.strip)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_delete(row.Name, "a") }), nameof(PostgresFunctions.ts_delete)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_delete(row.Name, SqlFunctions.Parameter<string?[]>(2)) }), nameof(PostgresFunctions.ts_delete)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_filter(row.Name, SqlFunctions.Parameter<string?[]>(3)) }), nameof(PostgresFunctions.ts_filter)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rewrite(row.Name, "a") }), nameof(PostgresFunctions.ts_rewrite)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_rewrite(SqlFunctions.Postgres.to_tsquery("a & b"), SqlFunctions.Postgres.to_tsquery("a"), SqlFunctions.Postgres.to_tsquery("c")) }), nameof(PostgresFunctions.ts_rewrite)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tsquery_phrase(row.Name, row.Name) }), nameof(PostgresFunctions.tsquery_phrase)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tsquery_phrase(row.Name, row.Name, 3) }), nameof(PostgresFunctions.tsquery_phrase)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tsvector_to_array(row.Name) }), nameof(PostgresFunctions.tsvector_to_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.ts_lexize("english", row.Name) }), nameof(PostgresFunctions.ts_lexize)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var calls = decoded.Where(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method).ToArray();
            calls.Should().NotBeEmpty();
            calls[0].HasCallReceiver.Should().BeTrue();
            calls[0].CallOperands.Should().HaveCount(((MethodInfo)calls[0].Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array_to_tsvector function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresCrossProviderAggregateExtrasWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.any_value(row.Amount) }), nameof(PostgresFunctions.any_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.any_value(row.Name) }), nameof(PostgresFunctions.any_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.xmlagg(row.Name) }), nameof(PostgresFunctions.xmlagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_agg_strict(row.Amount) }), nameof(PostgresFunctions.json_agg_strict)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_agg_strict(row.Amount) }), nameof(PostgresFunctions.jsonb_agg_strict)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_object_agg_unique(row.Name, row.Amount) }), nameof(PostgresFunctions.json_object_agg_unique)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_object_agg_unique_strict(row.Name, row.Amount) }), nameof(PostgresFunctions.json_object_agg_unique_strict)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_arrayagg(row.Amount) }), nameof(PostgresFunctions.json_arrayagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_arrayagg(row.Amount) }), nameof(PostgresFunctions.jsonb_arrayagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_objectagg(row.Name, row.Amount) }), nameof(PostgresFunctions.json_objectagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.json_objectagg_unique(row.Name, row.Amount) }), nameof(PostgresFunctions.json_objectagg_unique)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.jsonb_objectagg(row.Name, row.Amount) }), nameof(PostgresFunctions.jsonb_objectagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.grouping(row.Amount) }), nameof(PostgresFunctions.grouping)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var refusal = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.any_value<object>(row) });
        var refusalRoot = Prepare(refusal).Roots.Projection![0].Expression!;
        var refusalBuild = CreateBuild(refusal) with { Dialect = PostgresDialect.Instance };
        refusalBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var refusalVisitor = refusalBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var refusalAct = () => IrSqlCompiler.TryEmit(refusalVisitor, refusalRoot, predicate: false);
        refusalAct.Should().Throw<NotSupportedException>().WithMessage("*any_value*polymorphic*");

        var guardCommand = commands[2].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The xmlagg function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVersionedScalarExtrasWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var v18 = new PostgresDialect(new Version(18, 0));
        var v19 = new PostgresDialect(new Version(19, 0));
        var bytes = "123456789"u8.ToArray();
        var tid = new PgTid(42, 7);
        PgTid? missing = null;
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32_bigint(bytes) }), nameof(PostgresFunctions.crc32_bigint), v18),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32c_bigint(SqlFunctions.Parameter<byte[]>(1)) }), nameof(PostgresFunctions.crc32c_bigint), v18),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32_bigint(new byte[] { 0x31 }) }), nameof(PostgresFunctions.crc32_bigint), v18),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.error_on_null(row.Amount) }), nameof(PostgresFunctions.error_on_null), v19),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.error_on_null(row.Name) }), nameof(PostgresFunctions.error_on_null), v19),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tid_block(tid) }), nameof(PostgresFunctions.tid_block), v19),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tid_offset(tid) }), nameof(PostgresFunctions.tid_offset), v19),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tid_block(missing) }), nameof(PostgresFunctions.tid_block), v19),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.tid_offset(SqlFunctions.Parameter<PgTid>(2)) }), nameof(PostgresFunctions.tid_offset), v19),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var crcCommand = commands[0].Command;
        var crcRoot = Prepare(crcCommand).Roots.Projection![0].Expression!;
        var crcBuild = CreateBuild(crcCommand) with { Dialect = PostgresDialect.Instance };
        crcBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var crcGuard = crcBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var crcAct = () => IrSqlCompiler.TryEmit(crcGuard, crcRoot, predicate: false);
        crcAct.Should().Throw<NotSupportedException>()
            .WithMessage("The crc32 function requires an explicit PostgreSQL 18 or later dialect.");

        var errorCommand = commands[3].Command;
        var errorRoot = Prepare(errorCommand).Roots.Projection![0].Expression!;
        var errorBuild = CreateBuild(errorCommand) with { Dialect = PostgresDialect.Instance };
        errorBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var errorGuard = errorBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var errorAct = () => IrSqlCompiler.TryEmit(errorGuard, errorRoot, predicate: false);
        errorAct.Should().Throw<NotSupportedException>()
            .WithMessage("error_on_null requires a PostgreSQL dialect configured for version 19 or later.");

        var tidCommand = commands[5].Command;
        var tidRoot = Prepare(tidCommand).Roots.Projection![0].Expression!;
        var tidBuild = CreateBuild(tidCommand) with { Dialect = PostgresDialect.Instance };
        tidBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var tidGuard = tidBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var tidAct = () => IrSqlCompiler.TryEmit(tidGuard, tidRoot, predicate: false);
        tidAct.Should().Throw<NotSupportedException>()
            .WithMessage("TID accessors require a PostgreSQL dialect configured for version 19 or later.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedVectorDistanceMarkersWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        using var sqlServer17 = new SqlServer17Context(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=test;TrustServerCertificate=True");
        var target = new Vector(new[] { 1f, 2f, 3f });
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Cosine) }), nameof(SqlFunctions.VectorDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Euclidean) }), nameof(SqlFunctions.VectorDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.DotProduct) }), nameof(SqlFunctions.VectorDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.Cosine, VectorSearchMode.Exact) }), nameof(SqlFunctions.VectorSearchDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.Euclidean, VectorSearchMode.Exact) }), nameof(SqlFunctions.VectorSearchDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.DotProduct, VectorSearchMode.Exact) }), nameof(SqlFunctions.VectorSearchDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.Cosine, VectorSearchMode.Approximate) }), nameof(SqlFunctions.VectorSearchDistance), PostgresDialect.Instance),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Cosine) }), nameof(SqlFunctions.VectorDistance), sqlServer17.Dialect),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Euclidean) }), nameof(SqlFunctions.VectorDistance), sqlServer17.Dialect),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.DotProduct) }), nameof(SqlFunctions.VectorDistance), sqlServer17.Dialect),
            (ctx.From<TypedOpCoreVectorEntity>().Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.Cosine, VectorSearchMode.Exact) }), nameof(SqlFunctions.VectorSearchDistance), sqlServer17.Dialect),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeFalse();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpCoreVectorEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpCoreVectorEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpCoreVectorEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("Vector distance and nearest-neighbor search are not supported by the SqliteDialect provider.");

        var metric = VectorDistanceMetric.Cosine;
        var badMetricCommand = ctx.From<TypedOpCoreVectorEntity>()
            .Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, metric) });
        var badMetricRoot = Prepare(badMetricCommand).Roots.Projection![0].Expression!;
        var badMetricBuild = CreateBuild(badMetricCommand) with { Dialect = PostgresDialect.Instance };
        badMetricBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
        using var badMetricVisitor = badMetricBuild.CreateColumnVisitor(typeof(TypedOpCoreVectorEntity), 0, true);
        var badMetricAct = () => IrSqlCompiler.TryEmit(badMetricVisitor, badMetricRoot, predicate: false);
        badMetricAct.Should().Throw<NotSupportedException>()
            .WithMessage("SqlFunctions.VectorDistance requires a constant VectorDistanceMetric so the provider can select the matching operator.");

        var mode = VectorSearchMode.Exact;
        var badModeCommand = ctx.From<TypedOpCoreVectorEntity>()
            .Select(row => new { V = SqlFunctions.VectorSearchDistance(row.Embedding, target, VectorDistanceMetric.Cosine, mode) });
        var badModeRoot = Prepare(badModeCommand).Roots.Projection![0].Expression!;
        var badModeBuild = CreateBuild(badModeCommand) with { Dialect = PostgresDialect.Instance };
        badModeBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
        using var badModeVisitor = badModeBuild.CreateColumnVisitor(typeof(TypedOpCoreVectorEntity), 0, true);
        var badModeAct = () => IrSqlCompiler.TryEmit(badModeVisitor, badModeRoot, predicate: false);
        badModeAct.Should().Throw<NotSupportedException>()
            .WithMessage("VectorSearch requires a constant VectorSearchMode so the provider can preserve the requested search semantics.");

        var serverGuardCommand = commands[7].Command;
        var serverGuardRoot = Prepare(serverGuardCommand).Roots.Projection![0].Expression!;
        var serverGuardBuild = CreateBuild(serverGuardCommand) with { Dialect = SqlServerDialect.Instance };
        serverGuardBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
        using var serverGuard = serverGuardBuild.CreateColumnVisitor(typeof(TypedOpCoreVectorEntity), 0, true);
        var serverGuardAct = () => IrSqlCompiler.TryEmit(serverGuard, serverGuardRoot, predicate: false);
        serverGuardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The VECTOR_DISTANCE function requires SQL Server major version 17 or later; declared major version: unspecified.");

        var serverMetricCommand = ctx.From<TypedOpCoreVectorEntity>()
            .Select(row => new { V = SqlFunctions.VectorDistance(row.Embedding, target, (VectorDistanceMetric)99) });
        var serverMetricRoot = Prepare(serverMetricCommand).Roots.Projection![0].Expression!;
        var serverMetricBuild = CreateBuild(serverMetricCommand) with { Dialect = sqlServer17.Dialect };
        serverMetricBuild.ColumnsProvider.Add(typeof(TypedOpCoreVectorEntity), false);
        using var serverMetricVisitor = serverMetricBuild.CreateColumnVisitor(typeof(TypedOpCoreVectorEntity), 0, true);
        var serverMetricAct = () => IrSqlCompiler.TryEmit(serverMetricVisitor, serverMetricRoot, predicate: false);
        serverMetricAct.Should().Throw<NotSupportedException>()
            .WithMessage("The vector distance metric '99' is not supported by SQL Server.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedAdvancedAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.bool_and(row.Flag) }), nameof(PostgresFunctions.bool_and)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.bool_or(row.Flag) }), nameof(PostgresFunctions.bool_or)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.every(row.Flag) }), nameof(PostgresFunctions.every)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.bit_and(row.Id) }), nameof(PostgresFunctions.bit_and)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.bit_or(row.Id) }), nameof(PostgresFunctions.bit_or)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.bit_xor(row.Id) }), nameof(PostgresFunctions.bit_xor)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Sql.corr(row.Score, row.Score) }), nameof(CommonFunctions.corr)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Sql.covar_pop(row.Score, row.Score) }), nameof(CommonFunctions.covar_pop)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Sql.covar_samp(row.Score, row.Score) }), nameof(CommonFunctions.covar_samp)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_slope(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_slope)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_intercept(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_intercept)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_r2(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_r2)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_count(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_count)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_avgx(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_avgx)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_avgy(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_avgy)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_sxx(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_sxx)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_sxy(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_sxy)),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.Postgres.regr_syy(row.Amount, row.Id) }), nameof(PostgresFunctions.regr_syy)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpAggregateEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpAggregateEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var boolCommand = commands[0].Command;
        var boolRoot = Prepare(boolCommand).Roots.Projection![0].Expression!;
        var boolBuild = CreateBuild(boolCommand) with { Dialect = SqliteDialect.Instance };
        boolBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var boolGuard = boolBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var boolAct = () => IrSqlCompiler.TryEmit(boolGuard, boolRoot, predicate: false);
        boolAct.Should().Throw<NotSupportedException>()
            .WithMessage("The bool_and/bool_or/every aggregates are not supported by this provider.");

        var bitCommand = commands[3].Command;
        var bitRoot = Prepare(bitCommand).Roots.Projection![0].Expression!;
        var bitBuild = CreateBuild(bitCommand) with { Dialect = SqliteDialect.Instance };
        bitBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var bitGuard = bitBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var bitAct = () => IrSqlCompiler.TryEmit(bitGuard, bitRoot, predicate: false);
        bitAct.Should().Throw<NotSupportedException>()
            .WithMessage("The bit_and/bit_or/bit_xor aggregates are not supported by this provider.");

        var statisticalCommand = commands[6].Command;
        var statisticalRoot = Prepare(statisticalCommand).Roots.Projection![0].Expression!;
        var statisticalBuild = CreateBuild(statisticalCommand) with { Dialect = SqliteDialect.Instance };
        statisticalBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var statisticalGuard = statisticalBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var statisticalAct = () => IrSqlCompiler.TryEmit(statisticalGuard, statisticalRoot, predicate: false);
        statisticalAct.Should().Throw<NotSupportedException>()
            .WithMessage("The statistical (corr/covar) aggregates are not supported by this provider.");

        var regressionCommand = commands[9].Command;
        var regressionRoot = Prepare(regressionCommand).Roots.Projection![0].Expression!;
        var regressionBuild = CreateBuild(regressionCommand) with { Dialect = SqliteDialect.Instance };
        regressionBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var regressionGuard = regressionBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var regressionAct = () => IrSqlCompiler.TryEmit(regressionGuard, regressionRoot, predicate: false);
        regressionAct.Should().Throw<NotSupportedException>()
            .WithMessage("The regr_* aggregates are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedStringAndArrayAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",") }), nameof(CommonFunctions.string_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Id, "|") }), nameof(CommonFunctions.string_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_agg(row.Id) }), nameof(PostgresFunctions.array_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_agg(row.Name) }), nameof(PostgresFunctions.array_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",") }), nameof(CommonFunctions.string_agg), NextORM.MySql.MySqlDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",") }), nameof(CommonFunctions.string_agg), SqlServerDialect.Instance),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var arrayCommand = commands[2].Command;
        var arrayRoot = Prepare(arrayCommand).Roots.Projection![0].Expression!;
        var arrayBuild = CreateBuild(arrayCommand) with { Dialect = SqliteDialect.Instance };
        arrayBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var arrayGuard = arrayBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var arrayAct = () => IrSqlCompiler.TryEmit(arrayGuard, arrayRoot, predicate: false);
        arrayAct.Should().Throw<NotSupportedException>()
            .WithMessage("The string_agg/array_agg aggregates are not supported by this provider.");

        var mysqlSeparatorCommand = ctx.From<TypedOpEntity>()
            .Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, SqlFunctions.Parameter<string>(0)) });
        var mysqlSeparatorRoot = Prepare(mysqlSeparatorCommand).Roots.Projection![0].Expression!;
        var mysqlSeparatorBuild = CreateBuild(mysqlSeparatorCommand) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
        mysqlSeparatorBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var mysqlSeparatorGuard = mysqlSeparatorBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var mysqlSeparatorAct = () => IrSqlCompiler.TryEmit(mysqlSeparatorGuard, mysqlSeparatorRoot, predicate: false);
        mysqlSeparatorAct.Should().Throw<NotSupportedException>()
            .WithMessage("The GROUP_CONCAT separator on MySQL/MariaDB requires a non-null constant string literal: the SEPARATOR grammar accepts a text token, not a parameter or an expression.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseSimpleAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uniq(row.Name) }), nameof(ClickHouseFunctions.uniq)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uniq_exact(row.Name) }), nameof(ClickHouseFunctions.uniq_exact)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uniq_combined(row.Name) }), nameof(ClickHouseFunctions.uniq_combined)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uniq_hll12(row.Name) }), nameof(ClickHouseFunctions.uniq_hll12)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile(0.5, row.Id) }), nameof(ClickHouseFunctions.quantile)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_exact(0.9, row.Id) }), nameof(ClickHouseFunctions.quantile_exact)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_timing(0.5, row.Id) }), nameof(ClickHouseFunctions.quantile_timing)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.median(row.Id) }), nameof(ClickHouseFunctions.median)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.top_k(3, row.Id) }), nameof(ClickHouseFunctions.top_k)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.top_k_weighted(2, row.Id, row.Amount) }), nameof(ClickHouseFunctions.top_k_weighted)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array(row.Id) }), nameof(ClickHouseFunctions.group_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_uniq_array(row.Id) }), nameof(ClickHouseFunctions.group_uniq_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.arg_min(row.Name, row.Id) }), nameof(ClickHouseFunctions.arg_min)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.arg_max(row.Name, row.Id) }), nameof(ClickHouseFunctions.arg_max)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.any_last(row.Name) }), nameof(ClickHouseFunctions.any_last)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.any_agg(row.Name) }), nameof(CommonFunctions.any_agg)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guards = new (int CommandIndex, string Message)[]
        {
            (0, "The uniq/uniqExact/uniqCombined/uniqHLL12 aggregates are not supported by this provider."),
            (4, "The quantile/median aggregates are not supported by this provider."),
            (8, "The topK/topKWeighted aggregates are not supported by this provider."),
            (10, "The groupArray/groupUniqArray aggregates are not supported by this provider."),
            (12, "The argMin/argMax aggregates are not supported by this provider."),
            (14, "The anyLast aggregates are not supported by this provider."),
            (15, "The ANY_VALUE/any aggregates are not supported by this provider."),
        };
        foreach (var (index, message) in guards)
        {
            var guardCommand = commands[index].Command;
            var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
            var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
            guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
            guardAct.Should().Throw<NotSupportedException>().WithMessage(message);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseQuantilesAggregateWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var levels = new[] { 0.25, 0.5 };
        var command = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles(new[] { 0.25, 0.5, 0.75 }, row.Id) });
        var analysis = Prepare(command);
        var root = analysis.Roots.Projection![0].Expression!;
        var decoded = Decode(analysis, root);
        var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == nameof(ClickHouseFunctions.quantiles));
        call.HasCallReceiver.Should().BeTrue();
        call.CallOperands.Should().HaveCount(3);
        var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var emitted = 0;
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                emitted++;
        });
        var direct = RenderWith(directBuild, root, predicate: false, ir: true);
        var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
        emitted.Should().Be(1);
        direct.Sql.Should().Be(legacy.Sql);
        SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));

        var capturedCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles(levels, row.Id) });
        var capturedRoot = Prepare(capturedCommand).Roots.Projection![0].Expression!;
        var capturedBuild = CreateBuild(capturedCommand) with { Dialect = ClickHouseDialect.Instance };
        capturedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedVisitor = capturedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedAct = () => IrSqlCompiler.TryEmit(capturedVisitor, capturedRoot, predicate: false);
        capturedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The quantiles levels must be inline expressions, not a captured array.");

        var guardRoot = Prepare(command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The quantile/median aggregates are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseCatalogueAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.entropy(row.Id) }), nameof(ClickHouseFunctions.entropy)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.first_value(row.Name) }), nameof(ClickHouseFunctions.first_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.last_value(row.Name) }), nameof(ClickHouseFunctions.last_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.max_intersections(row.Created, row.Id) }), nameof(ClickHouseFunctions.max_intersections)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.max_intersections_position(row.Created, row.Id) }), nameof(ClickHouseFunctions.max_intersections_position)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.simple_linear_regression(row.Score, row.Id) }), nameof(ClickHouseFunctions.simple_linear_regression)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.delta_sum(row.Id) }), nameof(ClickHouseFunctions.delta_sum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.delta_sum_timestamp(row.Id, row.Created) }), nameof(ClickHouseFunctions.delta_sum_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.gini(row.Id) }), nameof(ClickHouseFunctions.gini)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.skew_pop(row.Score) }), nameof(ClickHouseFunctions.skew_pop)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.skew_samp(row.Score) }), nameof(ClickHouseFunctions.skew_samp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.kurt_pop(row.Score) }), nameof(ClickHouseFunctions.kurt_pop)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.kurt_samp(row.Score) }), nameof(ClickHouseFunctions.kurt_samp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.rank_corr(row.Score, row.Id) }), nameof(ClickHouseFunctions.rank_corr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.contingency(row.Name, row.Id) }), nameof(ClickHouseFunctions.contingency)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cramers_v(row.Name, row.Id) }), nameof(ClickHouseFunctions.cramers_v)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cramers_v_bias_corrected(row.Name, row.Id) }), nameof(ClickHouseFunctions.cramers_v_bias_corrected)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.theils_u(row.Name, row.Id) }), nameof(ClickHouseFunctions.theils_u)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.welch_t_test(row.Score, row.Id) }), nameof(ClickHouseFunctions.welch_t_test)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.student_t_test(row.Score, row.Id) }), nameof(ClickHouseFunctions.student_t_test)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.student_t_test_one_sample(row.Score, 0.5) }), nameof(ClickHouseFunctions.student_t_test_one_sample)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.mann_whitney_u_test(row.Score, row.Id) }), nameof(ClickHouseFunctions.mann_whitney_u_test)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.kolmogorov_smirnov_test(row.Score, row.Id) }), nameof(ClickHouseFunctions.kolmogorov_smirnov_test)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.analysis_of_variance(row.Score, row.Id) }), nameof(ClickHouseFunctions.analysis_of_variance)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.any_heavy(row.Name) }), nameof(ClickHouseFunctions.any_heavy)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sum_count(row.Id) }), nameof(ClickHouseFunctions.sum_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sum_kahan(row.Score) }), nameof(ClickHouseFunctions.sum_kahan)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_moving_avg(row.Score) }), nameof(ClickHouseFunctions.group_array_moving_avg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_moving_sum(row.Id) }), nameof(ClickHouseFunctions.group_array_moving_sum)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The entropy aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseParameterisedCatalogueAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var level = 0.5;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_tdigest(0.5, row.Score) }), nameof(ClickHouseFunctions.quantile_tdigest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_gk(100, 0.9, row.Score) }), nameof(ClickHouseFunctions.quantile_gk)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_dd(0.01, 0.5, row.Score) }), nameof(ClickHouseFunctions.quantile_dd)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_bfloat16(1.0, row.Score) }), nameof(ClickHouseFunctions.quantile_bfloat16)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_prometheus_histogram(0.95, row.Score, row.Id) }), nameof(ClickHouseFunctions.quantile_prometheus_histogram)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.approx_top_k(3, row.Name) }), nameof(ClickHouseFunctions.approx_top_k)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.approx_top_sum(3, row.Name, row.Score) }), nameof(ClickHouseFunctions.approx_top_sum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uniq_up_to(100, row.Id) }), nameof(ClickHouseFunctions.uniq_up_to)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.histogram(10, row.Score) }), nameof(ClickHouseFunctions.histogram)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.mean_z_test(0.25, 0.25, 0.95, row.Score, row.Id) }), nameof(ClickHouseFunctions.mean_z_test)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_sorted(5, row.Id) }), nameof(ClickHouseFunctions.group_array_sorted)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_last(5, row.Id) }), nameof(ClickHouseFunctions.group_array_last)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantile_bfloat16(level, row.Score) }), nameof(ClickHouseFunctions.quantile_bfloat16)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The quantile_tdigest aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHousePluralQuantilesCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedLevels = new[] { 0.25, 0.75 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_exact(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_exact)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_exact_low(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_exact_low)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_exact_high(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_exact_high)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_exact_weighted(new[] { 0.25, 0.75 }, row.Score, row.Id) }), nameof(ClickHouseFunctions.quantiles_exact_weighted)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_timing(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_timing)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_tdigest(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_tdigest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_bfloat16(new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_bfloat16)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_dd(0.01, new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_dd)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_gk(100, new[] { 0.25, 0.75 }, row.Score) }), nameof(ClickHouseFunctions.quantiles_gk)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_prometheus_histogram(new[] { 0.25, 0.75 }, row.Score, row.Id) }), nameof(ClickHouseFunctions.quantiles_prometheus_histogram)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.quantiles_exact(capturedLevels, row.Score) });
        var capturedRoot = Prepare(capturedCommand).Roots.Projection![0].Expression!;
        var capturedBuild = CreateBuild(capturedCommand) with { Dialect = ClickHouseDialect.Instance };
        capturedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedVisitor = capturedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedAct = () => IrSqlCompiler.TryEmit(capturedVisitor, capturedRoot, predicate: false);
        capturedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The quantiles levels must be inline expressions, not a captured array.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The quantiles_exact aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseVariableArityAndTimeSeriesCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_concat(row.Name) }), nameof(ClickHouseFunctions.group_concat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_concat(", ", row.Name) }), nameof(ClickHouseFunctions.group_concat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_concat(", ", 10, row.Name) }), nameof(ClickHouseFunctions.group_concat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_sample(5, row.Id) }), nameof(ClickHouseFunctions.group_array_sample)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_sample(5, 42, row.Id) }), nameof(ClickHouseFunctions.group_array_sample)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_insert_at(row.Id, 2u) }), nameof(ClickHouseFunctions.group_array_insert_at)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_insert_at(0, 5u, row.Id, 2u) }), nameof(ClickHouseFunctions.group_array_insert_at)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_series_group_sum(row.Created, row.Score) }), nameof(ClickHouseFunctions.time_series_group_sum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_series_group_rate_sum(row.Created, row.Score) }), nameof(ClickHouseFunctions.time_series_group_rate_sum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_series_instant_rate_to_grid(10L, 100L, 5L, 30L, row.Created, row.Score) }), nameof(ClickHouseFunctions.time_series_instant_rate_to_grid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_series_rate_to_grid(10L, 100L, 5L, 30L, row.Created, row.Score) }), nameof(ClickHouseFunctions.time_series_rate_to_grid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_series_resample_to_grid_with_staleness(10L, 100L, 5L, 30L, row.Created, row.Score) }), nameof(ClickHouseFunctions.time_series_resample_to_grid_with_staleness)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The group_concat aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseSequenceAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedConditions = new[] { true, false };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.window_funnel(3600, row.Created, row.Id <= 2, row.Id <= 5) }), nameof(ClickHouseFunctions.window_funnel)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sequence_match("(?1)(?2)", row.Created, row.Id <= 1, row.Id <= 2) }), nameof(ClickHouseFunctions.sequence_match)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.retention(row.Id <= 2, row.Id <= 5) }), nameof(ClickHouseFunctions.retention)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.retention(capturedConditions) });
        var capturedRoot = Prepare(capturedCommand).Roots.Projection![0].Expression!;
        var capturedBuild = CreateBuild(capturedCommand) with { Dialect = ClickHouseDialect.Instance };
        capturedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedVisitor = capturedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedAct = () => IrSqlCompiler.TryEmit(capturedVisitor, capturedRoot, predicate: false);
        capturedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The windowFunnel/retention/sequenceMatch conditions must be inline expressions, not a captured array.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The windowFunnel/retention/sequenceMatch aggregates are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedFilteredStringAndArrayAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var threshold = 0;
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id > 0) }), nameof(CommonFunctions.string_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id == 2) }), nameof(CommonFunctions.string_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id > 0) }), nameof(CommonFunctions.string_agg), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id == 2) }), nameof(CommonFunctions.string_agg), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.array_agg(row.Id, () => row.Id > 0) }), nameof(PostgresFunctions.array_agg), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id > threshold) }), nameof(CommonFunctions.string_agg), PostgresDialect.Instance),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var fallbackCommand = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.Sql.string_agg(row.Name, ",", () => row.Id > threshold && row.Id + 1 > 2)
        });
        var fallbackRoot = Prepare(fallbackCommand).Roots.Projection![0].Expression!;
        var fallbackDirectBuild = CreateBuild(fallbackCommand) with { Dialect = PostgresDialect.Instance };
        fallbackDirectBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using (var fallbackVisitor = fallbackDirectBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
        {
            IrSqlCompiler.TryEmit(fallbackVisitor, fallbackRoot, predicate: false).Should().BeFalse();
            fallbackDirectBuild.Params.Should().BeEmpty("a rejected direct filter emission must not bind parameters");
            fallbackVisitor.ToString().Should().BeEmpty();
        }
        var fallbackLegacyBuild = CreateBuild(fallbackCommand) with { Dialect = PostgresDialect.Instance };
        fallbackLegacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var fallbackLegacy = RenderWith(fallbackLegacyBuild, fallbackRoot, predicate: false, ir: false);
        fallbackLegacy.Sql.Should().Contain("filter (where ");

        var unsupportedFilterCommand = commands[0].Command;
        var unsupportedFilterRoot = Prepare(unsupportedFilterCommand).Roots.Projection![0].Expression!;
        var unsupportedFilterBuild = CreateBuild(unsupportedFilterCommand) with { Dialect = SqlServerDialect.Instance };
        unsupportedFilterBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var unsupportedFilterVisitor = unsupportedFilterBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var unsupportedFilterAct = () => IrSqlCompiler.TryEmit(unsupportedFilterVisitor, unsupportedFilterRoot, predicate: false);
        unsupportedFilterAct.Should().Throw<NotSupportedException>()
            .WithMessage("The FILTER clause is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseSequenceCountAndEventsCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedConditions = new[] { true, false };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sequence_count("(?1)(?2)", row.Created, row.Id <= 2, row.Id <= 5) }), nameof(ClickHouseFunctions.sequence_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sequence_match_events("(?1)(?2)", row.Created, row.Id <= 2, row.Id <= 5) }), nameof(ClickHouseFunctions.sequence_match_events)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sequence_count("(?1)", row.Created, capturedConditions) });
        var capturedRoot = Prepare(capturedCommand).Roots.Projection![0].Expression!;
        var capturedBuild = CreateBuild(capturedCommand) with { Dialect = ClickHouseDialect.Instance };
        capturedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedVisitor = capturedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedAct = () => IrSqlCompiler.TryEmit(capturedVisitor, capturedRoot, predicate: false);
        capturedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The sequence_count conditions must be inline expressions, not a captured array.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The sequence_count aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseSequenceNextNodeAndGroupFormatCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedConditions = new[] { true, false };
        var capturedValues = new object?[] { 1, "a" };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.ClickHouse.sequence_next_node(
                    "forward", "head", row.Created, row.Id, row.Id > 0, row.Id <= 2, row.Id <= 5)
            }), nameof(ClickHouseFunctions.sequence_next_node)),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.ClickHouse.group_format("JSON", row.Id, row.Name)
            }), nameof(ClickHouseFunctions.group_format)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var nextNodeCommand = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.sequence_next_node(
                "forward", "head", row.Created, row.Id, row.Id > 0, capturedConditions)
        });
        var nextNodeRoot = Prepare(nextNodeCommand).Roots.Projection![0].Expression!;
        var nextNodeBuild = CreateBuild(nextNodeCommand) with { Dialect = ClickHouseDialect.Instance };
        nextNodeBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var nextNodeVisitor = nextNodeBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var nextNodeAct = () => IrSqlCompiler.TryEmit(nextNodeVisitor, nextNodeRoot, predicate: false);
        nextNodeAct.Should().Throw<NotSupportedException>()
            .WithMessage("The sequence_next_node events must be inline expressions, not a captured array.");

        var groupFormatCommand = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.group_format("JSON", capturedValues)
        });
        var groupFormatRoot = Prepare(groupFormatCommand).Roots.Projection![0].Expression!;
        var groupFormatBuild = CreateBuild(groupFormatCommand) with { Dialect = ClickHouseDialect.Instance };
        groupFormatBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var groupFormatVisitor = groupFormatBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var groupFormatAct = () => IrSqlCompiler.TryEmit(groupFormatVisitor, groupFormatRoot, predicate: false);
        groupFormatAct.Should().Throw<NotSupportedException>()
            .WithMessage("The group_format values must be inline expressions, not a captured array.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArrayMapIntersectCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.max_map(row.Values, row.Values) }), nameof(ClickHouseFunctions.max_map)),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.min_map(row.Values, row.Values) }), nameof(ClickHouseFunctions.min_map)),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_array_intersect(row.Values) }), nameof(ClickHouseFunctions.group_array_intersect)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpArrayEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpArrayEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpArrayEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The max_map aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseSparkbarCatalogueWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sparkbar(3, row.Id, row.Score) }), nameof(ClickHouseFunctions.sparkbar)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sparkbar(3, 0, 5, row.Id, row.Score) }), nameof(ClickHouseFunctions.sparkbar)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The sparkbar aggregate is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMultiIfWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.ClickHouse.multi_if(
                    SqlFunctions.ClickHouse.when(row.Id == 1, "one"),
                    SqlFunctions.ClickHouse.when(row.Id == 2, "two"),
                    SqlFunctions.ClickHouse.otherwise("many"))
            }), nameof(ClickHouseFunctions.multi_if)),
            (ctx.From<TypedOpEntity>().Select(row => new
            {
                V = SqlFunctions.ClickHouse.multi_if(
                    SqlFunctions.ClickHouse.when(row.Id == 1, 10),
                    SqlFunctions.ClickHouse.otherwise(20))
            }), nameof(ClickHouseFunctions.multi_if)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedBranches = new ClickHouseFunctions.MultiIfBranch<string>[2];
        var capturedCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.multi_if(capturedBranches) });
        var capturedRoot = Prepare(capturedCommand).Roots.Projection![0].Expression!;
        var capturedBuild = CreateBuild(capturedCommand) with { Dialect = ClickHouseDialect.Instance };
        capturedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedVisitor = capturedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedAct = () => IrSqlCompiler.TryEmit(capturedVisitor, capturedRoot, predicate: false);
        capturedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The multiIf branches must be inline when(...)/otherwise(...) calls.");

        var missingElseCommand = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.multi_if(SqlFunctions.ClickHouse.when(row.Id == 1, "one"))
        });
        var missingElseRoot = Prepare(missingElseCommand).Roots.Projection![0].Expression!;
        var missingElseBuild = CreateBuild(missingElseCommand) with { Dialect = ClickHouseDialect.Instance };
        missingElseBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var missingElseVisitor = missingElseBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var missingElseAct = () => IrSqlCompiler.TryEmit(missingElseVisitor, missingElseRoot, predicate: false);
        missingElseAct.Should().Throw<NotSupportedException>()
            .WithMessage("multiIf requires a final otherwise(...) branch.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The multiIf conditional function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedConditionalBuiltinsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.nullif(row.Id, 0) }), nameof(CommonFunctions.nullif), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.greatest(row.Id, row.ParentId) }), nameof(CommonFunctions.greatest), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.least(row.Id, row.ParentId) }), nameof(CommonFunctions.least), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.greatest(row.Id) }), nameof(CommonFunctions.greatest), SqliteDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.iif(row.Id > 0, "yes", "no") }), nameof(CommonFunctions.iif), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.iif(row.Id > 0, "yes", "no") }), nameof(CommonFunctions.iif), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.iif(row.Id > 0, "yes", "no") }), nameof(CommonFunctions.iif), SqlServerDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.choose(1, "a", "b", "c") }), nameof(SqlServerFunctions.choose), SqlServerDialect.Instance),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var emptyGreatest = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.greatest<int>() });
        var emptyGreatestRoot = Prepare(emptyGreatest).Roots.Projection![0].Expression!;
        var emptyGreatestBuild = CreateBuild(emptyGreatest) with { Dialect = PostgresDialect.Instance };
        emptyGreatestBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var emptyGreatestVisitor = emptyGreatestBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var emptyGreatestAct = () => IrSqlCompiler.TryEmit(emptyGreatestVisitor, emptyGreatestRoot, predicate: false);
        emptyGreatestAct.Should().Throw<NotSupportedException>()
            .WithMessage("greatest/least requires at least one argument.");

        var chooseCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.choose(1, "a", "b") });
        var chooseRoot = Prepare(chooseCommand).Roots.Projection![0].Expression!;
        var chooseBuild = CreateBuild(chooseCommand) with { Dialect = PostgresDialect.Instance };
        chooseBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var chooseVisitor = chooseBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var chooseAct = () => IrSqlCompiler.TryEmit(chooseVisitor, chooseRoot, predicate: false);
        chooseAct.Should().Throw<NotSupportedException>()
            .WithMessage("The choose conditional function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedDateBuiltinsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_trunc("month", row.Created) }), nameof(CommonFunctions.date_trunc), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_add("day", 3, row.Created) }), nameof(CommonFunctions.date_add), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_diff("day", row.Created, row.Created) }), nameof(CommonFunctions.date_diff), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_diff_big("day", row.Created, row.Created) }), nameof(CommonFunctions.date_diff_big), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.end_of_month(row.Created) }), nameof(CommonFunctions.end_of_month), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_from_parts(2024, 5, 6) }), nameof(CommonFunctions.date_from_parts), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_trunc("month", row.Created) }), nameof(CommonFunctions.date_trunc), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_diff("day", row.Created, row.Created) }), nameof(CommonFunctions.date_diff), SqliteDialect.Instance),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedField = "month";
        var capturedFieldCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_trunc(capturedField, row.Created) });
        var capturedFieldRoot = Prepare(capturedFieldCommand).Roots.Projection![0].Expression!;
        var capturedFieldBuild = CreateBuild(capturedFieldCommand) with { Dialect = PostgresDialect.Instance };
        capturedFieldBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedFieldVisitor = capturedFieldBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedFieldAct = () => IrSqlCompiler.TryEmit(capturedFieldVisitor, capturedFieldRoot, predicate: false);
        capturedFieldAct.Should().Throw<NotSupportedException>()
            .WithMessage("The date_trunc field must be a constant string.");

        var sqliteTruncCommand = commands[0].Command;
        var sqliteTruncRoot = Prepare(sqliteTruncCommand).Roots.Projection![0].Expression!;
        var sqliteTruncBuild = CreateBuild(sqliteTruncCommand) with { Dialect = SqliteDialect.Instance };
        sqliteTruncBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var sqliteTruncVisitor = sqliteTruncBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var sqliteTruncAct = () => IrSqlCompiler.TryEmit(sqliteTruncVisitor, sqliteTruncRoot, predicate: false);
        sqliteTruncAct.Should().Throw<NotSupportedException>()
            .WithMessage("The date_trunc function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedDatePartAndFullTextBuiltinsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("year", row.Created) }), nameof(CommonFunctions.extract), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("quarter", row.Created) }), nameof(CommonFunctions.extract), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_part("epoch", row.Created) }), nameof(CommonFunctions.date_part), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.contains(row.Name, "foo") }), nameof(CommonFunctions.contains), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.freetext(row.Name, "foo") }), nameof(CommonFunctions.freetext), PostgresDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("quarter", row.Created) }), nameof(CommonFunctions.extract), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("dow", row.Created) }), nameof(CommonFunctions.extract), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_part("epoch", row.Created) }), nameof(CommonFunctions.date_part), ClickHouseDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("year", row.Created) }), nameof(CommonFunctions.extract), SqlServerDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.contains(row.Name, "foo") }), nameof(CommonFunctions.contains), SqlServerDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.freetext(row.Name, "foo") }), nameof(CommonFunctions.freetext), SqlServerDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("quarter", row.Created) }), nameof(CommonFunctions.extract), NextORM.MySql.MySqlDialect.Instance),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.contains(row.Name, "foo") }), nameof(CommonFunctions.contains), NextORM.MySql.MySqlDialect.Instance),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedPart = "year";
        var capturedPartCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract(capturedPart, row.Created) });
        var capturedPartRoot = Prepare(capturedPartCommand).Roots.Projection![0].Expression!;
        var capturedPartBuild = CreateBuild(capturedPartCommand) with { Dialect = PostgresDialect.Instance };
        capturedPartBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedPartVisitor = capturedPartBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedPartAct = () => IrSqlCompiler.TryEmit(capturedPartVisitor, capturedPartRoot, predicate: false);
        capturedPartAct.Should().Throw<NotSupportedException>()
            .WithMessage("The date part must be a constant string.");

        var numericWrong = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.date_part("year", row.Created) });
        var numericWrongRoot = Prepare(numericWrong).Roots.Projection![0].Expression!;
        var numericWrongBuild = CreateBuild(numericWrong) with { Dialect = PostgresDialect.Instance };
        numericWrongBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var numericWrongVisitor = numericWrongBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var numericWrongAct = () => IrSqlCompiler.TryEmit(numericWrongVisitor, numericWrongRoot, predicate: false);
        numericWrongAct.Should().Throw<NotSupportedException>()
            .WithMessage("date_part only provides the numeric 'epoch' part; use extract for the 'year' part.");

        var epochExtract = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("epoch", row.Created) });
        var epochExtractRoot = Prepare(epochExtract).Roots.Projection![0].Expression!;
        var epochExtractBuild = CreateBuild(epochExtract) with { Dialect = PostgresDialect.Instance };
        epochExtractBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var epochExtractVisitor = epochExtractBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var epochExtractAct = () => IrSqlCompiler.TryEmit(epochExtractVisitor, epochExtractRoot, predicate: false);
        epochExtractAct.Should().Throw<NotSupportedException>()
            .WithMessage("'epoch' is a numeric date part; use date_part.");

        var unsupportedPart = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.extract("decade", row.Created) });
        var unsupportedPartRoot = Prepare(unsupportedPart).Roots.Projection![0].Expression!;
        var unsupportedPartBuild = CreateBuild(unsupportedPart) with { Dialect = PostgresDialect.Instance };
        unsupportedPartBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var unsupportedPartVisitor = unsupportedPartBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var unsupportedPartAct = () => IrSqlCompiler.TryEmit(unsupportedPartVisitor, unsupportedPartRoot, predicate: false);
        unsupportedPartAct.Should().Throw<NotSupportedException>()
            .WithMessage("'decade' is not a supported date part for this provider.");

        var sqliteFullText = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.contains(row.Name, "foo") });
        var sqliteFullTextRoot = Prepare(sqliteFullText).Roots.Projection![0].Expression!;
        var sqliteFullTextBuild = CreateBuild(sqliteFullText) with { Dialect = SqliteDialect.Instance };
        sqliteFullTextBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var sqliteFullTextVisitor = sqliteFullTextBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var sqliteFullTextAct = () => IrSqlCompiler.TryEmit(sqliteFullTextVisitor, sqliteFullTextRoot, predicate: false);
        sqliteFullTextAct.Should().Throw<NotSupportedException>()
            .WithMessage("The full-text predicates (contains/freetext) are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerStringScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.patindex("%a%", row.Name) }), nameof(SqlServerFunctions.patindex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.quotename(row.Name) }), nameof(SqlServerFunctions.quotename)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.quotename(row.Name, "[") }), nameof(SqlServerFunctions.quotename)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.soundex(row.Name) }), nameof(SqlServerFunctions.soundex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.difference(row.Name, "abc") }), nameof(SqlServerFunctions.difference)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.string_escape(row.Name, "json") }), nameof(SqlServerFunctions.string_escape)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.unicode(row.Name) }), nameof(SqlServerFunctions.unicode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.nchar(65) }), nameof(SqlServerFunctions.nchar)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.format(row.Id, "N") }), nameof(SqlServerFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.format(row.Id, "N", "en-US") }), nameof(SqlServerFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.stuff(row.Name, 2, 3, "xy") }), nameof(SqlServerFunctions.stuff)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The patindex function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerMathAndSystemScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.acos(0.5) }), nameof(SqlServerFunctions.acos)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.asin(0.5) }), nameof(SqlServerFunctions.asin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.atan(0.5) }), nameof(SqlServerFunctions.atan)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.atn2(1.0, 2.0) }), nameof(SqlServerFunctions.atn2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.sysdatetime() }), nameof(SqlServerFunctions.sysdatetime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.sysdatetimeoffset() }), nameof(SqlServerFunctions.sysdatetimeoffset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.sysutcdatetime() }), nameof(SqlServerFunctions.sysutcdatetime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.newsequentialid() }), nameof(SqlServerFunctions.newsequentialid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.current_request_id() }), nameof(SqlServerFunctions.current_request_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.current_timezone() }), nameof(SqlServerFunctions.current_timezone)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.current_timezone_id() }), nameof(SqlServerFunctions.current_timezone_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.current_transaction_id() }), nameof(SqlServerFunctions.current_transaction_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.publishingservername() }), nameof(SqlServerFunctions.publishingservername)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.scope_identity() }), nameof(SqlServerFunctions.scope_identity)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.xact_state() }), nameof(SqlServerFunctions.xact_state)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.rowcount_big() }), nameof(SqlServerFunctions.rowcount_big)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.min_active_rowversion() }), nameof(SqlServerFunctions.min_active_rowversion)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The acos function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerMetadataScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.col_length(row.Name, row.Name) }), nameof(SqlServerFunctions.col_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.col_name(row.Id, 1) }), nameof(SqlServerFunctions.col_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.ident_incr(row.Name) }), nameof(SqlServerFunctions.ident_incr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.ident_seed(row.Name) }), nameof(SqlServerFunctions.ident_seed)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.ident_current(row.Name) }), nameof(SqlServerFunctions.ident_current)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.index_col(row.Name, 1, 2) }), nameof(SqlServerFunctions.index_col)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.object_definition(row.Id) }), nameof(SqlServerFunctions.object_definition)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.object_id(row.Name) }), nameof(SqlServerFunctions.object_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.object_name(row.Id) }), nameof(SqlServerFunctions.object_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.object_schema_name(row.Id) }), nameof(SqlServerFunctions.object_schema_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.stats_date(row.Id, 1) }), nameof(SqlServerFunctions.stats_date)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.db_id() }), nameof(SqlServerFunctions.db_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.db_id(row.Name) }), nameof(SqlServerFunctions.db_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.db_name() }), nameof(SqlServerFunctions.db_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.db_name(1) }), nameof(SqlServerFunctions.db_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.original_db_name() }), nameof(SqlServerFunctions.original_db_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.schema_id() }), nameof(SqlServerFunctions.schema_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.schema_id(row.Name) }), nameof(SqlServerFunctions.schema_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.schema_name() }), nameof(SqlServerFunctions.schema_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.schema_name(1) }), nameof(SqlServerFunctions.schema_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.type_id(row.Name) }), nameof(SqlServerFunctions.type_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.type_name(1) }), nameof(SqlServerFunctions.type_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.filegroup_id(row.Name) }), nameof(SqlServerFunctions.filegroup_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.filegroup_name(1) }), nameof(SqlServerFunctions.filegroup_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.file_id(row.Name) }), nameof(SqlServerFunctions.file_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.file_idex(row.Name) }), nameof(SqlServerFunctions.file_idex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.file_name(1) }), nameof(SqlServerFunctions.file_name)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.getansinull() }), nameof(SqlServerFunctions.getansinull)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.parsename(row.Name, 1) }), nameof(SqlServerFunctions.parsename)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.str(row.Score) }), nameof(SqlServerFunctions.str)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.str(row.Score, 5) }), nameof(SqlServerFunctions.str)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.str(row.Score, 5, 2) }), nameof(SqlServerFunctions.str)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.isdate(row.Name) }), nameof(SqlServerFunctions.isdate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.isnumeric(row.Name) }), nameof(SqlServerFunctions.isnumeric)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.parse(row.Name) }), nameof(SqlServerFunctions.parse)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_parse(row.Name) }), nameof(SqlServerFunctions.try_parse)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The col_length function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerDateScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var origin = new DateTime(2020, 1, 1);
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.datename("month", row.Created) }), nameof(SqlServerFunctions.datename)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.date_bucket("day", 1, row.Created) }), nameof(SqlServerFunctions.date_bucket)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.date_bucket("week", 2, row.Created, origin) }), nameof(SqlServerFunctions.date_bucket)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.switchoffset(SqlFunctions.SqlServer.sysdatetimeoffset(), "-08:00") }), nameof(SqlServerFunctions.switchoffset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.switchoffset(SqlFunctions.SqlServer.sysdatetimeoffset(), 480) }), nameof(SqlServerFunctions.switchoffset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.todatetimeoffset(row.Created, "+02:00") }), nameof(SqlServerFunctions.todatetimeoffset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.todatetimeoffset(row.Created, -120) }), nameof(SqlServerFunctions.todatetimeoffset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.smalldatetimefromparts(2020, 1, 2, 3, 4) }), nameof(SqlServerFunctions.smalldatetimefromparts)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.datetimefromparts(2020, 1, 2, 3, 4, 5, 6) }), nameof(SqlServerFunctions.datetimefromparts)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The datename function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerFromPartsPrecisionScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        const byte bytePrecision = 5;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.timefromparts(0, 0, 0, 0, 0) }), nameof(SqlServerFunctions.timefromparts)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.timefromparts(0, 0, 0, 0, 7) }), nameof(SqlServerFunctions.timefromparts)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.datetime2fromparts(2020, 1, 1, 0, 0, 0, 0, 0) }), nameof(SqlServerFunctions.datetime2fromparts)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.datetime2fromparts(2020, 1, 1, 0, 0, 0, 0, bytePrecision) }), nameof(SqlServerFunctions.datetime2fromparts)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.datetimeoffsetfromparts(2020, 1, 1, 0, 0, 0, 0, 0, 0, 7) }), nameof(SqlServerFunctions.datetimeoffsetfromparts)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var precision = 3;
        var nonConstant = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.SqlServer.datetime2fromparts(2020, 1, 1, 0, 0, 0, 0, precision)
        });
        var nonConstantRoot = Prepare(nonConstant).Roots.Projection![0].Expression!;
        var nonConstantBuild = CreateBuild(nonConstant) with { Dialect = SqlServerDialect.Instance };
        nonConstantBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var nonConstantVisitor = nonConstantBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var nonConstantAct = () => IrSqlCompiler.TryEmit(nonConstantVisitor, nonConstantRoot, predicate: false);
        nonConstantAct.Should().Throw<NotSupportedException>()
            .WithMessage("The datetime2fromparts precision must be a constant integer between 0 and 7.");

        var outOfRange = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.SqlServer.datetime2fromparts(2020, 1, 1, 0, 0, 0, 0, 8)
        });
        var outOfRangeRoot = Prepare(outOfRange).Roots.Projection![0].Expression!;
        var outOfRangeBuild = CreateBuild(outOfRange) with { Dialect = SqlServerDialect.Instance };
        outOfRangeBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var outOfRangeVisitor = outOfRangeBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var outOfRangeAct = () => IrSqlCompiler.TryEmit(outOfRangeVisitor, outOfRangeRoot, predicate: false);
        outOfRangeAct.Should().Throw<NotSupportedException>()
            .WithMessage("The datetime2fromparts precision must be between 0 and 7.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerJsonScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var runtimeValues = new object?[] { "a", 1 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_array("a", row.Id, "b") }), nameof(SqlServerFunctions.json_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_array() }), nameof(SqlServerFunctions.json_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_object("k", row.Id, "k2", "v2") }), nameof(SqlServerFunctions.json_object)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_arrayagg(row.Name) }), nameof(SqlServerFunctions.json_arrayagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_objectagg(row.Name, row.Id) }), nameof(SqlServerFunctions.json_objectagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_contains(row.Name, "a", "$.x") }), nameof(SqlServerFunctions.json_contains)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_path_exists(row.Name, "$.x") }), nameof(SqlServerFunctions.json_path_exists)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var runtimeArrayCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.json_array(runtimeValues) });
        var runtimeArrayRoot = Prepare(runtimeArrayCommand).Roots.Projection![0].Expression!;
        var runtimeArrayBuild = CreateBuild(runtimeArrayCommand) with { Dialect = SqlServerDialect.Instance };
        runtimeArrayBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var runtimeArrayVisitor = runtimeArrayBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var runtimeArrayAct = () => IrSqlCompiler.TryEmit(runtimeArrayVisitor, runtimeArrayRoot, predicate: false);
        runtimeArrayAct.Should().Throw<NotSupportedException>()
            .WithMessage("The json_array function does not support a runtime array argument; pass the values directly.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The json_array function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerVariadicAndCompressScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var data = new byte[] { 1, 2, 3 };
        var runtimeValues = new object?[] { "a", 1 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum(row.Id, row.Name) }), nameof(SqlServerFunctions.checksum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum(row.Id) }), nameof(SqlServerFunctions.checksum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.binary_checksum(row.Name, row.Id) }), nameof(SqlServerFunctions.binary_checksum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.formatmessage("m %s", "a") }), nameof(SqlServerFunctions.formatmessage)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.formatmessage("%d", row.Id) }), nameof(SqlServerFunctions.formatmessage)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.rand() }), nameof(SqlServerFunctions.rand)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.rand(0) }), nameof(SqlServerFunctions.rand)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.rand(-7) }), nameof(SqlServerFunctions.rand)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.compress(row.Name) }), nameof(SqlServerFunctions.compress)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.compress(data) }), nameof(SqlServerFunctions.compress)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.decompress(data) }), nameof(SqlServerFunctions.decompress)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var emptyChecksum = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum() });
        var emptyChecksumRoot = Prepare(emptyChecksum).Roots.Projection![0].Expression!;
        var emptyChecksumBuild = CreateBuild(emptyChecksum) with { Dialect = SqlServerDialect.Instance };
        emptyChecksumBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var emptyChecksumVisitor = emptyChecksumBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var emptyChecksumAct = () => IrSqlCompiler.TryEmit(emptyChecksumVisitor, emptyChecksumRoot, predicate: false);
        emptyChecksumAct.Should().Throw<NotSupportedException>()
            .WithMessage("The checksum function requires at least one argument.");

        var runtimeChecksum = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum(runtimeValues) });
        var runtimeChecksumRoot = Prepare(runtimeChecksum).Roots.Projection![0].Expression!;
        var runtimeChecksumBuild = CreateBuild(runtimeChecksum) with { Dialect = SqlServerDialect.Instance };
        runtimeChecksumBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var runtimeChecksumVisitor = runtimeChecksumBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var runtimeChecksumAct = () => IrSqlCompiler.TryEmit(runtimeChecksumVisitor, runtimeChecksumRoot, predicate: false);
        runtimeChecksumAct.Should().Throw<NotSupportedException>()
            .WithMessage("The checksum function does not support a runtime array argument; pass the values directly.");

        var runtimeFormat = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.formatmessage("m", runtimeValues) });
        var runtimeFormatRoot = Prepare(runtimeFormat).Roots.Projection![0].Expression!;
        var runtimeFormatBuild = CreateBuild(runtimeFormat) with { Dialect = SqlServerDialect.Instance };
        runtimeFormatBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var runtimeFormatVisitor = runtimeFormatBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var runtimeFormatAct = () => IrSqlCompiler.TryEmit(runtimeFormatVisitor, runtimeFormatRoot, predicate: false);
        runtimeFormatAct.Should().Throw<NotSupportedException>()
            .WithMessage("The formatmessage function does not support a runtime array argument; pass the values directly.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The checksum function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerSequenceAndHashScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var data = new byte[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.next_value_for("order_seq") }), nameof(SqlServerFunctions.next_value_for)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.next_value_for("dbo.order_seq") }), nameof(SqlServerFunctions.next_value_for)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.nextval("x]; drop table t; --") }), nameof(SqlServerFunctions.nextval)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.hashbytes("SHA2_256", data) }), nameof(SqlServerFunctions.hashbytes)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var capturedName = "order_seq";
        var capturedNameCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.next_value_for(capturedName) });
        var capturedNameRoot = Prepare(capturedNameCommand).Roots.Projection![0].Expression!;
        var capturedNameBuild = CreateBuild(capturedNameCommand) with { Dialect = SqlServerDialect.Instance };
        capturedNameBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var capturedNameVisitor = capturedNameBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var capturedNameAct = () => IrSqlCompiler.TryEmit(capturedNameVisitor, capturedNameRoot, predicate: false);
        capturedNameAct.Should().Throw<NotSupportedException>()
            .WithMessage("The next_value_for function requires a constant string sequence name.");

        var tooManyParts = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.next_value_for("s.a.b") });
        var tooManyPartsRoot = Prepare(tooManyParts).Roots.Projection![0].Expression!;
        var tooManyPartsBuild = CreateBuild(tooManyParts) with { Dialect = SqlServerDialect.Instance };
        tooManyPartsBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var tooManyPartsVisitor = tooManyPartsBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var tooManyPartsAct = () => IrSqlCompiler.TryEmit(tooManyPartsVisitor, tooManyPartsRoot, predicate: false);
        tooManyPartsAct.Should().Throw<NotSupportedException>()
            .WithMessage("The next_value_for sequence name must have at most two components (schema.name).");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The next_value_for function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerTryConversionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_cast<int>(row.Name) }), nameof(SqlServerFunctions.try_cast)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_cast<Guid>(row.Name) }), nameof(SqlServerFunctions.try_cast)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_cast(row.Name) }), nameof(SqlServerFunctions.try_cast)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_convert<int>(row.Name) }), nameof(SqlServerFunctions.try_convert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_convert<int>(row.Name, 126) }), nameof(SqlServerFunctions.try_convert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_convert<int>(row.Name, (int?)null) }), nameof(SqlServerFunctions.try_convert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_convert(row.Name, 1) }), nameof(SqlServerFunctions.try_convert)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var unmapped = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.try_cast<DateOnly>(row.Name) });
        var unmappedRoot = Prepare(unmapped).Roots.Projection![0].Expression!;
        var unmappedBuild = CreateBuild(unmapped) with { Dialect = SqlServerDialect.Instance };
        unmappedBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var unmappedVisitor = unmappedBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var unmappedAct = () => IrSqlCompiler.TryEmit(unmappedVisitor, unmappedRoot, predicate: false);
        unmappedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The TRY_CAST function cannot map CLR target 'DateOnly' to a supported SQL Server conversion type.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The try_cast function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServer2025ScalarsWithoutSourceFallback()
    {
        using var sqlServer17 = new SqlServer17Context(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=test;TrustServerCertificate=True");
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_count(row.Name, "[0-9]") }), nameof(SqlServerFunctions.regexp_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_substr(row.Name, "[0-9]+") }), nameof(SqlServerFunctions.regexp_substr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_substr(row.Name, "[0-9]+", 2, 1, "i") }), nameof(SqlServerFunctions.regexp_substr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_substr(row.Name, "[0-9]+", 1, 1, (string?)null) }), nameof(SqlServerFunctions.regexp_substr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_instr(row.Name, "[0-9]+") }), nameof(SqlServerFunctions.regexp_instr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_instr(row.Name, "[0-9]+", 3, 2, 1, "c") }), nameof(SqlServerFunctions.regexp_instr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.regexp_instr(row.Name, "[0-9]+", 1, 1, 0, (string?)null) }), nameof(SqlServerFunctions.regexp_instr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.edit_distance(row.Name, "kitten") }), nameof(SqlServerFunctions.edit_distance)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.edit_distance(row.Name, "kitten", 2) }), nameof(SqlServerFunctions.edit_distance)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.edit_distance(row.Name, "kitten", null) }), nameof(SqlServerFunctions.edit_distance)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.edit_distance_similarity(row.Name, "kitten") }), nameof(SqlServerFunctions.edit_distance_similarity)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.jaro_winkler_distance(row.Name, "martha") }), nameof(SqlServerFunctions.jaro_winkler_distance)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.jaro_winkler_similarity(row.Name, "martha") }), nameof(SqlServerFunctions.jaro_winkler_similarity)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = sqlServer17.Dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = sqlServer17.Dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var wide = 5L;
        var wideCommand = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.SqlServer.edit_distance(row.Name, "kitten", (int?)wide)
        });
        var wideRoot = Prepare(wideCommand).Roots.Projection![0].Expression!;
        var wideBuild = CreateBuild(wideCommand) with { Dialect = sqlServer17.Dialect };
        wideBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var wideVisitor = wideBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var wideAct = () => IrSqlCompiler.TryEmit(wideVisitor, wideRoot, predicate: false);
        wideAct.Should().Throw<NotSupportedException>()
            .WithMessage("The edit_distance maximum_distance argument must fit a 32-bit integer; the 'Int64' operand would be truncated.");

        var versionGuardCommand = commands[0].Command;
        var versionGuardRoot = Prepare(versionGuardCommand).Roots.Projection![0].Expression!;
        var versionGuardBuild = CreateBuild(versionGuardCommand) with { Dialect = SqlServerDialect.Instance };
        versionGuardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var versionGuard = versionGuardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var versionGuardAct = () => IrSqlCompiler.TryEmit(versionGuard, versionGuardRoot, predicate: false);
        versionGuardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The REGEXP_COUNT function requires SQL Server major version 17 or later; declared major version: unspecified.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerBitScalarsWithoutSourceFallback()
    {
        using var sqlServer17 = new SqlServer17Context(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=test;TrustServerCertificate=True");
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.left_shift(row.Amount, 1) }), nameof(SqlServerFunctions.left_shift)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.right_shift(row.Amount, 1) }), nameof(SqlServerFunctions.right_shift)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.bit_count(row.Amount) }), nameof(SqlServerFunctions.bit_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.get_bit(row.Amount, 2) }), nameof(SqlServerFunctions.get_bit)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.set_bit(row.Amount, 2) }), nameof(SqlServerFunctions.set_bit)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.set_bit(row.Amount, 2, true) }), nameof(SqlServerFunctions.set_bit)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = sqlServer17.Dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = sqlServer17.Dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqlServerDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The LEFT_SHIFT function requires SQL Server major version 16 or later; declared major version: unspecified.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerSquareConversionWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.square((double)row.Amount!) }), nameof(SqlServerFunctions.square)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.SqlServer.square(row.Score) }), nameof(SqlServerFunctions.square)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqlServerDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The square function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteMathAndDateScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var offset = 2.5;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.acos(row.Score) }), nameof(SqliteFunctions.acos)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.acosh(0.5) }), nameof(SqliteFunctions.acosh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.asin(row.Score) }), nameof(SqliteFunctions.asin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.asinh(0.5) }), nameof(SqliteFunctions.asinh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.atan(row.Score) }), nameof(SqliteFunctions.atan)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.atan2(row.Score, offset) }), nameof(SqliteFunctions.atan2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.atanh(0.5) }), nameof(SqliteFunctions.atanh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.cosh(row.Score) }), nameof(SqliteFunctions.cosh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.log10(row.Score) }), nameof(SqliteFunctions.log10)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.log2(0.5) }), nameof(SqliteFunctions.log2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.mod(row.Score, 2.0) }), nameof(SqliteFunctions.mod)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.sinh(row.Score) }), nameof(SqliteFunctions.sinh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.tanh(0.5) }), nameof(SqliteFunctions.tanh)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.timediff(row.Created, row.Created) }), nameof(SqliteFunctions.timediff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.unixepoch(row.Created) }), nameof(SqliteFunctions.unixepoch)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.julianday(row.Created) }), nameof(SqliteFunctions.julianday)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The SQLite function 'acos' is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteCoreScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.printf("%d", 1) }), nameof(SqliteFunctions.printf)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.format("%s", row.Name) }), nameof(SqliteFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.hex(row.Name) }), nameof(SqliteFunctions.hex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.unhex("41") }), nameof(SqliteFunctions.unhex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.unhex("41", "zz") }), nameof(SqliteFunctions.unhex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.random() }), nameof(SqliteFunctions.random)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.randomblob(4) }), nameof(SqliteFunctions.randomblob)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.quote(row.Name) }), nameof(SqliteFunctions.quote)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.@typeof(row.Name) }), nameof(SqliteFunctions.@typeof)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.glob("a*", row.Name) }), nameof(SqliteFunctions.glob)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.unicode(row.Name) }), nameof(SqliteFunctions.unicode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.@char(65, 66) }), nameof(SqliteFunctions.@char)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.@char(row.Id, 66) }), nameof(SqliteFunctions.@char)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.octet_length(row.Name) }), nameof(SqliteFunctions.octet_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.ifnull(row.Amount, 0) }), nameof(SqliteFunctions.ifnull)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.@if(row.Amount > 0, "yes", "no") }), nameof(SqliteFunctions.@if)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var refusalCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.soundex(row.Name) });
        var refusalRoot = Prepare(refusalCommand).Roots.Projection![0].Expression!;
        var refusalBuild = CreateBuild(refusalCommand) with { Dialect = SqliteDialect.Instance };
        refusalBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var refusalVisitor = refusalBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var refusalAct = () => IrSqlCompiler.TryEmit(refusalVisitor, refusalRoot, predicate: false);
        refusalAct.Should().Throw<NotSupportedException>()
            .WithMessage("The SQLite function 'soundex' is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteJsonScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var path = "$.a";
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json(row.Name) }), nameof(SqliteFunctions.json)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.jsonb(row.Name) }), nameof(SqliteFunctions.jsonb)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_extract<int>(row.Name, path) }), nameof(SqliteFunctions.json_extract)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_get(row.Name, "$.a") }), nameof(SqliteFunctions.json_get)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_get_text(row.Name, "$.a") }), nameof(SqliteFunctions.json_get_text)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_array(row.Id, row.Name) }), nameof(SqliteFunctions.json_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_object("a", row.Id) }), nameof(SqliteFunctions.json_object)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_insert(row.Name, "$.a", 1) }), nameof(SqliteFunctions.json_insert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_replace(row.Name, "$.a", 1) }), nameof(SqliteFunctions.json_replace)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_set(row.Name, "$.a", 1) }), nameof(SqliteFunctions.json_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_array_insert(row.Name, "$.a[0]", 1) }), nameof(SqliteFunctions.json_array_insert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_patch(row.Name, "{}") }), nameof(SqliteFunctions.json_patch)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_pretty(row.Name) }), nameof(SqliteFunctions.json_pretty)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_quote(row.Name) }), nameof(SqliteFunctions.json_quote)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_remove(row.Name, "$.a") }), nameof(SqliteFunctions.json_remove)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_type(row.Name) }), nameof(SqliteFunctions.json_type)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_type(row.Name, "$.a") }), nameof(SqliteFunctions.json_type)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_valid(row.Name) }), nameof(SqliteFunctions.json_valid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_valid(row.Name, 8) }), nameof(SqliteFunctions.json_valid)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The SQLite function 'json' is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteAggregatesAndRefusalsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_group_array(row.Name) }), nameof(SqliteFunctions.json_group_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.json_group_object(row.Id, row.Name) }), nameof(SqliteFunctions.json_group_object)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.total(row.Id) }), nameof(SqliteFunctions.total)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var medianCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.median(row.Id) });
        var medianRoot = Prepare(medianCommand).Roots.Projection![0].Expression!;
        var medianBuild = CreateBuild(medianCommand) with { Dialect = PostgresDialect.Instance };
        medianBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var medianVisitor = medianBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var medianAct = () => IrSqlCompiler.TryEmit(medianVisitor, medianRoot, predicate: false);
        medianAct.Should().Throw<NotSupportedException>()
            .WithMessage("The median function is not supported by SQLite.");

        var percentileCommand = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.percentile(0.5, row.Id) });
        var percentileRoot = Prepare(percentileCommand).Roots.Projection![0].Expression!;
        var percentileBuild = CreateBuild(percentileCommand) with { Dialect = SqliteDialect.Instance };
        percentileBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var percentileVisitor = percentileBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var percentileAct = () => IrSqlCompiler.TryEmit(percentileVisitor, percentileRoot, predicate: false);
        percentileAct.Should().Throw<NotSupportedException>()
            .WithMessage("The percentile function is not supported by SQLite.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqliteFtsScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Match("docs_fts", "hello") }), nameof(SqliteFunctions.Match)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Match(row.Name, "hello") }), nameof(SqliteFunctions.Match)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS5bm25("docs_fts") }), nameof(SqliteFunctions.FTS5bm25)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS5bm25("docs_fts", 1, 2.5) }), nameof(SqliteFunctions.FTS5bm25)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Highlight("docs_fts", 0, "[", "]") }), nameof(SqliteFunctions.Highlight)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Snippet("docs_fts", 0, "[", "]", "...", 8) }), nameof(SqliteFunctions.Snippet)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Rank("docs_fts") }), nameof(SqliteFunctions.Rank)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Rank(SqlFunctions.Sqlite.FTS3MatchInfo("docs_fts")) }), nameof(SqliteFunctions.Rank)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.RowId("docs_fts") }), nameof(SqliteFunctions.RowId)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS3Offsets("docs_fts") }), nameof(SqliteFunctions.FTS3Offsets)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS3MatchInfo("docs_fts") }), nameof(SqliteFunctions.FTS3MatchInfo)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS3MatchInfo("docs_fts", "pcx") }), nameof(SqliteFunctions.FTS3MatchInfo)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS3Snippet("docs_fts") }), nameof(SqliteFunctions.FTS3Snippet)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.FTS3Snippet("docs_fts", "[", "]", "...", 0, 8) }), nameof(SqliteFunctions.FTS3Snippet)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var query = "hello";
        var predicateCommand = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.Sqlite.Match("docs_fts", query))
            .Select(row => row.Id);
        var predicateAnalysis = Prepare(predicateCommand);
        var predicateRoot = predicateAnalysis.Roots.Where!;
        var predicateBuild = CreateBuild(predicateCommand) with { Dialect = SqliteDialect.Instance };
        predicateBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var predicateEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, predicateCommand)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                predicateEmitted++;
        }))
        {
            var predicateDirect = RenderWith(predicateBuild, predicateRoot, predicate: true, ir: true);
            var legacyBuild = CreateBuild(predicateCommand) with { Dialect = SqliteDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var predicateLegacy = RenderWith(legacyBuild, predicateRoot, predicate: true, ir: false);
            predicateEmitted.Should().Be(1);
            predicateDirect.Sql.Should().Be(predicateLegacy.Sql);
            SerializeParameters(predicateDirect.Parameters).Should().Be(SerializeParameters(predicateLegacy.Parameters));
        }

        var invalidMatch = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Match("", "q") });
        var invalidMatchRoot = Prepare(invalidMatch).Roots.Projection![0].Expression!;
        var invalidMatchBuild = CreateBuild(invalidMatch) with { Dialect = SqliteDialect.Instance };
        invalidMatchBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var invalidMatchVisitor = invalidMatchBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var invalidMatchAct = () => IrSqlCompiler.TryEmit(invalidMatchVisitor, invalidMatchRoot, predicate: false);
        invalidMatchAct.Should().Throw<NotSupportedException>()
            .WithMessage("The first argument of the SQLite function 'Match' must be a mapped column or a constant non-empty table/alias token; a computed value is not accepted.");

        var invalidAux = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sqlite.Highlight(row.Name!, 0, "[", "]") });
        var invalidAuxRoot = Prepare(invalidAux).Roots.Projection![0].Expression!;
        var invalidAuxBuild = CreateBuild(invalidAux) with { Dialect = SqliteDialect.Instance };
        invalidAuxBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var invalidAuxVisitor = invalidAuxBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var invalidAuxAct = () => IrSqlCompiler.TryEmit(invalidAuxVisitor, invalidAuxRoot, predicate: false);
        invalidAuxAct.Should().Throw<NotSupportedException>()
            .WithMessage("The first argument of the SQLite function 'Highlight' must be a constant non-empty table/alias token; a computed value is not accepted.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlNativeFixedScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var format = "%Y-%m-%d";
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.find_in_set(row.Name, "a,b,c") }), nameof(MySqlFunctions.find_in_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.substring_index(row.Name, ".", 2) }), nameof(MySqlFunctions.substring_index)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.format(1234.5m, 2) }), nameof(MySqlFunctions.format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.str_to_date("2023-01-02", "%Y-%m-%d") }), nameof(MySqlFunctions.str_to_date)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.date_format(row.Created, format) }), nameof(MySqlFunctions.date_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.from_unixtime(1672656000L) }), nameof(MySqlFunctions.from_unixtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.unix_timestamp(row.Created) }), nameof(MySqlFunctions.unix_timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.md5(row.Name) }), nameof(MySqlFunctions.md5)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sha1(row.Name) }), nameof(MySqlFunctions.sha1)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sha2(row.Name, 256) }), nameof(MySqlFunctions.sha2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.inet_aton("127.0.0.1") }), nameof(MySqlFunctions.inet_aton)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.inet_ntoa(2130706433L) }), nameof(MySqlFunctions.inet_ntoa)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The find_in_set function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlT349FixedScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bin(5UL) }), nameof(MySqlFunctions.bin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.hex(row.Name) }), nameof(MySqlFunctions.hex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.hex(255UL) }), nameof(MySqlFunctions.hex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.oct(8UL) }), nameof(MySqlFunctions.oct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.ord(row.Name) }), nameof(MySqlFunctions.ord)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.ord((string?)null) }), nameof(MySqlFunctions.ord)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.quote(row.Name) }), nameof(MySqlFunctions.quote)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.soundex("Robert") }), nameof(MySqlFunctions.soundex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.strcmp(row.Name, "a") }), nameof(MySqlFunctions.strcmp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.strcmp((string?)null, "a") }), nameof(MySqlFunctions.strcmp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_base64(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.to_base64)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.from_base64("YWJj") }), nameof(MySqlFunctions.from_base64)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.unhex("616263") }), nameof(MySqlFunctions.unhex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.unhex((string?)null) }), nameof(MySqlFunctions.unhex)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.conv("10", 10, 2) }), nameof(MySqlFunctions.conv)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.crc32(row.Name) }), nameof(MySqlFunctions.crc32)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.crc32(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.crc32)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.log2(8.5) }), nameof(MySqlFunctions.log2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.log2(row.Id) }), nameof(MySqlFunctions.log2)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.rand() }), nameof(MySqlFunctions.rand)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.rand(42L) }), nameof(MySqlFunctions.rand)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.truncate(12.345m, 2) }), nameof(MySqlFunctions.truncate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.truncate(12.345d, 1) }), nameof(MySqlFunctions.truncate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_count(255UL) }), nameof(MySqlFunctions.bit_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_count(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.bit_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_and(10UL) }), nameof(MySqlFunctions.bit_and)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_or(10UL) }), nameof(MySqlFunctions.bit_or)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_xor(10UL) }), nameof(MySqlFunctions.bit_xor)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bit_and(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.bit_and)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The bin function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlDateFixedScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.adddate(row.Created, 1) }), nameof(MySqlFunctions.adddate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.adddate((DateTime?)null, 1) }), nameof(MySqlFunctions.adddate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.subdate(row.Created, 1) }), nameof(MySqlFunctions.subdate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.addtime(row.Created, SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.addtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.addtime(SqlFunctions.Parameter<TimeSpan>(0), SqlFunctions.Parameter<TimeSpan>(1)) }), nameof(MySqlFunctions.addtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.addtime((DateTime?)null, (TimeSpan?)null) }), nameof(MySqlFunctions.addtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.subtime(row.Created, SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.subtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.subtime(SqlFunctions.Parameter<TimeSpan>(0), SqlFunctions.Parameter<TimeSpan>(1)) }), nameof(MySqlFunctions.subtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.subtime((TimeSpan?)null, (TimeSpan?)null) }), nameof(MySqlFunctions.subtime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.convert_tz(row.Created, "UTC", "Europe/Berlin") }), nameof(MySqlFunctions.convert_tz)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.convert_tz(row.Created, null, null) }), nameof(MySqlFunctions.convert_tz)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.dayname(row.Created) }), nameof(MySqlFunctions.dayname)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.dayname((DateTime?)null) }), nameof(MySqlFunctions.dayname)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.from_days(730669L) }), nameof(MySqlFunctions.from_days)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.from_days((long?)null) }), nameof(MySqlFunctions.from_days)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.makedate(2020, 42) }), nameof(MySqlFunctions.makedate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.makedate(null, 42) }), nameof(MySqlFunctions.makedate)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.maketime(12, 34, 56.789m) }), nameof(MySqlFunctions.maketime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.maketime(12, null, 56.789m) }), nameof(MySqlFunctions.maketime)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.microsecond(row.Created) }), nameof(MySqlFunctions.microsecond)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.microsecond(SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.microsecond)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.microsecond((TimeSpan?)null) }), nameof(MySqlFunctions.microsecond)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.monthname(row.Created) }), nameof(MySqlFunctions.monthname)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.monthname((DateTime?)null) }), nameof(MySqlFunctions.monthname)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.period_add(202001L, 2L) }), nameof(MySqlFunctions.period_add)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.period_add(null, 2L) }), nameof(MySqlFunctions.period_add)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.period_diff(202001L, 201901L) }), nameof(MySqlFunctions.period_diff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.period_diff(202001L, null) }), nameof(MySqlFunctions.period_diff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sec_to_time(45296.789m) }), nameof(MySqlFunctions.sec_to_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sec_to_time(null) }), nameof(MySqlFunctions.sec_to_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time(row.Created) }), nameof(MySqlFunctions.time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time(SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time((TimeSpan?)null) }), nameof(MySqlFunctions.time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time_format(SqlFunctions.Parameter<TimeSpan>(0), "%H:%i") }), nameof(MySqlFunctions.time_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time_format(null, "%H:%i") }), nameof(MySqlFunctions.time_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time_to_sec(SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.time_to_sec)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.time_to_sec(null) }), nameof(MySqlFunctions.time_to_sec)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timediff(row.Created, SqlFunctions.Parameter<DateTime>(0)) }), nameof(MySqlFunctions.timediff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timediff(SqlFunctions.Parameter<TimeSpan>(0), SqlFunctions.Parameter<TimeSpan>(1)) }), nameof(MySqlFunctions.timediff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timediff((DateTime?)null, (DateTime?)null) }), nameof(MySqlFunctions.timediff)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timestamp(row.Created) }), nameof(MySqlFunctions.timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timestamp(row.Created, SqlFunctions.Parameter<TimeSpan>(0)) }), nameof(MySqlFunctions.timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.timestamp((DateTime?)null) }), nameof(MySqlFunctions.timestamp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_days(row.Created) }), nameof(MySqlFunctions.to_days)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_days(null) }), nameof(MySqlFunctions.to_days)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_seconds(row.Created) }), nameof(MySqlFunctions.to_seconds)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_seconds(null) }), nameof(MySqlFunctions.to_seconds)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.yearweek(row.Created) }), nameof(MySqlFunctions.yearweek)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.yearweek(row.Created, 1) }), nameof(MySqlFunctions.yearweek)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.yearweek((DateTime?)null, 1) }), nameof(MySqlFunctions.yearweek)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The adddate function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlVariadicAndGuardedScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var length = 3;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.field(row.Name, "a", "b") }), nameof(MySqlFunctions.field)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.elt(2, "a", "b") }), nameof(MySqlFunctions.elt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.make_set(5UL, "a", "b") }), nameof(MySqlFunctions.make_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.export_set(5UL, "Y", "N") }), nameof(MySqlFunctions.export_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.export_set(5UL, "Y", "N", "!") }), nameof(MySqlFunctions.export_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.export_set(5UL, "Y", "N", ",", 8) }), nameof(MySqlFunctions.export_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name) }), nameof(MySqlFunctions.weight_string)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name, MySqlWeightStringCast.Char, 3) }), nameof(MySqlFunctions.weight_string)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name, MySqlWeightStringCast.Binary, 4) }), nameof(MySqlFunctions.weight_string)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using (var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
        {
            var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
            guardAct.Should().Throw<NotSupportedException>()
                .WithMessage("The field function is not supported by this provider.");
        }

        void AssertDirectRefusal(QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.field(row.Name) }),
            "The field function requires at least one value argument.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.elt<string>(1) }),
            "The elt function requires at least one value argument.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.make_set(5UL) }),
            "The make_set function requires at least one value argument.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.export_set(5UL, "Y", "N", ",", 65) }),
            "The export_set function requires a bit count between 0 and 64 (got 65).");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name, MySqlWeightStringCast.Char, 0) }),
            "The weight_string function requires a length of at least 1.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name, (MySqlWeightStringCast)99, 3) }),
            "The weight_string function requires a constant cast (MySqlWeightStringCast.Char or MySqlWeightStringCast.Binary).");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.weight_string(row.Name, MySqlWeightStringCast.Char, length) }),
            "The weight_string function requires a constant length.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlGrammarScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedKind = MySqlFormatKind.Date;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.Date, "EUR") }), nameof(MySqlFunctions.get_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.DateTime, "JIS") }), nameof(MySqlFunctions.get_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.Time, "USA") }), nameof(MySqlFunctions.get_format)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.name_const("n", row.Id) }), nameof(MySqlFunctions.name_const)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.name_const("label", 1L) }), nameof(MySqlFunctions.name_const)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default(row.Id) }), nameof(MySqlFunctions.column_default)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default(row.Name!) }), nameof(MySqlFunctions.column_default)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using (var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
        {
            var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
            guardAct.Should().Throw<NotSupportedException>()
                .WithMessage("The get_format function is not supported by this provider.");
        }

        void AssertDirectRefusal(QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        const string getFormatError = "MySQL GET_FORMAT() requires a compile-time IANA format kind and format literal.";
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format((MySqlFormatKind)99, "EUR") }), getFormatError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.Date, "XYZ") }), getFormatError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(capturedKind, "EUR") }), getFormatError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.Date, row.Name) }), getFormatError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.get_format(MySqlFormatKind.Date, null) }), getFormatError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.name_const(SqlFunctions.Parameter<string>(0), 1L) }),
            "MySQL NAME_CONST() requires argument 0 to be a compile-time string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.name_const(null, row.Id) }),
            "MySQL NAME_CONST() requires a non-null name literal.");
        const string columnDefaultError = "MySQL DEFAULT() requires a column reference; constants, parameters, casts, and computed expressions are not supported.";
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default(SqlFunctions.Parameter<long>(0)) }), columnDefaultError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default(row.Id + 1) }), columnDefaultError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default((long)row.Id) }), columnDefaultError);
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_default("literal") }), columnDefaultError);
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlJsonFixedScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedJson = "{\"a\":1}";
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrayagg(row.Name) }), nameof(MySqlFunctions.json_arrayagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_objectagg("a", row.Id) }), nameof(MySqlFunctions.json_objectagg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains(row.Name, "{\"a\":1}") }), nameof(MySqlFunctions.json_contains)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains(row.Name, "{\"a\":1}", "$.a") }), nameof(MySqlFunctions.json_contains)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_depth("{\"a\":[1]}") }), nameof(MySqlFunctions.json_depth)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_insert("{}", "$.a", "1") }), nameof(MySqlFunctions.json_insert)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_keys("{\"a\":1}") }), nameof(MySqlFunctions.json_keys)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_length("[1,2]") }), nameof(MySqlFunctions.json_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_merge_patch("{}", "{\"a\":1}") }), nameof(MySqlFunctions.json_merge_patch)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_merge_preserve("{}", "{\"a\":1}") }), nameof(MySqlFunctions.json_merge_preserve)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_overlaps(row.Name, "{\"a\":1}") }), nameof(MySqlFunctions.json_overlaps)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_pretty(capturedJson) }), nameof(MySqlFunctions.json_pretty)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_quote("a") }), nameof(MySqlFunctions.json_quote)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_remove("{}", "$.a") }), nameof(MySqlFunctions.json_remove)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_replace("{}", "$.a", "1") }), nameof(MySqlFunctions.json_replace)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_schema_valid(row.Name, "{\"a\":1}") }), nameof(MySqlFunctions.json_schema_valid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_schema_validation_report(row.Name, "{\"a\":1}") }), nameof(MySqlFunctions.json_schema_validation_report)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_set("{}", "$.a", "1") }), nameof(MySqlFunctions.json_set)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_storage_free("{\"a\":1}") }), nameof(MySqlFunctions.json_storage_free)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_storage_free(null) }), nameof(MySqlFunctions.json_storage_free)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_storage_free(row.Name) }), nameof(MySqlFunctions.json_storage_free)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_storage_size(row.Name) }), nameof(MySqlFunctions.json_storage_size)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_type("{\"a\":1}") }), nameof(MySqlFunctions.json_type)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array_append("[]", "$", "1") }), nameof(MySqlFunctions.json_array_append)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array_insert("[]", "$[0]", "1") }), nameof(MySqlFunctions.json_array_insert)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The json_arrayagg function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlJsonGrammarScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedOneOrAll = "one";
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array(1, "a") }), nameof(MySqlFunctions.json_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array(1, null) }), nameof(MySqlFunctions.json_array)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_object("a", 1, "b", null) }), nameof(MySqlFunctions.json_object)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_merge(row.Name, "{\"a\":1}", "{\"b\":2}") }), nameof(MySqlFunctions.json_merge)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_merge("{\"a\":1}", "{\"b\":2}") }), nameof(MySqlFunctions.json_merge)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains_path(row.Name, "all", "$.a", "$.b") }), nameof(MySqlFunctions.json_contains_path)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "one", "joe") }), nameof(MySqlFunctions.json_search)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "all", "joe", "$") }), nameof(MySqlFunctions.json_search)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "all", "joe", null, "$.a") }), nameof(MySqlFunctions.json_search)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.member_of(1, "[\"a\"]") }), nameof(MySqlFunctions.member_of)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.member_of(row.Name, "[\"a\"]") }), nameof(MySqlFunctions.member_of)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow(row.Name, "$.a") }), nameof(MySqlFunctions.json_arrow)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow_text(row.Name, "$.a") }), nameof(MySqlFunctions.json_arrow_text)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using (var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
        {
            var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
            guardAct.Should().Throw<NotSupportedException>()
                .WithMessage("The json_array function is not supported by this provider.");
        }

        void AssertDirectRefusal(QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_object("a", 1, "b") }),
            "MySQL JSON_OBJECT() requires an even number of key/value arguments.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains_path(row.Name, capturedOneOrAll, "$.a") }),
            "MySQL JSON_CONTAINS_PATH() requires one_or_all to be the compile-time literal 'one' or 'all'.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains_path(row.Name, "any", "$.a") }),
            "MySQL JSON_CONTAINS_PATH() requires one_or_all to be the compile-time literal 'one' or 'all'.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains_path(row.Name, "one") }),
            "The json_contains_path function requires at least one path argument.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_contains_path(row.Name, "one", SqlFunctions.Parameter<string>(0)) }),
            "MySQL JSON_CONTAINS_PATH() requires every path argument to be a compile-time string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "any", "joe") }),
            "MySQL JSON_SEARCH() requires one_or_all to be the compile-time literal 'one' or 'all'.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "one", "joe", "\\\\") }),
            "MySQL JSON_SEARCH() requires escape_char to be a compile-time single-character literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_search(row.Name, "one", "joe", null, SqlFunctions.Parameter<string>(0)) }),
            "MySQL JSON_SEARCH() requires every path argument to be a compile-time string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.member_of(1, SqlFunctions.Parameter<string>(0)) }),
            "MySQL MEMBER OF requires argument 1 to be a compile-time JSON-array string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.member_of(1, null!) }),
            "MySQL MEMBER OF requires argument 1 to be a compile-time JSON-array string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow("literal", "$.a") }),
            "MySQL operator '->' requires argument 0 to be a column reference.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow(row.Name, SqlFunctions.Parameter<string>(0)) }),
            "MySQL operator '->' requires argument 1 to be a compile-time string literal.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow_text("literal", "$.a") }),
            "MySQL operator '->>' requires argument 0 to be a column reference.");
        AssertDirectRefusal(ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_arrow_text(row.Name, SqlFunctions.Parameter<string>(0)) }),
            "MySQL operator '->>' requires argument 1 to be a compile-time string literal.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlCryptoInfoScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_encrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1)) }), nameof(MySqlFunctions.aes_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_encrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1), SqlFunctions.Parameter<byte[]>(2), "hkdf") }), nameof(MySqlFunctions.aes_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_encrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1), SqlFunctions.Parameter<byte[]>(2), "hkdf", SqlFunctions.Parameter<byte[]>(3), "info") }), nameof(MySqlFunctions.aes_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_encrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1), SqlFunctions.Parameter<byte[]>(2), "hkdf", SqlFunctions.Parameter<byte[]>(3), 1000) }), nameof(MySqlFunctions.aes_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_decrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1)) }), nameof(MySqlFunctions.aes_decrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_decrypt(SqlFunctions.Parameter<byte[]>(0), SqlFunctions.Parameter<byte[]>(1), SqlFunctions.Parameter<byte[]>(2), "hkdf", SqlFunctions.Parameter<byte[]>(3), 1000) }), nameof(MySqlFunctions.aes_decrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.aes_decrypt(null, null) }), nameof(MySqlFunctions.aes_decrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.compress(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.compress)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.compress(null) }), nameof(MySqlFunctions.compress)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uncompress(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.uncompress)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uncompressed_length(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.uncompressed_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uncompressed_length(null) }), nameof(MySqlFunctions.uncompressed_length)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.random_bytes(16) }), nameof(MySqlFunctions.random_bytes)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.random_bytes(null) }), nameof(MySqlFunctions.random_bytes)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.validate_password_strength("abc") }), nameof(MySqlFunctions.validate_password_strength)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.statement_digest(row.Name) }), nameof(MySqlFunctions.statement_digest)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.statement_digest_text(row.Name) }), nameof(MySqlFunctions.statement_digest_text)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.found_rows() }), nameof(MySqlFunctions.found_rows)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.last_insert_id() }), nameof(MySqlFunctions.last_insert_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.last_insert_id(42UL) }), nameof(MySqlFunctions.last_insert_id)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.row_count() }), nameof(MySqlFunctions.row_count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.current_role() }), nameof(MySqlFunctions.current_role)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.icu_version() }), nameof(MySqlFunctions.icu_version)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uuid_short() }), nameof(MySqlFunctions.uuid_short)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.charset(row.Name) }), nameof(MySqlFunctions.charset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.charset(null) }), nameof(MySqlFunctions.charset)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.collation(row.Name) }), nameof(MySqlFunctions.collation)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.coercibility(row.Name) }), nameof(MySqlFunctions.coercibility)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.coercibility(null) }), nameof(MySqlFunctions.coercibility)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.benchmark(1L, row.Name) }), nameof(MySqlFunctions.benchmark)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.benchmark(null, null) }), nameof(MySqlFunctions.benchmark)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.is_uuid(row.Name) }), nameof(MySqlFunctions.is_uuid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.is_uuid(null) }), nameof(MySqlFunctions.is_uuid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sleep(0d) }), nameof(MySqlFunctions.sleep)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.grouping(row.Name, row.Amount) }), nameof(MySqlFunctions.grouping)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectGuard(ISqlDialect dialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = dialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectGuard(PostgresDialect.Instance, commands[0].Command,
            "The aes_encrypt function is not supported by this provider.");
        AssertDirectGuard(NextORM.MariaDb.MariaDbDialect.Instance,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.validate_password_strength("abc") }),
            "The validate_password_strength function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMariaDbOnlyScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedJson = "{\"a\":1}";
        var mariadb = NextORM.MariaDb.MariaDbDialect.Instance;
        var mariadb123 = new NextORM.MariaDb.MariaDbDialect(new Version(12, 3));
        var mariadb131 = new NextORM.MariaDb.MariaDbDialect(new Version(13, 1));
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.regexp_substr(row.Name, "a") }), nameof(MySqlFunctions.regexp_substr), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.regexp_instr(row.Name, "a") }), nameof(MySqlFunctions.regexp_instr), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.regexp_replace(row.Name, "a", "b") }), nameof(MySqlFunctions.regexp_replace), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.nvl(row.Name, "fallback") }), nameof(MySqlFunctions.nvl), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.nvl2(row.Name, "yes", "no") }), nameof(MySqlFunctions.nvl2), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.add_months(row.Created, 2) }), nameof(MySqlFunctions.add_months), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.months_between(row.Created, row.Created) }), nameof(MySqlFunctions.months_between), mariadb123),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_char(row.Created, "YYYY-MM-DD") }), nameof(MySqlFunctions.to_char), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_date("2023-01-02", "YYYY-MM-DD") }), nameof(MySqlFunctions.to_date), mariadb123),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_number("100.00", "999.99") }), nameof(MySqlFunctions.to_number), mariadb123),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.kdf("foo", "bar", "info", "hkdf") }), nameof(MySqlFunctions.kdf), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.xxh3(row.Name) }), nameof(MySqlFunctions.xxh3), mariadb131),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.xxh32(row.Name) }), nameof(MySqlFunctions.xxh32), mariadb131),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_detailed("{}") }), nameof(MySqlFunctions.json_detailed), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_compact("{}") }), nameof(MySqlFunctions.json_compact), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_equals("{\"a\":1}", "{\"a\":1}") }), nameof(MySqlFunctions.json_equals), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_normalize(capturedJson) }), nameof(MySqlFunctions.json_normalize), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.next_value_for("my_seq") }), nameof(MySqlFunctions.next_value_for), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.nextval("my_seq") }), nameof(MySqlFunctions.nextval), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.setval("my_seq", 42) }), nameof(MySqlFunctions.setval), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.lastval("my_seq") }), nameof(MySqlFunctions.lastval), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.previous_value_for("t350_seq") }), nameof(MySqlFunctions.previous_value_for), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.rownum() }), nameof(MySqlFunctions.rownum), mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.binlog_gtid_pos("mysqld-bin.000002", 740UL) }), nameof(MySqlFunctions.binlog_gtid_pos), mariadb),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectGuard(ISqlDialect dialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = dialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectGuard(NextORM.MySql.MySqlDialect.Instance, commands[0].Command,
            "The regexp_substr function is not supported by this provider.");
        AssertDirectGuard(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.months_between(row.Created, row.Created) }),
            "The months_between function is not supported by this provider.");
        AssertDirectGuard(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.to_date("2023-01-02", "YYYY-MM-DD") }),
            "The to_date function is not supported by this provider.");
        AssertDirectGuard(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.xxh3(row.Name) }),
            "The xxh3 function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMariaDbResidualStringJsonScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var capturedPath = "$.a";
        var dialect = NextORM.MariaDb.MariaDbDialect.Instance;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sformat("<a> <b>", 1, 2) }), nameof(MySqlFunctions.sformat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sformat(row.Name, row.Id) }), nameof(MySqlFunctions.sformat)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.trim_oracle(row.Name) }), nameof(MySqlFunctions.trim_oracle)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.natural_sort_key(row.Name) }), nameof(MySqlFunctions.natural_sort_key)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.lengthb(row.Name) }), nameof(MySqlFunctions.lengthb)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.chr(65) }), nameof(MySqlFunctions.chr)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_loose("{}") }), nameof(MySqlFunctions.json_loose)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array_intersect(row.Name, row.Name) }), nameof(MySqlFunctions.json_array_intersect)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_array_intersect(row.Name, row.Name, row.Name) }), nameof(MySqlFunctions.json_array_intersect)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_key_value(row.Name, "$.a") }), nameof(MySqlFunctions.json_key_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_key_value(row.Name, capturedPath) }), nameof(MySqlFunctions.json_key_value)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_object_filter_keys(row.Name, row.Name) }), nameof(MySqlFunctions.json_object_filter_keys)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_object_to_array(row.Name) }), nameof(MySqlFunctions.json_object_to_array)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectGuard(ISqlDialect guardDialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = guardDialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectGuard(NextORM.MySql.MySqlDialect.Instance, commands[0].Command,
            "The sformat function is not supported by this provider.");

        var emptyKeys = ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.json_object_filter_keys(row.Name) });
        AssertDirectGuard(dialect, emptyKeys, "The json_object_filter_keys function requires at least one value argument.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMariaDbResidualCryptoDynamicGaleraScalarsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var dialect = NextORM.MariaDb.MariaDbDialect.Instance;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.encode(row.Name, "pw") }), nameof(MySqlFunctions.encode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.decode(SqlFunctions.Parameter<byte[]>(0), row.Name) }), nameof(MySqlFunctions.decode)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.encrypt(row.Name) }), nameof(MySqlFunctions.encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.encrypt(row.Name, "salt") }), nameof(MySqlFunctions.encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.des_encrypt(row.Name) }), nameof(MySqlFunctions.des_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.des_encrypt(row.Name, "key") }), nameof(MySqlFunctions.des_encrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.des_decrypt(SqlFunctions.MySql.des_encrypt(row.Name, "key"), "key") }), nameof(MySqlFunctions.des_decrypt)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.old_password(row.Name) }), nameof(MySqlFunctions.old_password)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_create(row.Name, row.Id) }), nameof(MySqlFunctions.column_create)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_add(SqlFunctions.MySql.column_create(row.Name, row.Id), row.Name, row.Id) }), nameof(MySqlFunctions.column_add)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_delete(SqlFunctions.MySql.column_create(row.Name, row.Id), row.Name) }), nameof(MySqlFunctions.column_delete)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_json(SqlFunctions.MySql.column_create(row.Name, row.Id)) }), nameof(MySqlFunctions.column_json)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_list(SqlFunctions.MySql.column_create(row.Name, row.Id)) }), nameof(MySqlFunctions.column_list)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_exists(SqlFunctions.MySql.column_create(row.Name, row.Id), row.Name) }), nameof(MySqlFunctions.column_exists)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_check(SqlFunctions.MySql.column_create(row.Name, row.Id)) }), nameof(MySqlFunctions.column_check)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.wsrep_last_seen_gtid() }), nameof(MySqlFunctions.wsrep_last_seen_gtid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.wsrep_last_written_gtid() }), nameof(MySqlFunctions.wsrep_last_written_gtid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.wsrep_sync_wait_upto_gtid(row.Name) }), nameof(MySqlFunctions.wsrep_sync_wait_upto_gtid)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.format_pico_time(row.Id) }), nameof(MySqlFunctions.format_pico_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.decode_oracle(row.Id, row.Id, row.Name, row.Name) }), nameof(MySqlFunctions.decode_oracle)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.decode_oracle(row.Id, row.Id, row.Name) }), nameof(MySqlFunctions.decode_oracle)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.decode_histogram(row.Name, row.Name) }), nameof(MySqlFunctions.decode_histogram)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.crc32c(row.Name) }), nameof(MySqlFunctions.crc32c)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.sys_guid() }), nameof(MySqlFunctions.sys_guid)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectGuard(ISqlDialect guardDialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = guardDialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectGuard(NextORM.MySql.MySqlDialect.Instance, commands[0].Command,
            "The encode function is not supported by this provider.");
        AssertDirectGuard(dialect,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_create(row.Name) }),
            "The column_create function requires at least one value argument.");
        AssertDirectGuard(dialect,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_add(SqlFunctions.MySql.column_create(row.Name, row.Id), row.Name) }),
            "The column_add function requires at least one value argument.");
        AssertDirectGuard(dialect,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_delete(SqlFunctions.MySql.column_create(row.Name, row.Id)) }),
            "The column_delete function requires at least one value argument.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedMySqlUuidFunctionsAndRefusalsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uuid_to_bin(row.Name) }), nameof(MySqlFunctions.uuid_to_bin)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.bin_to_uuid(SqlFunctions.Parameter<byte[]>(0)) }), nameof(MySqlFunctions.bin_to_uuid)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectGuard(ISqlDialect dialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = dialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        var mariadb = NextORM.MariaDb.MariaDbDialect.Instance;
        AssertDirectGuard(mariadb, commands[0].Command,
            "The uuid_to_bin function is not supported by this provider.");
        AssertDirectGuard(mariadb, commands[1].Command,
            "The bin_to_uuid function is not supported by this provider.");

        var refused = new (QueryCommand Command, string Expected, string Case)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = MySqlFunctions.json_table() }), MySqlFunctions.JsonTableRefusal, "json_table"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.uuid() }), MySqlFunctions.UuidRefusal, "uuid"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.values(row.Id) }), MySqlFunctions.ValuesRefusal, "values"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.column_get(row.Name, "a") }), MySqlFunctions.ColumnGetRefusal, "column_get"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.trunc(row.Amount) }), MySqlFunctions.TruncRefusal, "trunc"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql._rowid() }), MySqlFunctions.RowIdRefusal, "_rowid"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.vec_from_text(row.Name) }), MySqlFunctions.VectorRefusal, "vec_from_text"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.vec_to_text(row.Name) }), MySqlFunctions.VectorRefusal, "vec_to_text"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.vec_distance_euclidean(row.Name, row.Name) }), MySqlFunctions.VectorRefusal, "vec_distance_euclidean"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.vec_distance_cosine(row.Name, row.Name) }), MySqlFunctions.VectorRefusal, "vec_distance_cosine"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.vec_distance(row.Name, row.Name) }), MySqlFunctions.VectorRefusal, "vec_distance"),
        };

        foreach (var (command, expected, @case) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = NextORM.MySql.MySqlDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>($"{@case} must be refused before SQL generation")
                .WithMessage(expected);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldHandleMySqlAndMariaDbWindowPercentilesWithoutFallback()
    {
        using var ctx = CreateContext();
        var mariadb = NextORM.MariaDb.MariaDbDialect.Instance;
        var mysql = NextORM.MySql.MySqlDialect.Instance;
        var positive = new (QueryCommand Command, string Label, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.median(row.Id).Over() }), "median", mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.median(row.Id).Over(() => row.ParentId) }), "median-partition", mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.percentile_cont(0.5, row.Id).Over() }), "percentile-cont", mariadb),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.percentile_disc(0.5, row.Id).Over() }), "percentile-disc", mariadb),
        };

        foreach (var (command, label, dialect) in positive)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1, $"{label} must be emitted by the decoded compiler");
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        void AssertDirectRefusal(ISqlDialect dialect, QueryCommand command, string expected)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = dialect };
            build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(expected);
        }

        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.median(row.Id) }),
            "The median function is not supported by MySQL.");
        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.median(row.Id).Over() }),
            "The median function is not supported by MySQL.");
        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.percentile(0.5, row.Id) }),
            "The percentile function is not supported by MySQL.");
        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.percentile(0.5, row.Id).Over() }),
            "The percentile function is not supported by MySQL.");
        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.percentile_cont(0.5, row.Id).Over() }),
            "The percentile_cont function is not supported by MySQL.");
        AssertDirectRefusal(mysql,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.percentile_disc(0.5, row.Id).Over() }),
            "The percentile_disc function is not supported by MySQL.");
        AssertDirectRefusal(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.median(row.Id) }),
            "The window function percentile_cont must be completed with Over(...).");
        AssertDirectRefusal(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.percentile(0.5, row.Id) }),
            "The percentile function is not supported by MariaDB.");
        AssertDirectRefusal(mariadb,
            ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.MySql.percentile(-1, row.Id).Over() }),
            "The percentile function is not supported by MariaDB.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMapFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var left = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        var right = new Dictionary<string, int> { ["b"] = 9 };
        string[] keys = ["a", "b"];
        int[] values = [1, 2];
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map(Tuple.Create("a", 1), Tuple.Create("b", 2)) }), nameof(ClickHouseFunctions.map)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_add(row.AMap, row.BMap) }), nameof(ClickHouseFunctions.map_add)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_keys(row.AMap) }), nameof(ClickHouseFunctions.map_keys)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_values(row.AMap) }), nameof(ClickHouseFunctions.map_values)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_contains_key(row.AMap, "a") }), nameof(ClickHouseFunctions.map_contains_key)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_contains_value(row.AMap, 1) }), nameof(ClickHouseFunctions.map_contains_value)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_keys(SqlFunctions.ClickHouse.map(Tuple.Create("a", 1), Tuple.Create("b", 2))) }), nameof(ClickHouseFunctions.map_keys)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_concat(SqlFunctions.ClickHouse.map(Tuple.Create("a", 1)), SqlFunctions.ClickHouse.map(Tuple.Create("b", 2))) }), nameof(ClickHouseFunctions.map_concat)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_concat(row.AMap, row.BMap) }), nameof(ClickHouseFunctions.map_concat)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_subtract(row.AMap, row.BMap) }), nameof(ClickHouseFunctions.map_subtract)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_subtract(left, right) }), nameof(ClickHouseFunctions.map_subtract)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_subtract(SqlFunctions.ClickHouse.map(Tuple.Create("a", 1), Tuple.Create("b", 2)), SqlFunctions.ClickHouse.map(Tuple.Create("b", 9))) }), nameof(ClickHouseFunctions.map_subtract)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_update(row.AMap, row.BMap) }), nameof(ClickHouseFunctions.map_update)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_reverse_sort(row.AMap) }), nameof(ClickHouseFunctions.map_reverse_sort)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_partial_sort(2L, row.AMap) }), nameof(ClickHouseFunctions.map_partial_sort)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_from_arrays(row.Keys, row.Values) }), nameof(ClickHouseFunctions.map_from_arrays)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_from_arrays(keys, values) }), nameof(ClickHouseFunctions.map_from_arrays)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_populate_series(row.NumMap) }), nameof(ClickHouseFunctions.map_populate_series)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_populate_series(row.NumMap, 10L) }), nameof(ClickHouseFunctions.map_populate_series)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_key_value_pairs(row.Data) }), nameof(ClickHouseFunctions.extract_key_value_pairs)),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_key_value_pairs(row.Data, "=", ",") }), nameof(ClickHouseFunctions.extract_key_value_pairs)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpMapEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpMapEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var refused = new (QueryCommand Command, string Pattern)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_subtract((IDictionary<string, int?>?)null, null) }),
                "*map_subtract*refused for the value type*Nullable*non-nullable operand*"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_reverse_sort((IDictionary<int?, int>?)null) }),
                "*map_reverse_sort*refused for the key type*Nullable*key in a Map*"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_update((IDictionary<string, int>?)null, row.AMap) }),
                "*map_update*refused for a null operand*not NULL-able*"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_from_arrays((string[]?)null, row.Values) }),
                "*map_from_arrays*refused for a null operand*"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_key_value_pairs((string?)null) }),
                "*extract_key_value_pairs*refused for a null operand*"),
        };
        foreach (var (command, pattern) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(pattern);
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The map function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMapLambdaFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var captured = new Dictionary<string, int> { ["a"] = 1 };
        var threshold = 1;
        var commands = new (QueryCommand Command, string Method, string Label)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_filter((k, v) => v > 0, row.AMap) }),
                nameof(ClickHouseFunctions.map_filter), "filter-column"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.length(SqlFunctions.ClickHouse.map_filter((k, v) => v > 0, row.AMap)) }),
                nameof(ClickHouseFunctions.map_filter), "filter-length-column"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply((k, v) => v + 1, row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-arithmetic"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_all((k, v) => v > threshold, row.AMap) }),
                nameof(ClickHouseFunctions.map_all), "all-captured-threshold"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_exists((k, v) => v > 0, SqlFunctions.ClickHouse.map(Tuple.Create("a", 1))) }),
                nameof(ClickHouseFunctions.map_exists), "exists-inline"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_filter((k, v) => v > 0, captured) }),
                nameof(ClickHouseFunctions.map_filter), "filter-captured-dict"),
        };
        foreach (var (command, method, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(3, label);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpMapEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpMapEntity));
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var guardRoot = Prepare(commands[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(commands[0].Command) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The map_filter function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMapLambdaConditionalBodiesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var captured = new Dictionary<string, int> { ["a"] = 1 };
        var threshold = 1;
        var low = 0;
        var commands = new (QueryCommand Command, string Method, string Label)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply((k, v) => v > 0 ? k : default(string), row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-conditional-default"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply<string, int, int?>((k, v) => v > 0 ? v : default(int?), row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-conditional-nullable"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply((k, v) => v > 0 ? "pos" : "neg", row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-conditional-literals"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply((k, v) => v < 0 ? "-" : v == 0 ? "zero" : "+", row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-nested-conditional"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_all((k, v) => v > threshold ? true : false, row.AMap) }),
                nameof(ClickHouseFunctions.map_all), "all-conditional-captured-test"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_filter((k, v) => v > 0 ? true : k == "a", row.AMap) }),
                nameof(ClickHouseFunctions.map_filter), "filter-conditional-branches"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_exists((k, v) => v > low ? k != "z" : v <= threshold, captured) }),
                nameof(ClickHouseFunctions.map_exists), "exists-conditional-captured-dict"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_apply((k, v) => v > 0 ? v * 2L : v * 3L, row.AMap) }),
                nameof(ClickHouseFunctions.map_apply), "apply-conditional-numeric-conversions"),
        };
        foreach (var (command, method, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(3, label);
            var conditional = decoded.First(operation => operation.NodeType == ExpressionType.Conditional);
            conditional.ChildIndex.Should().NotBeNull(label);
            conditional.RightChildIndex.Should().NotBeNull(label);
            conditional.FalseChildIndex.Should().NotBeNull(label);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false)
                .Should().BeTrue($"{label}: the expanded typed-operation compiler covers this supported form");
            var direct = (Sql: directVisitor.ToString(), Parameters: directBuild.Params);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpMapEntity));
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var refused = ctx.From<TypedOpMapEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.length(SqlFunctions.ClickHouse.map_filter(
                (k, v) => (v > 0 ? true : v < 0) == false, captured))
        });
        var refusedRoot = Prepare(refused).Roots.Projection![0].Expression!;
        var refusedBuild = CreateBuild(refused) with { Dialect = ClickHouseDialect.Instance };
        refusedBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
        using var refusedVisitor = refusedBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
        IrSqlCompiler.TryEmit(refusedVisitor, refusedRoot, predicate: false)
            .Should().BeFalse("a nested conditional remains on the legacy refusal path");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseHigherOrderArrayFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var threshold = 1;
        var seed = 10L;
        var second = new[] { 10, 20, 30 };
        var commands = new (QueryCommand Command, string Method, string Label)[]
        {
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_map(v => v + 1, row.Values) }),
                nameof(ClickHouseFunctions.array_map), "map-add-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_map((i, v) => v + i, SqlFunctions.ClickHouse.array_enumerate(row.Values), row.Values) }),
                nameof(ClickHouseFunctions.array_map), "map-index-idiom"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_map(outer => SqlFunctions.ClickHouse.array_map(inner => inner + outer, row.Values), row.Values) }),
                nameof(ClickHouseFunctions.array_map), "map-nested-lambda"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_map((left, right) => left + right, row.Values, second) }),
                nameof(ClickHouseFunctions.array_map), "map-captured-array"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_filter(v => v > threshold, row.Values) }),
                nameof(ClickHouseFunctions.array_filter), "filter-captured-threshold"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_filter((v, i) => i > 1, row.Values, SqlFunctions.ClickHouse.array_enumerate(row.Values)) }),
                nameof(ClickHouseFunctions.array_filter), "filter-index-idiom"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_exists(v => v > 5, row.Values) }),
                nameof(ClickHouseFunctions.array_exists), "exists-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_all(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_all), "all-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_count(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_count), "count-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_first(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_first), "first-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_first_index(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_first_index), "first-index-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_last(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_last), "last-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_last_index(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_last_index), "last-index-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_fill(v => v > 0, row.Values) }),
                nameof(ClickHouseFunctions.array_fill), "fill-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_reverse_fill(v => v != null, row.NullableValues) }),
                nameof(ClickHouseFunctions.array_reverse_fill), "reverse-fill-nullable"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_split(v => v != null, row.NullableValues) }),
                nameof(ClickHouseFunctions.array_split), "split-nullable"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_reverse_split(v => v > 1, row.Values) }),
                nameof(ClickHouseFunctions.array_reverse_split), "reverse-split-column"),
            (ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_fold((acc, item) => acc + item, row.Values, seed) }),
                nameof(ClickHouseFunctions.array_fold), "fold-captured-accumulator"),
        };
        foreach (var (command, method, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.First(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue(label);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false)
                .Should().BeTrue($"{label}: the expanded typed-operation compiler covers this supported form");
            var direct = (Sql: directVisitor.ToString(), Parameters: directBuild.Params);
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpHigherOrderArrayEntity));
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var memberAccess = ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.array_map(s => s.Length, row.Keys)
        });
        var memberAccessRoot = Prepare(memberAccess).Roots.Projection![0].Expression!;
        var memberBuild = CreateBuild(memberAccess) with { Dialect = ClickHouseDialect.Instance };
        memberBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        using var memberVisitor = memberBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
        IrSqlCompiler.TryEmit(memberVisitor, memberAccessRoot, predicate: false)
            .Should().BeFalse("member access on an array lambda parameter remains on the legacy refusal path");

        Expression<Func<int, int>> doubled = v => v + v;
        var nonInline = ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.array_map(doubled, row.Values)
        });
        var nonInlineRoot = Prepare(nonInline).Roots.Projection![0].Expression!;
        var nonInlineBuild = CreateBuild(nonInline) with { Dialect = ClickHouseDialect.Instance };
        nonInlineBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        using var nonInlineVisitor = nonInlineBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
        IrSqlCompiler.TryEmit(nonInlineVisitor, nonInlineRoot, predicate: false)
            .Should().BeFalse("a non-inline lambda remains on the legacy refusal path");

        var guardRoot = Prepare(commands[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(commands[0].Command) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>().WithMessage(
            "The higher-order array functions (arrayMap/arrayFilter/arrayExists/arrayAll/arrayCount/arrayFirst*/arrayLast*) require a provider that supports them (ClickHouse).");

        var foldCommand = ctx.From<TypedOpHigherOrderArrayEntity>().Select(row => new
        {
            V = SqlFunctions.ClickHouse.array_fold((acc, item) => acc + item, row.Values, seed)
        });
        var foldRoot = Prepare(foldCommand).Roots.Projection![0].Expression!;
        var foldGuardBuild = CreateBuild(foldCommand) with { Dialect = PostgresDialect.Instance };
        foldGuardBuild.ColumnsProvider.Add(typeof(TypedOpHigherOrderArrayEntity), false);
        using var foldGuard = foldGuardBuild.CreateColumnVisitor(typeof(TypedOpHigherOrderArrayEntity), 0, true);
        var foldGuardAct = () => IrSqlCompiler.TryEmit(foldGuard, foldRoot, predicate: false);
        foldGuardAct.Should().Throw<NotSupportedException>().WithMessage(
            "The array functions require a provider with a native array type that supports them (ClickHouse).");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresRangeAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, string Label)[]
        {
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_agg(row.During) }),
                nameof(PostgresFunctions.range_agg), "range-agg-column"),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_intersect_agg(row.During) }),
                nameof(PostgresFunctions.range_intersect_agg), "range-intersect-agg-column"),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_agg(SqlFunctions.Parameter<Range<int>>(0)) }),
                nameof(PostgresFunctions.range_agg), "range-agg-positional"),
        };
        foreach (var (command, method, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(2, label);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpRangeEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false)
                .Should().BeTrue($"{label}: the expanded typed-operation compiler covers this supported form");
            var direct = (Sql: directVisitor.ToString(), Parameters: directBuild.Params);
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpRangeEntity));
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }

        var guardRoot = Prepare(commands[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(commands[0].Command) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpRangeEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The range_agg/range_intersect_agg aggregates are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVersionedScalarMembersWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var v18 = new PostgresDialect(new Version(18, 0));
        var bytes = new byte[] { 1, 2, 3 };
        var text = "NeXtORM";
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.casefold(row.Name) }), nameof(PostgresFunctions.casefold)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.casefold(text) }), nameof(PostgresFunctions.casefold)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.casefold("Literal") }), nameof(PostgresFunctions.casefold)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32(bytes) }), nameof(PostgresFunctions.crc32)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32c(SqlFunctions.Parameter<byte[]>(0)) }), nameof(PostgresFunctions.crc32c)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32(new byte[] { 0x31 }) }), nameof(PostgresFunctions.crc32)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            var directBuild = CreateBuild(command) with { Dialect = v18 };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false)
                .Should().BeTrue($"{method}: the expanded typed-operation compiler covers this supported form");
            var direct = (Sql: directVisitor.ToString(), Parameters: directBuild.Params);
            var legacyBuild = CreateBuild(command) with { Dialect = v18 };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var refusalCommands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.casefold(row.Name) }), nameof(PostgresFunctions.casefold)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32(bytes) }), nameof(PostgresFunctions.crc32)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Postgres.crc32c(bytes) }), nameof(PostgresFunctions.crc32c)),
        };
        foreach (var (command, method) in refusalCommands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            string legacyMessage;
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
                legacyMessage = FluentActions.Invoking(() => legacy.Visit(root))
                    .Should().Throw<NotSupportedException>().Which.Message;
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            FluentActions.Invoking(() => IrSqlCompiler.TryEmit(direct, root, predicate: false))
                .Should().Throw<NotSupportedException>(because: method)
                .Which.Message.Should().Be(legacyMessage);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedCommonVariabilityAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.stdev((double)row.Id) }), nameof(CommonFunctions.stdev)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.stdev_distinct((double)row.Id) }), nameof(CommonFunctions.stdev_distinct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.stdevp((double)row.Id) }), nameof(CommonFunctions.stdevp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.stdevp_distinct((double)row.Id) }), nameof(CommonFunctions.stdevp_distinct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.var((double)row.Id) }), nameof(CommonFunctions.var)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.var_distinct((double)row.Id) }), nameof(CommonFunctions.var_distinct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.varp((double)row.Id) }), nameof(CommonFunctions.varp)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.varp_distinct((double)row.Id) }), nameof(CommonFunctions.varp_distinct)),
        };
        var dialects = new ISqlDialect[] { PostgresDialect.Instance, ClickHouseDialect.Instance };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            foreach (var dialect in dialects)
            {
                var directBuild = CreateBuild(command) with { Dialect = dialect };
                directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var emitted = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command)
                        && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        emitted++;
                });
                var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                emitted.Should().Be(1, "{0} on {1}", method, dialect.GetType().Name);
                direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", method, dialect.GetType().Name);
                SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedCommonAverageSumAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.avg((double)row.Id) }), nameof(CommonFunctions.avg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.avg_distinct((double)row.Id) }), nameof(CommonFunctions.avg_distinct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.sum(row.Id) }), nameof(CommonFunctions.sum)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.sum_distinct(row.Id) }), nameof(CommonFunctions.sum_distinct)),
        };
        var dialects = new ISqlDialect[]
        {
            PostgresDialect.Instance, ClickHouseDialect.Instance, SqlServerDialect.Instance, SqliteDialect.Instance,
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(2);
            foreach (var dialect in dialects)
            {
                var directBuild = CreateBuild(command) with { Dialect = dialect };
                directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var emitted = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command)
                        && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        emitted++;
                });
                var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                emitted.Should().Be(1, "{0} on {1}", method, dialect.GetType().Name);
                direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", method, dialect.GetType().Name);
                SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedFilteredCommonAverageSumAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var minimum = 0;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.avg((double)row.Id, () => row.Id > minimum) }), nameof(CommonFunctions.avg)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.sum(row.Id, () => row.Id > minimum) }), nameof(CommonFunctions.sum)),
        };
        var dialects = new ISqlDialect[] { PostgresDialect.Instance, ClickHouseDialect.Instance, SqliteDialect.Instance };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(3);
            foreach (var dialect in dialects)
            {
                var directBuild = CreateBuild(command) with { Dialect = dialect };
                directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var emitted = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command)
                        && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        emitted++;
                });
                var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                emitted.Should().Be(1, "{0} on {1}", method, dialect.GetType().Name);
                direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", method, dialect.GetType().Name);
                SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            }
        }

        var guardRoot = Prepare(commands[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(commands[0].Command) with { Dialect = SqlServerDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The FILTER clause is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedCommonCountAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var minimum = 0;
        var unfiltered = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count() }), nameof(CommonFunctions.count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count(row.Id) }), nameof(CommonFunctions.count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count(row.Id, row.Name) }), nameof(CommonFunctions.count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count_distinct(row.Id) }), nameof(CommonFunctions.count_distinct)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count_big() }), nameof(CommonFunctions.count_big)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count_big(row.Id) }), nameof(CommonFunctions.count_big)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count_big_distinct(row.Id) }), nameof(CommonFunctions.count_big_distinct)),
        };
        var filtered = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count(() => row.Id > minimum) }), nameof(CommonFunctions.count)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.count_big(() => row.Id > minimum) }), nameof(CommonFunctions.count_big)),
        };
        var unfilteredDialects = new ISqlDialect[]
        {
            PostgresDialect.Instance, ClickHouseDialect.Instance, SqlServerDialect.Instance, SqliteDialect.Instance,
        };
        var filteredDialects = new ISqlDialect[] { PostgresDialect.Instance, ClickHouseDialect.Instance, SqliteDialect.Instance };
        AssertCommands(unfiltered, unfilteredDialects, expectedOperands: null);
        AssertCommands(filtered, filteredDialects, expectedOperands: 2);

        var guardRoot = Prepare(filtered[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(filtered[0].Command) with { Dialect = SqlServerDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The FILTER clause is not supported by this provider.");

        void AssertCommands((QueryCommand Command, string Method)[] commands, ISqlDialect[] dialects, int? expectedOperands)
        {
            foreach (var (command, method) in commands)
            {
                var analysis = Prepare(command);
                var root = analysis.Roots.Projection![0].Expression!;
                var decoded = Decode(analysis, root);
                var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method
                    && ReferenceEquals(operation.ResultType, ((MethodInfo)operation.Symbol!).ReturnType));
                call.HasCallReceiver.Should().BeTrue();
                if (expectedOperands is int operands)
                    call.CallOperands.Should().HaveCount(operands);
                foreach (var dialect in dialects)
                {
                    var directBuild = CreateBuild(command) with { Dialect = dialect };
                    directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                    var emitted = 0;
                    using var observation = QueryIrDiagnostics.Observe(item =>
                    {
                        if (ReferenceEquals(item.Command, command)
                            && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                            emitted++;
                    });
                    var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                    var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                    legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                    var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                    emitted.Should().Be(1, "{0} on {1}", method, dialect.GetType().Name);
                    direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", method, dialect.GetType().Name);
                    SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
                }
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedCommonMinMaxAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var minimum = 0;
        var unfiltered = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.min(row.Id) }), nameof(CommonFunctions.min)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.max(row.Id) }), nameof(CommonFunctions.max)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.min((double)row.Id) }), nameof(CommonFunctions.min)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.max((double)row.Id) }), nameof(CommonFunctions.max)),
        };
        var filtered = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.min(row.Id, () => row.Id > minimum) }), nameof(CommonFunctions.min)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.max(row.Id, () => row.Id > minimum) }), nameof(CommonFunctions.max)),
        };
        var unfilteredDialects = new ISqlDialect[]
        {
            PostgresDialect.Instance, ClickHouseDialect.Instance, SqlServerDialect.Instance, SqliteDialect.Instance,
        };
        var filteredDialects = new ISqlDialect[] { PostgresDialect.Instance, ClickHouseDialect.Instance, SqliteDialect.Instance };
        AssertCommands(unfiltered, unfilteredDialects, expectedOperands: null);
        AssertCommands(filtered, filteredDialects, expectedOperands: 3);

        var guardRoot = Prepare(filtered[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(filtered[0].Command) with { Dialect = SqlServerDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The FILTER clause is not supported by this provider.");

        void AssertCommands((QueryCommand Command, string Method)[] commands, ISqlDialect[] dialects, int? expectedOperands)
        {
            foreach (var (command, method) in commands)
            {
                var analysis = Prepare(command);
                var root = analysis.Roots.Projection![0].Expression!;
                var decoded = Decode(analysis, root);
                var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
                call.HasCallReceiver.Should().BeTrue();
                if (expectedOperands is int operands)
                    call.CallOperands.Should().HaveCount(operands);
                foreach (var dialect in dialects)
                {
                    var directBuild = CreateBuild(command) with { Dialect = dialect };
                    directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                    var emitted = 0;
                    using var observation = QueryIrDiagnostics.Observe(item =>
                    {
                        if (ReferenceEquals(item.Command, command)
                            && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                            emitted++;
                    });
                    var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                    var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                    legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                    var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                    emitted.Should().Be(1, "{0} on {1}", method, dialect.GetType().Name);
                    direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", method, dialect.GetType().Name);
                    SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
                }
            }
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedNullSafeComparisonBuiltinsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        int? captured = 1;
        var left = 1;
        var right = 2;
        var commands = new (QueryCommand Command, string Method, string Label)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_not_distinct_from(row.Amount, row.Amount) }),
                nameof(CommonFunctions.is_not_distinct_from), "not-distinct-columns"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_distinct_from(row.Name, "x") }),
                nameof(CommonFunctions.is_distinct_from), "distinct-string-literal"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_not_distinct_from(row.Amount, null) }),
                nameof(CommonFunctions.is_not_distinct_from), "not-distinct-null"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_distinct_from<int?>(null, null) }),
                nameof(CommonFunctions.is_distinct_from), "distinct-two-nulls"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_not_distinct_from(left, right) }),
                nameof(CommonFunctions.is_not_distinct_from), "captured-nonnullable-fast-path"),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.Sql.is_distinct_from(row.Amount, captured) }),
                nameof(CommonFunctions.is_distinct_from), "captured-nullable"),
        };
        var dialects = new ISqlDialect[]
        {
            PostgresDialect.Instance, ClickHouseDialect.Instance, SqlServerDialect.Instance, SqliteDialect.Instance,
        };
        foreach (var (command, method, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(3, label);
            foreach (var dialect in dialects)
            {
                var directBuild = CreateBuild(command) with { Dialect = dialect };
                directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var emitted = 0;
                using var observation = QueryIrDiagnostics.Observe(item =>
                {
                    if (ReferenceEquals(item.Command, command)
                        && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                        emitted++;
                });
                var direct = RenderWith(directBuild, root, predicate: false, ir: true);
                var legacyBuild = CreateBuild(command) with { Dialect = dialect };
                legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
                var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
                emitted.Should().Be(1, "{0} on {1}", label, dialect.GetType().Name);
                direct.Sql.Should().Be(legacy.Sql, "{0} on {1}", label, dialect.GetType().Name);
                SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            }
        }

        var incompatible = ctx.From<TypedOpEntity>().Select(row => new
        {
            V = SqlFunctions.Sql.is_distinct_from((object?)row.Name, (object?)row.Amount)
        });
        var incompatibleRoot = Prepare(incompatible).Roots.Projection![0].Expression!;
        var incompatibleBuild = CreateBuild(incompatible) with { Dialect = PostgresDialect.Instance };
        incompatibleBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var incompatibleVisitor = incompatibleBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        FluentActions.Invoking(() => IrSqlCompiler.TryEmit(incompatibleVisitor, incompatibleRoot, predicate: false))
            .Should().Throw<NotSupportedException>()
            .WithMessage("Null-safe comparison requires compatible operand types.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseMapSortWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var captured = new Dictionary<string, int> { ["a"] = 1 };
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_sort(row.AMap) }), "column"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_sort(SqlFunctions.ClickHouse.map(Tuple.Create("a", 1L))) }), "inline"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_sort(captured) }), "captured"),
            (ctx.From<TypedOpMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.map_sort(SqlFunctions.ClickHouse.map<string, int>()) }), "empty"),
        };
        foreach (var (command, label) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol
                && symbol.Name == nameof(ClickHouseFunctions.map_sort));
            call.HasCallReceiver.Should().BeTrue(label);
            call.CallOperands.Should().HaveCount(2, label);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpMapEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpMapEntity));
            emitted.Should().Be(1, label);
            direct.Sql.Should().Be(legacy.Sql, label);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters), label);
            if (label == "captured")
            {
                direct.Sql.Should().Contain(
                    "arraySort(_t -> _t.1, arrayZip(mapKeys(@p0), mapValues(@p0)))");
                direct.Parameters.Should().ContainSingle();
            }
        }

        var guardRoot = Prepare(commands[0].Command).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(commands[0].Command) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpMapEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpMapEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The map_sort function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseTupleFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_concat(row.Pair, row.Other) }), nameof(ClickHouseFunctions.tuple_concat)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_names(row.Pair) }), nameof(ClickHouseFunctions.tuple_names)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.flatten_tuple(row.Nested) }), nameof(ClickHouseFunctions.flatten_tuple)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.flatten_tuple(Tuple.Create(row.Id, Tuple.Create(row.Same.Item1, row.Same.Item2))) }), nameof(ClickHouseFunctions.flatten_tuple)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_to_name_value_pairs(row.Same) }), nameof(ClickHouseFunctions.tuple_to_name_value_pairs)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_plus(row.Same, row.Same) }), nameof(ClickHouseFunctions.tuple_plus)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_plus(row.NullableInts, row.NullableInts) }), nameof(ClickHouseFunctions.tuple_plus)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_minus(row.Same, row.Same) }), nameof(ClickHouseFunctions.tuple_minus)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_multiply(row.Same, row.Same) }), nameof(ClickHouseFunctions.tuple_multiply)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_divide(row.Ints, row.Ints) }), nameof(ClickHouseFunctions.tuple_divide)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_hamming_distance(row.Pair, row.Pair) }), nameof(ClickHouseFunctions.tuple_hamming_distance)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dot_product(row.Same, row.Same) }), nameof(ClickHouseFunctions.dot_product)),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dot_product(row.Doubles, row.Doubles) }), nameof(ClickHouseFunctions.dot_product)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpTupleEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpTupleEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var refused = new (QueryCommand Command, string Pattern)[]
        {
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_to_name_value_pairs(row.Pair) }),
                "*tuple_to_name_value_pairs*refused*just one type*heterogeneous*common-supertype*"),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_plus(row.Strings, row.Strings) }),
                "*tuple_plus*refused for the component type*element-wise arithmetic only for numeric*"),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tuple_hamming_distance(row.NullableInts, row.NullableInts) }),
                "*tuple_hamming_distance*refused for the component type*Nullable*non-nullable*"),
            (ctx.From<TypedOpTupleEntity>().Select(row => new { V = SqlFunctions.ClickHouse.dot_product(row.Strings, row.Strings) }),
                "*dot_product*refused for the component type*"),
        };
        foreach (var (command, pattern) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var build = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            build.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
            using var visitor = build.CreateColumnVisitor(typeof(TypedOpTupleEntity), 0, true);
            var act = () => IrSqlCompiler.TryEmit(visitor, root, predicate: false);
            act.Should().Throw<NotSupportedException>().WithMessage(pattern);
        }

        var guardCommand = commands[5].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpTupleEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpTupleEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The tuple_plus function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArraySetFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var nested = new[] { new long[] { 1, 2 }, new long[] { 3 } };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_concat(row.Nums, row.Nums) }), nameof(ClickHouseFunctions.array_concat)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_intersect(row.Nums, row.Nums) }), nameof(ClickHouseFunctions.array_intersect)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_union(row.Nums, row.Nums) }), nameof(ClickHouseFunctions.array_union)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_symmetric_difference(row.Nums, row.Nums) }), nameof(ClickHouseFunctions.array_symmetric_difference)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_uniq(row.Nums) }), nameof(ClickHouseFunctions.array_uniq)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_flatten(row.Nested) }), nameof(ClickHouseFunctions.array_flatten)),
            (ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_flatten(nested) }), nameof(ClickHouseFunctions.array_flatten)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpArraySetEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpArraySetEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var version259 = new ClickHouseDialect(new Version(25, 9));
        var arrayExcept = ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_except(row.Nums, row.Nums) });
        var arrayExceptRoot = Prepare(arrayExcept).Roots.Projection![0].Expression!;
        var arrayExceptEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, arrayExcept)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                arrayExceptEmitted++;
        }))
        {
            var directBuild = CreateBuild(arrayExcept) with { Dialect = version259 };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
            var direct = RenderWith(directBuild, arrayExceptRoot, predicate: false, ir: true, typeof(TypedOpArraySetEntity));
            var legacyBuild = CreateBuild(arrayExcept) with { Dialect = version259 };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
            var legacy = RenderWith(legacyBuild, arrayExceptRoot, predicate: false, ir: false, typeof(TypedOpArraySetEntity));
            arrayExceptEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var arrayExceptThree = ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_except(row.Nums, row.Nums, row.Nums) });
        var arrayExceptThreeRoot = Prepare(arrayExceptThree).Roots.Projection![0].Expression!;
        var threeBuild = CreateBuild(arrayExceptThree) with { Dialect = version259 };
        threeBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
        using var threeVisitor = threeBuild.CreateColumnVisitor(typeof(TypedOpArraySetEntity), 0, true);
        var threeAct = () => IrSqlCompiler.TryEmit(threeVisitor, arrayExceptThreeRoot, predicate: false);
        threeAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array_except function is not supported by this provider with 3 array argument(s): ClickHouse's arrayExcept takes exactly two arrays.");

        var arrayExceptEmpty = ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_except<long>() });
        var arrayExceptEmptyRoot = Prepare(arrayExceptEmpty).Roots.Projection![0].Expression!;
        var emptyBuild = CreateBuild(arrayExceptEmpty) with { Dialect = version259 };
        emptyBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
        using var emptyVisitor = emptyBuild.CreateColumnVisitor(typeof(TypedOpArraySetEntity), 0, true);
        var emptyAct = () => IrSqlCompiler.TryEmit(emptyVisitor, arrayExceptEmptyRoot, predicate: false);
        emptyAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array_except function is not supported by this provider with 0 array argument(s): ClickHouse's arrayExcept takes exactly two arrays.");

        var baselineExcept = ctx.From<TypedOpArraySetEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_except(row.Nums, row.Nums) });
        var baselineExceptRoot = Prepare(baselineExcept).Roots.Projection![0].Expression!;
        var baselineBuild = CreateBuild(baselineExcept) with { Dialect = ClickHouseDialect.Instance };
        baselineBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
        using var baselineVisitor = baselineBuild.CreateColumnVisitor(typeof(TypedOpArraySetEntity), 0, true);
        var baselineAct = () => IrSqlCompiler.TryEmit(baselineVisitor, baselineExceptRoot, predicate: false);
        baselineAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array_except function is not supported by this provider.");

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpArraySetEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpArraySetEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array_concat function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseBitmapMapAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var keys = new[] { "a" };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_bitmap(row.Id) }), nameof(ClickHouseFunctions.group_bitmap)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_bitmap_and(row.Id) }), nameof(ClickHouseFunctions.group_bitmap_and)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_bitmap_or(row.Id) }), nameof(ClickHouseFunctions.group_bitmap_or)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.group_bitmap_xor(row.Id) }), nameof(ClickHouseFunctions.group_bitmap_xor)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sum_map(row.Text, row.Number) }), nameof(ClickHouseFunctions.sum_map)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sum_map_filtered(new[] { "a" }, row.Text, row.Number) }), nameof(ClickHouseFunctions.sum_map_filtered)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sum_map_filtered(keys, row.Text, row.Number) }), nameof(ClickHouseFunctions.sum_map_filtered)),
            (ctx.From<TypedOpBitmapMapEntity>().Select(row => new { V = SqlFunctions.ClickHouse.generate_ulid() }), nameof(ClickHouseFunctions.generate_ulid)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpBitmapMapEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpBitmapMapEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpBitmapMapEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpBitmapMapEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpBitmapMapEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpBitmapMapEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The group_bitmap function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseConversionFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        short capturedDefault = 7;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8(row.I64) }), nameof(ClickHouseFunctions.to_int8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8_or_null(row.Text) }), nameof(ClickHouseFunctions.to_int8_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8_or_default(row.I64) }), nameof(ClickHouseFunctions.to_int8_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8_or_default(row.I64, (short)7) }), nameof(ClickHouseFunctions.to_int8_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8_or_default(row.I64, capturedDefault) }), nameof(ClickHouseFunctions.to_int8_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int16(row.I64) }), nameof(ClickHouseFunctions.to_int16)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint16(row.I64) }), nameof(ClickHouseFunctions.to_uint16)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint16_or_default(row.I64, 300) }), nameof(ClickHouseFunctions.to_uint16_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int32(row.I64) }), nameof(ClickHouseFunctions.to_int32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int64(row.I64) }), nameof(ClickHouseFunctions.to_int64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint8(row.I64) }), nameof(ClickHouseFunctions.to_uint8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint32(row.I64) }), nameof(ClickHouseFunctions.to_uint32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint64(row.U64) }), nameof(ClickHouseFunctions.to_uint64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_float32(row.F64) }), nameof(ClickHouseFunctions.to_float32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_float64(row.F64) }), nameof(ClickHouseFunctions.to_float64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32(row.Dec, 2) }), nameof(ClickHouseFunctions.to_decimal32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32_or_null(row.Text, 2) }), nameof(ClickHouseFunctions.to_decimal32_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32_or_default(row.Dec, 2) }), nameof(ClickHouseFunctions.to_decimal32_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32_or_default(row.Dec, 2, 7.5m) }), nameof(ClickHouseFunctions.to_decimal32_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal64(row.Dec, 2) }), nameof(ClickHouseFunctions.to_decimal64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal64_or_null(row.Text, 2) }), nameof(ClickHouseFunctions.to_decimal64_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal64_or_default(row.Dec, 2) }), nameof(ClickHouseFunctions.to_decimal64_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_string(row.I64) }), nameof(ClickHouseFunctions.to_string)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_bool(row.I64) }), nameof(ClickHouseFunctions.to_bool)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_fixed_string(row.Text, 4) }), nameof(ClickHouseFunctions.to_fixed_string)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_low_cardinality(row.Text) }), nameof(ClickHouseFunctions.to_low_cardinality)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_int8(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_int8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_int8_or_null(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_int8_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_int8_or_default(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_int8_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_int32(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_int32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_uint16(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_uint16)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_float64(row.I64) }), nameof(ClickHouseFunctions.accurate_cast_float64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal32(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal32_or_null(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal32_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal32_or_default(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal32_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal64(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal64_or_null(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal64_or_null)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.accurate_cast_decimal64_or_default(row.Dec, 2) }), nameof(ClickHouseFunctions.accurate_cast_decimal64_or_default)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8<long?>(null) }), nameof(ClickHouseFunctions.to_int8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_string<long?>(null) }), nameof(ClickHouseFunctions.to_string)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32<long?>(null, 2) }), nameof(ClickHouseFunctions.to_decimal32)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpConversionEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpConversionEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var invalidScale = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal32(row.Dec, 10) });
        var capturedScale = 2;
        var nonConstantScale = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_decimal64(row.Dec, capturedScale) });
        var byteLength = (byte)4;
        var invalidFixed = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_fixed_string(row.Text, 0) });
        var capturedLength = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_fixed_string(row.Text, byteLength) });
        var narrowInt8 = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_int8_or_default(row.I64, (short)200) });
        var narrowUInt16 = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uint16_or_default(row.I64, -1) });
        var refused = new (QueryCommand Command, string Message)[]
        {
            (invalidScale, "The to_decimal32 scale must be a compile-time constant in 0..9: the vendor target type is chosen by the scale, so a runtime scale cannot declare the result shape."),
            (nonConstantScale, "The to_decimal64 scale must be a compile-time constant in 0..18: the vendor target type is chosen by the scale, so a runtime scale cannot declare the result shape."),
            (invalidFixed, "The to_fixed_string length must be 1..255: ClickHouse rejects FixedString(0) with ARGUMENT_OUT_OF_BOUND (the size must be positive)."),
            (capturedLength, "The to_fixed_string length must be a compile-time constant: ClickHouse rejects a column or parameter in that position with ILLEGAL_COLUMN."),
            (narrowInt8, "The to_int8_or_default default must fit the vendor Int8 target (-128..127): a constant outside that range would be narrowed by the server before it becomes the default."),
            (narrowUInt16, "The to_uint16_or_default default must fit the vendor UInt16 target (0..65535): a constant outside that range would be narrowed by the server before it becomes the default."),
        };
        foreach (var (command, message) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpConversionEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpConversionEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage).And.Be(message);
        }

        foreach (var command in new QueryCommand[] { invalidScale, invalidFixed })
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var providerBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            providerBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            using var provider = providerBuild.CreateColumnVisitor(typeof(TypedOpConversionEntity), 0, true);
            var providerAct = () => IrSqlCompiler.TryEmit(provider, root, predicate: false);
            providerAct.Should().Throw<NotSupportedException>();
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpConversionEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The to_int8 function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseReinterpretFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uint8(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_uint8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uint16(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_uint16)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uint32(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_uint32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uint64(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_uint64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_int8(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_int8)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_int16(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_int16)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_int32(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_int32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_int64(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_int64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_float32(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_float32)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_float64(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_float64)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_date(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_date)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_date_time(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_date_time)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_string(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_string)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_fixed_string(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_fixed_string)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uuid(row.I64) }), nameof(ClickHouseFunctions.reinterpret_as_uuid)),
            (ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_uint16<long?>(null) }), nameof(ClickHouseFunctions.reinterpret_as_uint16)),
        };
        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpConversionEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpConversionEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = (long?)42;
        var captured = ctx.From<TypedOpConversionEntity>().Select(row => new { V = SqlFunctions.ClickHouse.reinterpret_as_int32(value) });
        var capturedRoot = Prepare(captured).Roots.Projection![0].Expression!;
        var capturedEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, captured)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                capturedEmitted++;
        }))
        {
            var directBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var direct = RenderWith(directBuild, capturedRoot, predicate: false, ir: true, typeof(TypedOpConversionEntity));
            var legacyBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
            var legacy = RenderWith(legacyBuild, capturedRoot, predicate: false, ir: false, typeof(TypedOpConversionEntity));
            capturedEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().ContainSingle();
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpConversionEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpConversionEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The reinterpret_as_uint8 function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseStringExtraFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.lower_utf8(row.Text) }), nameof(ClickHouseFunctions.lower_utf8)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.upper_utf8(row.Text) }), nameof(ClickHouseFunctions.upper_utf8)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.trim_left(row.Text) }), nameof(ClickHouseFunctions.trim_left)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.trim_left(row.Text, "x") }), nameof(ClickHouseFunctions.trim_left)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.trim_left(row.Text, null) }), nameof(ClickHouseFunctions.trim_left)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.trim_right(row.Text) }), nameof(ClickHouseFunctions.trim_right)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.trim_both(row.Text) }), nameof(ClickHouseFunctions.trim_both)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.replace_regexp_one(row.Text, "a", "b") }), nameof(ClickHouseFunctions.replace_regexp_one)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.replace_regexp_all(row.Text, "a", "b") }), nameof(ClickHouseFunctions.replace_regexp_all)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.match(row.Text, "a") }), nameof(ClickHouseFunctions.match)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract(row.Text, "a") }), nameof(ClickHouseFunctions.extract)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_all(row.Text, "a") }), nameof(ClickHouseFunctions.extract_all)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.split_by_string(",", row.Text) }), nameof(ClickHouseFunctions.split_by_string)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.split_by_regexp("[']", row.Text) }), nameof(ClickHouseFunctions.split_by_regexp)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.split_by_whitespace(row.Text) }), nameof(ClickHouseFunctions.split_by_whitespace)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.format_date_time(row.Datetime, "%Y-%m-%d") }), nameof(ClickHouseFunctions.format_date_time)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.format_date_time(row.Datetime, "%Y", "UTC") }), nameof(ClickHouseFunctions.format_date_time)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.format_date_time(row.Datetime, "%Y", null) }), nameof(ClickHouseFunctions.format_date_time)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.parse_date_time(row.Text, "%Y-%m-%d") }), nameof(ClickHouseFunctions.parse_date_time)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.parse_date_time_best_effort(row.Text) }), nameof(ClickHouseFunctions.parse_date_time_best_effort)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.parse_date_time_best_effort(row.Text, "UTC") }), nameof(ClickHouseFunctions.parse_date_time_best_effort)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.parse_date_time_best_effort(row.Text, null) }), nameof(ClickHouseFunctions.parse_date_time_best_effort)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now() }), nameof(ClickHouseFunctions.now)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.today() }), nameof(ClickHouseFunctions.today)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.yesterday() }), nameof(ClickHouseFunctions.yesterday)),
            (ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.lower_utf8(null) }), nameof(ClickHouseFunctions.lower_utf8)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpStringExtraEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpStringExtraEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpStringExtraEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpStringExtraEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = "abc";
        var captured = ctx.From<TypedOpStringExtraEntity>().Select(row => new { V = SqlFunctions.ClickHouse.replace_regexp_one(value, "a", "b") });
        var capturedRoot = Prepare(captured).Roots.Projection![0].Expression!;
        var capturedEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, captured)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                capturedEmitted++;
        }))
        {
            var directBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpStringExtraEntity), false);
            var direct = RenderWith(directBuild, capturedRoot, predicate: false, ir: true, typeof(TypedOpStringExtraEntity));
            var legacyBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpStringExtraEntity), false);
            var legacy = RenderWith(legacyBuild, capturedRoot, predicate: false, ir: false, typeof(TypedOpStringExtraEntity));
            capturedEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().ContainSingle();
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpStringExtraEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpStringExtraEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The lower_utf8 function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseStringFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.overlay(row.Text, "XY", 2) }), nameof(ClickHouseFunctions.overlay)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.overlay(row.Text, "XY", 2, 3) }), nameof(ClickHouseFunctions.overlay)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.overlay(row.Text, "XY", 2, null) }), nameof(ClickHouseFunctions.overlay)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.initcap(row.Text) }), nameof(ClickHouseFunctions.initcap)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.soundex(row.Text) }), nameof(ClickHouseFunctions.soundex)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_encode(row.Text) }), nameof(ClickHouseFunctions.base64_encode)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_decode(row.Text) }), nameof(ClickHouseFunctions.base64_decode)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hex(row.Text) }), nameof(ClickHouseFunctions.hex)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.unhex(row.Text) }), nameof(ClickHouseFunctions.unhex)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.edit_distance(row.Text, "abc") }), nameof(ClickHouseFunctions.edit_distance)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.jaro_similarity(row.Text, "abc") }), nameof(ClickHouseFunctions.jaro_similarity)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.byte_hamming_distance(row.Text, "abc") }), nameof(ClickHouseFunctions.byte_hamming_distance)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.substring_index(row.Text, ".", 2) }), nameof(ClickHouseFunctions.substring_index)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.count_substrings(row.Text, "a") }), nameof(ClickHouseFunctions.count_substrings)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.count_substrings(row.Text, "a", 2) }), nameof(ClickHouseFunctions.count_substrings)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.count_substrings(row.Text, "a", null) }), nameof(ClickHouseFunctions.count_substrings)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_groups(row.Text, "(a)") }), nameof(ClickHouseFunctions.extract_groups)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.normalize_utf8_nfc(row.Text) }), nameof(ClickHouseFunctions.normalize_utf8_nfc)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.normalize_utf8_nfd(row.Text) }), nameof(ClickHouseFunctions.normalize_utf8_nfd)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.normalize_utf8_nfkc(row.Text) }), nameof(ClickHouseFunctions.normalize_utf8_nfkc)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.normalize_utf8_nfkd(row.Text) }), nameof(ClickHouseFunctions.normalize_utf8_nfkd)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.initcap(null) }), nameof(ClickHouseFunctions.initcap)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.normalize_utf8_nfc(null) }), nameof(ClickHouseFunctions.normalize_utf8_nfc)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpStringEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpStringEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = "abc";
        var captured = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.count_substrings(value, "a") }), nameof(ClickHouseFunctions.count_substrings)),
            (ctx.From<TypedOpStringEntity>().Select(row => new { V = SqlFunctions.ClickHouse.overlay(value, "XY", 2, 3) }), nameof(ClickHouseFunctions.overlay)),
        };
        foreach (var (command, method) in captured)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpStringEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpStringEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().NotBeEmpty();
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpStringEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpStringEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The overlay function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseUuidFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_num_to_string(row.Text) }), nameof(ClickHouseFunctions.uuid_num_to_string)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_string_to_num(row.Text) }), nameof(ClickHouseFunctions.uuid_string_to_num)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_to_num(row.Uuid) }), nameof(ClickHouseFunctions.uuid_to_num)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_v7_to_datetime(row.Uuid) }), nameof(ClickHouseFunctions.uuid_v7_to_datetime)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uuid(row.Text) }), nameof(ClickHouseFunctions.to_uuid)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uuid_or_default(row.Text, row.Uuid) }), nameof(ClickHouseFunctions.to_uuid_or_default)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uuid_or_null(row.Text) }), nameof(ClickHouseFunctions.to_uuid_or_null)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ulid_string_to_datetime(row.Text) }), nameof(ClickHouseFunctions.ulid_string_to_datetime)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.generate_snowflake_id() }), nameof(ClickHouseFunctions.generate_snowflake_id)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_time_to_snowflake_id(row.At) }), nameof(ClickHouseFunctions.date_time_to_snowflake_id)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_time64_to_snowflake_id(row.At) }), nameof(ClickHouseFunctions.date_time64_to_snowflake_id)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_time_to_uuid_v7(row.At) }), nameof(ClickHouseFunctions.date_time_to_uuid_v7)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.snowflake_id_to_date_time(row.U64) }), nameof(ClickHouseFunctions.snowflake_id_to_date_time)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.snowflake_id_to_date_time64(row.U64) }), nameof(ClickHouseFunctions.snowflake_id_to_date_time64)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_num_to_string((string?)null) }), nameof(ClickHouseFunctions.uuid_num_to_string)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_time_to_snowflake_id((DateTime?)null) }), nameof(ClickHouseFunctions.date_time_to_snowflake_id)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.snowflake_id_to_date_time((ulong?)null) }), nameof(ClickHouseFunctions.snowflake_id_to_date_time)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpUuidEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpUuidEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpUuidEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpUuidEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = "61f0c404-5cb3-11e7-907b-a6006ad3dba0";
        var fallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var numeric = "61F0C4045CB311E7907BA6006AD3DBA0";
        var captured = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_uuid_or_default(value, fallback) }), nameof(ClickHouseFunctions.to_uuid_or_default)),
            (ctx.From<TypedOpUuidEntity>().Select(row => new { V = SqlFunctions.ClickHouse.uuid_num_to_string(numeric) }), nameof(ClickHouseFunctions.uuid_num_to_string)),
        };
        foreach (var (command, method) in captured)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpUuidEntity), false);
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpUuidEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpUuidEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpUuidEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().NotBeEmpty();
        }

        var guardCommand = commands[1].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpUuidEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpUuidEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The uuid_string_to_num function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseEncodingFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bin(row.U64) }), nameof(ClickHouseFunctions.bin)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.unbin(row.Bits) }), nameof(ClickHouseFunctions.unbin)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base32_encode(row.Text) }), nameof(ClickHouseFunctions.base32_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base32_decode(row.Text) }), nameof(ClickHouseFunctions.base32_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base58_encode(row.Text) }), nameof(ClickHouseFunctions.base58_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base58_decode(row.Text) }), nameof(ClickHouseFunctions.base58_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_url_encode(row.Text) }), nameof(ClickHouseFunctions.base64_url_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_url_decode(row.Text) }), nameof(ClickHouseFunctions.base64_url_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits) }), nameof(ClickHouseFunctions.bech32_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits, 0) }), nameof(ClickHouseFunctions.bech32_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits, 2) }), nameof(ClickHouseFunctions.bech32_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits, null) }), nameof(ClickHouseFunctions.bech32_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_decode(row.TextNonNull) }), nameof(ClickHouseFunctions.bech32_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bitmask_to_array(row.U64) }), nameof(ClickHouseFunctions.bitmask_to_array)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bitmask_to_list(row.U64) }), nameof(ClickHouseFunctions.bitmask_to_list)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_positions_to_array(row.U64) }), nameof(ClickHouseFunctions.bit_positions_to_array)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_encode(row.U64) }), nameof(ClickHouseFunctions.sqid_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_encode(row.U64, row.U64) }), nameof(ClickHouseFunctions.sqid_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_encode(1UL, 2UL, 3UL) }), nameof(ClickHouseFunctions.sqid_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_decode(row.TextNonNull) }), nameof(ClickHouseFunctions.sqid_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hilbert_encode(row.U64) }), nameof(ClickHouseFunctions.hilbert_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hilbert_encode(row.U64, row.U64) }), nameof(ClickHouseFunctions.hilbert_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hilbert_decode(row.U64) }), nameof(ClickHouseFunctions.hilbert_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.morton_encode(row.U64, row.U64) }), nameof(ClickHouseFunctions.morton_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.morton_decode(row.U64) }), nameof(ClickHouseFunctions.morton_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hex(row.Text) }), nameof(ClickHouseFunctions.hex)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.unhex(row.Text) }), nameof(ClickHouseFunctions.unhex)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_encode(row.Text) }), nameof(ClickHouseFunctions.base64_encode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base64_decode(row.Text) }), nameof(ClickHouseFunctions.base64_decode)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpEncodingEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpEncodingEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = "abc";
        var hrp = "bc";
        var captured = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.base32_decode(value) }), nameof(ClickHouseFunctions.base32_decode)),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(hrp, value, 0) }), nameof(ClickHouseFunctions.bech32_encode)),
        };
        foreach (var (command, method) in captured)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpEncodingEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpEncodingEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().NotBeEmpty();
        }

        var capturedValues = new ulong[] { 1, 2, 3 };
        var refused = new (QueryCommand Command, string Message)[]
        {
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_encode() }),
                "The sqid_encode function requires at least one value: ClickHouse rejects sqidEncode() with NUMBER_OF_ARGUMENTS_DOESNT_MATCH, so the empty call has no result to declare."),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqid_encode(capturedValues) }),
                "The array arguments must be inline expressions, not a captured array."),
            (ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits, 32) }),
                "The bech32_encode witness version must be a compile-time constant in 0..31: 0 selects Bech32 and 1..31 select Bech32m."),
        };
        var witness = 2;
        var refusedWitness = ctx.From<TypedOpEncodingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bech32_encode(row.Text, row.Bits, witness) });
        foreach (var (command, message) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEncodingEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEncodingEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage).And.Be(message);
        }
        {
            var root = Prepare(refusedWitness).Roots.Projection![0].Expression!;
            string? legacyMessage = null;
            var legacyBuild = CreateBuild(refusedWitness) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEncodingEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }
            var directBuild = CreateBuild(refusedWitness) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEncodingEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage)
                .And.Be("The bech32_encode witness version must be a compile-time constant in 0..31: 0 selects Bech32 and 1..31 select Bech32m.");
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEncodingEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEncodingEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The bin function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseDateTimeFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var origin = new DateTime(2024, 1, 1);
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.make_date(2024, 2, 29) }), nameof(ClickHouseFunctions.make_date)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.make_date(2024, 60) }), nameof(ClickHouseFunctions.make_date)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.make_date32(2024, 2, 29) }), nameof(ClickHouseFunctions.make_date32)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.make_date_time(2024, 1, 2, 3, 4, 5) }), nameof(ClickHouseFunctions.make_date_time)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now64() }), nameof(ClickHouseFunctions.now64)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now64(6) }), nameof(ClickHouseFunctions.now64)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now_in_block() }), nameof(ClickHouseFunctions.now_in_block)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_slot(row.Value) }), nameof(ClickHouseFunctions.time_slot)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_slot(row.NullableValue) }), nameof(ClickHouseFunctions.time_slot)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_slots(row.Value, 1800) }), nameof(ClickHouseFunctions.time_slots)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.time_slots(row.Value, row.Duration) }), nameof(ClickHouseFunctions.time_slots)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_fifteen_minutes(row.Value) }), nameof(ClickHouseFunctions.to_start_of_fifteen_minutes)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_five_minutes(row.Value) }), nameof(ClickHouseFunctions.to_start_of_five_minutes)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_ten_minutes(row.Value) }), nameof(ClickHouseFunctions.to_start_of_ten_minutes)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_interval(row.Value, 15, "minute") }), nameof(ClickHouseFunctions.to_start_of_interval)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_interval(row.Value, 1, "WEEK", origin) }), nameof(ClickHouseFunctions.to_start_of_interval)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_iso_year(row.Value) }), nameof(ClickHouseFunctions.to_iso_year)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_week(row.Value) }), nameof(ClickHouseFunctions.to_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_week(row.Value, 3) }), nameof(ClickHouseFunctions.to_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_week(row.Value, row.Mode) }), nameof(ClickHouseFunctions.to_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_year_week(row.Value) }), nameof(ClickHouseFunctions.to_year_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_year_week(row.Value, 3) }), nameof(ClickHouseFunctions.to_year_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_last_day_of_week(row.Value) }), nameof(ClickHouseFunctions.to_last_day_of_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_last_day_of_week(row.Value, 1) }), nameof(ClickHouseFunctions.to_last_day_of_week)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_days_in_month(row.Value) }), nameof(ClickHouseFunctions.to_days_in_month)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_modified_julian_day(row.DateText) }), nameof(ClickHouseFunctions.to_modified_julian_day)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_modified_julian_day((string?)null) }), nameof(ClickHouseFunctions.to_modified_julian_day)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.age("year", row.Value, row.Value) }), nameof(ClickHouseFunctions.age)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.age("day", row.NullableValue, row.Value) }), nameof(ClickHouseFunctions.age)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_name("month", row.Value) }), nameof(ClickHouseFunctions.date_name)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.date_name("day", row.NullableValue) }), nameof(ClickHouseFunctions.date_name)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.server_timezone() }), nameof(ClickHouseFunctions.server_timezone)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.timezone_of(row.Value) }), nameof(ClickHouseFunctions.timezone_of)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.timezone_offset(row.Value) }), nameof(ClickHouseFunctions.timezone_offset)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_time(row.Value) }), nameof(ClickHouseFunctions.to_time)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.timestamp(row.DateText) }), nameof(ClickHouseFunctions.timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.timestamp(row.DateText, "12:00:00.11") }), nameof(ClickHouseFunctions.timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.timestamp((string?)null) }), nameof(ClickHouseFunctions.timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp(1704164645) }), nameof(ClickHouseFunctions.from_unix_timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp(1704164645, "%Y-%m-%d") }), nameof(ClickHouseFunctions.from_unix_timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp(1704164645, "%Y-%m-%d", "UTC") }), nameof(ClickHouseFunctions.from_unix_timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp(1704164645, "%Y-%m-%d", null) }), nameof(ClickHouseFunctions.from_unix_timestamp)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp64_milli(1704164645123) }), nameof(ClickHouseFunctions.from_unix_timestamp64_milli)),
            (ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.from_unix_timestamp64_micro(1704164645123456) }), nameof(ClickHouseFunctions.from_unix_timestamp64_micro)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpDateTimeEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpDateTimeEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var invalidScale = ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now64(9) });
        var invalidScaleRoot = Prepare(invalidScale).Roots.Projection![0].Expression!;
        var invalidScaleBuild = CreateBuild(invalidScale) with { Dialect = ClickHouseDialect.Instance };
        invalidScaleBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var invalidScaleVisitor = invalidScaleBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var invalidScaleAct = () => IrSqlCompiler.TryEmit(invalidScaleVisitor, invalidScaleRoot, predicate: false);
        invalidScaleAct.Should().Throw<NotSupportedException>()
            .WithMessage("The now64 function is refused for scale 9: the scale must be 0..7, because scale 8/9 carries sub-100 ns digits that System.DateTime cannot represent (100 ns tick resolution).");

        var invalidScaleProviderBuild = CreateBuild(invalidScale) with { Dialect = PostgresDialect.Instance };
        invalidScaleProviderBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var invalidScaleProvider = invalidScaleProviderBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var invalidScaleProviderAct = () => IrSqlCompiler.TryEmit(invalidScaleProvider, invalidScaleRoot, predicate: false);
        invalidScaleProviderAct.Should().Throw<NotSupportedException>()
            .WithMessage("The now64 function is refused for scale 9: the scale must be 0..7, because scale 8/9 carries sub-100 ns digits that System.DateTime cannot represent (100 ns tick resolution).");

        var capturedScale = 6;
        var nonConstantScale = ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.now64(capturedScale) });
        var nonConstantScaleRoot = Prepare(nonConstantScale).Roots.Projection![0].Expression!;
        var nonConstantScaleBuild = CreateBuild(nonConstantScale) with { Dialect = ClickHouseDialect.Instance };
        nonConstantScaleBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var nonConstantScaleVisitor = nonConstantScaleBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var nonConstantScaleAct = () => IrSqlCompiler.TryEmit(nonConstantScaleVisitor, nonConstantScaleRoot, predicate: false);
        nonConstantScaleAct.Should().Throw<NotSupportedException>()
            .WithMessage("The now64 scale must be a compile-time constant so the result precision is known: a DateTime64(8)/DateTime64(9) result carries sub-100 ns digits System.DateTime cannot represent.");

        var invalidUnit = ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_interval(row.Value, 1, "fortnight") });
        var invalidUnitRoot = Prepare(invalidUnit).Roots.Projection![0].Expression!;
        var invalidUnitBuild = CreateBuild(invalidUnit) with { Dialect = ClickHouseDialect.Instance };
        invalidUnitBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var invalidUnitVisitor = invalidUnitBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var invalidUnitAct = () => IrSqlCompiler.TryEmit(invalidUnitVisitor, invalidUnitRoot, predicate: false);
        invalidUnitAct.Should().Throw<NotSupportedException>()
            .WithMessage("The to_start_of_interval unit must be a compile-time string literal naming second, minute, hour, day, week, month, quarter or year; ClickHouse rejects sub-second units for a DateTime argument.");

        var capturedUnitText = "day";
        var capturedUnit = ctx.From<TypedOpDateTimeEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_interval(row.Value, 1, capturedUnitText) });
        var capturedUnitRoot = Prepare(capturedUnit).Roots.Projection![0].Expression!;
        var capturedUnitBuild = CreateBuild(capturedUnit) with { Dialect = ClickHouseDialect.Instance };
        capturedUnitBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var capturedUnitVisitor = capturedUnitBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var capturedUnitAct = () => IrSqlCompiler.TryEmit(capturedUnitVisitor, capturedUnitRoot, predicate: false);
        capturedUnitAct.Should().Throw<NotSupportedException>()
            .WithMessage("The to_start_of_interval unit must be a compile-time string literal naming second, minute, hour, day, week, month, quarter or year; ClickHouse rejects sub-second units for a DateTime argument.");

        var guardCommand = commands[17].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpDateTimeEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpDateTimeEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The to_week function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseRoundingFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var bounds = new[] { 1.0, 5.0, 10.0 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_age(row.Age) }), nameof(ClickHouseFunctions.round_age)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_age(row.NullableAge) }), nameof(ClickHouseFunctions.round_age)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_bankers(row.Value) }), nameof(ClickHouseFunctions.round_bankers)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_bankers(row.Value, 2) }), nameof(ClickHouseFunctions.round_bankers)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_bankers(row.Age, -1) }), nameof(ClickHouseFunctions.round_bankers)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_bankers(row.NullableValue, 2) }), nameof(ClickHouseFunctions.round_bankers)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_down(row.Value, bounds) }), nameof(ClickHouseFunctions.round_down)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_down(row.Value, new[] { 1.0, 5.0 }) }), nameof(ClickHouseFunctions.round_down)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_down(row.Value, 1.0, 5.0, 10.0) }), nameof(ClickHouseFunctions.round_down)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_down(row.Value, row.Buffers) }), nameof(ClickHouseFunctions.round_down)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_down(null, bounds) }), nameof(ClickHouseFunctions.round_down)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_duration(row.Age) }), nameof(ClickHouseFunctions.round_duration)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_to_exp2(row.Age) }), nameof(ClickHouseFunctions.round_to_exp2)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_to_exp2(row.Value) }), nameof(ClickHouseFunctions.round_to_exp2)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_age(null) }), nameof(ClickHouseFunctions.round_age)),
            (ctx.From<TypedOpRoundingEntity>().Select(row => new { V = SqlFunctions.ClickHouse.round_bankers((double?)null) }), nameof(ClickHouseFunctions.round_bankers)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpRoundingEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpRoundingEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpRoundingEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpRoundingEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpRoundingEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpRoundingEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The round_age function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseNumericFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.log2(row.Double) }), nameof(ClickHouseFunctions.log2)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.log2(row.NullableDouble) }), nameof(ClickHouseFunctions.log2)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cbrt(row.Double) }), nameof(ClickHouseFunctions.cbrt)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.exp2(row.Double) }), nameof(ClickHouseFunctions.exp2)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.exp10(row.Double) }), nameof(ClickHouseFunctions.exp10)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.erf(row.Double) }), nameof(ClickHouseFunctions.erf)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.erfc(row.Double) }), nameof(ClickHouseFunctions.erfc)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.lgamma(row.Double) }), nameof(ClickHouseFunctions.lgamma)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.tgamma(row.Double) }), nameof(ClickHouseFunctions.tgamma)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.gcd(row.Integer, 12L) }), nameof(ClickHouseFunctions.gcd)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.lcm(row.Integer, 6L) }), nameof(ClickHouseFunctions.lcm)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_finite(row.Double) }), nameof(ClickHouseFunctions.is_finite)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_finite((double?)null) }), nameof(ClickHouseFunctions.is_finite)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_infinite(row.Double) }), nameof(ClickHouseFunctions.is_infinite)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_nan(row.Double) }), nameof(ClickHouseFunctions.is_nan)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hypot(row.Double, 4.0) }), nameof(ClickHouseFunctions.hypot)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hypot(row.NullableDouble, null) }), nameof(ClickHouseFunctions.hypot)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_div(row.Integer, 2L) }), nameof(ClickHouseFunctions.int_div)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_div(row.NullableInteger, null) }), nameof(ClickHouseFunctions.int_div)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_exp2(row.Integer) }), nameof(ClickHouseFunctions.int_exp2)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_exp10(row.Integer) }), nameof(ClickHouseFunctions.int_exp10)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sigmoid(row.Double) }), nameof(ClickHouseFunctions.sigmoid)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqr(row.Double) }), nameof(ClickHouseFunctions.sqr)),
            (ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sqr((double?)null) }), nameof(ClickHouseFunctions.sqr)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpNumericEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpNumericEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        double value = 2.0;
        var captured = ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.erf(value) });
        var capturedRoot = Prepare(captured).Roots.Projection![0].Expression!;
        var capturedEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, captured)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                capturedEmitted++;
        }))
        {
            var directBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var direct = RenderWith(directBuild, capturedRoot, predicate: false, ir: true, typeof(TypedOpNumericEntity));
            var legacyBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var legacy = RenderWith(legacyBuild, capturedRoot, predicate: false, ir: false, typeof(TypedOpNumericEntity));
            capturedEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().ContainSingle();
        }

        var postgresErf = ctx.From<TypedOpNumericEntity>().Select(row => new { V = SqlFunctions.ClickHouse.erf(row.Double) });
        var postgresRoot = Prepare(postgresErf).Roots.Projection![0].Expression!;
        var postgresEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, postgresErf)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                postgresEmitted++;
        }))
        {
            var directBuild = CreateBuild(postgresErf) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var direct = RenderWith(directBuild, postgresRoot, predicate: false, ir: true, typeof(TypedOpNumericEntity));
            var legacyBuild = CreateBuild(postgresErf) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
            var legacy = RenderWith(legacyBuild, postgresRoot, predicate: false, ir: false, typeof(TypedOpNumericEntity));
            postgresEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[9].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpNumericEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpNumericEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The gcd function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseHashFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.md5(row.Text) }), nameof(ClickHouseFunctions.md5)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha1(row.Text) }), nameof(ClickHouseFunctions.sha1)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha256(row.Text) }), nameof(ClickHouseFunctions.sha256)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha512(row.Text) }), nameof(ClickHouseFunctions.sha512)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.xx_hash32(row.Text) }), nameof(ClickHouseFunctions.xx_hash32)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.xx_hash64(row.Text) }), nameof(ClickHouseFunctions.xx_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.xxh3(row.Text) }), nameof(ClickHouseFunctions.xxh3)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.city_hash64(row.Text) }), nameof(ClickHouseFunctions.city_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sip_hash64(row.Text) }), nameof(ClickHouseFunctions.sip_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sip_hash128(row.Text) }), nameof(ClickHouseFunctions.sip_hash128)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.murmur_hash2_32(row.Text) }), nameof(ClickHouseFunctions.murmur_hash2_32)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.murmur_hash2_64(row.Text) }), nameof(ClickHouseFunctions.murmur_hash2_64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.murmur_hash3_32(row.Text) }), nameof(ClickHouseFunctions.murmur_hash3_32)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.murmur_hash3_64(row.Text) }), nameof(ClickHouseFunctions.murmur_hash3_64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.murmur_hash3_128(row.Text) }), nameof(ClickHouseFunctions.murmur_hash3_128)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha224(row.Text) }), nameof(ClickHouseFunctions.sha224)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha384(row.Text) }), nameof(ClickHouseFunctions.sha384)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha512_256(row.Text) }), nameof(ClickHouseFunctions.sha512_256)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.blake3(row.Text) }), nameof(ClickHouseFunctions.blake3)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.md4(row.Text) }), nameof(ClickHouseFunctions.md4)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ripemd160(row.Text) }), nameof(ClickHouseFunctions.ripemd160)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.keccak256(row.Text) }), nameof(ClickHouseFunctions.keccak256)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.farm_hash64(row.Text) }), nameof(ClickHouseFunctions.farm_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.metro_hash64(row.Text) }), nameof(ClickHouseFunctions.metro_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.java_hash(row.Text) }), nameof(ClickHouseFunctions.java_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.hive_hash(row.Text) }), nameof(ClickHouseFunctions.hive_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.half_md5(row.Text) }), nameof(ClickHouseFunctions.half_md5)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.url_hash(row.Url) }), nameof(ClickHouseFunctions.url_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.url_hash(row.Url, 1) }), nameof(ClickHouseFunctions.url_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.wy_hash64(row.Text) }), nameof(ClickHouseFunctions.wy_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_hash32(row.Number) }), nameof(ClickHouseFunctions.int_hash32)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.int_hash64(row.Number) }), nameof(ClickHouseFunctions.int_hash64)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_min_hash(row.Text) }), nameof(ClickHouseFunctions.ngram_min_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_min_hash(row.Text, null) }), nameof(ClickHouseFunctions.ngram_min_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_min_hash(row.Text, 2) }), nameof(ClickHouseFunctions.ngram_min_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_min_hash_arg(row.Text) }), nameof(ClickHouseFunctions.ngram_min_hash_arg)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_min_hash_arg(row.Text, 2) }), nameof(ClickHouseFunctions.ngram_min_hash_arg)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_sim_hash(row.Text) }), nameof(ClickHouseFunctions.ngram_sim_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_sim_hash(row.Text, 2) }), nameof(ClickHouseFunctions.ngram_sim_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_min_hash(row.Text) }), nameof(ClickHouseFunctions.word_shingle_min_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_min_hash(row.Text, 3) }), nameof(ClickHouseFunctions.word_shingle_min_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_min_hash_arg(row.Text) }), nameof(ClickHouseFunctions.word_shingle_min_hash_arg)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_min_hash_arg(row.Text, 3) }), nameof(ClickHouseFunctions.word_shingle_min_hash_arg)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_sim_hash(row.Text) }), nameof(ClickHouseFunctions.word_shingle_sim_hash)),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_sim_hash(row.Text, 3) }), nameof(ClickHouseFunctions.word_shingle_sim_hash)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpHashEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpHashEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var value = "abc";
        var captured = ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.sha224(value) });
        var capturedRoot = Prepare(captured).Roots.Projection![0].Expression!;
        var capturedEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, captured)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                capturedEmitted++;
        }))
        {
            var directBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            var direct = RenderWith(directBuild, capturedRoot, predicate: false, ir: true, typeof(TypedOpHashEntity));
            var legacyBuild = CreateBuild(captured) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            var legacy = RenderWith(legacyBuild, capturedRoot, predicate: false, ir: false, typeof(TypedOpHashEntity));
            capturedEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().ContainSingle();
        }

        var refused = new (QueryCommand Command, string Message)[]
        {
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ngram_sim_hash_arg(row.Text, 3) }),
                "The ngram_sim_hash_arg function is refused: ClickHouse has no ngramSimHashArg function — ngramSimHash is a single UInt64 aggregate hash and ngramMinHashArg is the only arg-returning n-gram function. The name is absent from system.functions on 25.8.33.6 and from the vendor hash-function reference, and fails with UNKNOWN_FUNCTION."),
            (ctx.From<TypedOpHashEntity>().Select(row => new { V = SqlFunctions.ClickHouse.word_shingle_sim_hash_arg(row.Text, 3) }),
                "The word_shingle_sim_hash_arg function is refused: ClickHouse has no wordShingleSimHashArg function — wordShingleSimHash is a single UInt64 aggregate hash and wordShingleMinHashArg is the only arg-returning word-shingle function. The name is absent from system.functions on 25.8.33.6 and from the vendor hash-function reference, and fails with UNKNOWN_FUNCTION."),
        };
        foreach (var (command, message) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpHashEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpHashEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage).And.Be(message);
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpHashEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpHashEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The md5 function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseUrlIpFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.domain(row.Text) }), nameof(ClickHouseFunctions.domain)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.protocol(row.Text) }), nameof(ClickHouseFunctions.protocol)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.path(row.Text) }), nameof(ClickHouseFunctions.path)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.query_string(row.Text) }), nameof(ClickHouseFunctions.query_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.fragment(row.Text) }), nameof(ClickHouseFunctions.fragment)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.port(row.Text) }), nameof(ClickHouseFunctions.port)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.port(row.Text, 443) }), nameof(ClickHouseFunctions.port)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_url_parameter(row.Text, "a") }), nameof(ClickHouseFunctions.cut_url_parameter)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.top_level_domain(row.Text) }), nameof(ClickHouseFunctions.top_level_domain)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.encode_url_component(row.Text) }), nameof(ClickHouseFunctions.encode_url_component)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.decode_url_component(row.Text) }), nameof(ClickHouseFunctions.decode_url_component)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.encode_url_form_component(row.Text) }), nameof(ClickHouseFunctions.encode_url_form_component)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.decode_url_form_component(row.Text) }), nameof(ClickHouseFunctions.decode_url_form_component)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.domain_without_www(row.Text) }), nameof(ClickHouseFunctions.domain_without_www)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.first_significant_subdomain(row.Text) }), nameof(ClickHouseFunctions.first_significant_subdomain)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.first_significant_subdomain_custom(row.Text, "public_suffix_list") }), nameof(ClickHouseFunctions.first_significant_subdomain_custom)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.path_full(row.Text) }), nameof(ClickHouseFunctions.path_full)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.query_string_and_fragment(row.Text) }), nameof(ClickHouseFunctions.query_string_and_fragment)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_www(row.Text) }), nameof(ClickHouseFunctions.cut_www)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_query_string(row.Text) }), nameof(ClickHouseFunctions.cut_query_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_fragment(row.Text) }), nameof(ClickHouseFunctions.cut_fragment)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_query_string_and_fragment(row.Text) }), nameof(ClickHouseFunctions.cut_query_string_and_fragment)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_to_first_significant_subdomain(row.Text) }), nameof(ClickHouseFunctions.cut_to_first_significant_subdomain)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_to_first_significant_subdomain_with_www(row.Text) }), nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_with_www)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_to_first_significant_subdomain_custom(row.Text, "public_suffix_list") }), nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_custom)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_to_first_significant_subdomain_custom_with_www(row.Text, "public_suffix_list") }), nameof(ClickHouseFunctions.cut_to_first_significant_subdomain_custom_with_www)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.url_hierarchy(row.TextNonNull) }), nameof(ClickHouseFunctions.url_hierarchy)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.url_path_hierarchy(row.TextNonNull) }), nameof(ClickHouseFunctions.url_path_hierarchy)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_url_parameter(row.Text, "a") }), nameof(ClickHouseFunctions.extract_url_parameter)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.extract_url_parameter_names(row.TextNonNull) }), nameof(ClickHouseFunctions.extract_url_parameter_names)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_num_to_string(row.U32) }), nameof(ClickHouseFunctions.ipv4_num_to_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_num_to_string_class_c(row.U32) }), nameof(ClickHouseFunctions.ipv4_num_to_string_class_c)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_string_to_num(row.Text) }), nameof(ClickHouseFunctions.ipv4_string_to_num)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_string_to_num_or_default(row.Text) }), nameof(ClickHouseFunctions.ipv4_string_to_num_or_default)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_string_to_num_or_null(row.Text) }), nameof(ClickHouseFunctions.ipv4_string_to_num_or_null)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv6_num_to_string(row.Text) }), nameof(ClickHouseFunctions.ipv6_num_to_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv6_string_to_num(row.Text) }), nameof(ClickHouseFunctions.ipv6_string_to_num)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv6_string_to_num_or_default(row.Text) }), nameof(ClickHouseFunctions.ipv6_string_to_num_or_default)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv6_string_to_num_or_null(row.Text) }), nameof(ClickHouseFunctions.ipv6_string_to_num_or_null)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_ipv6(row.Text, 6, 1) }), nameof(ClickHouseFunctions.cut_ipv6)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_ipv4_string(row.Text) }), nameof(ClickHouseFunctions.is_ipv4_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_ipv6_string(row.Text) }), nameof(ClickHouseFunctions.is_ipv6_string)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.is_ip_address_in_range(row.Text, "1.2.3.0/24") }), nameof(ClickHouseFunctions.is_ip_address_in_range)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_ipv4(row.Text) }), nameof(ClickHouseFunctions.to_ipv4)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_ipv4(row.U32) }), nameof(ClickHouseFunctions.to_ipv4)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_ipv6(row.Text) }), nameof(ClickHouseFunctions.to_ipv6)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_to_ipv6(row.Address) }), nameof(ClickHouseFunctions.ipv4_to_ipv6)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_cidr_to_range(row.Address, 24) }), nameof(ClickHouseFunctions.ipv4_cidr_to_range)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv6_cidr_to_range(row.Address6, 48) }), nameof(ClickHouseFunctions.ipv6_cidr_to_range)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpUrlIpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpUrlIpEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpUrlIpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpUrlIpEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var address = "1.2.3.4";
        var url = "https://example.com/a?b=1";
        var hex = "20010DB8000000000000000000000001";
        var captured = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.domain(url) }), nameof(ClickHouseFunctions.domain)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.ipv4_cidr_to_range(address, 24) }), nameof(ClickHouseFunctions.ipv4_cidr_to_range)),
            (ctx.From<TypedOpUrlIpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.cut_ipv6(hex, 6, 1) }), nameof(ClickHouseFunctions.cut_ipv6)),
        };
        foreach (var (command, method) in captured)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpUrlIpEntity), false);
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpUrlIpEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpUrlIpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpUrlIpEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().NotBeEmpty();
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpUrlIpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpUrlIpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The domain function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseBitFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_and(row.U64, row.U64) }), nameof(ClickHouseFunctions.bit_and)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_or(row.U32, row.U32) }), nameof(ClickHouseFunctions.bit_or)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_xor(row.U64, row.U64) }), nameof(ClickHouseFunctions.bit_xor)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_not(row.U8) }), nameof(ClickHouseFunctions.bit_not)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_not(row.U16) }), nameof(ClickHouseFunctions.bit_not)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_not(row.U32) }), nameof(ClickHouseFunctions.bit_not)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_not(row.U64) }), nameof(ClickHouseFunctions.bit_not)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_shift_left(row.U8, 1) }), nameof(ClickHouseFunctions.bit_shift_left)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_shift_left(row.U16, 2) }), nameof(ClickHouseFunctions.bit_shift_left)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_shift_right(row.U32, 3) }), nameof(ClickHouseFunctions.bit_shift_right)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_rotate_left(row.U64, 4) }), nameof(ClickHouseFunctions.bit_rotate_left)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_rotate_right(row.U16, 5) }), nameof(ClickHouseFunctions.bit_rotate_right)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_count(row.U8) }), nameof(ClickHouseFunctions.bit_count)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test(row.U8, 3) }), nameof(ClickHouseFunctions.bit_test)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test_all(row.U64, 0, 63) }), nameof(ClickHouseFunctions.bit_test_all)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test_any(row.U16, 1, 15) }), nameof(ClickHouseFunctions.bit_test_any)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_hamming_distance(row.U32, row.U32) }), nameof(ClickHouseFunctions.bit_hamming_distance)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_hamming_distance(row.Text, row.Text) }), nameof(ClickHouseFunctions.bit_hamming_distance)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_and(row.U8, row.U8) }), nameof(ClickHouseFunctions.bit_and)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_count(row.U16) }), nameof(ClickHouseFunctions.bit_count)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_and(row.U64, null) }), nameof(ClickHouseFunctions.bit_and)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpBitEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpBitEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        byte shift = 3;
        byte position = 5;
        var captured = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_shift_left(row.U8, shift) }), nameof(ClickHouseFunctions.bit_shift_left)),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test(row.U8, position) }), nameof(ClickHouseFunctions.bit_test)),
        };
        foreach (var (command, method) in captured)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpBitEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpBitEntity));
            emitted.Should().Be(1, method);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
            direct.Parameters.Should().ContainSingle();
        }

        var postgresCommand = ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_count(row.U8) });
        var postgresRoot = Prepare(postgresCommand).Roots.Projection![0].Expression!;
        var postgresEmitted = 0;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, postgresCommand)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                postgresEmitted++;
        }))
        {
            var directBuild = CreateBuild(postgresCommand) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var direct = RenderWith(directBuild, postgresRoot, predicate: false, ir: true, typeof(TypedOpBitEntity));
            var legacyBuild = CreateBuild(postgresCommand) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            var legacy = RenderWith(legacyBuild, postgresRoot, predicate: false, ir: false, typeof(TypedOpBitEntity));
            postgresEmitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        byte[] capturedPositions = [0, 2];
        var refused = new (QueryCommand Command, string Message)[]
        {
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test_all(row.U8, new byte[] { }) }),
                "The bit_test_all function requires at least one bit position: ClickHouse rejects the value-only call with TOO_FEW_ARGUMENTS_FOR_FUNCTION."),
            (ctx.From<TypedOpBitEntity>().Select(row => new { V = SqlFunctions.ClickHouse.bit_test_any(row.U8, capturedPositions) }),
                "The bit_test_any bit positions must be inline constants, not a captured array."),
        };
        foreach (var (command, message) in refused)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpBitEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpBitEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage).And.Be(message);
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpBitEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpBitEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The bit_and function is not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseDateConversionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var dialect = NextORM.ClickHouse.ClickHouseDialect.Instance;
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_date(row.Created) }), nameof(ClickHouseFunctions.to_date)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_date_time(row.Name) }), nameof(ClickHouseFunctions.to_date_time)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_date32(row.Name) }), nameof(ClickHouseFunctions.to_date32)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_year(row.Created) }), nameof(ClickHouseFunctions.to_year)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_quarter(row.Created) }), nameof(ClickHouseFunctions.to_quarter)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_month(row.Created) }), nameof(ClickHouseFunctions.to_month)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_day_of_month(row.Created) }), nameof(ClickHouseFunctions.to_day_of_month)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_day_of_week(row.Created) }), nameof(ClickHouseFunctions.to_day_of_week)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_day_of_year(row.Created) }), nameof(ClickHouseFunctions.to_day_of_year)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_hour(row.Created) }), nameof(ClickHouseFunctions.to_hour)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_minute(row.Created) }), nameof(ClickHouseFunctions.to_minute)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_second(row.Created) }), nameof(ClickHouseFunctions.to_second)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_year(row.Created) }), nameof(ClickHouseFunctions.to_start_of_year)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_quarter(row.Created) }), nameof(ClickHouseFunctions.to_start_of_quarter)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_month(row.Created) }), nameof(ClickHouseFunctions.to_start_of_month)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_week(row.Created) }), nameof(ClickHouseFunctions.to_start_of_week)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_day(row.Created) }), nameof(ClickHouseFunctions.to_start_of_day)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_hour(row.Created) }), nameof(ClickHouseFunctions.to_start_of_hour)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_minute(row.Created) }), nameof(ClickHouseFunctions.to_start_of_minute)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_start_of_second(row.Created) }), nameof(ClickHouseFunctions.to_start_of_second)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_monday(row.Created) }), nameof(ClickHouseFunctions.to_monday)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_yyyymm(row.Created) }), nameof(ClickHouseFunctions.to_yyyymm)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_yyyymmdd(row.Created) }), nameof(ClickHouseFunctions.to_yyyymmdd)),
            (ctx.From<TypedOpEntity>().Select(row => new { V = SqlFunctions.ClickHouse.to_unix_timestamp(row.Created) }), nameof(ClickHouseFunctions.to_unix_timestamp)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true);
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false);
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = PostgresDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("The date conversion functions (toDate/toDateTime/toDate32/toStartOf*/toMonday/toYYYYMM/toUnixTimestamp) are not supported by this provider.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedSqlServerAggregateExtrasWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        using var sqlServer17 = new SqlServer17Context(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=test;TrustServerCertificate=True");
        var fraction = 0.75;
        var commands = new (QueryCommand Command, string Method, ISqlDialect Dialect)[]
        {
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.product(row.Id) }), nameof(SqlServerFunctions.product), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_count_distinct(row.Amount) }), nameof(SqlServerFunctions.approx_count_distinct), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_count_distinct((int?)null) }), nameof(SqlServerFunctions.approx_count_distinct), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum_agg(row.Amount) }), nameof(SqlServerFunctions.checksum_agg), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.checksum_agg((int?)null) }), nameof(SqlServerFunctions.checksum_agg), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.grouping_id(row.Id, row.Flag) }), nameof(SqlServerFunctions.grouping_id), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.grouping_id(row.Id) }), nameof(SqlServerFunctions.grouping_id), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_cont(0.5, row.Amount) }), nameof(SqlServerFunctions.approx_percentile_cont), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_disc(0.5, row.Amount) }), nameof(SqlServerFunctions.approx_percentile_disc), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_cont(fraction, row.Amount) }), nameof(SqlServerFunctions.approx_percentile_cont), sqlServer17.Dialect),
            (ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_cont(SqlFunctions.Parameter<double>(0), row.Amount) }), nameof(SqlServerFunctions.approx_percentile_cont), sqlServer17.Dialect),
        };

        foreach (var (command, method, dialect) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = dialect };
            directBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpAggregateEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = dialect };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpAggregateEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var nullKey = ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_cont(0.5, (int?)null) });
        var nullKeyRoot = Prepare(nullKey).Roots.Projection![0].Expression!;
        var nullKeyBuild = CreateBuild(nullKey) with { Dialect = sqlServer17.Dialect };
        nullKeyBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var nullKeyVisitor = nullKeyBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var nullKeyAct = () => IrSqlCompiler.TryEmit(nullKeyVisitor, nullKeyRoot, predicate: false);
        nullKeyAct.Should().Throw<NotSupportedException>()
            .WithMessage("The order expression for approx_percentile_cont on SQL Server must be a column, a parameter or a computed expression, not NULL or a literal constant.");

        var badFraction = ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_cont(1.5, row.Amount) });
        var badFractionRoot = Prepare(badFraction).Roots.Projection![0].Expression!;
        var badFractionBuild = CreateBuild(badFraction) with { Dialect = sqlServer17.Dialect };
        badFractionBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var badFractionVisitor = badFractionBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var badFractionAct = () => IrSqlCompiler.TryEmit(badFractionVisitor, badFractionRoot, predicate: false);
        badFractionAct.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("The fraction for approx_percentile_cont on SQL Server must be finite and between 0 and 1 inclusive.*");

        var dependentFraction = ctx.From<TypedOpAggregateEntity>().Select(row => new { V = SqlFunctions.SqlServer.approx_percentile_disc((double)row.Id, row.Amount) });
        var dependentRoot = Prepare(dependentFraction).Roots.Projection![0].Expression!;
        var dependentBuild = CreateBuild(dependentFraction) with { Dialect = sqlServer17.Dialect };
        dependentBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var dependentVisitor = dependentBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var dependentAct = () => IrSqlCompiler.TryEmit(dependentVisitor, dependentRoot, predicate: false);
        dependentAct.Should().Throw<NotSupportedException>()
            .WithMessage("The fraction for approx_percentile_disc on SQL Server must be a constant or a captured scalar.");

        var unversionedProduct = commands[0].Command;
        var unversionedRoot = Prepare(unversionedProduct).Roots.Projection![0].Expression!;
        var unversionedBuild = CreateBuild(unversionedProduct) with { Dialect = SqlServerDialect.Instance };
        unversionedBuild.ColumnsProvider.Add(typeof(TypedOpAggregateEntity), false);
        using var unversionedGuard = unversionedBuild.CreateColumnVisitor(typeof(TypedOpAggregateEntity), 0, true);
        var unversionedAct = () => IrSqlCompiler.TryEmit(unversionedGuard, unversionedRoot, predicate: false);
        unversionedAct.Should().Throw<NotSupportedException>()
            .WithMessage("The PRODUCT function requires SQL Server major version 17 or later; declared major version: unspecified.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresRangeSurfaceWithoutSourceFallback()
    {
        using var ctx = new PostgresDataContext("Host=localhost", new DataContextBuilder());
        var window = new Range<int>(1, 10);
        var a = new Range<int>(1, 5);
        var b = new Range<int>(4, 8);
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.overlaps(row.During, window) }), nameof(PostgresFunctions.overlaps)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_contains(row.During, 3) }), nameof(PostgresFunctions.range_contains)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_contains(row.During, window) }), nameof(PostgresFunctions.range_contains)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_contained_by(row.During, window) }), nameof(PostgresFunctions.range_contained_by)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_union(a, b) }), nameof(PostgresFunctions.range_union)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_intersection(a, b) }), nameof(PostgresFunctions.range_intersection)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_difference(a, b) }), nameof(PostgresFunctions.range_difference)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_adjacent(a, b) }), nameof(PostgresFunctions.range_adjacent)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_strictly_left_of(a, b) }), nameof(PostgresFunctions.range_strictly_left_of)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_strictly_right_of(a, b) }), nameof(PostgresFunctions.range_strictly_right_of)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_not_extend_right_of(a, b) }), nameof(PostgresFunctions.range_not_extend_right_of)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.range_not_extend_left_of(a, b) }), nameof(PostgresFunctions.range_not_extend_left_of)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.isempty(row.During) }), nameof(PostgresFunctions.isempty)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.lower(row.During) }), nameof(PostgresFunctions.lower)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.upper(row.During) }), nameof(PostgresFunctions.upper)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.lower_inc(window) }), nameof(PostgresFunctions.lower_inc)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.upper_inc(window) }), nameof(PostgresFunctions.upper_inc)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.lower_inf(window) }), nameof(PostgresFunctions.lower_inf)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.upper_inf(window) }), nameof(PostgresFunctions.upper_inf)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.int4range(1, 10) }), nameof(PostgresFunctions.int4range)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.int4range(1, 10, "[]") }), nameof(PostgresFunctions.int4range)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.int4range((int?)null, (int?)null) }), nameof(PostgresFunctions.int4range)),
            (ctx.From<TypedOpRangeEntity>().Select(row => new { V = SqlFunctions.Postgres.empty_range<int>() }), nameof(PostgresFunctions.empty_range)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpRangeEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpRangeEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpRangeEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpRangeEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("*PostgreSQL range functions and operators*require a provider with a native range type*PostgreSQL*");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArrayScalarCapturedAndComputedOperandsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var suffix = "_x";
        var offset = 2;
        var commands = new (QueryCommand Command, string Label)[]
        {
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_string_concat(row.Values, suffix) }),
                "array_string_concat-captured-delimiter"),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_string_concat(values, row.Name + suffix) }),
                "array_string_concat-computed-delimiter"),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.split_by_char(row.Name + suffix, row.Name) }),
                "split_by_char-computed-arguments"),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_remove(row.Values, row.Id + offset) }),
                "array_remove-computed-element"),
            (ctx.From<TypedOpArrayEntity>().Select(row => new { V = SqlFunctions.ClickHouse.array_with_constant(3L, row.Id + offset) }),
                "array_with_constant-computed-value"),
        };
        foreach (var (command, label) in commands)
        {
            var root = Prepare(command).Roots.Projection![0].Expression!;
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            using var directVisitor = directBuild.CreateColumnVisitor(typeof(TypedOpArrayEntity), 0, true);
            IrSqlCompiler.TryEmit(directVisitor, root, predicate: false).Should().BeTrue(label);
            var directSql = directVisitor.ToString();
            var directParameters = directBuild.Params;
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpArrayEntity));
            emitted.Should().Be(1, label);
            directSql.Should().Be(legacy.Sql, label);
            SerializeParameters(directParameters).Should().Be(SerializeParameters(legacy.Parameters), label);
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArrayFamilyFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var weights = new[] { 1.0, 2.0 };
        var matrix = new[] { new[] { 1, 2 }, new[] { 3, 4 } };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_element(row.Values, 2L)), nameof(ClickHouseFunctions.array_element)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_enumerate_dense(row.Values)), nameof(ClickHouseFunctions.array_enumerate_dense)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_zip(row.Values, row.Values)), nameof(ClickHouseFunctions.array_zip)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_difference(row.Values)), nameof(ClickHouseFunctions.array_difference)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_compact(row.Values)), nameof(ClickHouseFunctions.array_compact)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_pop_back(row.Values)), nameof(ClickHouseFunctions.array_pop_back)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_pop_front(row.Values)), nameof(ClickHouseFunctions.array_pop_front)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_push_front(row.Values, 5)), nameof(ClickHouseFunctions.array_push_front)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_resize(row.Values, 3L)), nameof(ClickHouseFunctions.array_resize)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_resize(row.Values, 3L, 9)), nameof(ClickHouseFunctions.array_resize)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_rotate_left(row.Values, 1L)), nameof(ClickHouseFunctions.array_rotate_left)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_rotate_right(row.Values, 1L)), nameof(ClickHouseFunctions.array_rotate_right)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_reverse_sort(row.Values)), nameof(ClickHouseFunctions.array_reverse_sort)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_shingles(row.Values, 2L)), nameof(ClickHouseFunctions.array_shingles)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_with_constant(3L, 7)), nameof(ClickHouseFunctions.array_with_constant)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_jaccard_index(row.Values, row.Values)), nameof(ClickHouseFunctions.array_jaccard_index)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_similarity(row.Values, row.Values, weights, weights)), nameof(ClickHouseFunctions.array_similarity)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_shift_left(row.Values, 1L)), nameof(ClickHouseFunctions.array_shift_left)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_shift_left(row.Values, 1L, 9)), nameof(ClickHouseFunctions.array_shift_left)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_shift_right(row.Values, 1L)), nameof(ClickHouseFunctions.array_shift_right)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_shift_right(row.Values, 1L, 9)), nameof(ClickHouseFunctions.array_shift_right)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_random_sample(row.Values, 2L)), nameof(ClickHouseFunctions.array_random_sample)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_partial_sort(row.Values, 2L)), nameof(ClickHouseFunctions.array_partial_sort)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_remove(row.Values, 2)), nameof(ClickHouseFunctions.array_remove)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_top_k(row.Values, 2L)), nameof(ClickHouseFunctions.array_top_k)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_bottom_k(row.Values, 2L)), nameof(ClickHouseFunctions.array_bottom_k)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_transpose(matrix)), nameof(ClickHouseFunctions.array_transpose)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_cum_sum_non_negative(row.Values)), nameof(ClickHouseFunctions.array_cum_sum_non_negative)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpArrayEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpArrayEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRefusePostgresExtendedScalarMembersWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, string Fragment)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.casefold(row.Name),
                }), nameof(PostgresFunctions.casefold), "casefold*refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.gamma(row.Score),
                }), nameof(PostgresFunctions.gamma), "gamma*refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.tgamma(row.Score),
                }), nameof(PostgresFunctions.tgamma), "tgamma*refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.lgamma(row.Score),
                }), nameof(PostgresFunctions.lgamma), "lgamma*refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.to_ascii(row.Name),
                }), nameof(PostgresFunctions.to_ascii), "to_ascii*refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.crc32(SqlFunctions.Parameter<byte[]>(8)),
                }), nameof(PostgresFunctions.crc32), "crc32 function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.crc32c(SqlFunctions.Parameter<byte[]>(9)),
                }), nameof(PostgresFunctions.crc32c), "crc32c function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.pg_get_expr(row.Name, row.Name),
                }), nameof(PostgresFunctions.pg_get_expr), "pg_get_expr function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.pg_get_expr(row.Name, row.Name, row.Amount == 1),
                }), nameof(PostgresFunctions.pg_get_expr), "pg_get_expr function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.pg_get_constraintdef(row.Name),
                }), nameof(PostgresFunctions.pg_get_constraintdef), "pg_get_constraintdef function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.pg_get_constraintdef(row.Name, row.Amount == 1),
                }), nameof(PostgresFunctions.pg_get_constraintdef), "pg_get_constraintdef function is refused"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.Postgres.jsonb_populate_record_valid(row.Name, row.Name),
                }), nameof(PostgresFunctions.jsonb_populate_record_valid), "jsonb_populate_record_valid function is refused"),
        };

        foreach (var (command, method, fragment) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();

            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }

            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage)
                .And.Match("*" + fragment + "*");
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseBasicArrayFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_sort(row.Values)), nameof(ClickHouseFunctions.array_sort)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_reverse(row.Values)), nameof(ClickHouseFunctions.array_reverse)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_join(row.Values)), nameof(ClickHouseFunctions.array_join)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_string_concat(row.Values, ",")), nameof(ClickHouseFunctions.array_string_concat)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_string_concat(row.Values)), nameof(ClickHouseFunctions.array_string_concat)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.split_by_char(",", row.Name)), nameof(ClickHouseFunctions.split_by_char)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.range(1L, 5L, 2L)), nameof(ClickHouseFunctions.range)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_enumerate(row.Values)), nameof(ClickHouseFunctions.array_enumerate)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_cum_sum(row.Values)), nameof(ClickHouseFunctions.array_cum_sum)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_slice(row.Values, 1L)), nameof(ClickHouseFunctions.array_slice)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_slice(row.Values, 1L, 2L)), nameof(ClickHouseFunctions.array_slice)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_push_back(row.Values, 4)), nameof(ClickHouseFunctions.array_push_back)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.length(
                SqlFunctions.ClickHouse.split_by_char(",", row.Name))), nameof(ClickHouseFunctions.split_by_char)),
            (ctx.From<TypedOpArrayEntity>().Select(row => SqlFunctions.ClickHouse.array_string_concat(
                SqlFunctions.ClickHouse.array_slice(row.Values, 1L), ",")), nameof(ClickHouseFunctions.array_slice)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpArrayEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpArrayEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRefuseClickHouseDictionaryAndAggregateTranslatorMembersWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, string Fragment)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.dict_get_keys<long, string>("d", "a", "v"),
                }),
                nameof(ClickHouseFunctions.dict_get_keys), "dictGetKeys"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.dict_get_root<long>("d", row.Id),
                }),
                nameof(ClickHouseFunctions.dict_get_root), "dictGetRoot"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.region_to_parent(2U),
                }),
                nameof(ClickHouseFunctions.region_to_parent), "regionToParent"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.region_to_parents(2U),
                }),
                nameof(ClickHouseFunctions.region_to_parents), "regionToParents"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.stochastic_linear_regression(row.Id, row.Score),
                }),
                nameof(ClickHouseFunctions.stochastic_linear_regression), "stochastic_linear_regression"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.stochastic_logistic_regression(row.Id, row.Score),
                }),
                nameof(ClickHouseFunctions.stochastic_logistic_regression), "stochastic_logistic_regression"),
            (ctx.From<TypedOpEntity>().Select(row => new
                {
                    V = SqlFunctions.ClickHouse.exponential_moving_average(10, row.Id, row.Score),
                }),
                nameof(ClickHouseFunctions.exponential_moving_average), "exponential_moving_average"),
        };

        foreach (var (command, method, fragment) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();

            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }

            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage)
                .And.Match($"*{fragment}*");
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedClickHouseArrayAggregatesWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var values = new[] { 1, 2, 3 };
        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_avg(values)), nameof(ClickHouseFunctions.array_avg)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_sum(values)), nameof(ClickHouseFunctions.array_sum)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_min(values)), nameof(ClickHouseFunctions.array_min)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_max(values)), nameof(ClickHouseFunctions.array_max)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_product(values)), nameof(ClickHouseFunctions.array_product)),
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.count_equal(values, 2)), nameof(ClickHouseFunctions.count_equal)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var columnEntity = ctx.From<TypedOpArrayEntity>()
            .Select(row => SqlFunctions.ClickHouse.array_sum(row.Values));
        var columnAnalysis = Prepare(columnEntity);
        var columnRoot = columnAnalysis.Roots.Projection![0].Expression!;
        var columnEmitted = 0;
        string columnDirectSql;
        string columnLegacySql;
        string columnDirectParameters;
        string columnLegacyParameters;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, columnEntity)
                && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                columnEmitted++;
        }))
        {
            var directBuild = CreateBuild(columnEntity) with { Dialect = ClickHouseDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var direct = RenderWith(directBuild, columnRoot, predicate: false, ir: true, typeof(TypedOpArrayEntity));
            columnDirectSql = direct.Sql;
            columnDirectParameters = SerializeParameters(direct.Parameters);
            var legacyBuild = CreateBuild(columnEntity) with { Dialect = ClickHouseDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpArrayEntity), false);
            var legacy = RenderWith(legacyBuild, columnRoot, predicate: false, ir: false, typeof(TypedOpArrayEntity));
            columnLegacySql = legacy.Sql;
            columnLegacyParameters = SerializeParameters(legacy.Parameters);
        }
        columnEmitted.Should().Be(1);
        columnDirectSql.Should().Be(columnLegacySql);
        columnDirectParameters.Should().Be(columnLegacyParameters);

        var nonIntegral = new[] { 1.5, 2.5 };
        var guardedSum = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_sum(nonIntegral));
        var guardedSumRoot = Prepare(guardedSum).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardedSum) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardedSumRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>()
            .WithMessage("*array_sum function is refused for element type System.Double*only integral element types are accepted*");

        var providerGuard = ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.array_avg(values));
        var providerGuardRoot = Prepare(providerGuard).Roots.Projection![0].Expression!;
        var providerBuild = CreateBuild(providerGuard) with { Dialect = SqliteDialect.Instance };
        providerBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        using var providerVisitor = providerBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
        var providerAct = () => IrSqlCompiler.TryEmit(providerVisitor, providerGuardRoot, predicate: false);
        providerAct.Should().Throw<NotSupportedException>()
            .WithMessage("The array functions require a provider with a native array type that supports them (ClickHouse).");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderDecodedPostgresVectorMarkersWithoutSourceFallback()
    {
        using var ctx = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=postgres;Password=postgres",
            new DataContextBuilder());
        var target = PgVector.Parse("[1,2,3]");
        var halfTarget = new PgHalfVector(new[] { 1f, 2f, 3f });
        var sparseTarget = new PgSparseVector(3, new[] { 0, 2 }, new[] { 1f, 2f });
        var bitTarget = PgBit.Parse("10101");

        var commands = new (QueryCommand Command, string Method)[]
        {
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.l2_distance(row.Value, target)), nameof(PostgresFunctions.l2_distance)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.cosine_distance(row.Value, target)), nameof(PostgresFunctions.cosine_distance)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.negative_inner_product(row.Value, target)), nameof(PostgresFunctions.negative_inner_product)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.l1_distance(row.Value, target)), nameof(PostgresFunctions.l1_distance)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.hamming_distance(row.Bits, bitTarget)), nameof(PostgresFunctions.hamming_distance)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.jaccard_distance(row.Bits, bitTarget)), nameof(PostgresFunctions.jaccard_distance)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_add(row.Value, target)), nameof(PostgresFunctions.vector_add)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_subtract(row.Value, target)), nameof(PostgresFunctions.vector_subtract)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_multiply(row.Value, target)), nameof(PostgresFunctions.vector_multiply)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_concat(row.Value, target)), nameof(PostgresFunctions.vector_concat)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_dims(row.Value)), nameof(PostgresFunctions.vector_dims)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.vector_norm(row.Value)), nameof(PostgresFunctions.vector_norm)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.l2_norm(row.HalfValue)), nameof(PostgresFunctions.l2_norm)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.l2_normalize(row.SparseValue)), nameof(PostgresFunctions.l2_normalize)),
            (ctx.From<TypedOpVectorEntity>().Select(row => SqlFunctions.Postgres.subvector(row.Value, 2, 3)), nameof(PostgresFunctions.subvector)),
            (ctx.From<TypedOpVectorEntity>().Select(row =>
                SqlFunctions.Postgres.binary_quantize<PgVector, PgBit>(row.Value)), nameof(PostgresFunctions.binary_quantize)),
        };

        foreach (var (command, method) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            var call = decoded.Single(operation => operation.Symbol is MethodInfo symbol && symbol.Name == method);
            call.HasCallReceiver.Should().BeTrue();
            call.CallOperands.Should().HaveCount(((MethodInfo)call.Symbol!).GetParameters().Length + 1);
            var directBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            directBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
            var emitted = 0;
            using var observation = QueryIrDiagnostics.Observe(item =>
            {
                if (ReferenceEquals(item.Command, command)
                    && item.Stage == QueryIrDiagnostics.Stage.DecodedSqlCallEmitted)
                    emitted++;
            });
            var direct = RenderWith(directBuild, root, predicate: false, ir: true, typeof(TypedOpVectorEntity));
            var legacyBuild = CreateBuild(command) with { Dialect = PostgresDialect.Instance };
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
            var legacy = RenderWith(legacyBuild, root, predicate: false, ir: false, typeof(TypedOpVectorEntity));
            emitted.Should().Be(1);
            direct.Sql.Should().Be(legacy.Sql);
            SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
        }

        var guardCommand = commands[0].Command;
        var guardRoot = Prepare(guardCommand).Roots.Projection![0].Expression!;
        var guardBuild = CreateBuild(guardCommand) with { Dialect = SqliteDialect.Instance };
        guardBuild.ColumnsProvider.Add(typeof(TypedOpVectorEntity), false);
        using var guard = guardBuild.CreateColumnVisitor(typeof(TypedOpVectorEntity), 0, true);
        var guardAct = () => IrSqlCompiler.TryEmit(guard, guardRoot, predicate: false);
        guardAct.Should().Throw<NotSupportedException>().WithMessage("pgvector functions require PostgreSQL.");
    }

    [Fact]
    public void SqlCompiler_ShouldRenderProjectionItemDerivedColumnsWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True",
            new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        var inner = ctx.From<TypedOpEntity>()
            .Join<TypedOpOtherEntity>((left, right) => left.ParentId == right.Id)
            .Select(pair => pair.Item1);
        var command = ctx.From(inner).Where(x => x.Id > 5).Select(x => x.Id);

        var predicates = 0;
        var derivedColumns = 0;
        string sql;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (!ReferenceEquals(item.Command, command))
                return;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                predicates++;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlDerivedColumnEmitted)
                derivedColumns++;
        }))
        {
            sql = ((DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
                command, false, false, token)).DbCommand.CommandText.Replace("\r\n", "\n");
        }

        predicates.Should().Be(1);
        derivedColumns.Should().Be(2);
        sql.Should().Contain("from (select ");
        sql.Should().Contain(".[id]");
    }

    [Fact]
    public void SqlCompiler_ShouldRefuseClickHouseUnsupportedJsonFunctionsWithoutSourceFallback()
    {
        using var ctx = CreateContext();
        var commands = new (QueryCommand Command, string Method, string Fragment)[]
        {
            (ctx.From<TypedOpEntity>().Select(row => SqlFunctions.ClickHouse.pretty_print_json(row.Name)),
                nameof(ClickHouseFunctions.pretty_print_json), "prettyPrintJSON"),
            (ctx.From<TypedOpEntity>().Select(row =>
                    SqlFunctions.ClickHouse.json_extract_uint_or_default(row.Name, "a", 7UL)),
                nameof(ClickHouseFunctions.json_extract_uint_or_default), "JSONExtractUIntOrDefault"),
        };

        foreach (var (command, method, fragment) in commands)
        {
            var analysis = Prepare(command);
            var root = analysis.Roots.Projection![0].Expression!;
            var decoded = Decode(analysis, root);
            decoded.Any(operation =>
                operation.Symbol is MethodInfo symbol && symbol.Name == method).Should().BeTrue();

            string? legacyMessage = null;
            var legacyBuild = CreateBuild(command);
            legacyBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using (var legacy = legacyBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true))
            {
                var legacyAct = () => legacy.Visit(root);
                legacyMessage = legacyAct.Should().Throw<NotSupportedException>().Which.Message;
            }

            var directBuild = CreateBuild(command);
            directBuild.ColumnsProvider.Add(typeof(TypedOpEntity), false);
            using var direct = directBuild.CreateColumnVisitor(typeof(TypedOpEntity), 0, true);
            var directAct = () => IrSqlCompiler.TryEmit(direct, root, predicate: false);
            directAct.Should().Throw<NotSupportedException>().Which.Message.Should().Be(legacyMessage)
                .And.Match($"*{fragment}*");
        }
    }

    [Fact]
    public void SqlCompiler_ShouldRenderComputedDerivedOutputsWithoutSourceFallback()
    {
        using var ctx = new SqlServerDataContext(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True",
            new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;

        var computedInner = ctx.From<TypedOpEntity>().Select(s => new
        {
            Doubled = s.Id * 2,
            Total = s.Amount,
        });
        var computed = ctx.From(computedInner)
            .Where(x => x.Doubled > 5 && x.Total > 1)
            .Select(x => x.Doubled);
        var computedPredicates = 0;
        var computedDerivedColumns = 0;
        string computedSql;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (!ReferenceEquals(item.Command, computed))
                return;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                computedPredicates++;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlDerivedColumnEmitted)
                computedDerivedColumns++;
        }))
        {
            computedSql = ((DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
                computed, false, false, token)).DbCommand.CommandText.Replace("\r\n", "\n");
        }

        computedPredicates.Should().Be(1);
        computedDerivedColumns.Should().Be(3);
        computedSql.Should().Contain(".[Doubled]");
        computedSql.Should().Contain(".[Total]");
        computedSql.Should().NotContain(".[amount] >");

        var renamedInner = ctx.From<TypedOpEntity>().Select(s => new
        {
            Renamed = s.Name,
            Label = s.Name! + "x",
        });
        var renamed = ctx.From(renamedInner)
            .Where(x => x.Renamed == "a")
            .Select(x => x.Label);
        var renamedPredicates = 0;
        var renamedDerivedColumns = 0;
        string renamedSql;
        using (QueryIrDiagnostics.Observe(item =>
        {
            if (!ReferenceEquals(item.Command, renamed))
                return;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted)
                renamedPredicates++;
            if (item.Stage == QueryIrDiagnostics.Stage.DecodedSqlDerivedColumnEmitted)
                renamedDerivedColumns++;
        }))
        {
            renamedSql = ((DbPreparedQueryCommand<string>)ctx.GetPreparedQueryCommand(
                renamed, false, false, token)).DbCommand.CommandText.Replace("\r\n", "\n");
        }

        renamedPredicates.Should().Be(1);
        renamedDerivedColumns.Should().Be(2);
        renamedSql.Should().Contain(".[Renamed] =");
        renamedSql.Should().Contain("select [Label]");
        renamedSql.Should().NotContain(".[name] =");
    }

    [Fact]
    public void SqlCompiler_ShouldEmitDecimalOperatorAndConversionMethodsFromTypedOperands()
    {
        using var ctx = CreateContext();

        var negate = ctx.From<TypedOpDecimalEntity>().Select(x => -x.Price);
        var negateAnalysis = Prepare(negate);
        var negateRoot = negateAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(negateAnalysis, negateRoot)
            .Single(op => op.NodeType is ExpressionType.Negate or ExpressionType.NegateChecked), "op_UnaryNegation");
        AssertDecimalIrMatchesLegacy(negate, negateRoot, predicate: false);

        var nullableNegate = ctx.From<TypedOpDecimalEntity>().Select(x => -x.Amount);
        var nullableNegateAnalysis = Prepare(nullableNegate);
        var nullableNegateRoot = nullableNegateAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(nullableNegateAnalysis, nullableNegateRoot)
            .Single(op => op.NodeType is ExpressionType.Negate or ExpressionType.NegateChecked), "op_UnaryNegation");
        AssertDecimalIrMatchesLegacy(nullableNegate, nullableNegateRoot, predicate: false);

        var widen = ctx.From<TypedOpDecimalEntity>().Select(x => (decimal)x.Id);
        var widenAnalysis = Prepare(widen);
        var widenRoot = widenAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(widenAnalysis, widenRoot)
            .Single(op => op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && op.ResultType == typeof(decimal) && op.ConversionSourceType == typeof(int)), "op_Implicit");
        AssertDecimalIrMatchesLegacy(widen, widenRoot, predicate: false);

        var narrow = ctx.From<TypedOpDecimalEntity>().Select(x => (double)x.Price);
        var narrowAnalysis = Prepare(narrow);
        var narrowRoot = narrowAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(narrowAnalysis, narrowRoot)
            .Single(op => op.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && op.ResultType == typeof(double) && op.ConversionSourceType == typeof(decimal)), "op_Explicit");
        AssertDecimalIrMatchesLegacy(narrow, narrowRoot, predicate: false);

        var multiply = ctx.From<TypedOpDecimalEntity>().Select(x => x.Price * x.Price);
        var multiplyAnalysis = Prepare(multiply);
        var multiplyRoot = multiplyAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(multiplyAnalysis, multiplyRoot)
            .Single(op => op.NodeType == ExpressionType.Multiply), "op_Multiply");
        AssertDecimalIrMatchesLegacy(multiply, multiplyRoot, predicate: false);

        var add = ctx.From<TypedOpDecimalEntity>().Select(x => x.Price + 1m);
        var addAnalysis = Prepare(add);
        var addRoot = addAnalysis.Roots.Projection![0].Expression!;
        AssertDecimalOperator(Decode(addAnalysis, addRoot)
            .Single(op => op.NodeType == ExpressionType.Add), "op_Addition");
        AssertDecimalIrMatchesLegacy(add, addRoot, predicate: false);

        var compare = ctx.From<TypedOpDecimalEntity>().Where(x => x.Price > 1m).Select(x => x.Id);
        var compareAnalysis = Prepare(compare);
        var compareRoot = compareAnalysis.Roots.Where!;
        AssertDecimalOperator(Decode(compareAnalysis, compareRoot)
            .Single(op => op.NodeType == ExpressionType.GreaterThan), "op_GreaterThan");
        AssertDecimalIrMatchesLegacy(compare, compareRoot, predicate: true);
    }

    private static void AssertDecimalOperator(IrOperation operation, string name)
    {
        operation.OperatorMethod.Should().NotBeNull();
        operation.OperatorMethod!.DeclaringType.Should().Be(typeof(decimal));
        operation.OperatorMethod.Name.Should().Be(name);
    }

    private static void AssertDecimalIrMatchesLegacy(QueryCommand command, Expression root, bool predicate)
    {
        var directBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
        directBuild.ColumnsProvider.Add(typeof(TypedOpDecimalEntity), false);
        var direct = RenderWith(directBuild, root, predicate, ir: true, typeof(TypedOpDecimalEntity));

        var legacyBuild = CreateBuild(command) with { Dialect = SqliteDialect.Instance };
        legacyBuild.ColumnsProvider.Add(typeof(TypedOpDecimalEntity), false);
        var legacy = RenderWith(legacyBuild, root, predicate, ir: false, typeof(TypedOpDecimalEntity));

        direct.Sql.Should().Be(legacy.Sql);
        SerializeParameters(direct.Parameters).Should().Be(SerializeParameters(legacy.Parameters));
    }

    [Fact]
    public void SqlCompiler_ShouldEmitNaturalFloatingLiteralWithoutCast()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>().Where(x => x.Score > 1).Select(x => x.Id);
        var analysis = Prepare(command);
        AssertIrMatchesLegacy(command, analysis.Roots.Where!, predicate: true);
    }

    [Fact]
    public void UnsupportedCallForms_ShouldStillPrepareAndRender()
    {
        using var ctx = CreateContext();
        var command = ctx.From<TypedOpEntity>()
            .Where(x => x.Name!.StartsWith("al"))
            .Select(x => x.Id);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var prepared = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        prepared.DbCommand.CommandText.Should().Contain("like",
            "forms the IR compiler does not translate keep their legacy rendering");
    }

    private sealed class CountingProbe(int threshold)
    {
        public NestedProbe Nested { get; } = new();

        public int Reads { get; private set; }

        public int Threshold
        {
            get
            {
                Reads++;
                return threshold;
            }
        }

        public void Reset()
        {
            Reads = 0;
            Nested.Reset();
        }
    }

    private sealed class NestedProbe
    {
        public int Reads { get; private set; }

        public int Value
        {
            get
            {
                Reads++;
                return 42;
            }
        }

        public void Reset() => Reads = 0;
    }

    private sealed class SqlServer17Context(string connectionString)
        : SqlServerDataContext(new Version(17, 0), connectionString);
}

[SqlTable("ir_typed_op_entity")]
public sealed class TypedOpEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("created")]
    public DateTime Created { get; set; }

    [Column("recorded")]
    public DateTimeOffset Recorded { get; set; }

    [Column("converted")]
    [ValueConverter(typeof(IrTypedOperationTests.ConditionalBranchConverter))]
    public int Converted { get; set; }

    [Column("amount")]
    public int? Amount { get; set; }

    [Column("score")]
    public double? Score { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }
}

[SqlTable("ir_typed_op_decimal")]
public sealed class TypedOpDecimalEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("price")]
    public decimal Price { get; set; }

    [Column("amount")]
    public decimal? Amount { get; set; }
}

[SqlTable("ir_typed_op_map")]
public sealed class TypedOpMapEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("a_map")]
    public IDictionary<string, int> AMap { get; set; } = default!;

    [Column("b_map")]
    public IDictionary<string, int> BMap { get; set; } = default!;

    [Column("num_map")]
    public IDictionary<int, int> NumMap { get; set; } = default!;

    [Column("data")]
    public string Data { get; set; } = "";

    [Column("keys")]
    public string[] Keys { get; set; } = [];

    [Column("values")]
    public int[] Values { get; set; } = [];
}

[SqlTable("ir_typed_op_higher_order_array")]
public sealed class TypedOpHigherOrderArrayEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("values")]
    public int[] Values { get; set; } = [];

    [Column("nullable_values")]
    public int?[] NullableValues { get; set; } = [];

    [Column("keys")]
    public string[] Keys { get; set; } = [];
}

[SqlTable("ir_typed_op_tuple")]
public sealed class TypedOpTupleEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("pair")]
    public Tuple<int, string> Pair { get; set; } = default!;

    [Column("other")]
    public Tuple<double, string> Other { get; set; } = default!;

    [Column("ints")]
    public Tuple<int, int> Ints { get; set; } = default!;

    [Column("same")]
    public Tuple<int, int> Same { get; set; } = default!;

    [Column("nested")]
    public Tuple<int, Tuple<int, int>> Nested { get; set; } = default!;

    [Column("nullable_ints")]
    public Tuple<int?, int?> NullableInts { get; set; } = default!;

    [Column("strs")]
    public Tuple<string, string> Strings { get; set; } = default!;

    [Column("dbls")]
    public Tuple<double, double> Doubles { get; set; } = default!;
}

[SqlTable("ir_typed_op_array_set")]
public sealed class TypedOpArraySetEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("nums")]
    public long[] Nums { get; set; } = [];

    [Column("nested")]
    public long[][] Nested { get; set; } = [];
}

[SqlTable("ir_typed_op_bitmap_map")]
public sealed class TypedOpBitmapMapEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("number")]
    public int? Number { get; set; }
}

[SqlTable("ir_typed_op_conversion")]
public sealed class TypedOpConversionEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("i64")]
    public long? I64 { get; set; }

    [Column("u64")]
    public ulong? U64 { get; set; }

    [Column("f64")]
    public double? F64 { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("dec")]
    public decimal? Dec { get; set; }

    [Column("dte")]
    public DateTime? Dte { get; set; }
}

[SqlTable("ir_typed_op_string_extra")]
public sealed class TypedOpStringExtraEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("dt")]
    public DateTime Datetime { get; set; }
}

[SqlTable("ir_typed_op_string")]
public sealed class TypedOpStringEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }
}

[SqlTable("ir_typed_op_uuid")]
public sealed class TypedOpUuidEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("u64")]
    public ulong U64 { get; set; }

    [Column("uuid")]
    public Guid Uuid { get; set; }

    [Column("at")]
    public DateTime At { get; set; }
}

[SqlTable("ir_typed_op_encoding")]
public sealed class TypedOpEncodingEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("text_nn")]
    public string TextNonNull { get; set; } = "";

    [Column("bits")]
    public string? Bits { get; set; }

    [Column("u64")]
    public ulong U64 { get; set; }
}

[SqlTable("ir_typed_op_date_time")]
public sealed class TypedOpDateTimeEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("dt")]
    public DateTime Value { get; set; }

    [Column("ndt")]
    public DateTime? NullableValue { get; set; }

    [Column("dur")]
    public uint Duration { get; set; }

    [Column("mode")]
    public int Mode { get; set; }

    [Column("s")]
    public string DateText { get; set; } = "";

    [Column("unit")]
    public string Unit { get; set; } = "";
}

[SqlTable("ir_typed_op_rounding")]
public sealed class TypedOpRoundingEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("age")]
    public long Age { get; set; }

    [Column("na")]
    public long? NullableAge { get; set; }

    [Column("d")]
    public double Value { get; set; }

    [Column("nd")]
    public double? NullableValue { get; set; }

    [Column("bufs")]
    public double[] Buffers { get; set; } = [];
}

[SqlTable("ir_typed_op_numeric")]
public sealed class TypedOpNumericEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("i")]
    public long Integer { get; set; }

    [Column("d")]
    public double Double { get; set; }

    [Column("ni")]
    public long? NullableInteger { get; set; }

    [Column("nd")]
    public double? NullableDouble { get; set; }

    [Column("s")]
    public string? String { get; set; }
}

[SqlTable("ir_typed_op_hash")]
public sealed class TypedOpHashEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("url")]
    public string? Url { get; set; }

    [Column("number")]
    public long Number { get; set; }
}

[SqlTable("ir_typed_op_url_ip")]
public sealed class TypedOpUrlIpEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("text")]
    public string? Text { get; set; }

    [Column("text_nn")]
    public string TextNonNull { get; set; } = "";

    [Column("u32")]
    public uint U32 { get; set; }

    [Column("addr")]
    public string Address { get; set; } = "";

    [Column("addr6")]
    public string Address6 { get; set; } = "";
}

[SqlTable("ir_typed_op_bit")]
public sealed class TypedOpBitEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("u8")]
    public byte? U8 { get; set; }

    [Column("u16")]
    public ushort? U16 { get; set; }

    [Column("u32")]
    public uint? U32 { get; set; }

    [Column("u64")]
    public ulong? U64 { get; set; }

    [Column("text")]
    public string? Text { get; set; }
}

[SqlTable("ir_typed_op_array")]
public sealed class TypedOpArrayEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("values")]
    public int[] Values { get; set; } = [];

    [Column("name")]
    public string? Name { get; set; }
}

[SqlTable("ir_typed_op_core_vector")]
public sealed class TypedOpCoreVectorEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("embedding")]
    public Vector Embedding { get; set; } = default!;
}

[SqlTable("ir_typed_op_aggregate")]
public sealed class TypedOpAggregateEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("flag")]
    public bool Flag { get; set; }

    [Column("amount")]
    public int? Amount { get; set; }

    [Column("score")]
    public double? Score { get; set; }
}

[SqlTable("ir_typed_op_range")]
public sealed class TypedOpRangeEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("during")]
    public Range<int> During { get; set; }
}

[SqlTable("ir_typed_op_vector")]
public sealed class TypedOpVectorEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("value")]
    public PgVector Value { get; set; }

    [Column("half_value")]
    public PgHalfVector HalfValue { get; set; }

    [Column("sparse_value")]
    public PgSparseVector SparseValue { get; set; }

    [Column("bits")]
    public PgBit Bits { get; set; }
}

[SqlTable("ir_typed_op_other")]
public sealed class TypedOpOtherEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
}

[SqlTable("ir_typed_op_parent")]
public sealed class TypedOpParent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("age")]
    public int Age { get; set; }

    [Column("score")]
    public int? Score { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[SqlTable("ir_typed_op_child")]
public sealed class TypedOpChild
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    public TypedOpParent? Parent { get; set; }
}
