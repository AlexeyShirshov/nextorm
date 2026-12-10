using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>The label of one canonical token in a raw-shape stream.</summary>
internal enum RawShapeTokenKind : byte
{
    /// <summary>An explicit <see langword="null"/> marker (an absent node, list or value).</summary>
    Null,
    /// <summary>An expression node: the node type is in <c>Bits</c>, the CLR type in the payload.</summary>
    Node,
    /// <summary>A literal constant; two tokens are equal when the values are equal (arrays structurally).</summary>
    Constant,
    /// <summary>The declared type of a constant receiver under a <see cref="MemberExpression"/>.</summary>
    OwnerType,
    /// <summary>A member, method, constructor, indexer or operator the node carries.</summary>
    Symbol,
    /// <summary>A lambda/block parameter: only its CLR type participates in equality.</summary>
    Parameter,
    /// <summary>A list count (or another integer dimension).</summary>
    Count,
    /// <summary>A primitive/enum scalar, compared by its bit pattern.</summary>
    Scalar,
    /// <summary>A <see cref="double"/> compared with <c>==</c> semantics (canonical zero; no NaN).</summary>
    Double,
    /// <summary>A string, compared by value.</summary>
    Text,
    /// <summary>A CLR <see cref="Type"/>, compared by identity.</summary>
    Type,
    /// <summary>An object compared with <see cref="object.Equals(object)"/>.</summary>
    Object,
    /// <summary>An object compared by reference identity.</summary>
    Reference,
    /// <summary>Starts one expression field; makes field boundaries explicit in the flat stream.</summary>
    ExpressionStart,
    /// <summary>Ends one expression field.</summary>
    ExpressionEnd,
    /// <summary>Starts one nested union/CTE descriptor; makes nested boundaries explicit.</summary>
    NestedStart,
    /// <summary>Ends one nested union/CTE descriptor.</summary>
    NestedEnd,
}

/// <summary>
/// One canonical token of a raw shape. Value type only, so a stored stream holds neither a delegate nor
/// a captured value except the literal payload the old descriptor already retained.
/// </summary>
internal readonly struct RawShapeToken : IEquatable<RawShapeToken>
{
    public RawShapeToken(RawShapeTokenKind kind, object? payload = null, long bits = 0)
    {
        Kind = kind;
        Payload = payload;
        Bits = bits;
    }

    public RawShapeTokenKind Kind { get; }

    /// <summary>The type/symbol/value of the token, depending on <see cref="Kind"/>.</summary>
    public object? Payload { get; }

    /// <summary>A numeric dimension (node type, enum value, count or scalar bit pattern).</summary>
    public long Bits { get; }

    public bool Equals(RawShapeToken other)
    {
        if (Kind != other.Kind)
            return false;

        return Kind switch
        {
            // The structural rule of ExpressionPlanEqualityComparer.CompareConstant.
            RawShapeTokenKind.Constant => StructuralValueEquals(Payload, other.Payload),
            // Closure/receiver identities are exact instances, never value-equal lookalikes.
            RawShapeTokenKind.Reference => ReferenceEquals(Payload, other.Payload),
            _ => Bits == other.Bits && Equals(Payload, other.Payload),
        };
    }

    public override bool Equals(object? obj) => obj is RawShapeToken other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = (int)Kind;
            hash = hash * 397 + (Kind switch
            {
                RawShapeTokenKind.Constant => StructuralValueHash(Payload),
                RawShapeTokenKind.Reference => Payload is null ? 0 : RuntimeHelpers.GetHashCode(Payload),
                _ => Payload?.GetHashCode() ?? 0,
            });
            return hash * 397 + Bits.GetHashCode();
        }
    }

    public override string ToString() => $"{Kind}:{Payload}:{Bits}";

    /// <summary>
    /// The constant equality of <see cref="ExpressionPlanEqualityComparer"/>:
    /// <see cref="object.Equals(object, object)"/> first, then structural equality for arrays and other
    /// <see cref="IStructuralEquatable"/> values.
    /// </summary>
    internal static bool StructuralValueEquals(object? left, object? right)
        => Equals(left, right)
            || (left is IStructuralEquatable structural
                && structural.Equals(right, StructuralComparisons.StructuralEqualityComparer));

    /// <summary>Hash consistent with <see cref="StructuralValueEquals"/>.</summary>
    internal static int StructuralValueHash(object? value)
    {
        if (value is null)
            return 0;

        return value is IStructuralEquatable structural
            ? structural.GetHashCode(StructuralComparisons.StructuralEqualityComparer)
            : value.GetHashCode();
    }
}

