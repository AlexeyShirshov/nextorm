using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Fallback counters for the in-memory IR interpreter (issue #551, lesson 550-PD5): every site that
/// cannot interpret a packed root and falls back to the legacy compiled delegate increments its
/// named counter, so fallback reachability is measured, never inferred from absence in search.
/// </summary>
internal static class InMemoryIrFallbackCounters
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> Counts = new();

    internal static void Increment(string site)
        => Counts.AddOrUpdate(site, 1, static (_, value) => value + 1);

    internal static long Get(string site)
        => Counts.TryGetValue(site, out var value) ? value : 0;

    internal static void Reset() => Counts.Clear();
}

/// <summary>
/// Interprets packed IR roots decoded by <see cref="IrOperationDecoder"/> for the in-memory
/// provider (issue #551): per-row evaluation over CLR objects without
/// expression compilation on the target sites. Programs are built at
/// preparation from role cursors / packed roots; authored expression trees and compiled
/// delegates are never consulted on the interpreted path (strip fresh-miss, OQ-551-2).
/// </summary>
internal static class InMemoryIrInterpreter
{
    internal sealed class Program
    {
        internal required IrOperation[] Ops { get; init; }
        internal QueryAnalysis? Analysis { get; init; }
        internal ShapeCapture[]? StandaloneCaptures { get; init; }
        internal object?[]? StandaloneHandles { get; init; }
        // Per-operation source ordinals resolved from the root lambda's parameter declarations
        // (issue #551): join-condition parameters decode as EntitySource operands without an
        // alias ordinal, so the declaration identity is the only reliable binding signal.
        internal int[]? ParamOrdinals { get; init; }
        // Index-operation -> referenced subquery command (correlated terminals, issue #551):
        // resolved from the analysis command graph at build time so execution binds per-row
        // outer values through the correlated plan without reading authored trees.
        internal Dictionary<int, QueryCommand>? SubqueriesByOp { get; init; }

        // A key detached from the query registry can be interpreted even when another
        // clause in the enclosing command owns a correlated subquery.
        internal bool IsIndependentSortKey => SubqueriesByOp is not { Count: > 0 }
            && !Ops.Any(static operation =>
                typeof(IQueryRegistry).IsAssignableFrom(operation.ResultType)
                || typeof(QueryCommand).IsAssignableFrom(operation.ResultType)
                || operation.ResultType == typeof(OuterRefMarker));
    }

    internal sealed class Env
    {
        internal object? Entity;
        internal object?[]? Sources;
        internal object?[]? Params;
        internal InMemoryDataContext? Context;
        internal Dictionary<int, object?>? LambdaValues;
        internal List<object?>? GroupRows;
        internal CapturedSlotCache? SlotCache;
        internal Dictionary<int, int>? ParamOpBinding;
        internal Dictionary<Type, int>? ParamOrdinalByType;
        internal CorrelationScope? Correlation;
        internal bool CorrelatedSort;

        internal InMemoryCorrelatedPlan GetCorrelatedPlan(QueryCommand command)
            => Correlation is { } scope ? scope.GetPlan(Context!, command) : Context!.GetCorrelatedPlan(command, CorrelatedSort);

        internal Env CloneForLambda(int id, object? value)
        {
            var lambda = LambdaValues is null ? new Dictionary<int, object?>() : new Dictionary<int, object?>(LambdaValues);
            lambda[id] = value;
            return new Env
            {
                // The nested lambda's own parameter shadows the outer sources: its EntitySource
                // operands decode without parameter identity, so the element is the only source
                // they can resolve against (outer references inside nested lambdas stay on the
                // correlated-plan path, not this one).
                Entity = value,
                Sources = value is null ? null : [value],
                Params = Params,
                Context = Context,
                LambdaValues = lambda,
                GroupRows = GroupRows,
                SlotCache = SlotCache,
                Correlation = Correlation,
                CorrelatedSort = CorrelatedSort,
            };
        }
    }

    internal sealed class CapturedSlotCache(Program program)
    {
        private readonly Dictionary<int, object?> _values = [];
        private readonly Program _program = program;

        internal object? ReadSlot(int slot)
        {
            if (_values.TryGetValue(slot, out var cached))
                return cached;

            var (capture, receiver, isStatic) = _program.Analysis is { } analysis
                ? (analysis.Captures[slot], analysis.Handles[slot], analysis.Result is { } result && (uint)slot < (uint)result.Slots.Length && result.Slots[slot].IsStatic)
                : (_program.StandaloneCaptures![slot], _program.StandaloneHandles![slot], false);
            var value = ReadSlotPath(capture, receiver, isStatic);
            _values[slot] = value;
            return value;
        }

        private static object? ReadSlotPath(ShapeCapture capture, object? receiver, bool isStatic)
        {
            object? current = receiver;
            for (var i = 0; i < capture.Path.Length; i++)
            {
                var member = capture.Path[i];
                var onType = current?.GetType() ?? member.DeclaringType;
                current = member switch
                {
                    PropertyInfo property => property.GetValue(i == 0 && isStatic ? null : current),
                    FieldInfo field => field.GetValue(i == 0 && isStatic ? null : current),
                    _ => throw new InMemoryIrUnsupportedException($"Slot path member kind '{member.GetType().Name}' is not supported."),
                };
                _ = onType;
                if (current is null && i < capture.Path.Length - 1)
                    return null;
            }
            return current;
        }
    }

    internal sealed class InMemoryIrUnsupportedException(string message) : Exception(message);

    private sealed class LambdaValue(Program program, int lambdaIndex, Env env)
    {
        internal Program Program => program;
        internal int LambdaIndex => lambdaIndex;
        internal Env Env => env;
    }

    internal static bool TryBuildFromCursor(QueryAnalysis analysis, PackedShapeTokens.Cursor cursor, out Program? program)
    {
        program = null;
        if (analysis.Body is not { } body)
            return false;
        var walk = cursor;
        var decodeOk = IrOperationDecoder.TryDecode(body, ref walk, analysis.Captures, out var ops, analysis);
        if (!decodeOk || ops.Length == 0)
            return false;
        var subqueries = AnnotateSubqueries(analysis, ops);
        var supported = IsSupported(ops, subqueries);
        if (!supported)
            return false;
        program = new Program { Ops = ops, Analysis = analysis, ParamOrdinals = AnnotateParamOrdinals(analysis, ops), SubqueriesByOp = subqueries };
        return true;
    }

    private static int[]? AnnotateParamOrdinals(QueryAnalysis analysis, IrOperation[] ops)
    {
        if (ops.Length == 0 || ops[0].NodeType != ExpressionType.Lambda || ops[0].LambdaParameters is not { } declarations || declarations.Length == 0)
            return null;
        var ordinals = new int[ops.Length];
        Array.Fill(ordinals, -1);
        for (var i = 0; i < ops.Length; i++)
        {
            if (ops[i].InstructionIndex < 0)
                continue;
            var id = analysis.FindLambdaParameterId(ops[i].InstructionIndex);
            if (id is not { } parameterId)
                continue;
            for (var d = 0; d < declarations.Length; d++)
            {
                if (declarations[d].Id == parameterId)
                {
                    ordinals[i] = d;
                    break;
                }
            }
        }
        return ordinals;
    }

    internal static bool TryBuildFromLambda(LambdaExpression lambda, out Program? program)
    {
        program = null;
        var writer = ShapeTokenWriter.RentAnalysis();
        try
        {
            if (!writer.WriteExpressionRoot(lambda) || writer.Roots is not { } roots || roots.Count == 0)
                return false;
            var cursor = roots[0].Start;
            var packed = writer.ToPacked();
            var captures = writer.TakeCaptures(0) ?? [];
            var handles = writer.HandleCount == 0 ? [] : new object?[writer.HandleCount];
            writer.CopyHandlesTo(handles);
            if (!IrOperationDecoder.TryDecode(packed, ref cursor, captures, out var ops) || ops.Length == 0)
                return false;
            if (!IsSupported(ops))
                return false;
            program = new Program { Ops = ops, StandaloneCaptures = captures, StandaloneHandles = handles };
            return true;
        }
        finally
        {
            writer.ReturnAnalysis();
        }
    }

    private static Dictionary<int, QueryCommand>? AnnotateSubqueries(QueryAnalysis analysis, IrOperation[] ops)
    {
        Dictionary<int, QueryCommand>? result = null;
        var referenced = analysis.CommandRef.ReferencedQueries;
        if (referenced is null)
            return null;
        for (var i = 0; i < ops.Length; i++)
        {
            if (ops[i].NodeType != ExpressionType.Index || ops[i].LookupKeyIndex is not { } keyIndex)
                continue;
            if (ops[keyIndex].Operand is { Kind: IrOperandKind.Literal, LiteralValue: int queryIndex }
                && (uint)queryIndex < (uint)referenced.Count)
            {
                result ??= [];
                result[i] = referenced[queryIndex];
            }
        }
        return result;
    }

    private static bool IsSupported(IrOperation[] ops)
        => IsSupported(ops, null);

    private static bool IsSupported(IrOperation[] ops, Dictionary<int, QueryCommand>? subqueries)
    {
        for (var i = 0; i < ops.Length; i++)
        {
            var op = ops[i];
            switch (op.NodeType)
            {
                case ExpressionType.Block:
                case ExpressionType.Goto:
                case ExpressionType.Label:
                    return false;
                // #559 B-04: MemberInit/ListInit/Invoke are evaluated in the standard route;
                // only non-assignment member bindings stay on the fallback/refusal side.
                case ExpressionType.MemberInit when op.BindingKinds is { } memberKinds && memberKinds.Any(k => k != 0):
                    return false;
                case ExpressionType.Index when op.LookupKeyIndex is null:
                    return false;
                case ExpressionType.Call when op.Symbol is null && op.Operand.Kind != IrOperandKind.PositionalParameter:
                    return false;
                case ExpressionType.Call when op.Symbol is MethodInfo { Name: "exists" or "in" }:
                    if (subqueries is null || FindSubqueryOp(ops, i, subqueries) is null)
                        return false;
                    break;
            }
        }
        return true;
    }

    private static int? FindSubqueryOp(IrOperation[] ops, int rootIndex, Dictionary<int, QueryCommand> subqueries)
    {
        if (subqueries.ContainsKey(rootIndex))
            return rootIndex;
        var op = ops[rootIndex];
        foreach (var child in ChildIndices(op))
        {
            if (FindSubqueryOp(ops, child, subqueries) is { } found)
                return found;
        }
        return null;
    }

