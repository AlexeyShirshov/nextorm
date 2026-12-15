using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// #535 (IR/C): the fresh preparation is one recursive traversal over every query section
/// (WHERE/PREWHERE, projection, JOIN, GROUP BY, HAVING, ORDER BY and provider clauses), recording
/// the hash, collection shape, slots and plan flags in the same visit pass, and reuse of the current
/// IR reads no source expression node.
/// <para>
/// The oracle is edge-based (#535 rg3): events are segmented by their actual producer root in
/// production order (applied-child preparation before parent source emission, outer-reference
/// emission last), each segment is aligned in order against its root collector, and aligned edges
/// are mapped to authored positions through the segment root's unique authored occurrence.
/// A consumed authored edge may therefore be revisited by token emission only when its first
/// owner already reported it — the aligned consumption must still be exactly once, with no skips,
/// and every unaligned/extra event must be a preparation-created node (absent from the
/// pre-preparation authored snapshot).
/// </para>
/// </summary>
[Collection("Query cache controls")]
public sealed class IrSingleTraversalTests
{
    private static ClickHouseDataContext CreateClickHouseContext()
        => new("Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

    private static PostgresDataContext CreatePostgresContext()
        => new("Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static List<QueryIrDiagnostics.ExpressionVisit> CaptureVisits(Action action)
    {
        var events = new List<QueryIrDiagnostics.ExpressionVisit>();
        using (QueryIrDiagnostics.ObserveExpressionVisits(events.Add))
            action();
        return events;
    }

    private static List<Expression> CollectNodes(Expression? root)
    {
        var collector = new NodeCollector();
        if (root is not null)
            collector.Visit(root);
        return collector.Nodes;
    }

    private sealed class Segment
    {
        public required string Id { get; init; }
        public Expression? Root { get; init; }
        public Expression? CollectorRoot { get; init; }
        public string? ExpectedAuthoredRoot { get; init; }
        public string? AnchorClause { get; init; }
    }

    private static List<(int Left, int Right)> AlignPairs(
        IReadOnlyList<Expression> leftNodes, IReadOnlyList<Expression> rightNodes)
    {
        var aligned = new List<(int, int)>();
        int FindForward(IReadOnlyList<Expression> haystack, int from, Expression needle)
        {
            for (var k = from; k < haystack.Count && k < from + 8; k++)
                if (ReferenceEquals(haystack[k], needle))
                    return k;

            return -1;
        }

        int left = 0, right = 0;
        while (left < leftNodes.Count && right < rightNodes.Count)
        {
            if (ReferenceEquals(leftNodes[left], rightNodes[right]))
            {
                aligned.Add((left, right));
                left++;
                right++;
                continue;
            }

            var nextRight = FindForward(rightNodes, right + 1, leftNodes[left]);
            var nextLeft = -1;
            for (var k = left + 1; k < leftNodes.Count && k < left + 8; k++)
            {
                if (ReferenceEquals(leftNodes[k], rightNodes[right]))
                {
                    nextLeft = k;
                    break;
                }
            }

            if (nextRight >= 0 && (nextLeft < 0 || nextRight - right <= nextLeft - left))
            {
                right = nextRight;
                continue;
            }

            if (nextLeft >= 0)
            {
                left++;
                continue;
            }

            left++;
            right++;
        }

        return aligned;
    }

    /// <summary>
    /// Asserts every authored position (snapshotted before preparation) is consumed exactly once
    /// across the given producer segments in production order: no repeats, no skips, and every
    /// other event is a preparation-created node (not an authored instance).
    /// </summary>
    private static void AssertSegmentsExactlyOnce(
        List<QueryIrDiagnostics.ExpressionVisit> events,
        List<(string Label, Expression? Root)> authoredRoots,
        List<Segment> segments)
    {
        var authoredByLabel = new Dictionary<string, List<Expression>>(StringComparer.Ordinal);
        var authoredByRef = new Dictionary<Expression, List<(string Label, int Index)>>(ReferenceEqualityComparer.Instance);
        var authoredSet = new HashSet<Expression>(ReferenceEqualityComparer.Instance);
        foreach (var (label, root) in authoredRoots)
        {
            var nodes = CollectNodes(root);
            authoredByLabel[label] = nodes;
            for (var i = 0; i < nodes.Count; i++)
            {
                authoredSet.Add(nodes[i]);
                if (!authoredByRef.TryGetValue(nodes[i], out var list))
                    authoredByRef[nodes[i]] = list = [];
                list.Add((label, i));
            }
        }

        var anchors = new List<int>(segments.Count);
        var cursor = 0;
        foreach (var segment in segments)
        {
            var found = -1;
            for (var i = cursor; i < events.Count; i++)
            {
                var hit = segment.AnchorClause is not null
                    ? events[i].Clause == segment.AnchorClause
                    : segment.Root is not null && ReferenceEquals(events[i].Node, segment.Root);
                if (hit)
                {
                    found = i;
                    break;
                }
            }

            anchors.Add(found);
            if (found >= 0)
                cursor = found + 1;
        }

        var segmented = new bool[events.Count];
        var consumed = new Dictionary<(string Label, int Index), int>();

        for (var s = 0; s < segments.Count; s++)
        {
            var segment = segments[s];
            var start = anchors[s];
            start.Should().BeGreaterThanOrEqualTo(0, $"segment '{segment.Id}' must have a producer anchor event");
            var nextStart = events.Count;
            for (var t = s + 1; t < segments.Count; t++)
            {
                if (anchors[t] >= 0)
                {
                    nextStart = anchors[t];
                    break;
                }
            }

            var collectorRoot = segment.CollectorRoot ?? segment.Root;
            var collector = CollectNodes(collectorRoot);
            (string Label, int Index)? prefix = null;
            if (segment.ExpectedAuthoredRoot is not null)
            {
                var matches = collectorRoot is not null && authoredByRef.TryGetValue(collectorRoot, out var foundMatches)
                    ? foundMatches.Where(m => m.Label == segment.ExpectedAuthoredRoot).ToList()
                    : [];
                matches.Should().HaveCount(1,
                    $"segment '{segment.Id}' root must have exactly one authored occurrence in '{segment.ExpectedAuthoredRoot}'");
                prefix = matches[0];
            }

            var segEvents = events.GetRange(start, nextStart - start);
            for (var i = start; i < nextStart; i++)
                segmented[i] = true;

            var aligned = AlignPairs(segEvents.Select(e => e.Node).ToList(), collector);
            var alignedEventIndices = new HashSet<int>(aligned.Select(pair => pair.Left));
            foreach (var (eventIndex, collectorIndex) in aligned)
            {
                if (prefix is null)
                    continue;

                var authoredIndex = prefix.Value.Index + collectorIndex;
                var authoredNodes = authoredByLabel[prefix.Value.Label];
                authoredIndex.Should().BeLessThan(authoredNodes.Count,
                    "segment collector edges must stay inside the authored root");
                ReferenceEquals(authoredNodes[authoredIndex], collector[collectorIndex]).Should().BeTrue(
                    "the segment edge must map to the authored instance at the mapped position");
                var key = (prefix.Value.Label, authoredIndex);
                consumed.TryGetValue(key, out var count);
                consumed[key] = count + 1;
            }

            for (var i = 0; i < segEvents.Count; i++)
            {
                if (alignedEventIndices.Contains(i))
                    continue;

                authoredSet.Contains(segEvents[i].Node).Should().BeFalse(
                    $"event at segment '{segment.Id}' index {i} (seq {start + i + 1}, clause '{segEvents[i].Clause}') is not an aligned edge and must be a preparation-created node, not an authored instance");
            }
        }

        for (var i = 0; i < events.Count; i++)
        {
            if (segmented[i])
                continue;

            authoredSet.Contains(events[i].Node).Should().BeFalse(
                $"unsegmented event seq {i + 1} (clause '{events[i].Clause}') must not be an authored instance");
        }

        var repeats = consumed.Where(kv => kv.Value > 1).Select(kv => $"{kv.Key.Label}/{kv.Key.Index}x{kv.Value}").ToList();
        repeats.Should().BeEmpty("every authored source position must be visited exactly once (no repeats)");

        var skipped = authoredByLabel
            .SelectMany(kv => kv.Value.Select((_, index) => (Label: kv.Key, Index: index)))
            .Where(pos => !consumed.ContainsKey((pos.Label, pos.Index)))
            .Select(pos => $"{pos.Label}/{pos.Index}")
            .ToList();
        skipped.Should().BeEmpty("every authored source position must be visited (no skips)");
    }

    private static Segment Seg(string id, Expression? root, string? expectedAuthoredRoot)
        => new() { Id = id, Root = root, ExpectedAuthoredRoot = expectedAuthoredRoot };

    [Fact]
    public void FreshPrepare_AllSections_ShouldVisitEverySourceOccurrenceExactlyOnce()
    {
        using var ctx = CreateClickHouseContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .PreWhere(x => x.Id > 1)
            .ArrayJoin(x => x.Tags)
            .LimitBy(2, x => x.Id)
            .Join<TraversalEntity>((a, b) => a.Id == b.Id && b.Name != null)
            .Where(p => p.Item1.Name != null && p.Item1.Id > 2)
            .GroupBy(p => new { p.Item1.Id, p.Item1.Name })
            .Having(p => SqlFunctions.Sql.count() > 1)
            .OrderBy(p => p.Item1.Name)
            .Select(p => new { p.Item1.Name, Cnt = SqlFunctions.Sql.count() });

        var joinCondition = command.Joins?[0].JoinCondition;
        var authored = new List<(string, Expression?)>
        {
            ("sources", joinCondition),
            ("select", command.ProjectionExpression),
            ("where", command.Condition),
            ("prewhere", command.PreWhere),
            ("arrayjoin", command.ArrayJoins?.FirstOrDefault()),
            ("group", command.GroupBy),
            ("having", command.Having),
            ("order", command.Sorting?.FirstOrDefault().SortExpression),
            ("limitby", command.LimitBy?.Expression),
        };
        var segments = new List<Segment>
        {
            Seg("sources", joinCondition, "sources"),
            Seg("select", command.ProjectionExpression, "select"),
            Seg("where", command.Condition, "where"),
            Seg("prewhere", command.PreWhere, "prewhere"),
            Seg("arrayjoin", command.ArrayJoins?.FirstOrDefault(), "arrayjoin"),
            Seg("group", command.GroupBy, "group"),
            Seg("having", command.Having, "having"),
            Seg("order", command.Sorting?.FirstOrDefault().SortExpression, "order"),
            Seg("limitby", command.LimitBy?.Expression, "limitby"),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        AssertSegmentsExactlyOnce(events, authored, segments);
        command.IsPrepared.Should().BeTrue();
        command.Prep.Should().NotBeNull();
        command.Prep!.Analysis.Should().NotBeNull();
    }

    [Fact]
    public void FreshPrepare_PostgresDistinctOn_ShouldVisitTheProviderClauseOnce()
    {
        using var ctx = CreatePostgresContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .Where(x => x.Id > 1)
            .DistinctOn(x => x.Name)
            .OrderBy(x => x.Name)
            .Select(x => new { x.Name });

        var authored = new List<(string, Expression?)>
        {
            ("select", command.ProjectionExpression),
            ("where", command.Condition),
            ("order", command.Sorting?.FirstOrDefault().SortExpression),
            ("distincton", command.DistinctOn?.Expression),
        };
        var segments = new List<Segment>
        {
            Seg("select", command.ProjectionExpression, "select"),
            Seg("where", command.Condition, "where"),
            Seg("order", command.Sorting?.FirstOrDefault().SortExpression, "order"),
            Seg("distincton", command.DistinctOn?.Expression, "distincton"),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        AssertSegmentsExactlyOnce(events, authored, segments);
    }

    [Fact]
    public void FreshPrepare_SharedNodeAtTwoPositions_ShouldVisitBothOccurrences()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var parameter = Expression.Parameter(typeof(TraversalEntity), "x");
        var gate = Expression.GreaterThan(
            Expression.Property(parameter, nameof(TraversalEntity.Id)),
            Expression.Constant(0L));
        var sharedBody = Expression.AndAlso(gate, gate);
        var shared = Expression.Lambda<Func<TraversalEntity, bool>>(sharedBody, parameter);

        var command = ctx.From<TraversalEntity>()
            .Where(shared)
            .Select(x => x.Id);

        var authored = new List<(string, Expression?)>
        {
            ("select", command.ProjectionExpression),
            ("where", command.Condition),
        };
        var segments = new List<Segment>
        {
            Seg("select", command.ProjectionExpression, "select"),
            Seg("where", command.Condition, "where"),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        AssertSegmentsExactlyOnce(events, authored, segments);
        events.Count(e => ReferenceEquals(e.Node, gate))
            .Should().Be(2, "the same node instance at two source positions is two occurrences, not one");
    }

    [Fact]
    public void FreshPrepare_CreatedReplacementNode_ShouldBeExcludedFromTheSourceMetric()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .Where(x => x.Name != null && (x.Name + "a") != "b")
            .Select(x => x.Id);

        var authored = new List<(string, Expression?)>
        {
            ("select", command.ProjectionExpression),
            ("where", command.Condition),
        };
        var segments = new List<Segment>
        {
            Seg("select", command.ProjectionExpression, "select"),
            Seg("where", command.Condition, "where"),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        AssertSegmentsExactlyOnce(events, authored, segments);
        events.Should().OnlyContain(e => !e.Node.ToString().Contains("Concat", StringComparison.Ordinal),
            "a replacement node created during preparation is not a source occurrence");
    }

    [Fact]
    public void FreshPrepare_XmlNodesApply_ShouldReportSourceOnceAndDerivedSeparately()
    {
        using var ctx = new SqlServerDataContext(
            "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True",
            new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .CrossApply(x => SqlFunctions.SqlServer.xml_nodes(x.Name, "/root/item"))
            .Select(p => new { Id = p.Item1.Id });
        var applySource = command.Joins![0].ApplySource;

        var authored = new List<(string, Expression?)>
        {
            ("sources", applySource),
            ("select", command.ProjectionExpression),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        var xmlOperand = command.Joins![0].From.XmlNodes?.Operand;
        var segments = new List<Segment>
        {
            Seg("sources", applySource, "sources"),
            Seg("from-xmlOperand", xmlOperand, null),
            Seg("select", command.ProjectionExpression, "select"),
        };

        AssertSegmentsExactlyOnce(events, authored, segments);
        events.Should().NotContain(e => e.Clause == "outerrefs",
            "the OuterReferences emission replays the producing slice instead of visiting the registered expression again");
        events.Should().Contain(e => e.Node.Type.Name.Contains("OuterRefMarker", StringComparison.Ordinal),
            "the rewritten xml_nodes operand is a preparation-created OuterRefMarker tree");
    }

    [Fact]
    public void FreshPrepare_ApplySubquery_ShouldReportSourceOnceAndDerivedSeparately()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .CrossApply(x => ctx.From<TraversalEntity>().Where(y => y.Id == x.Id).Select(y => new { y.Id }))
            .Select(p => new { Left = p.Item1.Id, Right = p.Item2.Id });
        var applySource = command.Joins![0].ApplySource;
        var authoredWhereLambda = CollectNodes(applySource).OfType<LambdaExpression>()
            .FirstOrDefault(l => l.Parameters.Count == 1
                && l.Parameters[0].Type == typeof(TraversalEntity)
                && l.Body is BinaryExpression { NodeType: ExpressionType.Equal });

        var authored = new List<(string, Expression?)>
        {
            ("sources", applySource),
            ("select", command.ProjectionExpression),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        var child = command.Joins![0].From.SubQuery;
        var segments = new List<Segment>
        {
            Seg("child-select", child?.ProjectionExpression, "sources"),
            new Segment
            {
                Id = "child-where",
                Root = child?.Condition,
                CollectorRoot = authoredWhereLambda,
                AnchorClause = "where",
                ExpectedAuthoredRoot = "sources",
            },
            Seg("sources", applySource, "sources"),
            Seg("select", command.ProjectionExpression, "select"),
        };

        AssertSegmentsExactlyOnce(events, authored, segments);
        events.Should().NotContain(e => e.Clause == "outerrefs",
            "the OuterReferences emission replays the producing slice instead of visiting the registered expression again");
        events.Should().Contain(e => e.Node.Type.Name.Contains("OuterRefMarker", StringComparison.Ordinal),
            "the rewritten child condition operand is a preparation-created OuterRefMarker tree");
    }

    [Fact]
    public void FreshPrepare_ApplyTableFunction_ShouldReportSourceOnceAndDerivedSeparately()
    {
        using var ctx = CreatePostgresContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<TraversalEntity>()
            .CrossApply(x => ctx.From(() => TraversalTvf.Echo(x.Id)))
            .Select(p => new { Left = p.Item1.Id, Right = p.Item2.Id });
        var applySource = command.Joins![0].ApplySource;

        var authored = new List<(string, Expression?)>
        {
            ("sources", applySource),
            ("select", command.ProjectionExpression),
        };

        var events = CaptureVisits(() => command.PrepareCommand(false, token));

        var child = command.Joins![0].From.SubQuery;
        var tableFunction = command.Joins![0].From.TableFunction ?? child?.From?.TableFunction;
        var segments = new List<Segment>
        {
            Seg("preparent-tfCall", tableFunction?.Call, null),
        };
        if (child?.SelectList is { Length: > 0 } selectList)
        {
            for (var i = 0; i < selectList.Length; i++)
                segments.Add(Seg($"preparent-childSelect{i}", selectList[i].Expression, null));
        }

        segments.Add(Seg("sources", applySource, "sources"));
        segments.Add(Seg("select", command.ProjectionExpression, "select"));

        AssertSegmentsExactlyOnce(events, authored, segments);
        events.Should().NotContain(e => e.Clause == "outerrefs",
            "the OuterReferences emission replays the producing slice instead of visiting the registered expression again");
        events.Should().Contain(e => e.Node.Type.Name.Contains("OuterRefMarker", StringComparison.Ordinal),
            "the rewritten table-function argument is a preparation-created OuterRefMarker tree");
    }

    [Fact]
    public void NavigationAndCompositeSiblings_ShouldConsumeEachPositionOnce()
    {
        using var ctx = CreateSqliteContext();
        ctx.From<TraversalEntity>();
        var source = NavigationSource(ctx);
        var offset = 7L;
        var command = source
            .Where(i => i.Owner!.Name != "absent" && i.Id > offset)
            .OrderBy(i => i.Owner!.Name)
            .Select(i => new
            {
                i.Id,
                OwnerLabel = i.Owner!.Name,
                Sum = i.Id + i.ParentId,
                Diff = i.Id - i.ParentId,
                Nested = i.Id > 0 ? Math.Abs((int)(i.Id - offset)) : (int)i.ParentId,
                Lifted = (long?)i.Owner!.Id ?? 0
            });

        var projection = command.ProjectionExpression!;
        var predicate = command.Condition!;
        var order = command.Sorting![0].SortExpression!;
        var events = CaptureVisits(() => command.PrepareCommand(false, TestContext.Current.CancellationToken));
        foreach (var (clause, root) in new[] { ("select", (Expression)projection), ("where", predicate), ("order", order) })
        {
            var expected = CollectNodes(root);
            var actual = events.Where(e => e.Clause == clause && expected.Contains(e.Node)).Select(e => e.Node);
            actual.Should().Equal(expected, $"each authored edge in {clause} has exactly one owner");
        }
        command.Joins.Should().ContainSingle();
        var analysis = command.EnsureAnalysis();
        analysis.SlotSources.Should().HaveCount(2);
        var rebuilt = QueryAnalysis.Rebuild(command);
        analysis.Body!.Matches(rebuilt.Body!).Should().BeTrue();
        analysis.Body.Fingerprint.Should().Be(rebuilt.Body!.Fingerprint);
    }

    [Fact]
    public void SameTypedReferences_ShouldRetainTheAliasOfEveryProjectedOperand()
    {
        using var ctx = CreateSqliteContext();
        ctx.From<TraversalEntity>();
        NavigationSource(ctx);
        var a = ctx.From<TraversalChild>().Select(i => new
        {
            First = i.Owner!.Name, Second = i.Reviewer!.Name, Chosen = i.Owner.Name
        });
        var b = ctx.From<TraversalChild>().Select(i => new
        {
            First = i.Owner!.Name, Second = i.Reviewer!.Name, Chosen = i.Reviewer.Name
        });
        var left = a.EnsureAnalysis().Body!;
        var right = b.EnsureAnalysis().Body!;
        left.Matches(right).Should().BeFalse("only the alias of the third operand differs");
        left.Matches(QueryAnalysis.Rebuild(a).Body!).Should().BeTrue();
        right.Matches(QueryAnalysis.Rebuild(b).Body!).Should().BeTrue();
    }

    [Fact]
    public void NavigationFirstUsedByGrouping_ShouldProduceOneJoinForGroupHavingAndOrder()
    {
        using var ctx = CreateSqliteContext();
        ctx.From<TraversalEntity>();
        var query = NavigationSource(ctx)
            .GroupBy(i => new { i.Owner!.Name, Delta = i.Id - i.ParentId })
            .Having(i => i.Owner!.Name != null && SqlFunctions.Sql.count() > 0)
            .OrderBy(i => i.Owner!.Name)
            .Select(i => new { Count = SqlFunctions.Sql.count() });
        var authored = new (string Clause, Expression Root)[]
        {
            ("group", query.GroupBy!), ("having", query.Having!), ("order", query.Sorting![0].SortExpression!)
        };
        var events = CaptureVisits(() => query.PrepareCommand(false, TestContext.Current.CancellationToken));
        foreach (var (clause, root) in authored)
        {
            var expected = CollectNodes(root);
            events.Where(e => e.Clause == clause && expected.Contains(e.Node)).Select(e => e.Node)
                .Should().Equal(expected);
        }
        query.Joins.Should().ContainSingle();
        var column = (MemberExpression)query.GroupingList![0].Expression!;
        column.Expression.Should().BeSameAs(query.Joins![0].SourceParameter);
        query.EnsureAnalysis().Body!.Matches(QueryAnalysis.Rebuild(query).Body!).Should().BeTrue();
    }

    [Fact]
    public void ProjectionSort_ShouldReplayTheComputedColumnWithItsSlots()
    {
        using var ctx = CreateSqliteContext();
        ctx.From<TraversalEntity>();
        var factor = 3L;
        var query = NavigationSource(ctx)
            .Select(i => new { Label = i.Owner!.Name, Rank = (i.Id - i.ParentId) * factor })
            .OrderByDescending(row => row.Rank);
        var select = query.ProjectionExpression!;
        var order = query.Sorting![0].SortExpression!;
        var events = CaptureVisits(() => query.PrepareCommand(false, TestContext.Current.CancellationToken));
        foreach (var (clause, root) in new[] { ("select", (Expression)select), ("order", order) })
        {
            var expected = CollectNodes(root);
            events.Where(e => e.Clause == clause && expected.Contains(e.Node)).Select(e => e.Node)
                .Should().Equal(expected);
        }
        var analysis = query.EnsureAnalysis();
        analysis.SlotSources.Should().HaveCount(2);
        analysis.Body!.Matches(QueryAnalysis.Rebuild(query).Body!).Should().BeTrue();
    }

    [Fact]
    public void Navigation_ShouldNotDispatchIndependentVisitorsIntoSharedScalarOperands()
    {
        using var ctx = CreateSqliteContext();
        ctx.From<TraversalEntity>();
        var source = NavigationSource(ctx);
        Expression<Func<TraversalChild, TraversalResult>> template =
            i => new TraversalResult { Label = i.Owner!.Name, Value = i.Id - i.ParentId };
        var init = (MemberInitExpression)template.Body;
        var assignment = (MemberAssignment)init.Bindings[1];
        var operand = new VisitProbe(assignment.Expression);
        var body = init.Update(init.NewExpression, [init.Bindings[0], assignment.Update(Expression.Add(operand, operand))]);
        var query = source.Select(template.Update(body, template.Parameters));
        operand.Reads = 0;
        var events = CaptureVisits(() => query.PrepareCommand(false, TestContext.Current.CancellationToken));

        operand.Reads.Should().Be(2, "the same operand is used twice, with one physical dispatch per position");
        events.Count(e => ReferenceEquals(e.Node, assignment.Expression)).Should().Be(2);
        var analysis = query.EnsureAnalysis();
        CaptureVisits(() => query.EnsureAnalysis().Should().BeSameAs(analysis)).Should().BeEmpty();
        operand.Reads.Should().Be(2);
    }

    // Count actual visitor dispatches independently of QueryIrDiagnostics. A structural
    // visitor sees an opaque node; lowering reduces it to the ordinary scalar expression.
    private sealed class VisitProbe(Expression value) : Expression
    {
        public int Reads { get; set; }
        public override ExpressionType NodeType => ExpressionType.Extension;
        public override Type Type => value.Type;
        public override bool CanReduce => true;
        public override Expression Reduce() { Reads++; return value; }
        protected override Expression VisitChildren(ExpressionVisitor visitor) { Reads++; return this; }
    }

    public sealed class TraversalResult
    {
        public string? Label { get; set; }
        public long Value { get; set; }
    }

    private static EntityBuilder<TraversalChild> NavigationSource(SqliteDataContext ctx)
        => ctx.From<TraversalChild>(b => b.HasOne(i => i.Owner, i => i.ParentId)
            .HasOne(i => i.Reviewer, i => i.ReviewerId));

    [SqlTable("traversal_child")]
    public sealed class TraversalChild
    {
        [Key] public long Id { get; set; }
        public long ParentId { get; set; }
        public TraversalEntity? Owner { get; set; }
        public long ReviewerId { get; set; }
        public TraversalEntity? Reviewer { get; set; }
    }

    [Fact]
    public void Reuse_CurrentIr_ShouldReadNoExpressionTree()
    {
        ResetCache();
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var ids = new List<long> { 1 };
        var lookup = new Dictionary<long, string> { [1] = "a" };
        var command = ctx.From<TraversalEntity>()
            .Where(x => ids.Contains(x.Id) && lookup[x.Id] == "a")
            .Select(x => x.Id);

        var first = ctx.GetPreparedQueryCommand(command, false, true, token);
        first.Should().NotBeNull();
        command.IsPrepared.Should().BeTrue();
        command.Prep!.HasWhereValueSites.Should().BeTrue(
            "fresh preparation records the value sites of the captured collections");
        command.Prep.WhereValueRuntime.Should().NotBeNull(
            "fresh preparation stores a compiled evaluator for the recorded sites");
        var analysis = command.Prep.Analysis;

        var refreshEvents = CaptureVisits(() =>
        {
            command.RefreshInValuesShape();
            command.EnsureAnalysis().Should().BeSameAs(analysis,
                "the current IR stays the same object while its shape is unchanged");
        });
        refreshEvents.Should().BeEmpty(
            "refresh of a current IR must not walk any source expression node");

        var reuseEvents = CaptureVisits(() =>
        {
            var second = ctx.GetPreparedQueryCommand(command, false, true, token);
            second.Should().NotBeNull();
        });
        reuseEvents.Should().BeEmpty(
            "reusing the current IR must not read the source expression tree");
    }

    private static void ResetCache() => DataContextCache.Clear();

    private sealed class NodeCollector : ExpressionVisitor
    {
        internal List<Expression> Nodes { get; } = [];

        public override Expression? Visit(Expression? node)
        {
            if (node is null)
                return null;
            Nodes.Add(node);
            return base.Visit(node);
        }
    }
}

internal static class TraversalTvf
{
    public static TvfEntityBuilder<TraversalEntity> Echo(long id) => new("traversal_tvf");
}

[SqlTable("traversal_entity")]
public sealed class TraversalEntity
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("tags")]
    public string[] Tags { get; set; } = [];
}
