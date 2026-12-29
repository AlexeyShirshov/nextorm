using Microsoft.Extensions.Logging;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace NextORM.Core;

/// <summary>
/// Planning axis of a database-backed context: turns a <see cref="QueryCommand{TResult}"/> into a
/// prepared command (SQL, compiled row mapper, bound parameters) and resolves table sources.
/// Extracted out of <c>DataContext</c> so the context no longer owns the planning algorithm (SRP).
/// Provider hooks (dialect, column-mapping policy, parameter factory) and the logging
/// configuration arrive as constructor dependencies, so the planner never sees the
/// concrete context (DIP).
/// </summary>
internal sealed partial class QueryPlanner : IQueryPlanner
{
    private readonly IDataContext _context;
    private readonly IEntityMetadataProvider _metadataProvider;
    private readonly IEntityVariantResolver _scopeResolver;
    private readonly Func<ISqlDialect> _dialect;
    private readonly ILogger? _logger;
    private readonly Type _contextType;
    private readonly Func<SelectExpression, Expression, Expression> _mapColumn;
    private readonly Func<DbCommand, string, object?, DbParameter> _createParam;
    private readonly Func<string, object?, DbParameter> _createParamSimple;
    private readonly ILogger? _queryFilterLogger;
    private readonly Func<CteMutation, SqlBuildContext, string> _renderMutationBody;

    // OBSOLETE pre-IR recipe diagnostics: the raw probe/recipe bypass (including its raw-store
    // publication) was removed, so these counters are never incremented. The fields and the
    // Recipe* properties below are retained only so existing diagnostic readers keep compiling;
    // they always read 0. Do not add increments back without restoring a real producer.
    private static int _recipePublishes;
    private static int _recipeReuses;
    private static int _recipeRejections;
    private static int _recipeApplyMismatches;

    // Count actual slot binds and rejected parameter layouts.
    private static int _preparedSlotBinds;
    private static int _preparedSlotRejects;

    /// <summary>Obsolete: pre-IR recipe publication was removed; never incremented, retained for compilation. Diagnostic only.</summary>
    internal static int RecipePublishes => Volatile.Read(ref _recipePublishes);

    /// <summary>Obsolete: pre-IR recipe reuse was removed; never incremented, retained for compilation. Diagnostic only.</summary>
    internal static int RecipeReuses => Volatile.Read(ref _recipeReuses);

    /// <summary>Obsolete: pre-IR recipe probing was removed; never incremented, retained for compilation. Diagnostic only.</summary>
    internal static int RecipeRejections => Volatile.Read(ref _recipeRejections);

    /// <summary>Obsolete: staged recipe applies were removed; never incremented, retained for compilation. Diagnostic only.</summary>
    internal static int RecipeApplyMismatches => Volatile.Read(ref _recipeApplyMismatches);

    /// <summary>Number of hits bound from the live command's capture slots.</summary>
    internal static int PreparedSlotBinds => Volatile.Read(ref _preparedSlotBinds);

    /// <summary>
    /// Number of candidate layouts that could not bind this invocation.
    /// </summary>
    internal static int PreparedSlotRejects => Volatile.Read(ref _preparedSlotRejects);

    /// <summary>Resets the planner's cached-path diagnostic counters to zero. Test seam. The obsolete Recipe* counters are reset for compatibility; the removed native-route counters are no longer reset here.</summary>
    internal static void ResetCounters()
    {
        Volatile.Write(ref _recipePublishes, 0);
        Volatile.Write(ref _recipeReuses, 0);
        Volatile.Write(ref _recipeRejections, 0);
        Volatile.Write(ref _recipeApplyMismatches, 0);
        Volatile.Write(ref _preparedSlotBinds, 0);
        Volatile.Write(ref _preparedSlotRejects, 0);
    }

    internal QueryPlanner(
        IDataContext context,
        Func<ISqlDialect> dialect,
        Type contextType,
        ProviderHooks hooks,
        LoggingOptions logging,
        IEntityMetadataProvider metadataProvider,
        IEntityVariantResolver scopeResolver)
    {
        _context = context;
        _metadataProvider = metadataProvider;
        _scopeResolver = scopeResolver;
        _dialect = dialect;
        _logger = logging.Logger;
        _contextType = contextType;
        _mapColumn = hooks.MapColumn;
        _createParam = hooks.CreateParam;
        _createParamSimple = hooks.CreateParamSimple;
        _queryFilterLogger = logging.QueryFilterLogger;
        _renderMutationBody = RenderMutationBody;
    }

    // Test and internal callers that construct a planner directly retain the default mapping behavior.
    internal QueryPlanner(
        IDataContext context,
        Func<ISqlDialect> dialect,
        Type contextType,
        ProviderHooks hooks,
        LoggingOptions logging)
        : this(context, dialect, contextType, hooks, logging,
            new DefaultEntityMetadataProvider(), new DefaultEntityVariantResolver())
    {
    }

    // SqlFunctions.Parameter placeholders carry no value - the runtime values are applied by
    // DbPreparedQueryCommand.GetDbCommand. Only computed parameters (captured variables,
    // closures) need to be re-extracted on every cached execution.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRuntimeParam(string name) => NormParam.IsName(name);

    // A stable expression can still produce mutable data, for example an inline IN element
    // converted to a byte array. Only an immutable provider value can be a shared seed.
    private static bool CanRetainPlanSeed(Parameter parameter)
        => parameter.Stable && PreparedCommandFactory.IsShareableSeedValue(parameter.Value);

    // Renders a standalone SELECT (the source of an INSERT ... SELECT) to SQL plus its parameters, and
    // hoists any CTE the source declares out of the SELECT. A data-modifying CTE must sit at the top
    // level of the statement, so the caller places WithSql before "insert into"; a plain read CTE is
    // hoisted the same way. The WITH and the SELECT share one parameter provider so the numbering matches
    // the emitted SQL. MaxRecursionStmt is the dialect-specific statement tail (null when the source declares
    // no recursion limit): it is NOT part of WithSql, so the caller appends it once at the statement tail.
    // Runtime SqlFunctions.Parameter placeholders cannot be bound through a mutation
    // command, so they are rejected with an actionable message.
    internal (string? WithSql, string Sql, List<Parameter> Parameters, string? MaxRecursionStmt) RenderSource(QueryCommand source)
        => RenderSource(source, null, null, null);

    // Renders the source with a SELECT ... INTO clause injected into the top-level select list (SQL Server
    // CTAS). Only the outer select carries it; CTE, UNION and derived-table bodies render without it.
    internal (string? WithSql, string Sql, List<Parameter> Parameters, string? MaxRecursionStmt) RenderSource(QueryCommand source, string? selectInto)
        => RenderSource(source, null, null, selectInto);

    // Overload used by a full MERGE so the source body, the match/branch conditions and the VALUES rows
    // share one parameter provider and accumulator (otherwise their autogenerated names would collide).
    internal (string? WithSql, string Sql, List<Parameter> Parameters, string? MaxRecursionStmt) RenderSource(QueryCommand source, IParameterProvider? parameterProvider, List<Parameter>? parameters, string? selectInto = null, string parameterNamePrefix = "", string? keyProjection = null, string? runtimeParameterError = null, bool forceProjectionAliases = false, SqlParameterTemplateCapture? capture = null, bool paramMode = false, bool allowRuntimeParameters = false, bool deferBulkBodyMaterialization = false, IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null, IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);
        else if (frozenCaptures is null)
            // #556 corrective (556-A10-STALE-IN-REUSE): a reused step command keeps the
            // partitions of its first preparation. Re-evaluate them for this render, exactly
            // as the planner route does for a memoized command, so a replaced captured
            // collection expands from the current call's values. A deferred prepared-batch
            // execution (frozen captures present) keeps its preparation-time partitions.
            source.RefreshInValuesShape();

        var analysis = source.EnsureAnalysis();
        using var values = CapturedValueCache.Enter(new CapturedValueCache(analysis, frozenCaptures));
        ref readonly var ir = ref analysis.Roots;

        if (DataContext.DisallowRawSql && _context is DataContext context && source.ContainsRawSql(includeUnmappedSqlSources: true))
            context.CheckRawSqlAllowed();