    private static IEnumerable<int> ChildIndices(IrOperation op)
    {
        if (op.ChildIndex is { } child) yield return child;
        if (op.RightChildIndex is { } right) yield return right;
        if (op.FalseChildIndex is { } fals) yield return fals;
        if (op.LookupKeyIndex is { } key) yield return key;
        if (op.CallOperands is { } call) foreach (var c in call) yield return c;
        if (op.ConstructorOperands is { } ctor) foreach (var c in ctor) yield return c;
        if (op.ArrayElements is { } elements) foreach (var c in elements) yield return c;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<QueryCommand, Program[]> OuterValuePrograms = new();

    // Memoization within one execution only. Neither a prepared command nor
    // the context caches retain this scope, its commands or their captures.
    internal sealed class CorrelationScope(bool correlatedSort = true)
    {
        private readonly Dictionary<QueryCommand, InMemoryCorrelatedPlan> _plans = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<QueryCommand, Program[]> _descriptors = new(ReferenceEqualityComparer.Instance);

        internal InMemoryCorrelatedPlan GetPlan(InMemoryDataContext context, QueryCommand command)
        {
            if (!_plans.TryGetValue(command, out var plan))
                _plans.Add(command, plan = context.BuildCorrelatedPlan(command, correlatedSort));
            return plan;
        }

        internal Program[] GetDescriptors(QueryCommand command)
        {
            if (!_descriptors.TryGetValue(command, out var programs))
            {
                _descriptors.Add(command, programs = BuildOuterValuePrograms(command));
                QueryIrDiagnostics.OnInMemoryCorrelation(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorBuild, command);
            }
            return programs;
        }
    }

    private static object?[] OuterValues(Program program, QueryCommand inner, Env env)
    {
        if (env.Context is null)
            throw new InMemoryIrUnsupportedException("Correlated evaluation requires a data context.");
        // Outer-reference descriptors live on the root command's registry (shared across the
        // command graph), not on the inner command itself.
        var references = (inner.RootRegistry as QueryCommand ?? inner).OuterReferences;
        if (references is not { Count: > 0 })
            return [];

        var programs = env.Correlation is { } scope
            ? scope.GetDescriptors(inner)
            : QueryIrDiagnostics.IsObserving
                ? ObserveSharedOuterDescriptors(inner)
                : OuterValuePrograms.GetOrAdd(inner, BuildOuterValuePrograms);

        var values = new object?[programs.Length];
        for (var i = 0; i < programs.Length; i++)
        {
            var outer = NewEnv(program.Analysis, env.Entity, env.Context, parameters: env.Params);
            outer.Correlation = env.Correlation;
            outer.CorrelatedSort = env.CorrelatedSort;
            values[i] = EvalRoot(programs[i], outer);
        }
        return values;
    }

    private static Program[] ObserveSharedOuterDescriptors(QueryCommand inner)
    {
        QueryIrDiagnostics.OnInMemoryCorrelation(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup, inner);
        Program[]? built = null;
        var selected = OuterValuePrograms.GetOrAdd(inner, command => built = BuildOuterValuePrograms(command));
        if (ReferenceEquals(built, selected))
            QueryIrDiagnostics.OnInMemoryCorrelation(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish, inner);
        return selected;
    }

    private static Program[] BuildOuterValuePrograms(QueryCommand command)
    {
        var references = (command.RootRegistry as QueryCommand ?? command).OuterReferences!;
        var built = new Program[references.Count];
        for (var i = 0; i < built.Length; i++)
        {
            var descriptor = references[i];
            var parameter = FindRootParameter(descriptor)
                ?? throw new InMemoryIrUnsupportedException("Outer reference without a root parameter.");
            var lambda = Expression.Lambda(Expression.Convert(descriptor, typeof(object)), parameter);
            built[i] = TryBuildFromLambda(lambda, out var descriptorProgram)
                ? descriptorProgram!
                : throw new InMemoryIrUnsupportedException("Outer reference descriptor cannot be packed.");
        }
        return built;
    }

    private static ParameterExpression? FindRootParameter(Expression expression)
    {
        Expression? current = expression;
        while (current is MemberExpression member)
            current = member.Expression;
        return current as ParameterExpression;
    }

    internal static Env NewEnv(QueryAnalysis? analysis, object? entity, InMemoryDataContext? context, object?[]? sources = null, object?[]? parameters = null)
        => new()
        {
            Entity = entity,
            Sources = sources,
            Params = parameters,
            Context = context,
        };

    internal static bool EvalBool(Program program, Env env)
        => EvalRoot(program, env) is true;

    internal static object? EvalRoot(Program program, Env env)
    {
        env.SlotCache ??= new CapturedSlotCache(program);
        var ops = program.Ops;
        if (ops.Length > 0 && ops[0].NodeType == ExpressionType.Lambda)
            return Eval(program, ops[0].ChildIndex ?? throw new InMemoryIrUnsupportedException("Lambda without body."), env);
        return Eval(program, 0, env);
    }

    internal static object? Eval(Program program, int index, Env env)
    {
        var op = program.Ops[index];
        switch (op.NodeType)
        {
            case ExpressionType.Lambda:
                // Prepared scalar-subquery shape: a registry lambda whose body is just the
                // referenced-command index converts to the correlated scalar result.
                if (program.SubqueriesByOp is { } lambdaSubqueries && env.Context is not null
                    && op.ChildIndex is { } lambdaBody
                    && FindSubqueryOp(program.Ops, lambdaBody, lambdaSubqueries) is { } lambdaSubqueryOp
                    && IsSubqueryScalarShape(program, lambdaBody, lambdaSubqueryOp))
                {
                    var lambdaReturn = op.ResultType.IsGenericType ? op.ResultType.GetGenericArguments()[^1] : typeof(object);
                    return ScalarForSubquery(program, lambdaSubqueries[lambdaSubqueryOp], env, lambdaReturn);
                }
                return new LambdaValue(program, index, env);
            case ExpressionType.Parameter:
                return EvalParameter(program, op, index, env);
            case ExpressionType.Constant:
                return op.Operand.LiteralValue;
            case ExpressionType.Default:
                return DefaultOf(op.ResultType);
            case ExpressionType.MemberAccess:
                return EvalMemberAccess(program, index, op, env);
            case ExpressionType.Call:
                return EvalCall(program, index, op, env);
            case ExpressionType.Conditional:
            {
                var test = Eval(program, op.ChildIndex!.Value, env);
                return test is true
                    ? Eval(program, op.RightChildIndex!.Value, env)
                    : Eval(program, op.FalseChildIndex!.Value, env);
            }
            case ExpressionType.Coalesce:
            {
                var left = Eval(program, op.ChildIndex!.Value, env);
                return left ?? Eval(program, op.RightChildIndex!.Value, env);
            }
            case ExpressionType.TypeIs:
                return Eval(program, index + 1, env)?.GetType() is { } type && op.TypeOperand is { } operandType && operandType.IsAssignableFrom(type);
            case ExpressionType.Convert:
            case ExpressionType.ConvertChecked:
                return ConvertValue(Eval(program, op.ChildIndex!.Value, env), op.ResultType);
            case ExpressionType.Not:
            {
                var value = Eval(program, op.ChildIndex!.Value, env);
                return value is null ? null : !(bool)value;
            }
            case ExpressionType.Negate:
            case ExpressionType.NegateChecked:
            {
                var value = Eval(program, op.ChildIndex!.Value, env);
                return value is null ? null : Negate(value, op.ResultType);
            }
            case ExpressionType.Quote:
                return Eval(program, op.ChildIndex!.Value, env);
            case ExpressionType.New:
                return EvalNew(program, op, env);
            case ExpressionType.NewArrayInit:
            {
                var elementType = op.ResultType.GetElementType() ?? typeof(object);
                var array = Array.CreateInstance(elementType, op.ArrayElements?.Length ?? 0);
                if (op.ArrayElements is { } elements)
                {
                    for (var i = 0; i < elements.Length; i++)
                        array.SetValue(ConvertValue(Eval(program, elements[i], env), elementType), i);
                }
                return array;
            }
            case ExpressionType.NewArrayBounds:
            {
                // #559 B-04: ArrayElements carries LENGTH expressions here, not initializers.
                var elementType = op.ResultType.GetElementType() ?? typeof(object);
                var lengths = (op.ArrayElements ?? []).Select(i => Convert.ToInt32(Eval(program, i, env))).ToArray();
                return Array.CreateInstance(elementType, lengths);
            }
            case ExpressionType.MemberInit:
            {
                // #559 B-04: construct via the inner New, then apply assignment bindings.
                var instance = Eval(program, op.ChildIndex!.Value, env)
                    ?? throw new InMemoryIrUnsupportedException("MemberInit construction produced no instance.");
                for (var i = 0; i < op.Members!.Length; i++)
                {
                    var value = Eval(program, op.BindingOperands![i], env);
                    switch (op.Members[i])
                    {
                        case PropertyInfo { CanWrite: true } property:
                            property.SetValue(instance, ConvertValue(value, property.PropertyType));
                            break;
                        case FieldInfo field:
                            field.SetValue(instance, ConvertValue(value, field.FieldType));
                            break;
                        default:
                            throw new InMemoryIrUnsupportedException($"MemberInit member '{op.Members[i]}' is not writable.");
                    }
                }
                return instance;
            }
            case ExpressionType.ListInit:
            {
                // #559 B-04: construct via the inner New, then apply Add-like initializers.
                var instance = Eval(program, op.ChildIndex!.Value, env)
                    ?? throw new InMemoryIrUnsupportedException("ListInit construction produced no instance.");
                foreach (var initializer in op.Initializers ?? [])
                {
                    var parameters = initializer.Method.GetParameters();
                    var initArgs = initializer.Arguments
                        .Select((a, i) => ConvertValue(Eval(program, a, env), parameters[i].ParameterType))
                        .ToArray();
                    try
                    {
                        initializer.Method.Invoke(instance, initArgs);
                    }
                    catch (TargetInvocationException tie) when (tie.InnerException is not null)
                    {
                        throw tie.InnerException;
                    }
                }
                return instance;
            }
            case ExpressionType.Invoke:
            {
                // #559 B-04: delegate invocation — the delegate operand is evaluated from the
                // current invocation (captured delegate variable), arguments convert to its signature.
                var operands = op.CallOperands!;
                if (Eval(program, operands[0], env) is not Delegate del)
                    throw new InMemoryIrUnsupportedException("Invoke target is not a delegate.");
                var delParameters = del.Method.GetParameters();
                var invokeArgs = operands.Skip(1)
                    .Select((a, i) => ConvertValue(Eval(program, a, env), delParameters[i].ParameterType))
                    .ToArray();
                try
                {
                    return del.DynamicInvoke(invokeArgs);
                }
                catch (TargetInvocationException tie) when (tie.InnerException is not null)
                {
                    throw tie.InnerException;
                }
            }
            case ExpressionType.ArrayIndex:
            {
                var target = Eval(program, op.ChildIndex!.Value, env);
                if (target is null) return null;
                var at = Convert.ToInt32(Eval(program, op.RightChildIndex!.Value, env));
                return target is Array array ? array.GetValue(at) : ((IList)target)[at];
            }
            case ExpressionType.Index:
            {
                if (program.SubqueriesByOp is { } indexSubqueries && env.Context is not null
                    && indexSubqueries.TryGetValue(index, out var indexedSubquery))
                {
                    return ScalarForSubquery(program, indexedSubquery, env, op.ResultType);
                }
                var receiver = Eval(program, index + 1, env);
                var key = Eval(program, op.LookupKeyIndex!.Value, env);
                if (op.Symbol is PropertyInfo indexer)
                    return indexer.GetValue(receiver, [ConvertValue(key, indexer.GetIndexParameters()[0].ParameterType)]);
                throw new InMemoryIrUnsupportedException("Index without an indexer symbol.");
            }
            default:
                if (IsBinary(op.NodeType))
                    return EvalBinary(program, op, env);
                throw new InMemoryIrUnsupportedException($"Node kind '{op.NodeType}' is not supported by the in-memory IR interpreter.");
        }
    }

    private static bool IsBinary(ExpressionType nodeType)
        => nodeType is ExpressionType.Add or ExpressionType.AddChecked or ExpressionType.Subtract or ExpressionType.SubtractChecked
            or ExpressionType.Multiply or ExpressionType.MultiplyChecked or ExpressionType.Divide or ExpressionType.Modulo
            or ExpressionType.Power or ExpressionType.Equal or ExpressionType.NotEqual
            or ExpressionType.LessThan or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
            or ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr
            or ExpressionType.LeftShift or ExpressionType.RightShift;

    // Source resolution for EntitySource/Column operands. Alias-ordinal operands address the
    // bound sources directly. Root-lambda parameters decode as EntitySource without an ordinal;
    // their binding comes from the declaration annotation computed at build time (parameter
    // declaration order), falling back to first-encounter order per source type for standalone
    // programs without analysis metadata (issue #551).
    private static object? ResolveSource(Program program, IrOperation op, int index, Env env)
    {
        var operand = op.Operand;
        if (operand.AliasOrdinal >= 0)
        {
            return env.Sources is { } aliased && (uint)operand.AliasOrdinal < (uint)aliased.Length
                ? aliased[operand.AliasOrdinal]
                : throw new InMemoryIrUnsupportedException($"Navigation alias {operand.AliasOrdinal} is not bound.");
        }
        if (env.Sources is not { } sources)
            return env.Entity;

        var ordinal = -1;
        if (program.ParamOrdinals is { } annotations)
        {
            ordinal = annotations[index];
            if (ordinal < 0 && index + 1 < annotations.Length)
                ordinal = annotations[index + 1];
        }
        if (ordinal < 0)
        {
            // #559 B-04: with exactly one bound source every root-parameter reference
            // resolves to it; per-type occurrence counting across distinct op indices
            // would misaddress repeated references to that sole parameter.
            if (sources.Length == 1)
                return sources[0];

            env.ParamOpBinding ??= [];
            env.ParamOrdinalByType ??= [];
            if (!env.ParamOpBinding.TryGetValue(index, out ordinal))
            {
                // #559 B-04: when the root lambda declares this source type exactly once, the
                // declaration index IS the ordinal — repeated references to the same parameter
                // through distinct ops must not consume occurrence slots (standalone programs
                // have no analysis annotation to fall back on).
                if (operand.SourceType is { } declType && program.Ops.Length > 0
                    && program.Ops[0].ParameterTypes is { } declTypes)
                {
                    var found = -1;
                    var matches = 0;
                    for (var d = 0; d < declTypes.Length; d++)
                    {
                        if (declTypes[d] == declType)
                        {
                            found = d;
                            matches++;
                        }
                    }
                    if (matches == 1)
                    {
                        env.ParamOpBinding[index] = found;
                        return (uint)found < (uint)sources.Length
                            ? sources[found]
                            : throw new InMemoryIrUnsupportedException($"Source ordinal {found} is not bound.");
                    }
                }

                var sourceType = operand.SourceType;
                var baseIndex = 0;
                if (sourceType is not null)
                {
                    for (var i = 0; i < sources.Length; i++)
                    {
                        if (sources[i]?.GetType() == sourceType || (sources[i] is not null && sourceType.IsAssignableFrom(sources[i]!.GetType())))
                        {
                            baseIndex = i;
                            break;
                        }
                    }
                }
                var occurrence = sourceType is null ? index : env.ParamOrdinalByType.GetValueOrDefault(sourceType);
                if (sourceType is not null)
                    env.ParamOrdinalByType[sourceType] = occurrence + 1;
                ordinal = sourceType is null ? 0 : baseIndex + occurrence;
                env.ParamOpBinding[index] = ordinal;
            }
        }
        return (uint)ordinal < (uint)sources.Length
            ? sources[ordinal]
            : throw new InMemoryIrUnsupportedException($"Source ordinal {ordinal} is not bound.");
    }

    private static object? EvalParameter(Program program, IrOperation op, int index, Env env)
    {
        var operand = op.Operand;
        return operand.Kind switch
        {
            IrOperandKind.EntitySource => ResolveSource(program, op, index, env),
            IrOperandKind.NavigationAlias => env.Sources is { } sources && (uint)operand.AliasOrdinal < (uint)sources.Length
                ? sources[operand.AliasOrdinal]
                : throw new InMemoryIrUnsupportedException($"Navigation alias {operand.AliasOrdinal} is not bound."),
            IrOperandKind.LambdaParameter => env.LambdaValues is { } values && values.TryGetValue(operand.LambdaParameterId, out var value)
                ? value
                : throw new InMemoryIrUnsupportedException($"Lambda parameter {operand.LambdaParameterId} is not bound."),
            IrOperandKind.CaptureSlot => ReadCaptureSlot(op, env),
            IrOperandKind.PositionalParameter => ReadPositional(op, env),
            IrOperandKind.Literal => operand.LiteralValue,
            IrOperandKind.StaticMember => ReadStaticMember(operand),
            _ => throw new InMemoryIrUnsupportedException($"Parameter operand kind '{operand.Kind}' is not supported."),
        };
    }

    private static object? ReadCaptureSlot(IrOperation op, Env env)
    {
        if (env.SlotCache is null)
            throw new InMemoryIrUnsupportedException("Capture slot read without a program cache.");
        return env.SlotCache.ReadSlot(op.Operand.SlotIndex);
    }

    private static object? ReadPositional(IrOperation op, Env env)
        => env.Params is { } parameters && (uint)op.Operand.PositionalIndex < (uint)parameters.Length
            ? parameters[op.Operand.PositionalIndex]
            : null;

    private static object? ReadStaticMember(IrOperand operand)
        => operand.Member switch
        {
            PropertyInfo property => property.GetValue(null),
            FieldInfo field => field.GetValue(null),
            _ => throw new InMemoryIrUnsupportedException("Static member operand without a symbol."),
        };

    private static object? EvalMemberAccess(Program program, int index, IrOperation op, Env env)
    {
        var operand = op.Operand;
        if (operand.Kind == IrOperandKind.CaptureSlot)
            return ReadCaptureSlot(op, env);
        if (operand.Kind == IrOperandKind.StaticMember)
            return ReadStaticMember(operand);

        if (operand.Kind == IrOperandKind.Column)
        {
            // A projection column (p.ItemN.Member) carries its slot on the outer member operation:
            // the source is the projection row itself (first join source or the entity), and the
            // slot is the 1-based Item number. Resolving by member source type would pick the
            // joined row instead (both can share the member's declaring type).
            if (operand.ProjectionSlot is { } slot)
            {
                var projectionSource = env.Sources is { Length: > 0 } sources ? sources[0] : env.Entity;
                var item = projectionSource is null ? null : ReadProjectionItem(projectionSource, slot);
                return item is null ? null : ReadMember(item, operand.Member!, env);
            }
            var source = ResolveSource(program, op, index, env);
            return source is null ? null : ReadMember(source, operand.Member!, env);
        }

        if (operand.Kind == IrOperandKind.LambdaParameter)
            return EvalParameter(program, op, index, env);

        if (op.ChildIndex is { } child)
        {
            var owner = Eval(program, child, env);
            if (owner is OuterRefMarker marker && op.Symbol is PropertyInfo { Name: nameof(OuterRefMarker.Ref) })
            {
                // Correlated outer-reference marker: the constant constructor argument is the
                // outer slot index; the value comes from the per-row execution parameters.
                var markerIndex = marker.I;
                return env.Params is { } outerValues && (uint)markerIndex < (uint)outerValues.Length
                    ? outerValues[markerIndex]
                    : throw new InMemoryIrUnsupportedException($"Outer-reference slot {markerIndex} is not bound.");
            }
            if (owner is null)
            {
                // A boxed null loses its Nullable<T> type: HasValue/Value are answered from the
                // symbol itself (false / throw), matching C# nullable semantics.
                if (op.Symbol is PropertyInfo { Name: "HasValue" } hasValue && hasValue.DeclaringType is { IsGenericType: true } hasValueType && hasValueType.GetGenericTypeDefinition() == typeof(Nullable<>))
                    return false;
                if (op.Symbol is PropertyInfo { Name: "Value" } valueProperty && valueProperty.DeclaringType is { IsGenericType: true } valueType && valueType.GetGenericTypeDefinition() == typeof(Nullable<>))
                    throw new InvalidOperationException("Nullable object must have a value.");
                // Null propagation matches the legacy compiled path only through a navigation
                // step; a plain member read on null faults exactly as compiled C# would
                // (raw TableAlias column reads rely on this, JoinSourceLess shape).
                if (ChainContainsNavigation(program, child))
                    return null;
                throw new NullReferenceException();
            }
            if (op.Symbol is PropertyInfo { Name: "HasValue" } presentValue && presentValue.DeclaringType is { IsGenericType: true } presentType && presentType.GetGenericTypeDefinition() == typeof(Nullable<>))
                return true;
            if (op.Symbol is PropertyInfo { Name: "Value" } presentNullable && presentNullable.DeclaringType is { IsGenericType: true } presentNullableType && presentNullableType.GetGenericTypeDefinition() == typeof(Nullable<>))
                return owner;
            if (program.Ops[child].Operand is { Kind: IrOperandKind.CaptureSlot, SlotIndex: var childSlot }
                && CapturePathLength(program, childSlot) > 1)
            {
                // Flattened capture slot: the slot path already walks this member from the
                // closure root (e.g. holder.MinAge), so the owner value is final.
                return owner;
            }
            return ReadMember(owner, op.Symbol!, env);
        }

        throw new InMemoryIrUnsupportedException("Member access without owner or operand.");
    }

    private static int CapturePathLength(Program program, int slot)
    {
        if (program.Analysis is { } analysis && (uint)slot < (uint)analysis.Captures.Length)
            return analysis.Captures[slot].Path.Length;
        if (program.StandaloneCaptures is { } captures && (uint)slot < (uint)captures.Length)
            return captures[slot].Path.Length;
        return 0;
    }

    private static bool ChainContainsNavigation(Program program, int childIndex)
    {
        var current = childIndex;
        while (true)
        {
            var childOp = program.Ops[current];
            var member = childOp.Symbol ?? childOp.Operand.Member;
            if (member is PropertyInfo navigationProperty && IsNavigationProperty(navigationProperty))
                return true;
            if (childOp.ChildIndex is { } next)
            {
                current = next;
                continue;
            }
            return false;
        }
    }

    private static bool IsNavigationProperty(PropertyInfo property)
    {
        if (property.DeclaringType is not { } declaringType)
            return false;
        if (!DataContextCache.Metadata.TryGetValue(declaringType, out var metadata))
            return false;
        return metadata.Relationships.Any(relationship => relationship.Navigation == property);
    }

    private static object? ReadProjectionItem(object source, int slot)
    {
        // ProjectionSlot is the 1-based Item number recorded by the decoder (Item2 -> 2).
        var item = source.GetType().GetProperty("Item" + Math.Max(slot, 1));
        return item?.GetValue(source);
    }

    internal static object? ReadMember(object owner, MemberInfo member, Env env)
    {
        if (member is PropertyInfo property && env.Context is { } context
            && ResolveNavigation(context, owner, property) is { } resolved)
        {
            return resolved;
        }
        return member switch
        {
            PropertyInfo p => p.GetValue(owner),
            FieldInfo f => f.GetValue(owner),
            _ => throw new InMemoryIrUnsupportedException($"Member kind '{member.GetType().Name}' is not supported."),
        };
    }

    private static object? ResolveNavigation(InMemoryDataContext context, object owner, PropertyInfo navigation)
    {
        var ownerType = owner.GetType();
        if (!DataContextCache.Metadata.TryGetValue(ownerType, out var metadata))
            return null;
        foreach (var relationship in metadata.Relationships)
        {
            if (relationship.Navigation != navigation)
                continue;
            try
            {
                if (relationship.IsCollection)
                {
                    var principalValue = relationship.PrincipalKey.Count == 1
                        ? relationship.PrincipalKey[0].PropertyInfo.GetValue(owner)
                        : null;
                    if (principalValue is null || relationship.ForeignKey.Count != 1)
                        return null;
                    var listType = typeof(List<>).MakeGenericType(relationship.RelatedType);
                    var list = (IList)Activator.CreateInstance(listType)!;
                    if (context.Data.TryGetValue(relationship.RelatedType, out var rows) && rows is IEnumerable enumerable)
                    {
                        var fk = relationship.ForeignKey[0].PropertyInfo;
                        foreach (var row in enumerable)
                        {
                            if (Equals(fk.GetValue(row), principalValue))
                                list.Add(row);
                        }
                    }
                    return list;
                }

                if (relationship.ForeignKey.Count != 1 || relationship.PrincipalKey.Count != 1)
                    return null;
                var fkValue = relationship.ForeignKey[0].PropertyInfo.GetValue(owner);
                if (fkValue is null)
                    return null;
                var principalKey = relationship.PrincipalKey[0].PropertyInfo;
                if (context.Data.TryGetValue(relationship.RelatedType, out var related) && related is IEnumerable relatedRows)
                {
                    foreach (var row in relatedRows)
                    {
                        if (Equals(principalKey.GetValue(row), fkValue))
                            return row;
                    }
                }
                return null;
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
            {
                return null;
            }
        }
        return null;
    }

    private static object? EvalNew(Program program, IrOperation op, Env env)
    {
        var args = (op.ConstructorOperands ?? []).Select(i => Eval(program, i, env)).ToArray();
        object? instance;
        if (op.Symbol is ConstructorInfo ctor)
        {
            var parameters = ctor.GetParameters();
            for (var i = 0; i < args.Length && i < parameters.Length; i++)
                args[i] = ConvertValue(args[i], parameters[i].ParameterType);
            instance = ctor.Invoke(args);
        }
        else
        {
            instance = Activator.CreateInstance(op.ResultType, args);
        }

        if (op.Members is { Length: > 0 } members)
        {
            for (var i = 0; i < members.Length && i < args.Length; i++)
            {
                switch (members[i])
                {
                    case PropertyInfo { CanWrite: true } property:
                        property.SetValue(instance, ConvertValue(args[i], property.PropertyType));
                        break;
                    case FieldInfo field:
                        field.SetValue(instance, args[i]);
                        break;
                }
            }
        }
        return instance;
    }

    private static bool IsSubqueryScalarShape(Program program, int bodyIndex, int subqueryOpIndex)
    {
        var current = bodyIndex;
        while (program.Ops[current].NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
        {
            if (program.Ops[current].ChildIndex is not { } next)
                return false;
            current = next;
        }
        return current == subqueryOpIndex;
    }

    private static object? ScalarForSubquery(Program program, QueryCommand inner, Env env, Type targetType)
    {
        var plan = env.GetCorrelatedPlan(inner);
        var scalar = plan.Scalar(OuterValues(program, inner, env));
        return ConvertValue(scalar, targetType);
    }

    private static object? EvalCall(Program program, int index, IrOperation op, Env env)
    {
        if (op.Operand.Kind == IrOperandKind.PositionalParameter)
            return ReadPositional(op, env);

        var method = (MethodInfo)op.Symbol!;
        var operands = op.CallOperands ?? [];

        if (env.GroupRows is { } groupRows && InMemoryAggregates.IsAggregate(method.Name))
        {
            return EvalAggregateCall(program, op, method.Name, env, groupRows);
        }

        if (program.SubqueriesByOp is { } subqueries && env.Context is not null)
        {
            if (method.Name == "exists" && operands.Length > 1
                && FindSubqueryOp(program.Ops, operands[1], subqueries) is { } existsOp)
            {
                var plan = env.GetCorrelatedPlan(subqueries[existsOp]);
                return plan.Any(OuterValues(program, subqueries[existsOp], env));
            }
            if (method.Name == "in" && operands.Length > 2
                && FindSubqueryOp(program.Ops, operands[2], subqueries) is { } inOp)
            {
                var probe = Eval(program, operands[1], env);
                var plan = env.GetCorrelatedPlan(subqueries[inOp]);
                return plan.Contains(OuterValues(program, subqueries[inOp], env), probe);
            }
            if (method.Name == "not_in" && operands.Length > 2
                && FindSubqueryOp(program.Ops, operands[2], subqueries) is { } notInOp)
            {
                var probe = Eval(program, operands[1], env);
                var plan = env.GetCorrelatedPlan(subqueries[notInOp]);
                return !plan.Contains(OuterValues(program, subqueries[notInOp], env), probe);
            }
            if (method.Name is "count" or "count_big" && operands.Length > 1
                && FindSubqueryOp(program.Ops, operands[1], subqueries) is { } countOp)
            {
                var aggregatePlan = env.GetCorrelatedPlan(subqueries[countOp]);
                var count = 0;
                var enumerator = aggregatePlan.Enumerate(OuterValues(program, subqueries[countOp], env));
                try
                {
                    while (enumerator.MoveNext())
                        count++;
                }
                finally
                {
                    (enumerator as IDisposable)?.Dispose();
                }
                return method.Name == "count_big" ? (object)(long)count : count;
            }
            if (method.Name is "First" or "FirstOrDefault" or "Single" or "SingleOrDefault" or "Count" or "LongCount"
                && operands.Length > 0 && FindSubqueryOp(program.Ops, operands[0], subqueries) is { } scalarOp)
            {
                var inner = subqueries[scalarOp];
                var plan = env.GetCorrelatedPlan(inner);
                var values = OuterValues(program, inner, env);
                if (method.Name is "Count" or "LongCount")
                {
                    var count = 0;
                    var enumerator = plan.Enumerate(values);
                    try
                    {
                        while (enumerator.MoveNext())
                            count++;
                    }
                    finally
                    {
                        (enumerator as IDisposable)?.Dispose();
                    }
                    return method.Name == "LongCount" ? (object)(long)count : count;
                }
                return plan.Scalar(values);
            }
        }

        if (method.DeclaringType == typeof(Enumerable) || method.DeclaringType == typeof(Queryable))
            return EvalEnumerableCall(program, op, method, env);

        if (method.Name == "Contains" && method.DeclaringType?.Name == "MemoryExtensions")
        {
            // ReadOnlySpan/array Contains: evaluate the underlying array (the implicit span
            // conversion wraps it) and compare entries directly — reflection cannot reliably
            // pass ref-struct Span values through MethodInfo.Invoke.
            var sourceOp = program.Ops[operands[0]];
            var sourceValue = sourceOp.NodeType == ExpressionType.Call && sourceOp.Symbol?.Name == "op_Implicit"
                && sourceOp.CallOperands is { Length: > 0 } implicitOperands
                ? Eval(program, implicitOperands[0], env)
                : Eval(program, operands[0], env);
            var probe = operands.Length > 1 ? Eval(program, operands[1], env) : null;
            if (sourceValue is IEnumerable enumerable)
            {
                foreach (var item in enumerable)
                {
                    if (ValuesEqual(item, probe))
                        return true;
                }
            }
            return false;
        }

        if (IsSqlFunctionFamily(method))
        {
            // Refusals (session identity, provider-only families) must fire for the outer call
            // before any argument is evaluated (convert_from(convert_to(...)) ordering).
            _ = InMemoryScalarFunctionRewriter.ResolveScalarHelper(method);
        }

        var args = new object?[operands.Length];
        for (var i = 0; i < operands.Length; i++)
        {
            var argOps = program.Ops[operands[i]];
            args[i] = argOps.NodeType == ExpressionType.Lambda
                ? new LambdaValue(program, operands[i], env)
                : Eval(program, operands[i], env);
        }

        if (IsSqlFunctionFamily(method))
        {
            return EvalSqlFunctionFamily(program, op, method, args, env);
        }

        var parameters = method.GetParameters();
        var parameterOffset = op.HasCallReceiver ? 1 : 0;
        for (var i = parameterOffset; i < args.Length && i - parameterOffset < parameters.Length; i++)
        {
            if (args[i] is LambdaValue lambdaValue)
                args[i] = MaterializeLambda(lambdaValue, parameters[i - parameterOffset].ParameterType);
            else
                args[i] = ConvertValue(args[i], parameters[i - parameterOffset].ParameterType);
        }

        object? receiver = null;
        var start = 0;
        if (op.HasCallReceiver)
        {
            receiver = args[0];
            start = 1;
        }
        var callArgs = args.Length == start ? [] : args[start..];
        try
        {
            return method.Invoke(receiver, callArgs);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            throw tie.InnerException;
        }
    }

    private static object? EvalAggregateCall(Program program, IrOperation op, string name, Env env, List<object?> groupRows)
    {
        var operands = op.CallOperands ?? [];
        var firstArg = op.HasCallReceiver && operands.Length > 1 ? operands[1] : operands.Length > 0 ? operands[0] : -1;
        int selectorIndex = -1;
        if (firstArg >= 0)
        {
            var first = program.Ops[firstArg];
            if (first.NodeType is ExpressionType.NewArrayInit or ExpressionType.NewArrayBounds
                && first.ArrayElements is { Length: 1 } single)
            {
                selectorIndex = single[0];
            }
            else if (!(first.NodeType is ExpressionType.NewArrayInit or ExpressionType.NewArrayBounds) || first.ArrayElements is not { Length: 0 })
            {
                selectorIndex = firstArg;
            }
        }

        object? EvalRow(object? row)
        {
            if (selectorIndex < 0)
                return row;
            var selectorOp = program.Ops[selectorIndex];
            if (selectorOp.NodeType == ExpressionType.Lambda)
            {
                var rowEnv = CloneWithEntity(env, row);
                return Eval(program, selectorOp.ChildIndex!.Value, rowEnv);
            }
            var rowEnv2 = CloneWithEntity(env, row);
            return Eval(program, selectorIndex, rowEnv2);
        }

        // Merge #559: string_agg (#634) cannot fold through FoldAggregate, which sees only
        // selector values: its delimiter and FILTER live in the remaining call operands and
        // are evaluated here per row, mirroring the legacy Compute fold (nulls contribute
        // nothing, a null delimiter or no contributing value yields null).
        if (name == nameof(CommonFunctions.string_agg))
        {
            var argOffset = op.HasCallReceiver ? 1 : 0;
            string? delimiter = null;
            var delimiterEvaluated = false;
            System.Text.StringBuilder? builder = null;
            foreach (var row in groupRows)
            {
                if (operands.Length > argOffset + 2)
                {
                    var filterIndex = operands[argOffset + 2];
                    var filterOp = program.Ops[filterIndex];
                    if (filterOp.NodeType == ExpressionType.Quote && filterOp.ChildIndex is { } quoteChild)
                    {
                        filterIndex = quoteChild;
                        filterOp = program.Ops[filterIndex];
                    }

                    var filterBodyIndex = filterOp.NodeType == ExpressionType.Lambda && filterOp.ChildIndex is { } lambdaBody
                        ? lambdaBody
                        : filterIndex;
                    if (Eval(program, filterBodyIndex, CloneWithEntity(env, row)) is not true)
                        continue;
                }

                if (!delimiterEvaluated)
                {
                    delimiterEvaluated = true;
                    if (operands.Length > argOffset + 1)
                    {
                        var delimiterValue = Eval(program, operands[argOffset + 1], CloneWithEntity(env, row));
                        delimiter = delimiterValue as string ?? delimiterValue?.ToString();
                    }

                    if (delimiter is null)
                        return null;
                }

                var value = EvalRow(row);
                if (value is null)
                    continue;
                var text = value as string ?? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                if (builder is null)
                    builder = new System.Text.StringBuilder(text);
                else
                    builder.Append(delimiter).Append(text);
            }

            return builder?.ToString();
        }

        var values = groupRows.Select(EvalRow).ToList();
        return FoldAggregate(name, values);
    }

    private static Env CloneWithEntity(Env env, object? entity)
        => new()
        {
            Entity = entity,
            Sources = env.Sources,
            Params = env.Params,
            Context = env.Context,
            LambdaValues = env.LambdaValues,
            GroupRows = env.GroupRows,
            SlotCache = env.SlotCache,
        };

    internal static object? FoldAggregate(string name, List<object?> values)
    {
        var distinct = name.EndsWith("_distinct", StringComparison.Ordinal);
        var baseName = distinct ? name[..^"_distinct".Length] : name;
        if (distinct)
        {
            var deduped = new List<object?>();
            foreach (var value in values)
            {
                if (!deduped.Any(existing => ValuesEqual(existing, value)))
                    deduped.Add(value);
            }
            values = deduped;
        }

        // #559 B-04: PostgreSQL range aggregates fold through the same scalar helpers
        // the legacy aggregate path uses (canonical multirange / intersection).
        if (baseName is "range_agg" or "range_intersect_agg")
        {
            var present = values.Where(v => v is not null).ToList();
            var rangeType = present.FirstOrDefault()?.GetType();
            if (rangeType is null)
                throw new InMemoryIrUnsupportedException($"Aggregate '{name}' is not supported by the in-memory IR interpreter.");
            var boundType = rangeType.GetGenericArguments()[0];
            var helperName = baseName == "range_agg" ? nameof(InMemoryScalarFunctions.RangeAgg) : nameof(InMemoryScalarFunctions.RangeIntersectAgg);
            var helper = typeof(InMemoryScalarFunctions).GetMethod(helperName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!
                .MakeGenericMethod(boundType);
            var listType = typeof(List<>).MakeGenericType(rangeType);
            var list = (System.Collections.IList)Activator.CreateInstance(listType)!;
            foreach (var value in present)
                list.Add(value);
            try
            {
                return helper.Invoke(null, [list]);
            }
            catch (TargetInvocationException tie) when (tie.InnerException is not null)
            {
                throw tie.InnerException;
            }
        }

        return baseName switch
        {
            "count" => values.Count(v => v is not null),
            "count_big" => (long)values.Count(v => v is not null),
            "sum" => SumValues(values),
            "avg" or "average" => AverageValues(values),
            "min" => MinMax(values, min: true),
            "max" => MinMax(values, min: false),
            _ => throw new InMemoryIrUnsupportedException($"Aggregate '{name}' is not supported by the in-memory IR interpreter."),
        };
    }

    private static object? SumValues(List<object?> values)
    {
        var present = values.Where(v => v is not null).ToList();
        if (present.Count == 0) return 0;
        if (present.All(v => v is int or long or short or byte))
            return present.Sum(v => Convert.ToInt64(v));
        if (present.All(v => v is double or float))
            return present.Sum(v => Convert.ToDouble(v));
        if (present.All(v => v is decimal))
            return present.Sum(v => Convert.ToDecimal(v));
        return null;
    }

    private static object? AverageValues(List<object?> values)
    {
        var present = values.Where(v => v is not null).ToList();
        if (present.Count == 0) return null;
        return present.Average(v => Convert.ToDouble(v));
    }

    private static object? MinMax(List<object?> values, bool min)
    {
        object? best = null;
        foreach (var value in values)
        {
            if (value is null) continue;
            if (best is null || CompareValues(value, best) < 0 == min)
                best = value;
        }
        return best;
    }

    // #559 B-04 round 2: date/like semantics for the standard IR route (see EvalSqlFunctionFamily).
    private static DateTime DateTrunc(string field, DateTime value) => field.ToLowerInvariant() switch
    {
        "year" => new DateTime(value.Year, 1, 1),
        "month" => new DateTime(value.Year, value.Month, 1),
        "week" => value.Date.AddDays(-(((int)value.DayOfWeek + 6) % 7)),
        "day" => value.Date,
        "hour" => new DateTime(value.Year, value.Month, value.Day, value.Hour, 0, 0),
        "minute" => new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0),
        "second" => new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, value.Second),
        _ => throw new NotSupportedException($"date_trunc field '{field}' is not supported by the in-memory provider."),
    };

    private static DateTime DateAdd(string field, int amount, DateTime value) => field.ToLowerInvariant() switch
    {
        "year" => value.AddYears(amount),
        "month" => value.AddMonths(amount),
        "day" => value.AddDays(amount),
        "week" => value.AddDays(amount * 7),
        "hour" => value.AddHours(amount),
        "minute" => value.AddMinutes(amount),
        "second" => value.AddSeconds(amount),
        _ => throw new NotSupportedException($"date_add field '{field}' is not supported by the in-memory provider."),
    };

    private static int DateDiff(string field, DateTime start, DateTime end)
    {
        var span = end - start;
        return field.ToLowerInvariant() switch
        {
            "year" => AdjustDiff(end.Year - start.Year, start, end, static (s, e) => (e.Month, e.Day).CompareTo((s.Month, s.Day))),
            "month" => AdjustDiff((end.Year - start.Year) * 12 + (end.Month - start.Month), start, end,
                static (s, e) => e.Day.CompareTo(Math.Min(s.Day, DateTime.DaysInMonth(e.Year, e.Month)))),
            "day" => (end.Date - start.Date).Days,
            "week" => (end.Date - start.Date).Days / 7,
            "hour" => (int)span.TotalHours,
            "minute" => (int)span.TotalMinutes,
            "second" => (int)span.TotalSeconds,
            _ => throw new NotSupportedException($"date_diff field '{field}' is not supported by the in-memory provider."),
        };
    }

    private static int AdjustDiff(int diff, DateTime start, DateTime end, Func<DateTime, DateTime, int> remainderCompare)
        => diff - (remainderCompare(start, end) < 0 == end >= start && remainderCompare(start, end) != 0 ? 1 : 0) * (end >= start ? 1 : -1) * (diff != 0 ? 1 : 0);

    private static int ExtractPart(string part, DateTime value) => part.ToLowerInvariant() switch
    {
        "year" => value.Year,
        "month" => value.Month,
        "day" => value.Day,
        "hour" => value.Hour,
        "minute" => value.Minute,
        "second" => value.Second,
        "millisecond" => value.Millisecond,
        "microsecond" => (int)(value.Millisecond * 1000L + value.Ticks % 10000 / 10),
        "dow" => (int)value.DayOfWeek,
        "isodow" => value.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)value.DayOfWeek,
        "doy" => value.DayOfYear,
        "quarter" => (value.Month - 1) / 3 + 1,
        "week" => System.Globalization.ISOWeek.GetWeekOfYear(value),
        "epoch" => (int)(value - DateTime.UnixEpoch).TotalSeconds,
        _ => throw new NotSupportedException($"extract part '{part}' is not supported by the in-memory provider."),
    };

    private static bool LikeMatch(string? value, string? pattern, char escape)
    {
        if (value is null || pattern is null)
            return false;

        // Iterative wildcard match with backtracking on '%'; '_' matches one char,
        // the escape character quotes the next pattern character literally.
        int v = 0, p = 0, starP = -1, starV = 0;
        while (v < value.Length)
        {
            if (p < pattern.Length)
            {
                var pc = pattern[p];
                if (pc == escape && p + 1 < pattern.Length)
                {
                    if (value[v] == pattern[p + 1])
                    {
                        v++;
                        p += 2;
                        continue;
                    }
                }
                else if (pc == '%')
                {
                    starP = p++;
                    starV = v;
                    continue;
                }
                else if (pc == '_' || pc == value[v])
                {
                    v++;
                    p++;
                    continue;
                }
            }

            if (starP >= 0)
            {
                p = starP + 1;
                v = ++starV;
                continue;
            }
            return false;
        }

        while (p < pattern.Length && pattern[p] == '%')
            p++;
        return p == pattern.Length;
    }

    private static object? EvalEnumerableCall(Program program, IrOperation op, MethodInfo method, Env env)
    {
        var operands = op.CallOperands ?? [];
        if (operands.Length == 0)
            throw new InMemoryIrUnsupportedException("Enumerable call without operands.");
        if (method.Name == nameof(Enumerable.Range))
            return Enumerable.Range(Convert.ToInt32(Eval(program, operands[0], env)), Convert.ToInt32(Eval(program, operands[1], env)));
        if (method.Name == nameof(Enumerable.Repeat))
        {
            // Repeat<T>(T, int): materialize via the generic helper to keep the element type.
            var repeatValue = Eval(program, operands[0], env);
            var repeatCount = Convert.ToInt32(Eval(program, operands[1], env));
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(repeatValue?.GetType() ?? typeof(object)))!;
            for (var i = 0; i < repeatCount; i++)
                list.Add(repeatValue);
            return list;
        }
        if (method.Name == nameof(Enumerable.Empty))
            return Array.CreateInstance(method.GetGenericArguments()[0], 0);
        var sourceValue = Eval(program, operands[0], env);
        var source = sourceValue as IEnumerable;
        if (source is null)
            return null;

        LambdaValue? predicate = null;
        LambdaValue? selector = null;
        int? lambdaParamId = null;
        if (operands.Length > 1 && program.Ops[operands[1]].NodeType == ExpressionType.Lambda)
        {
            var lambdaOp = program.Ops[operands[1]];
            predicate = new LambdaValue(program, operands[1], env);
            selector = predicate;
            lambdaParamId = lambdaOp.LambdaParameters is { Length: > 0 } declarations ? declarations[0].Id : 0;
        }

        bool Matches(object? item)
        {
            if (predicate is null) return true;
            var lambdaEnv = predicate.Env.CloneForLambda(lambdaParamId!.Value, item);
            var body = Eval(program, predicate.Program.Ops[predicate.LambdaIndex].ChildIndex!.Value, lambdaEnv);
            return body is true;
        }

        object? Project(object? item)
        {
            if (selector is null) return item;
            var lambdaEnv = selector.Env.CloneForLambda(lambdaParamId!.Value, item);
            return Eval(program, selector.Program.Ops[selector.LambdaIndex].ChildIndex!.Value, lambdaEnv);
        }

        switch (method.Name)
        {
            case nameof(Enumerable.Any):
                return predicate is null ? source.Cast<object?>().Any() : source.Cast<object?>().Any(Matches);
            case nameof(Enumerable.All):
                return source.Cast<object?>().All(Matches);
            case nameof(Enumerable.Count):
                return predicate is null ? source.Cast<object?>().Count() : source.Cast<object?>().Count(Matches);
            case nameof(Enumerable.LongCount):
                return predicate is null ? source.Cast<object?>().LongCount() : source.Cast<object?>().LongCount(Matches);
            case nameof(Enumerable.Contains):
            {
                var probe = operands.Length > 1 ? Eval(program, operands[1], env) : null;
                foreach (var item in source)
                {
                    if (ValuesEqual(item, probe)) return true;
                }
                return false;
            }
            case nameof(Enumerable.ToList):
            {
                var elementType = method.GetGenericArguments()[0];
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
                foreach (var item in source)
                    list.Add(ConvertValue(Project(item), elementType));
                return list;
            }
            case nameof(Enumerable.ToArray):
            {
                var elementType = method.GetGenericArguments()[0];
                var items = new List<object?>();
                foreach (var item in source)
                    items.Add(ConvertValue(Project(item), elementType));
                var array = Array.CreateInstance(elementType, items.Count);
                for (var i = 0; i < items.Count; i++)
                    array.SetValue(items[i], i);
                return array;
            }
            case nameof(Enumerable.Where):
            {
                var result = new List<object?>();
                foreach (var item in source)
                {
                    if (Matches(item)) result.Add(item);
                }
                return result;
            }
            case nameof(Enumerable.Select):
            {
                var result = new List<object?>();
                foreach (var item in source)
                    result.Add(Project(item));
                return result;
            }
            case nameof(Enumerable.DefaultIfEmpty):
            {
                // #559 B-04: the main decoder packs DefaultIfEmpty successfully, so the
                // interpreter must support it in the standard route (no legacy fallback):
                // empty source yields the supplied default (or default(T) element), in a
                // list of the declared element type like ToList produces.
                var elementType = method.GetGenericArguments()[0];
                var result = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
                foreach (var item in source)
                    result.Add(ConvertValue(item, elementType));
                if (result.Count == 0)
                {
                    result.Add(ConvertValue(operands.Length > 1
                        ? Eval(program, operands[1], env)
                        : DefaultOf(Nullable.GetUnderlyingType(elementType) ?? elementType), elementType));
                }
                return result;
            }
            case nameof(Enumerable.FirstOrDefault):
                foreach (var item in source)
                {
                    if (Matches(item)) return Project(item);
                }
                return DefaultOf(Nullable.GetUnderlyingType(op.ResultType) ?? op.ResultType);
            case nameof(Enumerable.First):
                foreach (var item in source)
                {
                    if (Matches(item)) return Project(item);
                }
                throw new InvalidOperationException("Sequence contains no elements");
            case nameof(Enumerable.SingleOrDefault):
            {
                object? found = null;
                var seen = false;
                foreach (var item in source)
                {
                    if (!Matches(item)) continue;
                    if (seen) throw new InvalidOperationException("Sequence contains more than one element");
                    seen = true;
                    found = Project(item);
                }
                return seen ? found : DefaultOf(Nullable.GetUnderlyingType(op.ResultType) ?? op.ResultType);
            }
            case nameof(Enumerable.Single):
            {
                object? found = null;
                var seen = false;
                foreach (var item in source)
                {
                    if (!Matches(item)) continue;
                    if (seen) throw new InvalidOperationException("Sequence contains more than one element");
                    seen = true;
                    found = Project(item);
                }
                if (!seen) throw new InvalidOperationException("Sequence contains no elements");
                return found;
            }
            default:
                throw new InMemoryIrUnsupportedException($"Enumerable method '{method.Name}' is not supported by the in-memory IR interpreter.");
        }
    }

