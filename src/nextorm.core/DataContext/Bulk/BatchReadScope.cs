namespace NextORM.Core;

// Producers, result shapes, and cleanup participate in the key; a matching consumer alone never
// selects a template. No statement, query command, or binding value is retained.
internal sealed class BatchReadScope : IEquatable<BatchReadScope>
{
    private readonly RoutePlan _route;
    private readonly MappingVariant _mapping;
    private readonly bool _joined;
    private readonly Producer[] _producers;
    private readonly BatchTemplateCache.Key[] _results;
    private readonly string[] _cleanup;
    private readonly int _hash;

    internal BatchReadScope(BatchRoute route, bool joined, List<BatchStatement> statements,
        BatchTemplateCache.Key[] results, List<BatchStatement>? cleanup)
    {
        _route = route.Plan;
        _mapping = route.Scope;
        _joined = joined;
        _results = results;
        _producers = new Producer[statements.Count];
        var hash = new HashCode();
        hash.Add(_route);
        hash.Add(_mapping);
        hash.Add(_joined);
        foreach (var result in results)
            hash.Add(result);

        for (var i = 0; i < _producers.Length; i++)
        {
            var statement = statements[i];
            var parameters = new Binding[statement.Parameters.Count];
            hash.Add(statement.Sql);
            for (var p = 0; p < parameters.Length; p++)
            {
                var parameter = statement.Parameters[p];
                var binding = new Binding(parameter.Name, parameter.Value?.GetType(), parameter.DbType, parameter.Precision, parameter.Scale);
                parameters[p] = binding;
                hash.Add(binding);
            }
            _producers[i] = new Producer(statement.Sql, parameters);
        }
        _cleanup = cleanup is null ? [] : new string[cleanup.Count];
        for (var i = 0; i < _cleanup.Length; i++)
        {
            // View cleanup has no bindings and runs in reverse creation order.
            var sql = cleanup![^(i + 1)].Sql;
            _cleanup[i] = sql;
            hash.Add(sql);
        }
        _hash = hash.ToHashCode();
    }

    internal BatchTemplateCache.EntryKey Entry(int index) => new(_results[index], this, index);

    public bool Equals(BatchReadScope? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null || _hash != other._hash || _route != other._route || _mapping != other._mapping
            || _joined != other._joined || _producers.Length != other._producers.Length
            || !_results.AsSpan().SequenceEqual(other._results)
            || !_cleanup.AsSpan().SequenceEqual(other._cleanup))
        {
            return false;
        }
        for (var i = 0; i < _producers.Length; i++)
        {
            ref var producer = ref _producers[i];
            ref var candidate = ref other._producers[i];
            if (producer.Sql != candidate.Sql || !producer.Bindings.AsSpan().SequenceEqual(candidate.Bindings))
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is BatchReadScope other && Equals(other);

    public override int GetHashCode() => _hash;

    private readonly record struct Producer(string Sql, Binding[] Bindings);

    private readonly record struct Binding(string Name, Type? ValueType, System.Data.DbType? DbType, byte? Precision, byte? Scale);
}