/// <summary>
/// Emits the canonical token stream of a raw expression graph with the equality semantics of
/// <see cref="ExpressionPlanEqualityComparer"/>: node kind and CLR type, symbols, literal values,
/// parameter types, and the constant-receiver special case (only its declared type, never its value).
/// The stream is materialised once on publication. A warm probe emits the same tokens from the fresh
/// graph in one walk, either hashing them or comparing them with the stored array; it never allocates a
/// second token array, and no comparer re-walks the stored expression tree.
/// </summary>
internal sealed class ShapeTokenWriter
{
    [ThreadStatic] private static ShapeTokenWriter? _hashWriter;
    [ThreadStatic] private static ShapeTokenWriter? _compareWriter;

    private readonly List<RawShapeToken>? _tokens;
    private RawShapeToken[]? _expected;
    // Bound lambda parameters, in lexical order. The comparer's ParameterScope rejects a nested lambda
    // that reuses an outer ParameterExpression instance; such a graph has no reusable raw identity.
    private readonly List<ParameterExpression> _parameters = new(4);
    private XxHash32 _hash;
    private int _cursor;
    private bool _mismatch;

    private ShapeTokenWriter(bool materialize)
    {
        _tokens = materialize ? new List<RawShapeToken>(64) : null;
        _hash = new XxHash32();
        _hash.Add(0x459);
    }

    /// <summary>Creates a writer that materialises the stream (the miss/publish path).</summary>
    public static ShapeTokenWriter CreateBuild() => new(materialize: true);

    /// <summary>Rents the thread-static allocation-free hash writer for one probe walk.</summary>
    public static ShapeTokenWriter RentHash()
    {
        var writer = _hashWriter ??= new ShapeTokenWriter(materialize: false);
        writer.Begin(expected: null);
        return writer;
    }

    /// <summary>Rents the thread-static allocation-free compare writer for one probe walk.</summary>
    public static ShapeTokenWriter RentCompare(RawShapeToken[] expected)
    {
        var writer = _compareWriter ??= new ShapeTokenWriter(materialize: false);
        writer.Begin(expected);
        return writer;
    }

    private void Begin(RawShapeToken[]? expected)
    {
        _expected = expected;
        _parameters.Clear();
        _hash = new XxHash32();
        _hash.Add(0x459);
        _cursor = 0;
        _mismatch = false;
    }

    /// <summary>Releases the stored stream and parameter references held by a rented writer.</summary>
    public void End()
    {
        _expected = null;
        _parameters.Clear();
    }

    /// <summary>The structural hash accumulated over the emitted stream.</summary>
    public int Hash => _hash.ToHashCode();

    /// <summary>Whether a compare-mode writer consumed exactly the expected stream.</summary>
    public bool Matches => _expected is not null && !_mismatch && _cursor == _expected.Length;

    public void AddNull() => Add(new RawShapeToken(RawShapeTokenKind.Null));

    public void Add(RawShapeTokenKind kind, object? payload = null, long bits = 0)
        => Add(new RawShapeToken(kind, payload, bits));

    public void Add(RawShapeToken token)
    {
        if (_expected is not null)
        {
            if (_cursor >= _expected.Length || !_expected[_cursor].Equals(token))
                _mismatch = true;
        }
        else
        {
            _tokens?.Add(token);
        }

        _hash.Add(token.GetHashCode());
        _cursor++;
    }

    public void AddCount(int count) => Add(RawShapeTokenKind.Count, null, count);

    public void AddScalar(long bits) => Add(RawShapeTokenKind.Scalar, null, bits);

    public void AddBool(bool value) => AddScalar(value ? 1 : 0);

    public void AddNullableBool(bool? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddBool(value.GetValueOrDefault());
    }

    public void AddInt(int value) => AddScalar(value);

    public void AddNullableInt(int? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddInt(value.GetValueOrDefault());
    }

    public void AddEnum<T>(T value) where T : struct, Enum
        => AddScalar(EnumBits(value));

    /// <summary>
    /// Reads the enum's underlying bits without boxing. Equality only needs a stable bit pattern, not a
    /// signed numeric value, so the same enum value always maps to the same token on every mode.
    /// </summary>
    private static long EnumBits<T>(T value) where T : struct, Enum
    {
        if (Unsafe.SizeOf<T>() == 1)
            return Unsafe.As<T, byte>(ref value);
        if (Unsafe.SizeOf<T>() == 2)
            return Unsafe.As<T, ushort>(ref value);
        if (Unsafe.SizeOf<T>() == 4)
            return Unsafe.As<T, uint>(ref value);
        return unchecked((long)Unsafe.As<T, ulong>(ref value));
    }

