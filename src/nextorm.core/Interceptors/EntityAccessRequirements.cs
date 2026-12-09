namespace NextORM.Core;

/// <summary>A plan's entity/operation metadata. No context or decisions travel with the plan.</summary>
internal sealed class EntityAccessRequirements : IEquatable<EntityAccessRequirements>
{
    private readonly (Type Entity, EntityOperation Operation)[] _pairs;
    private readonly bool _opaque;

    private EntityAccessRequirements(Collector collector)
    {
        _pairs = [.. collector.Pairs];
        _opaque = collector.Opaque;
    }

    /// <summary>The required `(entityType, operation)` pairs, in collection order.</summary>
    internal (Type Entity, EntityOperation Operation)[] Pairs => _pairs;

    public bool Equals(EntityAccessRequirements? other)
        => other is not null && _opaque == other._opaque && _pairs.AsSpan().SequenceEqual(other._pairs);

    public override bool Equals(object? obj) => obj is EntityAccessRequirements other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_opaque);
        foreach (var pair in _pairs)
            hash.Add(pair);
        return hash.ToHashCode();
    }

    internal static EntityAccessRequirements ForQuery(QueryCommand query)
    {
        var collector = new Collector();
        collector.Query(query);
        return new(collector);
    }

    internal static EntityAccessRequirements ForMutation(MutationCommand mutation)
    {
        var collector = new Collector();
        collector.Mutation(mutation);
        return new(collector);
    }

    internal static EntityAccessRequirements ForBulkInsert(BulkInsertCommand command)
    {
        var collector = new Collector();
        collector.Pairs.Add((command.EntityType, EntityOperation.Insert));
        return new(collector);
    }

    internal static EntityAccessRequirements ForBatch(IReadOnlyList<BatchStepSpec> steps)
    {
        var collector = new Collector();
        foreach (var step in steps)
        {
            if (step.RawSql is not null && step.DeferredTableDrop is null)
                collector.Opaque = true;
            if (step.Query is { } query)
                collector.Query(query);
            if (step.TableVariableQuery is { } variableQuery)
                collector.Query(variableQuery);
            if ((step.Capture?.Mutation ?? step.Mutation ?? step.CreateTableAs) is { } mutation)
                collector.Mutation(mutation);
        }
        return new(collector);
    }

    internal static void Demand(IDataContext context, IEntityAccessPolicy[] interceptors, EntityAccessRequirements? requirements)
    {
        if (interceptors.Length == 0)
            return;
        if (requirements is null)
            throw new UnauthorizedAccessException("Entity access denied: SQL operation provenance cannot be established.");

        // An opaque result means part of the statement's provenance could not be established as
        // mapped entity operations (raw SQL, unmapped or name-only sources). Its execution is
        // governed by the process-wide raw SQL policy, not by entity access: only the established
        // pairs are demanded here.

        if (FirstDenied(context, interceptors, requirements) is { } denied)
            throw new UnauthorizedAccessException($"Entity access denied: {denied.Operation} on '{denied.Entity.FullName}'.");
    }

    private static (Type Entity, EntityOperation Operation)? FirstDenied(
        IDataContext context, IEntityAccessPolicy[] interceptors, EntityAccessRequirements requirements)
    {
        foreach (var (entity, operation) in requirements._pairs)
            foreach (var interceptor in interceptors)
                if (interceptor.IsDenied(entity, operation, context))
                    return (entity, operation);
        return null;
    }

    /// <summary>Demands every process-wide static policy once for a plan's requirements.</summary>
    internal static void DemandStatic(IDataContext context, EntityAccessRequirements? requirements)
    {
        var policies = DataContext.StaticEntityAccessPolicies;
        if (policies is null or { Length: 0 })
            return;
        if (requirements is null)
            throw new UnauthorizedAccessException("Entity access denied: SQL operation provenance cannot be established.");

        foreach (var (entity, operation) in requirements._pairs)
            foreach (var policy in policies)
                if (policy.IsDenied(entity, operation, context))
                    throw new UnauthorizedAccessException($"Entity access denied: {operation} on '{entity.FullName}'.");
    }

    /// <summary>
    /// Demands the decision for one operation and returns it as an execution-local grant, so a later
    /// statement of the same operation can execute under that decision instead of asking the
    /// interceptors again. Returns <see langword="null"/> when no interceptor is registered.
    /// </summary>
    /// <param name="context">The executing context.</param>
    /// <param name="interceptors">The registered entity access interceptors.</param>
    /// <param name="requirements">The operation's requirements.</param>
    /// <returns>The grant for the operation, or <see langword="null"/> when no decision is required.</returns>
    internal static Grant? DemandAndGrant(IDataContext context, IEntityAccessPolicy[] interceptors, EntityAccessRequirements requirements)
    {
        if (interceptors.Length == 0)
            return null;

        Demand(context, interceptors, requirements);
        return new Grant(context, [.. requirements._pairs]);
    }

    // A composite terminal preflights all of its statements together. Keep the resulting grant
    // explicitly scoped to that invocation; never put it on a reusable command or plan.
    internal static Grant Preflight(IDataContext context, IEntityAccessPolicy[] interceptors,
        IEnumerable<EntityAccessRequirements?> statements)
    {
        var collector = new Collector();
        foreach (var statement in statements)
        {
            if (statement is null)
                throw new UnauthorizedAccessException("Entity access denied: SQL operation provenance cannot be established.");

            if (statement._opaque)
                collector.Opaque = true;
            collector.Pairs.UnionWith(statement._pairs);
        }

        var combined = new EntityAccessRequirements(collector);
        Demand(context, interceptors, combined);
        return new Grant(context, collector.Pairs);
    }

    internal sealed class Grant
    {
        private readonly IDataContext _context;
        private readonly HashSet<(Type, EntityOperation)> _pairs;

        internal Grant(IDataContext context, HashSet<(Type, EntityOperation)> pairs)
        {
            _context = context;
            _pairs = pairs;
        }

        internal bool Covers(IDataContext context, EntityAccessRequirements? statement)
            => ReferenceEquals(context, _context) && statement is not null &&
               _pairs.IsSupersetOf(statement._pairs);

        internal void Require(IDataContext context, EntityAccessRequirements? statement)
        {
            if (!Covers(context, statement))
                throw new UnauthorizedAccessException("Entity access denied: SQL operation differs from its authorization preflight.");
        }
    }

    private sealed class Collector
    {
        private readonly HashSet<QueryCommand> _reads = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<QueryCommand> _mutationSources = new(ReferenceEqualityComparer.Instance);
        internal readonly HashSet<(Type, EntityOperation)> Pairs = [];
        internal bool Opaque;

        internal void Query(QueryCommand query) => Query(query, suppressRoot: false, classifyRaw: true);

        private void Query(QueryCommand query, bool suppressRoot, bool classifyRaw)
        {
            if (!(suppressRoot ? _mutationSources : _reads).Add(query))
                return;
            if (classifyRaw && query.ContainsRawSql(includeUnmappedSqlSources: true))
                Opaque = true;
            if (query.From?.SourceBinding is not null)
                Opaque = true;

            if (!suppressRoot || query.From is { SubQuery: not null } or { TemporarySource: not null })
                Source(query.From, RootEntityType(query));
            if (query.Joins is { } joins)
                foreach (var join in joins)
                    Source(join.From, JoinEntityType(join));
            if (query.UnionQuery is { } union)
                Query(union, suppressRoot: false, classifyRaw: false);
            if (query.ReferencedQueries is { } references)
                foreach (var reference in references)
                    Query(reference, suppressRoot: false, classifyRaw: false);
            if (query.Ctes is { } ctes)
                foreach (var cte in ctes)
                {
                    if (cte.Mutation is { } mutation)
                        Mutation(mutation.RequirementsCommand);
                    else
                        Query(cte.Query, suppressRoot: false, classifyRaw: false);
                }
        }

        private static Type? RootEntityType(QueryCommand query)
        {
            var entity = query.RouteEntityType ?? query.EntityType;
            return entity is not null && typeof(IProjection).IsAssignableFrom(entity)
                ? entity.GetProperty("Item1")?.PropertyType
                : entity;
        }

        private static Type? JoinEntityType(JoinExpression join)
            => join.EntityType
                ?? (join.JoinCondition is { Parameters.Count: > 0 } condition
                    ? condition.Parameters[condition.Parameters.Count - 1].Type
                    : null);

        private void Source(FromExpression? source, Type? fallback)
        {
            if (source is null)
            {
                if (fallback is null || fallback == typeof(TableAlias) || typeof(IProjection).IsAssignableFrom(fallback))
                    Opaque = true;
                else
                    Pairs.Add((fallback, EntityOperation.Select));
                return;
            }

            switch (source)
            {
                case { SubQuery: { } query }:
                    Query(query, suppressRoot: false, classifyRaw: false);
                    break;
                case { TemporarySource: { } temporary }:
                    Query(temporary.Source, suppressRoot: false, classifyRaw: false);
                    break;
                case { Pivot: { } pivot }:
                    Source(pivot.Inner, fallback);
                    break;
                case { SourceBinding: not null }:
                    // BindEntity supplies mapping for filters and materialization, not evidence of
                    // what the original raw or name-only source actually reads.
                    Opaque = true;
                    break;
                case { ColumnShape: { } columnShape }:
                    // A typed CTE/projection source reads the definition's mapped sources; the
                    // declaration is also walked through Query.Ctes, so this only supplies provenance
                    // and does not add a pair for the projection itself.
                    Query(columnShape, suppressRoot: false, classifyRaw: false);
                    break;
                case { HasColumnShape: true }:
                    // A projection-only source with no reachable definition cannot establish provenance.
                    Opaque = true;
                    break;
                case { HasMappedTableProvenance: true } or { SourceType: not null }:
                    var entity = source.SourceType ?? fallback;
                    if (entity is null || typeof(IProjection).IsAssignableFrom(entity))
                        Opaque = true;
                    else
                        Pairs.Add((entity, EntityOperation.Select));
                    break;
                default:
                    // A source kind not classified above is not evidence of a mapped operation.
                    Opaque = true;
                    break;
            }
        }

        internal void Mutation(MutationCommand mutation)
        {
            var entity = mutation.EntityType;
            switch (mutation)
            {
                case InsertCommand insert:
                    Pairs.Add((entity, EntityOperation.Insert));
                    if (insert.Source is { } insertSource)
                        Query(insertSource);
                    break;
                case UpdateCommand update:
                    Pairs.Add((entity, EntityOperation.Update));
                    Query(update.Source, suppressRoot: true, classifyRaw: true);
                    break;
                case UpdateJoinCommand update:
                    Pairs.Add((entity, EntityOperation.Update));
                    Query(update.Source, suppressRoot: true, classifyRaw: true);
                    break;
                case DeleteCommand delete:
                    Pairs.Add((entity, EntityOperation.Delete));
                    if (delete.Condition is { } condition)
                        Query(condition, suppressRoot: true, classifyRaw: true);
                    break;
                case DeleteJoinCommand delete:
                    Pairs.Add((entity, EntityOperation.Delete));
                    Query(delete.Source, suppressRoot: true, classifyRaw: true);
                    break;
                case MergeCommand merge:
                    if (merge.Branches is not { } branches)
                    {
                        Pairs.Add((entity, EntityOperation.Insert));
                        Pairs.Add((entity, EntityOperation.Update));
                    }
                    else
                    {
                        foreach (var branch in branches)
                        {
                            if (branch.Action == MergeActionKind.Insert)
                                Pairs.Add((entity, EntityOperation.Insert));
                            if (branch.Action == MergeActionKind.Update)
                                Pairs.Add((entity, EntityOperation.Update));
                            if (branch.Action == MergeActionKind.Delete)
                                Pairs.Add((entity, EntityOperation.Delete));
                        }
                    }
                    if (merge.Source is { } mergeSource)
                        Query(mergeSource);
                    if (merge.Registry is { } registry)
                        Query(registry, suppressRoot: true, classifyRaw: true);
                    break;
                case CreateTableAsCommand { Temporary: true } create:
                    Query(create.Source);
                    break;
                case CreateTempViewCommand view:
                    Query(view.Source);
                    break;
                default:
                    Opaque = true;
                    break;
            }

            if (mutation.ReturningColumns is { Count: > 0 })
                Pairs.Add((entity, EntityOperation.Select));
            if (mutation.OutputInto is not null || mutation is MergeCommand { StandaloneOutputInto: not null })
                Opaque = true;
        }
    }
}