        using var activity = paramMode ? null : QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
        var @params = parameters ?? new List<Parameter>();
        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = paramMode,
            Params = @params,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = parameterProvider ?? new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = source.ResolvedQuoteIdentifiers,
            NamingConvention = source.ResolvedNamingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            ParameterNamePrefix = string.IsNullOrEmpty(parameterNamePrefix) ? source.MappingVariant.ParameterPrefix : parameterNamePrefix,
            MappingVariant = source.MappingVariant,
            MetadataProvider = _metadataProvider,
            RenderMutationBody = _renderMutationBody,
            ExecutionContext = _context as DataContext,
            BulkCteSnapshots = bulkCteSnapshots,
            DeferBulkBodyMaterialization = deferBulkBodyMaterialization,
            Capture = capture,
            // A statement source renders a select list whose output is addressed by column identifier
            // (a CTAS target, an INSERT ... SELECT target and a MERGE source): an unaliased computed
            // scalar must declare its generated output name, exactly like a derived subquery body. The
            // flag is part of this one context value, so no shared command state is mutated.
            RequireDerivedScalarOutputName = true,
            ForceProjectionAliases = forceProjectionAliases,
        };

        string? withSql = null;
        string? maxRecursionStmt = null;
        var body = source;
        if (ir.Ctes is { Count: > 0 } ctes)
        {
            withSql = SqlSourceRenderer.MakeWithClause(in ctx, ctes, out maxRecursionStmt);

            body = source.CloneForCache();
            body.Ctes = null;
            ctx = ctx with { QueryProvider = body };
        }

        var builder = new SqlBuilder(in ctx);
        var sql = keyProjection is null ? builder.MakeSelect(body, selectInto) : builder.MakeKeySelection(body, keyProjection);

        for (var i = 0; !allowRuntimeParameters && i < @params.Count; i++)
        {
            if (NormParam.IsName(@params[i].Name))
                throw new NotSupportedException(
                    runtimeParameterError ?? "A query rendered as a source (INSERT ... SELECT, MERGE or a batch) cannot use SqlFunctions.Parameter runtime placeholders; capture the value in a local variable instead.");
        }

        return (withSql, sql!, @params, maxRecursionStmt);
    }

    // Batch-read plain-projection eligibility, inlined from the removed native route's
    // plain-projection predicate so DescribeBatchRead keeps exactly the same gate without
    // referencing the native route. Sorting, joins, set operations, paging and CTE presence
    // are gated here; the shared core gates the remaining command state.
    private static bool IsPlainBatchReadProjection(QueryCommand command, bool preparedBatchRead, bool allowDeferredBatchSource)
        => command.Joins is not { Length: > 0 }
            && command.Sorting is not { Length: > 0 }
            && command.Paging.Limit == 0
            && command.Paging.Offset == 0
            && !command.Paging.HasWithTies
            && command.Ctes is not { Count: > 0 }
            && command.UnionType == UnionType.None
            && HasPlainBatchReadProjectionCore(command, preparedBatchRead, allowDeferredBatchSource);

    private static bool HasPlainBatchReadProjectionCore(QueryCommand command, bool preparedBatchRead, bool allowDeferredBatchSource)
        => command.ProjectionExpression is not null
            && (command.EntityType ?? LambdaParameterReader.FirstType(command.ProjectionExpression)) is not null
            && !command.IsDistinct
            && !command.Final
            && command.SampleRatio is null
            && command.SampleOffset == 0
            && !command.GroupByWithTotals
            && command.GroupingType == GroupingType.None
            && command.GroupingSets is not { Count: > 0 }
            && command.Settings is not { Count: > 0 }
            && command.Hints is null
            && command.Tag is null
            && command.TableHints is null
            && command.IndexHints is null
            && command.TablesInScopeHints is null
            && command.LimitBy is null
            && command.DistinctOn is null
            && command.TableSample is null
            && command.Temporal is null
            && command.RowLock is null
            && command.SourceLockClause is null
            && command.Having is null
            && command.PreWhere is null
            && command.ArrayJoins is not { Length: > 0 }
            && command.Windows is not { Count: > 0 }
            && command.NavigationPaths is null or { Count: 0 }
            && !command.PerParentPaging
            && !command.PerParentPagingEmbedded
            && !command.HasPerParentEagerTopN
            && !command.DocumentMode
            && !command.IgnoreColumns
            && !command.SingleRow
            && (!command.OneColumn || preparedBatchRead)
            && !command.DefaultOnEmpty
            && !command.SingleScalar
            && !command.IdentitySlotAliases
            && command.EagerLoadMode is null
            && command.PerParentPartition is null
            && command.CollectionSlotShape.IsEmpty
            && command.EagerLoadShape.IsEmpty
            && command.CollectionSlotCarrier is null
            && command.ComponentsState.IsEmpty
            && command.QuoteIdentifiers is null
            && command.NamingConvention is null
            && command.KeywordCase is null
            && command.CommandTimeout is null
            && IsPlainBatchReadSource(command.From, allowDeferredBatchSource);

    // Whether a source is a plain table/CTE-name source (inlined with the predicate above).
    private static bool IsPlainBatchReadSource(FromExpression? from, bool allowDeferredBatchSource)
        => from is null
            || (from.SubQuery is null
                && from.ColumnShape is null
                && from.Pivot is null
                && from.XmlNodes is null
                && from.RawSqlSource is null
                && (from.TemporarySource is null || allowDeferredBatchSource)
                && from.TableFunction is null
                && from.TableExpressionOverride is null);

    internal BatchTemplateCache.Key? DescribeBatchRead(QueryCommand source,
        IReadOnlyDictionary<string, (QueryCommand? Definition, bool TableVariable)>? batchProducers)
    {
        if (_metadataProvider is not DefaultEntityMetadataProvider || _scopeResolver is not DefaultEntityVariantResolver
            || source is not { Cache: true, MappingVariant: { Key: null }, CustomData: null, GroupBy: null }
            || !IsPlainBatchReadProjection(source, source.IsPrepared, batchProducers is not null)
            || source.ProjectionExpression is not { Parameters.Count: 1 } projection
            || source.Condition is not (null or LambdaExpression)
            || QueryCommand.HasApplicableFiltersInCommandGraph(source, _context))
        {
            return null;
        }

        var entityType = source.EntityType ?? projection.Parameters[0].Type;
        var allowTimeOnly = _context is DataContext { TimeOnlyProjectionRefusalValue: null };
        if (entityType.IsInterface || projection.Parameters[0].Type != entityType
            || !BatchReadExpression.IsSupported(entityType, source.Condition, projection, allowTimeOnly))
        {
            return null;
        }

        var before = source.From;
        FromExpression from;
        IEntityMetadata? metadata;
        if (entityType == typeof(TableAlias))
        {
            // Name-only reads are never standalone. A deferred read also needs the same defining
            // command as the producer expanded above the result steps.
            if (batchProducers is null || before is not
                {
                    Table: { } name, Schema: null, HasQualificationOverride: false,
                    RecursiveOwner: null, LinqSource: null, DerivedFragment: null, SourceBinding: null, SourceLock: null,
                 } || !batchProducers.TryGetValue(name, out var producer)
                   || before.IsTableVariableSource != producer.TableVariable
                   || !ReferenceEquals(before.TemporarySource?.Source, producer.Definition))
            {
                return null;
            }
            from = before;
            metadata = null;
        }
        else
        {
            from = GetFrom(entityType, MappingVariant.Default);
            if (before is not null && !ReferenceEquals(before, from))
                return null;
            metadata = _metadataProvider.GetMetadata(entityType, MappingVariant.Default);
            // A converter can change how a value is lowered. A sibling whose converter/SQL
            // relationship is unknown cannot attest the complete ordered shape either.
            foreach (var property in metadata.Properties)
                if (property.Converter is not null)
                    return null;
        }

        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // A named-column predicate is prepared as the body of its original lambda. Preserve the
        // original parameter scope when tokenizing it so the column still has a provable owner.
        var condition = source.PreparedCondition as LambdaExpression;
        if (condition is null && source.PreparedCondition is { } conditionBody)
        {
            if (source.Condition is not LambdaExpression original)
                return null;
            condition = Expression.Lambda(original.Type, conditionBody, original.Parameters);
        }

        if ((source.From is not null && !ReferenceEquals(source.From, from))
            || source.ResolvedNamingConvention is not (null or SnakeCaseNamingConvention)
            || source.ReferencedQueries is { Count: > 0 } || source.HasUnkeyedSqlShape
            || source.HasUnkeyedTupleInValues || source.HasTopLevelInValues
            || !BatchReadExpression.IsSupported(entityType, condition, projection, allowTimeOnly, source.SelectList ?? []))
        {
            return null;
        }

        // Use exact prepared identity for provider-dependent behavior, never a hash alone. The
        // stamps are detached tokens; the static cache doesn't own the objects from which they
        // came. The context type keeps the old ShapeHeader partition the prepared shape lacks.
        var settings = new BatchTemplateCache.Settings(
            BatchTemplateCache.Stamp(_dialect()), BatchTemplateCache.Stamp(metadata),
            source.ResolvedNamingConvention is not null, from.Table, from.Schema,
            from.IsAutoMapped, source.ResolvedQuoteIdentifiers, source.ResolvedKeywordCase,
            ContextType: _contextType);
        var analysis = source.EnsureAnalysis();
        return analysis.Shape is { } shape ? new BatchTemplateCache.Key(settings, shape) : null;
    }

    internal BatchStatement? TryRenderBatchRead(QueryCommand source, DefaultParameterProvider provider, string prefix, BatchTemplateCache.EntryKey key, out bool hit)
    {
        hit = false;
        var dialect = _dialect();

        // A template identity is a prepared shape, so the command must be prepared before any hit
        // is considered; the prepared analysis then supplies the slots a hit binds without rendering.
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        if (BatchTemplateCache.TryGet(key, out var template))
        {
            // Every hit, including a zero-slot one, is validated against the current prepared
            // analysis: the exact packed shape must still match the key. A rejection renders
            // the step through the ordinary path and does not advance the shared provider.
            var currentAnalysis = source.EnsureAnalysis();
            if (currentAnalysis.Shape is not { } currentShape || key.Step.PackedShape is not { } currentPacked
                || !currentShape.Matches(currentPacked))
            {
                return null;
            }

            // Bind from the prepared analysis only: every template slot must read from a live
            // capture handle, validated before any value is read. Capture slots allocate no
            // generated names, so a hit (including a zero-slot one) leaves the provider cursor
            // untouched. Any failure rejects the hit (the caller renders the step itself).
            var hitLayout = QueryPlan.GetLayout(currentAnalysis, source);
            if (template.TryBind(currentAnalysis.Captures, currentAnalysis.Handles, prefix, hitLayout.Values, hitLayout.HasValue) is not { } parameters)
            {
                return null;
            }

            hit = true;
            return new BatchStatement(template.Format(dialect, parameters), parameters);
        }

        var position = provider.Position;
        var capture = new SqlParameterTemplateCapture();
        var (_, sql, bindings, _) = RenderSource(source, provider, null, parameterNamePrefix: prefix, capture: capture);
        var missAnalysis = source.EnsureAnalysis();
        var missLayout = QueryPlan.GetLayout(missAnalysis, source);
        var missOccurrenceMap = InvocationSlotBinder.BuildOccurrenceMap(
            missAnalysis.Captures, missAnalysis.Handles, bindings, missLayout.Groups, missLayout.Values, missLayout.HasValue, source);
        if (missAnalysis.Shape is { } missShape && key.Step.PackedShape is { } missPacked && missShape.Matches(missPacked)
            && capture.Finalize(sql, bindings) is { } occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, missAnalysis.Captures, prefix, position, missOccurrenceMap) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, bindings);
    }

    // Renders the WHERE predicate of a command as a standalone, unqualified condition, used by
    // DELETE FROM <table> WHERE <condition>. The command is prepared first so the condition matches
    // the SELECT pipeline (captured values become parameters, correlated subqueries are rewritten);
    // only the condition is rendered - no FROM or select list.
    internal (string Sql, List<Parameter> Parameters) RenderPredicate(QueryCommand command)
        => RenderPredicate(command, null, null);

    // Overload used by UPDATE so the WHERE parameters continue the sequence started by the SET list
    // (a fresh provider/list would restart parameter numbering and collide with the SET parameters).
    // A mutation fragment carries the statement's lowering, so a text value the visitor emits becomes the
    // same literal the mutation builder would emit for it (D4g).
    internal (string Sql, List<Parameter> Parameters) RenderPredicate(QueryCommand command, IParameterProvider? parameterProvider,
        List<Parameter>? parameters, string parameterNamePrefix = "", MutationParameterLowering? lowering = null,
        bool paramMode = false, SqlParameterTemplateCapture? capture = null, bool qualifyTarget = false,
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        if (!command.IsPrepared)
            command.PrepareCommand(false, CancellationToken.None);
        else if (frozenCaptures is null)
            command.RefreshInValuesShape();

        var analysis = command.EnsureAnalysis();
        using var values = CapturedValueCache.Enter(new CapturedValueCache(analysis, frozenCaptures));
        return RenderPredicateCore(command, parameterProvider, parameters, parameterNamePrefix, lowering,
            paramMode, capture, qualifyTarget, in analysis.Roots);
    }

    internal (string Sql, List<Parameter> Parameters) RenderPredicateCore(QueryCommand command, IParameterProvider? parameterProvider,
        List<Parameter>? parameters, string parameterNamePrefix, MutationParameterLowering? lowering,
        bool paramMode, SqlParameterTemplateCapture? capture, bool qualifyTarget, in QueryIrCommand ir)
    {
        var @params = parameters ?? new List<Parameter>();
        if (ir.Where is null)
            return (string.Empty, @params);

        if (DataContext.DisallowRawSql && _context is DataContext context && command.ContainsRawSql())
            context.CheckRawSqlAllowed();

        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = paramMode,
            Params = @params,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = parameterProvider ?? new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = command.ResolvedQuoteIdentifiers,
            NamingConvention = command.ResolvedNamingConvention,
            KeywordCase = command.ResolvedKeywordCase,
            ParameterNamePrefix = string.IsNullOrEmpty(parameterNamePrefix) ? command.MappingVariant.ParameterPrefix : parameterNamePrefix,
            MappingVariant = command.MappingVariant,
            MetadataProvider = _metadataProvider,
            MutationLowering = lowering,
            Capture = capture,
        };
        if (ir.From is { BatchTableVariableOwner: not null, ColumnShape: { } shape })
            ctx.ColumnsProvider.Add(shape, false);
        else
            ctx.ColumnsProvider.Add(command.EntityType!, false);

        var builder = paramMode ? null : new StringBuilder();
        if (qualifyTarget)
            ctx.AliasProvider.GetNextAlias(command);
        var recorder = capture?.CreateFragment();
        SqlSourceRenderer.MakeWhere(in ctx, builder, command.EntityType!, ir.Where, 0, dontNeedAlias: !qualifyTarget, recorder);
        var sql = builder?.ToString() ?? string.Empty;
        return (recorder is null ? sql : capture!.RegisterFragment(sql, recorder), @params);
    }

    // Renders the body of a data-modifying CTE whose command is a single-table UPDATE/DELETE carrying a
    // RETURNING projection. The SET list and the WHERE reuse the same helpers as a standalone mutation,
    // and their parameters are written into the enclosing statement's accumulator/provider (carried on
    // ctx) so the body's placeholders continue the outer statement's numbering. A body without a
    // RETURNING projection, or a multi-table mutation, is rejected until its rendering is implemented.
    private string RenderMutationBody(CteMutation mutation, SqlBuildContext ctx)
    {
        object? snapshot = null;
        ctx.BulkCteSnapshots?.TryGetValue(mutation, out snapshot);
        var command = ctx.DeferBulkBodyMaterialization ? mutation.RequirementsCommand : mutation.Materialize(ctx.ExecutionContext, snapshot);
        command.EnsureAnalysis(CancellationToken.None);
        switch (command)
        {
            case UpdateCommand update:
            {
                if (update.ReturningColumns is not { Count: > 0 })
                    throw new NotSupportedException("A data-modifying CTE UPDATE body requires a RETURNING projection; call Returning(...) on the update builder.");

                var (setSql, _) = RenderAssignments(update, ctx.ParameterProvider, ctx.Params, ctx.ParameterNamePrefix);
                var (whereSql, _) = RenderPredicate(update.Source, ctx.ParameterProvider, ctx.Params, ctx.ParameterNamePrefix);
                var (sql, _) = SqlMutationBuilder.MakeUpdate(ctx.Dialect, ctx.QuoteIdentifiers, ctx.NamingConvention, update, setSql, ctx.Params, whereSql, ctx.ParameterProvider, ctx.KeywordCase, metadataProvider: ctx.MetadataProvider);
                return sql;
            }

            case DeleteCommand delete:
            {
                if (delete.ReturningColumns is not { Count: > 0 })
                    throw new NotSupportedException("A data-modifying CTE DELETE body requires a RETURNING projection; call Returning(...) on the delete builder.");

                string? whereSql = null;
                if (delete.Condition is not null)
                {
                    var (rendered, _) = RenderPredicate(delete.Condition, ctx.ParameterProvider, ctx.Params, ctx.ParameterNamePrefix);
                    if (rendered.Length > 0)
                        whereSql = rendered;
                }

                var (sql, _) = SqlMutationBuilder.MakeDelete(ctx.Dialect, ctx.QuoteIdentifiers, ctx.NamingConvention, delete, whereSql, ctx.Params, ctx.KeywordCase, ctx.ParameterProvider, metadataProvider: ctx.MetadataProvider);
                return sql;
            }

            case UpdateJoinCommand updateJoin:
            {
                if (updateJoin.ReturningProjection is null || updateJoin.ReturningColumns is not { Count: > 0 })
                    throw new NotSupportedException("A data-modifying CTE multi-table UPDATE body requires a RETURNING projection; call Returning(...) on the update builder.");

                if (!ctx.Dialect.SupportsUpdateJoinReturning)
                    throw new NotSupportedException("A multi-table UPDATE data-modifying common table expression body is only supported by PostgreSQL.");

                return RenderUpdateJoinCore(updateJoin, ctx.ParameterProvider, ctx.Params,
                    suppressCtes: true, parameterNamePrefix: ctx.ParameterNamePrefix).Sql;
            }

            case DeleteJoinCommand deleteJoin:
            {
                if (deleteJoin.ReturningProjection is null || deleteJoin.ReturningColumns is not { Count: > 0 })
                    throw new NotSupportedException("A data-modifying CTE multi-table DELETE body requires a RETURNING projection; call Returning(...) on the delete builder.");

                if (!ctx.Dialect.SupportsDeleteJoinReturning)
                    throw new NotSupportedException("A multi-table DELETE data-modifying common table expression body is only supported by PostgreSQL.");

                return RenderDeleteJoinCore(deleteJoin, ctx.ParameterProvider, ctx.Params, suppressCtes: true).Sql;
            }

            default:
                throw new NotSupportedException($"A data-modifying common table expression body of type '{command.GetType().Name}' is not supported yet; only a single-table UPDATE/DELETE ... RETURNING body is supported.");
        }
    }

    // Renders an ON/AND search condition of a full MERGE over the (target, source) row. The two lambda
    // parameters map to the literal aliases "target"/"source" (via MergeAliasProvider); the condition's
    // parameters join the same accumulator as the MERGE's VALUES rows and branch conditions.
    internal string RenderMergeCondition(
        LambdaExpression condition,
        Type entityType,
        IQueryRegistry registry,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        KeywordCase keywordCase)
    {
        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = registry,
            ParameterProvider = parameterProvider,
            AliasProvider = MergeAliasProvider.Instance,
            Logger = _logger!,
            QuoteIdentifiers = quoteIdentifiers,
            NamingConvention = namingConvention,
            KeywordCase = keywordCase,
        };

        ctx.ColumnsProvider.Add(entityType, false);
        ctx.ColumnsProvider.Add(entityType, false);
        ctx.ColumnsProvider.PushScope(condition.Parameters);

        try
        {
            var builder = new StringBuilder();
            SqlSourceRenderer.MakeWhere(in ctx, builder, entityType, condition.Body, 1);
            return builder.ToString();
        }
        finally
        {
            ctx.ColumnsProvider.PopScope();
        }
    }

    // Renders an explicit MERGE assignment set against the roles of the statement shape. The roles come from
    // the assignment set's own parameter bindings (never from a member name), and the scalar translation is
    // shared with the condition pipeline so functions, closures, quoting and parameter numbering stay
    // identical to the rest of the statement. The fragment's parameters join the caller's accumulator.
    internal MergeAssignmentFragment RenderMergeAssignments(
        MergeAssignmentSet assignments,
        MergeAssignmentRenderInfo info,
        Type entityType,
        IQueryRegistry registry,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        KeywordCase keywordCase)
    {
        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = registry,
            ParameterProvider = parameterProvider,
            AliasProvider = new MergeAliasProvider(info.TargetReference, "source", info.SupportsExcluded ? "excluded" : null),
            Logger = _logger!,
            QuoteIdentifiers = quoteIdentifiers,
            NamingConvention = namingConvention,
            KeywordCase = keywordCase,
        };

        var roleParameters = new ParameterExpression[assignments.Bindings.Count];
        for (var i = 0; i < roleParameters.Length; i++)
        {
            roleParameters[i] = assignments.Bindings[i].Parameter;
            ctx.ColumnsProvider.Add(entityType, false);
        }

        ctx.ColumnsProvider.PushScope(Array.AsReadOnly(roleParameters));

        try
        {
            var options = new VisitorOptions(
                entityType,
                ctx.Dialect,
                ctx.ColumnsProvider,
                0,
                ctx.AliasProvider,
                parameterProvider,
                registry,
                DontNeedAlias: false,
                ParamMode: false,
                parameters,
                _logger)
            {
                QuoteIdentifiers = quoteIdentifiers,
                NamingConvention = namingConvention,
                KeywordCase = keywordCase,
            };

            using var visitor = new MergeAssignmentValueVisitor(options, assignments, info);
            return MergeAssignmentRenderer.Render(assignments, info, visitor.VisitToString);
        }
        finally
        {
            ctx.ColumnsProvider.PopScope();
        }
    }

    // Renders the target entity's active global filter (after the effective IgnoreFilters scope) as a
    // "target"-alias-qualified MERGE search condition, appending its bound parameters to `parameters`.
    // The filters are reduced through the same entity/context substitution the SELECT pipeline uses
    // (QueryPreparer.TryBuildFilterBody) and rendered by RenderMergeCondition, so target/source
    // qualification, quoting and parameter binding are identical to the user's On(...)/branch condition.
    // Returns null only when the scope leaves no filter active (IgnoreFilters / no filter configured).
    // Fail-closed: an active, non-ignored filter that cannot be reduced to a predicate throws
    // NotSupportedException here (before any mutation) instead of being dropped. This render seam is the
    // single injection point for the target predicate: a caller under a scope that leaves a filter active
    // gets the AND-combined predicate or the refusal, never a silently omitted filter.
    internal string? RenderMergeTargetFilter(
        Type entityType,
        QueryFilterScope scope,
        QueryCommand registry,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        bool quoteIdentifiers,
        INamingConvention? namingConvention,
        KeywordCase keywordCase)
    {
        var filters = QueryFilterResolver.GetFilters(entityType, scope, _context);
        if (filters.Count == 0)
            return null;

        var target = Expression.Parameter(entityType, "target");
        var source = Expression.Parameter(entityType, "source");
        Expression? body = null;
        for (var (i, cnt) = (0, filters.Count); i < cnt; i++)
        {
            if (!QueryCommand.QueryPreparer.TryBuildFilterBody(filters[i], _context, target, out var filterBody))
                throw new NotSupportedException(
                    $"An active global query filter on entity type '{entityType.Name}' cannot be translated into an atomic predicate on the merge write target, so the filter would be silently bypassed. Call IgnoreFilters() to disable the filter, or use a filter declared as a predicate or builder function.");

            body = body is null ? filterBody : Expression.AndAlso(body, filterBody);
        }

        if (body is null)
            return null;

        var condition = Expression.Lambda(body, target, source);
        return RenderMergeCondition(condition, entityType, registry, parameterProvider, parameters, quoteIdentifiers, namingConvention, keywordCase);
    }

    // Renders the SET list of an UPDATE command (without the SET keyword) together with its parameters.
    // A constant RHS is bound as a parameter, a column RHS renders an unqualified column reference, and
    // an arbitrary RHS expression is rendered by the same column visitor the SELECT/WHERE pipeline uses,
    // so captured variables become parameters and mapped members become quoted columns. The provider and
    // parameter list are shared with the WHERE renderer so names and numbering stay contiguous.
    internal (string SetSql, List<Parameter> Parameters) RenderAssignments(
        UpdateCommand command,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        string parameterNamePrefix = "",
        MutationParameterLowering? lowering = null,
        SqlParameterTemplateCapture? capture = null,
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // #556 round 2 (556-A11-FROZEN-MUTATION-REREAD): a deferred prepared-batch execution
        // renders its mutation steps through here; serve frozen captures without re-reading.
        using var frozenValues = CapturedValueCache.Enter(new CapturedValueCache(source.EnsureAnalysis(), frozenCaptures));

        var quoteIdentifiers = source.ResolvedQuoteIdentifiers;
        var namingConvention = source.ResolvedNamingConvention;
        var mappingVariant = source.MappingVariant;

        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = parameterProvider,
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = quoteIdentifiers,
            NamingConvention = namingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            ParameterNamePrefix = string.IsNullOrEmpty(parameterNamePrefix) ? mappingVariant.ParameterPrefix : parameterNamePrefix,
            MappingVariant = mappingVariant,
            MetadataProvider = _metadataProvider,
            MutationLowering = lowering,
        };
        ctx.ColumnsProvider.Add(command.EntityType!, false);

        var builder = new StringBuilder();
        var recorder = capture?.CreateFragment();
        for (var i = 0; i < command.Assignments.Count; i++)
        {
            if (i > 0)
                builder.Append(", ");

            var assignment = command.Assignments[i];
            builder.Append(SqlMutationBuilder.RenderColumnReference(ctx.Dialect, quoteIdentifiers, assignment.Property, namingConvention, mappingVariant, _metadataProvider));
            builder.Append(" = ");

            switch (assignment.Kind)
            {
                case UpdateValueKind.Constant:
                    var name = parameterProvider.GetParamName();
                    var finalValue = DurationStorage.ToParameterValue(assignment.Constant, assignment.Property, ctx.Dialect);
                    if (lowering is not null && lowering.TryRender(name, finalValue, out var literal))
                    {
                        // The lowered literal occupies the assignment's position; the name was still
                        // allocated, so the remaining parameters keep their numbering.
                        builder.Append(literal);
                        break;
                    }

                    var placeholder = ctx.Dialect.MakeParam(name);
                    if (recorder is not null)
                    {
                        recorder.AdvanceTo(builder.Length);
                        recorder.RecordPlaceholder(parameters.Count, SqlStringLiteralRole.Value, placeholder);
                    }
                    parameters.Add(new Parameter(name, finalValue));
                    builder.Append(placeholder);
                    break;
                case UpdateValueKind.Column:
                    builder.Append(SqlMutationBuilder.RenderColumnReference(ctx.Dialect, quoteIdentifiers, assignment.Column!, namingConvention, mappingVariant, _metadataProvider));
                    break;
                default:
                    var emittedFromIr = false;
                    if (command.PreparedAnalysis is { Program: not null } mutation
                        && i < mutation.AssignmentValueCursors.Length
                        && mutation.AssignmentValueCursors[i] is { } valueCursor)
                    {
                        using var irVisitor = ctx.CreateColumnVisitor(command.EntityType!, 0, dontNeedAlias: true);
                        emittedFromIr = IrSqlCompiler.TryEmitFromCursor(irVisitor, mutation.ToQueryAnalysisShim(), mutation.Program, valueCursor, predicate: false);
                        if (emittedFromIr)
                            irVisitor.WriteTo(builder, null);
                    }
                    if (!emittedFromIr)
                    {
                        using var visitor = ctx.CreateColumnVisitor(command.EntityType!, 0, dontNeedAlias: true);
                        visitor.Visit(assignment.Expression!);

                        // Expression assignments aren't eligible for a batch update template.
                        visitor.WriteTo(builder, null);
                    }
                    break;
            }
        }

        // The entity store's dynamic columns are appended after the mapped assignments, each physical key
        // quoted through the dialect regardless of the global identifier-quoting flag. A present key is
        // always written; an omitted key leaves the column unchanged (it cannot be cleared by omission).
        if (command.DynamicColumns is not null)
        {
            var dynamicKeys = command.DynamicColumns.RenderKeys(ctx.Dialect);
            var dynamicStart = parameters.Count;
            var dynamicNames = command.DynamicColumns.AddValueParameters(0, parameters, parameterProvider, ctx.Dialect);
            for (var d = 0; d < dynamicKeys.Length; d++)
            {
                if (builder.Length > 0)
                    builder.Append(", ");

                builder.Append(dynamicKeys[d]).Append(" = ");

                // The stored value is already converted by AddValueParameters, so the lowering inspects
                // the bound value rather than converting it a second time (the same rule as the VALUES rows
                // of an insert or a key upsert).
                var dynamicValue = parameters[dynamicStart + d].Value;
                if (lowering is not null && lowering.TryRender(dynamicNames[d], dynamicValue, out var dynamicLiteral))
                    builder.Append(dynamicLiteral);
                else
                    builder.Append(ctx.Dialect.MakeParam(dynamicNames[d]));
            }
        }

        var sql = builder.ToString();
        return (recorder is null ? sql : capture!.RegisterFragment(sql, recorder), parameters);
    }

    // Renders the server-expression values of an INSERT ... VALUES command (#653) to SQL fragments,
    // keyed by (column, row), allocating their captured-value parameters into <paramref name="parameters"/>
    // through the shared <paramref name="parameterProvider"/> — the insert analogue of the expression
    // branch of RenderAssignments. The refused SQL Server members are preflighted over every value
    // expression before the first visitor runs, so a refusal wins before any fragment is rendered.
    // Returns <see langword="null"/> when the command carries no expression value.
    internal IReadOnlyDictionary<(int Column, int Row), string>? RenderInsertValueExpressions(
        InsertCommand command,
        QueryCommand source,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        string parameterNamePrefix = "",
        MutationParameterLowering? lowering = null,
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        if (!command.HasExpressionValues)
            return null;

        foreach (var column in command.Columns)
            foreach (var value in column.Values)
                if (value.Expression is { } expression)
                    SqlServerFunctionRefusals.ValidateExpression(expression);

        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // Merge #559: serve the caller's frozen captures (#556 batch renders) without re-reading,
        // exactly as RenderAssignments does for update expression values.
        using var frozenValues = CapturedValueCache.Enter(new CapturedValueCache(source.EnsureAnalysis(), frozenCaptures));

        var mappingVariant = source.MappingVariant;
        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = parameterProvider,
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = source.ResolvedQuoteIdentifiers,
            NamingConvention = source.ResolvedNamingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            ParameterNamePrefix = string.IsNullOrEmpty(parameterNamePrefix) ? mappingVariant.ParameterPrefix : parameterNamePrefix,
            MappingVariant = mappingVariant,
            MetadataProvider = _metadataProvider,
            MutationLowering = lowering,
        };
        ctx.ColumnsProvider.Add(command.EntityType!, false);

        var fragments = new Dictionary<(int, int), string>();
        for (var c = 0; c < command.Columns.Count; c++)
        {
            var values = command.Columns[c].Values;
            for (var r = 0; r < values.Count; r++)
            {
                if (values[r].Expression is { } expression)
                    fragments[(c, r)] = RenderScalarFragment(in ctx, command.EntityType!, expression);
            }
        }

        return fragments;
    }

    // Renders one scalar value expression through the column visitor of <paramref name="ctx"/>, exactly
    // as an update assignment's expression branch does. Shared with the data-modifying CTE insert
    // renderer, which derives its own context around the enclosing statement.
    internal static string RenderScalarFragment(in SqlBuildContext ctx, Type entityType, Expression expression)
    {
        using var visitor = ctx.CreateColumnVisitor(entityType, 0, dontNeedAlias: true);
        visitor.Visit(expression);
        var builder = new StringBuilder();
        visitor.WriteTo(builder, null);
        return builder.ToString();
    }

    // Renders a multi-table DELETE: the target is the first table of the prepared joined command, whose
    // joins and condition are rendered through the same source/condition pipeline as a SELECT, so aliases
    // and parameters match the equivalent read query.
    internal (string Sql, List<Parameter> Parameters) RenderDeleteJoin(DeleteJoinCommand command)
        => RenderDeleteJoinCore(command, new DefaultParameterProvider(), new List<Parameter>(), suppressCtes: false);

    internal (string Sql, List<Parameter> Parameters) RenderDeleteJoin(DeleteJoinCommand command, IParameterProvider provider, OutputIntoClause captureInto, string parameterNamePrefix, IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
        => RenderDeleteJoinCore(command, provider, new List<Parameter>(), suppressCtes: false, captureInto, parameterNamePrefix, frozenCaptures);

    // Core multi-table DELETE renderer shared by the standalone statement and the body of a data-modifying
    // CTE. The provider and parameter accumulator come from the caller so a CTE body continues the enclosing
    // statement's numbering. When the command is hoisted as a CTE body (suppressCtes) its own WITH clause
    // must not be re-emitted: the hoisted CTEs already sit at the top level of the statement.
    private (string Sql, List<Parameter> Parameters) RenderDeleteJoinCore(
        DeleteJoinCommand command,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        bool suppressCtes,
        OutputIntoClause? captureInto = null,
        string parameterNamePrefix = "",
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // The joined mutation renders the same canonical source/join/WHERE roots the identity writer
        // serialises: one capture feeds both the WITH clause and the joined statement body.
        var analysis = source.EnsureAnalysis();
        using var values = CapturedValueCache.Enter(new CapturedValueCache(analysis, frozenCaptures));
        ref readonly var ir = ref analysis.Roots;

        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = parameterProvider,
            ParameterNamePrefix = parameterNamePrefix,
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = source.ResolvedQuoteIdentifiers,
            NamingConvention = source.ResolvedNamingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            RenderMutationBody = _renderMutationBody,
            ExecutionContext = _context as DataContext,
        };

        string? withSql = null;
        string? maxRecursionStmt = null;
        if (!suppressCtes && ir.Ctes is { Count: > 0 } ctes)
            withSql = SqlSourceRenderer.MakeWithClause(in ctx, ctes, out maxRecursionStmt);

        var (sql, renderedParams) = new SqlBuilder(in ctx).MakeDeleteJoin(command, in ir, captureInto);
        if (withSql is not null)
            sql = withSql + sql;
        if (maxRecursionStmt is not null)
            sql += " " + maxRecursionStmt;
        return (sql, renderedParams);
    }

    // Renders a multi-table UPDATE: the target is the first table of the prepared joined command, whose
    // joins and condition are rendered through the same source/condition pipeline as a SELECT, so aliases
    // and parameters match the equivalent read query. The SET list shares the same parameter provider.
    internal (string Sql, List<Parameter> Parameters) RenderUpdateJoin(UpdateJoinCommand command)
        => RenderUpdateJoinCore(command, new DefaultParameterProvider(), new List<Parameter>(), suppressCtes: false);

    internal (string Sql, List<Parameter> Parameters) RenderUpdateJoin(UpdateJoinCommand command, IParameterProvider provider, OutputIntoClause captureInto, string parameterNamePrefix, IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
        => RenderUpdateJoinCore(command, provider, new List<Parameter>(), suppressCtes: false, captureInto, parameterNamePrefix, frozenCaptures);

    // Core multi-table UPDATE renderer shared by the standalone statement and the body of a data-modifying
    // CTE. The provider and parameter accumulator come from the caller so a CTE body continues the enclosing
    // statement's numbering. When the command is hoisted as a CTE body (suppressCtes) its own WITH clause
    // must not be re-emitted: the hoisted CTEs already sit at the top level of the statement.
    private (string Sql, List<Parameter> Parameters) RenderUpdateJoinCore(
        UpdateJoinCommand command,
        IParameterProvider parameterProvider,
        List<Parameter> parameters,
        bool suppressCtes,
        OutputIntoClause? captureInto = null,
        string parameterNamePrefix = "",
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures = null)
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // The joined mutation renders the same canonical source/join/WHERE roots the identity writer
        // serialises: one capture feeds both the WITH clause and the joined statement body.
        var analysis = source.EnsureAnalysis();
        using var values = CapturedValueCache.Enter(new CapturedValueCache(analysis, frozenCaptures));
        ref readonly var ir = ref analysis.Roots;

        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = parameterProvider,
            ParameterNamePrefix = parameterNamePrefix,
            AliasProvider = new DefaultAliasProvider(),
            Logger = _logger!,
            QuoteIdentifiers = source.ResolvedQuoteIdentifiers,
            NamingConvention = source.ResolvedNamingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            RenderMutationBody = _renderMutationBody,
            ExecutionContext = _context as DataContext,
        };

        string? withSql = null;
        string? maxRecursionStmt = null;
        if (!suppressCtes && ir.Ctes is { Count: > 0 } ctes)
            withSql = SqlSourceRenderer.MakeWithClause(in ctx, ctes, out maxRecursionStmt);

        var (sql, renderedParams) = new SqlBuilder(in ctx).MakeUpdateJoin(command, in ir, captureInto);
        if (withSql is not null)
            sql = withSql + sql;
        if (maxRecursionStmt is not null)
            sql += " " + maxRecursionStmt;
        return (sql, renderedParams);
    }

    private string? MakeSelect(
        QueryCommand queryCommand,
        bool paramMode,
        List<Parameter> @params,
        IQueryRegistry queryProvider,
        IAliasProvider? aliasProvider,
        bool sequentialAccess,
        bool suppressLobLocator,
        SqlParameterTemplateCapture? capture,
        PreparationMetrics? metrics,
        bool deferBulkBodyMaterialization,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots,
        CapturedValueCache? capturedValues,
        in QueryIrCommand ir)
    {
        // The single render funnel for cold, warm-miss and prepared-miss renders. A previously prepared
        // command skips re-preparation, so
        // the per-resolution guard cannot see that the bridge metadata was dropped; refuse to render the
        // unfiltered statement instead. A context with no imported-filter expectations is untouched.
        QueryFilterExpectations.EnsureExpectedFiltersPresent(_context);

        // Restore the previous invocation if a captured getter executes another query.
        using var capturedScope = CapturedValueCache.Enter(capturedValues);

        using var activity = paramMode ? null : QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
        using var stage = new PreparationMetrics.Stage(metrics, QueryPreparationEvents.SqlRender);
        var ctx = new SqlBuildContext
        {
            Dialect = _dialect(),
            ParamMode = paramMode,
            Params = @params,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = queryProvider,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = aliasProvider,
            Logger = _logger!,
            QuoteIdentifiers = queryCommand.ResolvedQuoteIdentifiers,
            NamingConvention = queryCommand.ResolvedNamingConvention,
            KeywordCase = queryCommand.ResolvedKeywordCase,
            SequentialAccess = sequentialAccess,
            SuppressLobLocator = suppressLobLocator,
            // The native FOR JSON streaming clone aliases every projected column to its JSON property
            // name, so a mapped column that differs from the property only by case (id vs Id) still gets
            // the exact alias FOR JSON PATH emits as the property name. Set only on that clone: a plain
            // JSON-shape preparation (ForJsonClause null) and the scalar ForJson terminal are untouched.
            ExactProjectionAliases = queryCommand.JsonShapeMode && queryCommand.ForJsonClause is not null,
            RenderMutationBody = _renderMutationBody,
            // The statement-level occurrence capture, created by the planning render only. The parameter
            // extraction pass (paramMode) never creates one, so it records nothing.
            Capture = capture,
            MappingVariant = queryCommand.MappingVariant,
            MetadataProvider = _metadataProvider,
            ExecutionContext = _context as DataContext,
            BulkCteSnapshots = bulkCteSnapshots,
            DeferBulkBodyMaterialization = deferBulkBodyMaterialization,
            ParameterNamePrefix = queryCommand.MappingVariant.ParameterPrefix,
        };
        var sqlBuilder = new SqlBuilder(in ctx);
        return sqlBuilder.MakeSelect(queryCommand, in ir);
    }

    public IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, PreparedCommandCache.Connection, false, false, cancellationToken);

    internal IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, cache, false, false, cancellationToken);

    internal IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, bool sequentialAccess, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, cache, sequentialAccess, false, cancellationToken);

    internal IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, bool sequentialAccess, bool streamingRowsRequested, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, cache, sequentialAccess, streamingRowsRequested, suppressLobLocator: false, cancellationToken);

    internal IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, bool sequentialAccess, bool streamingRowsRequested, bool suppressLobLocator, CancellationToken cancellationToken, bool deferBulkBodyMaterialization = false, IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
        => GetPreparedQueryCommandCore<TResult>(
            queryCommand,
            boxed: false,
            boxedResultType: null,
            createEnumerator,
            storeInCache,
            cache,
            sequentialAccess,
            streamingRowsRequested,
            suppressLobLocator,
            cancellationToken,
            deferBulkBodyMaterialization: deferBulkBodyMaterialization,
            bulkCteSnapshots: bulkCteSnapshots);

    internal IPreparedQueryCommand<TResult> PrepareTerminal<TResult>(QueryCommand<TResult> command, bool storeInCache,
        CancellationToken token, PreparationMetrics? metrics, bool createEnumerator = false, PreparedCommandCache cache = PreparedCommandCache.Connection,
        bool deferBulkBodyMaterialization = false)
        => GetPreparedQueryCommandCore<TResult>(command, false, null, createEnumerator, storeInCache,
            cache, false, false, false, token, true, metrics, deferBulkBodyMaterialization);

    /// <summary>
    /// Boxed counterpart of <see cref="GetPreparedQueryCommand{TResult}(QueryCommand{TResult}, bool, bool, PreparedCommandCache, bool, bool, bool, CancellationToken, bool, IReadOnlyDictionary{CteMutation, object}?)"/>
    /// for a non-generic <see cref="QueryCommand"/>: the statement is planned exactly as the typed path
    /// would plan it, but the row mapper materializes <see cref="QueryCommand.ResultType"/> and boxes each
    /// row, so the prepared command can be held as <see cref="IPreparedQueryCommand{TResult}"/> of
    /// <see cref="object"/> without constructing a generic command type at runtime.
    /// </summary>
    internal IPreparedQueryCommand<object?> GetObjectPreparedQueryCommand(QueryCommand queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, CancellationToken cancellationToken, bool deferBulkBodyMaterialization = false, IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        var resultType = queryCommand.ResultType
            ?? throw new InvalidOperationException("A non-generic query command must carry a result type before it can be prepared for boxed execution.");

        return GetPreparedQueryCommandCore<object?>(
            queryCommand,
            boxed: true,
            boxedResultType: resultType,
            createEnumerator,
            storeInCache,
            cache,
            sequentialAccess: false,
            streamingRowsRequested: false,
            suppressLobLocator: false,
            cancellationToken,
            deferBulkBodyMaterialization: deferBulkBodyMaterialization,
            bulkCteSnapshots: bulkCteSnapshots);
    }

    /// <summary>
    /// Resolves the row mapper for one preparation. Kept as a direct call (not a delegate parameter) so a
    /// warm execution path allocates nothing for the choice between the typed and boxed mapper.
    /// </summary>
    private Func<IDataRecord, TRow> BuildMap<TRow>(QueryCommand queryCommand, string? sql, bool streaming, bool boxed, Type? boxedResultType, bool useMapperCache = true)
    {
        var inner = boxed
            ? (Func<IDataRecord, TRow>)(object)RowMapperFactory.GetOrBuildBoxed(queryCommand, boxedResultType!, sql, _contextType, _logger, _mapColumn, streaming, bypassCache: !useMapperCache)
            : GetMapCached<TRow>(queryCommand, sql, streaming, useMapperCache);
        // #558 observability: every delegate the planner publishes is wrapped (memoized per inner
        // delegate, so hit identity is preserved) so a read can be bound to this delegate being
        // invoked per row (RowMaterializerCounters.Invocations), which is what distinguishes
        // "the plan program materialized the result" from a bypass that merely reuses the same
        // values. The wrapper changes no result.
        return RowMaterializerCounters.WrapCounted(inner);
    }

    private static readonly System.Reflection.MethodInfo CharScalarMI =
        typeof(QueryPlanner).GetMethod(nameof(ConvertCharScalar), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly System.Reflection.MethodInfo CharGetValueMI =
        typeof(System.Data.IDataRecord).GetMethod(nameof(System.Data.IDataRecord.GetValue))!;

    private Func<IDataRecord, TRow>? BuildScalarMap<TRow>(QueryCommand queryCommand, string? sql, bool boxed, Type? boxedResultType, bool allowCharFallback, bool useMapperCache = true)
    {
        try
        {
            return BuildMap<TRow>(queryCommand, sql, false, boxed, boxedResultType, useMapperCache);
        }
        catch (NotSupportedException) when (allowCharFallback && IsCharScalar<TRow>(boxed, boxedResultType)
            && queryCommand.OneColumn && queryCommand.SelectList is { Length: 1 } selectList)
        {
            // #558 corrective: a char scalar terminal must produce its value through the
            // compiled program, not the map-less scalar fallback. Only the scalar route
            // (SingleRow && OneColumn) is widened; list/entity char shapes keep refusing
            // at preparation exactly as before.
            var inner = boxed
                ? (Func<IDataRecord, TRow>)(object)RowMapperFactory.GetOrBuildBoxed(
                    queryCommand, boxedResultType!, sql, _contextType, _logger, BuildCharColumnExpression, streaming: false, bypassCache: !useMapperCache)
                : RowMapperFactory.GetOrBuild<TRow>(sql ?? string.Empty, _contextType, selectList, oneColumn: true, BuildCharColumnExpression, bypassCache: !useMapperCache);
            return RowMaterializerCounters.WrapCounted(inner);
        }
        catch (NotSupportedException)
        {
            // Only SingleRow scalar shapes keep the legacy map-less path; every other
            // shape (list/stream preparations) keeps refusing at preparation.
            if (!queryCommand.SingleRow || !queryCommand.OneColumn)
                throw;

            return null;
        }
    }

    private static bool IsCharScalar<TRow>(bool boxed, Type? boxedResultType)
    {
        var effective = boxed ? boxedResultType : typeof(TRow);
        return effective == typeof(char) || effective == typeof(char?);
    }

    private static readonly System.Reflection.MethodInfo CharIsDBNullMI =
        typeof(System.Data.IDataRecord).GetMethod(nameof(System.Data.IDataRecord.IsDBNull))!;

    private static Expression BuildCharColumnExpression(SelectExpression column, Expression record)
    {
        // Mirror MapColumn's null handling (RowMapperFactory): nullable columns yield null,
        // DefaultOnNull scalar terminals (*OrDefault) yield default, otherwise the raw
        // getter throws InvalidOperationException on DBNull — exactly what the map-less
        // scalar fallback produced for First/FirstOrDefault over a NULL char.
        var targetType = column.PropertyType;
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        Expression value = Expression.Convert(
            Expression.Call(
                CharScalarMI,
                Expression.Call(record, CharGetValueMI, Expression.Constant(column.Index))),
            underlying);
        if (column.Nullable)
        {
            return Expression.Condition(
                Expression.Call(record, CharIsDBNullMI, Expression.Constant(column.Index)),
                Expression.Constant(null, targetType),
                value.Type == targetType ? value : Expression.Convert(value, targetType));
        }

        if (column.DefaultOnNull)
        {
            return Expression.Condition(
                Expression.Call(record, CharIsDBNullMI, Expression.Constant(column.Index)),
                Expression.Default(targetType),
                value);
        }

        return value;
    }

    // Scalar-only char conversion with fallback-identical semantics: a NULL reaching
    // here (unguarded non-nullable column) throws InvalidOperationException like the
    // reader getters do; every other value goes through Convert.ChangeType exactly as
    // the map-less ConvertScalar fallthrough did, so empty/multi-character strings
    // keep their FormatException unwrapped.
    private static object? ConvertCharScalar(object? value)
    {
        if (value is null or DBNull)
            throw new InvalidOperationException();

        return value is char c ? c : Convert.ChangeType(value, typeof(char));
    }

    private IPreparedQueryCommand<TRow> GetPreparedQueryCommandCore<TRow>(
        QueryCommand queryCommand,
        bool boxed,
        Type? boxedResultType,
        bool createEnumerator,
        bool storeInCache,
        PreparedCommandCache cache,
        bool sequentialAccess,
        bool streamingRowsRequested,
        bool suppressLobLocator,
        CancellationToken cancellationToken,
        bool terminalOwnsPreparation = false,
        PreparationMetrics? terminalMetrics = null,
        bool deferBulkBodyMaterialization = false,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        using var activity = terminalOwnsPreparation ? null : QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare);
        using var ownedMetrics = !terminalOwnsPreparation && _context is DataContext observed
            ? observed.BeginPreparationMetrics() : null;
        var metrics = terminalMetrics ?? ownedMetrics;
        // The command-reuse policy travels as this call's parameter only. None means a command per
        // execution, so the plan cache is neither read nor filled; clearing the local storeInCache keeps
        // QueryCommand.Cache (shared, sticky) untouched.
        if (cache == PreparedCommandCache.None)
            storeInCache = false;

        // A data-modifying CTE makes the whole statement side-effecting, so its plan must never be
        // shared: the mutation's shape (row count, target columns) is not captured by the CTE query.
        // Clear the call-local storeInCache rather than queryCommand.Cache, which is sticky and would
        // disable plan caching for a shared command (the context-wide Any/Count command) on every later
        // query. Both the lookup and store gates below test storeInCache, so they skip.
        if (queryCommand.HasDataModifyingCte)
            storeInCache = false;

        QueryPlan? queryPlan = null;
        IDbCommandHolder? planCache = null;

        var ext = queryCommand.CustomData as RawSqlOverride;

        // Entity access is entirely off when no interceptor is registered: no requirements are
        // collected, compared or demanded, so the disabled state costs nothing on the hot path.
        var dynamicAccessEnabled = _context is DataContext { HasEntityAccessPolicy: true };
        var entityAccessEnabled = DataContext.StaticEntityAccessPolicies is { Length: > 0 } || dynamicAccessEnabled;

        // Keep the authored fields before preparation mutates the command, but only walk the
        // raw expression graph if this call actually publishes a normalized holder.
        using var rawPublication = storeInCache && !queryCommand.IsPrepared && ext is null && !entityAccessEnabled
            && NativeProjectionRoute.IsPlainProjection(queryCommand)
            ? QueryCommand.BeginRawPublication(queryCommand)
            : default;

        // No pre-IR raw/native bypass and no plan search during preparation: every command builds its
        // IR (shape, fingerprint, captures, handles and slots) first; the first factual plan search
        // happens below, after EnsureAnalysis has completed and emitted IR readiness.
        if (!queryCommand.IsPrepared)
            queryCommand.PrepareCommand(false, cancellationToken);
        else
            queryCommand.RefreshInValuesShape();

        var analysis = queryCommand.EnsureAnalysis();
        ref readonly var ir = ref analysis.Roots;

        // CTE preparation establishes the declaration order that is actually rendered.
        // #559 B-02: engine-rendered identity SQL travels the canonical plan route without
        // the user raw-SQL gate; caller-supplied overrides keep it.
        var usesRawSql = !queryCommand.IsEngineRenderedSql
            && queryCommand.ContainsRawSql(includeUnmappedSqlSources: true);

        // Access requirements are collected only when a plan is actually built (or for a deferred
        // bulk CTE, which must be authorized before its source is enumerated). A cache hit reuses
        // the stored plan's requirements: the executor demands the dynamic policies against them
        // and the static policy is memoized on the plan, so the hit path does not walk the command
        // graph for a security audit.
        EntityAccessRequirements? accessRequirements = null;

        // A deferred bulk-insert CTE has not enumerated the application's source yet. Demand the
        // complete entity/operation set here, before the render below materializes the source, and
        // attach the execution-local grant to the (never cached, side-effecting) plan so this same
        // execution does not ask twice. A composition-time grant is never carried: every preparation
        // of a deferred CTE runs this demand on the context that is about to execute it.
        EntityAccessRequirements.Grant? deferredBulkGrant = null;
        if (entityAccessEnabled && queryCommand.HasDeferredBulkCte && _context is DataContext accessGate)
        {
            accessRequirements = EntityAccessRequirements.ForQuery(queryCommand);
            deferredBulkGrant = accessGate.DemandBulkInsertAccess(accessRequirements);
        }

        if (queryCommand.HasUnkeyedTupleInValues)
            storeInCache = false;

        // A row enumeration that projects a live Stream/TextReader member needs the same sequential
        // access as the single-column LOB terminals: the SQL gains the dialect locator (SQLite rowid),
        // the reader behavior carries SequentialAccess and the compiled mapper reads GetStream/
        // GetTextReader instead of buffering. Such a plan is never cached, so a later buffered
        // preparation of the same shape cannot pick up the streaming behavior/mapper.
        //
        // Only the ToAsyncEnumerable terminal requests this (streamingRowsRequested), matching the
        // documented contract; the other enumerator terminals (ToEnumerable/Pipeline/CreateEnumerator)
        // stay on the buffered path and reject the shape. The projection is validated before the SQL
        // is rendered so an unsupported shape fails with an actionable message.
        var streamingRows = streamingRowsRequested && createEnumerator && RowMapperFactory.HasStreamingColumns(queryCommand.SelectList);
        if (streamingRows)
        {
            RowMapperFactory.ValidateStreamingColumns(queryCommand.SelectList);

            if (!_dialect().SupportsSequentialAccess)
                throw new NotSupportedException(
                    $"Streaming row projections are not supported by the {_dialect().GetType().Name} provider; they require sequential-access support (PostgreSQL, SQL Server or SQLite).");

            sequentialAccess = true;
            storeInCache = false;
        }

        // The first factual plan search of a cacheable preparation is the single logical search
        // below: it runs only after IR readiness and the analysis shape/fingerprint/captures/
        // handles/slots are complete, reads the store exactly once, and traces exactly once.
        List<Parameter>? renderedParameters = null;
        RenderedSqlPlanShape? renderedShape = null;
        object?[]? boundValues = null;
        var layoutConflict = false;
        {
            if (queryCommand.Cache && storeInCache)
            {
                // A runtime SQL argument can change the statement or require validation even when the
                // expression tree is unchanged. Render once to get the exact SQL and binding layout;
                // cache the resulting plan without putting invocation parameters into its key or factory.
                // #559 B-02 round 7: a repeated slot from distinct receivers groups by
                // NORMALIZED values at render (converter-aware de-duplication the raw
                // stamp cannot reproduce pre-render), so render first and key this
                // variant by its actual rendered layout (SQL text + parameter names).
                var needsRenderedLayout = QueryPlan.HasRepeatedSlotDistinctReceivers(analysis);
                if (ext is null && (queryCommand.HasUnkeyedSqlShape || needsRenderedLayout))
                {
                    var (sql, parameters, capture) = MakeSelectInternal(in ir);
                    renderedParameters = parameters;
                    var factory = new PreparedCommandFactory(sql!, queryCommand.ResolvedCommandTimeout,
                        parameters, requiresInvocationValues: parameters.Count > 0);
                    renderedShape = new RenderedSqlPlanShape(factory, capture!.Finalize(sql!, parameters), sequentialAccess);
                }

                var planSql = renderedShape?.Factory.CommandText ?? ext?.ManualSql;
                queryPlan = queryCommand.GetOrCreatePlanKey(planSql, renderedShape, metrics, analysis);
                if (needsRenderedLayout)
                    queryPlan.IsRenderedLayoutVariant = true;
                if (!queryPlan.HasPreparedKey)
                {
                    // An unrepresentable prepared shape (an opaque extension the renderer rejects) has no
                    // IR identity. Refuse to cache it instead of falling back to a structural comparison.
                    storeInCache = false;
                }
                else
                {
                    var probeStarted = metrics?.Start(QueryPreparationEvents.CacheProbe);
                    QueryIrDiagnostics.OnPlanLookup(queryCommand, analysis);
                    // One logical search, one store read: the fingerprint probe serves the core
                    // and streaming-requested cells (shareability decided in the bucket), the
                    // candidate-hash probe serves raw-SQL and rendered-shape cells whose plan
                    // identity is not the bare fingerprint.
                    // #559 B-02 round 10: rendered-shape variants share the fingerprint
                    // bucket with their fingerprint-path twins (unified addressing);
                    // CanShareProgram/Find discriminate by stamp + shape within it.
                    var fingerprintProbe = ext is null && analysis.Shape is not null;
                    var cacheHit = QueryPlanStore.Search(
                        _contextType, queryCommand, analysis.Shape, queryPlan, fingerprintProbe, out planCache, out var storedPlan);
                    if (planCache is DbPreparedQueryCommand<TRow> existing
                        && existing.UsesRawSql != usesRawSql)
                    {
                        cacheHit = false;
                        planCache = null;
                        storeInCache = false;
                    }
                    metrics?.Record(QueryPreparationEvents.CacheProbe, cacheHit ? QueryPreparationOutcome.Hit : QueryPreparationOutcome.Miss, probeStarted);
                    if (cacheHit)
                    {
                        // Remember the cached instance so the next lookup of this command can match it by
                        // reference rather than re-comparing the whole expression tree.
                        queryCommand.CacheStoredPlanKey(storedPlan!, planSql);
                    }
                }
            }

            // A raw override's key verifies the ordered names. Only this invocation reads its bag.
            boundValues = planCache is not null ? ext?.ReadValues() : null;
            if (ext is null && planCache is DbPreparedQueryCommand<TRow> { NeedsParamRefresh: true } hit)
            {
                if (renderedParameters is not null)
                {
                    boundValues = new object?[renderedParameters.Count];
                    CopyInvocationValues(renderedParameters, boundValues);
                }
                else if (!hit.HasPreparedCaptures)
                {
                    // #559 B-02 round 11: a rendered-shape hit whose candidate did not
                    // render (fingerprint path) has no stored binder to read — bind from
                    // this invocation's own render instead of falling through to a
                    // duplicate publication of the same canonical variant.
                    var (_, renderedParams2, _) = MakeSelectInternal(in ir);
                    boundValues = new object?[renderedParams2.Count];
                    CopyInvocationValues(renderedParams2, boundValues);
                }
                else
                {
                    (boundValues, layoutConflict) = ReadInvocationValues(queryCommand, analysis, hit);
                }

                if (boundValues is null)
                {
                    // The rendered parameter layout disagrees with this candidate. A layout
                    // conflict (distinct sources merged into one published placeholder now
                    // read different values) continues as a miss for this invocation's
                    // actual layout below WITHOUT clearing the call-local publish policy
                    // (#559 B-02): the miss branch re-renders the current layout and
                    // attempts canonical publication; when the store already holds a
                    // different layout under this key, its winner check keeps this
                    // invocation execution-local instead of replacing the plan. A binderless
                    // candidate (seam-detached binder) keeps the execution-local rule.
                    planCache = null;
                    if (!layoutConflict)
                        storeInCache = false;
                }
            }
        }

        if (planCache is null)
        {
            if ((_logger?.IsEnabled(LogLevel.Debug) ?? false) && storeInCache && queryCommand.Cache)
                _logger.LogDebug("Query plan cache miss with hash: {hash}", queryPlan!.GetHashCode());

            // One diagnostic per prepared pair command: a query with two or more collection JoinInto
            // declarations renders a cartesian product of parent rows. The flag is command state, never
            // part of the plan key, and is cleared here so a command warns at most once even when its
            // plan is not cached.
            if (queryCommand.PendingJoinIntoCartesianWarning)
            {
                queryCommand.PendingJoinIntoCartesianWarning = false;
                _logger?.LogWarning(
                    "JoinInto.MultipleCollections: {Message}",
                    "The query declares two or more collection JoinInto navigations; their joins multiply the parent rows. " +
                    "Pass JoinOptions.SuppressCartesianWarning() to silence this warning.");
            }

            // Raw-source global-filter skips are collected during preparation and emitted here, on the
            // cache miss only: the list is cleared before logging so a cache hit never re-emits, and a
            // re-preparation replaces (never appends to) the previous list. The warning carries only the
            // entity name, filter key, reason and declared column names — never SQL text, table names,
            // parameters or captured values.
            if (queryCommand.PendingRawSourceFilterSkips is { Count: > 0 } rawSourceFilterSkips)
            {
                queryCommand.PendingRawSourceFilterSkips = null;

                for (var i = 0; i < rawSourceFilterSkips.Count; i++)
                {
                    var skip = rawSourceFilterSkips[i];
                    _queryFilterLogger?.LogWarning(
                        "RawSourceFilterSkipped: EntityType={EntityType}; SourceOrdinal={SourceOrdinal}; FilterKey={FilterKey}; Reason={Reason}; MissingColumns={MissingColumns}",
                        skip.EntityType,
                        skip.SourceOrdinal,
                        skip.FilterKey,
                        skip.Reason,
                        skip.MissingColumns);
                }
            }

            // A planner-rendered statement captures its own parameter occurrences; caller-owned text
            // (RawSqlOverride) has no planner-owned emission and therefore never gets a template.
            var (sql, @params, capture) = renderedShape is not null
                ? (renderedShape.Factory.CommandText, renderedParameters, null)
                : ext is null
                ? MakeSelectInternal(in ir)
                : (ext.ManualSql, ext.MakeParams(), null);

            // A streaming row projection needs a compiled mapper (it materializes the row, including
            // the streaming column); the single-column LOB terminals keep the map-less path below.
            // #558: a SingleRow one-column plan also carries its compiled materializer, so the
            // scalar terminals (ExecuteScalar, cardinality terminals, Count/Any aggregates) read
            // their result through the plan program instead of the map-less scalar conversion.
            // DocumentMode and sequential-access (single-column LOB) plans keep the map-less path.
            // A SingleRow shape whose single column the reader accessor cannot materialize (for
            // example a refused TimeOnly) keeps the map-less path: the scalar branch then owns
            // the conversion/refusal exactly as before this change. Char scalar shapes are the
            // exception handled inside BuildScalarMap (program-built), #558 corrective.
            // #559 B-02 round 8: the publish policy is decided before the mapper is built
            // so an uncached (U) preparation neither looks up nor publishes the mapper
            // artifact; it builds locally and still binds/executes/issues identically.
            var publish = storeInCache && queryCommand.Cache;
            Func<IDataRecord, TRow>? map = streamingRows
                ? BuildMap<TRow>(queryCommand, sql, true, boxed, boxedResultType, useMapperCache: publish)
                : queryCommand.DocumentMode || sequentialAccess
                    ? null
                    : BuildScalarMap<TRow>(queryCommand, sql, boxed, boxedResultType,
                        allowCharFallback: queryCommand.SingleRow
                            || (!terminalOwnsPreparation && !createEnumerator && !streamingRowsRequested),
                        useMapperCache: publish);

            var convertedProjection = publish && queryCommand.SelectList is { } columns
                && Array.Exists(columns, static column => column.Converter is not null);
            var useInvocationMapper = publish && (convertedProjection || _context is DataContext { UsesContextBoundColumnMapping: true });
            var invocationMapper = useInvocationMapper ? map : null;
            var planMapper = useInvocationMapper ? null : map;
            var generatedImplicitPlan = publish && ext is null;
            var noParams = !(@params?.Count > 0);
            var needsParamRefresh = renderedShape is not null && !noParams;
            if (!noParams && renderedShape is null)
            {
                var parameterList = @params!;
                for (var i = 0; i < parameterList.Count; i++)
                {
                    var parameter = parameterList[i];
                    if (!IsRuntimeParam(parameter.Name)
                        && !(generatedImplicitPlan ? CanRetainPlanSeed(parameter) : parameter.Stable))
                    {
                        needsParamRefresh = true;
                        break;
                    }
                }
            }

            // A published plan keeps caller-owned values out of both its factory and diagnostics.
            // Uncached preparation retains the values belonging to that particular prepared command.
            var requiresInvocationValues = publish && (ext is null ? needsParamRefresh : !noParams);
            if (requiresInvocationValues)
            {
                boundValues = new object?[@params!.Count];
                CopyInvocationValues(@params, boundValues);
            }

            var commandTimeout = queryCommand.ResolvedCommandTimeout;
            var factory = renderedShape?.Factory
                ?? new PreparedCommandFactory(sql!, commandTimeout, @params, requiresInvocationValues);
            var planParameters = factory.CreatePlanParameters(_createParamSimple);

            // Some drivers (ClickHouse) turn CommandBehavior.SingleRow into an extra LIMIT 1. The
            // dialect already renders a limit for a single-row command, so the hint must be dropped
            // there to avoid a duplicated clause.
            var singleRow = queryCommand.SingleRow && _dialect().SupportsCommandBehaviorSingleRow;

            if (entityAccessEnabled)
                accessRequirements ??= EntityAccessRequirements.ForQuery(queryCommand);

            var compiledQuery = new DbPreparedQueryCommand<TRow>(factory, planParameters, planMapper, new PreparedCommandOptions(singleRow, ext is null ? sql! : null, noParams, needsParamRefresh)
            {
                SequentialAccess = sequentialAccess,
                Cache = cache,
            }, trackConnectionLifetime: publish)
            {
                RequiresInvocationMapper = invocationMapper is not null,
                MappingVariant = queryCommand.MappingVariant,
                RouteAsWrite = queryCommand.RouteAsWrite,
                RouteEntityType = queryCommand.RouteEntityType,
                RouteSources = CommandRouteSources.Collect(queryCommand),
                ParameterLimitDialect = _dialect(),
                UsesRawSql = usesRawSql,
                AccessRequirements = accessRequirements,
                InvocationGrant = deferredBulkGrant,
            };

            if (DataContext.StaticEntityAccessPolicies is { Length: > 0 })
                compiledQuery.StaticAccess.Demand(_context, accessRequirements);

            // Attach the policy the planning dialect resolved and, when the statement is planner-rendered,
            // the immutable occurrence template. The policy is attached even without a template because it
            // also selects the PostgreSQL final-value guard on every checkout (D5); caller-owned text
            // (`RawSqlOverride`) keeps no template because it carries no planner-owned emission.
            compiledQuery.SetParameterTemplate(
                renderedShape is not null
                    ? renderedShape.Template
                    : ext is null && capture is not null && sql is not null && @params is not null
                    ? capture.Finalize(sql, @params)
                    : null,
                SqlStringLiteralPolicies.For(_dialect()));

            if (createEnumerator)
                compiledQuery.EnableStreaming();

            if (publish)
            {
                // #554 OQ-554-2 narrow-fix: an invocation cancelled in the lookup-to-Set window
                // must not publish its plan; the token is checked at the publication gate.
                cancellationToken.ThrowIfCancellationRequested();
                var cacheVersion = queryPlan!.GetSqlCacheVersion();
                var preparedCaptures = analysis.Captures;
                // A hit must be able to bind every refreshed value without rendering the statement
                // again. A plan whose parameters are not provable, or whose capture-backed slots are
                // missing from the prepared key, is not stored: this invocation keeps its own values
                // and the next call takes an ordinary miss instead of reusing an unbindable plan.
                var binderProvable = !needsParamRefresh
                    || ext is not null
                    || renderedShape is not null
                    || (InvocationSlotBinder.AreProvable(@params!, compiledQuery.DbCommandParams)
                        && (!InvocationSlotBinder.RequiresCaptures(@params!)
                            || preparedCaptures is { Length: > 0 }));
                if (!binderProvable)
                {
                    return Complete(
                        BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper),
                        QueryPreparationOutcome.Miss);
                }

                var publishStarted = metrics?.Start(QueryPreparationEvents.Publication);
                // The prepared IR key carries the capture slots; the first hit builds the binder and
                // reads the live values from the probe's handles, so a cold miss never compiles readers.
                // A shape-stable inline membership array has no capture slot but still needs the binder
                // to rebuild its own provider array on every hit.
                if (ext is null && needsParamRefresh && renderedShape is null)
                {
                    // #559 B-02 round 5: hand the binder the preparation's actual
                    // occurrence → parameter map (renderer de-duplication grouping),
                    // computed from the same single layout assignment as the plan stamp.
                    var layout = QueryPlan.GetLayout(analysis, queryCommand);
                    var occurrenceMap = InvocationSlotBinder.BuildOccurrenceMap(
                        preparedCaptures, analysis.Handles, @params!, layout.Groups, layout.Values, layout.HasValue, queryCommand);
                    compiledQuery.SetPreparedCaptures(preparedCaptures, @params, occurrenceMap);
                }

                // #559 B-02: a refresh-needing plan is published only when its slot binder
                // demonstrably builds. Descriptor provability alone (AreProvable above) does
                // not guarantee binder creation; publishing a binderless plan would silently
                // degrade every later hit into execution-local re-preparation. An unbindable
                // preparation keeps its own values on this invocation, exactly like the
                // !binderProvable return above.
                if (ext is null && needsParamRefresh && renderedShape is null && !compiledQuery.EnsureParamBinder())
                {
                    return Complete(
                        BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper),
                        QueryPreparationOutcome.Miss);
                }

                var (storedKey, holder) = QueryPlanStore.Set(_contextType, cacheVersion, compiledQuery, out var published);
                if (published)
                {
                    if (!needsParamRefresh && rawPublication.Materialize() is { } rawShape)
                        QueryPlanStore.SetRaw(_contextType, storedKey, holder, rawShape, queryCommand);
                    QueryIrDiagnostics.OnPlanPublish(queryCommand);
                    metrics?.Record(QueryPreparationEvents.Publication, null, publishStarted);
                }
                queryCommand.CacheStoredPlanKey(storedKey, renderedShape?.Factory.CommandText ?? ext?.ManualSql);
                if (!ReferenceEquals(holder, compiledQuery))
                {
                    // This invocation already rendered its own values. Reuse them with the winning
                    // holder only if the two render layouts agree, without evaluating the inputs again.
                    if (holder is not DbPreparedQueryCommand<TRow> winner
                        || winner.CommandText != compiledQuery.CommandText
                        || winner.Behavior != compiledQuery.Behavior
                        || winner.NeedsParamRefresh != compiledQuery.NeedsParamRefresh
                        || winner.RequiresInvocationMapper != compiledQuery.RequiresInvocationMapper
                        || winner.UsesRawSql != compiledQuery.UsesRawSql
                        || !Equals(winner.AccessRequirements, compiledQuery.AccessRequirements)
                        || !winner.ParamSeeds.SequenceEqual(compiledQuery.ParamSeeds))
                    {
                        return Complete(BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper), QueryPreparationOutcome.Miss);
                    }

                    compiledQuery = winner;
                    if (createEnumerator)
                        compiledQuery.EnableStreaming();
                }
            }

            return Complete(BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper),
                queryPlan is null ? QueryPreparationOutcome.Bypass : QueryPreparationOutcome.Miss);
        }
        else
        {
#if DEBUG
            if (_logger?.IsEnabled(LogLevel.Debug) ?? false) _logger.LogDebug("Query plan cache hit");
#endif

            // A diagnostic collected while preparing a command that then hit the plan cache belongs to a
            // preparation whose SQL was already built (and warned about) by the earlier miss. Discarding
            // it here keeps the list from surviving on the command, where a later uncached call on the
            // same command would replay it outside its owning preparation.
            queryCommand.PendingRawSourceFilterSkips = null;

            var compiledQuery = (DbPreparedQueryCommand<TRow>)planCache;

            if (queryCommand.CustomData is RawSqlOverride)
            {
                Debug.Assert(string.IsNullOrEmpty(compiledQuery.SqlStmt), "SqlStmt must be null");
            }
            else if (string.IsNullOrEmpty(compiledQuery.SqlStmt))
            {
                Debug.Fail("SqlStmt must be not null");
            }

            // A plan can be stored by a buffered terminal (createEnumerator: false) and later requested
            // by a streaming one, so enable streaming on demand. The executor creates and configures
            // a fresh enumerator for each consumption.
            if (createEnumerator && !compiledQuery.StreamingEnabled)
                compiledQuery.EnableStreaming();

            var invocationMapper = compiledQuery.RequiresInvocationMapper
                ? BuildMap<TRow>(queryCommand, compiledQuery.CommandText, streamingRows, boxed, boxedResultType)
                : null;

            return Complete(BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper), QueryPreparationOutcome.Hit);
        }

        IPreparedQueryCommand<TRow> Complete(IPreparedQueryCommand<TRow> result, QueryPreparationOutcome outcome)
            => metrics is null ? result : metrics.Complete(result, outcome);

        (string?, List<Parameter>, SqlParameterTemplateCapture?) MakeSelectInternal(in QueryIrCommand ir)
        {
            var @params = new List<Parameter>();
            var aliasProvider = new DefaultAliasProvider();
            var capture = new SqlParameterTemplateCapture();
            var renderCapturedValues = new CapturedValueCache(analysis);
            var sql = MakeSelect(queryCommand, false, @params, queryCommand, aliasProvider, sequentialAccess, suppressLobLocator, capture, metrics, deferBulkBodyMaterialization, bulkCteSnapshots, renderCapturedValues, in ir);
            return (sql, @params, capture);
        }
    }

    // The statement's placeholder order is authoritative. A count or binding mismatch rejects this
    // candidate for the current invocation without changing the plan. The layout-conflict flag
    // distinguishes a genuinely different current layout (miss for the current layout) from a
    // binderless candidate (execution-local rule at the caller).
    private (object?[]? Values, bool LayoutConflict) ReadInvocationValues<TResult>(
        QueryCommand queryCommand,
        QueryAnalysis analysis,
        DbPreparedQueryCommand<TResult> compiledQuery)
    {
        var dbCommandParams = compiledQuery.DbCommandParams;
        var values = new object?[dbCommandParams.Count];

        // Receivers belong to the live command, never to the plan shared across callers.
        if (compiledQuery.TryGetParamBinder(out var preparedBinder))
        {
            // #556 narrow-fix (a6): the shape evaluation of this call already evaluated its
            // captured collections into partitions on this command (that read folded their
            // lengths into the plan key). Hand those evaluated partitions to the binder by
            // capture slot so a value-list group binds from this call's captures instead of
            // evaluating the collection expression a second time. Ambiguous slots (one key
            // from several sites) are skipped and keep the evaluation path.
            // #559 B-02 round 5: the layout computed for identity (memoized on the
            // analysis) carries the slot values it already read for grouping; the binder
            // reuses them instead of evaluating the same getters a second time.
            var layout = QueryPlan.GetLayout(analysis, queryCommand);
            var outcome = preparedBinder!.TryBind(analysis.Handles, values, queryCommand,
                    EvaluatedPartitions(queryCommand), EvaluatedLookups(queryCommand),
                    layout.HasValue.Length == analysis.Captures.Length ? layout.Values : null,
                    layout.HasValue.Length == analysis.Captures.Length ? layout.HasValue : null);
            if (outcome == BindOutcome.Bound)
            {
                Interlocked.Increment(ref _preparedSlotBinds);
                return (values, false);
            }

            Interlocked.Increment(ref _preparedSlotRejects);

            if (outcome == BindOutcome.LayoutConflict)
            {
                // #559 B-02: this invocation's layout genuinely differs from the published
                // plan (merged slot reads different values per source). Continue as a miss
                // for the current layout below; the miss branch attempts canonical
                // publication and the store's winner check keeps a colliding cell local.
                return (null, true);
            }

            // #559 B-02: any other reject on a verified hit is a plan/binding inconsistency,
            // not a cue to silently re-prepare the same invocation. Publication guarantees
            // the binder exists (see the publish gate); surface the mismatch contractually
            // instead of hiding it behind an execution-local second preparation.
            throw new InvalidOperationException(
                "The published query plan's parameter binder rejected the current invocation: " +
                "its capture slots do not match the plan layout. Refusing to re-prepare silently (#559 B-02).");
        }

        // No binder: reachable only when the binder was detached after publication (test seam).
        // Production publication refuses binderless refresh-needing plans, so this invocation
        // must not reuse the plan with values it cannot prove; the caller builds an
        // execution-local command instead.
        return (null, false);
    }

    // The value-list partitions this call's shape evaluation already produced, keyed by the
    // ordered capture slots + computation site of their collection site, plus a per-key
    // occurrence index (round 6, 556-DUPLICATE-PARTITION-BOUNDARIES): sites sharing one full
    // key — identical computed expressions (round 5 kept the first partition, which submits
    // the first site's elements to the second site when a getter returns different lists per
    // read) and plain-capture duplicates (previously omitted, forcing bind re-reads) — are
    // distinguished by their evaluation order, and each binder group binds its own site's
    // partition. Unique keys keep occurrence 0, exactly as before.
    private static IReadOnlyDictionary<EvaluatedPartitionKey, InValuesPartition>? EvaluatedPartitions(QueryCommand queryCommand)
    {
        if (queryCommand.InValuesPartitions is not { Count: > 0 } partitions)
            return null;

        Dictionary<EvaluatedPartitionKey, InValuesPartition>? map = null;
        Dictionary<EvaluatedPartitionKey, int>? occurrences = null;
        foreach (var (expression, partition) in partitions)
        {
            if (EvaluatedKey(expression) is not { } baseKey)
                continue;
            occurrences ??= [];
            var occurrence = occurrences.GetValueOrDefault(baseKey);
            occurrences[baseKey] = occurrence + 1;
            (map ??= []).Add(baseKey.WithOccurrence(occurrence), partition);
        }

        return map is { Count: > 0 } ? map : null;
    }

    // The lookup entries this call's shape evaluation already produced, keyed by the capture
    // slot of the indexed collection. Same ambiguity rule as EvaluatedPartitions.
    private static IReadOnlyDictionary<EvaluatedPartitionKey, List<LookupEntry>>? EvaluatedLookups(QueryCommand queryCommand)
    {
        if (queryCommand.LookupPartitions is not { Count: > 0 } lookups)
            return null;

        Dictionary<EvaluatedPartitionKey, List<LookupEntry>>? map = null;
        Dictionary<EvaluatedPartitionKey, int>? occurrences = null;
        foreach (var (node, entries) in lookups)
        {
            if (!DictionaryLookup.TryGetLookup(node, out var collection, out _)
                || EvaluatedKey(collection) is not { } baseKey)
                continue;
            // Round 6: per-key occurrence index, same rule as EvaluatedPartitions.
            occurrences ??= [];
            var occurrence = occurrences.GetValueOrDefault(baseKey);
            occurrences[baseKey] = occurrence + 1;
            (map ??= []).Add(baseKey.WithOccurrence(occurrence), entries);
        }

        return map is { Count: > 0 } ? map : null;
    }

    // The evaluated-partition key of one shape-evaluated collection site: the plain capture key
    // when the site is a captured member chain, or the ordered capture slots of a computed
    // collection expression (round 2: exactly one slot, 556-A7-COMPUTED-COLLECTION-REREAD;
    // round 3: any positive slot count, so a multi-slot computed collection such as
    // a.List.Concat(b.List) reuses its shape evaluation instead of being re-read at bind;
    // round 4: plus the computation's reader site identity, so two different computations over
    // the same ordered slots in one predicate (Concat vs Union) keep separate keys and each
    // binds its own partition instead of falling back to per-group re-evaluation).
    // Slot-free expressions have no key and keep the binder's evaluation path.
    private static EvaluatedPartitionKey? EvaluatedKey(System.Linq.Expressions.Expression expression)
    {
        if (ParameterSlotKey.TryCreate(expression) is { } key)
            return new EvaluatedPartitionKey(key);
        if (ParameterSource.TryCreate(expression) is { } source
            && source.Slots is { Length: > 0 } slots
            && source.ReaderSiteKey is { } site)
        {
            var keys = new ParameterSlotKey[slots.Length];
            for (var i = 0; i < slots.Length; i++)
                keys[i] = new ParameterSlotKey(slots[i].ClosureType, slots[i].Path);
            return new EvaluatedPartitionKey(keys, site);
        }

        return null;
    }

    private static void CopyInvocationValues(IReadOnlyList<Parameter> parameters, Span<object?> values)
    {
        for (var i = 0; i < values.Length; i++)
            values[i] = parameters[i].Value ?? DBNull.Value;
    }

    public void ResetPreparation(QueryCommand queryCommand)
    {
        //_clearCache = true;
    }

    // A table source is immutable, so one instance can be shared by every query (and cached plan)
    // that selects from the entity. This removes a small allocation and a metadata lookup per join.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FromExpression> _fromCache = new();

    internal static void ClearFromCache() => _fromCache.Clear();

    private FromExpression GetFrom(Type t) => GetFrom(t, _scopeResolver.Resolve(t));

    private FromExpression GetFrom(Type t, MappingVariant variant, bool preparingSelect = false)
    {
        // Only the built-in default mapping is process-wide. A custom provider can supply a
        // different physical source even for MappingVariant.Default.
        var cacheable = variant == MappingVariant.Default && _metadataProvider is DefaultEntityMetadataProvider;
        if (cacheable && _fromCache.TryGetValue(t, out var cached))
            return cached;

        // Keep the established registration boundary: resolving an arbitrary CLR type here must not
        // silently publish an auto-built table mapping. From<T>() (or another mapping entry point)
        // registers the entity before a query can reach this renderer. Scoped providers may then
        // derive the variant-specific variant from that registered entity.
        if (!DataContextCache.Metadata.TryGetValue(t, out var registered) || string.IsNullOrEmpty(registered.TableName))
        {
            if (preparingSelect && _context is DataContext context)
                context.CheckRawSqlAllowed();
            throw new BuildSqlCommandException(
                $"Table name is not registered for type {t}. Materialize the entity first (for example with {nameof(DataContextExtensions.From)}<{t.Name}>()) so its metadata is registered.");
        }

        var entity = _metadataProvider.GetMetadata(t, variant);
        if (!string.IsNullOrEmpty(entity.TableName))
        {
            var from = new FromExpression(entity.TableName, entity.Schema, entity.IsTableNameAuto, t.IsInterface)
            {
                AttributeSchema = (entity as EntityMetadata)?.AttributeSchema,
            };
            if (cacheable)
                _fromCache.TryAdd(t, from);
            return from;
        }

        // Table names come from the entity metadata, registered the first time the entity is
        // materialized (From<T>()/EntityBuilder<T>). Reaching this point means the type was never
        // registered, so a table name cannot be produced.
        if (preparingSelect && _context is DataContext dataContext)
            dataContext.CheckRawSqlAllowed();
        throw new BuildSqlCommandException(
            $"Table name is not registered for type {t}. Materialize the entity first (for example with {nameof(DataContextExtensions.From)}<{t.Name}>()) so its metadata is registered.");
    }

    public FromExpression? GetFrom(Type srcType, QueryCommand? queryCommand)
    {
        if (srcType != typeof(TableAlias))
        {
            if (queryCommand?.Joins?.Length > 0 && srcType.IsAssignableTo(typeof(IProjection)))
            {
                var propT1 = srcType.GetProperty("Item1") ?? throw new BuildSqlCommandException($"Projection {srcType} must have Item1 property");

                var scope = queryCommand is { MappingVariant: var selected } && selected != MappingVariant.Default
                    ? selected
                    : _scopeResolver.Resolve(propT1.PropertyType);
                var f = GetFrom(propT1.PropertyType, scope, preparingSelect: true);

                return f;
            }
            else
            {
                var scope = queryCommand is { MappingVariant: var selected } && selected != MappingVariant.Default
                    ? selected
                    : _scopeResolver.Resolve(srcType);
                return GetFrom(srcType, scope, preparingSelect: queryCommand is not null);
            }
        }
        else
            return null;
    }

    private Func<IDataRecord, TResult> GetMapCached<TResult>(QueryCommand queryCommand, string? sql, bool streaming, bool useMapperCache = true)
    {
        return RowMapperFactory.GetOrBuild<TResult>(queryCommand, sql, _contextType, _logger, _mapColumn, streaming, bypassCache: !useMapperCache);
    }
}