    public void AddNullableEnum<T>(T? value) where T : struct, Enum
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddEnum(value.GetValueOrDefault());
    }

    /// <summary>Adds a non-NaN <see cref="double"/>; zero is canonicalised so <c>-0.0 == 0.0</c>.</summary>
    public void AddDouble(double value)
        => Add(RawShapeTokenKind.Double, null,
            value == 0d ? 0 : BitConverter.DoubleToInt64Bits(value));

    public void AddNullableDouble(double? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddDouble(value.GetValueOrDefault());
    }

    public void AddText(string? value) => Add(RawShapeTokenKind.Text, value);

    public void AddType(Type? value) => Add(RawShapeTokenKind.Type, value);

    public void AddOwnerType(Type value) => Add(RawShapeTokenKind.OwnerType, value);

    public void AddObject(object? value) => Add(RawShapeTokenKind.Object, value);

    public void AddReference(object? value) => Add(RawShapeTokenKind.Reference, value);

    public void AddSymbolOrNull(object? symbol)
    {
        if (symbol is null)
            AddNull();
        else
            Add(RawShapeTokenKind.Symbol, symbol);
    }

    public RawShapeToken[] ToArray() => _tokens is null ? [] : _tokens.ToArray();

    /// <summary>
    /// Writes one expression field with an explicit boundary. The boundary tokens keep a flat stream
    /// unambiguous when adjacent fields are concatenated; the recursive node grammar itself is prefix-coded.
    /// </summary>
    public bool WriteExpressionRoot(Expression? node)
    {
        Add(RawShapeTokenKind.ExpressionStart);
        if (!WriteExpression(node))
            return false;
        Add(RawShapeTokenKind.ExpressionEnd);
        return true;
    }

    /// <summary>
    /// Writes <paramref name="node"/> and its subtree, or returns <see langword="false"/> when the node
    /// is not one the structural comparer can prove (an unknown node kind or an unprovable parameter
    /// reuse). A failed write aborts the whole shape capture.
    /// </summary>
    public bool WriteExpression(Expression? node)
    {
        if (node is null)
        {
            AddNull();
            return true;
        }

        Add(RawShapeTokenKind.Node, node.Type, (int)node.NodeType);

        switch (node)
        {
            case BinaryExpression binary:
                AddSymbolOrNull(binary.Method);
                AddBool(binary.IsLifted);
                AddBool(binary.IsLiftedToNull);
                return WriteExpression(binary.Left)
                    && WriteExpression(binary.Right)
                    && WriteExpression(binary.Conversion);

            case BlockExpression block:
                return WriteExpressionList(block.Variables)
                    && WriteExpressionList(block.Expressions);

            case ConditionalExpression conditional:
                return WriteExpression(conditional.Test)
                    && WriteExpression(conditional.IfTrue)
                    && WriteExpression(conditional.IfFalse);

            case ConstantExpression constant:
                Add(RawShapeTokenKind.Constant, constant.Value);
                return true;

            case DefaultExpression:
                // The comparer adds no members for a default expression.
                return true;

            case GotoExpression @goto:
                AddEnum(@goto.Kind);
                AddReference(@goto.Target);
                return WriteExpression(@goto.Value);

            case IndexExpression index:
                AddSymbolOrNull(index.Indexer);
                return WriteExpression(index.Object)
                    && WriteExpressionList(index.Arguments);

            case InvocationExpression invocation:
                return WriteExpression(invocation.Expression)
                    && WriteExpressionList(invocation.Arguments);

            case LabelExpression label:
                AddReference(label.Target);
                return WriteExpression(label.DefaultValue);

            case LambdaExpression lambda:
                return WriteLambda(lambda);

            case ListInitExpression listInit:
                return WriteExpression(listInit.NewExpression)
                    && WriteInitializers(listInit.Initializers);

            case LoopExpression loop:
                AddReference(loop.BreakLabel);
                AddReference(loop.ContinueLabel);
                return WriteExpression(loop.Body);

            case MemberExpression member:
                AddSymbolOrNull(member.Member);
                // ExpressionPlanEqualityComparer.CompareMember: when the receiver is a constant (a
                // compiler closure), only its declared type is compared. The closure instance itself is
                // carried by the descriptor's closure identities, never by the expression token.
                if (member.Expression is ConstantExpression receiver)
                {
                    AddOwnerType(receiver.Type);
                    return true;
                }

                return WriteExpression(member.Expression);

            case MemberInitExpression memberInit:
                return WriteExpression(memberInit.NewExpression)
                    && WriteBindings(memberInit.Bindings);

            case MethodCallExpression call:
                AddSymbolOrNull(call.Method);
                return WriteExpression(call.Object)
                    && WriteExpressionList(call.Arguments);

            case NewArrayExpression newArray:
                return WriteExpressionList(newArray.Expressions);

            case NewExpression @new:
                AddSymbolOrNull(@new.Constructor);
                return WriteExpressionList(@new.Arguments)
                    && WriteMemberList(@new.Members);

            case ParameterExpression parameter:
                Add(RawShapeTokenKind.Parameter, parameter.Type);
                return true;

            case RuntimeVariablesExpression runtimeVariables:
                return WriteExpressionList(runtimeVariables.Variables);

            case SwitchExpression @switch:
                AddSymbolOrNull(@switch.Comparison);
                return WriteExpression(@switch.SwitchValue)
                    && WriteExpression(@switch.DefaultBody)
                    && WriteSwitchCases(@switch.Cases);

            case TryExpression @try:
                return WriteExpression(@try.Body)
                    && WriteExpression(@try.Fault)
                    && WriteExpression(@try.Finally)
                    && WriteCatchBlocks(@try.Handlers);

            case TypeBinaryExpression typeBinary:
                AddType(typeBinary.TypeOperand);
                return WriteExpression(typeBinary.Expression);

            case UnaryExpression unary:
                AddSymbolOrNull(unary.Method);
                AddBool(unary.IsLifted);
                AddBool(unary.IsLiftedToNull);
                return WriteExpression(unary.Operand);

            default:
                if (node.NodeType == ExpressionType.Extension)
                {
                    // The comparer falls back to the extension's own Equals.
                    AddObject(node);
                    return true;
                }

                return false;
        }
    }

    private bool WriteLambda(LambdaExpression lambda)
    {
        var parameters = lambda.Parameters;
        var start = _parameters.Count;
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            for (var j = 0; j < _parameters.Count; j++)
            {
                if (ReferenceEquals(_parameters[j], parameter))
                    return false;
            }

            _parameters.Add(parameter);
        }

        try
        {
            AddCount(parameters.Count);
            for (var i = 0; i < parameters.Count; i++)
                Add(RawShapeTokenKind.Parameter, parameters[i].Type);

            return WriteExpression(lambda.Body);
        }
        finally
        {
            _parameters.RemoveRange(start, parameters.Count);
        }
    }

    private bool WriteExpressionList(IReadOnlyList<Expression>? expressions)
    {
        if (expressions is null)
        {
            AddNull();
            return true;
        }

        AddCount(expressions.Count);
        for (var i = 0; i < expressions.Count; i++)
        {
            if (!WriteExpression(expressions[i]))
                return false;
        }

        return true;
    }

    private bool WriteMemberList(IReadOnlyList<MemberInfo>? members)
    {
        if (members is null)
        {
            AddNull();
            return true;
        }

        AddCount(members.Count);
        for (var i = 0; i < members.Count; i++)
            AddSymbolOrNull(members[i]);

        return true;
    }

    private bool WriteInitializers(IReadOnlyList<ElementInit>? initializers)
    {
        if (initializers is null)
        {
            AddNull();
            return true;
        }

        AddCount(initializers.Count);
        for (var i = 0; i < initializers.Count; i++)
        {
            var initializer = initializers[i];
            AddSymbolOrNull(initializer.AddMethod);
            if (!WriteExpressionList(initializer.Arguments))
                return false;
        }

        return true;
    }

    private bool WriteBindings(IReadOnlyList<MemberBinding>? bindings)
    {
        if (bindings is null)
        {
            AddNull();
            return true;
        }

        AddCount(bindings.Count);
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            AddEnum(binding.BindingType);
            AddSymbolOrNull(binding.Member);

            switch (binding)
            {
                case MemberAssignment assignment:
                    if (!WriteExpression(assignment.Expression))
                        return false;
                    break;

                case MemberListBinding listBinding:
                    if (!WriteInitializers(listBinding.Initializers))
                        return false;
                    break;

                case MemberMemberBinding memberBinding:
                    if (!WriteBindings(memberBinding.Bindings))
                        return false;
                    break;

                default:
                    return false;
            }
        }

        return true;
    }

    private bool WriteSwitchCases(IReadOnlyList<SwitchCase>? cases)
    {
        if (cases is null)
        {
            AddNull();
            return true;
        }

        AddCount(cases.Count);
        for (var i = 0; i < cases.Count; i++)
        {
            var @case = cases[i];
            if (!WriteExpression(@case.Body)
                || !WriteExpressionList(@case.TestValues))
                return false;
        }

        return true;
    }

    private bool WriteCatchBlocks(IReadOnlyList<CatchBlock>? handlers)
    {
        if (handlers is null)
        {
            AddNull();
            return true;
        }

        AddCount(handlers.Count);
        for (var i = 0; i < handlers.Count; i++)
        {
            var handler = handlers[i];
            if (!WriteExpression(handler.Body)
                || !WriteExpression(handler.Variable)
                || !WriteExpression(handler.Filter))
                return false;

            AddType(handler.Test);
        }

        return true;
    }
}
