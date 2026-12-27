using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>The classification of the leaf operand carried by one decoded IR operation.</summary>
internal enum IrOperandKind : byte
{
    /// <summary>The operation carries no leaf operand (a pure operator, call or composite node).</summary>
    None,
    /// <summary>A mapped member read over an entity or navigation-alias source.</summary>
    Column,
    /// <summary>A bare entity lambda parameter (the row source itself).</summary>
    EntitySource,
    /// <summary>A parameter occurrence bound to a navigation/join alias ordinal.</summary>
    NavigationAlias,
    /// <summary>A capture-slot reference: the value is read from the invocation slot, never from a source node.</summary>
    CaptureSlot,
    /// <summary>An inline literal constant carried by value in the program.</summary>
    Literal,
    /// <summary>A positional <c>SqlFunctions.Parameter&lt;T&gt;(index)</c> reference.</summary>
    PositionalParameter,
    /// <summary>A static member read (for example <c>string.Empty</c>).</summary>
    StaticMember,
    /// <summary>A nested lambda parameter reference (for example a map key/value pair).</summary>
    LambdaParameter,
}

/// <summary>
/// One typed leaf operand of a decoded IR operation. Every field is taken from the emitted
/// program stream or from the analysis slot metadata (<see cref="ShapeCapture"/>); decoding never
/// walks a source expression node and never evaluates a capture.
/// </summary>
internal readonly struct IrOperand
{
    public IrOperand()
    {
        Kind = IrOperandKind.None;
        ValueType = null;
        Member = null;
        SourceType = null;
        AliasOrdinal = -1;
        SlotIndex = -1;
        SlotName = null;
        LiteralValue = null;
        PositionalIndex = -1;
        LambdaParameterId = -1;
        LambdaParameterName = null;
    }

    internal IrOperandKind Kind { get; init; }

    /// <summary>The CLR type of the operand value.</summary>
    internal Type? ValueType { get; init; }

    /// <summary>The member symbol for column, static-member and capture operands.</summary>
    internal MemberInfo? Member { get; init; }

    /// <summary>The owning source type for column and source operands (the receiver type for captures).</summary>
    internal Type? SourceType { get; init; }

    /// <summary>The navigation/join alias ordinal, or -1 when the operand is not alias-bound.</summary>
    internal int AliasOrdinal { get; init; }

    internal Type? ProjectionType { get; init; }

    internal int? ProjectionSlot { get; init; }

    /// <summary>The capture slot index, or -1 when the operand is not a slot reference.</summary>
    internal int SlotIndex { get; init; }

    /// <summary>The slot leaf name recorded in the IR slot layout, when the operand is a slot reference.</summary>
    internal string? SlotName { get; init; }

    /// <summary>The literal value for literal operands.</summary>
    internal object? LiteralValue { get; init; }

    /// <summary>The positional index for <c>SqlFunctions.Parameter&lt;T&gt;(index)</c> operands, or -1.</summary>
    internal int PositionalIndex { get; init; }

    /// <summary>The declared lambda parameter identity for a nested lambda reference, or -1.</summary>
    internal int LambdaParameterId { get; init; }

    /// <summary>The resolved SQL identifier for a nested lambda parameter reference, when prepared.</summary>
    internal string? LambdaParameterName { get; init; }
}

/// <summary>One declaration of a nested lambda parameter recorded beside the analysis stream.</summary>
internal readonly record struct LambdaParameterInfo(int Id, string? Name);

/// <summary>
/// One typed operation decoded from the packed IR program. Operations are listed in prefix
/// (stream) order: a parent operation precedes its operand subtrees. The record carries the
/// operator identity (including the exact overload <see cref="MethodInfo"/> when the node has
/// one), the lifted/conversion flags, the result type and the leaf operand, so a compiler can
/// distinguish overloads, conversions, aliases and provider operations from the program alone.
/// </summary>
internal sealed class IrOperation
{
    /// <summary>The expression node kind of this operation.</summary>
    internal required ExpressionType NodeType { get; init; }

    /// <summary>The CLR result type recorded in the node token.</summary>
    internal required Type ResultType { get; init; }

    internal int InstructionIndex { get; set; } = -1;

    /// <summary>The exact operator overload, when the emitted operator header carries one.</summary>
    internal MethodInfo? OperatorMethod { get; init; }

