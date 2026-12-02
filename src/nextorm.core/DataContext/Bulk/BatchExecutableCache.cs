using System.Data;
using System.Data.Common;

namespace NextORM.Core;

// Only idle executables are stored here. Removing one under the gate checks it out exclusively,
// and closing/resetting a connection retires its bucket without touching active readers.
internal sealed class BatchExecutableCache
{
    private const int CapacityPerConnection = 8;
    private static long _generation;
    private readonly Lock _gate = new();
    private readonly Dictionary<DbConnection, Bucket> _connections = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;
    private int _hits;

    internal int Hits => Volatile.Read(ref _hits);

    internal static void InvalidateAll() => Interlocked.Increment(ref _generation);

    internal Executable? Take(DbConnection connection, BatchPlan plan, bool native, out Bucket? bucket)
    {
        var generation = Volatile.Read(ref _generation);
        List<Executable>? retired = null;
        Executable? executable = null;
        lock (_gate)
        {
            bucket = null;
            if (_disposed || (connection.State & ConnectionState.Open) == 0)
                return null;

            if (_connections.TryGetValue(connection, out var current) && current.Generation != generation)
                retired = Remove(current);

            if (!_connections.TryGetValue(connection, out bucket))
            {
                bucket = new Bucket(connection, generation);
                connection.StateChange += OnConnectionStateChange;
                _connections.Add(connection, bucket);
            }
            else
            {
                for (var index = bucket.Idle.Count - 1; index >= 0; index--)
                {
                    if (!bucket.Idle[index].Matches(plan, native))
                        continue;
                    executable = bucket.Idle[index];
                    bucket.Idle.RemoveAt(index);
                    Interlocked.Increment(ref _hits);
                    break;
                }
            }
        }

        DisposeAll(retired);
        return executable;
    }

    internal bool TryReturn(Bucket bucket, Executable executable, BatchPlan plan)
    {
        Executable? evicted = null;
        lock (_gate)
        {
            if (bucket.Retired || bucket.Generation != Volatile.Read(ref _generation)
                || (bucket.Connection.State & ConnectionState.Open) == 0)
            {
                return false;
            }

            foreach (var entry in bucket.Idle)
                if (entry.Matches(plan, executable.Batch is not null))
                    return false;

            if (bucket.Idle.Count == CapacityPerConnection)
            {
                evicted = bucket.Idle[0];
                bucket.Idle.RemoveAt(0);
            }
            bucket.Idle.Add(executable);
        }

        evicted?.Dispose();
        return true;
    }

    internal void Clear(bool disposing)
    {
        List<Executable> retired = [];
        lock (_gate)
        {
            _disposed |= disposing;
            foreach (var bucket in _connections.Values)
            {
                Retire(bucket);
                retired.AddRange(bucket.Idle);
                bucket.Idle.Clear();
            }
            _connections.Clear();
        }

        DisposeAll(retired);
    }

    private void OnConnectionStateChange(object sender, StateChangeEventArgs args)
    {
        if (sender is not DbConnection connection || (args.CurrentState & ConnectionState.Open) != 0)
            return;

        List<Executable>? retired = null;
        lock (_gate)
        {
            if (_connections.TryGetValue(connection, out var bucket))
                retired = Remove(bucket);
        }

        DisposeAll(retired);
    }

    private List<Executable> Remove(Bucket bucket)
    {
        Retire(bucket);
        _connections.Remove(bucket.Connection);
        return bucket.Idle;
    }

    private void Retire(Bucket bucket)
    {
        bucket.Retired = true;
        bucket.Connection.StateChange -= OnConnectionStateChange;
    }

    private static void DisposeAll(List<Executable>? executables)
    {
        if (executables is null)
            return;

        foreach (var executable in executables)
            executable.Dispose();
        executables.Clear();
    }

    internal sealed class Bucket(DbConnection connection, long generation)
    {
        internal DbConnection Connection { get; } = connection;
        internal long Generation { get; } = generation;
        internal List<Executable> Idle { get; } = [];
        internal bool Retired { get; set; }
    }

