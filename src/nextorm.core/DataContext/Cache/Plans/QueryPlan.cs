using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Canonical, hashable description of a query, used as the key of the plan cache.
/// </summary>
public sealed class QueryPlan : IEquatable<QueryPlan>
{
    /// <summary>
    /// The query command this plan describes. <see cref="GetCacheVersion()"/> replaces it with a cache
    /// clone. When the plan carries a prepared IR key, that clone is a metadata skeleton: the packed
    /// token stream carries the expression identity, so the expression graphs are released while types,
    /// flags, list shapes and CTE/reference structure stay.
    /// </summary>
    public QueryCommand QueryCommand;
    private readonly string? _sql;
    private readonly ReadOnlyMemory<string> _rawParameterNames;
    private readonly RenderedSqlPlanShape? _renderedShape;
    // QueryPlan is used as a dictionary key (DataContext.QueryPlanCache, InMemoryDataContext._cmdIdx).
    // The hash is captured from the state at construction and then frozen: GetCacheVersion() swaps
    // QueryCommand/_keyState for a cache clone (see QueryCommand.CloneForCache), so plan identity —
    // and therefore the hash — must not change. Keeping it in a readonly field makes GetHashCode
    // stable even after GetCacheVersion() mutates the plan, which a dictionary key requires.
    private readonly int _hashPlan;
    private readonly PlanMappingIdentity _mapping;
    private readonly object? _dialect;
    // Phase 3b: the prepared-command IR key. A probe plan carries no IR object (null); the stored cache
    // version carries the packed token stream, which then replaces the structural command comparison.
    // A plan whose probe shape is not representable has HasPreparedKey=false and is never cached.
    // One reference field holds the probe and stored states, so the probe object does not grow.
    private object? _keyState;
    // Whether the probe walk produced a prepared IR shape. A false plan has no identity stream: it
    // compares by reference only and QueryPlanner refuses to store it.
    private readonly bool _hasPreparedKey;
    // The process-wide unique probe generation this plan's constructor published. The thread-static
    // probe buffer still belongs to that probe only while the current thread's generation matches; a
    // later probe or another thread keeps the guarded refresh recipe instead of binding stale values.
    private readonly int _probeGeneration;
    // The resolved eager-load strategy and the structural eager-load graph are captured here (not only
    // read back from the command) so plan identity stays stable after GetCacheVersion swaps in an equal
    // clone, exactly like _hashPlan.
    private readonly EagerLoadMode _eagerLoadMode;
    private readonly EagerLoadShape _eagerLoadShape;
    // Structural identity of the collection-valued projection slot graph (#249 / T353): captured here for the
    // same reason as the eager shape — identity must survive GetCacheVersion's equal-clone swap.
    private readonly CollectionSlotShape _collectionSlotShape;
    // Non-null only for the test-only collision seam. When set, ComputeHash returns it verbatim, so
    // the "_hashPlan == ComputeHash(...)" invariant (asserted by GetCacheVersion) holds even for a
    // forced collision; production plans leave it null and hash structurally as before.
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
    {
        QueryCommand = cmd;
        _sql = sql;
        _rawParameterNames = rawParameterNames;
        _renderedShape = renderedShape;
        var hasShape = QueryCommand.PreparedShape.TryCaptureProbe(cmd, out var fingerprint, out _probeGeneration);
        _keyState = null;
        _hasPreparedKey = hasShape;
        _mapping = cmd.PlanMapping;
        _dialect = cmd.PlanDialect;
        _eagerLoadMode = cmd.ResolvedEagerLoadMode;
        _eagerLoadShape = cmd.EagerLoadShape;
        _collectionSlotShape = cmd.CollectionSlotShape;
        _hashPlan = ComputeHash(cmd, sql, hasShape, fingerprint);
    }

