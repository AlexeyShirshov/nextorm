using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

// Lower scalar operands from the same prefix instructions used by the key. Decode the
// complete instruction before emitting text or reading a slot: an unsupported operator
// must not leave a partial parameter or evaluate a getter on a rejected translation.
internal static class IrSqlCompiler
{
    internal static bool TryEmit(BaseExpressionVisitor visitor, Expression root, bool predicate)
    {
        if (visitor.IsParamMode || visitor.QueryProvider is not QueryCommand command
            || command.Prep?.Analysis is not { Body: { } program } analysis
            || !analysis.TryGetExpression(root, out var cursor))
            return false;

        var node = cursor.Next(program);
        if (node.Kind != RawShapeTokenKind.Node)
            return false;
        if ((ExpressionType)node.Bits == ExpressionType.Lambda)
        {
            var count = cursor.Next(program);
            if (count.Kind != RawShapeTokenKind.Count)
                return false;
            for (var i = 0; i < count.Bits; i++)
                cursor.Next(program);
            node = cursor.Next(program);
        }
        if (node.Kind != RawShapeTokenKind.Node)
            return false;

        // Resolve the whole clause without evaluating a slot. Then emit from the
        // instruction stream in SQL order; no user code runs in the validation pass.
        var check = cursor;
        if (!Compile(visitor, analysis, program, ref check, node, predicate, emit: false)
            || check.Next(program).Kind != RawShapeTokenKind.ExpressionEnd)
            return false;
        if (!Compile(visitor, analysis, program, ref cursor, node, predicate, emit: true))
            throw new InvalidOperationException("The resolved SQL operand changed during rendering.");
        return true;
    }

    private static bool Compile(BaseExpressionVisitor visitor, QueryAnalysis analysis, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, bool predicate, bool emit)
    {
        if (node.Kind != RawShapeTokenKind.Node)
            return false;
        var op = (ExpressionType)node.Bits;
        // The public ordering selectors return object. Built-in boxing does not add SQL syntax.
        if (!predicate && op == ExpressionType.Convert && node.Payload is Type target && target == typeof(object))
        {
            if (cursor.Next(program) is not { Kind: RawShapeTokenKind.Scalar, Bits: 0 })
                return false;
            var operand = cursor.Next(program);
            return Compile(visitor, analysis, program, ref cursor, operand, predicate: false, emit);
        }

        var logical = op is ExpressionType.AndAlso or ExpressionType.OrElse;
        var infix = op switch
        {
            ExpressionType.AndAlso => visitor.Kw(" and "),
            ExpressionType.OrElse => visitor.Kw(" or "),
            ExpressionType.Equal => " = ",
            ExpressionType.NotEqual => " != ",
            ExpressionType.LessThan => " < ",
            ExpressionType.LessThanOrEqual => " <= ",
            ExpressionType.GreaterThan => " > ",
            ExpressionType.GreaterThanOrEqual => " >= ",
            ExpressionType.Add => " + ",
            ExpressionType.Subtract => " - ",
            ExpressionType.Multiply => " * ",
            ExpressionType.Divide => " / ",
            ExpressionType.Modulo => " % ",
            _ => null
        };

        if (infix is null)
        {
            if (predicate || !ReadOperand(visitor, program, ref cursor, node, out var value))
                return false;
            if (emit)
                value.Emit(visitor, analysis);
            return true;
        }

        if (predicate != (node.Payload is Type result && result == typeof(bool)) || cursor.Next(program).Bits != 0)
            return false;
        var wrap = !predicate || op is not (ExpressionType.Equal or ExpressionType.NotEqual);
        if (emit && wrap)
        {
            visitor.NeedAliasForColumn = true;
            visitor.Builder!.Append('(');
        }
        var first = cursor.Next(program);
        if (!Compile(visitor, analysis, program, ref cursor, first, logical, emit))
            return false;
        if (emit)
            visitor.Builder!.Append(infix);
        var second = cursor.Next(program);
        if (!Compile(visitor, analysis, program, ref cursor, second, logical, emit))
            return false;
        if (emit && wrap)
            visitor.Builder!.Append(')');
        return true;
    }