    internal sealed class Executable : IDisposable, IAsyncDisposable
    {
        private readonly StatementShape[]? _statements;
        private readonly Type?[]? _resultTypes;
        private readonly bool _multiline;
        private readonly RoutePlan _route;
        private readonly MappingVariant _mapping;
        private readonly CommandKind _kind;

        internal Executable(DbBatch? batch, DbCommand? command, BatchPlan? cacheShape)
        {
            Batch = batch;
            Command = command;
            if (cacheShape is null)
                return;

            _multiline = cacheShape.Multiline;
            _route = cacheShape.Route.Plan;
            _mapping = cacheShape.Route.Scope;
            _kind = cacheShape.Route.Kind;
            _statements = new StatementShape[cacheShape.Statements.Count];
            for (var i = 0; i < _statements.Length; i++)
            {
                var statement = cacheShape.Statements[i];
                var parameters = new ParameterShape[statement.Parameters.Count];
                for (var p = 0; p < parameters.Length; p++)
                    parameters[p] = ParameterShape.From(statement.Parameters[p]);
                _statements[i] = new StatementShape(statement.Sql, parameters);
            }
            _resultTypes = new Type?[cacheShape.Results.Count];
            for (var i = 0; i < _resultTypes.Length; i++)
                _resultTypes[i] = cacheShape.Results[i].Query.ResultType;
        }

        internal DbBatch? Batch { get; }
        internal DbCommand? Command { get; }

        internal bool Matches(BatchPlan plan, bool native)
        {
            if ((Batch is not null) != native || _multiline != plan.Multiline || _route != plan.Route.Plan
                || _mapping != plan.Route.Scope || _kind != plan.Route.Kind
                || _statements is null || _statements.Length != plan.Statements.Count
                || _resultTypes is null || _resultTypes.Length != plan.Results.Count)
            {
                return false;
            }

            for (var i = 0; i < _statements.Length; i++)
            {
                var current = plan.Statements[i];
                var cached = _statements[i];
                if (cached.Sql != current.Sql || cached.Parameters.Length != current.Parameters.Count)
                    return false;
                for (var p = 0; p < cached.Parameters.Length; p++)
                    if (cached.Parameters[p] != ParameterShape.From(current.Parameters[p]))
                        return false;
            }

            for (var i = 0; i < _resultTypes.Length; i++)
                if (_resultTypes[i] != plan.Results[i].Query.ResultType)
                    return false;

            return true;
        }

        internal DbDataReader ExecuteReader()
        {
            using var activity = QueryActivities.Source.StartActivity(QueryActivities.BatchExecute);
            return Batch is { } batch ? batch.ExecuteReader() : Command!.ExecuteReader();
        }

        internal Task<DbDataReader> ExecuteReaderAsync(CancellationToken token)
            => Batch is { } batch ? batch.ExecuteReaderAsync(token) : Command!.ExecuteReaderAsync(token);

        internal void ResetBindings(bool recreateParameterizedBatchCommands)
        {
            if (Batch is { } batch)
            {
                if (batch.Transaction is not null)
                    batch.Transaction = null;
                var commands = batch.BatchCommands;
                for (var i = 0; i < commands.Count; i++)
                {
                    var child = commands[i];
                    if (recreateParameterizedBatchCommands && child.Parameters.Count > 0)
                    {
                        var replacement = batch.CreateBatchCommand();
                        replacement.CommandText = child.CommandText;
                        commands[i] = replacement;
                    }
                    else
                    {
                        child.Parameters.Clear();
                    }
                }
            }
            else if (Command is { } command)
            {
                if (command.Transaction is not null)
                    command.Transaction = null;
                command.Parameters.Clear();
            }
        }

        public void Dispose()
        {
            Batch?.Dispose();
            Command?.Dispose();
        }

        public ValueTask DisposeAsync() => Batch is { } batch ? batch.DisposeAsync() : Command!.DisposeAsync();

        private readonly record struct StatementShape(string Sql, ParameterShape[] Parameters);

        private readonly record struct ParameterShape(string Name, Type? ValueType)
        {
            internal static ParameterShape From(Parameter parameter) => new(parameter.Name, parameter.Value?.GetType());
        }
    }
}
