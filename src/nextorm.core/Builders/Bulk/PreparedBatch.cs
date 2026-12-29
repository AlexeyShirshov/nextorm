using System.Data;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// An explicit batch with reusable SQL and result mappers. Preparation takes place in Nextorm;
/// it does not prepare statements on the server.
/// </summary>
public sealed class PreparedBatch
{
    private readonly IBatchExecutor? _executor;
    private readonly PreparedBatchPlan? _plan;
    private readonly IBatchResultMaterializer[]? _materializers;
    private readonly DataSession.PreparedVariantBatch? _scoped;

    internal PreparedBatch(DataSession.PreparedVariantBatch scoped) => _scoped = scoped;

    internal PreparedBatch(IBatchExecutor executor, BatchPlan plan, IBatchResultMaterializer[] materializers)
        : this(executor, [], plan, materializers)
    {
    }

    internal PreparedBatch(IBatchExecutor executor, IReadOnlyList<BatchStepSpec> steps, BatchPlan plan,
        IBatchResultMaterializer[] materializers)
    {
        _executor = executor;
        _plan = plan.PreparedDeferred ? new PreparedBatchPlan(executor, steps, plan) : new PreparedBatchPlan(plan);
        _materializers = materializers;
    }

    /// <summary>Returns the SQL captured during preparation, or renders the SQL for a deferred bulk-insert CTE batch after authorization without executing it.</summary>
    public string ToSql() => _plan?.ToSql() ??
        throw new InvalidOperationException("An AcrossBuckets batch has no single rendered SQL form.");

    /// <summary>Executes the batch and buffers every result set.</summary>
    /// <param name="parameters">Values in <c>SqlFunctions.Parameter</c> index order. For a scoped batch,
    /// supply one value per variant, in variant order, for each index.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public BatchResult Execute(params object?[] parameters)
        => _scoped is { } scoped
            ? scoped.Execute(parameters)
            : _executor!.ExecuteBatchResults(_plan!.Bind(parameters), _materializers!);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers every result set.</summary>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync() => ExecuteAsync([], CancellationToken.None);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers every result set.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync(CancellationToken cancellationToken)
        => ExecuteAsync([], cancellationToken);

    /// <summary>Asynchronously executes the batch and buffers every result set.</summary>
    /// <param name="parameters">Values in <c>SqlFunctions.Parameter</c> index order. For a scoped batch,
    /// supply one value per variant, in variant order, for each index.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync(object?[] parameters, CancellationToken cancellationToken = default)
        => _scoped is { } scoped
            ? scoped.ExecuteAsync(parameters, cancellationToken)
            : _executor!.ExecuteBatchResultsAsync(_plan!.Bind(parameters), _materializers!, cancellationToken);
}

/// <summary>
/// A single-result batch with reusable SQL and a result mapper. Preparation takes place in Nextorm;
/// it does not prepare statements on the server.
/// </summary>
/// <typeparam name="TResult">The projected row type.</typeparam>
public sealed class PreparedBatchQuery<TResult>
{
    private readonly IBatchExecutor _executor;
    private readonly PreparedBatchPlan _plan;
    private readonly Func<IDataRecord, TResult> _mapper;

    internal PreparedBatchQuery(IBatchExecutor executor, BatchPlan plan, Func<IDataRecord, TResult> mapper)
        : this(executor, [], plan, mapper)
    {
    }

    internal PreparedBatchQuery(IBatchExecutor executor, IReadOnlyList<BatchStepSpec> steps, BatchPlan plan,
        Func<IDataRecord, TResult> mapper)
    {
        _executor = executor;
        _plan = plan.PreparedDeferred ? new PreparedBatchPlan(executor, steps, plan) : new PreparedBatchPlan(plan);
        _mapper = mapper;
    }

    /// <summary>Returns the SQL captured during preparation, or renders the SQL for a deferred bulk-insert CTE batch after authorization without executing it.</summary>
    public string ToSql() => _plan.ToSql();