    /// <summary>Whether the operator is lifted over nullable operands.</summary>
    internal bool IsLifted { get; init; }

    /// <summary>Whether the operator is lifted to a nullable result.</summary>
    internal bool IsLiftedToNull { get; init; }

    /// <summary>Whether a binary conversion operand follows the two operands in the stream.</summary>
    internal bool HasConversion { get; init; }

    /// <summary>The operand result type for conversion operations, or <see langword="null"/> otherwise.</summary>
    internal Type? ConversionSourceType { get; init; }

    /// <summary>The call/member/ctor/indexer symbol carried by the node, when it has one.</summary>
    internal MemberInfo? Symbol { get; init; }

    /// <summary>Prefix indices of the call receiver (if present), then the arguments.</summary>
    internal int[]? CallOperands { get; init; }

    internal bool HasCallReceiver { get; init; }

    internal int[]? ConstructorOperands { get; init; }

    internal int[]? ArrayElements { get; init; }

    internal int? ChildIndex { get; init; }
    internal int? RightChildIndex { get; init; }
    internal int? FalseChildIndex { get; init; }
    internal int? LookupKeyIndex { get; init; }
    internal int? ComputedBindingSlot { get; set; }

    /// <summary>The type operand of a <see cref="ExpressionType.TypeIs"/> operation.</summary>
    internal Type? TypeOperand { get; init; }

    /// <summary>The parameter types of a lambda operation, in declaration order.</summary>
    internal Type[]? ParameterTypes { get; init; }

    /// <summary>The declared lambda parameter identities and names, when analysis metadata is available.</summary>
    internal LambdaParameterInfo[]? LambdaParameters { get; init; }

    /// <summary>The declared members of a <c>new</c> operation, when it carries a member list.</summary>
    internal MemberInfo?[]? Members { get; init; }

    /// <summary>Binding value operation indices of a <c>MemberInit</c>, parallel to <see cref="Members"/> (#559 B-04).</summary>
    internal int[]? BindingOperands { get; init; }

    /// <summary>MemberBinding kinds (0=Assignment, 1=ListBinding, 2=MemberMemberBinding) parallel to <see cref="Members"/>.</summary>
    internal int[]? BindingKinds { get; init; }

    /// <summary>Element initializers of a <c>ListInit</c> (#559 B-04).</summary>
    internal IrInitializer[]? Initializers { get; init; }

    /// <summary>The typed leaf operand, or a default <see cref="IrOperandKind.None"/> operand.</summary>
    internal IrOperand Operand { get; set; }
}

/// <summary>One element initializer of a <c>ListInit</c>: the Add-like method and its argument operation indices (#559 B-04).</summary>
internal readonly record struct IrInitializer(MethodInfo Method, int[] Arguments);

/// <summary>
/// The operator header written after every binary/unary node token: lifted flags, the
/// has-method flag and the has-conversion flag, followed by the exact operator
/// <see cref="MethodInfo"/> when present. Shared by the SQL compiler and the operation decoder
/// so both read the overload identity from the same stream position.
/// </summary>
internal readonly record struct IrOperatorHeader(MethodInfo? Method, bool IsLifted, bool IsLiftedToNull, bool HasConversion);

/// <summary>
/// Decodes one expression root of a packed IR program into typed operations. The decoder reads
/// only the packed token streams and the slot layout (<see cref="ShapeCapture"/> metadata); it
/// never traverses the authored or prepared expression tree and never evaluates a slot value.
/// Form kinds outside the emitted grammar (dynamic/debug-info shapes, captured-command members
/// whose child program is inlined) fail the decode instead of guessing a token alignment.
/// </summary>
internal static class IrOperationDecoder
{
    internal static bool TryReadOperatorHeader(PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, out IrOperatorHeader header)
    {
        header = default;
        var token = cursor.Next(program);
        if (token.Kind != RawShapeTokenKind.Scalar)
            return false;

        MethodInfo? method = null;
        if ((token.Bits & 4) != 0)
        {
            var symbol = cursor.Next(program);
            if (symbol.Kind != RawShapeTokenKind.Symbol || symbol.Payload is not MethodInfo candidate)
                return false;
            method = candidate;
        }

        header = new IrOperatorHeader(
            method,
            (token.Bits & 1) != 0,
            (token.Bits & 2) != 0,
            (token.Bits & 8) != 0);
        return true;
    }

