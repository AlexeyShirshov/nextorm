using System.Linq.Expressions;
using NextORM.Core;

namespace NextORM.Linq;

/// <summary>Asynchronous terminal operations for native NextORM LINQ queries.</summary>
/// <remarks>Import this namespace to opt in. If another LINQ provider defines conflicting
/// extensions, call these methods as static methods of this class.</remarks>
public static class NextormQueryableAsyncExtensions
{
    /// <summary>Asynchronously materializes the query as a list.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<List<T>> ToListAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ObserveCancellation(GetCommand(source, cancellationToken).ToListAsync(cancellationToken), cancellationToken);

    private static async Task<T> ObserveCancellation<T>(Task<T> execution, CancellationToken cancellationToken)
    {
        var result = await execution.ConfigureAwait(false);
        // Some providers read synchronously behind their async ADO methods.
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Asynchronously materializes the query as a array.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T[]> ToArrayAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ObserveCancellation(GetCommand(source, cancellationToken).ToArrayAsync(cancellationToken), cancellationToken);

    // #656 introduces both forms together: token-only calls and calls with a required
    // predicate, selector, or comparer must each be able to omit the trailing token.
#pragma warning disable RS0026
    /// <summary>Asynchronously materializes the query as a hash set.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<HashSet<T>> ToHashSetAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ObserveCancellation(GetCommand(source, cancellationToken).ToHashSetAsync(cancellationToken), cancellationToken);

    /// <summary>Asynchronously materializes the query as a hash set using the specified comparer.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="comparer">The element equality comparer.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<HashSet<T>> ToHashSetAsync<T>(
        this IQueryable<T> source, IEqualityComparer<T>? comparer, CancellationToken cancellationToken = default)
        => ObserveCancellation(GetCommand(source, cancellationToken).ToHashSetAsync(comparer, cancellationToken), cancellationToken);

    /// <summary>Asynchronously materializes the query as a dictionary.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="keySelector">Selects the key for each row.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(
        this IQueryable<T> source, Func<T, TKey> keySelector, CancellationToken cancellationToken = default) where TKey : notnull
        {
        ArgumentNullException.ThrowIfNull(keySelector);
        return ObserveCancellation(GetCommand(source, cancellationToken).ToDictionaryAsync(keySelector, cancellationToken), cancellationToken);
    }

    /// <summary>Asynchronously materializes the query as a dictionary using the specified comparer.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="keySelector">Selects the key for each row.</param>
    /// <param name="comparer">The key equality comparer.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(
        this IQueryable<T> source, Func<T, TKey> keySelector, IEqualityComparer<TKey>? comparer, CancellationToken cancellationToken = default) where TKey : notnull
        {
        ArgumentNullException.ThrowIfNull(keySelector);
        return ObserveCancellation(GetCommand(source, cancellationToken).ToDictionaryAsync(keySelector, comparer, cancellationToken), cancellationToken);
    }

    /// <summary>Tests whether the query produces any rows asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<bool> AnyAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteAny(source, null, cancellationToken);

    /// <summary>Tests whether the query produces any rows asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<bool> AnyAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteAny(source, RequirePredicate(predicate), cancellationToken);

    /// <summary>Reads the first row asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> FirstAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, null, RowTerminal.First, cancellationToken);

    /// <summary>Reads the first row asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> FirstAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, RequirePredicate(predicate), RowTerminal.First, cancellationToken);

    /// <summary>Reads the first row, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> FirstOrDefaultAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRow(source, null, RowTerminal.FirstOrDefault, cancellationToken);

    /// <summary>Reads the first row, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> FirstOrDefaultAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRow(source, RequirePredicate(predicate), RowTerminal.FirstOrDefault, cancellationToken);

    /// <summary>Reads the only row asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> SingleAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, null, RowTerminal.Single, cancellationToken);

    /// <summary>Reads the only row asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> SingleAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, RequirePredicate(predicate), RowTerminal.Single, cancellationToken);

    /// <summary>Reads the only row, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> SingleOrDefaultAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRow(source, null, RowTerminal.SingleOrDefault, cancellationToken);

    /// <summary>Reads the only row, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> SingleOrDefaultAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRow(source, RequirePredicate(predicate), RowTerminal.SingleOrDefault, cancellationToken);

    /// <summary>Reads the last row of the ordered query asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> LastAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, null, RowTerminal.Last, cancellationToken);

    /// <summary>Reads the last row of the ordered query asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T> LastAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRequiredRow(source, RequirePredicate(predicate), RowTerminal.Last, cancellationToken);

    /// <summary>Reads the last row of the ordered query, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> LastOrDefaultAsync<T>(
        this IQueryable<T> source, CancellationToken cancellationToken = default)
        => ExecuteRow(source, null, RowTerminal.LastOrDefault, cancellationToken);

    /// <summary>Reads the last row of the ordered query, or returns the default when empty asynchronously.</summary>
    /// <typeparam name="T">The source element type.</typeparam>
    /// <param name="source">The native NextORM query.</param>
    /// <param name="predicate">A server-translatable predicate applied to the whole source.</param>
    /// <param name="cancellationToken">A token to cancel execution.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentException">The source is not a native NextORM query.</exception>
    public static Task<T?> LastOrDefaultAsync<T>(
        this IQueryable<T> source, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        => ExecuteRow(source, RequirePredicate(predicate), RowTerminal.LastOrDefault, cancellationToken);
#pragma warning restore RS0026

    private static Expression<Func<T, bool>> RequirePredicate<T>(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return predicate;
    }

    private static void Validate<T>(IQueryable<T> source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is not INextormLinqQuery)
            throw new ArgumentException("The query must be a native NextORM query.", nameof(source));

        token.ThrowIfCancellationRequested();
    }

    private static QueryCommand<T> GetCommand<T>(IQueryable<T> source, CancellationToken token)
    {
        Validate(source, token);
        return source is INextormCommandQuery<T> native
            ? native.GetCommand()
            : throw new NotSupportedException("The NextORM LINQ query cannot be represented as a query command.");
    }

    private static Task<bool> ExecuteAny<T>(
        IQueryable<T> source, Expression<Func<T, bool>>? predicate, CancellationToken token)
    {
        Validate(source, token);
        return ObserveCancellation(((INextormQueryProvider)source.Provider).ExecuteAny(source.Expression, predicate, token), token);
    }

    private static Task<T?> ExecuteRow<T>(
        IQueryable<T> source, Expression<Func<T, bool>>? predicate, RowTerminal terminal, CancellationToken token)
    {
        Validate(source, token);
        return ObserveCancellation(((INextormQueryProvider)source.Provider).ExecuteRow(source.Expression, predicate, terminal, token), token);
    }

    private static async Task<T> ExecuteRequiredRow<T>(
        IQueryable<T> source, Expression<Func<T, bool>>? predicate, RowTerminal terminal, CancellationToken token)
        => (await ExecuteRow(source, predicate, terminal, token).ConfigureAwait(false))!;
}
