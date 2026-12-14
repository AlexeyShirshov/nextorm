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

    // D201-3 recipe diagnostics: how many pre-preparation candidates were published after a successful
    // cacheable Set, how many fresh commands actually reused one (staged apply passed validation), and
    // how many eligible probes were rejected (ineligible graph or staged-key/owner mismatch).
    private static int _recipePublishes;
    private static int _recipeReuses;
    private static int _recipeRejections;
    private static int _recipeApplyMismatches;

    // Prepared-IR slot binding coverage: hits whose current closures came from the probe handles, and
    // hits that carried a binder but could not use the probe buffer (superseded probe, another thread).
    // A rejected hit is not reused; the caller builds an execution-local command instead.
    private static int _preparedSlotBinds;
    private static int _preparedSlotRejects;

    /// <summary>Number of published pre-preparation recipe candidates. Diagnostic only.</summary>
    internal static int RecipePublishes => Volatile.Read(ref _recipePublishes);

    /// <summary>Number of fresh commands that reused a recipe candidate. Diagnostic only.</summary>
    internal static int RecipeReuses => Volatile.Read(ref _recipeReuses);

    /// <summary>Number of eligible probes rejected (ineligible graph or staged mismatch). Diagnostic only.</summary>
    internal static int RecipeRejections => Volatile.Read(ref _recipeRejections);

    /// <summary>Number of staged applies rejected by the normalized-key/owner validation. Diagnostic only.</summary>
    internal static int RecipeApplyMismatches => Volatile.Read(ref _recipeApplyMismatches);

    /// <summary>Number of prepared-IR hits bound from the probe's live capture handles. Diagnostic only.</summary>
    internal static int PreparedSlotBinds => Volatile.Read(ref _preparedSlotBinds);

    /// <summary>
    /// Number of prepared-IR hits that carried a binder but could not read this thread's probe buffer
    /// (a superseded probe or another thread). The invocation then runs an execution-local command
    /// instead of reusing the plan. Diagnostic only.
    /// </summary>
    internal static int PreparedSlotRejects => Volatile.Read(ref _preparedSlotRejects);

    /// <summary>Resets the planner's cached-path diagnostic counters to zero. Test seam.</summary>
    internal static void ResetCounters()
    {
        Volatile.Write(ref _recipePublishes, 0);
        Volatile.Write(ref _recipeReuses, 0);
        Volatile.Write(ref _recipeRejections, 0);
        Volatile.Write(ref _recipeApplyMismatches, 0);
        Volatile.Write(ref _preparedSlotBinds, 0);
        Volatile.Write(ref _preparedSlotRejects, 0);
        QueryPlanStore.ResetNativeCounters();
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

    /// <summary>
    /// Whether a plan that needs parameter refresh may join the raw recipe store: only when the raw
    /// shape carries a captured-closure identity and every refreshed parameter is a captured member.
    /// A hit on the same closure instance reads the live members and binds their current values, so the
    /// statement can be reused. A parameter with no captured source (an ambient/static read) has no
    /// identity key, so such a plan keeps the ordinary route exactly as before.
    /// </summary>
    private static bool CanPublishCapturedRecipe(QueryCommand.RawShape shape, List<Parameter>? parameters)
    {
        if (shape.Closures is not { Length: > 0 } || parameters is null)
            return false;

        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (IsRuntimeParam(parameter.Name) || CanRetainPlanSeed(parameter)) continue;
            if (parameter.CapturedKey is null) return false;
        }

        return true;
    }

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
    internal (string? WithSql, string Sql, List<Parameter> Parameters, string? MaxRecursionStmt) RenderSource(QueryCommand source, IParameterProvider? parameterProvider, List<Parameter>? parameters, string? selectInto = null, string parameterNamePrefix = "", string? keyProjection = null, string? runtimeParameterError = null, bool forceProjectionAliases = false, SqlParameterTemplateCapture? capture = null, bool paramMode = false, bool allowRuntimeParameters = false, bool deferBulkBodyMaterialization = false, IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // The statement source renders the same canonical CTE root the identity writer serialises.
        var ir = QueryIrCommand.Capture(source);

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

    internal BatchTemplateCache.Key? DescribeBatchRead(QueryCommand source,
        IReadOnlyDictionary<string, (QueryCommand? Definition, bool TableVariable)>? batchProducers)
    {
        if (_metadataProvider is not DefaultEntityMetadataProvider || _scopeResolver is not DefaultEntityVariantResolver
            || source is not { Cache: true, MappingVariant: { Key: null }, CustomData: null, GroupBy: null }
            || !NativeProjectionRoute.IsPlainProjection(source, preparedBatchRead: source.IsPrepared,
                allowDeferredBatchSource: batchProducers is not null)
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

        // Use exact identity for provider-dependent behavior, never a hash alone. The stamps
        // are detached tokens; the static cache doesn't own the objects from which they came.
        var settings = new BatchTemplateCache.Settings(
            BatchTemplateCache.Stamp(_dialect()), BatchTemplateCache.Stamp(metadata),
            source.ResolvedNamingConvention is not null, from.Table, from.Schema,
            from.IsAutoMapped, source.ResolvedQuoteIdentifiers, source.ResolvedKeywordCase);
        var shape = ShapeIdentity.TryCreate(new ShapeHeader(entityType, source.ResultType, _contextType, 0),
            condition, null, projection);
        return shape is null ? null : new BatchTemplateCache.Key(settings, shape);
    }

    internal BatchStatement? TryRenderBatchRead(QueryCommand source, DefaultParameterProvider provider, string prefix, BatchTemplateCache.EntryKey key, out bool hit)
    {
        hit = false;
        var dialect = _dialect();
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            if (template.SlotCount == 0)
            {
                hit = true;
                return new BatchStatement(template.Format(dialect, []), []);
            }

            // Probe with a private sequence cursor: a rejected shape must not shift names in this
            // step or any of its siblings. ParamMode evaluates the live expressions without SQL.
            var cursor = new DefaultParameterProvider { Position = provider.Position };
            var (_, _, parameters, _) = RenderSource(source, cursor, null, parameterNamePrefix: prefix, paramMode: true);
            if (template.Matches(parameters, prefix, provider.Position))
            {
                provider.Position = cursor.Position;
                hit = true;
                return new BatchStatement(template.Format(dialect, parameters), parameters);
            }

            return null;
        }

        var position = provider.Position;
        var capture = new SqlParameterTemplateCapture();
        var (_, sql, bindings, _) = RenderSource(source, provider, null, parameterNamePrefix: prefix, capture: capture);
        if (capture.Finalize(sql, bindings) is { } occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, key.Step.Shape, prefix, position) is { } candidate)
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
        bool paramMode = false, SqlParameterTemplateCapture? capture = null, bool qualifyTarget = false)
    {
        if (!command.IsPrepared)
            command.PrepareCommand(false, CancellationToken.None);

        // The DML predicate renders the same canonical WHERE root the query identity writer serialises:
        // the view is captured after preparation and consumed by the core below (issue #459, phase 4b.6).
        return RenderPredicateCore(command, parameterProvider, parameters, parameterNamePrefix, lowering,
            paramMode, capture, qualifyTarget, QueryIrCommand.Capture(command));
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
        SqlParameterTemplateCapture? capture = null)
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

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
                    using (var visitor = ctx.CreateColumnVisitor(command.EntityType!, 0, dontNeedAlias: true))
                    {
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

    // Renders a multi-table DELETE: the target is the first table of the prepared joined command, whose
    // joins and condition are rendered through the same source/condition pipeline as a SELECT, so aliases
    // and parameters match the equivalent read query.
    internal (string Sql, List<Parameter> Parameters) RenderDeleteJoin(DeleteJoinCommand command)
        => RenderDeleteJoinCore(command, new DefaultParameterProvider(), new List<Parameter>(), suppressCtes: false);

    internal (string Sql, List<Parameter> Parameters) RenderDeleteJoin(DeleteJoinCommand command, IParameterProvider provider, OutputIntoClause captureInto, string parameterNamePrefix)
        => RenderDeleteJoinCore(command, provider, new List<Parameter>(), suppressCtes: false, captureInto, parameterNamePrefix);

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
        string parameterNamePrefix = "")
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // The joined mutation renders the same canonical source/join/WHERE roots the identity writer
        // serialises: one capture feeds both the WITH clause and the joined statement body.
        var ir = QueryIrCommand.Capture(source);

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

    internal (string Sql, List<Parameter> Parameters) RenderUpdateJoin(UpdateJoinCommand command, IParameterProvider provider, OutputIntoClause captureInto, string parameterNamePrefix)
        => RenderUpdateJoinCore(command, provider, new List<Parameter>(), suppressCtes: false, captureInto, parameterNamePrefix);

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
        string parameterNamePrefix = "")
    {
        var source = command.Source;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);

        // The joined mutation renders the same canonical source/join/WHERE roots the identity writer
        // serialises: one capture feeds both the WITH clause and the joined statement body.
        var ir = QueryIrCommand.Capture(source);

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

        // The render-local captured-value cache (or null for a path that keeps the existing evaluation).
        // Enter/restore makes the scope correct under a nested render triggered by a captured getter.
        // A plain no-cache render with no active outer cache takes the default no-op scope, so the cold
        // path pays only a null check.
        using var capturedScope = capturedValues is not null || CapturedValueCache.Current is not null
            ? CapturedValueCache.Enter(capturedValues)
            : default;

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
    private Func<IDataRecord, TRow> BuildMap<TRow>(QueryCommand queryCommand, string? sql, bool streaming, bool boxed, Type? boxedResultType)
        => boxed
            ? (Func<IDataRecord, TRow>)(object)RowMapperFactory.GetOrBuildBoxed(queryCommand, boxedResultType!, sql, _contextType, _logger, _mapColumn, streaming)
            : GetMapCached<TRow>(queryCommand, sql, streaming);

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
        // Whether the lookup reused this command's memoized plan key. Such a key was probed by an
        // earlier invocation, so a hit that needs invocation values must re-probe the closures.
        var memoizedPlanKey = false;

        var ext = queryCommand.CustomData as RawSqlOverride;

        // Entity access is entirely off when no interceptor is registered: no requirements are
        // collected, compared or demanded, so the disabled state costs nothing on the hot path.
        var dynamicAccessEnabled = _context is DataContext { HasEntityAccessPolicy: true };
        var entityAccessEnabled = DataContext.StaticEntityAccessPolicies is { Length: > 0 } || dynamicAccessEnabled;

        // D201-3 pre-preparation reuse. Verify the fresh descriptor before applying any stored state:
        // a normalized key built after applying the owner's fields cannot prove they belonged to the caller.
        // Anything whose raw graph cannot be proved keeps its ordinary route, and the shared terminal command is excluded
        // by ACTUAL INSTANCE identity of the context's QueryCache.AnyCommand — never by IsPrepared,
        // TResult or command shape.
        QueryCommand.RawShape? recipeShape = null;
        // The verified raw candidate whose prepared state this invocation adopted. Its invocation
        // binder can fill the values from the probe's closure handles instead of re-walking the staged
        // prepared expressions, but only while the normalized lookup selects the same holder.
        QueryPlanStore.RawCandidate? rawHit = null;
        if (!queryCommand.IsPrepared
            && !queryCommand.HasEverPrepared
            && queryCommand.Cache
            && storeInCache
            && ext is null
            && !streamingRowsRequested
            && !queryCommand.HasDataModifyingCte
            && !queryCommand.HasTemporarySource()
            && !IsSharedAnyCommand(queryCommand)
            // The value-free raw fingerprint describes the command graph, not the mapping variant: a
            // recipe prepared for one shard would be adopted by a command targeting another shard and
            // would render the wrong table. Scope-keyed plans keep the ordinary (normalized key) route.
            && queryCommand.MappingVariant == MappingVariant.Default)
        {
            // A global/builder query filter is injected only during preparation and is absent from the
            // value-free raw shape, so a fresh command whose raw graph resolves ANY applicable filter for
            // the live context could otherwise adopt a predicate prepared under a different context (a
            // permissive-to-restrictive transfer leaks rows; the reverse drops the filter). Such a graph is
            // ineligible: skip the whole raw path and take the ordinary preparation route. Metadata-only —
            // no user filter function is invoked for the probe.
            // The probe runs into the single reusable thread-static view, flat commands only (no
            // descriptor allocation, no clause array clones; nested graphs keep the owned capture).
            // The lease spans the whole probe decision below and is released — with a full field
            // reset — from a finally, so the view never retains a closure or context between probes.
            QueryCommand.RawShape? probeView = null;
            // A typed source with a column shape cannot pass the plain-source gate. Avoid
            // scanning its declaration graph for raw reuse; ordinary preparation still validates it.
            if (queryCommand.From?.ColumnShape is null
                && !QueryCommand.HasApplicableFiltersInCommandGraph(queryCommand, queryCommand.DataContext))
            {
                using var key = QueryActivities.Source.StartActivity(QueryActivities.CacheKey);
                using var stage = new PreparationMetrics.Stage(metrics, QueryPreparationEvents.CacheKey);
                probeView = QueryCommand.CaptureRawShapeViewForProbe(queryCommand, out var viewAttempted);
                // Nested graphs (union/CTE/components), reentrant probes while a view is leased, and
                // commands outside the plain guards keep the original owned capture route. A widened
                // view shape (flat join, ordering/paging, simple grouping) leases the view but only a
                // closure-free probe may serve directly; a captured one falls back to the staged route
                // below, exactly as before. When the view capture was attempted and returned null,
                // ineligibility is already proven by that walk — do not repeat it through the owned
                // capture.
                if (probeView is null && !viewAttempted)
                    recipeShape = QueryCommand.CaptureRawShapeForProbe(queryCommand);
            }

            QueryPlanStore.RawCandidate? rawCandidate = null;
            bool rawFound = false;
            if (probeView is not null)
            {
                // The whole probe decision — bucket lookup, direct eligibility (including the
                // ContainsRawSql walk) and any direct bind — runs inside the view lease; the finally
                // releases and resets the view on every path, exceptional ones included. On a miss
                // or a staged fallback the borrowed view is converted to the owned descriptor inside
                // the lease, before preparation can mutate the borrowed arrays in place.
                try
                {
                    rawFound = ProbeRaw(probeView, out rawCandidate);
                    if (rawFound && rawCandidate is not null && DirectHolder(rawCandidate) is { } direct)
                    {
                        // Direct hits need no prepared state on the caller. A type-keyed
                        // receiver is usable only through its proven, single-field binder.
                        object?[]? values = null;
                        var reuse = rawCandidate.Shape.IsDirectlyReusable && !direct.NeedsParamRefresh
                            && (!probeView.DirectClosureFreeOnly || probeView.Closures is not { Length: > 0 });
                        if (probeView.StructuralClosureMarkers && direct.NeedsParamRefresh
                            && rawCandidate.Binder is { HandleCount: 1 } binder
                            && probeView.Handles is { Length: 1 } handles)
                        {
                            values = new object?[direct.DbCommandParams.Count];
                            reuse = binder.TryBind(handles, values, queryCommand);
                        }
                        if (reuse)
                        {
                            if (createEnumerator && !direct.StreamingEnabled)
                                direct.EnableStreaming();
                            queryCommand.PendingRawSourceFilterSkips = null;
                            Interlocked.Increment(ref _recipeReuses);
                            return Complete(BoundQueryInvocation<TRow>.Create(direct, values, null), QueryPreparationOutcome.Hit);
                        }
                    }

                    // A structural candidate must never be staged onto another receiver.
                    if (probeView.StructuralClosureMarkers)
                        rawFound = false;
                    // A warm hit transfers the view itself when it borrows nothing; a cold miss
                    // keeps the cloning conversion, so publication and slot reuse stay unchanged.
                    recipeShape = rawFound
                        ? probeView.TryTakeOwnership() ?? probeView.ToOwnedProbeShape()
                        : probeView.ToOwnedProbeShape();
                }
                finally
                {
                    QueryCommand.ReleaseRawShapeView();
                    QueryCommand.RawShape.InvalidateProbeBuffer();
                }
            }
            else if (recipeShape is not null)
            {
                rawFound = ProbeRaw(recipeShape, out rawCandidate);

                // Plain set operations and a single plain CTE (proof on the fresh command, the
                // probe and the published snapshot) serve the holder directly; the matched probe
                // tree then recycles. Everything else keeps the staged route.
                var serveDirectly = rawFound && rawCandidate is not null
                    && ((NativeProjectionRoute.IsPlainSetOperation(queryCommand)
                            && rawCandidate.Shape.IsDirectlyReusableSetOperation)
                        || (NativeProjectionRoute.IsPlainSingleCteProjection(queryCommand)
                            && recipeShape.IsDirectlyReusableSingleCte
                            && rawCandidate.Shape.IsDirectlyReusableSingleCte));
                if (serveDirectly && DirectHolder(rawCandidate!) is { NeedsParamRefresh: false } direct)
                {
                    if (createEnumerator && !direct.StreamingEnabled)
                        direct.EnableStreaming();
                    queryCommand.PendingRawSourceFilterSkips = null;
                    Interlocked.Increment(ref _recipeReuses);
                    // Restore independently owned nested prepared bodies only; the outer command
                    // stays unprepared on a direct hit. Before the owned probe tree recycles.
                    queryCommand.RestoreNestedPreparedBodiesFrom(rawCandidate!.Recipe, rawCandidate.Shape);
                    QueryCommand.RawShape.RecycleOwnedProbeShape(recipeShape);
                    return Complete(BoundQueryInvocation<TRow>.Create(direct, null, null), QueryPreparationOutcome.Hit);
                }
            }

            if (probeView is null && recipeShape is null)
            {
                Interlocked.Increment(ref _recipeRejections);
            }
            else if (rawFound && rawCandidate!.Plan.RequiresWeakOwner)
            {
                // An opaque descriptor can own a previous invocation. Verify against a private
                // copy and use only the holder, as a native hit does. Any path that needs live
                // prepared state to bind parameters or mapping goes through ordinary preparation.
                if (rawCandidate.Holder is DbPreparedQueryCommand<TRow>
                    { NeedsParamRefresh: false, RequiresInvocationMapper: false } opaquePlan)
                {
                    var staged = queryCommand.Clone();
                    rawCandidate.ApplyTo(staged);
                    if (MatchesRawPlan(staged, rawCandidate.Plan)
                        && opaquePlan.UsesRawSql == staged.ContainsRawSql(includeUnmappedSqlSources: true)
                        && (!dynamicAccessEnabled || Equals(opaquePlan.AccessRequirements, EntityAccessRequirements.ForQuery(staged))))
                    {
                        if (createEnumerator)
                            opaquePlan.EnableStreaming();
                        QueryCommand.PreparedShape.ReleaseProbeHandles();
                        return Complete(opaquePlan, QueryPreparationOutcome.Hit);
                    }
                }
            }
            else if (rawFound)
            {
                // Discard the adoption if the resulting key does not describe the published owner.
                var rawGraph = queryCommand.CaptureRawGraph();
                rawCandidate!.ApplyTo(queryCommand);
                if (MatchesRawPlan(queryCommand, rawCandidate.Plan))
                    rawHit = rawCandidate;
                else
                    queryCommand.DiscardStagedPreparation(rawGraph);
            }
        }

        if (!queryCommand.IsPrepared) queryCommand.PrepareCommand(!storeInCache, cancellationToken);
        else queryCommand.RefreshInValuesShape();

        // The canonical projection/WHERE roots are captured once, before the cache lookup. The miss
        // render and the parameter pass consume this same view, so the SQL pipeline never re-reads
        // the command's clause fields for the migrated forms (issue #459, phase 4b.2).
        var ir = new QueryIrCommand(queryCommand);

        // CTE preparation establishes the declaration order that is actually rendered.
        var usesRawSql = queryCommand.ContainsRawSql(includeUnmappedSqlSources: true);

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

        List<Parameter>? renderedParameters = null;
        RenderedSqlPlanShape? renderedShape = null;
        object?[]? boundValues = null;
        // Captured before the lookup: a mismatch path may clear storeInCache after the probe ran.
        var probeMayRun = queryCommand.Cache && storeInCache;
        try
        {
            if (queryCommand.Cache && storeInCache)
            {
                // A runtime SQL argument can change the statement or require validation even when the
                // expression tree is unchanged. Render once to get the exact SQL and binding layout;
                // cache the resulting plan without putting invocation parameters into its key or factory.
                if (ext is null && queryCommand.HasUnkeyedSqlShape)
                {
                    var (sql, parameters, capture) = MakeSelectInternal(in ir);
                    renderedParameters = parameters;
                    var factory = new PreparedCommandFactory(sql!, queryCommand.ResolvedCommandTimeout,
                        parameters, requiresInvocationValues: parameters.Count > 0);
                    renderedShape = new RenderedSqlPlanShape(factory, capture!.Finalize(sql!, parameters), sequentialAccess);
                }

                var planSql = renderedShape?.Factory.CommandText ?? ext?.ManualSql;
                queryPlan = queryCommand.GetOrCreatePlanKey(planSql, renderedShape, metrics, out memoizedPlanKey);
                if (!queryPlan.HasPreparedKey)
                {
                    // An unrepresentable prepared shape (an opaque extension the renderer rejects) has no
                    // IR identity. Refuse to cache it instead of falling back to a structural comparison.
                    storeInCache = false;
                }
                else
                {
                    var probeStarted = metrics?.Start(QueryPreparationEvents.CacheProbe);
                    var cacheHit = QueryPlanStore.TryGet(_contextType, queryPlan, out planCache, out var storedPlan);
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
                else
                {
                    // A memoized key was probed by an earlier invocation and its handles were released.
                    // Re-probe the same command (its prepared roots are unchanged, or the key would not
                    // be memoized) so the slot binder can read the current closures. This replaces the
                    // former full parameter re-render on this path.
                    var probeGeneration = 0;
                    if (memoizedPlanKey)
                        _ = QueryCommand.PreparedShape.TryCaptureProbe(queryCommand, out _, out probeGeneration);

                    boundValues = ReadInvocationValues(queryCommand, queryPlan, hit, rawHit, recipeShape, probeGeneration);
                }

                if (boundValues is null)
                {
                    // The rendered parameter layout disagrees with this candidate. Build an execution-
                    // local command rather than using stale values or replacing the published recipe.
                    planCache = null;
                    storeInCache = false;
                }
            }
        }
        finally
        {
            // The probe's live receivers belong to this invocation only. Clearing them here keeps a
            // caller closure out of the thread-static buffer and invalidates every plan generation
            // that still references it. A call that could not probe pays nothing.
            if (probeMayRun)
                QueryCommand.PreparedShape.ReleaseProbeHandles();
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
            Func<IDataRecord, TRow>? map = streamingRows
                ? BuildMap<TRow>(queryCommand, sql, true, boxed, boxedResultType)
                : queryCommand.DocumentMode || sequentialAccess || (queryCommand.SingleRow && queryCommand.OneColumn)
                    ? null
                    : BuildMap<TRow>(queryCommand, sql, false, boxed, boxedResultType);

            var publish = storeInCache && queryCommand.Cache;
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
                var cacheVersion = queryPlan!.GetSqlCacheVersion(out var preparedCaptures);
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
                    compiledQuery.SetPreparedCaptures(preparedCaptures ?? [], @params);

                var (storedKey, holder) = QueryPlanStore.Set(_contextType, cacheVersion, compiledQuery, out var published);
                if (published)
                    metrics?.Record(QueryPreparationEvents.Publication, null, publishStarted);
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

                // Publication happens ONLY after ordinary preparation succeeded, the normalized key
                // was constructed and the cacheable holder was stored through Set. Staging must not
                // supply the first projection's converter; prepare those projections on the live command.
                // A plan with refreshed parameters needs the captured closure identities for a raw hit
                // to read the current values. Captured-collection shapes cannot use that shortcut.
                if (recipeShape is not null
                    && !convertedProjection
                    && (!needsParamRefresh || CanPublishCapturedRecipe(recipeShape, @params))
                    && queryCommand.InValuesShapeHash == 0
                    && queryCommand.PreWhereShapeHash == 0
                    && !queryCommand.HasTopLevelInValues
                    && !queryCommand.HasPreWhereInValues
                    && !queryCommand.HasUnkeyedTupleInValues
                    && !queryCommand.HasUnkeyedSqlShape)
                {
                    publishStarted = metrics?.Start(QueryPreparationEvents.Publication);
                    if (QueryPlanStore.SetRaw(
                            _contextType, storedKey, compiledQuery, recipeShape, queryCommand,
                            @params, compiledQuery.DbCommandParams))
                    {
                        Interlocked.Increment(ref _recipePublishes);
                        metrics?.Record(QueryPreparationEvents.Publication, null, publishStarted);
                    }
                }
            }

            return Complete(BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper),
                queryPlan is null && recipeShape is null ? QueryPreparationOutcome.Bypass : QueryPreparationOutcome.Miss);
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

            // Past binding and on this normalized hit only, no publication is possible on this
            // branch (the miss branch above is the sole SetRaw caller), so the fresh owned probe
            // tree can return to the bounded thread-local pool — nested union/CTE bodies included.
            // A published shape and the leased probe view are never recycled: the view already
            // returned through its lease release, and a published snapshot is a distinct object
            // this probe only matched against.
            if (recipeShape is not null)
                QueryCommand.RawShape.RecycleOwnedProbeShape(recipeShape);
            return Complete(BoundQueryInvocation<TRow>.Create(compiledQuery, boundValues, invocationMapper), QueryPreparationOutcome.Hit);
        }

        IPreparedQueryCommand<TRow> Complete(IPreparedQueryCommand<TRow> result, QueryPreparationOutcome outcome)
            => metrics is null ? result : metrics.Complete(result, outcome);

        DbPreparedQueryCommand<TRow>? DirectHolder(QueryPlanStore.RawCandidate candidate)
            => candidate.Holder is DbPreparedQueryCommand<TRow> holder
                && !cancellationToken.IsCancellationRequested
                && !entityAccessEnabled && !candidate.Plan.RequiresWeakOwner
                && !holder.RequiresInvocationMapper && holder.PendingBatch is null
                && !sequentialAccess && !suppressLobLocator && !queryCommand.HasDeferredBulkCte
                && _context is not DataContext { UsesContextBoundColumnMapping: true }
                && holder.UsesRawSql == queryCommand.ContainsRawSql(includeUnmappedSqlSources: true)
                ? holder : null;

        bool ProbeRaw(QueryCommand.RawShape shape, out QueryPlanStore.RawCandidate? candidate)
        {
            var started = metrics?.Start(QueryPreparationEvents.CacheProbe);
            var found = QueryPlanStore.TryGetRaw(_contextType, shape, queryCommand, out candidate);
            metrics?.Record(QueryPreparationEvents.CacheProbe, found ? QueryPreparationOutcome.Hit : QueryPreparationOutcome.Miss, started);
            return found;
        }
        (string?, List<Parameter>, SqlParameterTemplateCapture?) MakeSelectInternal(in QueryIrCommand ir)
        {
            var @params = new List<Parameter>();
            var aliasProvider = new DefaultAliasProvider();
            var capture = new SqlParameterTemplateCapture();
            // One cache per render, shared by every clause and nested statement of this render. Only
            // the cacheable normal route opts in: parameter extraction, a raw override and a no-cache
            // render keep their existing per-occurrence evaluation.
            var renderCapturedValues = ext is null && storeInCache && queryCommand.Cache
                ? new CapturedValueCache()
                : null;
            var sql = MakeSelect(queryCommand, false, @params, queryCommand, aliasProvider, sequentialAccess, suppressLobLocator, capture, metrics, deferBulkBodyMaterialization, bulkCteSnapshots, renderCapturedValues, in ir);
            return (sql, @params, capture);
        }
    }

    private static bool MatchesRawPlan(QueryCommand command, QueryPlan recipePlan)
    {
        if (recipePlan.MatchesStagedCommand(command))
        {
            command.CacheStoredPlanKey(recipePlan, null);
            Interlocked.Increment(ref _recipeReuses);
            return true;
        }

        var stagedKey = command.GetOrCreatePlanKey(null);
        var matchesStored = recipePlan.Equals(stagedKey);
        if (matchesStored || stagedKey.Equals(recipePlan))
        {
            // The store uses this same direction of comparison. Remember the verified key so
            // the normalized lookup does not compare the staged expression graph a second time.
            if (matchesStored && !recipePlan.RequiresWeakOwner && recipePlan.GetHashCode() == stagedKey.GetHashCode())
                command.CacheStoredPlanKey(recipePlan, null);
            Interlocked.Increment(ref _recipeReuses);
            return true;
        }

        Interlocked.Increment(ref _recipeRejections);
        Interlocked.Increment(ref _recipeApplyMismatches);
        return false;
    }

    // The statement's placeholder order is authoritative. A count or binding mismatch rejects this
    // candidate for the current invocation without changing the plan.
    private object?[]? ReadInvocationValues<TResult>(
        QueryCommand queryCommand,
        QueryPlan? queryPlan,
        DbPreparedQueryCommand<TResult> compiledQuery,
        QueryPlanStore.RawCandidate? rawHit,
        QueryCommand.RawShape? probeShape,
        int probeGeneration)
    {
        var dbCommandParams = compiledQuery.DbCommandParams;
        var values = new object?[dbCommandParams.Count];

        // A verified raw hit binds from the analysis handles directly: the probe carries the live
        // closures in capture-slot order, so the values are read exactly once without walking the
        // staged prepared expressions. Any mismatch falls through to the prepared binder.
        if (rawHit is { Binder: { } binder }
            && ReferenceEquals(rawHit.Holder, compiledQuery)
            && probeShape?.Handles is { } handles
            && binder.TryBind(handles, values, queryCommand))
        {
            return values;
        }

        // The normal route's prepared IR key publishes the same capture slots. A hit reads the current
        // closures from the probe that proved the key: the fresh probe of a newly constructed key, or
        // the re-probe of a memoized key (which no longer carries live handles). A superseded probe
        // (another query on this thread, another thread) rejects here and the invocation runs an
        // execution-local command instead of reusing the plan.
        if (compiledQuery.TryGetParamBinder(out var preparedBinder))
        {
            if (preparedBinder!.HandleCount == 0)
            {
                // No capture slots: fixed values and shape-stable value lists need no probe.
                if (preparedBinder.TryBind([], values, queryCommand))
                {
                    Interlocked.Increment(ref _preparedSlotBinds);
                    return values;
                }
            }
            else if (probeGeneration != 0)
            {
                if (QueryCommand.PreparedShape.TryReadProbeHandles(probeGeneration, preparedBinder.HandleCount, out var freshHandles)
                    && preparedBinder.TryBind(freshHandles, values, queryCommand))
                {
                    Interlocked.Increment(ref _preparedSlotBinds);
                    return values;
                }
            }
            else if (queryPlan is not null
                && queryPlan.TryGetProbeHandles(preparedBinder.HandleCount, out var preparedHandles)
                && preparedBinder.TryBind(preparedHandles, values, queryCommand))
            {
                Interlocked.Increment(ref _preparedSlotBinds);
                return values;
            }

            Interlocked.Increment(ref _preparedSlotRejects);
        }

        // No binder, or the live probe could not satisfy it: this invocation must not reuse the plan
        // with values it cannot prove. The caller builds an execution-local command instead.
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

    // The shared terminal route (Any/AnyAsync/Count/...) reuses ONE command instance per DataContext
    // (QueryCache.AnyCommand) and mutates it in place via ReplaceCommand between executions. The
    // recipe must exclude that ACTUAL instance by identity, never by IsPrepared, TResult, command
    // shape or a guessed ownership flag. The Lazy value is not forced: if the shared command was
    // never created it cannot be this command.
    private bool IsSharedAnyCommand(QueryCommand command)
    {
        var anyCommand = _context.AnyCommand;
        if (anyCommand is null || !anyCommand.IsValueCreated)
            return false;

        return ReferenceEquals(anyCommand.Value, command);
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
            var from = new FromExpression(entity.TableName, entity.Schema, entity.IsTableNameAuto, t.IsInterface);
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

    private Func<IDataRecord, TResult> GetMapCached<TResult>(QueryCommand queryCommand, string? sql, bool streaming)
    {
        return RowMapperFactory.GetOrBuild<TResult>(queryCommand, sql, _contextType, _logger, _mapColumn, streaming);
    }
}
