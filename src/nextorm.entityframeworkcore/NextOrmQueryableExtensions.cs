using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore;

/// <summary>
/// Translates a bounded EF Core <see cref="IQueryable{T}"/> rooted at a <see cref="DbSet{TEntity}"/>
/// into an equivalent nextorm <see cref="EntityBuilder{T}"/>, so a query written with LINQ-to-Entities
/// can be executed by nextorm on the same connection and transaction.
/// </summary>
/// <remarks>
/// Translation is deliberately bounded: only the operators nextorm can express without a client-side
/// fallback are accepted. Every other operator (projection, eager loading, grouping, joins,
/// raw SQL and client evaluation) fails with <see cref="NotSupportedException"/> rather than being
/// silently evaluated in memory. Nested <see cref="DbSet{TEntity}"/> queries inside a
/// <c>Where</c> predicate or an ordering selector are converted to the nextorm subquery shapes
/// they correspond to (exists for <c>Any</c>, negated exists for <c>All</c>, membership over an
/// inner projection for <c>Contains</c>, and correlated scalar/aggregate terminals), with outer
/// references preserved; a captured collection tested with <c>Enumerable.Contains</c> is passed
/// through as the value-list membership the regular translator already renders. Nested shapes
/// outside that set fail closed instead of being evaluated in memory.
/// <c>IgnoreQueryFilters()</c> and <c>IgnoreQueryFilters(keys)</c> are
/// translated into the nextorm query-local filter scope: the parameterless form disables every filter
/// (including anonymous ones), the named form disables only the listed keys (anonymous filters are
/// preserved).
/// </remarks>
public static class NextOrmQueryableExtensions
{
    /// <summary>
    /// Translates the <see cref="DbSet{TEntity}"/> itself into a nextorm <see cref="EntityBuilder{T}"/>
    /// over the <see cref="DbContext"/> that owns it.
    /// </summary>
    /// <typeparam name="T">The entity type at the root of the query.</typeparam>
    /// <param name="source">The EF Core set to read through nextorm.</param>
    /// <returns>A nextorm builder for queries over <paramref name="source"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The owning <see cref="DbContext"/> cannot be resolved from <paramref name="source"/>.</exception>
    public static EntityBuilder<T> ToNextOrm<T>(this DbSet<T> source) where T : class
    {
        ArgumentNullException.ThrowIfNull(source);

        var dbContext = ResolveDbContext(source);

        return ToNextOrm((IQueryable<T>)source, dbContext);
    }

    /// <summary>
    /// Translates <paramref name="source"/> into a nextorm <see cref="EntityBuilder{T}"/> over
    /// <paramref name="dbContext"/>, replaying the supported operators it carries.
    /// </summary>
    /// <typeparam name="T">The entity type at the root of the query.</typeparam>
    /// <param name="source">An EF Core query whose innermost expression is a <see cref="DbSet{TEntity}"/> of <typeparamref name="T"/>.</param>
    /// <param name="dbContext">The EF Core context the query was composed from; the bridge borrows its connection and transaction.</param>
    /// <returns>A nextorm builder replaying the supported operators of <paramref name="source"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="dbContext"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// The query is not rooted at a <see cref="DbSet{TEntity}"/> of <typeparamref name="T"/>, or it uses an
    /// operator or an expression nextorm cannot translate without a client-side fallback.
    /// </exception>
    public static EntityBuilder<T> ToNextOrm<T>(this IQueryable<T> source, DbContext dbContext) where T : class
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(dbContext);

        var operators = new List<MethodCallExpression>();
        var current = source.Expression;

        while (current is MethodCallExpression call)
        {
            operators.Add(call);
            current = call.Arguments[0];
        }

        ValidateOperators(operators);

        if (current is not EntityQueryRootExpression root || current.GetType() != typeof(EntityQueryRootExpression))
            throw new NotSupportedException(
                "Only DbSet<T> roots are supported by ToNextOrm; the query's root expression is " +
                $"'{current.GetType().Name}' instead of EntityQueryRootExpression.");

        if (root.EntityType.ClrType != typeof(T))
            throw new NotSupportedException(
                "Only DbSet<T> roots are supported by ToNextOrm; the root entity type is " +
                $"'{root.EntityType.ClrType}' instead of '{typeof(T)}'.");

        var dataContext = dbContext.GetNextOrmContext();
        var builder = dataContext.From<T>();
        var converter = new EfNestedQueryConverter(dataContext, dbContext);

        for (var i = operators.Count - 1; i >= 0; i--)
            builder = Apply(builder, operators[i], converter);

