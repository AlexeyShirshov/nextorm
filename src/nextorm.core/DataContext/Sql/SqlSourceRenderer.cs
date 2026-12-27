using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

/// <summary>
/// Renders the source/condition parts of a statement — CTEs, FROM (tables, derived tables and
/// table-valued functions), JOIN/APPLY, WHERE/HAVING, ORDER BY and columns. Split out of
/// <c>SqlBuilder</c> (which keeps the statement assembly) so both stay cohesive and under the
/// god-class threshold; the emitted SQL and the walk order are unchanged.
/// </summary>
internal static class SqlSourceRenderer
{
    /// <summary>
    /// Renders the <c>with [recursive] name as (&lt;select&gt;), ...</c> prefix for <paramref name="ctes"/>.
    /// In parameter mode nothing is rendered but every CTE query is still walked so its parameters are
    /// collected in the same order as the SQL pass. <paramref name="maxRecursionStmt"/> receives the
    /// dialect's recursion option (if any), which the caller appends after the statement.
    /// </summary>
    internal static string? MakeWithClause(in SqlBuildContext ctx, IReadOnlyList<CteDefinition> ctes, out string? maxRecursionStmt)
    {
        maxRecursionStmt = null;

        var anyRecursive = false;
        int? maxRecursion = null;

        for (var (i, cnt) = (0, ctes.Count); i < cnt; i++)
        {
            var cte = ctes[i];

            // Only the new typed recursive API is gated by the dialect capability; a legacy
            // WithRecursive declaration keeps its existing (ungated) rendering.
            if (cte.RecursiveReference is not null && !ctx.Dialect.SupportsRecursiveCte)
                throw new NotSupportedException(
                    $"Recursive common table expressions are not supported by this SQL dialect (common table expression '{cte.Name}').");

            if (cte.Recursive) anyRecursive = true;
            if (maxRecursion is null && cte.MaxRecursion is int value) maxRecursion = value;
        }

        if (maxRecursion is int depth)
            maxRecursionStmt = ctx.Dialect.MakeMaxRecursion(depth, ctx.KeywordCase);

        if (ctx.ParamMode)
        {
            for (var (i, cnt) = (0, ctes.Count); i < cnt; i++)
            {
                var cte = ctes[i];

                // A command whose WITH carries a data-modifying CTE is side-effecting and never shares a
                // plan: QueryPlanner.GetPreparedQueryCommand detects QueryCommand.HasDataModifyingCte and
                // clears the call-local storeInCache (not the sticky command.Cache), so this parameter
                // pass never runs for one; only read CTEs are walked here.
                if (cte.Mutation is not null)
                    continue;

                var walker = new SqlBuilder(ctx with { ParamMode = true, ColumnsProvider = new DefaultColumnsProvider(), QueryProvider = cte.Query, AliasProvider = null, SuppressCtes = true });
                walker.MakeSelect(cte.Query);
            }

            return null;
        }

        var withBuilder = StringBuilderPool.Shared.Get();
        try
        {
            withBuilder.Append(ctx.Dialect.MakeWith(anyRecursive, ctx.KeywordCase));

            for (var (i, cnt) = (0, ctes.Count); i < cnt; i++)
            {
                var cte = ctes[i];

                if (i > 0)
                    withBuilder.Append(", ");

                withBuilder.Append(ctx.QuoteIdentifiers ? QuoteQualifiedIdentifier(ctx.Dialect, cte.Name) : cte.Name).Append(SqlKeywords.Of(ctx.KeywordCase, " as ("));

                if (cte.Mutation is not null)
                {
                    // A data-modifying CTE body is the mutation itself; its parameters share the enclosing
                    // command's provider so the SQL pass and the (rarer) parameter pass number them alike.
                    withBuilder.Append(RenderMutation(in ctx, cte));
                }
                else
                {
                    // Each CTE is rendered in isolation: a fresh columns provider keeps the outer source
                    // list untouched, and a fresh alias provider makes alias numbering self-contained
                    // (mirroring how UNION branches are rendered). Any declarations the body itself
                    // carries have already been hoisted into this top-level WITH, so the body must not
                    // emit a nested WITH of its own (invalid on SQL Server).
                    var builder = new SqlBuilder(ctx with
                    {
                        ParamMode = false,
                        ColumnsProvider = new DefaultColumnsProvider(),
                        QueryProvider = cte.Query,
                        AliasProvider = new DefaultAliasProvider(),
                        SuppressCtes = true,
                        ExactProjectionAliases = cte.TypedProjection,
                        MappingVariant = cte.Query.MappingVariant,
                    });
                    withBuilder.Append(builder.MakeSelect(cte.Query));
                }

                withBuilder.Append(')');
            }

            withBuilder.Append(' ');
            return withBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(withBuilder);
        }
    }

    /// <summary>
    /// Renders a data-modifying CTE body as the SQL fragment placed inside its declaration, appending
    /// its parameters to the shared accumulator. Only PostgreSQL accepts a data-modifying CTE body. An
    /// INSERT body (VALUES or INSERT ... SELECT) is rendered here; a single-table UPDATE/DELETE body is
    /// delegated to the planner-supplied mutation-body hook so the body reuses the statement's
    /// assignment/predicate pipeline. A body that is neither is rejected before any SQL is emitted.
    /// </summary>
    private static string RenderMutation(in SqlBuildContext ctx, CteDefinition cte)
    {
        if (!ctx.Dialect.SupportsDataModifyingCtes)
            throw new NotSupportedException("Data-modifying common table expressions are only supported by PostgreSQL.");

        var mutation = cte.Mutation!;

        // A lazy temporary-source batch prepares a throwaway standalone read plan only for its result
        // mapper; the batch render materializes the real body. Render the value-free shape here so the
        // application's source is enumerated (and authorized) exactly once, by the batch render.
        if (ctx.DeferBulkBodyMaterialization)
            return RenderMutationCommand(mutation.RequirementsCommand, mutation, ctx);

        // An INSERT body is rendered here. The UPDATE/DELETE bodies are rendered by the planner hook,
        // which owns the assignment/predicate helpers; a provider that wires none rejects the body (for
        // example an UPDATE/DELETE body that carries no RETURNING projection, or a multi-table mutation).
        object? snapshot = null;
        ctx.BulkCteSnapshots?.TryGetValue(mutation, out snapshot);
        return RenderMutationCommand(mutation.Materialize(ctx.ExecutionContext, snapshot), mutation, ctx);
    }

    private static string RenderMutationCommand(MutationCommand command, CteMutation mutation, in SqlBuildContext ctx)
    {
        if (command is not InsertCommand insert)
        {
            if (ctx.RenderMutationBody is not { } renderMutationBody)
                throw new NotSupportedException("Only an INSERT data-modifying common table expression can be rendered; UPDATE/DELETE CTE bodies are not supported by this provider.");

            return renderMutationBody(mutation, ctx);
        }

        string? sourceSql = null;

        if (insert.Source is not null)
        {
            var source = insert.Source;
            if (source.Ctes is { Count: > 0 })
            {
                // The outer WITH already declares these CTEs; re-declaring them inside the body would
                // nest a data-modifying statement and be rejected by PostgreSQL.
                var stripped = source.CloneForCache();
                stripped.Ctes = null;
                source = stripped;
            }

            var start = ctx.Params.Count;
            var sourceCtx = ctx with
            {
                ColumnsProvider = new DefaultColumnsProvider(),
                QueryProvider = source,
                AliasProvider = ctx.ParamMode ? null : new DefaultAliasProvider(),
            };
            sourceSql = new SqlBuilder(in sourceCtx).MakeSelect(source);

            for (var i = start; i < ctx.Params.Count; i++)
            {
                if (NormParam.IsName(ctx.Params[i].Name))
                    throw new NotSupportedException("An INSERT ... SELECT source cannot use SqlFunctions.Parameter runtime placeholders; capture the value in a local variable instead.");
            }
        }

        // Server-expression values (#653) of a VALUES insert body are preflighted and rendered here,
        // through a context scoped to the insert entity, before the mutation builder runs.
        IReadOnlyDictionary<(int Column, int Row), string>? expressionSql = null;
        List<Parameter>? expressionParameters = null;
        if (insert.Source is null && insert.HasExpressionValues)
        {
            foreach (var column in insert.Columns)
                foreach (var value in column.Values)
                    if (value.Expression is { } refused)
                        SqlServerFunctionRefusals.ValidateExpression(refused);

            expressionParameters = [];
            var columnsProvider = new DefaultColumnsProvider();
            columnsProvider.Add(insert.EntityType!, false);
            var expressionCtx = ctx with
            {
                ColumnsProvider = columnsProvider,
                Params = expressionParameters,
                QueryProvider = PreparedInsertSource(ctx, insert),
                MappingVariant = insert.MappingVariant,
            };
            var fragments = new Dictionary<(int, int), string>();
            for (var c = 0; c < insert.Columns.Count; c++)
            {
                var values = insert.Columns[c].Values;
                for (var r = 0; r < values.Count; r++)
                {
                    if (values[r].Expression is { } expression)
                        fragments[(c, r)] = QueryPlanner.RenderScalarFragment(in expressionCtx, insert.EntityType!, expression);
                }
            }

            expressionSql = fragments;
        }

        var (sql, parameters) = SqlMutationBuilder.MakeInsert(
            ctx.Dialect,
            ctx.QuoteIdentifiers,
            ctx.NamingConvention,
            insert,
            ctx.KeywordCase,
            sourceSql,
            sourceSql is null ? null : [],
            parameterProvider: ctx.ParameterProvider,
            metadataProvider: ctx.MetadataProvider,
            returningAliases: mutation.InsertReturningAliases,
            expressionSql: expressionSql,
            expressionParameters: expressionParameters);

        ctx.Params.AddRange(parameters);
        return sql;
    }

    // The prepared entity command that drives server-expression rendering inside a data-modifying
    // CTE insert body, mirroring the standalone insert path; without an execution context the
    // enclosing statement's registry is the fallback.
    private static IQueryRegistry PreparedInsertSource(in SqlBuildContext ctx, InsertCommand insert)
    {
        if (ctx.ExecutionContext is not { } context)
            return ctx.QueryProvider;

        var source = context.CreateCommand(insert.EntityType, new QueryDefinition { SrcType = insert.EntityType });
        source.MappingVariant = insert.MappingVariant;
        if (!source.IsPrepared)
            source.PrepareCommand(false, CancellationToken.None);
        return source;
    }

