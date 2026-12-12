using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>The SQL form a value-list parameter group renders from.</summary>
internal enum ValueListBindingKind : byte
{
    /// <summary>A scalar <c>in (@p0, @p1, ...)</c> list: one parameter per non-null element.</summary>
    Scalar,
    /// <summary>A tuple <c>in (@p0, @p1, ...)</c> list: one parameter per non-null row cell.</summary>
    Tuple,
    /// <summary>A provider array parameter (<c>= any(@p)</c>): one parameter holding every non-null element.</summary>
    Array,
    /// <summary>A captured-collection lookup (<c>case when @k then @v ...</c>): key/value parameter pairs.</summary>
    Lookup,
}

/// <summary>
/// The closure-free description of one value-list parameter group: where the collection is read from
/// (a capture slot) and how its evaluated elements map onto the compiled parameter positions. The
/// translators attach one instance to every <see cref="Parameter"/> the list produces, so the hit
/// binder can rebuild the group from the live closure without re-rendering the statement.
/// </summary>
internal sealed class ValueListBinding
{
    private ValueListBinding(
        ValueListBindingKind kind,
        ShapeCapture? source,
        ParameterSource? computedSource,
        int arity,
        Type? elementType,
        Type? arrayElementType,
        int elementCount,
        object?[]? stableElements)
    {
        Kind = kind;
        Source = source;
        ComputedSource = computedSource;
        Arity = arity;
        ElementType = elementType;
        ArrayElementType = arrayElementType;
        ElementCount = elementCount;
        StableElements = stableElements;
    }

    /// <summary>The SQL form of the group.</summary>
    internal ValueListBindingKind Kind { get; }

    /// <summary>The captured collection slot, or <see langword="null"/> for a shape-stable inline list.</summary>
    internal ShapeCapture? Source { get; }

    /// <summary>
    /// The closure-free source of a collection the prepared walk does not describe as a single
    /// captured member chain (a static/constant collection or a computed expression), or
    /// <see langword="null"/> for the capture and stable-inline forms.
    /// </summary>
    internal ParameterSource? ComputedSource { get; }

    /// <summary>The tuple arity for <see cref="ValueListBindingKind.Tuple"/>; <c>0</c> otherwise.</summary>
    internal int Arity { get; }

    /// <summary>The tuple element type for <see cref="ValueListBindingKind.Tuple"/>.</summary>
    internal Type? ElementType { get; }

    /// <summary>The provider array element type for <see cref="ValueListBindingKind.Array"/>.</summary>
    internal Type? ArrayElementType { get; }

    /// <summary>The number of elements the miss-time render produced for an array group.</summary>
    internal int ElementCount { get; }

    /// <summary>
    /// The evaluated model elements of a shape-stable inline array, retained so every hit rebuilds its
    /// own provider array instead of sharing one mutable miss-time array.
    /// </summary>
    internal object?[]? StableElements { get; }

    /// <summary>Creates a captured scalar-list group.</summary>
    internal static ValueListBinding ForScalar(ShapeCapture source)
        => new(ValueListBindingKind.Scalar, source, null, 0, null, null, 0, null);

    /// <summary>Creates a captured tuple-list group.</summary>
    internal static ValueListBinding ForTuple(ShapeCapture source, int arity, Type elementType)
        => new(ValueListBindingKind.Tuple, source, null, arity, elementType, null, 0, null);

    /// <summary>Creates a captured membership-array group.</summary>
    internal static ValueListBinding ForArray(ShapeCapture source, Type arrayElementType, int elementCount)
        => new(ValueListBindingKind.Array, source, null, 0, null, arrayElementType, elementCount, null);

    /// <summary>Creates the group of a shape-stable inline membership array.</summary>
    internal static ValueListBinding ForStableArray(Type arrayElementType, object?[] elements)
        => new(ValueListBindingKind.Array, null, null, 0, null, arrayElementType, elements.Length, elements);

    /// <summary>Creates the group of a shape-stable inline scalar list.</summary>
    internal static ValueListBinding ForStableScalar(object?[] elements)
        => new(ValueListBindingKind.Scalar, null, null, 0, null, null, elements.Length, elements);

    /// <summary>Creates a captured-collection lookup group.</summary>
    internal static ValueListBinding ForLookup(ShapeCapture source)
        => new(ValueListBindingKind.Lookup, source, null, 0, null, null, 0, null);

    /// <summary>Creates a scalar-list group read from a closure-free computed source.</summary>
    internal static ValueListBinding ForScalarSource(ParameterSource source)
        => new(ValueListBindingKind.Scalar, null, source, 0, null, null, 0, null);

    /// <summary>Creates a tuple-list group read from a closure-free computed source.</summary>
    internal static ValueListBinding ForTupleSource(ParameterSource source, int arity, Type elementType)
        => new(ValueListBindingKind.Tuple, null, source, arity, elementType, null, 0, null);

    /// <summary>Creates a membership-array group read from a closure-free computed source.</summary>
    internal static ValueListBinding ForArraySource(ParameterSource source, Type arrayElementType, int elementCount)
        => new(ValueListBindingKind.Array, null, source, 0, null, arrayElementType, elementCount, null);

    /// <summary>Creates a lookup group read from a closure-free computed source.</summary>
    internal static ValueListBinding ForLookupSource(ParameterSource source)
        => new(ValueListBindingKind.Lookup, null, source, 0, null, null, 0, null);

    /// <summary>
    /// Builds the capture slot description of a member chain rooted at a closure constant, mirroring
    /// the slot the prepared-key walk records for the same expression. Returns <see langword="null"/>
    /// for an expression the walk does not describe as a capture (a static read, a method call, an
    /// inline literal).
    /// </summary>
    /// <param name="expression">The value expression to describe.</param>
    internal static ShapeCapture? TryCreateCapture(Expression expression)
    {
        if (expression is not MemberExpression)
            return null;

        var members = new List<MemberInfo>(4);
        Expression? current = expression;
        while (current is MemberExpression member && member.Expression is not null)
        {
            members.Add(member.Member);
            current = member.Expression;
        }

        if (current is not ConstantExpression root)
            return null;

        // The walk above collects the chain outermost first; the reader applies it from the closure
        // down, and the slot name is the leaf (outermost) member name — exactly what the key walk stores.
        var name = members[0].Name;
        members.Reverse();
        return new ShapeCapture(root.Type, expression.Type, [.. members], name);
    }

    /// <summary>
    /// Returns the leaf member name of a closure-rooted member chain without allocating, or
    /// <see langword="null"/> when the expression is not such a chain. This is the capture-slot name
    /// the parameter must be matched against when its placeholder was renamed by a mapping variant or
    /// a prefix.
    /// </summary>
    internal static string? TryGetCaptureLeafName(Expression expression)
    {
        if (expression is not MemberExpression outer)
            return null;

        Expression? current = expression;
        while (current is MemberExpression member && member.Expression is not null)
            current = member.Expression;

        return current is ConstantExpression ? outer.Member.Name : null;
    }
}
