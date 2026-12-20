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
        Dictionary<int, PreparedLookup>? lookupSites,
        InValuesShape? shape,
        bool allValuesStable)
    {
        internal Dictionary<Expression, InValuesPartition>? Partitions { get; } = partitions;
        internal Dictionary<Expression, List<LookupEntry>>? LookupPartitions { get; } = lookupPartitions;
        internal bool TryGetLookup(int site, out PreparedLookup lookup)
        {
            if (lookupSites is not null)
                return lookupSites.TryGetValue(site, out lookup);
            lookup = default;
            return false;
        }
        internal InValuesShape? Shape { get; } = shape;
        internal int ShapeHash => Shape?.GetHashCode() ?? 0;
        internal bool AllValuesStable { get; } = allValuesStable;
    }

    internal readonly record struct PreparedLookup(List<LookupEntry> Entries, ValueListBinding? Binding);
    private readonly record struct MembershipSource(ShapeCapture? Capture, ParameterSource? Computed);
    internal readonly record struct PreparedMembership(
        InValuesPartition Partition, ShapeCapture? Capture, ParameterSource? Computed, Type ElementType);

    private readonly QueryCommand _command;
    private readonly InValues.ValueSite[] _sites;
    private readonly Func<object?>[] _accessors;
    private readonly bool[] _stable;
    private readonly bool[] _legacyCacheSeeded;
    private readonly Dictionary<int, ValueListBinding?>? _lookupBindings;
    private PackedShapeTokens? _lookupProgram;
    private Dictionary<int, PreparedLookup>? _currentLookups;
    private readonly Dictionary<int, MembershipSource>? _membershipCaptures;
    private Dictionary<int, PreparedMembership>? _currentMembership;

    private InValuesRefreshRuntime(QueryCommand command, InValues.ValueSite[] sites, Func<object?>[] accessors, bool[] stable)
    {
        _command = command;
        _sites = sites;
        _accessors = accessors;
        _stable = stable;
        _legacyCacheSeeded = new bool[sites.Length];
        for (var i = 0; i < sites.Length; i++)
        {
            if (sites[i].IsLookup)
                (_lookupBindings ??= []).Add(i, DictionaryLookupTranslator.DescribeBinding(sites[i].Collection));
            else if (sites[i].InstructionIndex >= 0)
            {
                var capture = ValueListBinding.TryCreateCapture(sites[i].Collection);
                var computed = capture is null && !stable[i] ? ParameterSource.TryCreate(sites[i].Collection) : null;
                if (capture is not null || computed is not null)
                    (_membershipCaptures ??= []).Add(i, new(capture, computed));
            }
        }
    }

    internal InValues.ValueSite[] Sites => _sites;

    // The runtime is clause-local. Instruction positions are not slot numbers and
    // cannot be compared across independently emitted packed programs.
    internal int? FindLookupOrdinal(int instructionIndex)
    {
        if (instructionIndex < 0)
            return null;
        for (var i = 0; i < _sites.Length; i++)
            if (_sites[i].IsLookup && _sites[i].InstructionIndex == instructionIndex)
                return i;
        return null;
    }

    internal void BindLookupProgram(PackedShapeTokens? program)
    {
        if (_lookupBindings is null && _membershipCaptures is null)
            return;
        _lookupProgram = program;
        // A rebuild may retain the refreshed legacy entries. Relocate the data onto
        // the new instruction sites during preparation, without evaluating a getter.
        if (_lookupBindings is not null && _currentLookups is null && _command.LookupPartitions is { } partitions)
            foreach (var (ordinal, binding) in _lookupBindings)
                if (_sites[ordinal].Node is { } node && partitions.TryGetValue(node, out var entries))
                    (_currentLookups ??= []).Add(ordinal, new PreparedLookup(entries, binding));
        if (_membershipCaptures is not null && _currentMembership is null && _command.InValuesPartitions is { } memberships)
            foreach (var (ordinal, capture) in _membershipCaptures)
                if (_sites[ordinal].ElementType is { } type
                    && memberships.TryGetValue(_sites[ordinal].Collection, out var partition))
                    (_currentMembership ??= []).Add(_sites[ordinal].InstructionIndex,
                        new(partition, capture.Capture, capture.Computed, type));
    }

    internal bool TryGetPreparedMembership(PackedShapeTokens program, int instruction, out PreparedMembership membership)
    {
        membership = default;
        return ReferenceEquals(program, _lookupProgram) && _currentMembership is { } current
            && current.TryGetValue(instruction, out membership);
    }

    internal bool TryGetPreparedLookup(PackedShapeTokens program, int instruction, out PreparedLookup lookup)
    {
        lookup = default;
        return ReferenceEquals(program, _lookupProgram) && _currentLookups is { } current
            && FindLookupOrdinal(instruction) is int ordinal && current.TryGetValue(ordinal, out lookup);
    }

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
        Dictionary<int, PreparedLookup>? typedLookups = null;
        Dictionary<int, PreparedMembership>? typedMemberships = null;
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
                (typedLookups ??= []).Add(i, new PreparedLookup(entries, _lookupBindings![i]));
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
            if (_membershipCaptures is { } captures && captures.TryGetValue(i, out var capture)
                && site.ElementType is { } scalarType)
                (typedMemberships ??= []).Add(site.InstructionIndex,
                    new(partition, capture.Capture, capture.Computed, scalarType));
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

        _currentLookups = typedLookups;
        _currentMembership = typedMemberships;
        return new Result(partitions, lookups, typedLookups, tokens is null ? null : new InValuesShape(tokens), allStable);
    }
}
