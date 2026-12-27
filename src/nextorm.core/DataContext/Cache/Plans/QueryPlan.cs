using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Canonical, hashable description of a query, used as the key of the plan cache.
/// </summary>
public sealed class QueryPlan : IEquatable<QueryPlan>
{
    /// <summary>
    /// The query command this plan describes. <see cref="GetCacheVersion()"/> replaces it with a cache
    /// clone. When the plan carries a packed shape, that clone is a metadata skeleton: the packed
    /// token stream carries the expression identity, so the expression graphs are released while types,
    /// flags, list shapes and CTE/reference structure stay.
    /// </summary>
    public QueryCommand QueryCommand;
    private readonly string? _sql;
    private readonly ReadOnlyMemory<string> _rawParameterNames;
    private readonly RenderedSqlPlanShape? _renderedShape;
    // The hash is frozen at construction: GetCacheVersion() swaps QueryCommand for a cache clone, so
    // plan identity must not change. A readonly field keeps GetHashCode stable for a dictionary key.
    private readonly int _hashPlan;
    private readonly PlanMappingIdentity _mapping;
    private readonly object? _dialect;
    // The packed identity stream from the command's QueryAnalysis (built by the preparer, via
    // EnsureAnalysis when the command is prepared). Null means no identity: the plan compares by
    // reference only and is never cached. Live capture handles stay on the command's analysis and
    // are never retained here; only the immutable packed stream is kept.
    private PackedShapeTokens? _shape;
    // Eager-load strategy/shape and collection-slot shape, captured for the same frozen-identity
    // reason as _hashPlan.
    private readonly EagerLoadMode _eagerLoadMode;
    private readonly EagerLoadShape _eagerLoadShape;
    private readonly CollectionSlotShape _collectionSlotShape;
    // #559 B-02 round 3 (B02-MERGED-LAYOUT-IDENTITY): the placeholder grouping of this
    // command's capture occurrences (which occurrences share one rendered placeholder),
    // hashed from slot identity + live receiver identity at construction. Two invocations
    // of one shape whose merged/split layouts differ are different plan variants and must
    // never share a cache cell. Only the int stamp is retained — never the handles.
    private readonly int _layoutStamp;

    /// <summary>
    /// #559 B-02 round 10: this variant was published through the render-first path for a
    /// repeated slot with distinct receivers. Its SQL is fully determined by fingerprint +
    /// stamp, so the fingerprint-path twin of the same layout may alias to it (and vice
    /// versa) instead of publishing a duplicate cell.
    /// </summary>
    internal bool IsRenderedLayoutVariant { get; set; }

    /// <summary>The bucket key this plan is stored under: fingerprint for fluent plans
    /// (including rendered-shape ones), the full hash for raw-SQL override plans.</summary>
    internal int BucketKey => _forcedHash ?? (_shape is not null && (_sql is null || _renderedShape is not null)
        ? _shape.Fingerprint
        : _hashPlan);
    // Test-only collision seam: when set, ComputeHash returns it verbatim.
    private readonly int? _forcedHash;
    private bool _isCacheVersion;
    internal bool NeedsSeparateRawRecipe { get; private set; }
    internal bool RequiresWeakOwner { get; private set; }

    /// <summary>
    /// Captures a canonical, hashable description of <paramref name="cmd"/> and computes its stable
    /// hash. Used as the key of the plan cache.
    /// </summary>
    /// <param name="cmd">The command to describe.</param>
    /// <param name="sql">The generated SQL, which participates in the hash when known.</param>
    public QueryPlan(QueryCommand cmd, string? sql)
        : this(cmd, sql, default(ReadOnlyMemory<string>))
    {
    }

    internal QueryPlan(QueryCommand cmd, string? sql, ReadOnlyMemory<string> rawParameterNames,
        RenderedSqlPlanShape? renderedShape = null)
        : this(cmd, sql, rawParameterNames, renderedShape, cmd.IsPrepared ? cmd.EnsureAnalysis() : null)
    {
    }