    /// <summary>
    /// Test-only construction path: builds a plan whose stable hash is supplied by the caller and
    /// honoured by <c>ComputeHash</c>, so the "<c>_hashPlan == ComputeHash(...)</c>" invariant still
    /// holds. It is never used by the production path; the tests reach it through
    /// <c>InternalsVisibleTo</c> to drive a real <see cref="QueryPlanStore"/> hash collision and prove
    /// the store still falls back to structural <see cref="Equals(QueryPlan?)"/>. No public surface and
    /// no mutable/thread-static switch.
    /// </summary>
    /// <param name="cmd">The command to describe.</param>
    /// <param name="sql">The generated SQL, which participates in equality.</param>
    /// <param name="forcedHash">The hash to freeze into the plan, so two unequal plans can share one.</param>
    internal QueryPlan(QueryCommand cmd, string? sql, int forcedHash)
    {
        QueryCommand = cmd;
        _sql = sql;
        var hasShape = QueryCommand.PreparedShape.TryComputeProbeFingerprint(cmd, out var fingerprint);
        _keyState = null;
        _hasPreparedKey = hasShape;
        _mapping = cmd.PlanMapping;
        _dialect = cmd.PlanDialect;
        _forcedHash = forcedHash;
        _eagerLoadMode = cmd.ResolvedEagerLoadMode;
        _eagerLoadShape = cmd.EagerLoadShape;
        _collectionSlotShape = cmd.CollectionSlotShape;
        _hashPlan = ComputeHash(cmd, sql, hasShape, fingerprint);
    }

    private int ComputeHash(
        QueryCommand cmd, string? sql, bool hasShape, int fingerprint)
    {
        // The test-only forced hash is part of the hash semantics, not a bypass: routing it through
        // ComputeHash keeps _hashPlan == ComputeHash(...) true so GetCacheVersion's invariant assert
        // also holds for a collision-seam plan. Production plans have _forcedHash == null.
        if (_forcedHash is int forced)
        {
            return forced;
        }

        if (sql is not null)
        {
            unchecked
            {
                var hash = new XxHash32();
                // The prepared IR fingerprint is the only structural identity: a non-representable
                // command hashes by reference and never matches another plan.
                if (_keyState is PackedShapeTokens packed)
                    hash.Add(packed.Fingerprint);
                else if (hasShape)
                    hash.Add(fingerprint);
                else
                    hash.Add(RuntimeHelpers.GetHashCode(cmd));
                // The eager strategy/shape are hashed explicitly as well as through the comparer, so the
                // captured plan identity is self-consistent even if a command is later re-cloned.
                hash.Add((int)_eagerLoadMode);
                _eagerLoadShape.AddTo(ref hash);
                _collectionSlotShape.AddTo(ref hash);
                if (cmd.PreparedComponents is { Count: > 0 } preparedComponents)
                {
                    hash.Add(preparedComponents.Count);
                    foreach (var descriptor in preparedComponents)
                        hash.Add(descriptor.StructuralHash);
                }
                else if (cmd.Components is { Count: > 0 } components)
                {
                    hash.Add(components.Count);
                    foreach (var component in components)
                        hash.Add(component.GetHashCode());
                }
                hash.Add(sql);
                if (_renderedShape is not null)
                    hash.Add(_renderedShape.GetHashCode());
                foreach (var name in _rawParameterNames.Span)
                {
                    hash.Add(name);
                }
                return hash.ToHashCode();
            }
        }
        return _keyState is PackedShapeTokens packedState
            ? packedState.Fingerprint
            : hasShape ? fingerprint : RuntimeHelpers.GetHashCode(cmd);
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
        // compares the very same object on every warm lookup: reference identity is a full match and
        // skips the structural query comparison below.
        if (ReferenceEquals(this, obj)) return true;
        if (obj is null) return false;

        return _sql == obj._sql
            && Equals(_renderedShape, obj._renderedShape)
            && HasRawParameterNames(obj._rawParameterNames)
            && MatchesContext(obj._mapping, obj._dialect, obj._eagerLoadMode, obj._eagerLoadShape, obj._collectionSlotShape)
            && CommandEquals(obj);
    }

