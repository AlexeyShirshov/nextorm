namespace NextORM.Core;

/// <summary>
/// A prepared handle for a query whose <c>WITH</c> carries a deferred bulk-insert CTE body. It does not
/// own a rendered statement or an authorization grant: every execution asks the context that actually
/// runs it to prepare an uncached, freshly authorized plan, which is where the application's source is
/// materialized. This keeps preparation (including <c>PrepareBuffered</c>/<c>PrepareStreaming</c> and
/// any later reuse) from enumerating the source or reusing a decision made at composition time.
/// </summary>
/// <typeparam name="TResult">The projected result type of the enclosing query.</typeparam>
internal interface IDeferredBulkCtePreparedQueryCommand<TResult> : IPreparedQueryCommand<TResult>
{
    /// <summary>
    /// Builds one execution-local prepared plan on <paramref name="context"/>: the context demands the
    /// complete access requirements before preparation renders the CTE body, so the source is not
    /// enumerated until the decision for this execution exists.
    /// </summary>
    /// <param name="context">The context that will execute the statement.</param>
    /// <returns>The execution-local prepared plan.</returns>
    IPreparedQueryCommand<TResult> PrepareExecution(IDataContext context);

    /// <summary>The entity/operation pairs the statement will require, collected without reading the source.</summary>
    /// <returns>The statement's access requirements.</returns>
    EntityAccessRequirements DescribeAccess();
}

/// <summary>Typed deferred handle returned for a query carrying a deferred bulk-insert CTE.</summary>
/// <typeparam name="TResult">The projected result type.</typeparam>
internal sealed class DeferredBulkCteQueryCommand<TResult> : IDeferredBulkCtePreparedQueryCommand<TResult>
{
    private readonly QueryCommand<TResult> _command;
    private readonly bool _createEnumerator;
    private readonly bool _streamingRows;
    private readonly IReadOnlyDictionary<CteMutation, object>? _snapshots;

    internal DeferredBulkCteQueryCommand(
        QueryCommand<TResult> command,
        bool createEnumerator,
        bool streamingRows,
        IReadOnlyDictionary<CteMutation, object>? snapshots = null)
    {
        _command = command;
        _createEnumerator = createEnumerator;
        _streamingRows = streamingRows;
        _snapshots = snapshots;
    }

    public IPreparedQueryCommand<TResult> PrepareExecution(IDataContext context)
    {
        if (context is not DataContext db)
            throw new NotSupportedException(
                "A data-modifying CTE is only supported by a database-backed context.");

        return db.PrepareDeferredBulkCteExecution(_command, _createEnumerator, _streamingRows, _snapshots);
    }

    public EntityAccessRequirements DescribeAccess() => EntityAccessRequirements.ForQuery(_command);
}

/// <summary>Boxed deferred handle for a runtime-typed query carrying a deferred bulk-insert CTE.</summary>
internal sealed class DeferredBulkCteObjectQueryCommand : IDeferredBulkCtePreparedQueryCommand<object?>
{
    private readonly QueryCommand _command;
    private readonly bool _createEnumerator;
    private readonly IReadOnlyDictionary<CteMutation, object>? _snapshots;

    internal DeferredBulkCteObjectQueryCommand(
        QueryCommand command,
        bool createEnumerator,
        IReadOnlyDictionary<CteMutation, object>? snapshots = null)
    {
        _command = command;
        _createEnumerator = createEnumerator;
        _snapshots = snapshots;
    }

    public IPreparedQueryCommand<object?> PrepareExecution(IDataContext context)
    {
        if (context is not DataContext db)
            throw new NotSupportedException(
                "A data-modifying CTE is only supported by a database-backed context.");

        return db.PrepareDeferredBulkCteExecution(_command, _createEnumerator, _snapshots);
    }

    public EntityAccessRequirements DescribeAccess() => EntityAccessRequirements.ForQuery(_command);
}
