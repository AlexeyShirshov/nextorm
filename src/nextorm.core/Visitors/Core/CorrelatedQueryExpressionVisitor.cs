using Microsoft.Extensions.Logging;
using System.Linq.Expressions;
using System.Reflection;
namespace NextORM.Core;

/// <summary>
/// Collects the outer references of a correlated subquery.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "Static readonly reflection-metadata fields (ConcatMI, ...) are intentionally PascalCase as immutable lookup tables; IDE1006 is a suggestion and is not enforced by the build.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields", Justification = "Reflection is required to bind the private Any/Concat members into expression trees; there is no public API alternative, and the lookups are static and confined to this visitor.")]
public class CorrelatedQueryExpressionVisitor : ExpressionVisitor
{
    private readonly CancellationToken _cancellationToken;
    private readonly bool _forPrepare = false;
    private readonly IQueryMaterializer _dataProvider;
    private readonly ILogger? _logger;
    private readonly IQueryRegistry _queryProvider;
    private readonly Type? _entityType;

    //private readonly List<QueryCommand>? _refs;
    //private static MethodInfo ToCommandMI = typeof(EntityBuilder<>).GetMethod("ToCommand", BindingFlags.Public | BindingFlags.Instance)!;
    private static readonly MethodInfo ConcatMI = typeof(string).GetMethods(BindingFlags.Public | BindingFlags.Static).First(it => it.Name == nameof(string.Concat) && it.GetParameters().Length == 2);
    private static readonly PropertyInfo ReferencedQueriesPI = typeof(IQueryRegistry).GetProperty(nameof(IQueryRegistry.ReferencedQueries), BindingFlags.Public | BindingFlags.Instance)!;
    private static readonly PropertyInfo ItemPI = typeof(IReadOnlyList<QueryCommand>).GetProperty("Item")!;
    private static readonly PropertyInfo SQLPI = typeof(SqlFunctions).GetProperty(nameof(SqlFunctions.Sql))!;
    private static readonly MethodInfo CountBigMI = typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.count_big), [typeof(object[])])!;
    // #148-B R2.1: `SqlFunctions.Sql.inUntyped(column, QueryCommand)`, the child-key existence
    // predicate appended to a many-to-many correlation on the SQL providers.
    private static readonly MethodInfo InUntypedMI = typeof(CommonFunctions)
        .GetMethod(nameof(CommonFunctions.inUntyped), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    // #148-B D-R3-5: resolves the principal key that feeds a collection reached through a reference
    // prefix, walking the registered datasets at execution time.
    private static readonly MethodInfo ResolveReferencePrefixKeyMI = typeof(InMemoryNavigationChainEvaluator)
        .GetMethod(nameof(InMemoryNavigationChainEvaluator.ResolveReferencePrefixKey), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
    private Stack<ParameterExpression>? _outerParams;
    private ParameterExpression? _registryParameter;
    private ParameterExpression RegistryParameter => _registryParameter ??= Expression.Parameter(typeof(IQueryRegistry));
    // #148-B D6: while visiting an in-memory projection, an unlifted non-nullable scalar read through
    // a reference navigation is rejected (A7) unless a nullable lift or a coalesce compensates it.
    private int _compensated;

    /// <summary>
    /// True while the visitor prepares the command's projection: only there does the A7 guard apply,
    /// because a reference scalar used in a predicate is legitimately nullable (an absent principal
    /// makes the predicate false) rather than a materialization failure.
    /// </summary>
    internal bool ProjectionMode { get; set; }
    internal NavigationExpansion.Binding? Navigation { get; set; }

    internal bool IsInMemory => _forPrepare && _dataProvider is InMemoryDataContext;

    internal void EnterCompensation() => _compensated++;
    internal void ExitCompensation() => _compensated--;
    internal void EnterLambda(ParameterExpression parameter) => (_outerParams ??= []).Push(parameter);
    internal void ExitLambda() => _outerParams!.Pop();

    internal static MethodInfo StringConcat => ConcatMI;

    //private ParameterExpression? _p;

    /// <summary>
    /// Pushes <paramref name="parameter"/> as an outer parameter for the lifetime of the returned
    /// scope. A subquery translated while the scope is active may reference the parameter's members;
    /// they are registered as outer references of the command this visitor prepares. Used for the
    /// positions that are visited per projection argument / sorting item rather than as a whole lambda
    /// (the projection lambda parameter is never seen by <see cref="VisitLambda{T}"/> there).
    /// </summary>
    internal IDisposable PushOuter(ParameterExpression parameter)
    {
        (_outerParams ??= []).Push(parameter);
        return new OuterScope(this);
    }

    private sealed class OuterScope(CorrelatedQueryExpressionVisitor owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._outerParams!.Pop();
        }
    }

    /// <summary>
    /// Rewrites a member access of a currently-pushed outer parameter (for example the XML column a
    /// correlated <c>CROSS/OUTER APPLY</c> source is built from) into an <see cref="OuterRefMarker"/>
    /// registered on the command this visitor prepares. Used by
    /// <see cref="XmlNodesExpression.TryCreate"/> for the <c>xml.nodes()</c> rowset operand, whose
    /// rendered form is <c>alias.column</c>.
    /// </summary>
    internal Expression RewriteOuterReference(Expression expression)
        => new ReplaceConstantsExpressionVisitor(_outerParams, _queryProvider).Visit(expression);

    /// <summary>True when <paramref name="expression"/> references any parameter currently treated as outer.</summary>
    private bool ReferencesOuter(Expression expression)
    {
        var detector = new OuterReferenceDetector(_outerParams!);
        detector.Visit(expression);
        return detector.Found;
    }

    private sealed class OuterReferenceDetector(IEnumerable<ParameterExpression> outer) : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _outer = [.. outer];
        public bool Found { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (_outer.Contains(node))
                Found = true;

            return base.VisitParameter(node);
        }
    }

    /// <summary>
    /// Creates the visitor used while preparing a command: it rewrites correlated subqueries and
    /// registers their outer references on <paramref name="queryProvider"/>.
    /// </summary>
    /// <param name="dataProvider">The materializer used to execute non-prepared (Any) subqueries.</param>
    /// <param name="queryProvider">The registry the subqueries and outer references are registered on.</param>
    /// <param name="cancellationToken">The token passed to prepared subcommands.</param>
    /// <param name="logger">The optional logger for cache-miss diagnostics.</param>
    public CorrelatedQueryExpressionVisitor(IQueryMaterializer dataProvider, IQueryRegistry queryProvider, CancellationToken cancellationToken, ILogger? logger)
    {
        _dataProvider = dataProvider;
        _logger = logger;
        _cancellationToken = cancellationToken;
        _forPrepare = true;
        _queryProvider = queryProvider;
        //_refs = new();
    }

    /// <summary>
    /// Creates the visitor used to evaluate a subquery against a concrete entity type rather than to
    /// prepare a command.
    /// </summary>
    /// <param name="dataProvider">The materializer used to execute the subquery.</param>
    /// <param name="queryProvider">The registry the subquery is resolved against.</param>
    /// <param name="entityType">The entity type the resulting subquery lambda is parameterised on.</param>
    /// <param name="logger">The optional logger for cache-miss diagnostics.</param>
    public CorrelatedQueryExpressionVisitor(IQueryMaterializer dataProvider, IQueryRegistry queryProvider, Type entityType, ILogger? logger)
    {
        _dataProvider = dataProvider;
        _logger = logger;
        _queryProvider = queryProvider;
        _entityType = entityType;
        _forPrepare = false;
    }

    //public List<QueryCommand>? ReferencedQueries => _refs;

    // protected override Expression VisitConstant(ConstantExpression node)
    // {
    //     if (node.Value is QueryCommand cmd)
    //     {
    //         if (_dataProvider is not null)
    //         {

    //             // var key = new ExpressionKey(lambda);

    //             // if (!_dataProvider)


    //         }
    //         return base.VisitConstant(node);
    //     }
    /// <inheritdoc/>
    protected override Expression VisitMethodCall(MethodCallExpression node)
        => LowerCall(node) ?? base.VisitMethodCall(node);

    // Null means the operator is unchanged and the caller owns the child traversal.
    internal Expression? LowerCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(CommonFunctions)
            || node.Method.DeclaringType == typeof(ClickHouseFunctions))
        {
            if ((node.Method.Name == nameof(CommonFunctions.exists)
                || node.Method.Name == nameof(CommonFunctions.all)
                || node.Method.Name == nameof(CommonFunctions.any)
            )
                && node.Arguments is [Expression exp] && exp.Type.IsAssignableTo(typeof(QueryCommand)))
            {
                var oldRefCnt = _queryProvider.OuterReferences?.Count ?? 0;

                QueryCommand cmd = GetQueryCommand(exp);

                if (!_forPrepare)
                {
                    // Execute the existence test directly on this instance through the boxed row path:
                    // closing the generic Any helper from the runtime entity type and compiling a cached
                    // lambda needs dynamic code (and the compiled delegate captured whichever visitor
                    // instance won the cache race). AnyRow needs no runtime generic closure (see there).
                    return Expression.Constant(AnyRow(cmd));
                }
                else
                {
                    if (node.Method.Name == nameof(CommonFunctions.exists))
                        cmd.IgnoreColumns = true;

                    // Share the root registry before preparing (as PrepareAndRegister does): a nested
                    // subquery inside this command registers its referenced commands there, and the
                    // renderer resolves every ReferencedQueries index against the root. Without the
                    // link the nested index is relative to this command while the root resolves it to
                    // this command itself (#491: a nested @in/exists recursed until the stack overflowed).
                    cmd.OuterRegistry ??= _queryProvider;

                    if (!cmd.IsPrepared)
                    {
                        cmd.PrepareCommand(false, _cancellationToken);
                    }

                    var idx = _queryProvider!.AddCommand(cmd);

                    //Expression dfg = (IQueryRegistry queryProvider) => SqlFunctions.Sql.exists(queryProvider.ReferencedColumns[idx]);
                    //var replace = new ReplaceArgumentVisitor(0, (IQueryRegistry queryProvider) => queryProvider.ReferencedColumns[idx]);
                    //node.Arguments[0]=(Expression)(IQueryRegistry queryProvider) => queryProvider.ReferencedColumns[idx];
                    var p = RegistryParameter;
                    var lambda = Expression.Lambda(
                        Expression.Call(node.Object, node.Method,
                            Expression.Convert(
                                Expression.Property(
                                    Expression.Property(p, ReferencedQueriesPI)
                                    , ItemPI
                                    , Expression.Constant(idx)
                                )
                                , exp.Type
                            )
                        )
                        , p
                    );
                    return lambda;
                }
            }
            else if ((node.Method.Name == nameof(CommonFunctions.@in)
                || node.Method.Name == nameof(CommonFunctions.not_in)
                || node.Method.Name == nameof(CommonFunctions.inUntyped)
                || node.Method.Name == nameof(ClickHouseFunctions.global_in))
                && node.Arguments is [Expression propExp, Expression cmdExp]
                && (cmdExp.Type.IsAssignableTo(typeof(QueryCommand)) || InValues.IsQueryableSource(node)))
            {
                // The IQueryable<T> source overload is a server-side subquery exactly like the
                // QueryCommand overload: resolve it to its native command (rejecting non-native or
                // different-context queryables before any rows are read) and rewrite the call to the
                // QueryCommand overload over the registry, so every downstream translator sees the
                // established subquery form. A value-list (IEnumerable<T>) call never reaches here.
                var isQueryableSource = !cmdExp.Type.IsAssignableTo(typeof(QueryCommand)) && InValues.IsQueryableSource(node);
                QueryCommand cmd = isQueryableSource ? GetQueryableCommand(cmdExp) : GetQueryCommand(cmdExp);

                if (!_forPrepare)
                {
                    throw new NotImplementedException();
                }
                else
                {
                    // Share the root registry before preparing (as PrepareAndRegister does): an @in
                    // nested in this subquery's WHERE registers its operand there, and the renderer
                    // resolves every ReferencedQueries index against the root. Without the link the
                    // nested index is relative to this command while the root resolves it to this
                    // command itself (#491: nested @in recursed until the stack overflowed).
                    cmd.OuterRegistry ??= _queryProvider;

                    if (!cmd.IsPrepared)
                        cmd.PrepareCommand(false, _cancellationToken);

                    var idx = _queryProvider!.AddCommand(cmd);

                    //Expression dfg = (IQueryRegistry queryProvider) => SqlFunctions.Sql.exists(queryProvider.ReferencedColumns[idx]);
                    //var replace = new ReplaceArgumentVisitor(0, (IQueryRegistry queryProvider) => queryProvider.ReferencedColumns[idx]);
                    //node.Arguments[0]=(Expression)(IQueryRegistry queryProvider) => queryProvider.ReferencedColumns[idx];
                    var p = RegistryParameter;
                    var rewrittenMethod = node.Method;
                    var rewrittenType = cmdExp.Type;
                    if (isQueryableSource)
                    {
                        var elementType = node.Method.GetGenericArguments()[0];
                        rewrittenMethod = typeof(CommonFunctions).GetMethods()
                            .Single(m => m.Name == node.Method.Name && m.IsGenericMethodDefinition
                                && m.GetParameters().Length == 2
                                && m.GetParameters()[1].ParameterType.IsGenericType
                                && m.GetParameters()[1].ParameterType.GetGenericTypeDefinition() == typeof(QueryCommand<>))
                            .MakeGenericMethod(elementType);
                        // The resolved command's runtime type is the sealed QueryCommand<elementType>
                        // (returned by NativeQueryableSource.RequireCommand, or read back from the
                        // registry slot that same command occupies), so it names the closed type
                        // without MakeGenericType's dynamic-code requirement.
                        rewrittenType = cmd.GetType();
                    }

                    var lambda = Expression.Lambda<Func<IQueryRegistry, bool>>(
                        Expression.Call(node.Object, rewrittenMethod,
                            propExp,
                            Expression.Convert(
                                Expression.Property(
                                    Expression.Property(p, ReferencedQueriesPI)
                                    , ItemPI
                                    , Expression.Constant(idx)
                                )
                            , rewrittenType
                            )
                        )
                        , p
                    );

                    return lambda;
                }
            }

            // Window ordering markers wrap expressions that can contain scalar subqueries.
            if (node.Method.DeclaringType == typeof(CommonFunctions)
                && node.Method.Name is nameof(CommonFunctions.asc) or nameof(CommonFunctions.desc))
                return base.VisitMethodCall(node);

            // Aggregate functions wrap the selector body produced by AggregateTerminalRewriter
            // (sum/min/max/avg/... over the selector). That body can itself contain a nested
            // aggregate terminal (for example a correlated Count inside a Sum selector), which
            // must be rewritten to a scalar subquery while preparing this command; leaving the
            // call unvisited would hand the raw terminal to the SQL translator, which inlines
            // its predicate into the aggregate instead of rendering the nested count.
            if (_forPrepare
                && node.Method.DeclaringType == typeof(CommonFunctions)
                && node.Arguments.Count == 1
                && node.Method.Name is nameof(CommonFunctions.sum)
                    or nameof(CommonFunctions.min)
                    or nameof(CommonFunctions.max)
                    or nameof(CommonFunctions.avg)
                    or nameof(CommonFunctions.stdev)
                    or nameof(CommonFunctions.stdevp)
                    or nameof(CommonFunctions.var)
                    or nameof(CommonFunctions.varp)
                    or nameof(CommonFunctions.count)
                    or nameof(CommonFunctions.count_big)
                )
                return base.VisitMethodCall(node);

            return node;
        }
        else if (TryLowerCollectionTerminalCall(node, out var collectionResult))
        {
            return collectionResult;
        }
        else if (GetEntityBuilderReceiver(node) is { } builderReceiver)
        {
            // D4: the AsEntityBuilder adapter resolves a declared navigation receiver; it must be handled
            // before the generic builder terminals, which would otherwise try to compile (and execute) the
            // adapter body and throw outside the query expression.
            if (TryGetAdapterNavigation(builderReceiver, out var adapterPath))
                return LowerAdapterTerminal(node.Method.Name, adapterPath, node);

            if (IsAggregateTerminal(node.Method.Name))
                return ReplaceAggregateTerminal(node, builderReceiver);

            // A non-aggregate builder terminal (Any/First/Single) whose receiver references a current
            // outer parameter - directly or through a navigation-join alias the enclosing command
            // injected - must be built while those members are rewritten to markers; compiling the raw
            // receiver would leave the parameter free. Route it through GetQueryCommand, which applies
            // the same outer-reference rewrite as the aggregate terminals.
            if (_forPrepare && IsCorrelatedWithEnclosing(builderReceiver))
            {
                var outerCmd = GetQueryCommand(builderReceiver);
                return ReplaceQueryCommand(node, outerCmd);
            }

            // A captured builder belongs to this invocation. Share its accessor, not a compiled
            // call that always reads the first expression's receiver.
            var cmd = (QueryCommand)ValueExpressionAccessor.Evaluate(AsCommandExpression(builderReceiver), _queryProvider, _logger, subquery: true)!;
            return ReplaceQueryCommand(node, cmd);
        }
        else if (node.Object is { } receiver && receiver.Type.IsAssignableTo(typeof(QueryCommand)))
        {
            // A correlated scalar subquery: the inner query references a member of an outer parameter
            // (the immediate one, or - at correlation depth greater than one - a marker an ancestor
            // scope already resolved). Route it through GetQueryCommand so the outer member is replaced
            // with an OuterRefMarker and registered on the root command; the non-correlated closure path
            // below would either leave the outer parameter free and fail at Compile(), or rewrite the
            // marker's index constant as a closure value and corrupt the marker.
            if (_forPrepare && (IsCorrelatedWithEnclosing(receiver) || ContainsOuterRefMarker(receiver)))
            {
                var outerCmd = GetQueryCommand(receiver);
                return ReplaceQueryCommand(node, outerCmd);
            }

            var tv = new TypeExpressionVisitor<ParameterExpression, ConstantExpression>();
            tv.Visit(receiver);
            if (tv.Has2)
            {
                var cmd = (QueryCommand)ValueExpressionAccessor.Evaluate(receiver, _queryProvider, _logger, subquery: true)!;
                return ReplaceQueryCommand(node, cmd);
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the <see cref="EntityBuilder{TEntity}"/> a method call is invoked on, whether the
    /// terminal is still an instance method (<paramref name="node"/>.<c>Object</c>) or an extension
    /// method (the receiver is the first argument).
    /// </summary>
    private static Expression? GetEntityBuilderReceiver(MethodCallExpression node) => node.Object switch
    {
        { Type.IsGenericType: true } instance when IsEntityBuilder(instance.Type) => instance,
        null when node.Arguments.Count > 0 && node.Arguments[0].Type.IsGenericType && IsEntityBuilder(node.Arguments[0].Type) => node.Arguments[0],
        _ => null
    };

    private static bool IsEntityBuilder(Type type) => type.GetGenericTypeDefinition().IsAssignableTo(typeof(EntityBuilder<>));

    /// <summary>
    /// True when <paramref name="expression"/> is a correlated scalar subquery whose terminal is a
    /// <c>*OrDefault</c> method. The SQL is identical to the non-<c>OrDefault</c> terminal, so this is
    /// how the projection learns that a NULL result must become <c>default</c> instead of throwing.
    /// </summary>
    internal static bool IsOrDefaultScalar(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
            expression = unary.Operand;

        return expression is MethodCallExpression call
            && call.Method.Name.EndsWith("OrDefault", StringComparison.Ordinal)
            && call.Object?.Type.IsAssignableTo(typeof(QueryCommand)) == true;
    }

    /// <summary>
    /// True for the <see cref="EntityBuilder{TEntity}"/> terminal methods that execute an aggregate
    /// immediately. Inside a subquery they are rewritten to the equivalent aggregate projection (see
    /// <see cref="ReplaceAggregateTerminal"/>) instead of being executed as a separate query.
    /// </summary>
    private static bool IsAggregateTerminal(string methodName) => methodName switch
    {
        nameof(EntityBuilderExtensions.Count) => true,
        nameof(EntityBuilderExtensions.LongCount) => true,
        nameof(EntityBuilderExtensions.Min) => true,
        nameof(EntityBuilderExtensions.Max) => true,
        nameof(EntityBuilderExtensions.Avg) => true,
        nameof(EntityBuilderExtensions.Sum) => true,
        nameof(EntityBuilderExtensions.Stdev) => true,
        nameof(EntityBuilderExtensions.Stdevp) => true,
        nameof(EntityBuilderExtensions.Var) => true,
        nameof(EntityBuilderExtensions.Varp) => true,
        _ => false
    };

    /// <summary>
    /// Rewrites an aggregate terminal used inside a subquery (<c>inner.Where(...).Count()</c>) into
    /// the equivalent scalar subquery and reads it back with the single-row <c>First</c> terminal, so
    /// the query renders as <c>(select count(*)/sum(...) from ...)</c> instead of being rejected.
    /// </summary>
    private Expression ReplaceAggregateTerminal(MethodCallExpression node, Expression builderReceiver)
    {
        var selectCall = AggregateTerminalRewriter.Rewrite(node, builderReceiver);
        var cmd = GetQueryCommand(selectCall);

        // The aggregate terminal reads one scalar, which is exactly the Limit-1 shape the First()
        // terminal used to add. Building that terminal needed the closed QueryCommand<TResult> type and
        // its First method through reflection - metadata a trimmed/native image drops - so the shape is
        // applied to the command directly instead. #303: the placeholder is re-typed to the aggregate's
        // result type so `Sum(...) > 6` still binds a numeric operator.
        cmd.OuterRegistry ??= _queryProvider;
        cmd.Paging.Limit = 1;
        cmd.DefaultOnEmpty = false;

        PrepareAndRegister(cmd, out var idx);
        return TypedScalarPlaceholder(idx, cmd.ResultType ?? typeof(object));
    }

    /// <summary>
    /// D4: lowers the <c>Count</c> property of a declared collection navigation to a correlated scalar
    /// count (same command as the <c>Count()</c> terminal), preserving the checked Int32 narrowing.
    /// </summary>
    protected override Expression VisitMember(MemberExpression node)
        => LowerMember(node) ?? base.VisitMember(node);

    internal Expression? LowerMember(MemberExpression node)
    {
        if (_forPrepare
            && node.Member.Name == "Count"
            && node.Expression is { } receiver
            && TryResolveCollectionNavigation(receiver, out var path))
        {
            var (sourceType, condition, childFilter) = BuildCollectionCorrelation(path);
            return LowerCollectionCount(sourceType, condition, wide: true, childFilter);
        }

        // #148-B D6: in memory a declared reference scalar (or a scalar member reached through it) is
        // lowered to a metadata-based correlated scalar, replacing the raw CLR-graph read.
        if (TryLowerReferenceScalar(node, out var referenceScalar))
            return referenceScalar;

        // The in-memory provider must not fall back to the CLR navigation graph (A10): a collection
        // navigation that is not one of the supported terminals/count-property/adapter is rejected.
        if (IsInMemory
            && TryResolveCollectionNavigation(node, out var collectionPath))
        {
            throw new NotSupportedException(
                $"The collection navigation '{collectionPath.FinalHop!.Navigation.Name}' is supported only through " +
                "parameterless Any()/Count()/LongCount(), the Count property or an AsEntityBuilder adapter; " +
                "direct collection access and LINQ composition are not supported by the in-memory provider.");
        }

        return null;
    }

    /// <summary>
    /// D4: recognises a parameterless <see cref="Enumerable.Any{T}(IEnumerable{T})"/> /
    /// <see cref="Enumerable.Count{T}(IEnumerable{T})"/> /
    /// <see cref="Enumerable.LongCount{T}(IEnumerable{T})"/> whose receiver is a declared collection
    /// navigation rooted at a current outer parameter, and lowers it to a correlated subquery.
    /// </summary>
    private bool TryLowerCollectionTerminalCall(MethodCallExpression node, out Expression result)
    {
        result = null!;

        if (!_forPrepare
            || node.Method.DeclaringType != typeof(Enumerable)
            || node.Method.Name is not ("Any" or "Count" or "LongCount")
            || node.Arguments is not [Expression receiver]
            || !TryResolveCollectionNavigation(receiver, out var path))
            return false;

        result = LowerCollectionTerminal(node.Method.Name, path, node);
        return true;
    }

    /// <summary>
    /// D4/D-R3-6: recognises the <c>AsEntityBuilder&lt;T&gt;</c> adapter whose receiver is a declared
    /// navigation and resolves that navigation. Returns <see langword="false"/> when the receiver is not
    /// the adapter (for example a composed builder), leaving the generic terminal path in place; throws
    /// when the receiver is the adapter but not a declared navigation.
    /// </summary>
    private bool TryGetAdapterNavigation(Expression builderReceiver, out ResolvedNavigationPath path)
    {
        path = null!;
        if (TypeFacts.UnwrapConvert(builderReceiver) is not MethodCallExpression call
            || call.Method.DeclaringType != typeof(EntityBuilderExtensions)
            || call.Method.Name != nameof(EntityBuilderExtensions.AsEntityBuilder)
            || call.Arguments is not [Expression navigation])
            return false;

        if (TryResolveNavigation(navigation, out path))
            return true;

        throw new NotSupportedException(
            "AsEntityBuilder is only supported on a declared navigation inside a query expression.");
    }

    /// <summary>
    /// D-R3-6: lowers a terminal of an <c>AsEntityBuilder</c> adapter. A collection receiver keeps the
    /// existing correlated collection lowering; a reference receiver (the <c>object?</c> overload) is
    /// lowered with reference semantics — presence plus chain/null behaviour — never reinterpreted as a
    /// collection.
    /// </summary>
    private Expression LowerAdapterTerminal(string methodName, ResolvedNavigationPath path, MethodCallExpression node)
    {
        if (path.FinalHop is { IsCollection: true })
            return LowerCollectionTerminal(methodName, path, node);

        if (!IsInMemory)
            throw new NotSupportedException(
                "AsEntityBuilder on a reference navigation is not supported; only the collection form is supported.");

        return methodName switch
        {
            "Any" => BuildReferenceExists(path),
            "Count" => Expression.Convert(BuildReferenceExists(path), typeof(int)),
            "LongCount" => Expression.Convert(BuildReferenceExists(path), typeof(long)),
            _ => throw new NotSupportedException(
                $"The reference AsEntityBuilder adapter does not support the terminal '{methodName}'; " +
                "only Any/Count/LongCount are supported."),
        };
    }

    private Expression LowerCollectionTerminal(string methodName, ResolvedNavigationPath path, MethodCallExpression node)
    {
        if (methodName is not ("Any" or "Count" or "LongCount"))
            throw new NotSupportedException(
                $"The navigation terminal '{methodName}' is not supported; only parameterless Any/Count/LongCount and the Count property are supported.");

        var (sourceType, condition, childFilter) = BuildCollectionCorrelation(path);

        if (methodName == "Any")
        {
            var anyCommand = ((IDataContext)_dataProvider).CreateCommand(sourceType, new QueryDefinition
            {
                SrcType = sourceType,
                Condition = condition,
                Logger = _logger,
            });
            anyCommand.IgnoreColumns = true;
            anyCommand.JunctionChildFilter = childFilter;
            return ReplaceQueryCommand(node, anyCommand);
        }

        var wide = methodName == "Count";
        return LowerCollectionCount(sourceType, condition, wide, childFilter);
    }

    /// <summary>
    /// #148-B r3 A3′: lowers a collection count to the wide (64-bit) backing scalar plus a separate
    /// CLR checked Int32 narrowing for the <c>Count</c>/property-<c>Count</c> forms. The backing
    /// subquery/typed scalar is always <see cref="long"/> (no in-database int cast); the checked
    /// conversion is applied outside it, so a SQL predicate/boolean/arithmetic stays exact at 64-bit
    /// while a materialized <see cref="int"/> narrows with a uniform <see cref="OverflowException"/>.
    /// <c>LongCount</c> gets no wrapper. The same shape is used by SQL and in-memory; only the SQL
    /// renderer suppresses the (outer, CLR-only) int cast for this provenance.
    /// </summary>
    private Expression LowerCollectionCount(Type sourceType, LambdaExpression condition, bool wide, JunctionChildFilter? childFilter)
    {
        var countCommand = BuildCollectionCountCommand(sourceType, condition, childFilter);
        var typed = RegisterScalarTyped(countCommand, typeof(long));
        return wide ? WideCountNarrowing.ForCount(typed) : typed;
    }

    /// <summary>
    /// Resolves <paramref name="receiver"/> as a declared navigation member chain rooted at one of the
    /// currently pushed outer parameters. Returns <see langword="false"/> for a captured receiver or a
    /// non-navigation chain, so those keep their existing translation.
    /// </summary>
    private bool TryResolveCollectionNavigation(Expression receiver, out ResolvedNavigationPath path)
    {
        if (!TryResolveNavigation(receiver, out path))
            return false;

        if (path.FinalHop is not { IsCollection: true })
        {
            path = null!;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves <paramref name="receiver"/> as a declared navigation member chain rooted at one of the
    /// currently pushed outer parameters, whether the final relation is a reference or a collection.
    /// Returns <see langword="false"/> for a captured receiver or a non-navigation chain.
    /// </summary>
    private bool TryResolveNavigation(Expression receiver, out ResolvedNavigationPath path)
    {
        path = null!;

        var expression = TypeFacts.UnwrapConvert(receiver);
        if (expression is not MemberExpression)
            return false;

        Expression? current = expression;
        while (current is MemberExpression { Expression: { } inner })
            current = inner;

        if (current is not ParameterExpression root)
            return false;

        var bound = IsNavigationRoot(root);

        var ok = NavigationExpansion.TryResolvePath(expression, root, _queryProvider!, out var resolved);
        if (!bound || !ok || resolved is null)
            return false;

        path = resolved;
        EnsureInMemorySingleColumnPath(resolved);
        EnsureRegisteredSource(resolved);
        return true;
    }

    /// <summary>
    /// #148-B D-R3-5-SQL: a resolved navigation is rooted either at a current outer parameter or at a
    /// navigation-join alias injected by <see cref="NavigationExpansion"/> on the command being prepared
    /// (a collection reached through a reference prefix roots at that prefix's joined alias).
    /// </summary>
    private bool IsNavigationRoot(ParameterExpression root)
    {
        if (_outerParams is not null)
        {
            foreach (var parameter in _outerParams)
            {
                if (ReferenceEquals(parameter, root))
                    return true;
            }
        }

        if (_queryProvider is QueryCommand command && command.NavigationPaths is { Count: > 0 } paths)
        {
            foreach (var parameter in paths.Keys)
            {
                if (ReferenceEquals(parameter, root))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// #148-B R2.5 / A10: a declared navigation is resolved from the process-wide metadata even when
    /// the related type was never materialized in this context. The SQL provider diagnoses that as a
    /// missing table before rendering; the in-memory provider must not silently treat the dataset as
    /// empty (a CLR-graph fallback), so it reports the same missing-source diagnostic at preparation.
    /// </summary>
    private void EnsureRegisteredSource(ResolvedNavigationPath path)
    {
        if (!IsInMemory)
            return;

        for (var i = 0; i < path.Hops.Count; i++)
        {
            var hop = path.Hops[i];
            EnsureRegisteredSource(hop.RelatedType, hop.Navigation.Name);
            if (hop.JunctionType is { } junction)
                EnsureRegisteredSource(junction, hop.Navigation.Name);
        }
    }

    private static void EnsureRegisteredSource(Type entityType, string navigationName)
    {
        if (DataContextCache.Metadata.TryGetValue(entityType, out var metadata)
            && !string.IsNullOrEmpty(metadata.TableName))
            return;

        throw new BuildSqlCommandException(
            $"Table name is not registered for type {entityType}. Materialize the entity first " +
            $"(for example with From<{entityType.Name}>()) so its metadata is registered. " +
            $"Required by the implicit navigation '{navigationName}'.");
    }

    /// <summary>
    /// Builds the correlated source type and predicate for a declared collection path: one-to-many
    /// correlates the child's foreign key to the parent's principal key; many-to-many correlates the
    /// junction's parent foreign key and restricts the relation to the junction rows whose mapped child
    /// exists (duplicate junction rows are preserved; no implicit DISTINCT, no child join). A direct
    /// single-hop collection and — for the in-memory provider — a collection reached through a reference
    /// prefix (D-R3-5: an absent prefix yields a NULL key and hence an empty collection) are supported.
    /// </summary>
    private (Type SourceType, LambdaExpression Condition, JunctionChildFilter? ChildFilter) BuildCollectionCorrelation(ResolvedNavigationPath path)
    {
        var hop = path.FinalHop
            ?? throw new NotSupportedException("A collection navigation path without a final hop is not supported.");

        if (!hop.IsCollection)
            throw new NotSupportedException(
                "Only a declared collection navigation is supported by the correlated collection lowering.");

        if (path.RootBinding.Anchor is not ParameterExpression outerParam)
            throw new NotSupportedException("The collection navigation must be rooted at a query source parameter.");

        Type sourceType;
        ResolvedNavigationLeg leg;

        if (hop.IsManyToMany)
        {
            sourceType = hop.JunctionType
                ?? throw new NotSupportedException($"The many-to-many navigation '{hop.Navigation.Name}' has no junction type.");
            leg = hop.SecondaryLeg
                ?? throw new NotSupportedException($"The many-to-many navigation '{hop.Navigation.Name}' has no parent junction leg.");
        }
        else
        {
            sourceType = hop.RelatedType;
            leg = hop.PrimaryLeg;
        }

        // AC251-18: the declaration/metadata model is provider-neutral, but the in-memory provider keeps
        // its pre-composite divergence. A composite leg is refused here, on the in-memory path, exactly
        // as the former single-column-only resolution refused it — never matched component-wise, and
        // never rejected at metadata resolution.
        EnsureInMemorySingleColumnKey(hop);

        // One outer key per ordered component: a direct hop reads the principal keys off the query source;
        // an in-memory reference prefix resolves the final principal key at execution time.
        Expression[] outerKeys;
        if (path.Hops.Count == 1)
        {
            outerKeys = new Expression[leg.PrincipalKeys.Count];
            for (var component = 0; component < outerKeys.Length; component++)
                outerKeys[component] = Expression.Property(outerParam, leg.PrincipalKeys[component].PropertyInfo);
        }
        else if (IsInMemory)
        {
            // #148-B D-R3-5: the collection is keyed by the final principal of the reference prefix. The
            // prefix is walked through the registered datasets (never the CLR graph); when any hop is
            // absent the key is NULL, so an absent intermediate reference cannot match a default-valued
            // foreign key.
            outerKeys = [BuildReferencePrefixKey(path, outerParam, leg)];
        }
        else
        {
            throw new NotSupportedException(
                "Only a direct declared collection navigation (a single hop from the query source) is supported.");
        }

        var navigation = Expression.Parameter(sourceType, "navigation");

        // One equality per ordered component, ANDed in declaration order; a single-column relationship
        // produces exactly the one equality (and one outer reference) it produced before.
        Expression? body = null;
        for (var component = 0; component < outerKeys.Length; component++)
        {
            var outerKey = outerKeys[component];
            var foreignKey = Expression.Property(navigation, leg.ForeignKeys[component].PropertyInfo);

            var marker = OuterReference.Create(_queryProvider!, outerKey);

            var (left, right) = AlignNavigationKeys(foreignKey, marker);
            var parentEquality = Expression.Equal(left, right);
            body = body is null ? parentEquality : Expression.AndAlso(body, parentEquality);
        }

        JunctionChildFilter? childFilter = null;

        if (hop.IsManyToMany)
        {
            // #148-B R2.1: a many-to-many occurrence is a junction row whose mapped child exists. The
            // child leg is PrimaryLeg (junction child FK -> child principal key); the parent leg above is
            // SecondaryLeg. Every ordered child-key component takes part in the existence test.
            var childForeignKeys = hop.PrimaryLeg.ForeignKeys;
            var childKeys = hop.PrimaryLeg.PrincipalKeys;

            if (IsInMemory)
            {
                // The in-memory provider cannot nest a child-key subquery in a correlated subcommand's
                // condition, so the existence test is applied as a source filter on the junction
                // (InMemoryQueryBuilder.CreateEnumerator). Junction multiplicity is still preserved.
                childFilter = new JunctionChildFilter(
                    hop.RelatedType,
                    childForeignKeys[0].PropertyInfo,
                    childKeys[0].PropertyInfo);
            }
            else
            {
                body = Expression.AndAlso(body!, BuildJunctionChildExistence(navigation, hop.RelatedType, childForeignKeys, childKeys));
            }
        }

        // Retained at this place (Step 5): the condition delegate Func<sourceType, bool> is built
        // from a runtime Type and cannot be named statically. An object-parameter Func<object,bool>
        // variant was counterproven in the Step 5 inner loop (s05-exp-e1-core-nav.log rc=2, 9
        // in-memory navigation failures): the prepared condition stays Func<object,bool>, so the
        // in-memory condition path (which recognises only Expression<Func<TEntity,bool>>) drops the
        // correlation predicate and counts/exists ignore the outer key.
        return (sourceType, Expression.Lambda(body!, navigation), childFilter);
    }

    /// <summary>
    /// #148-B D-R3-5: builds a nullable outer-key expression for a collection reached through a reference
    /// prefix. The prefix hops are walked against the registered datasets at execution time (never the
    /// CLR navigation graph); the value is the final principal's principal key, or <see langword="null"/>
    /// when any prefix hop is absent. The nullable type is what keeps an absent reference from matching a
    /// default-valued foreign key. AC251-18: every prefix hop and the collection leg must be single-column,
    /// so the pre-composite in-memory shape is preserved.
    /// </summary>
    // Only reached under IsInMemory (the multi-hop reference-prefix arm); the integration suite
    // never constructs InMemoryDataContext, so the gate cannot execute it.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private Expression BuildReferencePrefixKey(ResolvedNavigationPath path, ParameterExpression outerParam, ResolvedNavigationLeg collectionLeg)
    {
        var hops = path.Hops;
        var prefixCount = hops.Count - 1;
        var chainHops = new InMemoryNavigationChainHop[prefixCount];

        for (var i = 0; i < prefixCount; i++)
        {
            var hop = hops[i];
            if (hop.IsCollection || hop.IsManyToMany)
                throw new NotSupportedException(
                    $"The navigation '{hop.DeclaringType.Name}.{hop.Navigation.Name}' is a collection; " +
                    "only a reference prefix before a collection is supported.");

            EnsureInMemorySingleColumnKey(hop);

            chainHops[i] = new InMemoryNavigationChainHop
            {
                EntityType = hop.RelatedType,
                MatchKey = ResolveHopMatchKey(hop).PropertyInfo,
                NextOuterKey = i < prefixCount - 1 ? ResolveHopOuterKey(hops[i + 1]).PropertyInfo : null,
            };
        }

        var firstOuterKey = ResolveHopOuterKey(hops[0]).PropertyInfo;
        var finalKey = collectionLeg.PrincipalKeys[0].PropertyInfo;
        var keyType = finalKey.PropertyType;
        var nullableType = keyType.IsValueType && Nullable.GetUnderlyingType(keyType) is null
            ? typeof(Nullable<>).MakeGenericType(keyType)
            : keyType;

        var resolution = Expression.Call(
            ResolveReferencePrefixKeyMI,
            Expression.Constant((InMemoryDataContext)_dataProvider),
            Expression.Constant(chainHops),
            Expression.Constant(firstOuterKey),
            Expression.Constant(finalKey),
            Expression.Convert(outerParam, typeof(object)));

        return Expression.Convert(resolution, nullableType);
    }

    /// <summary>
    /// AC251-18: refuses a composite navigation on the in-memory path at the point the former
    /// single-column-only resolution refused it — after the path is resolved from the (provider-neutral,
    /// unchanged) metadata and before any provider source diagnostic. The refusal is not a metadata-time or
    /// provider-neutral rejection: a SQL query over the same metadata proceeds with every component.
    /// </summary>
    private void EnsureInMemorySingleColumnPath(ResolvedNavigationPath path)
    {
        if (!IsInMemory)
            return;

        for (var i = 0; i < path.Hops.Count; i++)
            EnsureInMemorySingleColumnKey(path.Hops[i]);
    }

    /// <summary>
    /// AC251-18: the declaration/metadata model is provider-neutral, but the in-memory provider keeps its
    /// pre-composite divergence. A navigation whose relationship leg carries more than one key component is
    /// refused on the in-memory path with the same typed contract the former single-column-only resolution
    /// used; the refusal never happens at (provider-neutral) metadata resolution and no component-wise
    /// in-memory matching is introduced.
    /// </summary>
    private void EnsureInMemorySingleColumnKey(ResolvedNavigationHop hop)
    {
        if (!IsInMemory)
            return;

        if (hop.IsManyToMany)
        {
            if (hop.PrimaryLeg.Arity != 1 || hop.SecondaryLeg?.Arity != 1)
                throw new NotSupportedException(
                    $"The many-to-many relationship '{hop.DeclaringType.Name}.{hop.Navigation.Name}' has a composite junction key; " +
                    "only single-column junction keys are supported.");

            return;
        }

        if (hop.PrimaryLeg.Arity != 1)
            throw new NotSupportedException(
                $"The relationship '{hop.DeclaringType.Name}.{hop.Navigation.Name}' has a composite key; " +
                "only single-column relationship keys are supported.");
    }

    /// <summary>
    /// #148-B R2.1: builds <c>junction.child_fk in (select child.pk from child)</c>, the mapped-child
    /// existence predicate appended to a many-to-many correlation on the SQL providers. The subquery is
    /// non-correlated and selects only the child key, so it neither joins the child relation into the
    /// count (no fan-out) nor deduplicates the junction rows.
    /// </summary>
    private Expression BuildJunctionChildExistence(
        Expression navigation,
        Type childType,
        IReadOnlyList<IPropertyMetadata> childForeignKeys,
        IReadOnlyList<IPropertyMetadata> childKeys)
    {
        // One child-key subquery per ordered component, ANDed in declaration order; a single-column
        // junction produces exactly the one subquery it produced before.
        Expression? body = null;
        for (var component = 0; component < childKeys.Count; component++)
        {
            var childKey = childKeys[component].PropertyInfo;
            var childForeignKey = childForeignKeys[component].PropertyInfo;
            var childKeyType = childKey.PropertyType;
            var childParameter = Expression.Parameter(childType, "child");
            var declaredParameter = Expression.Parameter(typeof(object), "child");
            var childCommand = new QueryCommand((IDataContext)_dataProvider, new QueryDefinition
            {
                // Step 5 corrective: the declared delegate parameter is the statically named
                // object parameter, while the body member receiver remains the childType-typed
                // parameter, so SQL column resolution (which binds the alias by the receiver
                // parameter's type) renders byte-identical SQL. This command is SQL-only (the
                // in-memory many-to-many path uses JunctionChildFilter and never builds it);
                // the object-rooted variant (receiver = Convert(objectParam, childType)) was
                // counterproven in the Step 5 inner loop (s05-exp-e2-sqlite-m2m.log rc=2: alias
                // qualification lost, 2 T251 failures).
                Exp = Expression.Lambda<Func<object, object?>>(
                    Expression.Convert(Expression.Property(childParameter, childKey), typeof(object)),
                    declaredParameter),
                SrcType = childType,
                Logger = _logger,
            }, childKeyType);

            var exists = Expression.Call(
                Expression.Property(null, SQLPI),
                InUntypedMI,
                Expression.Convert(Expression.Property(navigation, childForeignKey), typeof(object)),
                Expression.Constant(childCommand, typeof(QueryCommand)));

            body = body is null ? exists : Expression.AndAlso(body, exists);
        }

        return body!;
    }

    /// <summary>
    /// Aligns the two key operands to a common type (unifying a nullable key with its non-nullable
    /// counterpart) so the correlation predicate is well-typed.
    /// </summary>
    private static (Expression Left, Expression Right) AlignNavigationKeys(Expression foreignKey, Expression marker)
    {
        if (foreignKey.Type == marker.Type)
            return (foreignKey, marker);

        var foreignUnderlying = Nullable.GetUnderlyingType(foreignKey.Type);
        var markerUnderlying = Nullable.GetUnderlyingType(marker.Type);

        Type common;
        if (foreignUnderlying is not null && (markerUnderlying ?? marker.Type) == foreignUnderlying)
            common = foreignKey.Type;
        else if (markerUnderlying is not null && (foreignUnderlying ?? foreignKey.Type) == markerUnderlying)
            common = marker.Type;
        else if (foreignKey.Type.IsAssignableFrom(marker.Type))
            common = foreignKey.Type;
        else
            common = marker.Type;

        var left = foreignKey.Type == common ? foreignKey : Expression.Convert(foreignKey, common);
        var right = marker.Type == common ? marker : Expression.Convert(marker, common);
        return (left, right);
    }

    /// <summary>
    /// #148-B r3 A3′: builds the correlated 64-bit count command for a collection navigation. The
    /// projection is always the raw <c>count_big(*)</c> scalar and the result type is always
    /// <see cref="long"/> — the command itself carries no Int32 narrowing/cast. The command is tagged
    /// <see cref="QueryCommand.IsWideNavigationCount"/> so the renderer can recognise the outer checked
    /// conversion as navigation-count-derived (provenance) and the preparer can tag the materialized
    /// Int32 column. <c>Count()</c>/property <c>Count</c> apply the checked narrowing on the registered
    /// long scalar; <c>LongCount()</c> uses it directly.
    /// </summary>
    private QueryCommand BuildCollectionCountCommand(Type sourceType, LambdaExpression condition, JunctionChildFilter? childFilter = null)
    {
        // The empty params array is a compile-time constant (count(*) over every row):
        // Expression.Constant carries it directly, so no NewArrayInit node is built at run time.
        // The count-shape consumers (NormSqlTranslator, the in-memory grouping fold and
        // SourceDataContext.IsCount) accept this constant shape alongside the NewArrayInit shape
        // (AggregateTerminalRewriter precedent). The projection delegate is named statically as
        // Func<object,long>: the count_big(*) body references no parameter, and the command's
        // SrcType (below) carries the source entity type, so the object-typed projection
        // parameter changes no binding. The condition keeps its source-typed parameter.
        var body = Expression.Call(CommonFunctions.SQLExpression, CountBigMI, Expression.Constant(Array.Empty<object>(), typeof(object[])));
        var scalar = WideCountNarrowing.ForLongCount(body);
        var projection = Expression.Lambda<Func<object, long>>(scalar, Expression.Parameter(typeof(object), condition.Parameters[0].Name));

        var command = ((IDataContext)_dataProvider).CreateCommand(typeof(long), new QueryDefinition
        {
            Exp = projection,
            SrcType = sourceType,
            Condition = condition,
            Logger = _logger,
        });
        command.JunctionChildFilter = childFilter;
        command.IsWideNavigationCount = true;
        return command;
    }

    /// <summary>
    /// #148-B r3 A3′: true when <paramref name="expression"/> contains the checked Int32 narrowing of a
    /// wide navigation count — a <c>Convert/ConvertChecked</c> to <see cref="int"/> whose operand is a
    /// registry placeholder whose referenced command is tagged <see cref="QueryCommand.IsWideNavigationCount"/>.
    /// This is provenance (the wide-count origin), not the node shape, so an ordinary checked numeric
    /// conversion or an ordinary int column is never matched.
    /// </summary>
    internal static bool ContainsNavigationCountNarrowing(Expression? expression, IQueryRegistry registry)
    {
        if (expression is null)
            return false;

        // D4: an absent or empty registry can never hold a wide-count candidate, so skip the probe
        // (and its visitor allocation) entirely. A non-empty registry is always probed; the probe
        // filters by index and the IsWideNavigationCount tag.
        if (registry.ReferencedQueries is not { Count: > 0 })
            return false;

        var probe = new NavigationCountNarrowingProbe(registry);
        probe.Visit(expression);
        return probe.Found;
    }

    /// <summary>
    /// Walks an expression tree looking for the navigation-count checked narrowing. Used by the query
    /// preparer to tag a materialized Int32 column that derives from a wide count.
    /// </summary>
    private sealed class NavigationCountNarrowingProbe(IQueryRegistry registry) : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            if (!Found
                && node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                && node.Type == typeof(int)
                && TryGetWideCountCommand(node.Operand, registry, out _))
            {
                Found = true;
                return node;
            }

            return base.VisitUnary(node);
        }
    }

    /// <summary>
    /// Unwraps the conversions around a scalar placeholder and returns the referenced command when it is
    /// the tagged wide navigation count. Shared by the SQL renderer's cast suppression and the preparer's
    /// materialization tagging, so both use exactly the same provenance test.
    /// </summary>
    internal static bool TryGetWideCountCommand(Expression expression, IQueryRegistry registry, out QueryCommand? command)
    {
        command = null;

        var current = expression;
        while (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion)
            current = conversion.Operand;

        if (current is IndexExpression { Arguments: [ConstantExpression { Value: int idx }] }
            && idx >= 0 && idx < registry.ReferencedQueries.Count
            && registry.ReferencedQueries[idx] is { IsWideNavigationCount: true } countCommand)
        {
            command = countCommand;
            return true;
        }

        return false;
    }

    /// <summary>
    /// #148-B D6/R2.3: lowers a declared reference value in memory — a scalar member reached through
    /// one or more reference hops, or the whole reference itself. The longest declared navigation prefix
    /// is resolved through the shared metadata resolver; the remaining members are read off the related
    /// principal (or, for a chain, off the final principal of the metadata walk). A value type is read as
    /// nullable so an absent principal is a default/false rather than an exception; the projection A7
    /// guard rejects an unlifted non-nullable scalar with the same path/result-type diagnostic as SQL.
    /// The receiver's populated navigation graph is never read.
    /// </summary>
    private bool TryLowerReferenceScalar(MemberExpression node, out Expression result)
    {
        result = null!;

        if (!IsInMemory)
            return false;

        if (!TryResolveReferenceAccess(node, out var path, out var trailing))
            return false;

        var finalHop = path.FinalHop
            ?? throw new NotSupportedException("A reference navigation path without a final hop is not supported by the in-memory provider.");

        Expression projected = Expression.Parameter(finalHop.RelatedType, "navigation");
        for (var i = 0; i < trailing.Count; i++)
            projected = Expression.Property(projected, trailing[i]);

        var scalarType = projected.Type;

        if (ProjectionMode
            && _compensated == 0
            && scalarType.IsValueType
            && Nullable.GetUnderlyingType(scalarType) is null)
        {
            var member = trailing.Count > 0 ? trailing[^1].Name : finalHop.Navigation.Name;
            throw new QueryPreparationException(
                $"The navigation scalar '{NavigationExpansion.DisplayPath(path.Hops)}.{member}' is projected as the non-nullable type " +
                $"'{scalarType}', but an absent principal yields SQL NULL, which cannot be stored in that type. " +
                $"Project it as a nullable value (for example '(int?)navigation.{member}') or provide an explicit " +
                $"default (for example 'navigation.{member} ?? 0').");
        }

        // Retained at this place (Step 4): Nullable<scalarType> is built from a runtime Type, so
        // closing typeof(Nullable<>) here is the only complete-domain route — an enumerated
        // scalar switch would either narrow the domain (enum/custom-struct trailing scalars have
        // no statically nameable form) or retain this same call as its fallback, relocating the
        // diagnostic with no credit.
        var resultType = scalarType.IsValueType && Nullable.GetUnderlyingType(scalarType) is null
            ? typeof(Nullable<>).MakeGenericType(scalarType)
            : scalarType;

        // #148-B R2.3: a multi-hop reference chain cannot be expressed as a single nested correlated
        // subquery in the in-memory provider; walk the resolved hops against the registered datasets
        // instead (absence propagates hop by hop, the CLR graph is never read).
        if (path.Hops.Count > 1)
        {
            result = LowerMultiHopReference(path, trailing, resultType);
            return true;
        }

        var (sourceType, condition) = BuildReferenceCorrelation(path);
        var navigation = condition.Parameters[0];

        // A whole reference projects the principal entity itself; a scalar read projects the trailing
        // members off it. In both cases the command's own matcher binds the FK/PK metadata, not the
        // receiver's navigation property.
        Expression body = navigation;
        for (var i = 0; i < trailing.Count; i++)
            body = Expression.Property(body, trailing[i]);

        if (resultType != body.Type)
            body = Expression.Convert(body, resultType);

        // The inferring Lambda is retained at this place: the replacement delegate
        // Func<principalType, resultType> is built from two runtime Type values and cannot be
        // named statically in this non-generic visitor. An object-parameter Func<object,object?>
        // variant was counterproven in the Step 4 inner loop (InMemoryRowMaterializer casts the
        // prepared projection to Expression<Func<TEntity,TResult>>; 4 in-memory reference-scalar
        // tests fail with InvalidCastException on the object delegate).
        var projection = Expression.Lambda(body, navigation);
        var cmd = ((IDataContext)_dataProvider).CreateCommand(resultType, new QueryDefinition
        {
            Exp = projection,
            SrcType = sourceType,
            Condition = condition,
            Logger = _logger,
        });

        result = RegisterScalarTyped(cmd, resultType);
        return true;
    }

    /// <summary>
    /// #148-B R2.3: lowers a resolved multi-hop reference chain to an in-memory navigation-chain plan.
    /// Every hop carries its mapped key pair; the first hop's outer key is registered as an outer
    /// reference, and the evaluator walks the registered datasets at execution time. A chain that is not
    /// a sequence of declared single-column reference hops is rejected (fail closed).
    /// </summary>
    // Only reached from TryLowerReferenceScalar after its IsInMemory gate; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private Expression LowerMultiHopReference(ResolvedNavigationPath path, List<PropertyInfo> trailing, Type resultType)
    {
        var command = BuildNavigationChainCommand(path, trailing, resultType);
        return RegisterScalarTyped(command, resultType);
    }

    /// <summary>
    /// #148-B R2.3/D-R3-4: builds the in-memory navigation-chain command for a resolved reference chain
    /// (at least two hops). The optional <paramref name="trailing"/> members are read off the final
    /// principal by the chain selector; an empty list yields the whole principal (used by the multi-hop
    /// presence check). The chain yields zero rows when any hop is absent. AC251-18: every hop must be
    /// single-column, so the pre-composite in-memory chain is preserved.
    /// </summary>
    // Only reached from the IsInMemory-gated reference-scalar/existence paths; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private QueryCommand BuildNavigationChainCommand(ResolvedNavigationPath path, IReadOnlyList<PropertyInfo> trailing, Type resultType)
    {
        if (path.RootBinding.Anchor is not ParameterExpression outerParam)
            throw new NotSupportedException("The reference navigation must be rooted at a query source parameter.");

        var hops = path.Hops;
        var chainHops = new InMemoryNavigationChainHop[hops.Count];

        for (var i = 0; i < hops.Count; i++)
        {
            var hop = hops[i];
            if (hop.IsCollection
                || hop.IsManyToMany
                || hop.Direction is not (NavigationDirection.DependentToPrincipal or NavigationDirection.PrincipalToDependent))
            {
                throw new NotSupportedException(
                    $"The navigation '{hop.DeclaringType.Name}.{hop.Navigation.Name}' is not a declared single-column reference hop; " +
                    "the in-memory provider supports multi-hop chains of reference navigations only.");
            }

            EnsureInMemorySingleColumnKey(hop);

            chainHops[i] = new InMemoryNavigationChainHop
            {
                EntityType = hop.RelatedType,
                MatchKey = ResolveHopMatchKey(hop).PropertyInfo,
                NextOuterKey = i < hops.Count - 1 ? ResolveHopOuterKey(hops[i + 1]).PropertyInfo : null,
            };
        }

        var firstOuterKey = ResolveHopOuterKey(hops[0]).PropertyInfo;
        var outerReferenceIndex = _queryProvider!.AddOuterReference(Expression.Property(outerParam, firstOuterKey));

        var selectorParameter = Expression.Parameter(typeof(object), "navigation");
        Expression selectorBody = Expression.Convert(selectorParameter, hops[^1].RelatedType);
        for (var i = 0; i < trailing.Count; i++)
            selectorBody = Expression.Property(selectorBody, trailing[i]);

        var selector = Expression.Lambda<Func<object, object?>>(
            Expression.Convert(selectorBody, typeof(object)), selectorParameter).Compile();

        var command = ((IDataContext)_dataProvider).CreateCommand(resultType, new QueryDefinition
        {
            SrcType = hops[^1].RelatedType,
            Logger = _logger,
        });
        command.IgnoreColumns = true;
        command.NavigationChain = new InMemoryNavigationChain
        {
            OuterReferenceIndex = outerReferenceIndex,
            Hops = chainHops,
            Selector = selector,
        };

        return command;
    }

    /// <summary>
    /// The key on the previous entity that feeds this hop (the dependent FK or principal PK). Only a
    /// one-component leg reaches here: <see cref="EnsureInMemorySingleColumnKey"/> has already refused a
    /// composite leg on the in-memory path (AC251-18).
    /// </summary>
    private static IPropertyMetadata ResolveHopOuterKey(ResolvedNavigationHop hop)
        => hop.Direction == NavigationDirection.DependentToPrincipal
            ? hop.PrimaryLeg.ForeignKeys[0]
            : hop.PrimaryLeg.PrincipalKeys[0];

    /// <summary>
    /// The key on this hop's entity matched against the previous key. Only a one-component leg reaches
    /// here (see <see cref="ResolveHopOuterKey"/>).
    /// </summary>
    private static IPropertyMetadata ResolveHopMatchKey(ResolvedNavigationHop hop)
        => hop.Direction == NavigationDirection.DependentToPrincipal
            ? hop.PrimaryLeg.PrincipalKeys[0]
            : hop.PrimaryLeg.ForeignKeys[0];

    /// <summary>
    /// Builds the correlated existence test for a declared reference navigation presence check. A
    /// single-hop reference uses the FK/PK correlation; a multi-hop chain (D-R3-4) walks the registered
    /// datasets and yields no row when any hop is absent, so <c>== null</c>/<c>!= null</c> stay mutually
    /// consistent and an absent first, middle or final hop all read as absent.
    /// </summary>
    // Only called from the IsInMemory-gated null-comparison arm in VisitBinary; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private Expression BuildReferenceExists(ResolvedNavigationPath path)
    {
        QueryCommand cmd;
        if (path.Hops.Count > 1)
        {
            cmd = BuildNavigationChainCommand(path, [], path.FinalHop!.RelatedType);
        }
        else
        {
            var (sourceType, condition) = BuildReferenceCorrelation(path);
            cmd = ((IDataContext)_dataProvider).CreateCommand(sourceType, new QueryDefinition
            {
                SrcType = sourceType,
                Condition = condition,
                Logger = _logger,
            });
            cmd.IgnoreColumns = true;
        }

        PrepareAndRegister(cmd, out var idx);
        var p = RegistryParameter;

        return Expression.Call(
            Expression.Property(null, SQLPI),
            CommonFunctions.ExistsMI,
            Expression.Property(
                Expression.Property(p, ReferencedQueriesPI),
                ItemPI,
                Expression.Constant(idx)));
    }

    /// <summary>
    /// Builds the correlated source type and predicate for a declared reference path: correlates the
    /// outer dependent foreign key to the inner principal key (many-to-one) or the outer principal key
    /// to the inner dependent foreign key (one-to-one declared from the principal). Only a direct
    /// single-hop reference is supported.
    /// </summary>
    // Only reached from the IsInMemory-gated reference-scalar/existence paths; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private (Type SourceType, LambdaExpression Condition) BuildReferenceCorrelation(ResolvedNavigationPath path)
    {
        var hop = path.FinalHop
            ?? throw new NotSupportedException("A reference navigation path without a final hop is not supported.");

        if (hop.IsCollection || path.Hops.Count != 1)
            throw new NotSupportedException(
                "Only a direct declared reference navigation (a single hop from the query source) is supported by the in-memory provider.");

        if (path.RootBinding.Anchor is not ParameterExpression outerParam)
            throw new NotSupportedException("The reference navigation must be rooted at a query source parameter.");

        var navigation = Expression.Parameter(hop.RelatedType, "navigation");

        EnsureInMemorySingleColumnKey(hop);

        Expression outerKey;
        Expression innerKey;

        if (hop.Direction == NavigationDirection.DependentToPrincipal)
        {
            outerKey = Expression.Property(outerParam, hop.PrimaryLeg.ForeignKeys[0].PropertyInfo);
            innerKey = Expression.Property(navigation, hop.PrimaryLeg.PrincipalKeys[0].PropertyInfo);
        }
        else if (hop.Direction == NavigationDirection.PrincipalToDependent)
        {
            outerKey = Expression.Property(outerParam, hop.PrimaryLeg.PrincipalKeys[0].PropertyInfo);
            innerKey = Expression.Property(navigation, hop.PrimaryLeg.ForeignKeys[0].PropertyInfo);
        }
        else
        {
            throw new NotSupportedException(
                $"The reference navigation direction '{hop.Direction}' is not supported by the in-memory provider.");
        }

        var marker = OuterReference.Create(_queryProvider!, outerKey);

        var (left, right) = AlignNavigationKeys(innerKey, marker);
        // Retained at this place (Step 5): the condition delegate Func<relatedType, bool> is built
        // from a runtime Type and cannot be named statically. An object-parameter variant was
        // counterproven in the Step 5 inner loop (s05-exp-e3-core-nav.log rc=2, 17 in-memory
        // failures): TryLowerReferenceScalar reads condition.Parameters[0] as the typed navigation
        // parameter (Property on an object parameter throws), and the prepared Func<object,bool>
        // condition is dropped by the in-memory Func<TEntity,bool> recognition.
        return (hop.RelatedType, Expression.Lambda(Expression.Equal(left, right), navigation));
    }

    /// <summary>
    /// Registers a prepared correlated scalar and returns a typed placeholder the in-memory correlated
    /// rewriter replaces per outer row. Unlike the registry-lambda form the SQL renderer consumes, this
    /// expression carries the scalar CLR type so it can take part in a comparison, <c>??</c> or
    /// arithmetic consumer.
    /// </summary>
    private Expression RegisterScalarTyped(QueryCommand cmd, Type resultType)
    {
        PrepareAndRegister(cmd, out var idx);
        return TypedScalarPlaceholder(idx, resultType);
    }

    /// <summary>True when <paramref name="expression"/> reads a scalar member through a reference navigation.</summary>
    // Self-gated on IsInMemory and only called from the IsInMemory arm in VisitBinary.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private bool IsReferenceScalarValueAccess(Expression expression)
        => IsInMemory
           && TryResolveReferenceAccess(expression, out _, out var trailing)
           && trailing.Count > 0;

    /// <summary>
    /// The lowered result type of a reference value scalar read (lifted to nullable for a value type)
    /// without normalizing or visiting the operand tree. Used by the fused node lowering to align the
    /// comparison operands before emitting their tokens (#536).
    /// </summary>
    private Type? GetReferenceScalarResultType(Expression expression)
    {
        if (!IsInMemory || !TryResolveReferenceAccess(expression, out var path, out var trailing)
            || path.FinalHop is not { } finalHop)
            return null;

        Expression projected = Expression.Parameter(finalHop.RelatedType, "navigation");
        for (var i = 0; i < trailing.Count; i++)
            projected = Expression.Property(projected, trailing[i]);
        var scalarType = projected.Type;
        return scalarType.IsValueType && Nullable.GetUnderlyingType(scalarType) is null
            ? typeof(Nullable<>).MakeGenericType(scalarType)
            : scalarType;
    }

    /// <summary>
    /// In-memory reference presence comparison fallback for the fused lowering: prepares the replacement
    /// without visiting the source operand tree (#536).
    /// </summary>
    internal bool TryGetInMemoryReferenceNullComparisonReplacement(BinaryExpression node, out Expression? replacement)
    {
        replacement = null;
        if (!IsInMemory
            || node.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual)
            || !TryGetReferenceNullComparison(node, out var presencePath))
            return false;

        var exists = BuildReferenceExists(presencePath);
        replacement = node.NodeType == ExpressionType.Equal ? Expression.Not(exists) : exists;
        return true;
    }

    /// <summary>
    /// Prepares the operand sources and target types of an in-memory reference-scalar comparison so the
    /// lowerer emits the aligned operands through its own node-by-node traversal instead of normalizing
    /// an operand subtree separately (#536). A required nullable alignment wraps the original operand
    /// source in a conversion that the same lowering pass emits.
    /// </summary>
    internal bool TryPrepareInMemoryReferenceComparison(
        BinaryExpression node, out Expression left, out Expression right, out Type leftType, out Type rightType)
    {
        left = node.Left;
        right = node.Right;
        leftType = node.Left.Type;
        rightType = node.Right.Type;
        if (!IsInMemory
            || node.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual))
            return false;

        var leftIsReference = IsReferenceScalarValueAccess(node.Left);
        var rightIsReference = IsReferenceScalarValueAccess(node.Right);
        if (!leftIsReference && !rightIsReference)
            return false;

        if (leftIsReference)
            leftType = GetReferenceScalarResultType(node.Left) ?? node.Left.Type;
        if (rightIsReference)
            rightType = GetReferenceScalarResultType(node.Right) ?? node.Right.Type;

        if (leftType != rightType)
        {
            if (Nullable.GetUnderlyingType(leftType) == rightType)
            {
                right = Expression.Convert(node.Right, leftType);
                rightType = leftType;
            }
            else if (Nullable.GetUnderlyingType(rightType) == leftType)
            {
                left = Expression.Convert(node.Left, rightType);
                leftType = rightType;
            }
        }

        return true;
    }

    /// <summary>
    /// Visits a comparison that involves a reference value scalar (already lifted to nullable) and
    /// aligns the other operand to the nullable type so a lifted comparison can be built.
    /// </summary>
    // Only called from the IsInMemory arm in VisitBinary; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private Expression VisitAlignedReferenceComparison(BinaryExpression node)
    {
        var left = Visit(node.Left)!;
        var right = Visit(node.Right)!;

        if (left.Type != right.Type)
        {
            if (Nullable.GetUnderlyingType(left.Type) == right.Type)
                right = Expression.Convert(right, left.Type);
            else if (Nullable.GetUnderlyingType(right.Type) == left.Type)
                left = Expression.Convert(left, right.Type);
        }

        return Expression.MakeBinary(node.NodeType, left, right);
    }

    /// <summary>
    /// Recognises a null comparison (<c>== null</c> / <c>!= null</c>) whose other operand is a pure
    /// declared reference navigation rooted at a current outer parameter.
    /// </summary>
    // Only called from the IsInMemory arm in VisitBinary; unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private bool TryGetReferenceNullComparison(BinaryExpression node, out ResolvedNavigationPath path)
    {
        path = null!;

        var leftIsNull = node.Left is ConstantExpression { Value: null };
        var rightIsNull = node.Right is ConstantExpression { Value: null };
        if (leftIsNull == rightIsNull)
            return false;

        var operand = leftIsNull ? node.Right : node.Left;

        return TryResolveReferenceAccess(operand, out path, out var trailing)
            && trailing.Count == 0
            && path.FinalHop is { IsCollection: false };
    }

    /// <summary>
    /// Resolves <paramref name="expression"/> as a member chain rooted at one of the currently pushed
    /// outer parameters whose leading members are declared reference navigations. Returns the resolved
    /// navigation prefix and the trailing scalar members applied to the related principal.
    /// </summary>
    // Every caller is behind an IsInMemory gate (TryLowerReferenceScalar past its guard,
    // IsReferenceScalarValueAccess, TryGetReferenceNullComparison); unit-only by policy.
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private bool TryResolveReferenceAccess(Expression expression, out ResolvedNavigationPath path, out List<PropertyInfo> trailing)
    {
        path = null!;
        trailing = null!;

        if (_outerParams is not { Count: > 0 })
            return false;

        var current = TypeFacts.UnwrapConvert(expression);
        if (current is not MemberExpression)
            return false;

        var members = new List<PropertyInfo>(4);
        while (current is MemberExpression { Expression: { } inner } member)
        {
            if (member.Member is not PropertyInfo property)
                return false;

            members.Add(property);
            current = inner;
        }

        if (current is not ParameterExpression root)
            return false;

        var bound = false;
        foreach (var parameter in _outerParams)
        {
            if (ReferenceEquals(parameter, root))
            {
                bound = true;
                break;
            }
        }

        if (!bound)
            return false;

        members.Reverse();

        for (var k = members.Count; k >= 1; k--)
        {
            Expression prefix = root;
            for (var i = 0; i < k; i++)
                prefix = Expression.Property(prefix, members[i]);

            if (NavigationExpansion.TryResolvePath(prefix, root, _queryProvider!, out var resolved)
                && resolved.Hops.Count == k
                && resolved.FinalHop is { IsCollection: false })
            {
                path = resolved;
                EnsureInMemorySingleColumnPath(resolved);
                EnsureRegisteredSource(resolved);
                trailing = members.GetRange(k, members.Count - k);
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the expression already contains an <see cref="OuterRefMarker"/> from an ancestor scope.</summary>
    private static bool ContainsOuterRefMarker(Expression expression)
    {
        var detector = new OuterRefMarkerDetector();
        detector.Visit(expression);
        return detector.Found;
    }

    private sealed class OuterRefMarkerDetector : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitUnary(UnaryExpression node)
            => CollectionSlotBinder.DeferForAppliedChild.Value && node.NodeType == ExpressionType.Quote
                ? node
                : base.VisitUnary(node);

        protected override Expression VisitNew(NewExpression node)
        {
            if (node.Type == typeof(OuterRefMarker))
                Found = true;

            return base.VisitNew(node);
        }
    }

    /// <summary>
    /// True when the expression contains a nested subquery of its own (a member call on a
    /// <see cref="QueryCommand"/>). Such a command must share the root registry and cannot be cached
    /// through <c>ExpressionsCache</c>, because the reference indices its preparation bakes in are
    /// relative to the registry it is rendered with.
    /// </summary>
    private static bool ContainsSubqueryExpression(Expression expression)
    {
        var detector = new NestedSubqueryDetector();
        detector.Visit(expression);
        return detector.Found;
    }

    private sealed class NestedSubqueryDetector : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitUnary(UnaryExpression node)
            => CollectionSlotBinder.DeferForAppliedChild.Value && node.NodeType == ExpressionType.Quote
                ? node
                : base.VisitUnary(node);

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // An @in/exists-style call carries its subquery as an argument (Sql.@in(col, cmd) is an
            // instance call on the Sql singleton, so neither the receiver nor the first-argument
            // checks see the QueryCommand). Flagging it keeps such a command out of the shared
            // accessor cache: its nested reference indices are registry-relative (#491).
            if (node.Object?.Type.IsAssignableTo(typeof(QueryCommand)) == true
                || (node.Object is null && node.Arguments.Count > 0 && node.Arguments[0].Type.IsAssignableTo(typeof(QueryCommand)))
                || node.Arguments.Any(static arg => arg.Type.IsAssignableTo(typeof(QueryCommand))))
                Found = true;

            return Found ? node : base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// Replaces the delegate parameters a correlated subquery body was compiled with by their captured
    /// values, so the built command holds closure accesses instead of free parameters. A nested
    /// subquery in its projection can then still be recognised (and prepared) when the command itself
    /// is prepared, which is what correlation depth greater than one needs.
    /// </summary>
    private sealed class ReplaceParametersByValueVisitor(List<(ParameterExpression Parameter, object? Value)> parameters) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            for (var (i, count) = (0, parameters.Count); i < count; i++)
            {
                var (parameter, value) = parameters[i];
                if (ReferenceEquals(parameter, node))
                    return Expression.Constant(value, node.Type);
            }

            return base.VisitParameter(node);
        }
    }

    /// <summary>
    /// The statically known getter that reads a builder's command; see <see cref="IQueryCommandSource"/>.
    /// </summary>
    private static readonly PropertyInfo CommandPI = typeof(IQueryCommandSource).GetProperty(nameof(IQueryCommandSource.Command))!;

    /// <summary>
    /// Builds the expression that yields the untyped command of a builder, without a user-defined
    /// conversion operator (which trimming removes and <see cref="Expression.Convert(Expression, Type)"/>
    /// resolves reflectively).
    /// </summary>
    private static Expression AsCommandExpression(Expression builder)
        => Expression.Property(Expression.Convert(builder, typeof(IQueryCommandSource)), CommandPI);

    /// <summary>
    /// Constant replacer for applied-child construction (#535 cycle2 n=3): quoted clause lambdas are
    /// returned untouched (their bodies are read exactly once, by the child's own lowering traversal,
    /// which also performs the outer-reference rewriting via the applied outer parameter). Only the
    /// builder-chain skeleton outside lambdas is rewritten here.
    /// </summary>
    private sealed class AppliedChildConstantReplacer(
        IEnumerable<ParameterExpression>? outerParams,
        IQueryRegistry queryProvider,
        Func<LambdaExpression, LambdaExpression?>? transformLambda = null)
        : ReplaceConstantsExpressionVisitor(outerParams, queryProvider)
    {
        /// <summary>True when a quoted/plain clause lambda was handed through as a constant.</summary>
        internal bool HasDeferredLambda { get; private set; }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            // The quoted lambda passes through as a constant expression object: the compiled body
            // delegate hands the authored lambda itself to the builder without ever binding or
            // walking its body (free outer references inside it are resolved later, during the
            // child's single lowering traversal).
            if (node.NodeType == ExpressionType.Quote)
            {
                HasDeferredLambda = true;
                var quoted = (LambdaExpression)node.Operand;
                return Expression.Constant(transformLambda?.Invoke(quoted) ?? quoted);
            }

            return base.VisitUnary(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // Quote arguments become lambda constants directly (no dispatch into the lambda or
            // even onto the Quote node); every other argument is visited as before.
            var instance = Visit(node.Object);
            Expression[]? changed = null;
            for (var i = 0; i < node.Arguments.Count; i++)
            {
                var argument = node.Arguments[i];
                Expression next;
                if (argument is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted })
                {
                    HasDeferredLambda = true;
                    next = Expression.Constant(transformLambda?.Invoke(quoted) ?? quoted);
                }
                else
                    next = Visit(argument);
                if (!ReferenceEquals(next, argument))
                    (changed ??= node.Arguments.ToArray())[i] = next;
            }

            return changed is null && ReferenceEquals(instance, node.Object)
                ? node
                : node.Update(instance, (System.Collections.Generic.IEnumerable<Expression>?)changed ?? node.Arguments);
        }

        protected override Expression<T> VisitLambda<T>(Expression<T> node)
        {
            HasDeferredLambda = true;
            return node;
        }
    }

    // Manual builder-chain fold for applied-child construction (#535 cycle2 n=3): walks the call
    // spine by property links only (no ExpressionVisitor dispatch into any node), replaces quoted
    // lambda arguments with constant expression objects, and compiles the rebuilt chain. Every
    // other argument/receiver passes through untouched. Returns false (caller falls back to the
    // rewriting path) for shapes the fold cannot rebuild or compile.
    // Table-valued-function factory lambda: direct outer members in its arguments become outer
    // markers (registered on this visitor's registry) so the TVF lowerer binds them without any
    // walk over the lambda body (#535 cycle2 n=3). Returns null for shapes it does not transform.
    private LambdaExpression? TryTransformTableFunctionLambda(LambdaExpression lambda)
    {
        if (lambda.Body is not MethodCallExpression call
            || !call.Method.ReturnType.IsGenericType
            || call.Method.ReturnType.GetGenericTypeDefinition() != typeof(TvfEntityBuilder<>))
            return lambda;

        var arguments = call.Arguments.ToArray();
        var changed = false;
        var rewriter = new TvfArgumentOuterRewriter(this);
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = arguments[i];
            if (FreeParameterContains(argument))
                return null;

            var next = rewriter.Visit(argument);
            if (!ReferenceEquals(next, argument))
            {
                arguments[i] = next!;
                changed = true;
            }
        }

        // #536 n=2 (defect 536-pg-outerapply-tvf-unbound-outer-parameter): the factory call whose
        // arguments carry the outer reference is usually the receiver, not the outermost call —
        // e.g. jsonb_array_elements(o.Items).WithOrdinality<IItem>() has no arguments on the
        // outermost WithOrdinality call. Rewrite outer members along the receiver composition
        // spine the same way (the rewriter does not descend into quoted clause lambdas), so the
        // TVF lowerer receives markers for the factory arguments instead of the free outer
        // parameter it must reject.
        Expression? receiver = call.Object;
        if (receiver is not null)
        {
            var rewrittenReceiver = rewriter.Visit(receiver);
            if (!ReferenceEquals(rewrittenReceiver, receiver))
            {
                receiver = rewrittenReceiver;
                changed = true;
            }
        }

        if (!changed)
            return lambda;

        var rebuiltCall = Expression.Call(receiver, call.Method, arguments);
        return Expression.Lambda(lambda.Type, rebuiltCall, lambda.Parameters);
    }

    private bool FreeParameterContains(Expression argument)
        => argument is ParameterExpression;

    private Expression RewriteOuterMember(MemberExpression node, ParameterExpression param)
    {
        if (_queryProvider is QueryCommand command && command.TryGetApplyLeftSlotCount(param, out var leftSlots))
        {
            var slot = ProjectionAliasCache.GetMemberPosition(node.Member) + 1;
            if (slot < 1 || slot > leftSlots)
            {
                throw new InvalidOperationException(
                    $"The correlated CROSS/OUTER APPLY source references slot {slot} of its left row, but only {leftSlots} preceding source(s) (the FROM source plus earlier joins) are in scope. The applied source and later joins cannot be referenced.");
            }

            return OuterReference.Create(command.AddBoundOuterReference(node, param, slot), node.Type);
        }

        return OuterReference.Create(_queryProvider!, node);
    }

    private sealed class TvfArgumentOuterRewriter(CorrelatedQueryExpressionVisitor owner) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            var expression = Visit(node.Expression);
            if (expression is not null && !ReferenceEquals(expression, node.Expression))
                node = node.Update(expression);

            if (node.Expression is ParameterExpression parameter
                && owner._outerParams is not null
                && owner._outerParams.Contains(parameter))
                return owner.RewriteOuterMember(node, parameter);

            return node;
        }

        protected override Expression VisitLambda<T>(Expression<T> node) => node;
    }

    private bool TryBuildAppliedChildManually(Expression exp, out QueryCommand cmd)
    {
        cmd = null!;
        var calls = new List<MethodCallExpression>();
        var spineViaFirstArgument = new List<bool>();
        Expression? spine = exp;
        while (spine is UnaryExpression { NodeType: ExpressionType.Convert } topConvert)
            spine = topConvert.Operand;
        while (spine is MethodCallExpression call)
        {
            calls.Add(call);
            if (call.Object is not null)
            {
                spineViaFirstArgument.Add(false);
                spine = call.Object;
            }
            else if (call.Arguments.Count > 0 && call.Arguments[0] is MethodCallExpression)
            {
                spineViaFirstArgument.Add(true);
                spine = call.Arguments[0];
            }
            else
            {
                spineViaFirstArgument.Add(false);
                spine = null;
            }
        }

        if (calls.Count == 0)
            return false;

        try
        {
            Expression? result = spine;
            for (var i = calls.Count - 1; i >= 0; i--)
            {
                var call = calls[i];
                var arguments = call.Arguments.ToArray();
                for (var a = 0; a < arguments.Length; a++)
                {
                    if (spineViaFirstArgument[i] && a == 0 && result is not null)
                        arguments[a] = result;
                    else if (arguments[a] is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted })
                        arguments[a] = Expression.Constant(TryTransformTableFunctionLambda(quoted) ?? quoted);
                }

                result = call.Update(call.Object is null ? null : result, arguments);
            }

            if (result is null)
                return false;

            var built = Expression.Lambda<Func<object>>(Expression.Convert(result, typeof(object))).Compile()();
            cmd = built switch
            {
                QueryCommand queryCommand => queryCommand,
                IQueryCommandSource source => source.Command,
                _ => null!,
            };
            if (cmd is null)
                return false;

            AttachDeferredOuter(cmd);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool TryBuildCapturedOperand(Expression exp, out QueryCommand cmd)
    {
        cmd = null!;
        Expression? current = exp;
        var hasConvert = false;
        while (true)
        {
            if (current is UnaryExpression { NodeType: ExpressionType.Convert } convert)
            {
                hasConvert = true;
                current = convert.Operand;
            }
            else if (current is MemberExpression { Expression: { } owner })
                current = owner;
            else
                break;
        }

        if (!hasConvert || current is not ConstantExpression)
            return false;

        var built = ValueExpressionAccessor.Evaluate(exp, _queryProvider, _logger, subquery: true);
        cmd = built switch
        {
            QueryCommand queryCommand => queryCommand,
            IQueryCommandSource source => source.Command,
            _ => (QueryCommand)built!,
        };

        AttachDeferredOuter(cmd);
        return true;
    }

    private QueryCommand GetQueryCommand(Expression exp)
    {
        // A constant or a member chain rooted in a constant cannot reference an outer row.
        // Read the current operand instead of caching its authored expression (and its owner).
        var receiver = exp;
        while (receiver is MemberExpression { Expression: { } owner })
            receiver = owner;
        if (receiver is ConstantExpression)
            return AsQueryCommand(ValueExpressionAccessor.Evaluate(exp, _queryProvider, _logger, subquery: true));

        // #535 cycle3 n=2: captured-operand handler, selected before the fold/fallback sequence.
        // The shortcut above stops at a Convert and the manual fold below declines a captured
        // member (not a method-call spine), so Convert(Member(constant)) bodies fell into the
        // rewriting fallback (a construction walk) and parent lowering then read the skeleton a
        // second time. The handler processes conversion+member exactly once by evaluating the
        // ORIGINAL expression (conversion semantics, evaluation order and exceptions preserved;
        // the original expression is never retried once invocation begins). No visitor ever walks
        // the skeleton at construction; the parent's single sources-segment lowering pass (the
        // same pass PreparedShapeIdentity.WriteJoin consumes via WriteExpressionRoot) is then its
        // only visitor entry, exactly as for fold-built applied children.
        if (TryBuildCapturedOperand(exp, out var capturedCmd))
            return capturedCmd;

        // #535 cycle2 n=3: applied-child construction from PrepareJoin builds the child by a
        // property-only fold of the builder call chain (quoted clause lambdas pass through as
        // constant expression objects; no visitor ever traverses a clause lambda body here, so
        // every authored position is read exactly once — by the child's own lowering traversal).
        if (TryBuildAppliedChildManually(exp, out var manualCmd))
            return manualCmd;

        // Manual fold declined: construction still never walks a quoted clause lambda body. The
        // deferred constant replacer keeps quoted clause lambdas as constant expression objects, so
        // only the builder-call skeleton is read here; the child's own lowering traversal resolves
        // outer references and reads each clause body once (#536).
        if (CollectionSlotBinder.DeferForAppliedChild.Value)
            CollectionSlotBinder.DeferForAppliedChild.Value = false;

        // Nested commands resolve ReferencedQueries/OuterReferences against the root registry, so a
        // marker registered by an ancestor scope (correlation depth > 1) is looked up there too. A
        // marker that is already baked into `exp` is left in place; it stays valid because every
        // command created below this point shares the root registry (see QueryCommand.OuterRegistry).
        var registry = (_queryProvider as QueryCommand)?.RootRegistry ?? _queryProvider;

        QueryCommand cmd;
        var registryScan = new RegistryIndexScanner();
        registryScan.Visit(exp);
        if (registryScan.Found >= 0)
        {
            cmd = registry.ReferencedQueries[registryScan.Found];
        }
        else
        {
            var constRepl = new AppliedChildConstantReplacer(
                DeferredOuterParameters(), _queryProvider, TryTransformTableFunctionLambda);
            var body = constRepl.Visit(exp);

            if (constRepl.Params.Count > 0)
            {
                // A body that carries an outer reference bakes the marker index - a position in the
                // *current* outer command's OuterReferences - into the compiled delegate. The same
                // member can map to a different index on another command (depending on how many
                // references that command registered first), so sharing the delegate through
                // ExpressionsCache would resolve the marker against the wrong list (wrong SQL or an
                // out-of-range index). Compile such bodies per outer command instead, and inline the
                // captured values rather than passing them as delegate parameters: a nested subquery in
                // the projection keeps its closure members (which the subquery visitor must still
                // recognise when this command itself is prepared), instead of free parameters it cannot
                // resolve (see ReplaceParametersByValueVisitor).
                if (_outerParams is { Count: > 0 } || constRepl.HasDeferredLambda
                    || ContainsOuterRefMarker(body) || ContainsSubqueryExpression(body))
                {
                    var inlinedBody = new ReplaceParametersByValueVisitor(constRepl.Params).Visit(body);
                    cmd = CompileCommand(inlinedBody);
                    cmd.OuterRegistry = _queryProvider;
                }
                else
                {
                    // No outer markers were introduced. Evaluate the original expression through
                    // typed value slots so neither the key nor the accessor owns its captures.
                    cmd = AsQueryCommand(ValueExpressionAccessor.Evaluate(exp, _queryProvider, _logger, subquery: true));
                }
            }
            else
            {
                // No captured value at all (a fully constant/outer-referenced subquery). The outer
                // members have already been rewritten to OuterRefMarker nodes by the visitor above, so
                // the command can be built without closure parameters.
                cmd = CompileCommand(body);
                if (ContainsOuterRefMarker(body) || ContainsSubqueryExpression(body))
                    cmd.OuterRegistry = _queryProvider;
            }
        }

        AttachDeferredOuter(cmd);
        return cmd;
    }

    /// <summary>
    /// Resolves a server-side <see cref="IQueryable{T}"/> source operand to its native command, mirroring
    /// <see cref="GetQueryCommand"/>: captured constants become typed slots, members of a pushed outer
    /// parameter become outer-reference markers (inlined when the body carries markers or a nested
    /// subquery, so the resulting command keeps its closure members for its own preparation), and the
    /// evaluated native query is exported through <see cref="INextormCommandQuery{T}"/>. Non-native and
    /// different-context queryables are rejected before any rows are read.
    /// </summary>
    private QueryCommand GetQueryableCommand(Expression exp)
    {
        var elementType = GetQueryableElementType(exp.Type);
        var expectedContext = (_queryProvider as QueryCommand)?.DataContext;

        QueryCommand Require(Expression source)
            => NativeQueryableSource.RequireCommand(
                ValueExpressionAccessor.Evaluate(source, _queryProvider, _logger, subquery: true)!,
                elementType, expectedContext, "source");

        QueryCommand CompileAndRequire(Expression body)
        {
            // Compile the (constant-inlined) expression directly instead of going through the shared
            // accessor cache: a body carrying outer-reference markers is registry-relative and must
            // not be shared across outer commands (mirrors GetQueryCommand).
            var queryableType = typeof(IQueryable<>).MakeGenericType(elementType);
            var delegateType = typeof(Func<>).MakeGenericType(queryableType);
            var query = Expression.Lambda(delegateType, body).Compile().DynamicInvoke();
            return NativeQueryableSource.RequireCommand(query!, elementType, expectedContext, "source");
        }

        // A constant or a member chain rooted in a constant cannot reference an outer row.
        var receiver = exp;
        while (receiver is MemberExpression { Expression: { } owner })
            receiver = owner;
        if (receiver is ConstantExpression)
            return Require(exp);

        var registry = (_queryProvider as QueryCommand)?.RootRegistry ?? _queryProvider;

        QueryCommand cmd;
        var predVisitor = new PredicateExpressionVisitor<int>((node, storeValue) => node is IndexExpression idxExp
            && idxExp.Object is MemberExpression propExp && propExp.Member == ReferencedQueriesPI && propExp.Expression is ParameterExpression && node.Type.IsAssignableTo(typeof(IQueryRegistry))
            && idxExp.Arguments is [ConstantExpression c] && c.Value is int idx && storeValue(idx)
        );
        predVisitor.Visit(exp);

        if (predVisitor.Result)
        {
            cmd = registry.ReferencedQueries[predVisitor.Value];
            NativeQueryableSource.RequireSameContext(cmd, expectedContext, "source");
        }
        else
        {
            var constRepl = new ReplaceConstantsExpressionVisitor(NormalizationParameters(exp), _queryProvider);
            var body = constRepl.Visit(exp);

            if (constRepl.Params.Count > 0)
            {
                if (ContainsOuterRefMarker(body) || ContainsSubqueryExpression(body))
                {
                    var inlinedBody = new ReplaceParametersByValueVisitor(constRepl.Params).Visit(body);
                    cmd = CompileAndRequire(inlinedBody);
                    cmd.OuterRegistry = _queryProvider;
                }
                else
                {
                    cmd = Require(exp);
                }
            }
            else
            {
                cmd = CompileAndRequire(body);
                if (ContainsOuterRefMarker(body) || ContainsSubqueryExpression(body))
                    cmd.OuterRegistry = _queryProvider;
            }
        }

        return cmd;
    }

    private static Type GetQueryableElementType(Type type)
    {
        if (type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(IQueryable<>)
                || type.GetGenericTypeDefinition() == typeof(IOrderedQueryable<>)))
            return type.GetGenericArguments()[0];

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
                return iface.GetGenericArguments()[0];
        }

        throw new ArgumentException("The queryable source must be a native NextORM query of the requested row type.", "source");
    }

    /// <summary>
    /// The outer-parameter set the preparation-local normalization rewrites into outer references: the
    /// pushed lambda parameters plus any free parameter that is a navigation-join alias of the command
    /// being prepared (<see cref="QueryCommand.NavigationPaths"/>). <see cref="NavigationExpansion"/>
    /// injects such an alias on the outer command and a nested correlated lambda can capture it; it is
    /// not a lambda parameter, so it never reaches the pushed outer parameters, and the nested command
    /// does not own it either. Without this the alias stays free and compiling the nested command fails
    /// with "variable 'navigationN' ... is not defined". Ownership is matched by reference against the
    /// enclosing command's own path registry - never by name - and nothing is mutated or copied.
    /// </summary>
    private static QueryCommand AsQueryCommand(object? built) => built switch
    {
        QueryCommand command => command,
        IQueryCommandSource source => source.Command,
        _ => (QueryCommand)built!,
    };

    private static QueryCommand CompileCommand(Expression body)
    {
        var built = Expression.Lambda<Func<object>>(Expression.Convert(body, typeof(object))).Compile()();
        return AsQueryCommand(built);
    }

    private void AttachDeferredOuter(QueryCommand cmd)
    {
        cmd.OuterRegistry ??= _queryProvider;
        if (!_forPrepare)
            return;

        var outer = DeferredOuterParameters();
        if (outer is { Length: > 0 })
        {
            cmd.Prepared.AppliedOuterParameters = outer;
            cmd.Prepared.OuterNavigation = Navigation;
        }
    }

    /// <summary>
    /// The outer-parameter set for a deferred child without walking the child expression: the pushed
    /// lambda parameters plus every navigation-join alias registered on the enclosing command
    /// (<see cref="QueryCommand.NavigationPaths"/>). Only references actually present in the child
    /// observe an outer parameter, by reference identity; the superset cannot change an unrelated
    /// member read. <see cref="NavigationExpansion"/> injects such an alias on the outer command and a
    /// nested correlated lambda can capture it; it is not a lambda parameter, so it never reaches the
    /// pushed outer parameters, and the nested command does not own it either.
    /// </summary>
    private ParameterExpression[]? DeferredOuterParameters()
    {
        var outer = _outerParams;
        if (_queryProvider is not QueryCommand { NavigationPaths: { Count: > 0 } paths })
            return outer is { Count: > 0 } ? [.. outer] : null;

        var result = new List<ParameterExpression>((outer?.Count ?? 0) + paths.Count);
        if (outer is not null)
            result.AddRange(outer);
        foreach (var alias in paths.Keys)
        {
            var present = false;
            foreach (var parameter in result)
            {
                if (ReferenceEquals(parameter, alias))
                {
                    present = true;
                    break;
                }
            }
            if (!present)
                result.Add(alias);
        }

        return result.Count > 0 ? [.. result] : null;
    }

    /// <summary>
    /// Finds a pre-registered <c>ReferencedQueries[idx]</c> index in the builder skeleton without
    /// descending into quoted clause lambdas (they never carry pre-registered indices).
    /// </summary>
    private sealed class RegistryIndexScanner : ExpressionVisitor
    {
        internal int Found { get; private set; } = -1;

        public override Expression? Visit(Expression? node)
        {
            if (Found >= 0 || node is null)
                return node;

            if (node is IndexExpression { Object: MemberExpression propExp, Arguments: [ConstantExpression c] } idx
                && propExp.Member == ReferencedQueriesPI
                && propExp.Expression is ParameterExpression
                && idx.Type.IsAssignableTo(typeof(IQueryRegistry))
                && c.Value is int index)
            {
                Found = index;
                return node;
            }

            return base.Visit(node);
        }

        protected override Expression VisitUnary(UnaryExpression node)
            => node.NodeType == ExpressionType.Quote ? node : base.VisitUnary(node);
    }

    /// <summary>
    /// True when <paramref name="expression"/> is correlated with the command being prepared: it reads a
    /// pushed outer parameter, or a navigation-join alias that <see cref="NavigationExpansion"/> injected
    /// on that command. The alias case carries no outer parameter at all when the correlated body reads
    /// the reference's scalar only (for example <c>inner.Where(i => i.Name == outer.Buyer!.Name).Any()</c>),
    /// so testing the pushed parameters alone leaves such a body to be compiled unchecked and fails with
    /// "variable 'navigationN' ... is not defined".
    /// </summary>
    private IEnumerable<ParameterExpression> NormalizationParameters(Expression expression)
    {
        if (_queryProvider is not QueryCommand { NavigationPaths: { Count: > 0 } paths })
            return (IEnumerable<ParameterExpression>?)_outerParams ?? [];

        var collector = new JoinedParameterCollector(paths, _outerParams);
        collector.Visit(expression);

        return collector.Found.Count == 0
            ? (IEnumerable<ParameterExpression>?)_outerParams ?? []
            : (_outerParams ?? []).Concat(collector.Found);
    }

    private bool IsCorrelatedWithEnclosing(Expression expression)
    {
        if (_outerParams is { Count: > 0 } && ReferencesOuter(expression))
            return true;

        if (_queryProvider is not QueryCommand { NavigationPaths: { Count: > 0 } paths })
            return false;

        var collector = new JoinedParameterCollector(paths, _outerParams);
        collector.Visit(expression);
        return collector.Found.Count > 0;
    }

    /// <summary>
    /// Collects the free navigation-join aliases of the enclosing command that appear in an expression,
    /// skipping the parameters already treated as outer.
    /// </summary>
    private sealed class JoinedParameterCollector(
        IReadOnlyDictionary<ParameterExpression, string> paths,
        IEnumerable<ParameterExpression>? outerParameters) : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _seen = outerParameters is null ? [] : [.. outerParameters];
        private readonly List<ParameterExpression> _found = [];

        internal List<ParameterExpression> Found => _found;

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (!_seen.Contains(node) && IsJoinedParameter(node))
            {
                _seen.Add(node);
                _found.Add(node);
            }

            return base.VisitParameter(node);
        }

        private bool IsJoinedParameter(ParameterExpression node)
        {
            foreach (var parameter in paths.Keys)
            {
                if (ReferenceEquals(parameter, node))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Builds the command the expression <paramref name="body"/> represents while the currently pushed
    /// outer parameters are in scope: their member accesses become <see cref="OuterRefMarker"/>
    /// nodes registered on the command this visitor was created for. Used by a correlated
    /// <c>CROSS/OUTER APPLY</c> source, whose derived query is not part of a projection and therefore
    /// never reaches <see cref="ReplaceQueryCommand"/>.
    /// </summary>
    internal QueryCommand BuildQueryCommand(Expression body)
    {
        var cmd = GetQueryCommand(body);
        cmd.OuterRegistry ??= _queryProvider;
        return cmd;
    }

    private Expression ReplaceQueryCommand(MethodCallExpression node, QueryCommand cmd)
    {
        if (!_forPrepare)
        {
            throw new NotImplementedException();
        }

        // Every subquery command shares the root registry, so the reference indices baked while it
        // is prepared resolve against the registry the renderer uses (the root command). This also
        // covers commands built outside GetQueryCommand (the closure path below).
        cmd.OuterRegistry ??= _queryProvider;

        var methodName = node.Method.Name;
        if (methodName.StartsWith("First", StringComparison.Ordinal))
        {
            cmd.Paging.Limit = 1;
        }
        else if (methodName.StartsWith("Single", StringComparison.Ordinal))
        {
            // Single allows at most one row. Render two so a cardinality-enforcing dialect rejects
            // the second row; the renderer rejects it up front on dialects that do not (SQLite).
            cmd.SingleScalar = true;
            cmd.Paging.Limit = 2;
        }
        else if (methodName.StartsWith("Any", StringComparison.Ordinal))
        {
            //cmd.Paging.Limit = 1;
            cmd.IgnoreColumns = true;
        }

        // The terminal method is the only place that distinguishes First from FirstOrDefault (the
        // SQL is identical), so carry it to the materializer through the command.
        cmd.DefaultOnEmpty = methodName.EndsWith("OrDefault", StringComparison.Ordinal);

        var scalar = PrepareAndRegister(cmd, out var idx);

        if (!methodName.StartsWith("Any", StringComparison.Ordinal))
            return scalar;

        var p = RegistryParameter;
        // The delegate type is compile-time here (the body is the bool `exists` call over the registry),
        // so close it explicitly instead of letting the non-generic overload infer it at run time.
        var predicate = Expression.Lambda<Func<IQueryRegistry, bool>>(
            Expression.Call(Expression.Property(null, SQLPI), CommonFunctions.ExistsMI,
                Expression.Property(Expression.Property(p, ReferencedQueriesPI), ItemPI, Expression.Constant(idx))),
            p);
        // SQL projections may rebuild a conditional expression before the enclosing lambda
        // can normalize its body. Its test needs a bool at that point, not a registry delegate.
        return ProjectionMode && !IsInMemory ? NormalizePredicateOperand(predicate) : predicate;
    }

    /// <summary>
    /// Prepares and registers <paramref name="cmd"/>, returning the scalar-subquery placeholder: a
    /// lambda over the shared <see cref="IQueryRegistry"/> whose body indexes the registered command.
    /// Shared by the method terminals and the navigation <c>Count</c> property terminal.
    /// </summary>
    private LambdaExpression PrepareAndRegister(QueryCommand cmd, out int idx)
    {
        cmd.OuterRegistry ??= _queryProvider;

        if (!cmd.IsPrepared)
            cmd.PrepareCommand(false, _cancellationToken);

        idx = _queryProvider!.AddCommand(cmd);

        var p = Expression.Parameter(typeof(IQueryRegistry));
        // The body is the QueryCommand at the registered index, so the delegate type is compile-time.
        return Expression.Lambda<Func<IQueryRegistry, QueryCommand>>(
            Expression.Property(Expression.Property(p, ReferencedQueriesPI), ItemPI, Expression.Constant(idx)), p);
    }

    /// <summary>Prepares, registers and returns the typed scalar-subquery placeholder for <paramref name="cmd"/>.</summary>
    /// <remarks>
    /// #148-B R2.4: the placeholder is typed as the command's result type (through <c>object</c>) rather
    /// than a <c>Func&lt;IQueryRegistry, QueryCommand&gt;</c> lambda, so a navigation count can compose
    /// with predicate, boolean and arithmetic consumers (a lambda has no numeric operator). The SQL
    /// renderer still recognises the registry-index body and emits the correlated scalar subquery; the
    /// two conversions are walked, not emitted. The projection path stores the declared column type on
    /// the <see cref="SelectExpression"/> separately, so it no longer needs the lambda shape.
    /// </remarks>
    private Expression ReplaceScalarQueryCommand(QueryCommand cmd)
    {
        cmd.OuterRegistry ??= _queryProvider;

        if (!cmd.IsPrepared)
            cmd.PrepareCommand(false, _cancellationToken);

        var idx = _queryProvider!.AddCommand(cmd);

        return TypedScalarPlaceholder(idx, cmd.ResultType ?? typeof(object));
    }

    /// <summary>
    /// Builds the result-typed registry-index placeholder for the command registered at
    /// <paramref name="idx"/>: a read of the registry slot routed through <c>object</c>, so a value
    /// type unboxes and a reference type takes the explicit conversion. The SQL renderer walks the
    /// two conversions down to the index (see <see cref="ReplaceScalarQueryCommand"/>); sharing this
    /// builder keeps every typed scalar placeholder in that one recognised shape.
    /// </summary>
    private Expression TypedScalarPlaceholder(int idx, Type resultType)
    {
        _registryParameter ??= Expression.Parameter(typeof(IQueryRegistry));

        var queryValue = Expression.Property(
            Expression.Property(_registryParameter, ReferencedQueriesPI),
            ItemPI,
            Expression.Constant(idx));

        return Expression.Convert(Expression.Convert(queryValue, typeof(object)), resultType);
    }

    /// <summary>
    /// Converts a boolean subquery placeholder (a lambda over <see cref="IQueryRegistry"/>) into the
    /// equivalent predicate bound to this visitor's shared registry parameter, so the subquery can be
    /// combined with logical operators (<c>&amp;&amp;</c>, <c>||</c>, <c>!</c>) instead of failing when
    /// <c>Expression.MakeBinary</c> sees a <c>Func</c> operand. A
    /// boolean subquery is the only shape that can appear inside a logical operator, so every other
    /// expression passes through unchanged.
    /// </summary>
    internal Expression NormalizePredicateOperand(Expression expression)
    {
        if (expression is LambdaExpression { Parameters: [ParameterExpression parameter], ReturnType: var returnType } lambda
            && parameter.Type == typeof(IQueryRegistry)
            && returnType == typeof(bool))
        {
            // Every predicate placeholder this visitor builds binds to the shared registry
            // parameter, so the body is already the predicate; no separate rewrite traversal over
            // the lambda body is needed (#536).
            _registryParameter ??= parameter;
            if (!ReferenceEquals(parameter, _registryParameter))
                throw new InvalidOperationException(
                    "A predicate placeholder must bind this visitor's shared registry parameter.");

            return lambda.Body;
        }

        return expression;
    }

    /// <inheritdoc/>
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        if (node is LambdaExpression lambdaExpression && lambdaExpression.Parameters is [ParameterExpression exp])
        {
            if (exp.Type == typeof(TableAlias))
                return Visit(lambdaExpression.Body);
            else if (!_forPrepare && typeof(IQueryRegistry).IsAssignableTo(exp.Type))
            {
                // The replacement delegate Func<_entityType, visitedBody.Type> cannot be named
                // statically (both types are runtime values here), so the inferring overload is
                // retained at this place: closing Func<,> at run time would merely relocate the
                // dynamic-code diagnostic, and a statically-known wrapper would change the
                // delegate/parameter contract this override returns.
                return Expression.Lambda(Visit(lambdaExpression.Body), Expression.Parameter(_entityType!));
            }
            else if (_forPrepare)
            {
                // Any entity lambda prepared by this visitor (for example the WHERE predicate)
                // exposes its parameter as an outer parameter for any subquery nested in its body.
                // Previously this was only done when the body was itself a SqlFunctions.Sql call, so an
                // exists/scalar subquery combined with, say, a binary predicate could not correlate.
                _outerParams ??= [];
                _outerParams.Push(exp);
                try
                {
                    // A predicate lambda whose whole body is a correlated subquery (`Where(exists(...))`)
                    // is normalised to a real boolean predicate as well, so the in-memory condition path
                    // binds the subquery instead of ignoring the condition.
                    var visitedBody = NormalizePredicateOperand(Visit(lambdaExpression.Body)!);
                    // Close the lambda over the node's own delegate type (T is statically known in
                    // this generic override) instead of letting inference create it at run time:
                    // the inferring overload requires dynamic code, the generic one does not. A
                    // visited body whose type is not assignable to the declared return (a whole-body
                    // subquery placeholder lambda, whose type is Func<IQueryRegistry, …>) is routed
                    // through object to the declared return — the same two-conversion shape
                    // TypedScalarPlaceholder builds and the SQL renderer walks down to the index.
                    if (!lambdaExpression.ReturnType.IsAssignableFrom(visitedBody.Type))
                        visitedBody = Expression.Convert(Expression.Convert(visitedBody, typeof(object)), lambdaExpression.ReturnType);
                    return Expression.Lambda<T>(visitedBody, exp);
                }
                finally
                {
                    _outerParams.Pop();
                }
            }
        }

        return base.VisitLambda(node);
    }

    /// <inheritdoc/>
    protected override Expression VisitConditional(ConditionalExpression node)
    {
        // A CASE whose test is a correlated EXISTS placeholder (`case when exists(...) then ...`,
        // the counterexample shape an `All` over an `Any` predicate lowers to) reaches this visitor
        // with the test still a lambda over the registry, which cannot rebuild a conditional:
        // Expression.Condition requires a bool test. Normalise the test first, the same way
        // VisitBinary/VisitUnary bind a placeholder operand back to a boolean predicate.
        var test = NormalizePredicateOperand(Visit(node.Test)!);
        var ifTrue = Visit(node.IfTrue)!;
        var ifFalse = Visit(node.IfFalse)!;
        if (ReferenceEquals(test, node.Test) && ReferenceEquals(ifTrue, node.IfTrue) && ReferenceEquals(ifFalse, node.IfFalse))
            return node;

        return node.Update(test, ifTrue, ifFalse);
    }

    /// <inheritdoc/>
    protected override Expression VisitBinary(BinaryExpression node)
    {
        return LowerNavigationComparison(node) ?? VisitOperator(node);
    }

    internal Expression? LowerNavigationComparison(BinaryExpression node)
    {

        // #148-B D6/A4: in memory, `reference == null` / `reference != null` is a metadata-based
        // correlated existence check on the principal key, so a dangling foreign key reads as absent
        // exactly like the SQL LEFT JOIN.
        if (IsInMemory
            && node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
            && TryGetReferenceNullComparison(node, out var presencePath))
        {
            var exists = BuildReferenceExists(presencePath);
            return node.NodeType == ExpressionType.Equal ? Expression.Not(exists) : exists;
        }

        // A reference value scalar is read as nullable. Align the other operand to that nullable type
        // before the comparison; otherwise MakeBinary(GreaterThan/Equal, int?, int) is undefined.
        if (IsInMemory
            && node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
            && (IsReferenceScalarValueAccess(node.Left) || IsReferenceScalarValueAccess(node.Right)))
        {
            return VisitAlignedReferenceComparison(node);
        }

        return null;
    }

    private Expression VisitOperator(BinaryExpression node)
    {
        Expression? leftNode = null;
        Expression? rightNode = null;
        // A `??` on the left compensates the missing-principal NULL, so an unlifted non-nullable value
        // scalar underneath it is not rejected by the A7 guard.
        if (node.NodeType == ExpressionType.Coalesce && IsInMemory)
        {
            _compensated++;
            var coalesceLeft = Visit(node.Left)!;
            _compensated--;

            var coalesceRight = Visit(node.Right)!;
            if (!ReferenceEquals(coalesceLeft, node.Left) || !ReferenceEquals(coalesceRight, node.Right))
                return Expression.Coalesce(coalesceLeft, coalesceRight, node.Conversion);

            return node;
        }

        if (node.Left.Type == node.Right.Type && node.Left.Type == typeof(string) && node.NodeType == ExpressionType.Add)
        {
            leftNode = Visit(node.Left);
            rightNode = Visit(node.Right);
            return Expression.Call(ConcatMI, leftNode, rightNode);
        }

        if (node.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse)
        {
            // A correlated EXISTS/IN is rewritten to a lambda over the registry, which cannot take
            // part in a logical operator until it is bound back to a boolean predicate. Normalise both
            // operands first so `exists(...) || predicate` and `predicate && exists(...)` rebuild.
            var logicalLeft = NormalizePredicateOperand(Visit(node.Left)!);
            var logicalRight = NormalizePredicateOperand(Visit(node.Right)!);
            return Expression.MakeBinary(node.NodeType, logicalLeft, logicalRight);
        }
        // else if (!node.Left.Type.Similar(node.Right.Type))
        // {
        //     leftNode = Visit(node.Left);
        //     rightNode = Visit(node.Right);
        //     return Expression.MakeBinary(node.NodeType, Expression.Convert(leftNode, typeof(object)), rightNode);
        // }

        if (node.NodeType == ExpressionType.Equal || node.NodeType == ExpressionType.NotEqual)
        {
            if (node.Left.NeedToConvert())
            {
                leftNode = Visit(node.Left);
            }

            if (node.Right.NeedToConvert())
            {
                rightNode = Visit(node.Right);
            }

            if (leftNode is not null || rightNode is not null)
            {
                // Both operands have to be boxed: a value-typed operand (for example the scalar
                // returned by an array any/all or an aggregate) has no == operator against object.
                return Expression.MakeBinary(node.NodeType,
                    Expression.Convert(leftNode ?? node.Left, typeof(object)),
                    Expression.Convert(rightNode ?? node.Right, typeof(object)));
            }
        }

        // #303: a non-equality comparison whose operand is still a registry-query placeholder cannot
        // be built - a Func has no numeric operator - and Expression.MakeBinary would surface an
        // internal InvalidOperationException. Fail closed with a public preparation exception that
        // names the terminal and the operator. The equality arm above keeps its boxed-object path, and
        // Any/EXISTS (a bool-valued lambda) never carries a QueryCommand body, so it is not affected.
        if (node.NodeType is ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual)
        {
            var comparisonLeft = Visit(node.Left)!;
            var comparisonRight = Visit(node.Right)!;

            ValidateComparison(node, comparisonLeft, comparisonRight);
            return node.Update(comparisonLeft, node.Conversion, comparisonRight);
        }

        return base.VisitBinary(node);
    }

    internal static void ValidateComparison(BinaryExpression node, Expression comparisonLeft, Expression comparisonRight)
    {
            if (IsRegistryQueryPlaceholder(comparisonLeft) || IsRegistryQueryPlaceholder(comparisonRight))
            {
                var terminal = TerminalName(node.Left) ?? TerminalName(node.Right) ?? "<unknown>";
                throw new QueryPreparationException(
                    $"The query terminal '{terminal}' cannot be used with the '{node.NodeType}' operator: it does not "
                    + "lower to a scalar value, so the operand is still a correlated-subquery placeholder. Only the "
                    + "aggregate terminals Count, Min, Max, Avg, Sum, Stdev, Stdevp, Var and Varp can be composed in a comparison.");
            }

    }

    /// <summary>
    /// True when <paramref name="expression"/> is still the untyped subquery placeholder: a lambda over
    /// the shared <see cref="IQueryRegistry"/> whose body is a <see cref="QueryCommand"/> (the
    /// <c>Func&lt;IQueryRegistry, QueryCommand&gt;</c> shape the generic terminals return).
    /// </summary>
    private static bool IsRegistryQueryPlaceholder(Expression expression)
        => expression is LambdaExpression { Parameters.Count: 1 } placeholder
           && placeholder.Parameters[0].Type == typeof(IQueryRegistry)
           && placeholder.Body.Type.IsAssignableTo(typeof(QueryCommand));

    /// <summary>The terminal method name of a pre-visit comparison operand, when it is a method call.</summary>
    private static string? TerminalName(Expression operand)
        => operand is MethodCallExpression call ? call.Method.Name : null;
    /// <summary>
    /// Visits a conversion, preserving a lambda whose body is a <c>QueryCommand</c> (a subquery)
    /// instead of wrapping it in a new conversion node.
    /// </summary>
    protected override Expression VisitUnary(UnaryExpression node)
    {
        if (node.NodeType == ExpressionType.Not)
        {
            var operand = NormalizePredicateOperand(Visit(node.Operand)!);
            if (operand.Type == typeof(bool))
                return Expression.Not(operand);

            return Expression.MakeUnary(node.NodeType, operand, node.Type, node.Method);
        }

        if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            // A nullable lift is the explicit compensation for a reference navigation read from a
            // possibly-absent principal; record it while its operand is visited (A7).
            var compensated = IsInMemory && Nullable.GetUnderlyingType(node.Type) is not null;
            if (compensated)
                _compensated++;

            var r = Visit(node.Operand);

            if (compensated)
                _compensated--;

            if (r is LambdaExpression lambda && lambda.Body.Type.IsAssignableTo(typeof(QueryCommand)))
                return r;

            return Expression.MakeUnary(node.NodeType, r!, node.Type, node.Method);
        }

        return base.VisitUnary(node);
    }
    /// <summary>
    /// Executes the non-prepared <c>exists/all/any</c> test for <paramref name="cmd"/> and reports
    /// whether a first row exists. The command is prepared through the boxed row path — the runtime
    /// result type drives materialization and rows are boxed to <see cref="object"/> — so no generic
    /// argument has to be closed from the runtime entity type (the former generic helper cast the command
    /// to <c>QueryCommand&lt;EntityType&gt;</c>, which already presupposed a result type equal to the
    /// entity type). The enumerator is disposed, exactly as the former <c>Enumerable.Any()</c> disposed
    /// the enumerator it consumed, and only the first row is read.
    /// </summary>
    private bool AnyRow(QueryCommand cmd)
    {
        IPreparedQueryCommand<object?> prepared;
        if (_dataProvider is InMemoryDataContext inMemory)
            prepared = inMemory.GetObjectPreparedQueryCommand(cmd, CancellationToken.None);
        else if (_dataProvider is DataContext dataContext)
            prepared = dataContext.GetPreparedQueryCommand(cmd, createEnumerator: false, storeInCache: true, CancellationToken.None);
        else
            throw new NotSupportedException("The untyped (boxed) execution path requires a database context.");

        using var enumerator = _dataProvider.CreateEnumerator<object?>(prepared, null);
        return enumerator.MoveNext();
    }
}