    /// <summary>
    /// Decodes the root registered for <paramref name="root"/> in <paramref name="analysis"/>.
    /// Returns <see langword="false"/> when the program does not carry the root or the token
    /// grammar does not align with the decoded subtree.
    /// </summary>
    internal static bool TryDecode(QueryAnalysis analysis, Expression root, out IrOperation[] operations)
    {
        operations = [];
        if (!analysis.TryGetExpression(root, out var cursor) || analysis.Body is not { } program)
            return false;
        return TryDecode(program, ref cursor, analysis.Captures, out operations, analysis);
    }

    /// <summary>
    /// Decodes one subtree from <paramref name="cursor"/> and verifies the expression-end token
    /// that follows it. Capture-slot indices continue from the cursor's slot position, exactly
    /// as the slot layout recorded them at emission.
    /// </summary>
    internal static bool TryDecode(PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor,
        ShapeCapture[] captures, out IrOperation[] operations, QueryAnalysis? analysis = null)
    {
        var decoder = new Decoder(program, ref cursor, captures, analysis);
        var root = decoder.DecodeNode();
        operations = root >= 0 && !decoder.Failed ? decoder.Ops.ToArray() : [];
        if (decoder.Failed)
            return false;

        cursor = decoder.Cursor;
        var end = cursor.Next(program);
        return end.Kind == RawShapeTokenKind.ExpressionEnd;
    }

    internal static bool TryDecodeOperand(PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor,
        ShapeCapture[] captures, RawShapeToken first, out IrOperation[] operations, QueryAnalysis? analysis = null)
    {
        var decoder = new Decoder(program, ref cursor, captures, analysis);
        var index = decoder.DecodeNode(first);
        if (decoder.Failed || index < 0)
        {
            operations = [];
            return false;
        }

        operations = decoder.Ops.ToArray();
        cursor = decoder.Cursor;
        return true;
    }

    private sealed class Decoder
    {
        private readonly PackedShapeTokens _program;
        private readonly ShapeCapture[] _captures;
        private readonly QueryAnalysis? _analysis;
        private readonly List<(int Id, bool IsRoot)> _activeLambdaParameters = [];
        private PackedShapeTokens.Cursor _cursor;
        private int _slot;
        private readonly Dictionary<int, int> _computedBindingSlots;

        internal Decoder(PackedShapeTokens program, ref PackedShapeTokens.Cursor cursor, ShapeCapture[] captures,
            QueryAnalysis? analysis = null)
        {
            _program = program;
            _cursor = cursor;
            _captures = captures;
            _analysis = analysis;
            _slot = cursor.Slot;
            _computedBindingSlots = [];
        }

        internal List<IrOperation> Ops { get; } = [];

        internal bool Failed { get; private set; }

        internal PackedShapeTokens.Cursor Cursor => _cursor with { Slot = _slot };

        private RawShapeToken Next() => _cursor.Next(_program);

        private bool Expect(RawShapeTokenKind kind, out RawShapeToken token)
        {
            token = Next();
            if (token.Kind != kind)
            {
                Failed = true;
                return false;
            }

            return true;
        }

        private int DecodeCount()
        {
            return Expect(RawShapeTokenKind.Count, out var token) ? (int)token.Bits : -1;
        }

        private MemberInfo? DecodeSymbol()
        {
            var token = Next();
            if (token.Kind == RawShapeTokenKind.Null)
                return null;
            if (token.Kind != RawShapeTokenKind.Symbol || token.Payload is not MemberInfo member)
            {
                Failed = true;
                return null;
            }

            return member;
        }

        private int DecodeChildOrNull()
        {
            var saved = _cursor;
            var token = Next();
            if (token.Kind == RawShapeTokenKind.Null)
                return -1;
            if (token.Kind == RawShapeTokenKind.AppliedChildConsumed)
            {
                _cursor = saved;
                return DecodeNode();
            }

            _cursor = saved;
            return DecodeNode();
        }

        private void DecodeArguments(int count)
        {
            for (var i = 0; i < count && !Failed; i++)
                DecodeNode();
        }

