using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Prepared-time evaluation plan for the captured-collection value sites of one predicate clause
/// (#535). The collection evaluator and its stability bit are built once from the source expression
/// during fresh preparation; the per-execution refresh then reads the live collection value through
/// the compiled accessor and rebuilds the shape/partitions without walking the expression tree.
/// </summary>
internal sealed class InValuesRefreshRuntime
{
    internal sealed class Result(
        Dictionary<Expression, InValuesPartition>? partitions,
        Dictionary<Expression, List<LookupEntry>>? lookupPartitions,
        InValuesShape? shape,
        bool allValuesStable)
    {
        internal Dictionary<Expression, InValuesPartition>? Partitions { get; } = partitions;
        internal Dictionary<Expression, List<LookupEntry>>? LookupPartitions { get; } = lookupPartitions;
        internal InValuesShape? Shape { get; } = shape;
        internal int ShapeHash => Shape?.GetHashCode() ?? 0;
        internal bool AllValuesStable { get; } = allValuesStable;
    }

    private readonly QueryCommand _command;
    private readonly InValues.ValueSite[] _sites;
    private readonly Func<object?>[] _accessors;
    private readonly bool[] _stable;
    private readonly bool[] _legacyCacheSeeded;

    private InValuesRefreshRuntime(QueryCommand command, InValues.ValueSite[] sites, Func<object?>[] accessors, bool[] stable)
    {
        _command = command;
        _sites = sites;
        _accessors = accessors;
        _stable = stable;
        _legacyCacheSeeded = new bool[sites.Length];
    }

    internal InValues.ValueSite[] Sites => _sites;

    internal static InValuesRefreshRuntime? Build(QueryCommand command, InValues.ValueSite[]? sites)
    {
        if (sites is not { Length: > 0 })
            return null;

        var accessors = new Func<object?>[sites.Length];
        var stable = new bool[sites.Length];
        for (var i = 0; i < sites.Length; i++)
        {
            var collection = sites[i].Collection;
            stable[i] = InValues.IsStableValueExpression(collection);
            if (collection is ConstantExpression constant)
            {
                var value = constant.Value;
                accessors[i] = () => value;
            }
            else
            {
                accessors[i] = Expression.Lambda<Func<object?>>(
                    Expression.Convert(collection, typeof(object))).Compile();
            }
        }

        return new InValuesRefreshRuntime(command, sites, accessors, stable);
    }

    internal static InValuesRefreshRuntime? EvaluateOrBuild(
        QueryCommand command, InValues.ValueSite[]? sites, ref InValuesRefreshRuntime? runtime)
    {
        if (sites is not { Length: > 0 })
            return null;

        runtime ??= Build(command, sites);
        return runtime;
    }

    internal Result Evaluate(bool rejectTupleInValues, bool seedLegacyCache = false)
    {
        if (rejectTupleInValues)
            InValues.ShapeCollector.ThrowIfTupleValueSite(_sites);

        Dictionary<Expression, InValuesPartition>? partitions = null;
        Dictionary<Expression, List<LookupEntry>>? lookups = null;
        List<int>? tokens = null;
        var allStable = true;

        for (var i = 0; i < _sites.Length; i++)
        {
            var site = _sites[i];
            object? collection;
            if (seedLegacyCache && !_legacyCacheSeeded[i] && site.Collection is not ConstantExpression)
            {
                // Preserve the existing public InValuesCache contract: the first fresh evaluation
                // registers the compiled collection accessor under its expression shape. Refresh
                // and reuse never re-enter this path.
                collection = InValuesEvaluator.Evaluate(site.Collection, _command);
                _legacyCacheSeeded[i] = true;
            }
            else
            {
                collection = _accessors[i]();
            }
            if (!_stable[i])
                allStable = false;

            if (site.IsLookup)
            {
                var entries = DictionaryLookup.ToEntries(collection);
                if (site.Node is { } lookupNode)
                {
                    lookups ??= new Dictionary<Expression, List<LookupEntry>>(ReferenceEqualityComparer.Instance);
                    lookups[lookupNode] = entries;
                }

                tokens ??= [];
                tokens.Add(2);
                tokens.Add(entries.Count);
                continue;
            }

            var partition = site.ElementType is { } elementType && TypeFacts.IsTupleFamily(elementType)
                ? InValues.PartitionTuple(collection, elementType)
                : InValues.Partition(collection);

            partitions ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);
            partitions[site.Collection] = partition;
            tokens ??= [];
            if (partition.Tuple is { } tuple)
            {
                tokens.Add(1);
                tokens.Add(tuple.Arity);
                tokens.Add(tuple.Rows.Count);
                for (var r = 0; r < tuple.Rows.Count; r++)
                {
                    var row = tuple.Rows[r];
                    for (var c = 0; c < row.Length; c++)
                        tokens.Add(row[c] is null ? 1 : 0);
                }
            }
            else
            {
                tokens.Add(0);
                tokens.Add(partition.NonNull.Count);
                tokens.Add(partition.HasNull ? 1 : 0);
            }
        }

        return new Result(partitions, lookups, tokens is null ? null : new InValuesShape(tokens), allStable);
    }
}