    private static bool ReadOperand(BaseExpressionVisitor visitor, PackedShapeTokens program,
        ref PackedShapeTokens.Cursor cursor, RawShapeToken node, out Operand operand)
    {
        operand = default;
        if (node.Kind != RawShapeTokenKind.Node || node.Payload is not Type type
            || !(type == typeof(int) || type == typeof(long) || type == typeof(short)
                || type == typeof(byte) || type == typeof(double) || type == typeof(float)))
            return false;

        switch ((ExpressionType)node.Bits)
        {
            case ExpressionType.Parameter:
                if (cursor.Next(program).Kind != RawShapeTokenKind.Parameter || type != visitor.EntityType
                    || visitor.ColumnsProvider.FindQueryCommand(type, visitor.IncludeNestedSources).Item2?.SelectList
                        is not [{ PropertyType: var propertyType } scalar] || propertyType != type
                    || string.IsNullOrEmpty(scalar.PropertyName ?? scalar.OutputName))
                    return false;
                operand = new Operand(type, null, null, null, -2);
                return true;
            case ExpressionType.Constant:
                var literal = cursor.Next(program);
                if (literal.Kind != RawShapeTokenKind.Constant)
                    return false;
                operand = new Operand(type, literal.Payload, null, null, -1);
                return true;
            case ExpressionType.Call:
                if (cursor.Next(program) is not { Kind: RawShapeTokenKind.Symbol, Payload: MethodInfo method }
                    || method.DeclaringType != typeof(SqlFunctions) || method.Name != nameof(SqlFunctions.Parameter)
                    || cursor.Next(program).Kind != RawShapeTokenKind.Null
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Count, Bits: 1 }
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Node, Bits: (int)ExpressionType.Constant, Payload: Type indexType }
                    || indexType != typeof(int)
                    || cursor.Next(program) is not { Kind: RawShapeTokenKind.Constant, Payload: int index } || index < 0)
                    return false;
                operand = new Operand(type, null, null, null, -1, index);
                return true;
            case ExpressionType.MemberAccess:
                var symbol = cursor.Next(program);
                var owner = cursor.Next(program);
                if (owner.Kind == RawShapeTokenKind.Node && owner.Bits == (int)ExpressionType.MemberAccess)
                {
                    // A chain of captured fields or properties is one slot. Do not consume
                    // provider-translated members such as string.Length or DateTime.Year.
                    while (owner.Kind == RawShapeTokenKind.Node && owner.Bits == (int)ExpressionType.MemberAccess)
                    {
                        if (owner.Payload is not Type receiver || receiver.IsValueType || receiver == typeof(string)
                            || receiver.IsArray || receiver.IsAssignableTo(typeof(System.Collections.IEnumerable)))
                            return false;
                        if (cursor.Next(program).Kind != RawShapeTokenKind.Symbol)
                            return false;
                        owner = cursor.Next(program);
                    }
                }
                if (owner.Kind == RawShapeTokenKind.OwnerType && symbol.Payload is FieldInfo or PropertyInfo)
                {
                    operand = new Operand(type, null, null, null, cursor.Slot++);
                    return true;
                }
                if (owner.Kind != RawShapeTokenKind.Node || owner.Bits != (int)ExpressionType.Parameter
                    || owner.Payload is not Type sourceType || sourceType != visitor.EntityType || symbol.Payload is not PropertyInfo property
                    || visitor.ColumnsProvider.HasAliases && !visitor.DontNeedAlias
                    || visitor.ColumnsProvider.FindQueryCommand(visitor.EntityType, visitor.IncludeNestedSources).Item2 is not null
                    || visitor.EntityType.IsAssignableTo(typeof(IProjection))
                    || MemberTranslator.ResolveConverter(visitor, property) is not null)
                    return false;
                if (cursor.Next(program).Kind != RawShapeTokenKind.Parameter)
                    return false;
                var column = MemberTranslator.ResolveRangeColumnsMember(visitor, property)
                    ?? property.GetPropertyColumnName(visitor.Options, visitor.EntityType);
                if (string.IsNullOrEmpty(column))
                    return false;
                operand = new Operand(type, null, column,
                    MemberTranslator.ResolveCollation(visitor, visitor.EntityType, property), -1);
                return true;
            default:
                return false;
        }
    }

    private readonly record struct Operand(Type Type, object? Literal, string? Column, string? Collation, int Slot, int Position = -1)
    {
        internal void Emit(BaseExpressionVisitor visitor, QueryAnalysis analysis)
        {
            if (Position >= 0)
                NormSqlTranslator.EmitPositionalParameter(visitor, Position);
            else if (Column is not null)
            {
                MemberTranslator.AppendColumn(visitor, Column, Collation);
                visitor.ColumnName = Column;
            }
            else if (Slot == -2)
            {
                if (!MemberTranslator.TryEmitScalarSource(visitor, Type))
                    throw new InvalidOperationException("The scalar source is no longer available.");
            }
            else if (Slot >= 0)
            {
                var source = analysis.SlotSources[Slot];
                var name = visitor.Options.ParameterNamePrefix + analysis.Captures[Slot].Name;
                var values = CapturedValueCache.Current ?? new CapturedValueCache(analysis);
                visitor.EmitParameter(visitor.TryAddCapturedParameter(name, values.ReadSlot(analysis, Slot, visitor.QueryProvider), source));
            }
            else
                visitor.TryEmitValue(Type, Literal);
        }
    }
}