    private static bool IsSqlFunctionFamily(MethodInfo method)
    {
        var declaring = method.DeclaringType;
        return declaring is not null
            && (declaring == typeof(SqlFunctions)
                || declaring == typeof(CommonFunctions)
                || declaring == typeof(SqliteFunctions)
                || declaring == typeof(PostgresFunctions)
                || declaring == typeof(MySqlFunctions)
                || declaring == typeof(SqlServerFunctions)
                || declaring == typeof(ClickHouseFunctions)
                || SessionInfoFunctionTranslator.IsIdentityFunction(declaring, method.Name));
    }

    private static object? EvalSqlFunctionFamily(Program program, IrOperation op, MethodInfo method, object?[] args, Env env)
    {
        var operands = op.CallOperands ?? [];
        var valueArgs = op.HasCallReceiver && args.Length > 0 ? args[1..] : args;
        _ = operands;

        if (method.DeclaringType == typeof(CommonFunctions))
        {
            if (method.Name == nameof(CommonFunctions.collate) && valueArgs.Length == 2)
                return valueArgs[0];
            if (method.Name == nameof(CommonFunctions.not_in))
            {
                // not_in(column, values): negation of Enumerable.Contains over the evaluated list.
                if (valueArgs.Length == 2 && valueArgs[1] is IEnumerable values)
                {
                    foreach (var item in values)
                    {
                        if (ValuesEqual(item, valueArgs[0]))
                            return false;
                    }
                    return true;
                }
            }
        }
        if (method.DeclaringType == typeof(SqliteFunctions))
        {
            if (method.Name == "ifnull" && valueArgs.Length == 2)
                return valueArgs[0] ?? valueArgs[1];
            if (method.Name == "if" && valueArgs.Length == 3)
                return valueArgs[0] is true ? valueArgs[1] : valueArgs[2];
        }

