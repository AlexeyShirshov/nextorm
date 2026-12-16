using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #536 (IR/C1): correlation, navigation, conversions and parameter scope resolve while lowering each
/// node — there is no separate normalising visitor over an authored subtree. The probe wrapped around an
/// inner-lambda member is reduced by the unified lowering traversal (one physical visit) and must not be
/// traversed by a separate normalising ExpressionVisitor pass (the read-only correlation detector may
/// inspect it at most once).
/// </summary>
[Collection("Query cache controls")]
public sealed class IrNodeNormalizationTests
{
    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static string SqlOf<T>(SqliteDataContext ctx, QueryCommand<T> command)
    {
        var prepared = (DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(
            command, false, false, TestContext.Current.CancellationToken);
        return prepared.DbCommand.CommandText.Replace("\r\n", "\n");
    }

    private static List<QueryIrDiagnostics.ExpressionVisit> CaptureVisits(Action action)
    {
        var events = new List<QueryIrDiagnostics.ExpressionVisit>();
        using (QueryIrDiagnostics.ObserveExpressionVisits(events.Add))
            action();
        return events;
    }

    [Fact]
    public void CorrelatedBuilderAny_ShouldLowerInnerLambdaOnceWithoutSeparateNormalizationVisitor()
    {
        using var ctx = CreateSqliteContext();
        Expression<Func<TraversalEntity, bool>> template = it =>
            ctx.From<TraversalEntity>().Where(s => s.Id == it.Id).Any();
        var probed = InjectInnerMemberProbe(template, out var probe);
        var command = ctx.From<TraversalEntity>().Where(probed).Select(x => x.Id);
        probe.Reset();

        var visits = CaptureVisits(() => command.PrepareCommand(false, TestContext.Current.CancellationToken));

        probe.ReduceCalls.Should().Be(1, "the inner authored member is lowered exactly once");
        probe.VisitChildrenCalls.Should().BeLessThanOrEqualTo(1,
            "only the read-only correlation detector may inspect the inner lambda; no separate normalisation traversal");
        visits.Should().Contain(v => v.Clause == "where" && ReferenceEquals(v.Node, probe.Value));
        command.OuterReferences.Should().NotBeNullOrEmpty();
        SqlOf(ctx, command).Should().Contain("exists");
    }

    [Fact]
    public void CorrelatedScalarFirst_ShouldLowerInnerLambdaOnce()
    {
        using var ctx = CreateSqliteContext();
        Expression<Func<TraversalEntity, bool>> template = it =>
            ctx.From<TraversalEntity>().Where(s => s.Id == it.Id).Select(s => s.Id).First() == it.Id;
        var probed = InjectInnerMemberProbe(template, out var probe);
        var command = ctx.From<TraversalEntity>().Where(probed).Select(x => x.Id);
        probe.Reset();

        var visits = CaptureVisits(() => command.PrepareCommand(false, TestContext.Current.CancellationToken));

        probe.ReduceCalls.Should().Be(1);
        probe.VisitChildrenCalls.Should().BeLessThanOrEqualTo(1);
        visits.Should().Contain(v => v.Clause == "where" && ReferenceEquals(v.Node, probe.Value));
        command.OuterReferences.Should().NotBeNullOrEmpty();
        SqlOf(ctx, command).Should().Contain("(select");
    }

    [Fact]
    public void CorrelatedSqlExists_ShouldLowerInnerLambdaWithoutAnyPlainVisitorWalk()
    {
        using var ctx = CreateSqliteContext();
        Expression<Func<TraversalEntity, bool>> template = it =>
            SqlFunctions.Sql.exists(ctx.From<TraversalEntity>().Where(s => s.Id == it.Id));
        var probed = InjectInnerMemberProbe(template, out var probe);
        var command = ctx.From<TraversalEntity>().Where(probed).Select(x => x.Id);
        probe.Reset();

        var visits = CaptureVisits(() => command.PrepareCommand(false, TestContext.Current.CancellationToken));

        probe.ReduceCalls.Should().Be(1);
        probe.VisitChildrenCalls.Should().Be(0,
            "the exists path has neither a correlation-detection nor a normalisation walk over the inner lambda");
        visits.Should().Contain(v => v.Clause == "where" && ReferenceEquals(v.Node, probe.Value));
        SqlOf(ctx, command).Should().Contain("exists");
    }

    [Fact]
    public void BoxingComparison_QueryExpressionNode_ShouldPreserveEqualityAndInequality()
    {
        using var ctx = CreateSqliteContext();
        var command = ctx.From<TraversalEntity>()
            .Where(r => r.Id == ctx.From<TraversalEntity>().Where(s => s.Id == r.Id).Select(s => s.Id).First()
                && r.Id != ctx.From<TraversalEntity>().Where(s => s.Id == r.Id).Select(s => s.Id).First())
            .Select(r => r.Id);

        var sql = SqlOf(ctx, command);
        sql.Should().Contain(" = (select");
        sql.Should().Contain(" != (select");

        var detector = new BoxedComparisonDetector();
        detector.Visit(command.PreparedCondition);
        detector.EqualCount.Should().Be(1, "the equality against the query-expression node is boxed to object");
        detector.NotEqualCount.Should().Be(1, "the inequality against the query-expression node is boxed to object");
    }

    [Fact]
    public void NestedLambdas_ShouldKeepInnerAndOuterParameterScopes()
    {
        using var ctx = CreateSqliteContext();
        var command = ctx.From<TraversalEntity>()
            .Where(outer => ctx.From<IrNestedParent>()
                .Where(inner => ctx.From<IrNestedLeaf>()
                    .Where(leaf => leaf.ParentId == outer.Id && leaf.Id == inner.Id)
                    .Any())
                .Any()
                && outer.Name != null)
            .Select(row => row.Id);

        var sql = SqlOf(ctx, command);
        sql.Should().Contain("exists");
        sql.Should().Contain("t1.name is not null");
        sql.Should().Contain("t3.parent_id = t1.id");
        sql.Should().Contain("t3.id = t2.id");
        command.OuterReferences.Should().HaveCount(2,
            "the leaf resolves both the outer row and the enclosing middle lambda parameter in their own scopes");
    }

    [Fact]
    public void NullableNavigationComparison_InMemory_ShouldLowerOperandInMainTraversal()
    {
        using var ctx = CreateNormalizationInMemoryContext();
        Expression<Func<IrNormChild, bool>> predicate = c => c.Parent!.Age > 15;
        var member = FindMember(predicate.Body, nameof(IrNormParent.Age));

        List<int> rows = [];
        var visits = CaptureVisits(() =>
            rows = ctx.From<IrNormChild>()
                .Where(predicate)
                .OrderBy(c => c.Id)
                .Select(c => c.Id)
                .ToList());

        rows.Should().Equal(10);
        visits.Count(v => v.Clause == "where" && ReferenceEquals(v.Node, member)).Should().Be(1,
            "the reference scalar operand is lowered by the main traversal, not by a separate Visit over the operand subtree");

        var notEqualRows = ctx.From<IrNormChild>()
            .Where(c => c.Parent!.Age != 42)
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .ToList();
        notEqualRows.Should().Equal(new[] { 11, 12 },
            "the lifted nullable comparison excludes the present 42 and keeps the absent and other principals");
    }

    private static InMemoryDataContext CreateNormalizationInMemoryContext()
    {
        DataContextCache.Clear();
        var ctx = new InMemoryDataContext();
        ctx.From<IrNormParent>();
        ctx.From<IrNormChild>(b => b.HasOne(c => c.Parent, c => c.ParentId));
        ctx.From<IrNormParent>().WithData([
            new IrNormParent { Id = 1, Age = 42, Name = "p1" },
            new IrNormParent { Id = 2, Age = 7, Name = "p2" },
        ]);
        ctx.From<IrNormChild>().WithData([
            new IrNormChild { Id = 10, ParentId = 1 },
            new IrNormChild { Id = 11, ParentId = 999 },
            new IrNormChild { Id = 12, ParentId = 2 },
        ]);
        return ctx;
    }

    private static MemberExpression FindMember(Expression expression, string memberName)
    {
        var finder = new MemberFinder(memberName);
        finder.Visit(expression);
        return finder.Found ?? throw new InvalidOperationException($"Member '{memberName}' was not found.");
    }

    private sealed class MemberFinder(string memberName) : ExpressionVisitor
    {
        public MemberExpression? Found { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            if (Found is not null || node is null)
                return node;
            if (node is MemberExpression member && member.Member.Name == memberName)
            {
                Found = member;
                return node;
            }
            return base.Visit(node);
        }
    }

    private sealed class BoxedComparisonDetector : ExpressionVisitor
    {
        public int EqualCount { get; private set; }
        public int NotEqualCount { get; private set; }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.Equal && node.Left.Type == typeof(object) && node.Right.Type == typeof(object))
                EqualCount++;
            if (node.NodeType == ExpressionType.NotEqual && node.Left.Type == typeof(object) && node.Right.Type == typeof(object))
                NotEqualCount++;
            return base.VisitBinary(node);
        }
    }

    private static Expression<Func<TraversalEntity, bool>> InjectInnerMemberProbe(
        Expression<Func<TraversalEntity, bool>> lambda, out VisitProbe probe)
    {
        var injector = new ProbeInjector();
        var probed = (Expression<Func<TraversalEntity, bool>>)injector.Visit(lambda);
        probe = injector.Probe ?? throw new InvalidOperationException("The inner lambda member was not found.");
        return probed;
    }

    private sealed class ProbeInjector : ExpressionVisitor
    {
        private int _depth;
        private bool _insideTarget;

        public VisitProbe? Probe { get; private set; }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            _depth++;
            var previous = _insideTarget;
            if (_depth == 2 && node.ReturnType == typeof(bool) && node.Parameters.Count == 1)
                _insideTarget = true;
            try
            {
                return base.VisitLambda(node);
            }
            finally
            {
                _insideTarget = previous;
                _depth--;
            }
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (_insideTarget && Probe is null
                && node.Expression is ParameterExpression parameter
                && node.Member.Name == nameof(TraversalEntity.Id))
            {
                Probe = new VisitProbe(node);
                return Probe;
            }
            return base.VisitMember(node);
        }
    }

    private sealed class VisitProbe(Expression value) : Expression
    {
        public Expression Value { get; } = value;
        public int ReduceCalls { get; private set; }
        public int VisitChildrenCalls { get; private set; }
        public void Reset() { ReduceCalls = 0; VisitChildrenCalls = 0; }
        public override ExpressionType NodeType => ExpressionType.Extension;
        public override Type Type => Value.Type;
        public override bool CanReduce => true;
        public override Expression Reduce() { ReduceCalls++; return Value; }
        protected override Expression VisitChildren(ExpressionVisitor visitor)
        {
            VisitChildrenCalls++;
            return this;
        }
    }
}

[SqlTable("ir_norm_parent")]
public sealed class IrNormParent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("age")]
    public int Age { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[SqlTable("ir_norm_child")]
public sealed class IrNormChild
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    public IrNormParent? Parent { get; set; }
}

[SqlTable("ir_nested_parent")]
public sealed class IrNestedParent
{
    [Key]
    [Column("id")]
    public long Id { get; set; }
}

[SqlTable("ir_nested_leaf")]
public sealed class IrNestedLeaf
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("parent_id")]
    public long ParentId { get; set; }
}