    private bool MatchesContext(PlanMappingIdentity mapping, object? dialect, EagerLoadMode mode,
        EagerLoadShape eager, CollectionSlotShape slots)
        => _mapping == mapping && Equals(_dialect, dialect) && _eagerLoadMode == mode
            && _eagerLoadShape.Equals(eager) && _collectionSlotShape.Equals(slots);

    // For a normal SQL-free key the fingerprint is derived entirely from the packed stream.
    // Exact equality against a known candidate therefore proves the hash too. Forced hashes,
    // opaque owners and rendered keys still require the ordinary probe.
    internal bool MatchesStagedCommand(QueryCommand command)
        => _sql is null && _renderedShape is null && _rawParameterNames.IsEmpty
            && !_forcedHash.HasValue && !RequiresWeakOwner && _hasPreparedKey
            && _keyState is PackedShapeTokens packed && command.IsPrepared
            && MatchesContext(command.PlanMapping, command.PlanDialect, command.ResolvedEagerLoadMode,
                command.EagerLoadShape, command.CollectionSlotShape)
            && QueryCommand.PreparedShape.MatchesCommand(packed, command);

    /// <summary>
    /// Whether the probe walk produced a prepared IR shape. A plan without one is never cached: the
    /// planner refuses to store it rather than falling back to a structural comparison.
    /// </summary>
    internal bool HasPreparedKey => _hasPreparedKey;

    /// <summary>
    /// Compares the two plan commands by the prepared IR stream. Stored streams compare directly; a
    /// probe plan streams its live command against the stored stream; two probe plans stream one side
    /// into a temporary packed shape. A plan without a prepared key never matches another plan.
    /// </summary>
    private bool CommandEquals(QueryPlan other)
    {
        if (!_hasPreparedKey || !other._hasPreparedKey)
            return ReferenceEquals(this, other);

        if (_keyState is PackedShapeTokens left && other._keyState is PackedShapeTokens right)
            return left.Matches(right);
        if (_keyState is PackedShapeTokens stored)
            return QueryCommand.PreparedShape.MatchesCommand(stored, other.QueryCommand, other._probeGeneration);
        if (other._keyState is PackedShapeTokens otherStored)
            return QueryCommand.PreparedShape.MatchesCommand(otherStored, QueryCommand, _probeGeneration);

        // Two probe plans: materialise one side, then compare the other against it (from its probe
        // buffer when still valid). This path is hit by direct plan comparisons and by a store hash
        // collision, never by the normal warm lookup.
        var shape = QueryCommand.PreparedShape.Capture(QueryCommand);
        return shape?.Packed is { } packed
            && QueryCommand.PreparedShape.MatchesCommand(packed, other.QueryCommand, other._probeGeneration);
    }

    internal bool HasRawParameterNames(ReadOnlyMemory<string> names)
        => _rawParameterNames.Equals(names) || _rawParameterNames.Span.SequenceEqual(names.Span);

    internal bool HasRenderedShape(RenderedSqlPlanShape? shape) => Equals(_renderedShape, shape);

    /// <summary>
    /// Reads the live captured receivers when this plan's own probe still owns this thread's probe
    /// buffer. A plan that was probed on another thread, or whose probe was superseded, returns
    /// <see langword="false"/> and the hit keeps the guarded refresh recipe.
    /// </summary>
    internal bool TryGetProbeHandles(int count, out ReadOnlySpan<object?> handles)
    {
        if (_probeGeneration != 0)
            return QueryCommand.PreparedShape.TryReadProbeHandles(_probeGeneration, count, out handles);

        handles = default;
        return false;
    }