        // #559 B-04 round 2: date/like families are reachable through public translation
        // and were silently served (or crashed) by the marker fallback invoke. They are
        // evaluated here in the standard IR route with PostgreSQL-compatible semantics.
        if (method.DeclaringType == typeof(CommonFunctions))
        {
            switch (method.Name)
            {
                case "date_trunc" when valueArgs.Length == 2:
                    return valueArgs[1] is DateTime truncValue ? DateTrunc((string)valueArgs[0]!, truncValue) : null;
                case "date_add" when valueArgs.Length == 3:
                    return valueArgs[2] is DateTime addValue ? DateAdd((string)valueArgs[0]!, Convert.ToInt32(valueArgs[1]), addValue) : null;
                case "date_diff" when valueArgs.Length == 3:
                    return valueArgs[1] is DateTime diffStart && valueArgs[2] is DateTime diffEnd
                        ? DateDiff((string)valueArgs[0]!, diffStart, diffEnd) : null;
                case "end_of_month" when valueArgs.Length == 1:
                    return valueArgs[0] is DateTime eomValue
                        ? new DateTime(eomValue.Year, eomValue.Month, DateTime.DaysInMonth(eomValue.Year, eomValue.Month), 23, 59, 59)
                        : null;
                case "date_from_parts" when valueArgs.Length == 3:
                    return new DateTime(Convert.ToInt32(valueArgs[0]), Convert.ToInt32(valueArgs[1]), Convert.ToInt32(valueArgs[2]));
                case "extract" when valueArgs.Length == 2:
                    return valueArgs[1] is DateTime extractValue ? ExtractPart((string)valueArgs[0]!, extractValue) : null;
                case "date_part" when valueArgs.Length == 2:
                    return valueArgs[1] is DateTime partValue ? (double)ExtractPart((string)valueArgs[0]!, partValue) : null;
                case "like" when valueArgs.Length is 2 or 3:
                    return LikeMatch(
                        valueArgs[0] as string,
                        valueArgs[1] as string,
                        valueArgs.Length == 3 ? (valueArgs[2] as string)?.FirstOrDefault() ?? '\\' : '\\');
            }
        }