    internal QueryPlan(QueryCommand cmd, string? sql, ReadOnlyMemory<string> rawParameterNames,
        RenderedSqlPlanShape? renderedShape, QueryAnalysis? analysis)
    {
        QueryCommand = cmd;
        _sql = sql;
        _rawParameterNames = rawParameterNames;
        _renderedShape = renderedShape;
        _shape = analysis?.Shape;
        _mapping = cmd.PlanMapping;
        _dialect = cmd.PlanDialect;
        _eagerLoadMode = cmd.ResolvedEagerLoadMode;
        _eagerLoadShape = cmd.EagerLoadShape;
        _collectionSlotShape = cmd.CollectionSlotShape;
        // #559 B-02 round 11: the stamp always reflects the actual grouping (rendered
        // values are reused from the analysis' slot-read record, so no getter is
        // evaluated twice for identity + render in one preparation).
        _layoutStamp = GetLayout(analysis, cmd).Stamp;
        _hashPlan = ComputeHash(cmd, sql, _shape);
    }

    /// <summary>
    /// Test-only construction path: builds a plan whose stable hash is supplied by the caller and
    /// honoured by <c>ComputeHash</c>. It is never used by the production path; the tests reach it
    /// through <c>InternalsVisibleTo</c> to drive a real <see cref="QueryPlanStore"/> hash collision.
    /// </summary>
    /// <param name="cmd">The command to describe.</param>
    /// <param name="sql">The generated SQL, which participates in equality.</param>
    /// <param name="forcedHash">The hash to freeze into the plan, so two unequal plans can share one.</param>
    internal QueryPlan(QueryCommand cmd, string? sql, int forcedHash)
    {
        QueryCommand = cmd;
        _sql = sql;
        _shape = cmd.IsPrepared ? cmd.EnsureAnalysis().Shape : null;
        _mapping = cmd.PlanMapping;
        _dialect = cmd.PlanDialect;
        _forcedHash = forcedHash;
        _eagerLoadMode = cmd.ResolvedEagerLoadMode;
        _eagerLoadShape = cmd.EagerLoadShape;
        _collectionSlotShape = cmd.CollectionSlotShape;
        _hashPlan = ComputeHash(cmd, sql, _shape);
    }

    private int ComputeHash(QueryCommand cmd, string? sql, PackedShapeTokens? shape)
    {
        if (_forcedHash is int forced)
        {
            return forced;
        }

        if (sql is not null)
        {
            unchecked
            {
                var hash = new XxHash32();
                // The packed stream is the only structural identity: a command without one
                // hashes by reference and never matches another plan.
                if (shape is not null)
                    hash.Add(shape.Fingerprint);
                else
                    hash.Add(RuntimeHelpers.GetHashCode(cmd));
                // Eager-load, collection-slot and component identity are already tokens in the
                // packed stream, so they are not hashed again here.
                hash.Add(sql);
                hash.Add(_layoutStamp);
                if (_renderedShape is not null)
                    hash.Add(_renderedShape.GetHashCode());
                foreach (var name in _rawParameterNames.Span)
                {
                    hash.Add(name);
                }
                return hash.ToHashCode();
            }
        }
        // Fingerprint-probe searches address the bucket by the bare fingerprint, so the
        // stored bucket key must stay the fingerprint itself; layout discrimination for
        // that probe happens in CanShareProgram/Equals via _layoutStamp (round 3).
        return shape?.Fingerprint ?? RuntimeHelpers.GetHashCode(cmd);
    }

    /// <summary>
    /// Returns the hash captured when the plan was constructed, keeping plan identity stable even
    /// after <see cref="GetCacheVersion()"/> swaps in an equal command clone.
    /// </summary>
    /// <returns>The stable plan hash.</returns>
    public override int GetHashCode() => _hashPlan;

    /// <summary>
    /// Determines whether <paramref name="obj"/> is a plan equal to this one.
    /// </summary>
    /// <param name="obj">The object to compare with, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="obj"/> is an equal <see cref="QueryPlan"/>.</returns>
    public override bool Equals(object? obj)
    {
        return Equals(obj as QueryPlan);
    }

