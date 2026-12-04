namespace NextORM.Core;

/// <summary>Provides the native NextORM LINQ entry point.</summary>
public static class NextormQueryableExtensions
{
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
}

internal interface INextormCommandQuery<TResult>
{
    QueryCommand<TResult> GetCommand();
}