    /// <summary>
    /// Renders a single <c>JOIN</c> clause. When <paramref name="tablesInScopeHints"/> is non-null and
    /// non-empty it is forwarded to the joined source, so a structural dialect (SQL Server) emits the
    /// tables-in-scope <c>WITH (...)</c> clause on the joined physical table; the per-join
    /// <see cref="JoinExpression.TableHints"/> are preserved alongside it. Inline-comment dialects
    /// (PostgreSQL/MySQL) collect the scope hint at the statement level instead, so they pass
    /// <c>null</c> here.
    /// </summary>
    internal static string? MakeJoin(in SqlBuildContext ctx, JoinExpression join, Type entityType, IReadOnlyList<string>? tablesInScopeHints = null, LockClause? globalLock = null)
    {
        if (join.JoinType is JoinType.Right && !ctx.Dialect.SupportsRightFullJoin
            || join.JoinType is JoinType.Full && (!ctx.Dialect.SupportsRightFullJoin || !ctx.Dialect.SupportsFullJoin))
            throw new NotSupportedException($"The {join.JoinType} join is not supported by this SQL dialect");

        // A join hint on an inline-comment dialect is folded into the statement-level /*+ ... */ by the
        // builder, so it is not rendered here. On SQL Server it goes inside the join clause; anywhere
        // else it is rejected.
        if (join.JoinHint is not null && !ctx.Dialect.SupportsInlineHints)
        {
            if (!ctx.Dialect.SupportsJoinHints)
                throw new NotSupportedException("Join hints are not supported by this SQL dialect");

            if (join.JoinType is not (JoinType.Inner or JoinType.Left or JoinType.Right or JoinType.Full))
                throw new NotSupportedException($"A join hint cannot be applied to a {join.JoinType} join");
        }

        if (join.JoinType is JoinType.Semi or JoinType.Anti or JoinType.Paste)
        {
            if (join.Strictness is not JoinStrictness.Default || join.IsGlobal)
                throw new NotSupportedException($"The join modifier cannot be applied to a {join.JoinType} join");

            if (join.JoinType is JoinType.Semi or JoinType.Anti)
            {
                if (!ctx.Dialect.SupportsSemiAntiJoin)
                    throw new NotSupportedException($"The {join.JoinType} join is not supported by this SQL dialect");
            }
            else if (!ctx.Dialect.SupportsPasteJoin)
            {
                throw new NotSupportedException("The PASTE join is not supported by this SQL dialect");
            }
        }

        ValidateJoinModifiers(in ctx, join);
        ValidateJoinTableHintSource(join);

        if (join.JoinType is JoinType.CrossApply or JoinType.OuterApply)
            return MakeApplyJoin(in ctx, join, globalLock);

        if (join.JoinType == JoinType.Cross && join.ApplySource is not null)
        {
            if (ctx.Dialect.SqliteFunctions is null)
                throw new NotSupportedException("A correlated CROSS JOIN over a table-valued function is supported only by SQLite.");

            RegisterApplyLeftSlots(in ctx, join);
        }

        var sqlBuilder = ctx.ParamMode ? null : StringBuilderPool.Shared.Get();

        try
        {
            if (!ctx.ParamMode)
            {
                var joinHint = ctx.Dialect.SupportsInlineHints ? null : join.JoinHint;
                sqlBuilder!.Append(ctx.Dialect.MakeJoinKeyword(join.JoinType, join.Strictness, join.IsGlobal, joinHint, ctx.KeywordCase));
            }

            var joinCondition = join.JoinCondition;

            if (joinCondition is null)
            {
                var fromSql = MakeFrom(in ctx, join.From, new FromRenderOptions(true, join.EntityType ?? join.From.SourceType, false, TableHints: join.TableHints, TablesInScopeHints: tablesInScopeHints, SourceParameter: join.SourceParameter, GlobalLock: globalLock));
                if (!ctx.ParamMode)
                {
                    sqlBuilder!.Append(fromSql);
                }

                return ctx.ParamMode ? null : sqlBuilder!.ToString();
            }

            // A scope is pushed when the condition's parameters contain a repeated type (a double loop
            // avoids the Select/Distinct LINQ allocations on every build), or when the joined type
            // already has a sibling source in the current scope. Without the latter, an empty scope makes
            // FindAlias resolve the condition's right-hand parameter to the first same-typed source (the
            // earlier sibling) instead of the just-added join source, binding the ON to the wrong alias.
            var scopedAdded = JoinNeedsScope(joinCondition.Parameters)
                || ctx.ColumnsProvider.FindAlias(joinCondition.Parameters[1].Type, null, fromProjection: false) is not null;
            if (scopedAdded)
                ctx.ColumnsProvider.PushScope(joinCondition.Parameters);

            try
            {
                var dim = JoinDimension(joinCondition);

                var fromSql = MakeFrom(in ctx, join.From, new FromRenderOptions(true, joinCondition.Parameters[1].Type, false, TableHints: join.TableHints, TablesInScopeHints: tablesInScopeHints, SourceParameter: join.SourceParameter, GlobalLock: globalLock));
                if (!ctx.ParamMode)
                {
                    sqlBuilder!.Append(fromSql);
                }

                if (!ctx.ParamMode) sqlBuilder!.Append(SqlKeywords.Of(ctx.KeywordCase, " on "));
                MakeWhere(in ctx, sqlBuilder, entityType, joinCondition.Body, dim, dontNeedAlias: false,
                    primaryJoinParameter: dim == 1 ? joinCondition.Parameters[0] : null);
            }
            finally
            {
                if (scopedAdded)
                    ctx.ColumnsProvider.PopScope();
            }

            return ctx.ParamMode ? null : sqlBuilder!.ToString();
        }
        finally
        {
            if (sqlBuilder is not null)
                StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>
    /// Renders the aliased <c>FROM</c> source and the <c>ON</c> condition of a join separately, under the
    /// same column scope a repeated parameter type requires. Used by the multi-table <c>DELETE</c>
    /// renderer: PostgreSQL needs the source in <c>USING</c> and the condition in <c>WHERE</c>, while the
    /// alias-style dialects use <see cref="MakeJoin"/> instead. The condition is empty in parameter mode.
    /// </summary>
    internal static (string From, string Condition) MakeJoinParts(in SqlBuildContext ctx, JoinExpression join, Type entityType, IReadOnlyList<string>? tablesInScopeHints = null)
    {
        ValidateJoinModifiers(in ctx, join);
        ValidateJoinTableHintSource(join);

        var condition = join.JoinCondition
            ?? throw new BuildSqlCommandException("A multi-table DELETE only supports INNER joins, which carry a condition.");

        var scopedAdded = JoinNeedsScope(condition.Parameters);
        if (scopedAdded)
            ctx.ColumnsProvider.PushScope(condition.Parameters);

        try
        {
            var fromSql = MakeFrom(in ctx, join.From, new FromRenderOptions(true, condition.Parameters[1].Type, false, TableHints: join.TableHints, TablesInScopeHints: tablesInScopeHints));

            var conditionBuilder = StringBuilderPool.Shared.Get();
            try
            {
                if (!ctx.ParamMode)
                {
                    var dim = JoinDimension(condition);
                    MakeWhere(in ctx, conditionBuilder, entityType, condition.Body, dim, dontNeedAlias: false,
                        primaryJoinParameter: dim == 1 ? condition.Parameters[0] : null);
                }

                return (fromSql, conditionBuilder.ToString());
            }
            finally
            {
                StringBuilderPool.Shared.Return(conditionBuilder);
            }
        }
        finally
        {
            if (scopedAdded)
                ctx.ColumnsProvider.PopScope();
        }
    }

    // The exact refusal a ClickHouse command carrying an affected JOIN ON predicate raises. It states
    // no version claim beyond the verified one: the behaviour was observed on ClickHouse 25.8.33.6 (the
    // test fixture's pinned `25.8-alpine` image), and no later server is claimed to be affected, fixed
    // or supported. The supported alternative is named and the WHERE rewrite is refused because it is
    // not equivalent for a LEFT JOIN (the predicate would filter the padded rows instead of matching).
    private const string ClickHouseJoinOnNullPredicateMessage =
        "ClickHouse JOIN ON bare-IS-NULL predicates are not supported: ClickHouse 25.8 (verified on 25.8.33.6) can push an IS NULL residual to the left join input instead of preserving ON semantics. Affected forms include column == null and !nullable.HasValue in INNER/LEFT JOIN ON predicates. Use a captured-value equality comparison that preserves ON semantics. Do not move a LEFT JOIN predicate to WHERE as an equivalent workaround.";

    /// <summary>
    /// Rejects a ClickHouse join whose <c>ON</c> predicate carries an atom that renders as a bare
    /// <c>IS NULL</c>, before any SQL for the statement is written. ClickHouse 25.8 can push such a
    /// residual to the left join input instead of preserving the <c>ON</c> semantics, so executing the
    /// statement would silently return rows that differ from the other providers; preparation fails
    /// instead. The check is a read-only walk of the prepared condition tree (no dialect hook, no
    /// render, no parameter work), so it runs before the first SQL write, before the command is
    /// published to the plan cache and before any connection is acquired.
    /// <para>
    /// The affected atoms are exactly the shapes the translator folds into <c>is null</c> in an
    /// <c>ON</c> position (<see cref="WhereExpressionVisitor"/> is the condition visitor there):
    /// a null-literal equality in either operand order and a negated mapped
    /// <c>Nullable&lt;T&gt;.HasValue</c>. Positive <c>HasValue</c>, captured-value comparisons, the
    /// inequality forms (<c>!= null</c> renders <c>is not null</c>) and column-to-column comparisons
    /// keep their existing rendering.
    /// </para>
    /// </summary>
    internal static void ValidateClickHouseJoinOnPredicates(in SqlBuildContext ctx, JoinExpression[]? joins)
    {
        if (!IsClickHouseDialect(ctx.Dialect))
            return;

        if (joins is not { Length: > 0 })
            return;

        for (var i = 0; i < joins.Length; i++)
        {
            var join = joins[i];

            // Only the join kinds the residual was observed on. RIGHT/FULL are not supported by the
            // ClickHouse dialect and the remaining kinds carry no rendered ON condition.
            if (join.JoinType is not (JoinType.Inner or JoinType.Left))
                continue;

            if (join.JoinCondition is { } condition
                && ClickHouseJoinOnNullResidualDetector.ContainsAffectedAtom(condition.Body))
                throw new NotSupportedException(ClickHouseJoinOnNullPredicateMessage);
        }
    }

    // Core cannot reference the provider assembly (that reference would be circular), so a shipped
    // provider dialect is identified by its runtime type name — the existing core convention (see
    // AdvancedAggregateTranslator.ProviderLabel's dialect-name switch and SqlStringLiteralPolicies'
    // exact-type map). A user dialect is never mistaken for the built-in one unless it carries the
    // same type name. The base-type walk also covers custom dialects derived from the shipped ClickHouse dialect.
    internal static bool IsClickHouseDialect(ISqlDialect dialect)
    {
        for (var type = dialect.GetType(); type is not null; type = type.BaseType)
        {
            if (type.Name == "ClickHouseDialect")
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="dialect"/> is the shipped MariaDB dialect (or a custom dialect
    /// derived from it), identified by runtime type name for the same reason as
    /// <see cref="IsClickHouseDialect"/>: core cannot reference the provider assembly.
    /// </summary>
    internal static bool IsMariaDbDialect(ISqlDialect dialect)
    {
        for (var type = dialect.GetType(); type is not null; type = type.BaseType)
        {
            if (type.Name == "MariaDbDialect")
                return true;
        }

        return false;
    }

    /// <summary>
    /// Depth-first scan of a join <c>ON</c> body for the atoms that would render as a bare
    /// <c>IS NULL</c> on ClickHouse. It mirrors the translator's own classification
    /// (<see cref="TypeFacts.IsNullLiteral"/> for the literal side and
    /// <see cref="TypeFacts.IsPresenceMember"/> for a mapped presence access) instead of inspecting
    /// rendered text, so the decision never depends on operand order, on how the condition is
    /// combined with <c>&amp;&amp;</c>/<c>||</c>, or on the parameter mode of the pass.
    /// </summary>
    private sealed class ClickHouseJoinOnNullResidualDetector : ExpressionVisitor
    {
        private bool _found;

        /// <summary>Whether the condition contains at least one affected atom.</summary>
        internal static bool ContainsAffectedAtom(Expression onBody)
        {
            var detector = new ClickHouseJoinOnNullResidualDetector();
            detector.Visit(onBody);
            return detector._found;
        }

        public override Expression? Visit(Expression? node)
        {
            if (_found || node is null)
                return node;

            // `!column.HasValue`: the negated mapped presence access renders the direct `is null`
            // form (never `not (... is not null)`). A captured value's own HasValue is not a presence
            // member, so it keeps its ordinary evaluation and is not rejected.
            if (node is UnaryExpression { NodeType: ExpressionType.Not } negated
                && TypeFacts.UnwrapConvert(negated.Operand) is MemberExpression presence
                && TypeFacts.IsPresenceMember(presence))
            {
                _found = true;
                return node;
            }

            // `column == null` / `null == column`: the null-aware comparison path renders `is null` in
            // either operand order. `!= null` is deliberately not affected (it renders `is not null`).
            if (node is BinaryExpression { NodeType: ExpressionType.Equal, Type: var type } comparison
                && type == typeof(bool)
                && (TypeFacts.IsNullLiteral(comparison.Left) || TypeFacts.IsNullLiteral(comparison.Right)))
            {
                _found = true;
                return node;
            }

            // A nested lambda is an independent statement body (a subquery or a projection argument):
            // its predicates are that statement's WHERE/EXISTS predicates, not atoms of this join, so
            // the ON residual never reaches them and they keep their existing rendering.
            if (node is LambdaExpression)
                return node;

            return base.Visit(node);
        }
    }

    // The strictness/GLOBAL modifiers are ClickHouse-only and their applicability depends on the join
    // type; shared so the multi-table DELETE USING path rejects them exactly like the SELECT path.
    private static void ValidateJoinModifiers(in SqlBuildContext ctx, JoinExpression join)
    {
        if (join.Strictness is JoinStrictness.Default && !join.IsGlobal)
            return;

        if (join.Strictness is not JoinStrictness.Default && !ctx.Dialect.SupportsJoinStrictness)
            throw new NotSupportedException($"The {join.Strictness} join modifier is not supported by this SQL dialect");
        if (join.IsGlobal && !ctx.Dialect.SupportsGlobalJoin)
            throw new NotSupportedException("The GLOBAL join modifier is not supported by this SQL dialect");
        if (join.JoinType is not (JoinType.Inner or JoinType.Left or JoinType.Right or JoinType.Full))
            throw new NotSupportedException($"The join modifier cannot be applied to a {join.JoinType} join");
    }

    // A per-join table hint renders as a WITH (...) clause after the joined table name, so it requires a
    // plain physical-table source. An APPLY join, a derived subquery, a table-valued function, an
    // XML/pivot, raw-SQL or table-expression join source cannot carry it; reject deterministically rather
    // than silently dropping the hint. Dialect support for a physical-table join is checked by MakeFrom
    // (see the SupportsTableHints guard), which lets SQLite/ClickHouse reject with NotSupportedException.
    private static void ValidateJoinTableHintSource(JoinExpression join)
    {
        if (join.TableHints is not { Count: > 0 })
            return;

        if (join.JoinType is JoinType.CrossApply or JoinType.OuterApply || !IsPhysicalTableSource(join.From))
            throw new InvalidOperationException("Join table hints are only supported on a physical table source.");
    }

    // Mirrors the physical-table branch of MakeFrom: the only source shape that can render a table hint
    // is a named table that is not one of the special source kinds dispatched before it.
    private static bool IsPhysicalTableSource(FromExpression from)
        => !string.IsNullOrEmpty(from.Table)
            && from.SubQuery is null
            && from.TableFunction is null
            && from.Pivot is null
            && from.XmlNodes is null
            && from.RawSqlSource is null
            && from.TableExpressionOverride is null;

    // A join condition needs a pushed column scope when two of its parameter types are the same (for
    // example a self-join), so each alias resolves within its own scope.
    private static bool JoinNeedsScope(IReadOnlyList<ParameterExpression> parameters)
    {
        for (var i = 1; i < parameters.Count; i++)
        {
            var type = parameters[i].Type;
            for (var j = 0; j < i; j++)
            {
                if (parameters[j].Type == type)
                    return true;
            }
        }

        return false;
    }

    // The join condition's dimension is the projection dimension of its left-hand parameter (1 for a
    // plain entity, N for a projection of N joined tables).
    private static int JoinDimension(LambdaExpression condition)
        => condition.Parameters[0].Type.TryGetProjectionDimension(out var dim) ? dim : 1;

    /// <summary>
    /// Renders a <c>CROSS APPLY</c>/<c>OUTER APPLY</c> (or lateral) source. Unlike a regular join
    /// there is no <c>ON</c> condition: the clause is produced entirely by the dialect. The source is
    /// still rendered through <see cref="MakeFrom(in SqlBuildContext, FromExpression, FromRenderOptions)"/> so a derived table/table-valued function is
    /// parenthesised and aliased, and in parameter mode it is walked for captured parameters.
    /// </summary>
    private static string? MakeApplyJoin(in SqlBuildContext ctx, JoinExpression join, LockClause? globalLock)
    {
        // A dialect with no lateral/APPLY source can still express one shape: the function-in-FROM
        // rendering of an eligible correlated table function, which the dialect correlates implicitly.
        // The capability is therefore consulted per source: MariaDB, which has no LATERAL keyword at
        // all, admits the direct function form below and keeps refusing every lateral spelling.
        var isDirectApplyFunction = false;
        FromExpression? directFunction = null;
        if (ctx.Dialect.SupportsDirectApplyTableFunction && TryGetDirectApplyTableFunction(join, out var directCandidate))
        {
            directFunction = directCandidate;
            isDirectApplyFunction = true;
        }

        if (!ctx.Dialect.SupportsApply && !isDirectApplyFunction)
            throw new NotSupportedException($"The {join.JoinType} join is not supported by this SQL dialect");

        // Slot registration is a side effect on the active render frame, and it must precede every
        // render path below: the derived source resolves its outer references through the slot map,
        // and the direct-apply path renders the function inline in this very frame, where the same
        // map is the only exact occurrence binding it has. Registering before the early return also
        // makes it impossible to render an APPLY source with unregistered left-row slots.
        RegisterApplyLeftSlots(in ctx, join);

        // On a dialect whose function-in-FROM form correlates implicitly (MySQL/MariaDB) an eligible
        // JSON_TABLE source is rendered as the join's own FROM source: the derived wrapper and its
        // alias disappear, the function keeps its own alias, and the downstream projected-column
        // references resolve to that alias through the row type registered by MakeTableFunction.
        // The capability is consulted first: a dialect that does not declare the implicit-correlation
        // form must never receive the rewrite, even for a structurally eligible source.
        if (isDirectApplyFunction && directFunction is not null)
        {
            var functionSql = MakeFrom(in ctx, directFunction, new FromRenderOptions(true, join.EntityType ?? directFunction.SourceType, false, GlobalLock: globalLock));

            if (ctx.ParamMode)
                return null;

            return join.JoinType switch
            {
                JoinType.CrossApply => SqlKeywords.Of(ctx.KeywordCase, " join ") + functionSql,
                JoinType.OuterApply => SqlKeywords.Of(ctx.KeywordCase, " left join ") + functionSql + SqlKeywords.Of(ctx.KeywordCase, " on true"),
                _ => throw new ArgumentOutOfRangeException(nameof(join), join.JoinType, "Not an APPLY join type")
            };
        }

        var source = MakeFrom(in ctx, join.From, new FromRenderOptions(true, join.EntityType ?? join.From.SourceType, false, GlobalLock: globalLock));

        if (ctx.ParamMode)
            return null;

        if (!string.IsNullOrEmpty(join.From.Table) && !ctx.Dialect.SupportsApplyOnPlainTable)
            return MakePlainTableApply(in ctx, join.JoinType, source);

        return ctx.Dialect.MakeApply(join.JoinType, source, ctx.KeywordCase);
    }

    /// <summary>
    /// Binds the correlated APPLY's left-row slots (#324) in the frame that is rendering it, before the
    /// applied source is rendered. Slot 1 is the frame's FROM source and slot <c>n</c> its
    /// <c>n-1</c>-th preceding join, resolved by registration order inside the current source scope —
    /// never by alias arithmetic and never by CLR type. A slot the frame cannot address fails closed, so
    /// the applied query can never be qualified with a wrong alias.
    /// </summary>
    private static void RegisterApplyLeftSlots(in SqlBuildContext ctx, JoinExpression join)
    {
        if (ctx.ParamMode || join.ApplyLeftSlots is not { Count: > 0 } slots)
            return;

        if (ctx.ColumnsProvider is not IOuterSlotSourceRegistry registry)
            throw new InvalidOperationException(
                "The active columns provider cannot bind correlated APPLY left-row slots; the applied source would resolve an outer reference without an exact occurrence.");

        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var sourceIndex = registry.ResolveFrameSourceIndex(slot.Slot)
                ?? throw new InvalidOperationException(
                    $"The correlated APPLY left-row slot {slot.Slot} is not registered in the active render frame: the applied source may only reference this command's FROM source and the joins that precede it.");

            registry.PushOuterSlotSource(slot.Owner, slot.Slot, sourceIndex);
        }
    }

    // A plain table cannot reference the left-hand row, so CROSS/OUTER APPLY over it is an ordinary
    // CROSS/LEFT join. Required for dialects whose apply spelling uses LATERAL, because LATERAL is
    // only valid before a subquery, function or composite expression, never a bare table name.
    private static string MakePlainTableApply(in SqlBuildContext ctx, JoinType applyType, string source) => applyType switch
    {
        JoinType.CrossApply => SqlKeywords.Of(ctx.KeywordCase, " cross join ") + source,
        JoinType.OuterApply => SqlKeywords.Of(ctx.KeywordCase, " left join ") + source + SqlKeywords.Of(ctx.KeywordCase, " on true"),
        _ => throw new ArgumentOutOfRangeException(nameof(applyType), applyType, "Not an APPLY join type")
    };

    // The function name the direct-apply rewrite is declared for. Only a JSON_TABLE call is bounded by
    // the capability today: on MySQL/MariaDB it reads the outer row in its first argument and needs no
    // LATERAL keyword when it sits directly in the join.
    private const string DirectApplyFunctionName = "json_table";

    /// <summary>
    /// Recognises an APPLY source a dialect with <see cref="ISqlDialect.SupportsDirectApplyTableFunction"/>
    /// can render without its derived wrapper: a correlated <c>JSON_TABLE</c> call whose derived query is
    /// nothing but the transparent column projection of the function's own row type. The derived alias
    /// then carries no information — every projected column is the function column of the same name — so
    /// it is safe to drop it and let the downstream references resolve to the function's alias instead.
    /// <para>
    /// Everything else keeps the derived rendering: an uncorrelated call, another function, and a query
    /// that filters, groups, orders, pages, combines or renames/computes its columns.
    /// </para>
    /// </summary>
    private static bool TryGetDirectApplyTableFunction(JoinExpression join, out FromExpression function)
    {
        function = null!;

        if (join.From.SubQuery is not { } applied || applied.From is not { TableFunction: { } call } functionFrom)
            return false;

        if (!string.Equals(call.Name, DirectApplyFunctionName, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(call.Schema))
            return false;

        if (!IsCorrelatedApplyFunction(call) || !IsBareColumnProjection(applied) || !IsTransparentColumnProjection(applied, call))
            return false;

        // A lock or hint declared on the derived source cannot be expressed on the function itself, so
        // such a source keeps the wrapper instead of silently losing the modifier.
        if (join.From.SourceLock is not null || join.From.SubQueryHint is not null)
            return false;

        function = functionFrom;
        return true;
    }

    /// <summary>
    /// True when at least one function argument reads the outer row. A correlated APPLY argument keeps
    /// the outer reference as an <c>OuterRefMarker</c> node (or, for a shape the marker rewrite does not
    /// cover, as the free outer parameter itself); a constant/captured argument carries neither.
    /// </summary>
    private static bool IsCorrelatedApplyFunction(TableFunctionExpression function)
    {
        var detector = new ApplyOuterReferenceDetector();
        for (var (i, cnt) = (0, function.Arguments.Count); i < cnt; i++)
        {
            detector.Visit(function.Arguments[i]);
            if (detector.Found)
                return true;
        }

        return false;
    }

    // An APPLY source is rewritten only when its body is the projection and nothing else: no join, CTE,
    // filter, grouping, ordering, paging, set operation, array join, or prewhere,
    // all of which would be dropped with the wrapper.
    private static bool IsBareColumnProjection(QueryCommand cmd)
        => cmd.SelectList is { Length: > 0 }
            && cmd.Joins is not { Length: > 0 }
            && cmd.Ctes is not { Count: > 0 }
            && cmd.PreparedCondition is null
            && cmd.PreparedHaving is null
            && cmd.GroupBy is null
            && cmd.Sorting is not { Length: > 0 }
            && !cmd.IsDistinct
            && cmd.DistinctOnColumns is not { Length: > 0 }
            && cmd.UnionQuery is null
            && cmd.LimitByColumns is not { Length: > 0 }
            && cmd.ArrayJoinExpressions is not { Count: > 0 }
            && cmd.PreWhere is null
            && cmd.Paging.IsEmpty;

    /// <summary>
    /// True when every projected column is a bare member read of the function's row type, named after
    /// that member. Such a projection changes neither the column set nor the column names, so the
    /// downstream references (which resolve through the row type) address the same function columns.
    /// </summary>
    private static bool IsTransparentColumnProjection(QueryCommand cmd, TableFunctionExpression function)
    {
        var selectList = cmd.SelectList!;

        for (var (i, cnt) = (0, selectList.Length); i < cnt; i++)
        {
            var column = selectList[i];

            if (column.Expression is not { } expression)
                return false;

            if (expression is LambdaExpression lambda)
                expression = lambda.Body;

            if (TypeFacts.UnwrapConvert(expression) is not MemberExpression { Member: PropertyInfo member })
                return false;

            if (!string.Equals(column.PropertyName, member.Name, StringComparison.Ordinal))
                return false;

            if (function.ResultType is { } rowType && member.DeclaringType is { } declaring
                && !declaring.IsAssignableFrom(rowType) && !rowType.IsAssignableFrom(declaring))
                return false;
        }

        return true;
    }

    // Detects the outer-row reference inside a function argument: the prepared marker node, or any free
    // parameter that still denotes an enclosing scope.
    private sealed class ApplyOuterReferenceDetector : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitNew(NewExpression node)
        {
            if (node.Type == typeof(OuterRefMarker))
            {
                Found = true;
                return node;
            }

            return base.VisitNew(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found = true;
            return node;
        }
    }


    internal static string MakeFrom(in SqlBuildContext ctx, FromExpression from, FromRenderOptions options)
        => MakeFrom(in ctx, from, options, out _);

    /// <summary>
    /// Renders a <c>FROM</c> source. <paramref name="alias"/> receives the alias assigned to a physical
    /// table source (used by the multi-table <c>DELETE</c> renderer, which names the target alias), or
    /// <see langword="null"/> for sources that are not aliased physical tables.
    /// </summary>
    internal static string MakeFrom(in SqlBuildContext ctx, FromExpression from, FromRenderOptions options, out string? alias)
    {
        var (needAlias, entityType, hasJoins, tableHints, temporal, indexHints, indexHintKind, tablesInScopeHints, sourceParameter, globalLock, additionalSourceParameters) = options;
        alias = null;

        if (from.LinqSource is not null)
            throw new NotSupportedException("SelectMany/GroupJoin sources are not supported by the SQL providers; they are only available on the in-memory provider.");

        if (temporal is not null && string.IsNullOrEmpty(from.Table))
            throw new NotSupportedException("The FOR SYSTEM_TIME clause can only be applied to a physical table source.");

        if (from.TableFunction is not null)
            return MakeTableFunction(in ctx, from, needAlias, entityType, hasJoins);

        if (from.Pivot is not null)
            return MakePivot(in ctx, from);

        if (from.XmlNodes is not null)
            return MakeXmlNodes(in ctx, from, entityType);

        if (from.RawSqlSource is not null)
            return MakeRawSqlSource(in ctx, from, needAlias, entityType, hasJoins);

        if (from.DerivedFragment is not null)
            return MakeDerivedFragment(in ctx, from, needAlias, entityType, hasJoins);

        if (from.TableExpressionOverride is not null)
            return MakeTableExpression(in ctx, from, options, entityType);

        if (!ctx.ParamMode && !string.IsNullOrEmpty(from.Table))
        {
            // A table-hint dialect (SQL Server) renders a whole-query lock, or a per-source lock, as a
            // hint on the physical table itself. A per-source lock wins for this source; a whole-query
            // lock is only present when no per-source lock exists anywhere in the statement (the two are
            // rejected together at preparation).
            if (ctx.Dialect.Lock is { UsesTableHints: true } tableHintLock
                && (from.SourceLock ?? globalLock) is { } hintLock)
            {
                tableHints = AppendHint(tableHints, tableHintLock.Render(hintLock.Mode, hintLock.Wait, ctx.KeywordCase));
            }

            if (tablesInScopeHints is { Count: > 0 })
            {
                if (!ctx.Dialect.SupportsTablesInScopeHints)
                    throw new NotSupportedException("Tables-in-scope hints are not supported by this SQL dialect");

                tableHints = AppendHints(tableHints, tablesInScopeHints);
            }

            if (tableHints is { Count: > 0 } && !ctx.Dialect.SupportsTableHints)
                throw new NotSupportedException("Table hints are not supported by this SQL dialect");

            var indexRenderer = indexHints is not null ? ctx.Dialect.IndexHints : null;
            if (indexHints is not null && indexRenderer is null)
                throw new NotSupportedException("Index hints are not supported by this SQL dialect");

            var indexHintSql = indexHints is not null
                ? indexRenderer!.RenderIndexHint(indexHints, indexHintKind, ctx.KeywordCase)
                : null;

            var sqlBuilder = StringBuilderPool.Shared.Get();
            try
            {
                var tableName = from.TableNameOverride ?? from.Table!;
                if (from.TableNameOverride is null && from.IsAutoMapped && ctx.NamingConvention is { } namingConvention)
                    tableName = namingConvention.TableName(tableName, from.SourceIsInterface);

                if (from.ServerOverride is not null && !ctx.Dialect.SupportsLinkedServer)
                    throw new NotSupportedException("A linked-server table qualifier is not supported by this SQL dialect");

                if (from.DatabaseOverride is not null && !ctx.Dialect.SupportsCrossDatabase)
                    throw new NotSupportedException("A cross-database table qualifier is not supported by this SQL dialect");

                var schema = from.ResolveSchema(ctx.Dialect);
                if (from.HasQualificationOverride || schema is not null)
                    tableName = ctx.Dialect.MakeQualifiedTableName(from.ServerOverride, from.DatabaseOverride, schema, tableName);

                // A raw physical name is emitted verbatim only while it is a plain dotted identifier
                // and quoting is off; any other runtime name is quoted part by part so it can never
                // become SQL text. Table variables are server-generated tokens and stay raw.
                sqlBuilder.Append(
                    from.IsTableVariableSource
                        ? tableName
                        : ctx.QuoteIdentifiers || !SqlDialectBase.IsSimpleQualifiedName(tableName)
                            ? QuoteQualifiedIdentifier(ctx.Dialect, tableName)
                            : tableName);

                // SQL Server's grammar requires the table-hint WITH (...) clause AFTER the table alias
                // (FROM t AS a WITH (hint)); it is emitted below, once the alias is known. MySQL/SQLite,
                // which have no WITH table hints, keep their standalone index clause before the alias.
                if (!ctx.Dialect.SupportsTableHints)
                {
                    if (tableHints is { Count: > 0 })
                        sqlBuilder.Append(ctx.Dialect.MakeTableHints(tableHints, ctx.KeywordCase));

                    if (indexHintSql is not null)
                        sqlBuilder.Append(indexHintSql);
                }

                // Both SQL Server and MariaDB require FOR SYSTEM_TIME before the alias.
                if (temporal is not null)
                    sqlBuilder.Append(ctx.Dialect.MakeTemporalTable(temporal, ctx.KeywordCase));

                if (needAlias || from.SourceLock is not null || from.ColumnShape is not null)
                {
                    if (from.ColumnShape is not null)
                        ctx.ColumnsProvider.Add(from.ColumnShape, false);
                    else if (hasJoins && typeof(IProjection).IsAssignableFrom(entityType))
                        ctx.ColumnsProvider.Add(entityType!.GetGenericArguments()[0], false, sourceParameter);
                    else
                        ctx.ColumnsProvider.Add(entityType!, false, sourceParameter);

                    BindAdditionalSourceParameters(in ctx, additionalSourceParameters);

                    alias = ctx.AliasProvider!.GetNextAlias(from);
                    sqlBuilder.Append(ctx.Dialect.MakeTableAlias(alias, ctx.KeywordCase));
                }

                // A structural table-hint dialect (SQL Server) renders the WITH (...) clause after the
                // alias; the merged INDEX hint is folded into the same clause.
                if (ctx.Dialect.SupportsTableHints)
                {
                    if (indexHintSql is not null)
                        sqlBuilder.Append(ctx.Dialect.MakeTableHints(TableHintsWithIndex(tableHints, indexHintSql), ctx.KeywordCase));
                    else if (tableHints is { Count: > 0 })
                        sqlBuilder.Append(ctx.Dialect.MakeTableHints(tableHints, ctx.KeywordCase));
                }

                // A non-table-hint dialect emits the source lock as a trailing FOR UPDATE OF <alias>; the
                // alias resolved here is collected so SqlBuilder can render the clause after FROM/JOIN.
                if (alias is not null && from.SourceLock is { } sourceLock
                    && ctx.SourceLocks is not null && ctx.Dialect.Lock is { UsesTableHints: false })
                    ctx.SourceLocks.Add(new SourceLockTarget(ctx.Dialect.Escape(alias), sourceLock));

                return sqlBuilder.ToString();
            }
            finally
            {
                StringBuilderPool.Shared.Return(sqlBuilder);
            }
        }
        else
        {
            var cmd = from.SubQuery;

            if (cmd is not null)
            {
                if (from.SubQueryHint is not null && !ctx.Dialect.SupportsSubQueryHints)
                    throw new NotSupportedException("Subquery hints are not supported by this SQL dialect");

#if DEBUG
                if (!cmd.IsPrepared) throw new BuildSqlCommandException("Inner query is not prepared");
#endif
                // A nested derived table is an ordinary subquery: the typed-CTE declaration flag scopes
                // to the declaration's own select list and must not leak here, where a case-only alias
                // would rename the derived column while the enclosing body still references the physical
                // name. Clear it so the nested source keeps the default case-insensitive aliasing. The
                // derived boundary does need the generated output name of an unaliased computed scalar:
                // its enclosing query and ORDER BY address that identifier. Both flags ride on a copy of
                // the context scoped to this one render, so the caller's context is restored by construction.
                var sql = new SqlBuilder(ctx with
                {
                    ExactProjectionAliases = false,
                    // Forced projection aliases are scoped to the enclosing branch's own select list
                    // (the keyed-envelope branch render sets it, #510): they must not leak into this
                    // nested derived body for the same reason ExactProjectionAliases does not — a
                    // case-only forced alias ("Id" for physical `id`) renames the derived column
                    // while the enclosing body still references the physical name, which
                    // case-sensitive dialects (PostgreSQL, ClickHouse) reject.
                    ForceProjectionAliases = false,
                    RequireDerivedScalarOutputName = true,
                    IsDerivedSubqueryBody = true,
                    MappingVariant = cmd.MappingVariant,
                    // An APPLY body or a derived table containing a subquery resolves reference
                    // indices in the registry used to prepare that body, not the wrapping SELECT.
                    QueryProvider = cmd.OuterRegistry is not null || cmd.ReferencedQueries is { Count: > 0 }
                        ? cmd.RootRegistry : ctx.QueryProvider,
                }).MakeSelect(cmd);

                if (ctx.ParamMode) return string.Empty;

                // A composite-All stage joins a derived table and also reads that stage's output aliases
                // from its own predicate; registering the occurrence by parameter identity lets those
                // references resolve to the derived source even when a projection source was registered
                // before the join and the positional same-type lookup would no longer reach it. Only the
                // sources the lowering marks need this: every other derived source keeps the positional
                // behaviour (and therefore the same SQL it had before the composite lowering).
                if (sourceParameter is not null
                    && from.BindOccurrenceByParameter
                    && ctx.ColumnsProvider is DefaultColumnsProvider nestedSources)
                    nestedSources.AddNestedSource(cmd, false, sourceParameter);
                else
                    ctx.ColumnsProvider.Add(cmd, false);

                BindAdditionalSourceParameters(in ctx, additionalSourceParameters);

                var sqlBuilder = StringBuilderPool.Shared.Get();
                try
                {
                    sqlBuilder.Append('(').Append(sql).Append(')');
                    sqlBuilder.Append(ctx.Dialect.MakeTableAlias(ctx.AliasProvider!.GetNextAlias(from), ctx.KeywordCase));

                    return sqlBuilder.ToString();
                }
                finally
                {
                    StringBuilderPool.Shared.Return(sqlBuilder);
                }
            }
        }
        return string.Empty;
    }

    /// <summary>
    /// Binds every additional denoting parameter to the source entry <c>MakeFrom</c> just registered
    /// for this <c>FROM</c> source, so alias resolution for those parameters binds by occurrence
    /// identity instead of by CLR type (see <see cref="FromRenderOptions.AdditionalSourceParameters"/>).
    /// A provider without occurrence bindings keeps its type-based resolution.
    /// </summary>
    private static void BindAdditionalSourceParameters(in SqlBuildContext ctx, IReadOnlyList<ParameterExpression>? parameters)
    {
        if (parameters is null || ctx.ColumnsProvider is not DefaultColumnsProvider provider)
            return;

        for (var i = 0; i < parameters.Count; i++)
            provider.BindSourceParameter(parameters[i]);
    }

    /// <summary>
    /// Returns <paramref name="hints"/> with the single <paramref name="hint"/> appended, or a
    /// single-element list when <paramref name="hints"/> is <c>null</c> or empty. The single-token
    /// counterpart of <see cref="AppendHints"/> (avoids the one-element array the list overload needs).
    /// </summary>
    private static IReadOnlyList<string> AppendHint(IReadOnlyList<string>? hints, string hint)
    {
        if (hints is not { Count: > 0 })
            return [hint];

        var combined = new string[hints.Count + 1];
        for (var i = 0; i < hints.Count; i++)
            combined[i] = hints[i];
        combined[^1] = hint;
        return combined;
    }

    /// <summary>
    /// Returns <paramref name="hints"/> with <paramref name="indexToken"/> appended, or a single-element
    /// list when <paramref name="hints"/> is <c>null</c> or empty. Used to fold an index hint into the
    /// dialect's single <c>WITH (...)</c> table-hint clause (SQL Server).
    /// </summary>
    private static IReadOnlyList<string> TableHintsWithIndex(IReadOnlyList<string>? hints, string indexToken)
    {
        if (hints is not { Count: > 0 })
            return [indexToken];

        var combined = new string[hints.Count + 1];
        for (var i = 0; i < hints.Count; i++)
            combined[i] = hints[i];
        combined[^1] = indexToken;
        return combined;
    }

    /// <summary>
    /// Returns <paramref name="hints"/> with <paramref name="extra"/> appended, or <paramref name="extra"/>
    /// when <paramref name="hints"/> is <c>null</c> or empty. Used to fold the tables-in-scope hints into
    /// the table's own hint list on a structural-hint dialect (SQL Server).
    /// </summary>
    private static IReadOnlyList<string> AppendHints(IReadOnlyList<string>? hints, IReadOnlyList<string> extra)
    {
        if (hints is not { Count: > 0 })
            return extra;

        var combined = new string[hints.Count + extra.Count];
        for (var i = 0; i < hints.Count; i++)
            combined[i] = hints[i];
        for (var i = 0; i < extra.Count; i++)
            combined[hints.Count + i] = extra[i];
        return combined;
    }

    /// <summary>
    /// Renders an opaque derived fragment as <c>(&lt;fragment&gt;) AS alias</c>. The fragment's render
    /// delegate produces the SQL text in SQL mode and performs the matching parameter walk in parameter
    /// mode (emitting nothing). The entity type is registered as a physical-shaped source so member
    /// access resolves against the fragment's columns.
    /// </summary>
    private static string MakeDerivedFragment(in SqlBuildContext ctx, FromExpression from, bool needAlias, Type? entityType, bool hasJoins)
    {
        var fragment = from.DerivedFragment!;

        if (ctx.ParamMode)
        {
            ctx.ColumnsProvider.Add(fragment.EntityType, false);
            fragment.Render(ctx);
            return string.Empty;
        }

        var sqlBuilder = StringBuilderPool.Shared.Get();
        try
        {
            var innerSql = fragment.Render(ctx) ?? string.Empty;
            sqlBuilder.Append('(').Append(innerSql).Append(')');

            ctx.ColumnsProvider.Add(fragment.EntityType, false);

            sqlBuilder.Append(ctx.Dialect.MakeTableAlias(ctx.AliasProvider!.GetNextAlias(from), ctx.KeywordCase));

            return sqlBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>
    /// Renders a raw SQL fragment as a derived table: <c>(&lt;sql&gt;) AS alias</c>. The fragment's
    /// named parameters (the public properties of <see cref="RawSqlSourceExpression.Parameters"/>) are
    /// bound into the enclosing command in both the parameter and the SQL pass, so the order matches.
    /// Columns are read through <see cref="TableAlias"/> accessors.
    /// </summary>
    private static string MakeRawSqlSource(in SqlBuildContext ctx, FromExpression from, bool needAlias, Type? entityType, bool hasJoins)
    {
        if (!ctx.Dialect.SupportsRawSqlSource)
            throw new NotSupportedException("Raw SQL as a FROM source is not supported by this SQL dialect");

        var raw = from.RawSqlSource!;
        var sql = RawSqlPlaceholders.Expand(raw.Sql, from.SourceBinding?.EntityType, in ctx);

        if (raw.Parameters is not null)
        {
            var props = raw.Parameters.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
            for (var (i, cnt) = (0, props.Length); i < cnt; i++)
            {
                var prop = props[i];
                // The plan is keyed by the raw SQL text, so a hit may carry a different parameter bag.
                // The source finds the fresh bag on the executing command and reads the same property.
                ctx.Params.Add(new Parameter(prop.Name, prop.GetValue(raw.Parameters))
                {
                    Source = ParameterSource.ForRawSourceParameter(raw.Sql, prop.Name),
                });
            }
        }

        if (ctx.ParamMode)
            return string.Empty;

        var sqlBuilder = StringBuilderPool.Shared.Get();
        try
        {
            sqlBuilder.Append('(').Append(sql).Append(')');

            if (needAlias || ctx.Dialect.RequireSubqueryAlias)
            {
                // A joined command exposes the Projection<T1, …> type as the command's entity type while
                // the physical main source is its first item. Register that first item (mirroring the
                // physical-table branch) so a main-source predicate re-rooted onto Item1 resolves here.
                if (entityType is not null)
                    ctx.ColumnsProvider.Add(
                        hasJoins && typeof(IProjection).IsAssignableFrom(entityType)
                            ? entityType.GetGenericArguments()[0]
                            : entityType,
                        false);

                sqlBuilder.Append(ctx.Dialect.MakeTableAlias(ctx.AliasProvider!.GetNextAlias(from), ctx.KeywordCase));
            }

            return sqlBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>
    /// Renders a per-query table expression (raw SQL supplied through <c>WithTableExpression</c>) as a
    /// derived source: <c>(&lt;sql&gt;) AS alias</c>. The fragment is emitted verbatim (the caller owns
    /// its validity and injection safety) and the mapped entity's columns are read through the alias
    /// like any other source. Table modifiers that apply to a physical table (hints, index hints and
    /// <c>FOR SYSTEM_TIME</c>) are rejected because they have no meaning over a raw expression.
    /// </summary>
    private static string MakeTableExpression(in SqlBuildContext ctx, FromExpression from, FromRenderOptions options, Type? entityType)
    {
        if (!ctx.Dialect.SupportsRawSqlSource)
            throw new NotSupportedException("A raw SQL table expression is not supported by this SQL dialect");

        if (options.Temporal is not null)
            throw new NotSupportedException("The FOR SYSTEM_TIME clause cannot be combined with a table expression source.");

        if (options.TableHints is { Count: > 0 })
            throw new NotSupportedException("Table hints cannot be combined with a table expression source.");

        if (options.IndexHints is not null)
            throw new NotSupportedException("Index hints cannot be combined with a table expression source.");

        if (ctx.ParamMode)
            return string.Empty;

        var sqlBuilder = StringBuilderPool.Shared.Get();
        try
        {
            var tableExpression = RawSqlPlaceholders.Expand(
                from.TableExpressionOverride!, from.SourceType ?? entityType, in ctx);
            sqlBuilder.Append('(').Append(tableExpression).Append(')');

            if (entityType is not null)
                ctx.ColumnsProvider.Add(entityType, false);

            sqlBuilder.Append(ctx.Dialect.MakeTableAlias(ctx.AliasProvider!.GetNextAlias(from), ctx.KeywordCase));

            return sqlBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>
    /// Renders a table-valued function call (<c>[schema.]name(arg1, arg2, ...)</c>) as a FROM source.
    /// The arguments go through the regular expression visitor, so captured values become parameters
    /// exactly like everywhere else; the parameter pass walks them (in the same order) without
    /// emitting text. The function is aliased like a derived table when a join or the dialect requires
    /// it (<see cref="ISqlDialect.RequireSubqueryAlias"/>).
    /// </summary>
    private static string MakeTableFunction(in SqlBuildContext ctx, FromExpression from, bool needAlias, Type? entityType, bool hasJoins)
    {
        var function = from.TableFunction!;
        var arguments = function.Arguments;

        if (function.IsApproximateVectorSearch && !ctx.Dialect.SupportsVectorSearch)
        {
            var unsupportedReason = ctx.Dialect.SqlServerFunctions?.GetUnsupportedReason("vector_distance");
            throw new NotSupportedException(
                unsupportedReason
                ?? $"Approximate VECTOR_SEARCH is not supported by the {ctx.Dialect.GetType().Name} provider.");
        }

        // The built-in SqlFunctions.Sql table functions are provider-specific; user-defined runtime
        // table-function factories are emitted verbatim and are the caller's responsibility.
        var isBuiltIn = typeof(CommonFunctions).IsAssignableFrom(function.Call.Method.DeclaringType);
        if (isBuiltIn && !ctx.Dialect.SupportsTableFunction(function.Name))
            throw new NotSupportedException(
                ctx.Dialect.SqlServerFunctions?.GetUnsupportedReason(function.Name)
                ?? $"The table function '{function.Name}' is not supported by this provider.");

        if (ctx.ParamMode)
        {
            for (var (i, cnt) = (0, arguments.Count); i < cnt; i++)
            {
                if (IsVerbatimArgument(function, i))
                    continue;

                using var visitor = new BaseExpressionVisitor(new VisitorOptions(entityType ?? typeof(object), ctx.Dialect, ctx.ColumnsProvider, 0, ctx.AliasProvider, ctx.ParameterProvider, ctx.QueryProvider, true, true, ctx.Params, ctx.Logger) { QuoteIdentifiers = ctx.QuoteIdentifiers, NamingConvention = ctx.NamingConvention, KeywordCase = ctx.KeywordCase, ParameterNamePrefix = ctx.ParameterNamePrefix });
                visitor.Visit(arguments[i]);
            }

            return string.Empty;
        }

        // A caller-declared result schema is rendered into the SQL; a provider that cannot express the
        // form rejects it even for a user-defined function, which is otherwise emitted verbatim.
        var columnDefinitions = function.ResultSchema == TableFunctionSchema.None ? null : RenderResultSchema(in ctx, function);
        var leadsWithSchema = columnDefinitions is not null && function.ResultSchema == TableFunctionSchema.LeadingArgument;

        var sqlBuilder = StringBuilderPool.Shared.Get();
        try
        {
            sqlBuilder.Append(ctx.Dialect.MakeFunction(function.Name, function.Schema)).Append('(');

            // grammar token: mode-aware lowering added in D6 — the leading column-definition list is a
            // quoted token of the ClickHouse `values` table function, not a value expression.
            if (leadsWithSchema)
                sqlBuilder.Append(SqlLiteral.ToSqlStringLiteral(columnDefinitions!));

            // The structured, already-rendered arguments are kept so a dialect can rewrite the call
            // using an individual argument (SQLite quotes the FTS5 table token) without reparsing the
            // serialized call text.
            var renderedArguments = new string[arguments.Count];
            for (var (i, cnt) = (0, arguments.Count); i < cnt; i++)
            {
                if (i > 0 || leadsWithSchema)
                    sqlBuilder.Append(", ");

                if (function.ArgumentNames is { } argumentNames)
                    sqlBuilder.Append(argumentNames[i]).Append(" = ");

                if (IsVerbatimArgument(function, i))
                {
                    var verbatim = GetVerbatimArgument(arguments[i]);
                    if (function.IsApproximateVectorSearch)
                    {
                        if (i == 0)
                        {
                            verbatim = ctx.QuoteIdentifiers
                                ? QuoteQualifiedIdentifier(ctx.Dialect, verbatim)
                                : verbatim;
                        }
                        else if (i == 1)
                        {
                            verbatim = ctx.QuoteIdentifiers
                                ? ctx.Dialect.QuoteIdentifier(verbatim)
                                : verbatim;
                        }
                        else if (i == 3)
                        {
                            verbatim = SqlLiteral.ToSqlStringLiteral(verbatim);
                        }
                    }

                    renderedArguments[i] = verbatim;
                    sqlBuilder.Append(verbatim);
                    continue;
                }

                // A built-in table function's constant string value (for example the FTS5 match query) is
                // an SQL literal owned by the library; render it through the dialect's string-literal
                // policy. The generic constant path inlines without escaping, so a value such as "O'Brien"
                // would otherwise break out of the literal; a captured value still goes through the
                // visitor (and is bound as a parameter).
                string renderedArgument;
                if (isBuiltIn && arguments[i] is ConstantExpression { Value: string constantArgument })
                {
                    renderedArgument = SqlStringLiteralPolicies.For(ctx.Dialect).Render(constantArgument);
                }
                else
                {
                    using var visitor = new BaseExpressionVisitor(new VisitorOptions(entityType ?? typeof(object), ctx.Dialect, ctx.ColumnsProvider, 0, ctx.AliasProvider, ctx.ParameterProvider, ctx.QueryProvider, true, false, ctx.Params, ctx.Logger) { QuoteIdentifiers = ctx.QuoteIdentifiers, NamingConvention = ctx.NamingConvention, KeywordCase = ctx.KeywordCase, ParameterNamePrefix = ctx.ParameterNamePrefix });
                    if (!(AnalysisOf(in ctx) is { } argAnalysis
                        && (uint)i < (uint)argAnalysis.TableFunctionArgCursors.Length
                        && argAnalysis.TableFunctionArgCursors[i] is { } argCursor
                        && IrSqlCompiler.TryEmitFromCursor(visitor, argAnalysis, argCursor, predicate: false)))
                        visitor.Visit(arguments[i]);
                    renderedArgument = visitor.ToString();
                }

                renderedArguments[i] = renderedArgument;
                sqlBuilder.Append(renderedArgument);
            }

            if (function.ApproximateTopK is { } topK
                && ctx.Dialect.ApproximateVectorSearchTopNArgumentName is { } topNArgumentName)
            {
                sqlBuilder.Append(", ").Append(topNArgumentName).Append(" = ")
                    .Append(MakeApproximateTopValue(in ctx, entityType ?? typeof(object), topK));
            }

            if (!string.IsNullOrEmpty(function.CallClause))
                sqlBuilder.Append(function.CallClause);

            sqlBuilder.Append(')');

            var callSql = sqlBuilder.ToString();
            if (function.WithOrdinality && !string.IsNullOrEmpty(function.WithClause))
                throw new NotSupportedException("WITH ORDINALITY cannot be combined with a table function's WITH (...) clause.");

            var wrappedCall = function.WithOrdinality
                ? (ctx.Dialect as SqlDialectBase
                    ?? throw new NotSupportedException("WITH ORDINALITY on a table function is not supported by this provider."))
                    .RenderTableFunctionWithOrdinality(function.Name, callSql, renderedArguments, columnDefinitions, isBuiltIn, ctx.KeywordCase)
                : ctx.Dialect.WrapTableFunction(function.Name, callSql, renderedArguments);
            if (!string.Equals(wrappedCall, callSql, StringComparison.Ordinal))
            {
                sqlBuilder.Clear();
                sqlBuilder.Append(wrappedCall);
            }

            if (!string.IsNullOrEmpty(function.WithClause))
                sqlBuilder.Append(SqlKeywords.Of(ctx.KeywordCase, " with (")).Append(function.WithClause).Append(')');

            if (needAlias || ctx.Dialect.RequireSubqueryAlias)
            {
                if (entityType is not null)
                    ctx.ColumnsProvider.Add(hasJoins && typeof(IProjection).IsAssignableFrom(entityType) ? entityType.GetGenericArguments()[0] : entityType, false);

                sqlBuilder.Append(ctx.Dialect.MakeTableFunctionAlias(
                    ctx.AliasProvider!.GetNextAlias(from),
                    !function.WithOrdinality && function.ResultSchema == TableFunctionSchema.AliasColumnList ? columnDefinitions : null,
                    ctx.KeywordCase));
            }

            return sqlBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>Walks or renders the captured TOP expression for SQL Server VECTOR_SEARCH.</summary>
    internal static string MakeApproximateTopValue(in SqlBuildContext ctx, Type entityType, Expression topK)
    {
        using var visitor = new BaseExpressionVisitor(new VisitorOptions(
            entityType,
            ctx.Dialect,
            ctx.ColumnsProvider,
            0,
            ctx.AliasProvider,
            ctx.ParameterProvider,
            ctx.QueryProvider,
            true,
            ctx.ParamMode,
            ctx.Params,
            ctx.Logger)
        {
            QuoteIdentifiers = ctx.QuoteIdentifiers,
            NamingConvention = ctx.NamingConvention,
            KeywordCase = ctx.KeywordCase,
            ParameterNamePrefix = ctx.ParameterNamePrefix
        });

        if (!(AnalysisOf(in ctx) is { } topKAnalysis
            && topKAnalysis.TopKCursor is { } topKCursor
            && IrSqlCompiler.TryEmitFromCursor(visitor, topKAnalysis, topKCursor, predicate: false)))
            visitor.Visit(topK);
        return visitor.ToString();
    }

    /// <summary>
    /// Renders the column-definition list of a table function whose result schema is derived from its
    /// mapped row type: <c>name type, name type</c> over the row type's readable properties. The column
    /// name follows the active naming convention (or the declared <c>[Column]</c> name) and the type is
    /// the dialect's native mapping of the property's CLR type. A provider that cannot render the
    /// declared form (<see cref="ISqlDialect.SupportsResultSchema(TableFunctionSchema)"/>) rejects the
    /// source.
    /// </summary>
    private static string RenderResultSchema(in SqlBuildContext ctx, TableFunctionExpression function)
    {
        if (!ctx.Dialect.SupportsResultSchema(function.ResultSchema))
            throw new NotSupportedException(
                $"The table function '{function.Name}' declares a result schema in the '{function.ResultSchema}' form, which is not supported by this provider.");

        if (function.ResultType is null || !DataContextCache.Metadata.TryGetValue(function.ResultType, out var metadata) || metadata.Properties.Count == 0)
            throw new BuildSqlCommandException(
                $"The table function '{function.Name}' declares a result schema but its row type '{function.ResultType?.Name}' has no mapped properties.");

        var builder = StringBuilderPool.Shared.Get();
        try
        {
            var properties = metadata.Properties;
            for (var (i, cnt) = (0, properties.Count); i < cnt; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                var property = properties[i];
                var name = SqlMutationBuilder.RenderColumnReference(ctx.Dialect, ctx.QuoteIdentifiers, property, ctx.NamingConvention);

                var propertyType = property.PropertyInfo.PropertyType;
                builder.Append(name)
                       .Append(' ')
                       .Append(ctx.Dialect.MakeResultColumnType(propertyType, Nullable.GetUnderlyingType(propertyType) is not null));
            }

            return builder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(builder);
        }
    }

    /// <summary>
    /// Renders a SQL Server <c>xml.nodes()</c> rowset: <c>&lt;xml&gt;.nodes('xpath') as [alias]([column])</c>.
    /// The XML operand is an outer reference of the enclosing command (the left-hand row the apply is
    /// correlated with), so it renders as its table alias and column; the column alias is required for
    /// the unfolded <see cref="SqlFunctions.IXmlNodesRow.Value"/> to be addressable. Only SQL Server
    /// opts in (<see cref="IXmlFunctions.Supports"/> with <c>nodes</c>); every other provider throws.
    /// </summary>
    private static string MakeXmlNodes(in SqlBuildContext ctx, FromExpression from, Type? entityType)
    {
        var nodes = from.XmlNodes!;

        if (ctx.Dialect.XmlFunctions is not { } xmlFunctions || !xmlFunctions.Supports("nodes"))
            throw new NotSupportedException("The XML xml.nodes() rowset method is not supported by this provider.");

        if (ctx.ParamMode)
            return string.Empty;

        using var visitor = ctx.CreateColumnVisitor(entityType ?? typeof(object), 0, dontNeedAlias: false);
        if (!(AnalysisOf(in ctx) is { } xmlAnalysis
            && ((xmlAnalysis.XmlNodesCursor is { } xmlCursor
                && IrSqlCompiler.TryEmitFromCursor(visitor, xmlAnalysis, xmlCursor, predicate: false))
                || (xmlAnalysis.TryGetExpression(nodes.Operand, out var xmlFallback)
                    && IrSqlCompiler.TryEmitFromCursor(visitor, xmlAnalysis, xmlFallback, predicate: false)))))
            visitor.Visit(nodes.Operand);
        var operand = visitor.ToString();

        var rendered = xmlFunctions.Render("nodes", operand, new[] { visitor.RenderStringLiteral(nodes.XPath) });

        ctx.ColumnsProvider.Add(entityType!, false);
        var alias = ctx.AliasProvider!.GetNextAlias(from);
        var column = GetSingleColumnName(entityType!, ctx.NamingConvention);

        var sqlBuilder = StringBuilderPool.Shared.Get();
        try
        {
            sqlBuilder.Append(rendered)
                      .Append(ctx.Dialect.MakeTableAlias(alias, ctx.KeywordCase))
                      .Append('(')
                      .Append(ctx.QuoteIdentifiers ? ctx.Dialect.QuoteIdentifier(column) : column)
                      .Append(')');

            return sqlBuilder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(sqlBuilder);
        }
    }

    /// <summary>Resolves the single mapped column of an <c>xml.nodes()</c> row shape.</summary>
    private static string GetSingleColumnName(Type rowType, INamingConvention? convention)
    {
        var props = rowType.GetProperties(BindingFlags.Instance | BindingFlags.Public);
        for (var (i, cnt) = (0, props.Length); i < cnt; i++)
        {
            var name = props[i].GetPropertyColumnName(convention, rowType);
            if (!string.IsNullOrEmpty(name))
                return name;
        }

        throw new BuildSqlCommandException($"The {rowType.Name} row shape does not declare a mapped column.");
    }

    private static bool IsVerbatimArgument(TableFunctionExpression function, int index)
    {
        var indexes = function.VerbatimArguments;
        if (indexes is null)
            return false;

        for (var (i, cnt) = (0, indexes.Count); i < cnt; i++)
        {
            if (indexes[i] == index)
                return true;
        }

        return false;
    }

    private static string GetVerbatimArgument(Expression argument) =>
        argument is ConstantExpression { Value: string text }
            ? text
            : throw new NotSupportedException("A verbatim table-function argument must be a constant string.");

    /// <summary>
    /// Renders a <c>PIVOT</c>/<c>UNPIVOT</c> source: the inner source is rendered recursively (without an
    /// alias, so its columns stay unqualified inside the pivot clause) and the provider dialect composes
    /// the clause. The result is always aliased (T-SQL requires it) and registered as a
    /// <see cref="TableAlias"/> source so its named output columns resolve. In parameter mode the pivot
    /// column expressions are still walked so their parameters are collected in the same order.
    /// </summary>
    private static string MakePivot(in SqlBuildContext ctx, FromExpression from)
    {
        var pivot = from.Pivot!;

        if (ctx.Dialect.Pivot is not { } pivotRenderer)
            throw new NotSupportedException(pivot.IsUnpivot
                ? "The UNPIVOT source construct is not supported by this provider."
                : "The PIVOT source construct is not supported by this provider.");

        var source = MakeFrom(in ctx, pivot.Inner, new FromRenderOptions(false, pivot.InnerEntityType, false, null, null));

        var aggregateColumn = string.Empty;
        var forColumn = string.Empty;
        if (!pivot.IsUnpivot)
        {
            aggregateColumn = RenderPivotColumn(in ctx, pivot.InnerEntityType, pivot.AggregateColumn!);
            forColumn = RenderPivotColumn(in ctx, pivot.InnerEntityType, pivot.ForColumn!);
        }

        if (ctx.ParamMode) return string.Empty;

        ctx.ColumnsProvider.Add(typeof(TableAlias), false);

        var alias = ctx.AliasProvider!.GetNextAlias(from);
        return pivot.IsUnpivot
            ? pivotRenderer.RenderUnpivot(pivot, source, alias, ctx.KeywordCase)
            : pivotRenderer.RenderPivot(pivot, source, aggregateColumn, forColumn, alias, ctx.KeywordCase);
    }

    /// <summary>Renders one pivot column expression (aggregate argument or <c>FOR</c> column) unqualified.</summary>
    private static string RenderPivotColumn(in SqlBuildContext ctx, Type innerEntityType, Expression expression)
    {
        using var visitor = ctx.CreateColumnVisitor(innerEntityType, 0, dontNeedAlias: true);
        if (!(AnalysisOf(in ctx) is { } pivotAnalysis
            && pivotAnalysis.TryGetPivotCursor(expression, out var pivotCursor)
            && IrSqlCompiler.TryEmitFromCursor(visitor, pivotAnalysis, pivotCursor, predicate: false)))
            visitor.Visit(expression);
        return ctx.ParamMode ? string.Empty : visitor.ToString();
    }

    private static QueryAnalysis? AnalysisOf(in SqlBuildContext ctx)
        => (ctx.QueryProvider as QueryCommand)?.Prep?.Analysis;

    internal static void MakeWhere(in SqlBuildContext ctx, StringBuilder? target, Type entityType, Expression condition, int dim)
        => MakeWhere(in ctx, target, entityType, condition, dim, dontNeedAlias: false);

    /// <summary>
    /// Renders a condition without a table qualifier. Used by the statement types whose target table
    /// is not aliased (<c>DELETE FROM &lt;table&gt; WHERE ...</c>): a single-source condition resolves
    /// its columns unqualified instead of failing to find an alias.
    /// </summary>
    /// <param name="ctx">The build context of the statement being rendered.</param>
    /// <param name="target">The builder that receives the clause, or <see langword="null"/> in parameter mode.</param>
    /// <param name="entityType">The entity type the condition resolves columns against.</param>
    /// <param name="condition">The condition expression.</param>
    /// <param name="dim">The projection dimension the condition resolves member names against.</param>
    /// <param name="dontNeedAlias">When <see langword="true"/>, columns are rendered unqualified.</param>
    /// <param name="recorder">
    /// The statement's parameter recorder, or <see langword="null"/> when the clause's placeholder
    /// occurrences do not take part in template capture. When it is supplied, the clause's emissions are
    /// relocated onto it at the caller's current builder offset.
    /// </param>
    /// <param name="primaryJoinParameter">The left parameter of a two-source join, when known.</param>
    internal static void MakeWhere(
        in SqlBuildContext ctx,
        StringBuilder? target,
        Type entityType,
        Expression condition,
        int dim,
        bool dontNeedAlias,
        SqlParameterTemplateRecorder? recorder = null,
        ParameterExpression? primaryJoinParameter = null)
    {
        using var visitor = ctx.CreateWhereVisitor(entityType, dim, dontNeedAlias);
        visitor.PrimaryJoinParameter = primaryJoinParameter;
        var whereAnalysis = AnalysisOf(in ctx);
        if (!(whereAnalysis is not null
            && (whereAnalysis.TryGetWhereCursor(condition, out var wc)
                || whereAnalysis.TryGetJoinConditionCursor(condition, out wc))
            && IrSqlCompiler.TryEmitFromCursor(visitor, whereAnalysis, wc, predicate: true)))
            visitor.VisitCondition(condition);

        // In parameter mode nothing is emitted (the walk still collects parameters); otherwise the
        // rendered clause is appended straight into the caller's builder, avoiding a temp string.
        if (ctx.ParamMode || target is null) return;

        visitor.WriteTo(target, recorder);
    }

    /// <summary>
    /// Renders the <c>SET</c> list of a multi-table <c>UPDATE</c> (without the <c>SET</c> keyword). The
    /// right-hand side is always rendered in aliased mode, so a column of any joined table keeps its
    /// table alias; a constant right-hand side is bound as a parameter. When
    /// <paramref name="qualifyTarget"/> is <c>false</c> (PostgreSQL and SQLite, whose <c>UPDATE ... FROM</c>
    /// target is implicit) the left-hand column is rendered unqualified, because a table-qualified target
    /// is parsed as a composite-field access there. The parameter provider is shared with the join
    /// conditions and the filter so numbering stays contiguous.
    /// </summary>
    internal static string MakeUpdateAssignments(in SqlBuildContext ctx, Type entityType, IReadOnlyList<UpdateJoinAssignment> assignments, bool qualifyTarget, MutationAnalysis? mutation = null)
    {
        var builder = StringBuilderPool.Shared.Get();
        try
        {
            for (var i = 0; i < assignments.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                var assignment = assignments[i];

                using (var target = ctx.CreateColumnVisitor(entityType, 0, dontNeedAlias: !qualifyTarget))
                {
                    var targetEmitted = mutation is { Program: not null }
                        && i < mutation.JoinTargetCursors.Length
                        && mutation.JoinTargetCursors[i] is { } targetCursor
                        && IrSqlCompiler.TryEmitFromCursor(target, mutation.ToQueryAnalysisShim(), mutation.Program, targetCursor, predicate: false);
                    if (!targetEmitted)
                        target.Visit(assignment.Target);
                    if (!ctx.ParamMode) builder.Append(target.ToString());
                }

                builder.Append(" = ");

                if (assignment.Kind == UpdateValueKind.Constant)
                {
                    var name = ctx.ParameterProvider.GetParamName();
                    ctx.Params.Add(new Parameter(name, DurationStorage.ToParameterValue(assignment.Constant, ResolveTargetProperty(entityType, assignment.Target), ctx.Dialect)));
                    builder.Append(ctx.Dialect.MakeParam(name));
                }
                else
                {
                    using var value = ctx.CreateColumnVisitor(entityType, 0, dontNeedAlias: false);
                    var valueEmitted = mutation is { Program: not null }
                        && i < mutation.JoinValueCursors.Length
                        && mutation.JoinValueCursors[i] is { } valueCursor
                        && IrSqlCompiler.TryEmitFromCursor(value, mutation.ToQueryAnalysisShim(), mutation.Program, valueCursor, predicate: false);
                    if (!valueEmitted)
                        value.Visit(assignment.Value!);
                    if (!ctx.ParamMode) builder.Append(value.ToString());
                }
            }

            return builder.ToString();
        }
        finally
        {
            StringBuilderPool.Shared.Return(builder);
        }
    }

    // Resolves the mapped property written by an update-by-join assignment, so its duration storage
    // unit can be applied to a captured constant. The target member may sit behind a projection member
    // (p.Item1.Name), but the final MemberExpression's PropertyInfo belongs to the target entity type.
    private static IPropertyMetadata? ResolveTargetProperty(Type entityType, Expression target)
    {
        if (target is MemberExpression { Member: PropertyInfo pi }
            && DataContextCache.Metadata.TryGetValue(entityType, out var metadata))
            return metadata.Properties.FirstOrDefault(p => MemberInfoExtensions.SameProperty(p.PropertyInfo, pi));

        return null;
    }

    internal static string MakeSort(in SqlBuildContext ctx, Type entityType, Expression sorting, int dim)
        => MakeSort(in ctx, entityType, sorting, dim, dontNeedAlias: false);

    /// <summary>
    /// Renders an <c>ORDER BY</c> key, optionally without a table qualifier. A zero-join source (no
    /// joins and no outer references) is not aliased, so a projection-item key must resolve unqualified
    /// instead of failing to find a source alias; joined/aliased statements keep the qualifier.
    /// </summary>
    internal static string MakeSort(in SqlBuildContext ctx, Type entityType, Expression sorting, int dim, bool dontNeedAlias)
    {
        // An ORDER BY expression can reference joined tables, so columns must keep their table alias
        // (otherwise a column name shared by two joined tables is ambiguous).
        using var visitor = ctx.CreateColumnVisitor(entityType, dim, dontNeedAlias);
        if (!(AnalysisOf(in ctx) is { } sortAnalysis
            && sortAnalysis.TryGetSortingCursor(sorting, out var sortCursor)
            && IrSqlCompiler.TryEmitFromCursor(visitor, sortAnalysis, sortCursor, predicate: false)))
            visitor.Visit(sorting);

        if (ctx.ParamMode) return string.Empty;

        return visitor.ToString();
    }

    internal static string MakeArrayJoin(in SqlBuildContext ctx, Type entityType, Expression expression)
    {
        using var visitor = ctx.CreateColumnVisitor(entityType, 0, dontNeedAlias: false);
        if (!(AnalysisOf(in ctx) is { } arrayJoinAnalysis
            && arrayJoinAnalysis.TryGetArrayJoinCursor(expression, out var arrayJoinCursor)
            && IrSqlCompiler.TryEmitFromCursor(visitor, arrayJoinAnalysis, arrayJoinCursor, predicate: false)))
            visitor.Visit(expression);

        if (ctx.ParamMode) return string.Empty;

        return visitor.ToString();
    }

    // A projection over another derived table can resolve its members only in its own FROM scope.
    // Give the consumer stable identifiers so it never re-renders those expressions in its scope.
    internal static bool HasNamedDerivedProjection(QueryCommand command) =>
        (command.From?.SubQuery is not null
            && command.ProjectionExpression?.Body is NewExpression { Members: not null } or MemberInitExpression)
        || QueryCommand.TryGetNamedRowPresence(command.ProjectionExpression?.Body, out _, out _);

    internal static (bool NeedAliasForColumn, string Column) MakeColumn(
        in SqlBuildContext ctx,
        SelectExpression selExp,
        Type entityType,
        bool dontNeedAlias,
        bool renameAware = false,
        bool selectList = false,
        bool bridgeVectorToText = true,
        SqlServerAggregateLift? aggregateLift = null)
    {
        // A consumer-side reference to a projection source's output identifier (an unaliased computed
        // scalar has no member name to re-resolve): render the source's output column directly instead
        // of re-rendering the defining expression, which references the source's own input columns.
        if (selExp.IsProjectionOutputReference && selExp.OutputName is { Length: > 0 } outputReference)
            return (false, ctx.Dialect.MakeColumnReference(outputReference));

        using var visitor = ctx.CreateColumnVisitor(entityType, 0, dontNeedAlias);
        visitor.RangeColumnRole = selExp.RangeColumnRole;
        visitor.AggregateLift = aggregateLift;
        // #296: a boolean SELECT projection whose expression needs the approved null-safe translation
        // is assembled in predicate context (no per-node legalisation) and legalised once at this
        // scalar boundary below; every other projection (and every ORDER BY/GROUP BY/window/LIMIT BY
        // entry, which is not a select list) keeps its previous translation.
        visitor.BooleanSelectProjection = selectList
            && selExp.Expression is { } selection
            && TypeFacts.IsBoolean(selection.Type)
            && TypeFacts.IsNullSafePredicateRoot(selection);
        // Issue #542 (M1-render): a column whose authored expression was released after
        // preparation still renders from its preparation-result packed-IR cursor.
        var emittedFromResult = false;
        if (selExp.Expression is null
            && ctx.QueryProvider is QueryCommand columnCommand
            && columnCommand.Prep?.Analysis is { } columnAnalysis
            && columnAnalysis.Result is { } columnResult
            && (uint)selExp.Index < (uint)columnResult.ColumnCursors.Length
            && columnResult.ColumnCursors[selExp.Index] is { } columnCursor)
        {
            emittedFromResult = IrSqlCompiler.TryEmitFromCursor(visitor, columnAnalysis, columnResult.ColumnProgram, columnCursor, predicate: false);
        }

        if (!emittedFromResult
            && selExp.Expression is { } columnExpression)
        {
            var columnAnalysisNow = AnalysisOf(in ctx);
            var emitted = false;
            if (columnAnalysisNow is not null && selectList
                && columnAnalysisNow.Result is { } resultNow
                && (uint)selExp.Index < (uint)resultNow.ColumnCursors.Length
                && resultNow.ColumnCursors[selExp.Index] is { } columnCursorNow)
            {
                emitted = IrSqlCompiler.TryEmitFromCursor(visitor, columnAnalysisNow, resultNow.ColumnProgram, columnCursorNow, predicate: false);
            }
            if (!emitted && columnAnalysisNow is not null
                && columnAnalysisNow.TryGetExpression(columnExpression, out var locatorCursor))
            {
                emitted = IrSqlCompiler.TryEmitFromCursor(visitor, columnAnalysisNow, locatorCursor, predicate: false);
            }
            if (!emitted)
                visitor.Visit(columnExpression);
        }
        else if (!emittedFromResult)
            visitor.Visit(selExp.Expression);

        if (ctx.ParamMode) return (false, string.Empty);

        var column = visitor.ToString();
        if (visitor.BooleanSelectProjection)
            column = ctx.Dialect.MakeBooleanPredicate(column, asPredicate: false);
        else if (selectList && bridgeVectorToText
            && (Nullable.GetUnderlyingType(selExp.PropertyType) ?? selExp.PropertyType) is { } projectionType
            && TypeFacts.IsPostgresVectorProjection(ctx.Dialect, projectionType, out var vectorArray))
        {
            // Npgsql does not expose PostgreSQL extension types as CLR values unless the caller
            // registers a data-source plugin. Keep the public pgvector API plugin-free by projecting
            // vector-valued SELECT expressions through PostgreSQL's text representation; the provider
            // materializer parses that text back into the provider-owned CLR type. Restrict this bridge
            // to select-list values so vector operands in predicates and ordering retain their native
            // PostgreSQL type.
            column = vectorArray ? $"CAST({column} AS text[])" : $"CAST({column} AS text)";
        }
        if (!visitor.BooleanSelectProjection && ctx.Capture is not null && visitor.Recorder is { } columnRecorder)
        {
            // The column was rendered by its own visitor; register the fragment so a caller that appends
            // this exact text can merge the parameter occurrences it recorded at emission time. The
            // boolean wrapper rewrites the text around the expression, so its offsets are not registered.
            ctx.Capture.RegisterFragment(column, columnRecorder);
        }

        // A projected column must be aliased when its property name differs from the column it is
        // read from (MyId = t.Id, or two sources exposing the same physical name). Without it an
        // outer query that references the projection by property name emits the wrong identifier,
        // which PostgreSQL rejects as missing or ambiguous. renameAware is only set by callers that
        // emit a select list - GROUP BY must keep the physical column name. A typed CTE declaration
        // body compares case-sensitively: its property-name aliases are the identifiers typed reads
        // resolve, and PostgreSQL quoted identifiers do not fold case.
        var comparison = ctx.ExactProjectionAliases ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var needAliasForColumn = visitor.NeedAliasForColumn
            || (renameAware
                && visitor.ColumnName is not null
                && selExp.PropertyName is not null
                && !string.Equals(visitor.ColumnName, selExp.PropertyName, comparison))
            // A typed CTE declaration must expose a bare literal under its declared identifier: a
            // constant projects no column, so a recursive step or consumer cannot address the CTE's
            // output by name unless the declaration aliases it (otherwise the step inlines the literal
            // and renders an unaddressable `t1.1`). A column-valued projection already carries its name
            // in ColumnName / NeedAliasForColumn; only a literal has none.
            || (ctx.ExactProjectionAliases
                && renameAware
                && selExp.PropertyName is not null
                && selExp.Expression is not null
                && TypeFacts.UnwrapConvert(selExp.Expression) is ConstantExpression)
            // An unaliased computed scalar in a typed CTE declaration has no property name to compare
            // against, so the declaration must still alias it to its generated output identifier; the
            // consumer then references that identifier (see IsProjectionOutputReference).
            || (ctx.ExactProjectionAliases
                && renameAware
                && selExp.PropertyName is null
                && selExp.OutputName is not null)
            // A derived/CTE source reference names the source's declared output identifier. A typed CTE
            // declaration body must expose the projection member name instead, because that is what the
            // outer chain resolves (#350); the signal is declaration-only, so a final select list and a
            // legacy declaration keep their existing output names.
            || (ctx.ExactProjectionAliases
                && renameAware
                && visitor.DerivedColumnName is not null
                && selExp.PropertyName is not null
                && !string.Equals(visitor.DerivedColumnName, selExp.PropertyName, StringComparison.Ordinal));

        return (needAliasForColumn, column);
    }

    /// <summary>
    /// Quotes a possibly schema-qualified identifier (<c>schema.table</c>, <c>db.schema.table</c>) by
    /// quoting each dot-separated part separately, so a quoted qualified name stays a qualified name
    /// instead of becoming one identifier that contains dots.
    /// </summary>
    /// <remarks>
    /// An empty part is a meaningful multi-part name on SQL Server (<c>..table</c> means the current
    /// server, database and schema), so it is kept empty: quoting it would produce <c>[]</c>, which
    /// the server rejects with "An object or column name is missing or empty".
    /// </remarks>
    private static string QuoteQualifiedIdentifier(ISqlDialect dialect, string name)
    {
        if (name.IndexOf('.') < 0)
            return dialect.QuoteIdentifier(name);

        var parts = name.Split('.');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length != 0)
                parts[i] = dialect.QuoteIdentifier(parts[i]);
        }

        return string.Join('.', parts);
    }
}