    /// <summary>
    /// Determines whether another plan has the same SQL and an equivalent query command.
    /// </summary>
    /// <param name="obj">The plan to compare with, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the plans are equal.</returns>
    public bool Equals(QueryPlan? obj)
    {
        // A command that is executed repeatedly reuses its memoized key instance, so the plan store
        // compares the very same object on every warm lookup: reference identity is a full match.
        if (ReferenceEquals(this, obj)) return true;
        if (obj is null) return false;

        // #559 B-02 round 10: a fingerprint-path plan (no SQL/rendered shape) and the
        // render-first twin of the same layout (flagged IsRenderedLayoutVariant) are the
        // same canonical variant — their SQL is determined by fingerprint + stamp — so
        // they compare equal here instead of publishing duplicate cells. Unflagged
        // rendered-shape plans (unkeyed-SQL shapes) never cross-match.
        var sqlCompatible = _sql == obj._sql
            || ((_sql is null || obj._sql is null)
                && (IsRenderedLayoutVariant || obj.IsRenderedLayoutVariant)
                && (_renderedShape is not null || obj._renderedShape is not null));
        var renderedCompatible = _renderedShape is null || obj._renderedShape is null
            || Equals(_renderedShape, obj._renderedShape);

        return sqlCompatible
            && renderedCompatible
            && _layoutStamp == obj._layoutStamp
            && HasRawParameterNames(obj._rawParameterNames)
            && MatchesContext(obj._mapping, obj._dialect, obj._eagerLoadMode, obj._eagerLoadShape, obj._collectionSlotShape)
            && CommandEquals(obj);
    }

    private bool MatchesContext(PlanMappingIdentity mapping, object? dialect, EagerLoadMode mode,
        EagerLoadShape eager, CollectionSlotShape slots)
        => _mapping == mapping && Equals(_dialect, dialect) && _eagerLoadMode == mode
            && _eagerLoadShape.Equals(eager) && _collectionSlotShape.Equals(slots);

    /// <summary>
    /// Whether the command produced a packed identity stream. A plan without one is never cached:
    /// the planner refuses to store it rather than falling back to a structural comparison.
    /// </summary>
    internal bool HasPreparedKey => _shape is not null;

    internal PackedShapeTokens? Program => _shape;

    internal int LayoutStamp => _layoutStamp;

    /// <summary>
    /// #559 B-02 round 11: cross-path canonical equivalence for render-first variants.
    /// A flagged rendered-layout plan and its fingerprint-path twin (same fingerprint and
    /// layout stamp) are one canonical variant even though their packed shapes differ by
    /// cache-version rewriting, which neither Matches nor CanAdopt bridges.
    /// </summary>
    internal bool SharesCanonicalVariantWith(QueryPlan other)
    {
        if (_layoutStamp != other._layoutStamp
            || _shape?.Fingerprint != other._shape?.Fingerprint
            || (!IsRenderedLayoutVariant && !other.IsRenderedLayoutVariant)
            || !MatchesContext(other._mapping, other._dialect, other._eagerLoadMode, other._eagerLoadShape, other._collectionSlotShape))
            return false;

        // #559 B-02 round 11: when both sides know their rendered SQL it must match
        // verbatim — raw-stamp equality alone conflates layouts that only differ after
        // converter normalization (equal-first vs conflict normalized layouts).
        var mine = _sql ?? _renderedShape?.Factory.CommandText;
        var theirs = other._sql ?? other._renderedShape?.Factory.CommandText;
        return mine is null || theirs is null || mine == theirs;
    }

    internal bool CanShareProgram(QueryCommand command, PackedShapeTokens shape)
        => _isCacheVersion && !RequiresWeakOwner && _sql is null && _renderedShape is null
            && _rawParameterNames.IsEmpty && _shape is not null
            && _layoutStamp == GetLayout(command.IsPrepared ? command.EnsureAnalysis() : null, command).Stamp
            && MatchesContext(command.PlanMapping, command.PlanDialect, command.ResolvedEagerLoadMode,
                command.EagerLoadShape, command.CollectionSlotShape)
            && _shape.CanAdopt(shape);

