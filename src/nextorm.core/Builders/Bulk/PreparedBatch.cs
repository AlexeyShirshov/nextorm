using System.Data;
using System.Globalization;

namespace NextORM.Core;

/// <summary>
/// An explicit batch with reusable SQL and result mappers. Preparation takes place in Nextorm;
/// it does not prepare statements on the server.
/// </summary>
public sealed class PreparedBatch
{
    private readonly IBatchExecutor _executor;
    private readonly PreparedBatchPlan _plan;
    private readonly IBatchResultMaterializer[] _materializers;

    internal PreparedBatch(IBatchExecutor executor, BatchPlan plan, IBatchResultMaterializer[] materializers)
    {
        _executor = executor;
        _plan = new PreparedBatchPlan(plan);
        _materializers = materializers;
    }

    /// <summary>Returns the SQL captured during preparation.</summary>
    public string ToSql() => _plan.ToSql();

    /// <summary>Executes the batch and buffers every result set.</summary>
    /// <param name="parameters">Values indexed by the batch's <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public BatchResult Execute(params object?[] parameters)
        => _executor.ExecuteBatchResults(_plan.Bind(parameters), _materializers);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers every result set.</summary>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync() => ExecuteAsync([], CancellationToken.None);

    /// <summary>Asynchronously executes a batch without runtime parameters and buffers every result set.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync(CancellationToken cancellationToken)
        => ExecuteAsync([], cancellationToken);

    /// <summary>Asynchronously executes the batch and buffers every result set.</summary>
    /// <param name="parameters">Values indexed by the batch's <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The buffered result sets in query order.</returns>
    public Task<BatchResult> ExecuteAsync(object?[] parameters, CancellationToken cancellationToken = default)
        => _executor.ExecuteBatchResultsAsync(_plan.Bind(parameters), _materializers, cancellationToken);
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
    {
        _executor = executor;
        _plan = new PreparedBatchPlan(plan);
        _mapper = mapper;
    }

    /// <summary>Returns the SQL captured during preparation.</summary>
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
        => _executor.StreamBatch(_plan.Bind(parameters), _mapper, cancellationToken);
}

internal sealed class PreparedBatchPlan
{
    private readonly BatchPlan _plan;
    private readonly RuntimeBinding[] _bindings;
    private readonly long _parameterCount;
    private readonly int _joinedParameterCount;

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

    internal string ToSql() => _plan.ToSql();

    internal BatchPlan Bind(object?[] parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.Length != _parameterCount)
            throw new ArgumentException($"The prepared batch requires {_parameterCount} runtime values, but received {parameters.Length}.", nameof(parameters));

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
                statements[currentStatement] = new BatchStatement(statement.Sql, boundParameters);
            }

            var template = boundParameters[binding.ParameterIndex];
            boundParameters[binding.ParameterIndex] = new Parameter(template.Name, parameters[binding.RuntimeIndex]);
        }

        return new BatchPlan(statements, _plan.Results, _plan.Route, _plan.UseJoinedCommand, _plan.Multiline,
            _plan.CacheExecutable, _plan.ResolvedManager, joinedParameterCount: _joinedParameterCount)
        {
            AccessRequirements = _plan.AccessRequirements,
        };
    }

    private readonly record struct RuntimeBinding(int StatementIndex, int ParameterIndex, int RuntimeIndex);
}
