using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore;

// Converts nested EF <see cref="DbSet{TEntity}"/> queries inside a guarded outer lambda
// (a Where predicate or an ordering selector) into the nextorm expression shapes the regular
// translator already renders: EXISTS over the inner builder, IN over an inner projection
// (a null-safe EXISTS instead when the projected type is nullable, so EF membership semantics
// survive SQL three-valued logic), correlated scalar/aggregate terminals, and value-list
// membership for captured collections.
//
// Conversion is deliberately expression-based, not execution-based: a nested EF source becomes
// a constant nextorm builder over the same entity type and the inner operators become builder
// method calls in the outer expression tree. The core correlated-subquery visitor then rewrites
// outer-parameter references inside those calls to outer-reference markers while preparing the
// query, which is exactly how a hand-written nextorm correlated subquery is correlated.
// Anything outside the supported shapes fails closed with a reasoned NotSupportedException;
// nothing is evaluated client-side row by row.
internal sealed class EfNestedQueryConverter
{
    private readonly IDataContext _dataContext;
    private readonly DbContext _dbContext;
    private readonly Dictionary<object, Expression> _rootBuilders = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, MethodInfo> _fromMethods = [];
    private string _operatorName = nameof(Queryable.Where);
    private int _lambdaDepth;

    internal EfNestedQueryConverter(IDataContext dataContext, DbContext dbContext)
    {
        _dataContext = dataContext;
        _dbContext = dbContext;
    }

    // Converts one guarded lambda (an outermost Where/order lambda, or a nested predicate or
    // selector while converting a subquery). The operator name of the outermost lambda is kept
    // for messages, matching the conversion-time refusal shape the bridge used before nested
    // queries were supported.
    internal LambdaExpression ConvertLambda(LambdaExpression lambda, string operatorName)
    {
        var previousOperator = _operatorName;
        var previousDepth = _lambdaDepth;
        if (_lambdaDepth == 0)
            _operatorName = operatorName;
        _lambdaDepth++;

        try
        {
            var body = new ConversionVisitor(this).Visit(lambda.Body);
            var converted = Expression.Lambda(lambda.Type, body, lambda.Parameters);
            ResidualGuard.Validate(converted, _operatorName);
            return converted;
        }
        finally
        {
            _operatorName = previousOperator;
            _lambdaDepth = previousDepth;
        }
    }

    internal NotSupportedException Unsupported(string description)
        => new(
            $"The LINQ operator '{_operatorName}' is not supported by ToNextOrm: its lambda contains " +
            $"{description}, which nextorm cannot translate without a client-side fallback.");

    private static Expression SqlObject => Expression.Property(null, typeof(SqlFunctions).GetProperty(nameof(SqlFunctions.Sql))!);