        private List<IrInitializer> DecodeInitializers()
        {
            var result = new List<IrInitializer>();
            var count = DecodeCount();
            for (var i = 0; i < count && !Failed; i++)
            {
                var method = DecodeSymbol() as MethodInfo;
                var args = DecodeCount();
                var argOps = new int[args];
                for (var a = 0; a < args && !Failed; a++)
                    argOps[a] = DecodeNode();
                if (method is not null)
                    result.Add(new IrInitializer(method, argOps));
            }
            return result;
        }

        private List<(MemberInfo? Member, int ValueOp, int Kind)> DecodeBindings()
        {
            var result = new List<(MemberInfo?, int, int)>();
            var count = DecodeCount();
            for (var i = 0; i < count && !Failed; i++)
                result.Add(DecodeBinding());
            return result;
        }

        private (MemberInfo? Member, int ValueOp, int Kind) DecodeBinding()
        {
            if (!Expect(RawShapeTokenKind.Scalar, out var kind))
                return (null, -1, -1);
            var member = DecodeSymbol();
            if (Failed)
                return (member, -1, (int)kind.Bits);

            return (int)kind.Bits switch
            {
                // MemberBindingType.Assignment
                0 => (member, DecodeNode(), 0),
                // MemberBindingType.ListBinding: the lowering emission writes the initializer count first.
                1 => (member, DecodeInitializers().Count >= 0 ? -1 : -1, 1),
                // MemberBindingType.MemberMemberBinding
                2 => (member, DecodeBindings().Count >= 0 ? -1 : -1, 2),
                _ => (member, FailBinding(), -1),
            };
        }

        private int FailBinding()
        {
            Failed = true;
            return -1;
        }

        private int Add(IrOperation operation)
        {
            Ops.Add(operation);
            return Ops.Count - 1;
        }

        private int Reserve(ExpressionType nodeType, Type resultType)
            => Add(new IrOperation { NodeType = nodeType, ResultType = resultType });

        private void Patch(int index, Func<IrOperation, IrOperation> update)
            => Ops[index] = update(Ops[index]);

        internal int DecodeNode() => Failed ? -1 : DecodeNode(Next());

        internal int DecodeNode(RawShapeToken token)
        {
            var instructionIndex = _cursor.Index - 1;
            var index = DecodeNodeCore(token);
            if (index >= 0)
            {
                Ops[index].InstructionIndex = instructionIndex;
                if (_computedBindingSlots.TryGetValue(instructionIndex, out var bindingSlot))
                    Ops[index].ComputedBindingSlot = bindingSlot;
            }
            return index;
        }

        private int DecodeNodeCore(RawShapeToken token)
        {
            if (Failed)
                return -1;

            if (token.Kind == RawShapeTokenKind.AppliedChildConsumed)
            {
                if (token.Payload is not Type consumedType)
                {
                    Failed = true;
                    return -1;
                }

                return Reserve((ExpressionType)token.Bits, consumedType);
            }

            if (token.Kind != RawShapeTokenKind.Node || token.Payload is not Type resultType)
            {
                Failed = true;
                return -1;
            }

            var nodeType = (ExpressionType)token.Bits;
            var index = Reserve(nodeType, resultType);

            // Binary and unary expression nodes share one emitted shape: an operator header
            // (flags plus the exact overload symbol) followed by their operand subtrees.
            if (IsBinaryNodeType(nodeType))
            {
                if (!TryReadOperatorHeader(_program, ref _cursor, out var binaryHeader))
                {
                    Failed = true;
                    return -1;
                }

                var left = DecodeNode();
                var right = DecodeNode();
                Patch(index, op => new IrOperation
                {
                    NodeType = op.NodeType,
                    ResultType = op.ResultType,
                    OperatorMethod = binaryHeader.Method,
                    IsLifted = binaryHeader.IsLifted,
                    IsLiftedToNull = binaryHeader.IsLiftedToNull,
                    HasConversion = binaryHeader.HasConversion,
                    ChildIndex = left >= 0 ? left : null,
                    RightChildIndex = right >= 0 ? right : null,
                    LookupKeyIndex = nodeType == ExpressionType.ArrayIndex && right >= 0 ? right : null,
                });
                if (binaryHeader.HasConversion)
                    DecodeNode();
                return index;
            }

            if (IsUnaryNodeType(nodeType))
            {
                if (!TryReadOperatorHeader(_program, ref _cursor, out var unaryHeader))
                {
                    Failed = true;
                    return -1;
                }

                var operand = DecodeNode();
                Patch(index, op => new IrOperation
                {
                    NodeType = op.NodeType,
                    ResultType = op.ResultType,
                    OperatorMethod = unaryHeader.Method,
                    IsLifted = unaryHeader.IsLifted,
                    IsLiftedToNull = unaryHeader.IsLiftedToNull,
                    HasConversion = unaryHeader.HasConversion,
                    ChildIndex = operand >= 0 ? operand : null,
                    ConversionSourceType = nodeType is ExpressionType.Convert or ExpressionType.ConvertChecked && operand >= 0
                        ? Ops[operand].ResultType
                        : op.ConversionSourceType,
                });
                return index;
            }

            switch (nodeType)
            {
                case ExpressionType.Lambda:
                {
                    var lambdaInstruction = _cursor.Index - 1;
                    var count = DecodeCount();
                    if (Failed)
                        return -1;
                    var parameters = new Type[count];
                    for (var i = 0; i < count; i++)
                    {
                        if (!Expect(RawShapeTokenKind.Parameter, out var parameter) || parameter.Payload is not Type parameterType)
                            return -1;
                        parameters[i] = parameterType;
                    }

                    var declarations = _analysis?.FindLambdaParameters(lambdaInstruction);
                    var parameterStart = _activeLambdaParameters.Count;
                    if (declarations is not null)
                    {
                        for (var i = 0; i < declarations.Length; i++)
                            _activeLambdaParameters.Add((declarations[i].Id, index == 0));
                    }

                    var body = DecodeNode();
                    if (_activeLambdaParameters.Count > parameterStart)
                        _activeLambdaParameters.RemoveRange(parameterStart, _activeLambdaParameters.Count - parameterStart);
                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        ParameterTypes = parameters,
                        LambdaParameters = declarations,
                        ChildIndex = body >= 0 ? body : null,
                    });
                    return index;
                }

