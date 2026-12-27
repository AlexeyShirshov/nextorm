namespace NextORM.Core;

/// <summary>A query prepared for repeated execution that materializes results.</summary>
/// <typeparam name="TResult">The type of a result row.</typeparam>
public interface IPreparedBufferedQueryCommand<TResult>
{
    /// <summary>
    /// Materializes the result rows into a list using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the materialized result rows.</returns>
    Task<List<TResult>> ToListAsync(IDataSession dataSession, params object[]? @params);

    /// <summary>
    /// Materializes the result rows into a list, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result rows.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the materialized result rows.</returns>
    Task<List<TResult>> ToListAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params);

    /// <summary>
    /// Materializes the result rows into a list.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The materialized result rows.</returns>
    List<TResult> ToList(IDataSession dataSession, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Executes the query and returns its scalar value using <see cref="CancellationToken.None"/>.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the scalar value, or <see langword="null"/> when none was returned.</returns>
    Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, params object[]? @params);

    /// <summary>
    /// Executes the query and returns its scalar value, honouring a cancellation token.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="cancellationToken">Cancels execution of the query.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the scalar value, or <see langword="null"/> when none was returned.</returns>
    Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, CancellationToken cancellationToken, params object[]? @params);

    /// <summary>
    /// Executes the query and returns its scalar value.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="throwIfNull">Whether to throw when the scalar is <see langword="null"/> instead of returning it.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The scalar value, or <see langword="null"/> when none was returned.</returns>
    TResult? ExecuteScalar(IDataSession dataSession, bool throwIfNull, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Returns the first result row, throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The first result row.</returns>
    TResult First(IDataSession dataSession, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Returns the first result row asynchronously using <see cref="CancellationToken.None"/>, throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row.</returns>
    Task<TResult> FirstAsync(IDataSession dataSession, params object[]? @params);

    /// <summary>
    /// Returns the first result row asynchronously, honouring a cancellation token and throwing when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row.</returns>
    Task<TResult> FirstAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params);

    /// <summary>
    /// Returns the first result row, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    TResult? FirstOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Returns the first result row asynchronously using <see cref="CancellationToken.None"/>, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, params object[]? @params);

    /// <summary>
    /// Returns the first result row asynchronously, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the first result row, or the default value of <typeparamref name="TResult"/>.</returns>
    Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params);

    /// <summary>
    /// Returns the single result row, throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The single result row.</returns>
    TResult Single(IDataSession dataSession, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Returns the single result row asynchronously using <see cref="CancellationToken.None"/>, throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row.</returns>
    Task<TResult> SingleAsync(IDataSession dataSession, params object[]? @params);

    /// <summary>
    /// Returns the single result row asynchronously, honouring a cancellation token and throwing when the query returns none or more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row.</returns>
    Task<TResult> SingleAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params);

    /// <summary>
    /// Returns the single result row, or the default value when the query returns none, throwing when it returns more than one.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query.</param>
    /// <returns>The single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    TResult? SingleOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params);

    /// <summary>
    /// Returns the single result row asynchronously using <see cref="CancellationToken.None"/>, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, params object[]? @params);

    /// <summary>
    /// Returns the single result row asynchronously, or the default value when the query returns none.
    /// </summary>
    /// <param name="dataSession">The context that supplies the underlying row reader.</param>
    /// <param name="cancellationToken">Cancels reading of the result row.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/> for none.</param>
    /// <returns>A task producing the single result row, or the default value of <typeparamref name="TResult"/>.</returns>
    Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params);
}

internal sealed class PreparedBufferedQueryCommand<TResult>(IPreparedQueryCommand<TResult> command)
    : IPreparedBufferedQueryCommand<TResult>
{
    internal IPreparedQueryCommand<TResult> Command { get; } = command;

    public Task<List<TResult>> ToListAsync(IDataSession dataSession, params object[]? @params)
        => Command.ToListAsync(dataSession, @params);

    public Task<List<TResult>> ToListAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params)
        => Command.ToListAsync(dataSession, cancellationToken, @params);

    public List<TResult> ToList(IDataSession dataSession, params ReadOnlySpan<object?> @params)
        => Command.ToList(dataSession, @params);

    public Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, params object[]? @params)
        => Command.ExecuteScalarAsync(dataSession, throwIfNull, @params);

    public Task<TResult?> ExecuteScalarAsync(IDataSession dataSession, bool throwIfNull, CancellationToken cancellationToken, params object[]? @params)
        => Command.ExecuteScalarAsync(dataSession, throwIfNull, cancellationToken, @params);

    public TResult? ExecuteScalar(IDataSession dataSession, bool throwIfNull, params ReadOnlySpan<object?> @params)
        => Command.ExecuteScalar(dataSession, throwIfNull, @params);

    public TResult First(IDataSession dataSession, params ReadOnlySpan<object?> @params)
        => Command.First(dataSession, @params);

    public Task<TResult> FirstAsync(IDataSession dataSession, params object[]? @params)
        => Command.FirstAsync(dataSession, @params);

    public Task<TResult> FirstAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params)
        => Command.FirstAsync(dataSession, cancellationToken, @params);

    public TResult? FirstOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params)
        => Command.FirstOrDefault(dataSession, @params);

    public Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, params object[]? @params)
        => Command.FirstOrDefaultAsync(dataSession, @params);

    public Task<TResult?> FirstOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params)
        => Command.FirstOrDefaultAsync(dataSession, cancellationToken, @params);

    public TResult Single(IDataSession dataSession, params ReadOnlySpan<object?> @params)
        => Command.Single(dataSession, @params);

    public Task<TResult> SingleAsync(IDataSession dataSession, params object[]? @params)
        => Command.SingleAsync(dataSession, @params);

    public Task<TResult> SingleAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params)
        => Command.SingleAsync(dataSession, cancellationToken, @params);

    public TResult? SingleOrDefault(IDataSession dataSession, params ReadOnlySpan<object?> @params)
        => Command.SingleOrDefault(dataSession, @params);

    public Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, params object[]? @params)
        => Command.SingleOrDefaultAsync(dataSession, @params);

    public Task<TResult?> SingleOrDefaultAsync(IDataSession dataSession, CancellationToken cancellationToken, params object[]? @params)
        => Command.SingleOrDefaultAsync(dataSession, cancellationToken, @params);
}