        // Exact rewriter dispatch (refusals throw NotSupportedException with legacy messages).
        // #559 B-04: range/multirange helpers resolve for both Postgres surfaces and the
        // returned helper is closed over the authored call's generic arguments before use.
        var helper = InMemoryScalarFunctionRewriter.TryResolveRangeHelper(method)
            ?? InMemoryScalarFunctionRewriter.ResolveScalarHelper(method);
        if (helper is not null && helper.ContainsGenericParameters && method.IsGenericMethod
            && helper.GetGenericArguments().Length == method.GetGenericArguments().Length)
        {
            try
            {
                helper = helper.MakeGenericMethod(method.GetGenericArguments());
            }
            catch (ArgumentException)
            {
                helper = null;
            }
        }
        if (helper is not null && !helper.ContainsGenericParameters)
        {
            var parameters = helper.GetParameters();
            var converted = new object?[parameters.Length];
            for (var i = 0; i < parameters.Length && i < valueArgs.Length; i++)
                converted[i] = ConvertValue(valueArgs[i], parameters[i].ParameterType);
            try
            {
                return helper.Invoke(null, converted);
            }
            catch (TargetInvocationException tie) when (tie.InnerException is not null)
            {
                throw tie.InnerException;
            }
        }

        // #559 B-04 round 4 (ESCALATE B04-LEGACY-FALLBACK-REMAINDER): the reflective marker
        // invoke is deleted. Every signature that reaches here has no standard IR dispatch
        // (special branches and ResolveScalarHelper/TryResolveRangeHelper helpers above) and
        // was not refused by the resolver pre-check in EvalCall; the remaining marker bodies
        // are default! stubs, self-refusals, or table-function builders — invoking them
        // faults on the null SqlFunctions.Sql receiver (TargetException) or silently
        // materializes default through a non-null receiver. A helper whose generic closing
        // failed above (nulled at MakeGenericMethod, or still open) lands here as well.
        // Refuse contractually, naming the function. Allowed helpers keep their explicit
        // dispatch above, and ordinary CLR calls keep EvalCall's Invoke — neither is this site.
        throw new NotSupportedException($"The {method.Name} function is not supported by the in-memory provider.");
    }