    /// <summary>Executes the batch and buffers the result rows.</summary>
    /// <param name="parameters">Values indexed by the query's <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <returns>The buffered rows in result-set order.</returns>
    public List<TResult> ToList(params object?[] parameters)
        => _executor.ExecuteBatch(_plan.Bind(parameters), _mapper);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers the result rows.</summary>
    /// <returns>The buffered rows in result-set order.</returns>
    public Task<List<TResult>> ToListAsync() => ToListAsync([], CancellationToken.None);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers the result rows.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered rows in result-set order.</returns>
    public Task<List<TResult>> ToListAsync(CancellationToken cancellationToken)
        => ToListAsync([], cancellationToken);

    /// <summary>Asynchronously executes the batch and buffers the result rows.</summary>
    /// <param name="parameters">Values indexed by the query's <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered rows in result-set order.</returns>
    public Task<List<TResult>> ToListAsync(object?[] parameters, CancellationToken cancellationToken = default)
        => _executor.ExecuteBatchAsync(_plan.Bind(parameters), _mapper, cancellationToken);

    /// <summary>Streams the result of a batch without runtime parameters.</summary>
    /// <returns>An asynchronous sequence that executes the batch when enumeration starts.</returns>
    public IAsyncEnumerable<TResult> ToAsyncEnumerable() => ToAsyncEnumerable([], CancellationToken.None);

    /// <summary>Streams the result of a batch without runtime parameters.</summary>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>An asynchronous sequence that executes the batch when enumeration starts.</returns>
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(CancellationToken cancellationToken)
        => ToAsyncEnumerable([], cancellationToken);

    /// <summary>Streams the batch's result rows.</summary>
    /// <param name="parameters">Values indexed by the query's <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>An asynchronous sequence that executes the batch when enumeration starts.</returns>
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(object?[] parameters, CancellationToken cancellationToken = default)
    {
        _plan.ValidateParameters(parameters);
        if (_plan.IsDeferred || (_executor is DataSession db && db.HasEntityAccessPolicy))
            return StreamEachEnumeration(parameters, cancellationToken);

        return _executor.StreamBatch(_plan.Bind(parameters), _mapper, cancellationToken);
    }

    private async IAsyncEnumerable<TResult> StreamEachEnumeration(object?[] parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var bound = _plan.Bind(parameters);
        await foreach (var row in _executor.StreamBatch(bound, _mapper, cancellationToken).ConfigureAwait(false))
            yield return row;
    }
}

internal sealed class PreparedBatchPlan
{
    private readonly BatchPlan _plan;
    private readonly RuntimeBinding[] _bindings;
    private readonly long _parameterCount;
    private readonly int _joinedParameterCount;
    private readonly IBatchExecutor? _deferredExecutor;
    private readonly IReadOnlyList<BatchStepSpec>? _deferredSteps;
    private readonly Dictionary<ExpressionKey, object?>? _capturedValues;

    internal PreparedBatchPlan(BatchPlan plan)
    {
        _plan = plan;
        var bindings = new List<RuntimeBinding>();
        var runtimeIndexes = new HashSet<int>();
        var joinedParameterCount = 0;
        for (var statementIndex = 0; statementIndex < plan.Statements.Count; statementIndex++)
        {
            var parameters = plan.Statements[statementIndex].Parameters;
            for (var parameterIndex = 0; parameterIndex < parameters.Count; parameterIndex++)
            {
                var name = parameters[parameterIndex].Name;
                if (!NormParam.IsName(name))
                {
                    joinedParameterCount++;
                    continue;
                }

                var index = int.Parse(name.AsSpan(NormParam.Prefix.Length), CultureInfo.InvariantCulture);
                bindings.Add(new RuntimeBinding(statementIndex, parameterIndex, index));
                _parameterCount = Math.Max(_parameterCount, (long)index + 1);
                if (runtimeIndexes.Add(index))
                    joinedParameterCount++;
            }
        }

        _bindings = bindings.ToArray();
        _joinedParameterCount = joinedParameterCount;
    }