        return builder;
    }

    private static DbContext ResolveDbContext<T>(DbSet<T> source) where T : class
    {
        if (source is IInfrastructure<IServiceProvider> infrastructure
            && infrastructure.Instance.GetService(typeof(ICurrentDbContext)) is ICurrentDbContext current)
            return current.Context;

        throw new NotSupportedException(
            "The owning DbContext could not be resolved from the DbSet<T>; pass the DbContext explicitly through ToNextOrm(source, dbContext).");
    }

    private static void ValidateOperators(List<MethodCallExpression> operators)
    {
        var primarySort = false;
        var skipApplied = false;
        var takeApplied = false;
        var pagingStarted = false;
        var distinctApplied = false;

        for (var i = operators.Count - 1; i >= 0; i--)
        {
            var call = operators[i];

            if (call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                switch (call.Method.Name)
                {
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTracking):
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution):
                    case nameof(EntityFrameworkQueryableExtensions.TagWith):
                    // The filter scope is query-local and applied when the builder is composed; an
                    // unknown or empty key list is a no-op and an empty key entry never selects the
                    // anonymous filter slot.
                    case nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters):
                        continue;

                    case nameof(EntityFrameworkQueryableExtensions.AsTracking):
                        throw new NotSupportedException(
                            "The LINQ operator 'AsTracking' is not supported by ToNextOrm: nextorm is " +
                            "read-only, so change tracking cannot be enabled.");

                    default:
                        throw UnknownOperator(call.Method.Name);
                }
            }

            if (call.Method.DeclaringType != typeof(Queryable))
                throw UnknownOperator(call.Method.Name);

            switch (call.Method.Name)
            {
                case nameof(Queryable.Where):
                    if (pagingStarted)
                        throw new NotSupportedException(
                            "The LINQ operator 'Where' is not supported by ToNextOrm after 'Skip' or 'Take': " +
                            "filtering after paging cannot be expressed without a client-side fallback.");
                    // The predicate lambda is guarded and converted when it is applied below.
                    break;

                case nameof(Queryable.OrderBy):
                case nameof(Queryable.OrderByDescending):
                    if (primarySort)
                        throw new NotSupportedException(
                            $"The LINQ operator '{call.Method.Name}' is not supported by ToNextOrm: a second " +
                            "primary ordering cannot be applied because nextorm ordering keys append and cannot be reset.");
                    if (pagingStarted)
                        throw new NotSupportedException(
                            $"The LINQ operator '{call.Method.Name}' is not supported by ToNextOrm after 'Skip' or 'Take'.");
                    primarySort = true;
                    // The key-selector lambda is guarded and converted when it is applied below.
                    break;

                case nameof(Queryable.ThenBy):
                case nameof(Queryable.ThenByDescending):
                    if (!primarySort)
                        throw new NotSupportedException(
                            $"The LINQ operator '{call.Method.Name}' is not supported by ToNextOrm before a primary ordering.");
                    if (pagingStarted)
                        throw new NotSupportedException(
                            $"The LINQ operator '{call.Method.Name}' is not supported by ToNextOrm after 'Skip' or 'Take'.");
                    // The key-selector lambda is guarded and converted when it is applied below.
                    break;

                case nameof(Queryable.Skip):
                    if (skipApplied)
                        throw new NotSupportedException(
                            "The LINQ operator 'Skip' is not supported by ToNextOrm more than once.");
                    if (takeApplied)
                        throw new NotSupportedException(
                            "The LINQ operator 'Skip' is not supported by ToNextOrm after 'Take'.");
                    skipApplied = true;
                    pagingStarted = true;
                    break;

                case nameof(Queryable.Take):
                    if (takeApplied)
                        throw new NotSupportedException(
                            "The LINQ operator 'Take' is not supported by ToNextOrm more than once.");
                    takeApplied = true;
                    pagingStarted = true;
                    break;

                case nameof(Queryable.Distinct):
                    if (distinctApplied)
                        throw new NotSupportedException(
                            "The LINQ operator 'Distinct' is not supported by ToNextOrm more than once.");
                    if (pagingStarted)
                        throw new NotSupportedException(
                            "The LINQ operator 'Distinct' is not supported by ToNextOrm after 'Skip' or 'Take'.");
                    distinctApplied = true;
                    break;

                default:
                    throw UnknownOperator(call.Method.Name);
            }
        }
    }

    private static EntityBuilder<T> Apply<T>(EntityBuilder<T> builder, MethodCallExpression call, EfNestedQueryConverter converter) where T : class
    {
        if (call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
        {
            switch (call.Method.Name)
            {
                case nameof(EntityFrameworkQueryableExtensions.AsNoTracking):
                case nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution):
                case nameof(EntityFrameworkQueryableExtensions.TagWith):
                    return builder;

                case nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters):
                    // Parameterless disables every filter (including anonymous); the keyed overload
                    // disables only the named keys and leaves anonymous filters active.
                    return call.Arguments.Count > 1
                        ? builder.IgnoreFilters(NormalizeFilterKeys(EvaluateFilterKeys(call.Arguments[1])))
                        : builder.IgnoreFilters();

                default:
                    throw UnknownOperator(call.Method.Name);
            }
        }

        if (call.Method.DeclaringType != typeof(Queryable))
            throw UnknownOperator(call.Method.Name);

        switch (call.Method.Name)
        {
            case nameof(Queryable.Where):
                return builder.Where(BuildPredicate<T>(call, converter));
            case nameof(Queryable.OrderBy):
            case nameof(Queryable.ThenBy):
                return builder.OrderBy(BuildKeySelector<T>(call, converter));
            case nameof(Queryable.OrderByDescending):
            case nameof(Queryable.ThenByDescending):
                return builder.OrderByDescending(BuildKeySelector<T>(call, converter));
            case nameof(Queryable.Skip):
                return builder.Offset(EvaluateCount(call, "Skip"));
            case nameof(Queryable.Take):
                return builder.Limit(EvaluateCount(call, "Take"));
            case nameof(Queryable.Distinct):
                return builder.Distinct();
            default:
                throw UnknownOperator(call.Method.Name);
        }
    }

    private static Expression<Func<T, bool>> BuildPredicate<T>(MethodCallExpression call, EfNestedQueryConverter converter)
    {
        var lambda = StripQuote(call.Arguments[1]);
        var converted = converter.ConvertLambda(lambda, nameof(Queryable.Where));

        return (Expression<Func<T, bool>>)converted;
    }

    // Reads the filter-key collection of IgnoreQueryFilters(keys) as an immutable snapshot, so the
    // translated query owns its scope and does not observe later mutations of the source collection.
    // A non-evaluable argument is refused instead of silently disabling nothing.
    private static IReadOnlyCollection<string>? EvaluateFilterKeys(Expression expression)
    {
        if (expression is ConstantExpression { Value: null })
            return null;

        if (expression is ConstantExpression { Value: IReadOnlyCollection<string> constant })
            return constant;

        try
        {
            return Expression.Lambda<Func<IReadOnlyCollection<string>?>>(
                Expression.Convert(expression, typeof(IReadOnlyCollection<string>))).Compile()();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            throw new NotSupportedException(
                "The LINQ operator 'IgnoreQueryFilters' is not supported by ToNextOrm with a non-evaluable filter-key collection.", exception);
        }
    }

    // Normalizes a keyed ignore list: null/empty collection is a no-op and null/empty/whitespace key
    // entries are dropped, so they can never select the anonymous filter slot (whose key is "").
    // Duplicates collapse through the ordinal set built by QueryFilterScope.FromKeys.
    private static IEnumerable<string> NormalizeFilterKeys(IReadOnlyCollection<string>? filterKeys)
    {
        if (filterKeys is null || filterKeys.Count == 0)
            return Array.Empty<string>();

        List<string>? normalized = null;
        foreach (var key in filterKeys)
        {
            if (string.IsNullOrWhiteSpace(key))
                continue;

            (normalized ??= new List<string>()).Add(key);
        }

        return (IEnumerable<string>?)normalized ?? Array.Empty<string>();
    }

    private static Expression<Func<T, object?>> BuildKeySelector<T>(MethodCallExpression call, EfNestedQueryConverter converter)
    {
        var lambda = StripQuote(call.Arguments[1]);
        var converted = converter.ConvertLambda(lambda, call.Method.Name);
        var body = Expression.Convert(converted.Body, typeof(object));

        return Expression.Lambda<Func<T, object?>>(body, converted.Parameters);
    }

    private static int EvaluateCount(MethodCallExpression call, string operatorName)
    {
        var value = call.Arguments[1];

        if (value is ConstantExpression { Value: int constant })
            return constant;

        Func<int> evaluator;

        try
        {
            evaluator = Expression.Lambda<Func<int>>(Expression.Convert(value, typeof(int))).Compile();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            throw new NotSupportedException(
                $"The LINQ operator '{operatorName}' is not supported by ToNextOrm with a non-constant count.", exception);
        }

        return evaluator();
    }

    internal static LambdaExpression StripQuote(Expression expression)
    {
        if (expression is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted })
            return quoted;

        if (expression is LambdaExpression lambda)
            return lambda;

        throw new NotSupportedException(
            $"The LINQ operator argument of type '{expression.NodeType}' is not supported by ToNextOrm: " +
            "a quoted lambda expression is required.");
    }

    private static NotSupportedException UnknownOperator(string name)
        => new(
            $"The LINQ operator '{name}' is not supported by ToNextOrm. Supported operators are Where, " +
            "OrderBy, OrderByDescending, ThenBy, ThenByDescending, Skip, Take, Distinct and IgnoreQueryFilters.");

}