    private static object MaterializeLambda(LambdaValue lambda, Type delegateType)
    {
        var genericArgs = delegateType.GetGenericArguments();
        if (genericArgs.Length != 2)
            throw new InMemoryIrUnsupportedException($"Lambda materialization for '{delegateType.Name}' is not supported.");
        var factory = typeof(InMemoryIrInterpreter).GetMethod(nameof(CreateTypedDelegate), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(genericArgs);
        return factory.Invoke(null, [lambda])!;
    }

    private static Delegate CreateTypedDelegate<TArg, TResult>(LambdaValue lambda)
        => new Func<TArg, TResult>(arg =>
        {
            var env = lambda.Env.CloneForLambda(0, arg);
            var body = Eval(lambda.Program, lambda.Program.Ops[lambda.LambdaIndex].ChildIndex!.Value, env);
            return ConvertValue(body, typeof(TResult)) is var value ? (TResult)value! : default!;
        });

    private static object? EvalBinary(Program program, IrOperation op, Env env)
    {
        if (op.NodeType is ExpressionType.AndAlso or ExpressionType.And)
        {
            var left = Eval(program, op.ChildIndex!.Value, env);
            if (left is false) return op.IsLiftedToNull ? false : false;
            var right = Eval(program, op.RightChildIndex!.Value, env);
            if (op.IsLifted && op.IsLiftedToNull)
            {
                if (left is null || right is null)
                    return left is false || right is false ? false : null;
            }
            if (left is null || right is null) return null;
            return (bool)left && (bool)right;
        }
        if (op.NodeType is ExpressionType.OrElse or ExpressionType.Or)
        {
            var left = Eval(program, op.ChildIndex!.Value, env);
            if (left is true) return true;
            var right = Eval(program, op.RightChildIndex!.Value, env);
            if (op.IsLifted && op.IsLiftedToNull && (left is null || right is null))
                return left is true || right is true ? true : null;
            if (left is null || right is null) return null;
            return (bool)left || (bool)right;
        }