    internal PreparedBatchPlan(IBatchExecutor executor, IReadOnlyList<BatchStepSpec> steps, BatchPlan shapePlan)
        : this(shapePlan)
    {
        _deferredExecutor = executor;
        _deferredSteps = steps;
        _capturedValues = new Dictionary<ExpressionKey, object?>();
        foreach (var statement in shapePlan.Statements)
        {
            foreach (var parameter in statement.Parameters)
            {
                if (parameter.CapturedKey is { } key)
                    _capturedValues[key] = parameter.Value;
            }
        }
    }

    internal bool IsDeferred => _deferredExecutor is not null;

    internal string ToSql()
    {
        if (_deferredExecutor is null)
            return _plan.ToSql();

        var plan = _deferredExecutor.RenderPreparedBatchExecution(_deferredSteps!);
        ApplyCapturedValues(plan);
        return plan.ToSql();
    }

    internal void ValidateParameters(object?[] parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.Length != _parameterCount)
            throw new ArgumentException($"The prepared batch requires {_parameterCount} runtime values, but received {parameters.Length}.", nameof(parameters));
    }

    internal BatchPlan Bind(object?[] parameters)
    {
        ValidateParameters(parameters);
        return BindValidated(parameters);
    }

    internal long ParameterCount => _parameterCount;

    internal BatchPlan BindValidated(object?[] parameters)
    {
        if (_deferredExecutor is not null)
            return BindDeferred(parameters);

        if (_bindings.Length == 0)
            return _plan;

        var statements = _plan.Statements.ToArray();
        var currentStatement = -1;
        Parameter[] boundParameters = [];
        foreach (var binding in _bindings)
        {
            if (binding.StatementIndex != currentStatement)
            {
                currentStatement = binding.StatementIndex;
                var statement = statements[currentStatement];
                boundParameters = statement.Parameters.ToArray();
                statements[currentStatement] = new BatchStatement(statement.Sql, boundParameters, statement.RawParameters);
            }

            var template = boundParameters[binding.ParameterIndex];
            boundParameters[binding.ParameterIndex] = new Parameter(template.Name, parameters[binding.RuntimeIndex]);
        }

        return new BatchPlan(statements, _plan.Results, _plan.Route, _plan.UseJoinedCommand, _plan.Multiline,
            _plan.CacheExecutable, _plan.ResolvedManager, joinedParameterCount: _joinedParameterCount,
            drainTrailingEffects: _plan.DrainTrailingEffects)
        {
            AccessRequirements = _plan.AccessRequirements,
        };
    }

    private BatchPlan BindDeferred(object?[] parameters)
    {
        var plan = _deferredExecutor!.RenderPreparedBatchExecution(_deferredSteps!);
        ApplyCapturedValues(plan);

        var joinedParameterCount = 0;
        HashSet<int>? runtimeIndexes = null;
        foreach (var statement in plan.Statements)
        {
            foreach (var parameter in statement.Parameters)
            {
                if (!NormParam.IsName(parameter.Name))
                    continue;
                var index = int.Parse(parameter.Name.AsSpan(NormParam.Prefix.Length), CultureInfo.InvariantCulture);
                if ((uint)index >= (uint)parameters.Length)
                    throw new ArgumentException($"The prepared batch parameter index {index} has no runtime value.", nameof(parameters));
                parameter.Value = parameters[index];
                if ((runtimeIndexes ??= new HashSet<int>()).Add(index))
                    joinedParameterCount++;
            }
        }

        return new BatchPlan(plan.Statements, plan.Results, plan.Route, plan.UseJoinedCommand, plan.Multiline,
            plan.CacheExecutable, plan.ResolvedManager, joinedParameterCount: joinedParameterCount,
            drainTrailingEffects: plan.DrainTrailingEffects)
        {
            AccessRequirements = plan.AccessRequirements,
            ExecutionGrant = plan.ExecutionGrant,
        };
    }

    private void ApplyCapturedValues(BatchPlan plan)
    {
        if (_capturedValues is not { Count: > 0 })
            return;

        foreach (var statement in plan.Statements)
        {
            foreach (var parameter in statement.Parameters)
            {
                if (parameter.CapturedKey is { } key && _capturedValues.TryGetValue(key, out var value))
                    parameter.Value = value;
            }
        }
    }

    private readonly record struct RuntimeBinding(int StatementIndex, int ParameterIndex, int RuntimeIndex);
}
