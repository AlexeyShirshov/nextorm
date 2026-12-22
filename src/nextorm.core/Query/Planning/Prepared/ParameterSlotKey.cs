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