    /// <summary>
    /// The placeholder grouping of an analysis's capture occurrences, mirroring the
    /// renderer's de-duplication (<see cref="BaseExpressionVisitor.TryAddCapturedParameter"/>):
    /// occurrences of one slot share a placeholder iff their normalized values are equal.
    /// Same live receiver instances reuse the renderer's cached read (no extra evaluation);
    /// distinct receivers are compared by reading the slot value once per occurrence, only
    /// when the slot repeats. A throwing read never groups (the render/binder surfaces the
    /// getter exception at its own stage). This is the single layout assignment shared by
    /// the plan stamp and the binder occurrence map (#559 B-02 round 5).
    /// </summary>
    internal static (int Stamp, int[] Groups, object?[] Values, bool[] HasValue) GetLayout(
        QueryAnalysis? analysis, IQueryRegistry? registry)
    {
        if (analysis is null)
            return (0, [], [], []);

        // One layout computation per analysis: plan key, store probe and binder map share
        // the same slot-value reads, so a repeated-slot getter is evaluated once per
        // preparation for grouping and the binder reuses those reads at bind time.
        return analysis.LayoutCache ??= ComputeLayout(analysis, registry);
    }

    internal static (int Stamp, int[] Groups, object?[] Values, bool[] HasValue) ComputeLayout(
        QueryAnalysis? analysis, IQueryRegistry? registry)
    {
        if (analysis is null || analysis.Captures.Length == 0)
            return (0, [], [], []);

        var captures = analysis.Captures;
        var handles = analysis.Handles;
        var groupOf = new int[captures.Length];
        var values = new object?[captures.Length];
        var hasValue = new bool[captures.Length];
        var groups = 0;

        object? ReadValue(int index)
        {
            if (hasValue[index])
                return values[index];
            hasValue[index] = true;
            // #559 B-02 round 11: values the renderer already evaluated for this
            // analysis are reused verbatim — grouping never re-reads a getter the
            // render just evaluated in this preparation.
            if (analysis.SlotReadValues is { } recorded && recorded.TryGetValue(index, out var recordedValue))
            {
                values[index] = recordedValue;
                return values[index];
            }
            try
            {
                values[index] = ValueExpressionAccessor.ReadSlot(captures[index], handles[index]!, registry!);
            }
            catch (Exception)
            {
                values[index] = null;
                hasValue[index] = false;
            }
            return values[index];
        }

        var hash = new HashCode();
        for (var i = 0; i < captures.Length; i++)
        {
            var group = -1;
            for (var j = 0; j < i; j++)
            {
                if (!SameSlot(captures[j], captures[i])
                    || j >= handles.Length || i >= handles.Length)
                    continue;

                var sameReceiver = ReferenceEquals(handles[j], handles[i]);
                if (sameReceiver && handles[i] is not null)
                {
                    group = groupOf[j];
                    break;
                }

                if (Equals(ReadValue(j), ReadValue(i)) && hasValue[j] && hasValue[i])
                {
                    group = groupOf[j];
                    break;
                }
            }

            if (group < 0)
                group = groups++;

            groupOf[i] = group;
            hash.Add(group);
        }

        return (hash.ToHashCode(), groupOf, values, hasValue);
    }

    /// <summary>
    /// Whether one capture slot occurs with at least two distinct live receivers
    /// (#559 B-02 round 7). For such shapes the renderer's de-duplication grouping depends
    /// on normalized values the raw stamp cannot reproduce pre-render, so the planner
    /// renders first and keys the variant by the actual rendered layout instead.
    /// </summary>
    internal static bool HasRepeatedSlotDistinctReceivers(QueryAnalysis? analysis)
    {
        if (analysis is null || analysis.Captures.Length < 2)
            return false;

        var captures = analysis.Captures;
        var handles = analysis.Handles;
        for (var i = 0; i < captures.Length; i++)
        {
            if (i >= handles.Length || handles[i] is null)
                continue;

            for (var j = 0; j < i; j++)
            {
                if (j < handles.Length && handles[j] is not null
                    && !ReferenceEquals(handles[j], handles[i])
                    && SameSlot(captures[j], captures[i]))
                    return true;
            }
        }

        return false;
    }