                case ExpressionType.Call:
                {
                    var symbol = DecodeSymbol();
                    var instance = DecodeChildOrNull();
                    var count = DecodeCount();
                    if (Failed)
                        return -1;
                    var operands = new int[count + (instance >= 0 ? 1 : 0)];
                    var offset = instance >= 0 ? 1 : 0;
                    if (offset != 0)
                        operands[0] = instance;
                    var firstArgument = Ops.Count;
                    for (var i = 0; i < count && !Failed; i++)
                        operands[offset + i] = DecodeNode();
                    var callOperand = new IrOperand();
                    if (!Failed && symbol is MethodInfo { Name: nameof(SqlFunctions.Parameter) } method
                        && method.DeclaringType == typeof(SqlFunctions)
                        && count == 1 && Ops[firstArgument].Operand is { Kind: IrOperandKind.Literal, LiteralValue: int positional })
                    {
                        callOperand = new IrOperand
                        {
                            Kind = IrOperandKind.PositionalParameter,
                            ValueType = resultType,
                            PositionalIndex = positional,
                        };
                    }

                    Ops[index] = new IrOperation
                    {
                        NodeType = nodeType,
                        ResultType = resultType,
                        Symbol = symbol,
                        CallOperands = operands,
                        HasCallReceiver = offset != 0,
                        Operand = callOperand,
                    };
                    return index;
                }

                case ExpressionType.MemberAccess:
                {
                    var symbol = DecodeSymbol();
                    Patch(index, op => WithSymbol(op, symbol));
                    var saved = _cursor;
                    var owner = Next();
                    if (owner.Kind == RawShapeTokenKind.OwnerType)
                    {
                        if (typeof(QueryCommand).IsAssignableFrom(resultType))
                        {
                            // A captured command member inlines the child program after the owner
                            // token; the decoder does not guess that alignment.
                            Failed = true;
                            return -1;
                        }

                        var slot = _slot++;
                        var capture = slot >= 0 && slot < _captures.Length ? _captures[slot] : null;
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            Symbol = op.Symbol,
                            Operand = new IrOperand
                            {
                                Kind = IrOperandKind.CaptureSlot,
                                ValueType = capture?.ValueType ?? resultType,
                                Member = symbol,
                                SourceType = owner.Payload as Type,
                                SlotIndex = slot,
                                SlotName = capture?.Name,
                                AliasOrdinal = -1,
                            },
                        });
                        return index;
                    }