        var leftValue = Eval(program, op.ChildIndex!.Value, env);
        var rightValue = Eval(program, op.RightChildIndex!.Value, env);

        if (op.OperatorMethod is { } operatorMethod && operatorMethod.DeclaringType is { } declaring
            && !declaring.IsPrimitive && declaring != typeof(string) && declaring != typeof(decimal))
        {
            var parameters = operatorMethod.GetParameters();
            var converted = new object?[parameters.Length];
            if (parameters.Length == 2)
            {
                converted[0] = ConvertValue(leftValue, parameters[0].ParameterType);
                converted[1] = ConvertValue(rightValue, parameters[1].ParameterType);
                try
                {
                    return operatorMethod.Invoke(null, converted);
                }
                catch (TargetInvocationException tie) when (tie.InnerException is not null)
                {
                    throw tie.InnerException;
                }
            }
        }

        switch (op.NodeType)
        {
            case ExpressionType.Equal:
                return ValuesEqual(leftValue, rightValue);
            case ExpressionType.NotEqual:
                return !ValuesEqual(leftValue, rightValue);
            case ExpressionType.LessThan:
                return leftValue is not null && rightValue is not null && CompareValues(leftValue, rightValue) < 0;
            case ExpressionType.LessThanOrEqual:
                return leftValue is not null && rightValue is not null && CompareValues(leftValue, rightValue) <= 0;
            case ExpressionType.GreaterThan:
                return leftValue is not null && rightValue is not null && CompareValues(leftValue, rightValue) > 0;
            case ExpressionType.GreaterThanOrEqual:
                return leftValue is not null && rightValue is not null && CompareValues(leftValue, rightValue) >= 0;
            case ExpressionType.Add:
            case ExpressionType.AddChecked:
                if (leftValue is string || rightValue is string)
                    return string.Concat(leftValue?.ToString(), rightValue?.ToString());
                return leftValue is null || rightValue is null ? null : ArithmeticValues(op.NodeType, leftValue, rightValue);
            case ExpressionType.Subtract:
            case ExpressionType.SubtractChecked:
            case ExpressionType.Multiply:
            case ExpressionType.MultiplyChecked:
            case ExpressionType.Divide:
            case ExpressionType.Modulo:
                return leftValue is null || rightValue is null ? null : ArithmeticValues(op.NodeType, leftValue, rightValue);
            case ExpressionType.Power:
                return leftValue is null || rightValue is null ? null : Math.Pow(Convert.ToDouble(leftValue), Convert.ToDouble(rightValue));
            case ExpressionType.ExclusiveOr:
                return leftValue is null || rightValue is null ? null : Convert.ToInt64(leftValue) ^ Convert.ToInt64(rightValue);
            case ExpressionType.And:
                return leftValue is null || rightValue is null ? null : Convert.ToInt64(leftValue) & Convert.ToInt64(rightValue);
            case ExpressionType.Or:
                return leftValue is null || rightValue is null ? null : Convert.ToInt64(leftValue) | Convert.ToInt64(rightValue);
            case ExpressionType.LeftShift:
                return leftValue is null || rightValue is null ? null : Convert.ToInt64(leftValue) << Convert.ToInt32(rightValue);
            case ExpressionType.RightShift:
                return leftValue is null || rightValue is null ? null : Convert.ToInt64(leftValue) >> Convert.ToInt32(rightValue);
            default:
                throw new InMemoryIrUnsupportedException($"Binary node '{op.NodeType}' is not supported by the in-memory IR interpreter.");
        }
    }

    private static object? ArithmeticValues(ExpressionType nodeType, object left, object right)
    {
        if (left is DateTime dateTime && right is TimeSpan timeSpan)
        {
            return nodeType is ExpressionType.Add or ExpressionType.AddChecked
                ? dateTime + timeSpan
                : dateTime - timeSpan;
        }
        if (left is DateTimeOffset dateTimeOffset && right is TimeSpan offsetSpan)
        {
            return nodeType is ExpressionType.Add or ExpressionType.AddChecked
                ? dateTimeOffset + offsetSpan
                : dateTimeOffset - offsetSpan;
        }
        if (left is TimeSpan leftSpan && right is TimeSpan rightSpan)
        {
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => leftSpan + rightSpan,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => leftSpan - rightSpan,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => throw new InMemoryIrUnsupportedException("TimeSpan multiplied by TimeSpan is not a valid operation."),
                ExpressionType.Divide => leftSpan / rightSpan,
                _ => throw new InMemoryIrUnsupportedException($"TimeSpan operation '{nodeType}' is not supported."),
            };
        }
        if (left is DateTime leftDate && right is DateTime rightDate && nodeType is ExpressionType.Subtract or ExpressionType.SubtractChecked)
            return leftDate - rightDate;