    private static bool SameSlot(ShapeCapture left, ShapeCapture right)
    {
        if (left.ClosureType != right.ClosureType || left.Path.Length != right.Path.Length)
            return false;

        for (var i = 0; i < left.Path.Length; i++)
        {
            if (!ReferenceEquals(left.Path[i], right.Path[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Compares the two packed identity streams token by token. A plan without a stream never
    /// matches another plan.
    /// </summary>
    private bool CommandEquals(QueryPlan other)
    {
        if (_shape is null || other._shape is null)
            return ReferenceEquals(this, other);

        if (_shape.Matches(other._shape))
            return true;

        // #559 B-02 round 11: cross-path twins compare a cache-version-rewritten shape
        // against a fresh one; adoption (the CanShareProgram predicate) is the equality
        // for flagged render-first variants, in either direction.
        return (IsRenderedLayoutVariant || other.IsRenderedLayoutVariant)
            && (_shape.CanAdopt(other._shape) || other._shape.CanAdopt(_shape));
    }

    internal bool HasRawParameterNames(ReadOnlyMemory<string> names)
        => _rawParameterNames.Equals(names) || _rawParameterNames.Span.SequenceEqual(names.Span);

    internal bool HasRenderedShape(RenderedSqlPlanShape? shape) => Equals(_renderedShape, shape);

    /// <summary>
    /// Replaces <see cref="QueryCommand"/> with a cache clone whose build-time state has been released,
    /// so the plan can be stored in the cache without retaining the original query tree. A plan with a
    /// packed stream skeletonizes the clone; the remaining plans keep the equal detached clone. The
    /// plan's hash is unchanged, preserving its identity as a dictionary key.
    /// </summary>
    /// <returns>This plan, after the command has been swapped for its cache clone.</returns>
    public QueryPlan GetCacheVersion() => GetCacheVersion(detachSqlExpressions: false, captureSlots: false, out _);

    internal QueryPlan GetSqlCacheVersion() => GetCacheVersion(detachSqlExpressions: true, captureSlots: false, out _);

    /// <summary>
    /// SQL cache version that also returns the publication capture slots of the live command, so the
    /// miss path can build the invocation binder from them before the skeleton swap.
    /// </summary>
    internal QueryPlan GetSqlCacheVersion(out ShapeCapture[]? preparedCaptures)
        => GetCacheVersion(detachSqlExpressions: true, captureSlots: true, out preparedCaptures);

    private QueryPlan GetCacheVersion(bool detachSqlExpressions, bool captureSlots, out ShapeCapture[]? preparedCaptures)
    {
        preparedCaptures = null;

        // The same plan key can be stored more than once (the shared store is cleared and a
        // reused command repopulates it), and after the first call the command is already the
        // detached cache clone — cloning again would be wasted work and a clone of a clone.
        if (_isCacheVersion)
            return this;

        // Publication slots come from the live command's analysis, read before the swap below:
        // the skeleton clone carries no analysis (and no live handles).
        if (captureSlots && _shape is not null && QueryCommand.IsPrepared)
            preparedCaptures = QueryCommand.Prep?.Result?.Captures ?? QueryCommand.EnsureAnalysis().Captures;

        var newCmd = QueryCommand.CloneForCache();
        if (detachSqlExpressions)
        {
            NeedsSeparateRawRecipe = newCmd.DetachSqlPlanKey(out var requiresWeakOwner);
            RequiresWeakOwner = requiresWeakOwner;
            if (_shape is not null)
            {
                // Detach the packed payloads the same way the clone's expressions were detached:
                // descriptors become their SQL-plan keys and mutable arrays are cloned.
                var rewriter = new QueryCommand.SqlKeyExpressionRewriter();
                _shape = _shape.ForCache(rewriter);
                RequiresWeakOwner |= rewriter.RequiresWeakOwner;
            }
        }

        if (_shape is not null && newCmd.IsPrepared)
        {
            newCmd.SkeletonizeForPreparedKey();
            // A separate raw recipe must be built from the live command: the key no longer renders.
            NeedsSeparateRawRecipe = true;
        }

        QueryCommand = newCmd;
        _isCacheVersion = true;
        return this;
    }
}