                    if (owner.Kind == RawShapeTokenKind.Null)
                    {
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            Symbol = op.Symbol,
                            Operand = new IrOperand
                            {
                                Kind = IrOperandKind.StaticMember,
                                ValueType = resultType,
                                Member = symbol,
                                AliasOrdinal = -1,
                                SlotIndex = -1,
                            },
                        });
                        return index;
                    }

                    _cursor = saved;
                    var ownerIndex = DecodeNode();
                    if (ownerIndex >= 0)
                    {
                        Ops[index] = new IrOperation
                        {
                            NodeType = nodeType,
                            ResultType = resultType,
                            Symbol = symbol,
                            ChildIndex = ownerIndex,
                        };
                    }
                    if (!Failed && ownerIndex >= 0 && Ops[ownerIndex].Operand is
                        { ProjectionType: null, SourceType: { } projection } projectionOperand
                        && projection.IsAssignableTo(typeof(IProjection))
                        && Ops[ownerIndex].Symbol is { } slotMember
                        && ProjectionAliasCache.GetMemberSlot(slotMember) is int projectionSlot)
                    {
                        Ops[index] = new IrOperation
                        {
                            NodeType = nodeType,
                            ResultType = resultType,
                            Symbol = symbol,
                            Operand = new IrOperand
                            {
                                Kind = IrOperandKind.Column,
                                ValueType = resultType,
                                Member = symbol,
                                SourceType = Ops[ownerIndex].ResultType,
                                ProjectionType = projection,
                                ProjectionSlot = projectionSlot,
                                AliasOrdinal = projectionOperand.AliasOrdinal,
                            },
                        };
                        return index;
                    }
                    if (!Failed && ownerIndex >= 0 && Ops[ownerIndex].NodeType == ExpressionType.Parameter
                        && Ops[ownerIndex].Operand.Kind is IrOperandKind.EntitySource or IrOperandKind.NavigationAlias)
                    {
                        var ownerOperand = Ops[ownerIndex].Operand;
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            Symbol = op.Symbol,
                            Operand = new IrOperand
                            {
                                Kind = IrOperandKind.Column,
                                ValueType = resultType,
                                Member = symbol,
                                SourceType = ownerOperand.SourceType,
                                AliasOrdinal = ownerOperand.AliasOrdinal,
                                SlotIndex = -1,
                            },
                        });
                    }

                    return index;
                }

                case ExpressionType.Parameter:
                {
                    var parameterInstruction = _cursor.Index - 1;
                    var parameter = Next();
                    IrOperand operand;
                    if (parameter.Kind == RawShapeTokenKind.NavigationParameter)
                    {
                        operand = new IrOperand
                        {
                            Kind = IrOperandKind.NavigationAlias,
                            ValueType = resultType,
                            SourceType = parameter.Payload as Type,
                            AliasOrdinal = (int)parameter.Bits,
                            SlotIndex = -1,
                        };
                    }
                    else if (parameter.Kind == RawShapeTokenKind.Parameter)
                    {
                        var referenceId = _analysis?.FindLambdaParameterId(parameterInstruction);
                        var nestedLambdaId = -1;
                        if (referenceId is int id)
                        {
                            for (var i = _activeLambdaParameters.Count - 1; i >= 0; i--)
                            {
                                if (_activeLambdaParameters[i].Id != id)
                                    continue;
                                if (!_activeLambdaParameters[i].IsRoot)
                                    nestedLambdaId = id;
                                break;
                            }
                        }
                        operand = nestedLambdaId >= 0
                            ? new IrOperand
                            {
                                Kind = IrOperandKind.LambdaParameter,
                                ValueType = resultType,
                                LambdaParameterId = nestedLambdaId,
                                AliasOrdinal = -1,
                                SlotIndex = -1,
                            }
                            : new IrOperand
                            {
                                Kind = IrOperandKind.EntitySource,
                                ValueType = resultType,
                                SourceType = parameter.Payload as Type,
                                AliasOrdinal = -1,
                                SlotIndex = -1,
                            };
                    }
                    else
                    {
                        Failed = true;
                        return -1;
                    }

                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        Operand = operand,
                    });
                    return index;
                }

                case ExpressionType.Constant:
                {
                    if (!Expect(RawShapeTokenKind.Constant, out var constant))
                        return -1;
                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        Operand = new IrOperand
                        {
                            Kind = IrOperandKind.Literal,
                            ValueType = resultType,
                            LiteralValue = constant.Payload,
                            AliasOrdinal = -1,
                            SlotIndex = -1,
                        },
                    });
                    return index;
                }

                case ExpressionType.Default:
                    return index;

                case ExpressionType.Conditional:
                {
                    var test = DecodeNode();
                    var whenTrue = DecodeNode();
                    var whenFalse = DecodeNode();
                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        ChildIndex = test >= 0 ? test : null,
                        RightChildIndex = whenTrue >= 0 ? whenTrue : null,
                        FalseChildIndex = whenFalse >= 0 ? whenFalse : null,
                    });
                    return index;
                }

                case ExpressionType.New:
                {
                    var symbol = DecodeSymbol();
                    var count = DecodeCount();
                    if (Failed)
                        return -1;
                    var operands = new int[count];
                    for (var i = 0; i < count && !Failed; i++)
                        operands[i] = DecodeNode();
                    var memberList = Next();
                    if (memberList.Kind is not (RawShapeTokenKind.Null or RawShapeTokenKind.Count))
                    {
                        Failed = true;
                        return -1;
                    }
                    var membersCount = memberList.Kind == RawShapeTokenKind.Null ? 0 : (int)memberList.Bits;
                    if (Failed)
                        return -1;
                    var members = new MemberInfo?[membersCount];
                    for (var i = 0; i < membersCount; i++)
                        members[i] = DecodeSymbol();
                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        Symbol = symbol,
                        ConstructorOperands = operands,
                        Members = members,
                    });
                    return index;
                }

                case ExpressionType.MemberInit:
                {
                    // #559 B-04: record the inner construction and assignment bindings so the
                    // interpreter can evaluate MemberInit in the standard route.
                    var ctorIndex = DecodeNode();
                    var bindings = DecodeBindings();
                    if (!Failed && ctorIndex >= 0)
                    {
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            ChildIndex = ctorIndex,
                            Members = bindings.Select(b => b.Member).ToArray(),
                            BindingOperands = bindings.Select(b => b.ValueOp).ToArray(),
                            BindingKinds = bindings.Select(b => b.Kind).ToArray(),
                        });
                    }
                    return index;
                }

                case ExpressionType.ListInit:
                {
                    // #559 B-04: record the inner construction and Add-like initializers.
                    var instanceIndex = DecodeNode();
                    var initializers = DecodeInitializers();
                    if (!Failed && instanceIndex >= 0)
                    {
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            ChildIndex = instanceIndex,
                            Initializers = initializers.ToArray(),
                        });
                    }
                    return index;
                }

                case ExpressionType.NewArrayBounds:
                case ExpressionType.NewArrayInit:
                {
                    var count = DecodeCount();
                    if (Failed)
                        return -1;
                    var elements = new int[count];
                    for (var i = 0; i < count && !Failed; i++)
                        elements[i] = DecodeNode();
                    Ops[index] = new IrOperation
                    {
                        NodeType = nodeType,
                        ResultType = resultType,
                        ArrayElements = elements,
                    };
                    return index;
                }

                case ExpressionType.Index:
                {
                    var symbol = DecodeSymbol();
                    DecodeChildOrNull();
                    var count = DecodeCount();
                    var key = Ops.Count;
                    DecodeArguments(count);
                    Ops[index] = new IrOperation
                    {
                        NodeType = nodeType,
                        ResultType = resultType,
                        Symbol = symbol,
                        LookupKeyIndex = count == 1 && !Failed ? key : null,
                    };
                    return index;
                }

                case ExpressionType.Invoke:
                {
                    // #559 B-04: record delegate + argument operation indices for evaluation.
                    var delegateIndex = DecodeNode();
                    var count = DecodeCount();
                    var operands = new int[count + 1];
                    operands[0] = delegateIndex;
                    for (var i = 0; i < count && !Failed; i++)
                        operands[i + 1] = DecodeNode();
                    if (!Failed && delegateIndex >= 0)
                    {
                        Patch(index, op => new IrOperation
                        {
                            NodeType = op.NodeType,
                            ResultType = op.ResultType,
                            CallOperands = operands,
                            HasCallReceiver = true,
                        });
                    }
                    return index;
                }

                case ExpressionType.TypeIs:
                {
                    if (!Expect(RawShapeTokenKind.Type, out var typeOperand))
                        return -1;
                    Patch(index, op => new IrOperation
                    {
                        NodeType = op.NodeType,
                        ResultType = op.ResultType,
                        TypeOperand = typeOperand.Payload as Type,
                    });
                    DecodeNode();
                    return index;
                }

                case ExpressionType.Block:
                {
                    var variables = DecodeCount();
                    DecodeArguments(variables);
                    var expressions = DecodeCount();
                    DecodeArguments(expressions);
                    return index;
                }

                case ExpressionType.Goto:
                {
                    if (!Expect(RawShapeTokenKind.Scalar, out _))
                        return -1;
                    if (!Expect(RawShapeTokenKind.Reference, out _))
                        return -1;
                    DecodeChildOrNull();
                    return index;
                }

                case ExpressionType.Label:
                {
                    if (!Expect(RawShapeTokenKind.Reference, out _))
                        return -1;
                    DecodeChildOrNull();
                    return index;
                }

                case ExpressionType.Loop:
                {
                    if (!Expect(RawShapeTokenKind.Reference, out _))
                        return -1;
                    if (!Expect(RawShapeTokenKind.Reference, out _))
                        return -1;
                    DecodeNode();
                    return index;
                }

                case ExpressionType.Switch:
                {
                    Patch(index, MemberlessWithSymbol(DecodeSymbol()));
                    DecodeNode();
                    DecodeChildOrNull();
                    var cases = DecodeCount();
                    for (var i = 0; i < cases && !Failed; i++)
                    {
                        DecodeNode();
                        var values = DecodeCount();
                        DecodeArguments(values);
                    }

                    return index;
                }

                case ExpressionType.Try:
                {
                    DecodeNode();
                    DecodeChildOrNull();
                    DecodeChildOrNull();
                    var handlers = DecodeCount();
                    for (var i = 0; i < handlers && !Failed; i++)
                    {
                        DecodeNode();
                        DecodeChildOrNull();
                        DecodeChildOrNull();
                        if (!Expect(RawShapeTokenKind.Type, out _))
                            return -1;
                    }

                    return index;
                }

                case ExpressionType.RuntimeVariables:
                {
                    var count = DecodeCount();
                    DecodeArguments(count);
                    return index;
                }

                case ExpressionType.Extension:
                {
                    if (!Expect(RawShapeTokenKind.Object, out _))
                        return -1;
                    return index;
                }

                default:
                    Failed = true;
                    return -1;
            }
        }

        private static IrOperation WithSymbol(IrOperation op, MemberInfo? symbol)
            => new()
            {
                NodeType = op.NodeType,
                ResultType = op.ResultType,
                OperatorMethod = op.OperatorMethod,
                IsLifted = op.IsLifted,
                IsLiftedToNull = op.IsLiftedToNull,
                HasConversion = op.HasConversion,
                ConversionSourceType = op.ConversionSourceType,
                Symbol = symbol,
                TypeOperand = op.TypeOperand,
                ParameterTypes = op.ParameterTypes,
                LambdaParameters = op.LambdaParameters,
                Members = op.Members,
                Operand = op.Operand,
            };

        private static Func<IrOperation, IrOperation> MemberlessWithSymbol(MemberInfo? symbol)
            => op => WithSymbol(op, symbol);

        private static bool IsBinaryNodeType(ExpressionType nodeType)
            => nodeType is ExpressionType.Add or ExpressionType.AddChecked
                or ExpressionType.Subtract or ExpressionType.SubtractChecked
                or ExpressionType.Multiply or ExpressionType.MultiplyChecked
                or ExpressionType.Divide or ExpressionType.Modulo
                or ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr
                or ExpressionType.Power or ExpressionType.LeftShift or ExpressionType.RightShift
                or ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.AndAlso or ExpressionType.OrElse
                or ExpressionType.Coalesce or ExpressionType.ArrayIndex;

        private static bool IsUnaryNodeType(ExpressionType nodeType)
            => nodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
                or ExpressionType.Negate or ExpressionType.NegateChecked
                or ExpressionType.Not or ExpressionType.OnesComplement
                or ExpressionType.UnaryPlus or ExpressionType.Quote
                or ExpressionType.Increment or ExpressionType.Decrement
                or ExpressionType.IsTrue or ExpressionType.IsFalse
                or ExpressionType.TypeAs;
    }
}
