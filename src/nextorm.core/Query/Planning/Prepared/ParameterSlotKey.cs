using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// The layout identity of one captured parameter source: the closure type and the member path from
/// the closure to the value (issue #552). This replaces the former <see cref="ExpressionKey"/>
/// identity on the parameter-binding path: two captures bind as one parameter when their slot
/// descriptors are equal (same closure type, same member path) and their live values are equal, so
/// the hit binder reads the value from the live handles by slot instead of looking the source up
/// by a structural expression key.
/// </summary>
internal readonly struct ParameterSlotKey : IEquatable<ParameterSlotKey>
{
    internal ParameterSlotKey(Type closureType, MemberInfo[] path)
    {
        ClosureType = closureType;
        Path = path;
    }

    internal Type ClosureType { get; }

    internal MemberInfo[] Path { get; }

    /// <summary>
    /// Builds the slot key of a captured member chain rooted at a closure constant, or of a static
    /// member chain. Returns <see langword="null"/> for expressions the slot walk does not describe
    /// as a capture (a method call, a computed node, an entity member).
    /// </summary>
    internal static ParameterSlotKey? TryCreate(Expression source)
    {
        if (ValueListBinding.TryCreateCapture(source) is { } capture)
            return new ParameterSlotKey(capture.ClosureType, capture.Path);

        if (source is not MemberExpression)
            return null;

        var members = new List<MemberInfo>(4);
        Expression? current = source;
        while (current is MemberExpression member)
        {
            members.Add(member.Member);
            current = member.Expression;
        }

        if (current is not null || members.Count == 0)
            return null;

        members.Reverse();
        return new ParameterSlotKey(members[0].DeclaringType ?? typeof(object), [.. members]);
    }

    /// <inheritdoc/>
    public bool Equals(ParameterSlotKey other)
    {
        if (ClosureType != other.ClosureType || Path.Length != other.Path.Length)
            return false;

        for (var i = 0; i < Path.Length; i++)
        {
            if (Path[i].DeclaringType != other.Path[i].DeclaringType
                || Path[i].MemberType != other.Path[i].MemberType
                || !string.Equals(Path[i].Name, other.Path[i].Name, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ParameterSlotKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ClosureType);
        foreach (var member in Path)
        {
            hash.Add(member.DeclaringType);
            hash.Add(member.MemberType);
            hash.Add(member.Name);
        }

        return hash.ToHashCode();
    }
}

/// <summary>
/// The identity of one shape-evaluated value-list site (#556 round 3): the ordered capture slots
/// its collection expression reads — one slot for a plain captured collection or a computed
/// collection over a single capture, several for a computed collection over multiple captures
/// (for example <c>a.List.Concat(b.List)</c>), plus the site component of round 4: the rewritten
/// reader identity of the computation (empty for plain captures). The hit binder resolves its
/// group against this key so the partition this call's shape evaluation already produced feeds
/// the bind instead of evaluating the collection expression again. Two sites with the same
/// ordered slot list but different computations have different site components and each binds
/// its own partition; sites sharing the same full key (identical computations, round 5;
/// plain duplicates likewise) are distinguished by a per-key occurrence index (round 6), so
/// each site binds its own shape-evaluated partition at its own positions.
/// </summary>
internal readonly struct EvaluatedPartitionKey : IEquatable<EvaluatedPartitionKey>
{
    private readonly ParameterSlotKey[]? _slots;
    private readonly string? _site;

    internal EvaluatedPartitionKey(ParameterSlotKey slot)
        : this([slot], "")
    {
    }

    internal EvaluatedPartitionKey(ParameterSlotKey[] slots)
        : this(slots, "")
    {
    }

    internal EvaluatedPartitionKey(ParameterSlotKey[] slots, string? site)
        : this(slots, site, 0)
    {
    }

    internal EvaluatedPartitionKey(ParameterSlotKey[] slots, string? site, int occurrence)
    {
        _slots = slots;
        _site = site;
        _occurrence = occurrence;
    }

    private readonly int _occurrence;

    /// <summary>The computation site identity of this key; empty for plain captures.</summary>
    internal string Site => _site ?? "";

    /// <summary>
    /// This key with the given per-key occurrence index (round 6): sites sharing one full key
    /// (identical computations, or plain duplicates) are distinguished by their order among
    /// themselves so each binder group binds its own site's partition.
    /// </summary>
    internal EvaluatedPartitionKey WithOccurrence(int occurrence)
        => occurrence == 0 ? this : new EvaluatedPartitionKey(_slots ?? [], _site, occurrence);

    /// <inheritdoc/>
    public bool Equals(EvaluatedPartitionKey other)
    {
        if (_occurrence != other._occurrence
            || !string.Equals(_site ?? "", other._site ?? "", StringComparison.Ordinal))
            return false;

        var left = _slots ?? [];
        var right = other._slots ?? [];
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (!left[i].Equals(right[i]))
                return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is EvaluatedPartitionKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_slots?.Length ?? 0);
        hash.Add(_site ?? "");
        hash.Add(_occurrence);
        if (_slots is not null)
        {
            foreach (var slot in _slots)
                hash.Add(slot.GetHashCode());
        }

        return hash.ToHashCode();
    }
}
