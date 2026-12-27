using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>Provides the native NextORM LINQ entry point.</summary>
public static class NextormQueryableExtensions
{
    private static readonly MethodInfo MaxByOrDefaultDefinition =
        typeof(NextormQueryableExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == nameof(MaxByOrDefault) && method.IsGenericMethodDefinition);

    private static readonly MethodInfo MinByOrDefaultDefinition =
        typeof(NextormQueryableExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == nameof(MinByOrDefault) && method.IsGenericMethodDefinition);

    /// <summary>Exposes a mapped NextORM source to the native LINQ provider.</summary>
    /// <typeparam name="TEntity">The source row type.</typeparam>
    /// <param name="source">The mapped NextORM query source.</param>
    /// <returns>A query that produces mapped rows or the results of a LINQ projection.</returns>
    public static IQueryable<TEntity> AsQueryable<TEntity>(this EntityBuilder<TEntity> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new NextormQueryProvider<TEntity>(source).Root;
    }

    /// <summary>Exposes a native query command as a LINQ source with its existing query shape.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="command">The command to wrap.</param>
    /// <returns>A query rooted in the supplied command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The command has no data context.</exception>
    public static IQueryable<TResult> AsQueryable<TResult>(this QueryCommand<TResult> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return new NextormQueryProvider<TResult>(context.From(command), command).Root;
    }

    /// <summary>Returns the native command for a query built with the NextORM LINQ provider.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="query">A native NextORM root or a supported composed query.</param>
    /// <returns>The command representing the composed query; no query is executed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="query"/> does not have a NextORM command of the requested type.</exception>
    /// <exception cref="NotSupportedException">The query cannot be represented as a native command.</exception>
    public static QueryCommand<TResult> ToQueryCommand<TResult>(this IQueryable<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query is not INextormCommandQuery<TResult> source)
            throw new ArgumentException("The query must be a native NextORM query of the requested row type.", nameof(query));

        return source.GetCommand();
    }

    /// <summary>
    /// Returns the element with the greatest <paramref name="keySelector"/> key, or the default
    /// element value when the source is empty. This is the empty-tolerant counterpart of
    /// <see cref="Queryable.MaxBy{TSource, TKey}(System.Linq.IQueryable{TSource}, System.Linq.Expressions.Expression{System.Func{TSource, TKey}})"/>,
    /// which the native provider maps onto the engine extremum-by-key operation; ties and
    /// <see langword="null"/> keys follow that operation's pinned semantics
    /// (<see cref="Comparer{TKey}.Default"/>: <see langword="null"/> is the smallest key).
    /// </summary>
    /// <typeparam name="TSource">The source element type.</typeparam>
    /// <typeparam name="TKey">The key type compared for the extremum.</typeparam>
    /// <param name="source">The NextORM query source.</param>
    /// <param name="keySelector">Selects the compared key from each source element.</param>
    /// <returns>The maximal element, or the default value when the source is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The source is not a native NextORM query, or the shape cannot be executed.</exception>
    public static TSource MaxByOrDefault<TSource, TKey>(
        this IQueryable<TSource> source, Expression<Func<TSource, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(keySelector);
        var call = Expression.Call(
            MaxByOrDefaultDefinition.MakeGenericMethod(typeof(TSource), typeof(TKey)),
            source.Expression, Expression.Quote(keySelector));
        return source.Provider.Execute<TSource>(call);
    }

    /// <summary>
    /// Returns the element with the smallest <paramref name="keySelector"/> key, or the default
    /// element value when the source is empty. This is the empty-tolerant counterpart of
    /// <see cref="Queryable.MinBy{TSource, TKey}(System.Linq.IQueryable{TSource}, System.Linq.Expressions.Expression{System.Func{TSource, TKey}})"/>,
    /// which the native provider maps onto the engine extremum-by-key operation; ties and
    /// <see langword="null"/> keys follow that operation's pinned semantics
    /// (<see cref="Comparer{TKey}.Default"/>: <see langword="null"/> is the smallest key, so a
    /// <see langword="null"/> key wins).
    /// </summary>
    /// <typeparam name="TSource">The source element type.</typeparam>
    /// <typeparam name="TKey">The key type compared for the extremum.</typeparam>
    /// <param name="source">The NextORM query source.</param>
    /// <param name="keySelector">Selects the compared key from each source element.</param>
    /// <returns>The minimal element, or the default value when the source is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The source is not a native NextORM query, or the shape cannot be executed.</exception>
    public static TSource MinByOrDefault<TSource, TKey>(
        this IQueryable<TSource> source, Expression<Func<TSource, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(keySelector);
        var call = Expression.Call(
            MinByOrDefaultDefinition.MakeGenericMethod(typeof(TSource), typeof(TKey)),
            source.Expression, Expression.Quote(keySelector));
        return source.Provider.Execute<TSource>(call);
    }
}

/// <summary>
/// Resolves a statically selected <see cref="IQueryable{T}"/> database source to its native command,
/// rejecting non-native and different-context inputs before any rows are read.
/// </summary>
internal static class NativeQueryableSource
{
    internal static QueryCommand<TResult> RequireCommand<TResult>(
        IQueryable<TResult> source, IDataContext? expectedContext, string paramName)
    {
        ArgumentNullException.ThrowIfNull(source, paramName);
        if (source is not INextormCommandQuery<TResult> native)
            throw new ArgumentException("The queryable source must be a native NextORM query of the requested row type.", paramName);

        var command = native.GetCommand();
        RequireSameContext(command, expectedContext, paramName);
        return command;
    }

    internal static QueryCommand RequireCommand(object source, Type elementType, IDataContext? expectedContext, string paramName)
    {
        ArgumentNullException.ThrowIfNull(source, paramName);
        foreach (var iface in source.GetType().GetInterfaces())
        {
            if (iface.IsGenericType
                && iface.GetGenericTypeDefinition() == typeof(INextormCommandQuery<>)
                && iface.GetGenericArguments()[0] == elementType)
            {
                var command = (QueryCommand)iface.GetMethod(nameof(INextormCommandQuery<object>.GetCommand))!.Invoke(source, null)!;
                RequireSameContext(command, expectedContext, paramName);
                return command;
            }
        }

        throw new ArgumentException("The queryable source must be a native NextORM query of the requested row type.", paramName);
    }

    internal static void RequireSameContext(QueryCommand command, IDataContext? expectedContext, string paramName)
    {
        if (expectedContext is not null
            && command.DataContext is not null
            && !ReferenceEquals(command.DataContext, expectedContext))
            throw new ArgumentException("The queryable source belongs to a different data context.", paramName);
    }
}

internal interface INextormLinqQuery;

internal interface INextormCommandQuery<TResult> : INextormLinqQuery
{
    QueryCommand<TResult> GetCommand();
}