    private static readonly MethodInfo ExistsMethod =
        typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.exists))!;

    private static readonly MethodInfo InQueryCommandMethodDefinition =
        typeof(CommonFunctions).GetMethods()
            .Single(m => m.Name == nameof(CommonFunctions.@in) && m.IsGenericMethodDefinition
                && m.GetParameters().Length == 2
                && m.GetParameters()[1].ParameterType.IsGenericType
                && m.GetParameters()[1].ParameterType.GetGenericTypeDefinition() == typeof(QueryCommand<>));

    private sealed record InnerQuery(
        Type EntityType,
        Expression BuilderExpression,
        Expression CommandExpression,
        bool IsProjected,
        Type ResultType,
        LambdaExpression? SelectLambda,
        Expression? BuilderBeforeSelect);

    private Expression ConvertTerminal(MethodCallExpression node)
    {
        var name = node.Method.Name;
        var inner = ConvertInnerQuery(node.Arguments[0]);

        switch (name)
        {
            case nameof(Queryable.Any):
            {
                if (node.Arguments.Count == 1)
                    return ExistsExpression(inner.CommandExpression);

                if (inner.IsProjected)
                    throw Unsupported("a predicate in a nested 'Any' over a projected source");
                var predicate = ConvertPredicate(node.Arguments[1]);
                return ExistsExpression(WhereCall(inner.BuilderExpression, predicate));
            }

            case nameof(Queryable.All):
            {
                if (inner.IsProjected)
                    throw Unsupported("a predicate in a nested 'All' over a projected source");
                var predicate = ConvertPredicate(node.Arguments[1]);
                var counterexample = Counterexample(predicate);
                return Expression.Not(ExistsExpression(WhereCall(inner.BuilderExpression, counterexample)));
            }

            case nameof(Queryable.Contains):
            {
                if (!inner.IsProjected)
                    throw Unsupported("a 'Contains' over an unprojected nested DbSet source");
                var item = new ConversionVisitor(this).Visit(node.Arguments[1]);
                if (!IsNullableType(inner.ResultType))
                {
                    var method = InQueryCommandMethodDefinition.MakeGenericMethod(inner.ResultType);
                    return Expression.Call(SqlObject, method, item, inner.CommandExpression);
                }

                // EF membership is null-safe: NULL matches NULL. A plain SQL IN over the inner
                // projection keeps three-valued logic instead — a NULL item (or a non-member
                // against a set containing NULL) is UNKNOWN, not FALSE, so a NULL match is lost
                // and non-members sort/filter differently than EF. The regular builder's @in
                // keeps its established SQL semantics (it is not changed here); only this EF
                // translation compensates, as a null-safe EXISTS over the pre-projection
                // builder — the same lowering EF itself emits. The predicate is two-valued
                // membership: equal non-null values, or both sides NULL.
                if (inner.SelectLambda is null || inner.BuilderBeforeSelect is null)
                    throw Unsupported("a nullable 'Contains' without a projected scalar source");
                var projected = inner.SelectLambda.Body;
                var typedItem = item.Type == projected.Type
                    ? item
                    : Expression.Convert(item, projected.Type);
                var nullConstant = Expression.Constant(null, projected.Type);
                var predicateBody = Expression.OrElse(
                    Expression.Equal(projected, typedItem),
                    Expression.AndAlso(
                        Expression.Equal(projected, nullConstant),
                        Expression.Equal(typedItem, nullConstant)));
                var predicateType = typeof(Func<,>).MakeGenericType(inner.EntityType, typeof(bool));
                var predicate = Expression.Lambda(predicateType, predicateBody, inner.SelectLambda.Parameters);
                return ExistsExpression(WhereCall(inner.BuilderBeforeSelect, predicate));
            }

            case nameof(Queryable.Count):
            case nameof(Queryable.LongCount):
            {
                var builder = inner.BuilderBeforeSelect ?? inner.BuilderExpression;
                if (node.Arguments.Count == 2)
                {
                    if (inner.IsProjected)
                        throw Unsupported($"a predicate in a nested '{name}' over a projected source");
                    builder = WhereCall(builder, ConvertPredicate(node.Arguments[1]));
                }

                return AggregateTerminal(name, inner.EntityType, builder, selector: null);
            }

            case nameof(Queryable.First):
            case nameof(Queryable.FirstOrDefault):
            case nameof(Queryable.Single):
            case nameof(Queryable.SingleOrDefault):
            {
                if (!inner.IsProjected)
                    throw Unsupported($"the entity-valued nested operator '{name}'; project a scalar with 'Select' first");
                if (node.Arguments.Count == 2)
                    throw Unsupported($"a predicate in the nested operator '{name}' over a projected source");

                var commandType = typeof(QueryCommand<>).MakeGenericType(inner.ResultType);
                var method = commandType.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, binder: null, Type.EmptyTypes, modifiers: null)
                    ?? throw Unsupported($"the nested operator '{name}'");
                return Expression.Call(inner.CommandExpression, method);
            }

            case nameof(Queryable.Sum):
            case nameof(Queryable.Min):
            case nameof(Queryable.Max):
            {
                if (node.Arguments.Count == 2)
                {
                    if (inner.IsProjected)
                        throw Unsupported($"a selector in the nested operator '{name}' over a projected source");
                    var selector = ConvertSelector(node.Arguments[1], name);
                    return AggregateTerminal(name, inner.EntityType, inner.BuilderExpression, selector);
                }

                if (!inner.IsProjected || inner.SelectLambda is null || inner.BuilderBeforeSelect is null)
                    throw Unsupported($"the nested operator '{name}' without a projected scalar source");
                return AggregateTerminal(name, inner.EntityType, inner.BuilderBeforeSelect, inner.SelectLambda);
            }

            case nameof(Queryable.Average):
            {
                if (inner.IsProjected || node.Arguments.Count != 2
                    || _operatorName is not (nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending)
                        or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending))
                    || NextOrmQueryableExtensions.StripQuote(node.Arguments[1]).ReturnType != typeof(int))
                {
                    throw Unsupported("a nested 'Average' outside an ordering key with an int selector");
                }

                var selector = ConvertSelector(node.Arguments[1], name);
                var method = typeof(EntityBuilderExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Single(m => m.Name == nameof(EntityBuilderExtensions.Avg) && m.IsGenericMethodDefinition
                        && m.GetGenericArguments().Length == 1
                        && m.GetParameters().Length == 2
                        && IsSelectorParameter(m.GetParameters()[1].ParameterType, inner.EntityType, typeof(int)))
                    .MakeGenericMethod(inner.EntityType);
                // Avg returns double?, whereas Queryable.Average with an int selector returns double.
                return Expression.Convert(Expression.Call(method, inner.BuilderExpression, Expression.Quote(selector)), node.Type);
            }

            default:
                throw Unsupported($"the nested operator '{name}'");
        }
    }

    private LambdaExpression ConvertPredicate(Expression quoted)
    {
        var lambda = NextOrmQueryableExtensions.StripQuote(quoted);
        if (lambda.Parameters.Count != 1)
            throw Unsupported("an indexed nested predicate");
        return ConvertLambda(lambda, nameof(Queryable.Where));
    }

    private LambdaExpression ConvertSelector(Expression quoted, string operatorName)
    {
        var lambda = NextOrmQueryableExtensions.StripQuote(quoted);
        if (lambda.Parameters.Count != 1)
            throw Unsupported($"an indexed selector in the nested operator '{operatorName}'");
        return ConvertLambda(lambda, operatorName);
    }

    // A counterexample for All is a row where the predicate is not TRUE: the CASE yields 1 for
    // both FALSE and UNKNOWN (for example a comparison against NULL), matching EF's lowering.
    // A plain NOT(predicate) would leave UNKNOWN rows out of the EXISTS and wrongly keep them.
    private static LambdaExpression Counterexample(LambdaExpression lambda)
    {
        var caseExpression = Expression.Condition(lambda.Body, Expression.Constant(0), Expression.Constant(1));
        var body = Expression.Equal(caseExpression, Expression.Constant(1));
        return Expression.Lambda(lambda.Type, body, lambda.Parameters);
    }

    private static bool IsNullableType(Type type)
        => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    private Expression ExistsExpression(Expression builderOrCommand)
    {
        var command = builderOrCommand.Type == typeof(QueryCommand)
            ? builderOrCommand
            : Expression.Convert(builderOrCommand, typeof(QueryCommand));
        return Expression.Call(SqlObject, ExistsMethod, command);
    }

    private InnerQuery ConvertInnerQuery(Expression source)
    {
        var collected = new List<MethodCallExpression>();
        var current = source;
        while (current is MethodCallExpression call && IsChainOperator(call))
        {
            collected.Add(call);
            current = call.Arguments[0];
        }

        var (entityType, prepended, builderExpression) = ResolveRoot(current);
        var allOutermostFirst = collected.Concat(prepended).ToList();

        Expression builder = builderExpression;
        Expression? command = null;
        Expression? builderBeforeSelect = null;
        LambdaExpression? selectLambda = null;
        var resultType = entityType;
        var projected = false;

        for (var i = allOutermostFirst.Count - 1; i >= 0; i--)
        {
            var op = allOutermostFirst[i];

            if (op.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                switch (op.Method.Name)
                {
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTracking):
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution):
                    case nameof(EntityFrameworkQueryableExtensions.TagWith):
                        continue;
                    default:
                        throw Unsupported($"the nested operator '{op.Method.Name}'");
                }
            }

            if (projected)
                throw Unsupported($"the operator '{op.Method.Name}' after a projection in a nested query");

            switch (op.Method.Name)
            {
                case nameof(Queryable.Where):
                    builder = WhereCall(builder, ConvertPredicate(op.Arguments[1]));
                    break;

                case nameof(Queryable.OrderBy):
                case nameof(Queryable.ThenBy):
                    builder = OrderCall(builder, op, descending: false);
                    break;

                case nameof(Queryable.OrderByDescending):
                case nameof(Queryable.ThenByDescending):
                    builder = OrderCall(builder, op, descending: true);
                    break;

                case nameof(Queryable.Skip):
                    builder = Expression.Call(builder, BuilderMethod(entityType, "Offset", [typeof(int)]),
                        Expression.Constant(EvaluateCount(op.Arguments[1], nameof(Queryable.Skip))));
                    break;

                case nameof(Queryable.Take):
                    builder = Expression.Call(builder, BuilderMethod(entityType, "Limit", [typeof(int)]),
                        Expression.Constant(EvaluateCount(op.Arguments[1], nameof(Queryable.Take))));
                    break;

                case nameof(Queryable.Distinct):
                    builder = Expression.Call(builder, BuilderMethod(entityType, "Distinct", Type.EmptyTypes));
                    break;

                case nameof(Queryable.Select):
                {
                    var selector = ConvertSelector(op.Arguments[1], nameof(Queryable.Select));
                    if (selector.Body is NewExpression or MemberInitExpression)
                        throw Unsupported("a projection to an anonymous or complex type in a nested 'Select'");

                    builderBeforeSelect = builder;
                    selectLambda = selector;
                    resultType = selector.ReturnType;
                    var selectMethod = BuilderMethod(entityType, "Select", [])
                        .MakeGenericMethod(resultType);
                    command = Expression.Call(builder, selectMethod, Expression.Quote(selector));
                    projected = true;
                    break;
                }

                default:
                    throw Unsupported($"the nested operator '{op.Method.Name}' in a nested query");
            }
        }

        return new InnerQuery(
            entityType,
            builder,
            command ?? builder,
            projected,
            resultType,
            selectLambda,
            builderBeforeSelect);
    }

    private static bool IsChainOperator(MethodCallExpression call)
    {
        if (call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
        {
            return call.Method.Name is nameof(EntityFrameworkQueryableExtensions.AsNoTracking)
                or nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution)
                or nameof(EntityFrameworkQueryableExtensions.TagWith)
                or nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters);
        }

        return call.Method.DeclaringType == typeof(Queryable)
            && call.Method.Name is nameof(Queryable.Where)
                or nameof(Queryable.OrderBy)
                or nameof(Queryable.OrderByDescending)
                or nameof(Queryable.ThenBy)
                or nameof(Queryable.ThenByDescending)
                or nameof(Queryable.Skip)
                or nameof(Queryable.Take)
                or nameof(Queryable.Distinct)
                or nameof(Queryable.Select);
    }

    // Resolves the innermost source of a nested EF query chain to its entity type:
    // an EntityQueryRootExpression directly, or a parameter-free expression (a DbSet member
    // such as db.Tracks, a Set<T>() call, or a captured EF IQueryable variable) evaluated once
    // to its EF expression tree. Evaluating the root only reads the DbSet/queryable object the
    // user already built the expression over; predicates are never evaluated. A captured
    // queryable contributes its own operator chain, which is prepended to the collected chain.
    private (Type EntityType, List<MethodCallExpression> Prepended, Expression Builder) ResolveRoot(Expression root)
    {
        if (root is EntityQueryRootExpression queryRoot)
        {
            var entityType = queryRoot.EntityType.ClrType;
            return (entityType, [], RootBuilder(queryRoot, entityType));
        }

        if (ContainsParameter(root))
            throw Unsupported("a nested query source that is not a DbSet root");

        object? evaluated;
        try
        {
            evaluated = Expression.Lambda<Func<object?>>(Expression.Convert(root, typeof(object))).Compile()();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            throw new NotSupportedException(
                $"The LINQ operator '{_operatorName}' is not supported by ToNextOrm: its lambda contains " +
                "a nested query source that cannot be resolved to a DbSet root, which nextorm cannot translate without a client-side fallback.",
                exception);
        }

        if (evaluated is not IQueryable queryable)
            throw Unsupported("a nested query source that is not a DbSet");

        var resolvedContext = TryResolveDbContext(queryable);
        if (resolvedContext is not null && !ReferenceEquals(resolvedContext, _dbContext))
            throw Unsupported("a nested DbSet that belongs to a different DbContext");

        var prepended = new List<MethodCallExpression>();
        var current = queryable.Expression;
        while (current is MethodCallExpression call && IsChainOperator(call))
        {
            prepended.Add(call);
            current = call.Arguments[0];
        }

        if (current is not EntityQueryRootExpression evaluatedRoot)
            throw Unsupported("a non-DbSet nested query source");

        var evaluatedEntityType = evaluatedRoot.EntityType.ClrType;
        return (evaluatedEntityType, prepended, RootBuilder(evaluated, evaluatedEntityType));
    }

    private Expression RootBuilder(object key, Type entityType)
    {
        if (_rootBuilders.TryGetValue(key, out var existing))
            return existing;

        var builderType = typeof(EntityBuilder<>).MakeGenericType(entityType);
        var builder = InvokeFrom(entityType);
        var constant = Expression.Constant(builder, builderType);
        _rootBuilders[key] = constant;
        return constant;
    }

    private object InvokeFrom(Type entityType)
    {
        if (!_fromMethods.TryGetValue(entityType, out var method))
        {
            var definition = typeof(DataContextExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(DataContextExtensions.From)
                    && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 1
                    && m.GetParameters().Length == 2
                    && m.GetParameters()[0].ParameterType == typeof(IDataContext)
                    && m.GetParameters()[1].ParameterType.IsGenericType
                    && m.GetParameters()[1].ParameterType.GetGenericTypeDefinition() == typeof(Action<>));
            method = definition.MakeGenericMethod(entityType);
            _fromMethods[entityType] = method;
        }

        return method.Invoke(null, [_dataContext, null])!;
    }

    private static DbContext? TryResolveDbContext(IQueryable queryable)
    {
        if (queryable is IInfrastructure<IServiceProvider> infrastructure
            && infrastructure.Instance.GetService(typeof(ICurrentDbContext)) is ICurrentDbContext current)
            return current.Context;

        return null;
    }

    private Expression WhereCall(Expression builder, LambdaExpression predicate)
    {
        var entityType = builder.Type.GetGenericArguments()[0];
        var method = BuilderMethod(entityType, "Where", []);
        return Expression.Call(builder, method, Expression.Quote(predicate));
    }

    private Expression OrderCall(Expression builder, MethodCallExpression op, bool descending)
    {
        var entityType = builder.Type.GetGenericArguments()[0];
        var selector = ConvertSelector(op.Arguments[1], op.Method.Name);
        var objectSelector = Expression.Lambda(
            typeof(Func<,>).MakeGenericType(entityType, typeof(object)),
            Expression.Convert(selector.Body, typeof(object)),
            selector.Parameters);
        var method = BuilderMethod(entityType, descending ? "OrderByDescending" : "OrderBy", []);
        return Expression.Call(builder, method, Expression.Quote(objectSelector));
    }

    private Expression AggregateTerminal(string name, Type entityType, Expression builder, LambdaExpression? selector)
    {
        if (selector is null)
        {
            var countMethod = typeof(EntityBuilderExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == name && m.IsGenericMethodDefinition
                    && m.GetGenericArguments().Length == 1
                    && m.GetParameters().Length == 1
                    && m.GetParameters()[0].ParameterType.IsGenericType
                    && m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(EntityBuilder<>))
                .MakeGenericMethod(entityType);
            return Expression.Call(countMethod, builder);
        }

        var resultType = selector.ReturnType;
        var method = typeof(EntityBuilderExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == name && m.IsGenericMethodDefinition
                && m.GetGenericArguments().Length == 2
                && m.GetParameters().Length == 2
                && IsSelectorParameter(m.GetParameters()[1].ParameterType, entityType, resultType))
            .MakeGenericMethod(entityType, resultType);
        return Expression.Call(method, builder, Expression.Quote(selector));
    }

    private static bool IsSelectorParameter(Type parameterType, Type entityType, Type resultType)
    {
        if (!parameterType.IsGenericType || parameterType.GetGenericTypeDefinition() != typeof(Expression<>))
            return false;

        var delegateType = parameterType.GetGenericArguments()[0];
        return delegateType.IsGenericType
            && delegateType.GetGenericTypeDefinition() == typeof(Func<,>)
            && delegateType.GetGenericArguments() is [var input, var output]
            && (input == entityType || input.IsGenericParameter)
            && (output == resultType || output.IsGenericParameter);
    }

    // Finds an EntityBuilder<TEntity> instance method by name and parameter shape. Select is
    // generic in its result type, so the unclosed definition is returned for the caller to close.
    private static MethodInfo BuilderMethod(Type entityType, string name, Type[] parameterTypes)
    {
        var builderType = typeof(EntityBuilder<>).MakeGenericType(entityType);
        var candidates = builderType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == name);

        if (parameterTypes.Length > 0)
        {
            return candidates.Single(m => m.GetParameters()
                .Select(p => p.ParameterType)
                .SequenceEqual(parameterTypes));
        }

        if (name == "Distinct")
            return candidates.Single(m => m.GetParameters().Length == 0);

        return candidates.Single(m =>
        {
            var parameters = m.GetParameters();
            if (parameters.Length != 1)
                return false;

            var parameterType = parameters[0].ParameterType;
            if (!parameterType.IsGenericType || parameterType.GetGenericTypeDefinition() != typeof(Expression<>))
                return false;

            var delegateType = parameterType.GetGenericArguments()[0];
            if (!delegateType.IsGenericType
                || delegateType.GetGenericTypeDefinition() != typeof(Func<,>)
                || delegateType.GetGenericArguments()[0] != entityType)
                return false;

            var output = delegateType.GetGenericArguments()[1];
            return name switch
            {
                "Where" => output == typeof(bool),
                "OrderBy" or "OrderByDescending" => output == typeof(object),
                _ => true,
            };
        });
    }

    private int EvaluateCount(Expression expression, string operatorName)
    {
        if (ContainsParameter(expression))
            throw Unsupported($"a '{operatorName}' count that references a query parameter in a nested query");

        try
        {
            return Expression.Lambda<Func<int>>(Expression.Convert(expression, typeof(int))).Compile()();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            throw new NotSupportedException(
                $"The LINQ operator '{_operatorName}' is not supported by ToNextOrm: its lambda contains " +
                $"a '{operatorName}' count in a nested query that cannot be evaluated, which nextorm cannot translate without a client-side fallback.",
                exception);
        }
    }

    private static bool ContainsParameter(Expression expression)
    {
        var finder = new ParameterFinder();
        finder.Visit(expression);
        return finder.Found;
    }

    private sealed class ParameterFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found = true;
            return node;
        }
    }

    private static bool ContainsQuerySource(Expression expression)
    {
        var finder = new QuerySourceFinder();
        finder.Visit(expression);
        return finder.Found;
    }

    private sealed class QuerySourceFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(Queryable))
                Found = true;
            return base.VisitMethodCall(node);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Type.IsGenericType && node.Type.GetGenericTypeDefinition() == typeof(DbSet<>))
                Found = true;
            return base.VisitMember(node);
        }

        protected override Expression VisitExtension(Expression node)
        {
            if (node is QueryRootExpression)
                Found = true;
            return base.VisitExtension(node);
        }
    }

    private sealed class ConversionVisitor(EfNestedQueryConverter converter) : ExpressionVisitor
    {
        protected override Expression VisitUnary(UnaryExpression node)
        {
            // EF membership semantics for a directly negated captured Enumerable.Contains
            // over a nullable operand with a null-free list (defect
            // 572-A4-negated-captured-contains-nullable-skipped-null): plain NOT IN is
            // UNKNOWN for a null operand, while EF negation is true there, so the bridge
            // conversion adds the explicit null arm. This compensation lives only here:
            // the regular builder keeps its established NOT IN semantics, and the shared
            // core translator is deliberately not changed for this. A list that contains
            // null, a non-nullable element type, a query source, or a collection that
            // cannot be evaluated at conversion time falls through to the generic negation.
            if (node.NodeType == ExpressionType.Not
                && node.Operand is MethodCallExpression call
                && call.Method.DeclaringType == typeof(Enumerable)
                && call.Method.Name == nameof(Enumerable.Contains)
                && call.Arguments.Count == 2
                && call.Method.IsGenericMethod
                && call.Method.GetGenericArguments().Length == 1
                && IsNullableElementType(call.Method.GetGenericArguments()[0])
                && !ContainsQuerySource(call.Arguments[0])
                && TryEvaluateCapturedNullPresence(call.Arguments[0], out var hasNull)
                && !hasNull)
            {
                var item = Visit(call.Arguments[1]);
                var visitedCall = call.Update(call.Object, [call.Arguments[0], item]);
                return Expression.OrElse(
                    Expression.Equal(item, Expression.Constant(null, item.Type)),
                    Expression.Not(visitedCall));
            }

            return base.VisitUnary(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            var visited = base.VisitBinary(node);

            // EF equality between two nullable value-type columns is null-safe: NULL matches
            // NULL (defect 572-A1-A3-depth2-nullable-in-intermediate-equality-null-loss — the
            // depth-2 inner filter `al.TrackHint == t.Plays` rendered as plain SQL `=`, so a
            // NULL/NULL pair was UNKNOWN and dropped before the already null-safe membership
            // test ran, while EF returns that row). EF inequality is the lifted negation
            // (defect 572-A1-A3-depth2-nullable-in-intermediate-notequal-null-loss — the same
            // depth-2 filter with `!=` rendered as plain SQL `<>`, so a pair with exactly one
            // NULL was UNKNOWN and dropped in both orientations, while EF returns those rows;
            // two NULLs still do not satisfy `!=`). Compensate only here, in the bridge
            // conversion: both operands must be nullable value-type members rooted in a
            // lambda parameter (an inner or outer row column). Captured/constant/literal
            // comparisons keep the core translator's established handling, non-nullable and
            // reference-type comparisons are unchanged, and other operators are not touched —
            // the regular builder's SQL semantics stay exactly as they are.
            if (visited is not BinaryExpression binary
                || (binary.NodeType != ExpressionType.Equal && binary.NodeType != ExpressionType.NotEqual)
                || !IsNullableValueType(binary.Left.Type)
                || !IsNullableValueType(binary.Right.Type)
                || !IsParameterRootedMember(binary.Left)
                || !IsParameterRootedMember(binary.Right))
            {
                return visited;
            }

            if (binary.NodeType == ExpressionType.Equal)
            {
                return Expression.OrElse(
                    binary,
                    Expression.AndAlso(
                        Expression.Equal(binary.Left, Expression.Constant(null, binary.Left.Type)),
                        Expression.Equal(binary.Right, Expression.Constant(null, binary.Right.Type))));
            }

            return Expression.OrElse(
                binary,
                Expression.OrElse(
                    Expression.AndAlso(
                        Expression.Equal(binary.Left, Expression.Constant(null, binary.Left.Type)),
                        Expression.NotEqual(binary.Right, Expression.Constant(null, binary.Right.Type))),
                    Expression.AndAlso(
                        Expression.NotEqual(binary.Left, Expression.Constant(null, binary.Left.Type)),
                        Expression.Equal(binary.Right, Expression.Constant(null, binary.Right.Type)))));
        }

        private static bool IsNullableValueType(Type type)
            => Nullable.GetUnderlyingType(type) is not null;

        private static bool IsParameterRootedMember(Expression expression)
            => expression switch
            {
                ParameterExpression => true,
                MemberExpression member => member.Expression is not null && IsParameterRootedMember(member.Expression),
                UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary
                    => IsParameterRootedMember(unary.Operand),
                _ => false,
            };

        private static bool IsNullableElementType(Type elementType)
            => !elementType.IsValueType || Nullable.GetUnderlyingType(elementType) is not null;

        private static bool TryEvaluateCapturedNullPresence(Expression valuesExp, out bool hasNull)
        {
            hasNull = false;
            if (ContainsParameter(valuesExp))
                return false;

            object? value;
            if (valuesExp is ConstantExpression constant)
            {
                value = constant.Value;
            }
            else
            {
                try
                {
                    value = Expression.Lambda<Func<object?>>(
                        Expression.Convert(valuesExp, typeof(object))).Compile()();
                }
                catch
                {
                    return false;
                }
            }

            if (value is not IEnumerable entries)
                return false;

            foreach (var entry in entries)
            {
                if (entry is null)
                {
                    hasNull = true;
                    break;
                }
            }

            return true;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var declaringType = node.Method.DeclaringType;

            if (declaringType == typeof(Queryable))
                return converter.ConvertTerminal(node);

            if (declaringType == typeof(Enumerable))
            {
                if (node.Method.Name == nameof(Enumerable.Contains))
                {
                    if (node.Arguments.Count != 2)
                        throw converter.Unsupported("an 'Enumerable.Contains' with a comparer");
                    if (ContainsQuerySource(node.Arguments[0]))
                        throw converter.Unsupported("client-side enumeration over a query source in 'Enumerable.Contains'");

                    // A captured collection is passed through unchanged: the regular translator
                    // already renders Enumerable.Contains over a captured collection as a
                    // value-list IN. The item is visited so a nested scalar subquery still
                    // converts; the residual guard then rejects any other Enumerable shape the
                    // source carries.
                    var item = Visit(node.Arguments[1]);
                    return node.Update(node.Object, [node.Arguments[0], item]);
                }

                throw converter.Unsupported($"the client-side enumeration operator '{node.Method.Name}'");
            }

            if (declaringType == typeof(EF))
                throw converter.Unsupported("EF.Property");

            if (declaringType == typeof(DbFunctions) || (declaringType is not null && typeof(DbFunctions).IsAssignableFrom(declaringType)))
                throw converter.Unsupported("EF.Functions");

            if (IsDbFunctionsExtension(node.Method))
                throw converter.Unsupported("EF.Functions");

            if (node.Object is MemberExpression { Member.DeclaringType: var owner } && owner == typeof(EF))
                throw converter.Unsupported("EF.Functions");

            return base.VisitMethodCall(node);
        }

        protected override Expression VisitInvocation(InvocationExpression node)
            => throw converter.Unsupported("an invocation expression");

        protected override Expression VisitExtension(Expression node)
        {
            if (node is QueryRootExpression)
                throw converter.Unsupported("a nested query root");

            return base.VisitExtension(node);
        }

        private static bool IsDbFunctionsExtension(MethodInfo method)
        {
            if (!method.IsStatic)
                return false;

            var parameters = method.GetParameters();
            return parameters.Length > 0
                && typeof(DbFunctions).IsAssignableFrom(parameters[0].ParameterType);
        }
    }

    // Residual guard over a converted lambda: converted subquery shapes (CommonFunctions
    // exists/@in, builder and QueryCommand terminals) pass, every leftover Queryable or
    // Enumerable operator except a captured-collection Contains fails closed, and a navigation
    // member rooted in the lambda's own parameter is rejected. Members rooted in an outer
    // parameter are caught when the outermost lambda is guarded, because this guard walks into
    // quoted inner lambdas; members rooted in an inner parameter were caught when that inner
    // lambda was guarded during its own conversion.
    private sealed class ResidualGuard : ExpressionVisitor
    {
        private readonly ParameterExpression _parameter;
        private readonly string _operatorName;

        private ResidualGuard(ParameterExpression parameter, string operatorName)
        {
            _parameter = parameter;
            _operatorName = operatorName;
        }

        internal static void Validate(LambdaExpression lambda, string operatorName)
        {
            if (lambda.Parameters.Count == 0)
                throw new NotSupportedException(
                    $"The LINQ operator '{operatorName}' is not supported by ToNextOrm: its lambda contains " +
                    "a parameterless lambda, which nextorm cannot translate without a client-side fallback.");
            new ResidualGuard(lambda.Parameters[0], operatorName).Visit(lambda.Body);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var declaringType = node.Method.DeclaringType;

            if (declaringType == typeof(Queryable))
                throw Unsupported("a nested query, subquery or client-side enumeration");

            if (declaringType == typeof(Enumerable)
                && !(node.Method.Name == nameof(Enumerable.Contains) && node.Arguments.Count == 2))
                throw Unsupported("a nested query, subquery or client-side enumeration");

            if (declaringType == typeof(EF))
                throw Unsupported("EF.Property");

            if (declaringType == typeof(DbFunctions) || (declaringType is not null && typeof(DbFunctions).IsAssignableFrom(declaringType)))
                throw Unsupported("EF.Functions");

            if (IsDbFunctionsExtension(node.Method))
                throw Unsupported("EF.Functions");

            if (node.Object is MemberExpression { Member.DeclaringType: var owner } && owner == typeof(EF))
                throw Unsupported("EF.Functions");

            return base.VisitMethodCall(node);
        }

        private static bool IsDbFunctionsExtension(MethodInfo method)
        {
            if (!method.IsStatic)
                return false;

            var parameters = method.GetParameters();
            return parameters.Length > 0
                && typeof(DbFunctions).IsAssignableFrom(parameters[0].ParameterType);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Type.IsGenericType && node.Type.GetGenericTypeDefinition() == typeof(DbSet<>))
                throw Unsupported("a nested query root");

            if (IsRootedInParameter(node.Expression) && IsUnsupportedMemberType(node.Type))
                throw Unsupported($"a member access through '{node.Member.Name}'");

            return base.VisitMember(node);
        }

        private bool IsRootedInParameter(Expression? expression)
            => expression switch
            {
                null => false,
                ParameterExpression parameter => parameter == _parameter,
                MemberExpression member => IsRootedInParameter(member.Expression),
                UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary
                    => IsRootedInParameter(unary.Operand),
                ConditionalExpression conditional
                    => IsRootedInParameter(conditional.IfTrue) && IsRootedInParameter(conditional.IfFalse),
                _ => false,
            };

        private static bool IsUnsupportedMemberType(Type type)
        {
            var t = Nullable.GetUnderlyingType(type) ?? type;

            if (t.IsPrimitive || t.IsEnum)
                return false;

            if (t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime)
                || t == typeof(Guid) || t == typeof(TimeSpan) || t == typeof(DateTimeOffset))
                return false;

            if (t == typeof(byte[]))
                return false;

            if (t.IsValueType)
                return false;

            if (t.IsArray)
            {
                var element = t.GetElementType();

                return element is null || (!element.IsPrimitive && !element.IsEnum);
            }

            if (typeof(System.Collections.IEnumerable).IsAssignableFrom(t))
                return true;

            return !IsSystemType(t);
        }

        private static bool IsSystemType(Type type)
        {
            var @namespace = type.Namespace;

            return @namespace == "System"
                || (@namespace is not null && @namespace.StartsWith("System.", StringComparison.Ordinal));
        }

        protected override Expression VisitInvocation(InvocationExpression node)
            => throw Unsupported("an invocation expression");

        protected override Expression VisitExtension(Expression node)
        {
            if (node is QueryRootExpression)
                throw Unsupported("a nested query root");

            return base.VisitExtension(node);
        }

        private NotSupportedException Unsupported(string description)
            => new(
                $"The LINQ operator '{_operatorName}' is not supported by ToNextOrm: its lambda contains " +
                $"{description}, which nextorm cannot translate without a client-side fallback.");
    }
}