    /// <summary>
    /// Replaces <see cref="QueryCommand"/> with a cache clone whose build-time state has been released,
    /// so the plan can be stored in the cache without retaining the original query tree. A plan with a
    /// prepared IR key promotes the probe fingerprint to the packed token stream and stores a metadata
    /// skeleton; the remaining plans keep the equal detached clone. The plan's hash is unchanged,
    /// preserving its identity as a dictionary key.
    /// </summary>
    /// <returns>This plan, after the command has been swapped for its cache clone.</returns>
    public QueryPlan GetCacheVersion() => GetCacheVersion(detachSqlExpressions: false, captureSlots: false, out _);

    internal QueryPlan GetSqlCacheVersion() => GetCacheVersion(detachSqlExpressions: true, captureSlots: false, out _);

    /// <summary>
    /// SQL cache version that also returns the publication capture slots of a promoted prepared IR
    /// key, so the miss path can build the invocation binder from the same packed-stream walk.
    /// </summary>
    internal QueryPlan GetSqlCacheVersion(out ShapeCapture[]? preparedCaptures)
        => GetCacheVersion(detachSqlExpressions: true, captureSlots: true, out preparedCaptures);

    /// <summary>
    /// Verifies that a packed stream captured from the cache clone still describes the command this
    /// plan probed. The constructor probe materialised its token stream on the preparing thread;
    /// when that buffer still belongs to this plan's probe, stream equality proves the clone without
    /// re-walking the original graph for its fingerprint. Any other case (another thread, a
    /// superseded or released probe) falls back to the fingerprint walk.
    /// </summary>
    private bool ProbeMatchesClone(PackedShapeTokens packed)
    {
        if (_probeGeneration != 0
            && QueryCommand.PreparedShape.TryMatchProbeBuffer(packed, _probeGeneration, out var matches))
            return matches;

        return QueryCommand.PreparedShape.TryComputeProbeFingerprint(QueryCommand, out var probeFingerprint)
            && packed.Fingerprint == probeFingerprint;
    }

    private QueryPlan GetCacheVersion(bool detachSqlExpressions, bool captureSlots, out ShapeCapture[]? preparedCaptures)
    {
        preparedCaptures = null;

        // The same plan key can be stored more than once (the shared store is cleared and a
        // reused command repopulates it), and after the first call the command is already the
        // detached cache clone — cloning again would be wasted work and a clone of a clone.
        if (_isCacheVersion)
            return this;

        var newCmd = QueryCommand.CloneForCache();
        if (detachSqlExpressions)
        {
            NeedsSeparateRawRecipe = newCmd.DetachSqlPlanKey(out var requiresWeakOwner);
            RequiresWeakOwner = requiresWeakOwner;
        }

        // Promote the probe fingerprint to the stored packed stream, then release the expression graphs
        // the stream now describes. When promotion is not provable the full clone stays in place; the
        // plan is non-cacheable and QueryPlanner never stores it.
        if (_keyState is null && newCmd.IsPrepared && _hasPreparedKey)
        {
            var stored = QueryCommand.PreparedShape.Capture(newCmd, captureSlots);
            if (stored?.Packed is { } packed && ProbeMatchesClone(packed))
            {
                _keyState = packed;
                preparedCaptures = stored.Captures;
                newCmd.SkeletonizeForPreparedKey();
                // A separate raw recipe must be built from the live command: the key no longer renders.
                NeedsSeparateRawRecipe = true;
            }
        }

        if (_keyState is PackedShapeTokens)
        {
            // Stored IR stream: the frozen hash was computed from the probe fingerprint.
        }
        else if (_hasPreparedKey)
        {
            Debug.Assert(
                QueryCommand.PreparedShape.TryComputeProbeFingerprint(newCmd, out var probeHash)
                && _hashPlan == ComputeHash(newCmd, _sql, true, probeHash),
                "The detached clone must preserve the prepared IR fingerprint");
        }

        QueryCommand = newCmd;
        _isCacheVersion = true;
        return this;
    }
}