        var (l, r) = NormalizePair(left, right);
        var type = l.GetType();
        if (type == typeof(int))
        {
            var (a, b) = (Convert.ToInt32(l), Convert.ToInt32(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        if (type == typeof(long))
        {
            var (a, b) = (Convert.ToInt64(l), Convert.ToInt64(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        if (type == typeof(decimal))
        {
            var (a, b) = (Convert.ToDecimal(l), Convert.ToDecimal(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        if (type == typeof(double) || type == typeof(float))
        {
            var (a, b) = (Convert.ToDouble(l), Convert.ToDouble(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        if (type == typeof(uint))
        {
            var (a, b) = (Convert.ToUInt32(l), Convert.ToUInt32(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        if (type == typeof(ulong))
        {
            var (a, b) = (Convert.ToUInt64(l), Convert.ToUInt64(r));
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => a + b,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => a - b,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => a * b,
                ExpressionType.Divide => a / b,
                ExpressionType.Modulo => a % b,
                _ => throw new InMemoryIrUnsupportedException($"Operation '{nodeType}' is not supported."),
            };
        }
        throw new InMemoryIrUnsupportedException($"Arithmetic over '{type.Name}' is not supported by the in-memory IR interpreter.");
    }

    internal static int CompareValues(object left, object right)
    {
        var (l, r) = NormalizePair(left, right);
        if (l is IComparable comparable)
            return comparable.CompareTo(r);
        return Comparer<object>.Default.Compare(l, r);
    }

    internal static bool ValuesEqual(object? left, object? right)
    {
        if (left is null || right is null)
            return left is null && right is null;
        var (l, r) = NormalizePair(left, right);
        return Equals(l, r);
    }

    private static (object, object) NormalizePair(object left, object right)
    {
        if (left.GetType() == right.GetType())
            return (left, right);
        if (left is Enum || right is Enum)
        {
            var enumType = left is Enum ? left.GetType() : right.GetType();
            return (Convert.ChangeType(left, Enum.GetUnderlyingType(enumType))!, Convert.ChangeType(right, Enum.GetUnderlyingType(enumType))!);
        }
        if (IsNumeric(left) && IsNumeric(right))
        {
            var target = WiderNumericType(left.GetType(), right.GetType());
            return (Convert.ChangeType(left, target)!, Convert.ChangeType(right, target)!);
        }
        if (right.GetType().IsAssignableFrom(left.GetType()))
            return (left, right);
        if (left.GetType().IsAssignableFrom(right.GetType()))
            return (left, right);
        return (left, right);
    }

    private static bool IsNumeric(object value)
        => value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static Type WiderNumericType(Type a, Type b)
    {
        if (a == typeof(double) || b == typeof(double)) return typeof(double);
        if (a == typeof(float) || b == typeof(float)) return typeof(float);
        if (a == typeof(decimal) || b == typeof(decimal)) return typeof(decimal);
        if (a == typeof(ulong) || b == typeof(ulong)) return typeof(ulong);
        if (a == typeof(long) || b == typeof(long)) return typeof(long);
        if (a == typeof(uint) || b == typeof(uint)) return typeof(uint);
        return typeof(int);
    }

    private static object? Negate(object value, Type resultType)
    {
        var underlying = Nullable.GetUnderlyingType(resultType) ?? resultType;
        if (underlying == typeof(int)) return checked(-Convert.ToInt32(value));
        if (underlying == typeof(long)) return checked(-Convert.ToInt64(value));
        if (underlying == typeof(double)) return -Convert.ToDouble(value);
        if (underlying == typeof(decimal)) return -Convert.ToDecimal(value);
        if (underlying == typeof(float)) return -Convert.ToSingle(value);
        if (underlying == typeof(short)) return checked((short)-Convert.ToInt16(value));
        return ConvertValue(Convert.ChangeType(value, underlying), underlying);
    }

    internal static object? ConvertValue(object? value, Type targetType)
    {
        if (value is null)
            return DefaultOf(targetType);
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsInstanceOfType(value))
            return value;
        if (underlying.IsEnum)
            return value is string text ? Enum.Parse(underlying, text) : Enum.ToObject(underlying, value);
        if (value is Enum enumValue)
            return Convert.ChangeType(enumValue, underlying);
        if (underlying == typeof(string))
            return value.ToString();

        if (underlying == typeof(Guid) && value is string guidText)
            return Guid.Parse(guidText);
        if (underlying == typeof(DateTime) && value is string dateText)
            return DateTime.Parse(dateText);
        if (underlying == typeof(DateTimeOffset) && value is string dtoText)
            return DateTimeOffset.Parse(dtoText);
        if (underlying == typeof(TimeSpan) && value is string spanText)
            return TimeSpan.Parse(spanText);
        try
        {
            return Convert.ChangeType(value, underlying);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return value;
        }
    }

    internal static TDelegate CreateLinqSelector<TDelegate>(Program program, InMemoryDataContext? context)
        where TDelegate : Delegate
    {
        var genericArgs = typeof(TDelegate).GetGenericArguments();
        var helperName = genericArgs.Length switch
        {
            2 => nameof(CreateLinqSelector1),
            3 => nameof(CreateLinqSelector2),
            _ => throw new InMemoryIrUnsupportedException($"Delegate '{typeof(TDelegate).Name}' is not supported by the in-memory IR interpreter."),
        };
        var helper = typeof(InMemoryIrInterpreter).GetMethod(helperName, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(genericArgs);
        return (TDelegate)helper.Invoke(null, [program, context])!;
    }

    private static Delegate CreateLinqSelector1<TArg, TResult>(Program program, InMemoryDataContext? context)
        => new Func<TArg, TResult>(arg =>
            ConvertValue(EvalRoot(program, NewEnv(null, arg, context, sources: [arg])), typeof(TResult)) is var value
                ? (TResult)value!
                : default!);

    private static Delegate CreateLinqSelector2<TArg1, TArg2, TResult>(Program program, InMemoryDataContext? context)
        => new Func<TArg1, TArg2, TResult>((arg1, arg2) =>
            ConvertValue(EvalRoot(program, NewEnv(null, arg1, context, sources: [arg1, arg2])), typeof(TResult)) is var value
                ? (TResult)value!
                : default!);

    internal static bool TryCreateFunc<T, TResult>(LambdaExpression lambda, out Func<T, TResult> func)
    {
        func = null!;
        if (!TryBuildFromLambda(lambda, out var program))
            return false;
        func = arg =>
            ConvertValue(EvalRoot(program!, NewEnv(null, arg, null)), typeof(TResult)) is var value
                ? (TResult)value!
                : default!;
        return true;
    }

    internal static Func<T, TResult> CreateFuncOrFallback<T, TResult>(LambdaExpression lambda, string site)
    {
        if (TryCreateFunc<T, TResult>(lambda, out var func))
            return func;
        // #559 B-04 round 2: no silent legacy compile — a shape the decoder/IR cannot
        // build is a contractual refusal at this site, counted for observability.
        InMemoryIrFallbackCounters.Increment(site);
        throw new NotSupportedException($"The in-memory IR interpreter cannot build the '{site}' selector shape.");
    }

    internal static Func<T1, T2, TResult> CreateFuncOrFallback2<T1, T2, TResult>(LambdaExpression lambda, string site)
    {
        if (TryBuildFromLambda(lambda, out var program))
        {
            return (arg1, arg2) =>
                ConvertValue(EvalRoot(program!, NewEnv(null, arg1, null, sources: [arg1, arg2])), typeof(TResult)) is var value
                    ? (TResult)value!
                    : default!;
        }
        // #559 B-04 round 2: no silent legacy compile (see CreateFuncOrFallback).
        InMemoryIrFallbackCounters.Increment(site);
        throw new NotSupportedException($"The in-memory IR interpreter cannot build the '{site}' selector shape.");
    }

    internal static Delegate CreateSelectorDelegate<TEntity>(Program program, Type valueType, InMemoryDataContext? context)
    {
        var helper = typeof(InMemoryIrInterpreter).GetMethod(nameof(CreateSelectorTyped), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(TEntity), valueType);
        return (Delegate)helper.Invoke(null, [program, context])!;
    }

    private static Delegate CreateSelectorTyped<TEntity, TValue>(Program program, InMemoryDataContext? context)
        => new Func<TEntity, TValue>(entity =>
            ConvertValue(EvalRoot(program, NewEnv(null, entity, context)), typeof(TValue)) is var value
                ? (TValue)value!
                : default!);

    internal static object? DefaultOf(Type type)
        => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;

    internal static object? ReadMemberDirect(object owner, MemberInfo member)
        => member switch
        {
            PropertyInfo property => property.GetValue(owner),
            FieldInfo field => field.GetValue(owner),
            _ => throw new InMemoryIrUnsupportedException($"Member kind '{member.GetType().Name}' is not supported."),
        };
}

/// <summary>
/// Prepared interpreter state for one in-memory command (issue #551): decoded packed-IR
/// programs and boxed delegates built at preparation, so execution never needs the generic
/// compiled-query dispatch (which relies on runtime generic instantiation unavailable under
/// NativeAOT for arbitrary entity types).
/// </summary>
internal sealed class InMemoryIrState
{
    internal required QueryAnalysis Analysis { get; init; }
    internal InMemoryIrInterpreter.Program? ConditionProgram { get; init; }
    internal bool ConditionRawOnly { get; init; }
    internal bool CorrelatedFilterWithIndependentSorting { get; init; }
    internal Func<object, object[]?, bool>? Condition { get; init; }
    internal required Func<object, object[]?, object?> Map { get; init; }
    internal InMemoryIrInterpreter.Program[]? MapPrograms { get; init; }
    internal SelectExpression[]? MapSelectList { get; init; }
    internal InMemoryIrInterpreter.Program[]? GroupKeyPrograms { get; init; }
    internal InMemoryIrInterpreter.Program? HavingProgram { get; init; }
    internal (string Name, InMemoryIrInterpreter.Program Program, int SelectorIndex)? Aggregate { get; init; }
}

internal sealed class InMemoryIrEnumerator<TResult>(
    IEnumerable<object> rows,
    Func<object, object[]?, bool>? condition,
    Func<object, object[]?, object?> map,
    object[]? @params,
    bool distinct,
    CancellationToken cancellationToken) : IAsyncEnumerator<TResult>, IEnumerator<TResult>
{
    private readonly IEnumerator<object> _rows = rows.GetEnumerator();
    private readonly HashSet<TResult>? _seen = distinct ? new HashSet<TResult>(InMemoryDistinct.GetComparer<TResult>()) : null;
    private TResult _current = default!;
    private bool _hasCurrent;

    public TResult Current
    {
        get
        {
            if (!_hasCurrent)
                throw new InvalidOperationException("Enumeration has not started or has already finished.");
            return _current;
        }
    }

    object? IEnumerator.Current => Current;

    public void Reset() => throw new NotSupportedException();

    public bool MoveNext()
    {
        while (_rows.MoveNext())
        {
            var row = _rows.Current;
            if (condition is not null && !condition(row, @params))
                continue;
            var mapped = (TResult)map(row, @params)!;
            if (_seen is not null && !_seen.Add(mapped))
                continue;
            _current = mapped;
            _hasCurrent = true;
            return true;
        }
        _hasCurrent = false;
        return false;
    }

    public ValueTask<bool> MoveNextAsync()
    {
        if (cancellationToken.IsCancellationRequested)
        {
            _hasCurrent = false;
            return ValueTask.FromResult(false);
        }
        return ValueTask.FromResult(MoveNext());
    }

    public void Dispose() => (_rows as IDisposable)?.Dispose();

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}

internal sealed class InMemoryIrAdapterEnumerator<TResult, TEntity>(
    IAsyncEnumerator<TEntity> source,
    Func<object, object[]?, bool>? condition,
    Func<object, object[]?, object?> map,
    object[]? @params,
    bool distinct) : IAsyncEnumerator<TResult>
{
    private readonly HashSet<TResult>? _seen = distinct ? new HashSet<TResult>(InMemoryDistinct.GetComparer<TResult>()) : null;
    private TResult _current = default!;
    private bool _hasCurrent;

    public TResult Current
    {
        get
        {
            if (!_hasCurrent)
                throw new InvalidOperationException("Enumeration has not started or has already finished.");
            return _current;
        }
    }

    public async ValueTask<bool> MoveNextAsync()
    {
        while (await source.MoveNextAsync().ConfigureAwait(false))
        {
            var row = (object)source.Current!;
            if (condition is not null && !condition(row, @params))
                continue;
            var mapped = (TResult)map(row, @params)!;
            if (_seen is not null && !_seen.Add(mapped))
                continue;
            _current = mapped;
            _hasCurrent = true;
            return true;
        }
        _hasCurrent = false;
        return false;
    }

    public ValueTask DisposeAsync() => source.DisposeAsync();
}
