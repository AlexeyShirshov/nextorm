using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// A query that has been compiled once and can be executed repeatedly.
/// </summary>
public interface IPreparedQueryCommand<TResult>
{
    /// <summary>
    /// Streams the result rows as an asynchronous sequence using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>An asynchronous sequence over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(IDataSession dataSession, params object[] @params) => dataSession.GetAsyncEnumerable<TResult>(this, CancellationToken.None, @params);
    /// <summary>
    /// Streams the result rows as an asynchronous sequence, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels the asynchronous enumeration.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>An asynchronous sequence over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(IDataSession dataSession, CancellationToken cancellationToken, params object[] @params)
    {
        var asyncEnumerator = CreateAsyncEnumerator(dataSession, cancellationToken, @params);

        return new ResultSetAsyncEnumerable<TResult>(asyncEnumerator);
    }
    /// <summary>
    /// Streams the result rows as a synchronous sequence.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A synchronous sequence over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerable<TResult> ToEnumerable(IDataSession dataSession, params object[]? @params) => dataSession.GetEnumerable(this, @params);
    /// <summary>
    /// Creates an asynchronous enumerator over the result rows using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>An asynchronous enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<TResult> CreateAsyncEnumerator(IDataSession dataSession, params object[]? @params) => CreateAsyncEnumerator(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Creates an asynchronous enumerator over the result rows, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels the opening and enumeration of the reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>An asynchronous enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<TResult> CreateAsyncEnumerator(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.CreateAsyncEnumerator(this, @params, cancellationToken);
    /// <summary>
    /// Creates a synchronous enumerator over the result rows.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A synchronous enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerator<TResult> CreateEnumerator(IDataSession dataSession, params object[]? @params) => dataSession.CreateEnumerator(this, @params);
    /// <summary>
    /// Creates a synchronous enumerator over the result rows using <see cref="CancellationToken.None"/> to open the reader.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing a synchronous enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IEnumerator<TResult>> CreateEnumeratorAsync(IDataSession dataSession, params object[]? @params) => CreateEnumeratorAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Creates a synchronous enumerator over the result rows, awaiting the reader open with a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels the opening of the reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing a synchronous enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IEnumerator<TResult>> CreateEnumeratorAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.CreateEnumeratorAsync(this, @params, cancellationToken);
    /// <summary>
    /// Materializes the result rows into a list using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the materialized result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<List<TResult>> ToListAsync(IDataSession dataSession, params object[]? @params) => ToListAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Materializes the result rows into a list, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result rows.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the materialized result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<List<TResult>> ToListAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.ToListAsync(this, @params, cancellationToken);
    /// <summary>
    /// Materializes the result rows into a list.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The materialized result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public List<TResult> ToList(IDataSession dataSession, params ReadOnlySpan<object?> @params) => dataSession.ToList(this, @params);
    /// <summary>
    /// Executes the query and returns its scalar value using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the scalar value, or <see langword="null"/> when none was returned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, params object[]? @params) => ExecuteScalarAsync(dataSession, throwIfNull, CancellationToken.None, @params);
    /// <summary>
    /// Executes the query and returns its scalar value, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="cancellationToken">Cancels execution of the query.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the scalar value, or <see langword="null"/> when none was returned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, CancellationToken cancellationToken, params object[]? @params) => dataSession.ExecuteScalar(this, @params, throwIfNull, cancellationToken);
    /// <summary>
    /// Executes the query and returns its scalar value.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The scalar value, or <see langword="null"/> when none was returned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult? ExecuteScalar(IDataSession dataSession, bool throwIfNull, params ReadOnlySpan<object?> @params) => dataSession.ExecuteScalar(this, @params, throwIfNull);
    /// <summary>
    /// Returns the first result row, throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The first result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult First(IDataSession dataSession, params ReadOnlySpan<object?> @params) => dataSession.First(this, @params);
    /// <summary>
    /// Returns the first result row asynchronously using <see cref="CancellationToken.None"/>, throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> FirstAsync(IDataSession dataSession, params object[]? @params) => FirstAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Returns the first result row asynchronously, honouring a cancellation token and throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> FirstAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.FirstAsync(this, @params, cancellationToken);
    /// <summary>
    /// Returns the first result row, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult? FirstOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params) => dataSession.FirstOrDefault(this, @params);
    /// <summary>
    /// Returns the first result row asynchronously using <see cref="CancellationToken.None"/>, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, params object[]? @params) => FirstOrDefaultAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Returns the first result row asynchronously, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.FirstOrDefaultAsync(this, @params, cancellationToken);
    /// <summary>
    /// Returns the single result row, throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The single result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult Single(IDataSession dataSession, params ReadOnlySpan<object?> @params) => dataSession.Single(this, @params);
    /// <summary>
    /// Returns the single result row asynchronously using <see cref="CancellationToken.None"/>, throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> SingleAsync(IDataSession dataSession, params object[]? @params) => SingleAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Returns the single result row asynchronously, honouring a cancellation token and throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> SingleAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.SingleAsync(this, @params, cancellationToken);
    /// <summary>
    /// Returns the single result row, or the default value when the query returns none, throwing when it returns more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult? SingleOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params) => dataSession.SingleOrDefault(this, @params);
    /// <summary>
    /// Returns the single result row asynchronously using <see cref="CancellationToken.None"/>, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, params object[]? @params) => SingleOrDefaultAsync(dataSession, CancellationToken.None, @params);
    /// <summary>
    /// Returns the single result row asynchronously, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params) => dataSession.SingleOrDefaultAsync(this, @params, cancellationToken);
}
