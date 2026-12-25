using System.Collections;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// The evaluated rows of a tuple-valued <c>in</c>/<c>Contains</c> node: the shared tuple arity and the
/// component values of every row in source order. A SQL-null component is preserved as a null cell so the
/// renderer can emit the explicit <c>IS NULL</c>/guarded-equality arms.
/// </summary>
internal readonly struct InValuesTuplePartition
{
    public readonly int Arity;
    public readonly List<object?[]> Rows;

    public InValuesTuplePartition(int arity, List<object?[]> rows)
    {
        Arity = arity;
        Rows = rows;
    }
}

/// <summary>
/// The evaluated (and partitioned) values of one <c>in</c>/<c>Contains</c> node: the non-null values
/// in source order plus whether the source also contained a null. For a tuple-valued node
/// <see cref="Tuple"/> carries the per-row component values instead and <see cref="NonNull"/> is empty.
/// </summary>
internal readonly struct InValuesPartition
{
    private static readonly List<object?> Empty = [];

    public readonly List<object?> NonNull;
    public readonly bool HasNull;
    public readonly InValuesTuplePartition? Tuple;

    public InValuesPartition(List<object?> nonNull, bool hasNull)
    {
        NonNull = nonNull;
        HasNull = hasNull;
        Tuple = null;
    }

    internal InValuesPartition(InValuesTuplePartition tuple)
    {
        NonNull = Empty;
        HasNull = false;
        Tuple = tuple;
    }
}

/// <summary>
/// Shared, build-time handling of value-list membership tests.
/// <para>
/// The SQL text and parameter layout of an <c>in</c> predicate depend on the number of values and on
/// whether the collection contains a null, but a captured collection contributes none of that to the
/// expression-tree plan key (the closure member access is shape independent). During the initial
/// preparation the shape token writer feeds every normalised node to a <see cref="ShapeCollector"/>
/// while it emits the prepared stream, which only records value-site descriptors; the collections
/// are evaluated after the predicate is finished (so an unsupported tuple is rejected before any
/// captured getter runs), and the per-execution refresh re-evaluates the recorded descriptors
/// instead of walking the expression tree again. Both evaluate every value list once
/// and fold that shape into <see cref="QueryCommand.InValuesShapeHash"/> so the plan cache key
/// distinguishes different lengths. The evaluated partitions are handed to the renderer so the
/// collection is not read twice during a single build.
/// </para>
/// </summary>
internal static class InValues
{
    // Preparation calls these probes several times per query. Reuse one of each per thread.
    [ThreadStatic] private static TupleInValuesProbe? _tupleInValuesProbe;
    [ThreadStatic] private static UnkeyedSqlShapeProbe? _unkeyedSqlShapeProbe;
    [ThreadStatic] private static AnyInValuesProbe? _anyInValuesProbe;
    [ThreadStatic] private static UnkeyedInValuesProbe? _unkeyedInValuesProbe;

    /// <summary>
    /// The single pinned rejection message for a provider that has no row-value constructor (SQL
    /// Server). Shared by the preparation-time provider preflight and the render-time defensive guard so
    /// both emit exactly the same text.
    /// </summary>
    internal const string SqlServerTupleInNotSupportedMessage = "SQL Server does not support tuple IN/Contains translation.";

    /// <summary>
    /// The single pinned rejection message for a nullable tuple element
    /// (<see cref="Nullable{T}"/> wrapping a value tuple), which has no null-safe row shape.
    /// </summary>
    internal const string NullableTupleElementNotSupportedMessage = "Tuple IN/Contains does not support nullable tuple elements; use a non-nullable value tuple.";

    /// <summary>
    /// Metadata-only probe: true when <paramref name="expression"/> contains a tuple-valued
    /// <c>IN</c>/<c>Contains</c> node. It never evaluates or enumerates the collection, so it is safe to
    /// call before <see cref="PartitionTuple"/> (for example to reject an unsupported provider before a
    /// null collection would surface an <see cref="ArgumentNullException"/>).
    /// </summary>
    internal static bool ContainsTupleInValues(Expression expression)
    {
        // The probe is a stateless visitor apart from Found; reuse one per thread instead of allocating
        // it on every prepare (the unkeyed scans call these probes several times per command).
        var probe = _tupleInValuesProbe ??= new TupleInValuesProbe();
        probe.Reset();
        probe.Visit(expression);
        return probe.Found;
    }

    private sealed class TupleInValuesProbe : ExpressionVisitor
    {
        public bool Found { get; private set; }

        public void Reset() => Found = false;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (!Found
                && TryGetArguments(node, out _, out _, out var elementType, out _)
                && TypeFacts.IsTupleFamily(elementType))
                Found = true;

            return base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// Metadata-only probe for computed column names and, when requested, scalar value lists
    /// whose captured collection shape is not represented in the plan key.
    /// </summary>
    internal static bool ContainsUnkeyedSqlShape(Expression expression, bool includeScalarInValues = true)
    {
        var probe = _unkeyedSqlShapeProbe ??= new UnkeyedSqlShapeProbe();
        probe.Reset(includeScalarInValues);
        probe.Visit(expression);
        return probe.Found;
    }

    /// <summary>
    /// Metadata-only probe: true when <paramref name="expression"/> contains any value-list membership
    /// node — scalar or tuple, inline <see cref="NewArrayExpression"/> or captured collection. A rendered
    /// statement carrying one follows the list, so it is never published to the value-agnostic native
    /// index. The probe inspects argument shapes only (no element type, no evaluation), so a null or lazy
    /// collection cannot throw and a captured property getter does not run.
    /// </summary>
    internal static bool ContainsAnyInValues(Expression expression)
    {
        var probe = _anyInValuesProbe ??= new AnyInValuesProbe();
        probe.Reset();
        probe.Visit(expression);
        return probe.Found;
    }

    private sealed class AnyInValuesProbe : ExpressionVisitor
    {
        public bool Found { get; private set; }

        public void Reset() => Found = false;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (!Found && TryGetValueListSource(node, out _, out _))
                Found = true;

            return base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// Metadata-only probe: true when <paramref name="expression"/> carries a value list the native index
    /// can never key — a captured collection (the statement follows its length and null layout) or a tuple
    /// list (its arity and per-cell null layout are part of the statement). An inline scalar list is keyed
    /// by the expression graph and is deliberately not reported. Same no-evaluation discipline: only the
    /// argument shapes and an inline array's element type are inspected.
    /// </summary>
    internal static bool ContainsUnkeyedInValues(Expression expression)
    {
        var probe = _unkeyedInValuesProbe ??= new UnkeyedInValuesProbe();
        probe.Reset();
        probe.Visit(expression);
        return probe.Found;
    }

    private sealed class UnkeyedInValuesProbe : ExpressionVisitor
    {
        public bool Found { get; private set; }

        public void Reset() => Found = false;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (!Found
                && TryGetValueListSource(node, out var valuesExp, out _)
                && (valuesExp is not NewArrayExpression || IsInlineTupleList(valuesExp)))
                Found = true;

            return base.VisitMethodCall(node);
        }

    }

    /// <summary>
    /// Whether the method call is a value-list membership node (any list position). Reuses the same
    /// metadata-only recognition as <see cref="ContainsAnyInValues"/>; no collection is evaluated.
    /// </summary>
    internal static bool IsAnyValueListSource(MethodCallExpression node)
        => TryGetValueListSource(node, out _, out _);

    /// <summary>
    /// Whether the method call is a value list the raw shape cannot key (a captured collection or a
    /// tuple list). An inline scalar list is keyed by the expression graph and is not reported.
    /// </summary>
    internal static bool IsUnkeyedValueListSource(MethodCallExpression node)
        => TryGetValueListSource(node, out var valuesExp, out _)
            && (valuesExp is not NewArrayExpression || IsInlineTupleList(valuesExp));

    // An inline array's element type is its array element: no generic-method instantiation, no allocation.
    private static bool IsInlineTupleList(Expression valuesExp)
        => valuesExp.Type.IsArray && TypeFacts.IsTupleFamily(valuesExp.Type.GetElementType()!);

    /// <summary>
    /// True when the call selected the server-side <c>IQueryable&lt;T&gt;</c> source overload of
    /// <c>@in</c>/<c>not_in</c>: the compile-time selected method's second parameter is
    /// <see cref="IQueryable{T}"/>, so the source is a SQL subquery, never a client-side value list —
    /// even when the same object could also be consumed as a collection through another overload.
    /// </summary>
    internal static bool IsQueryableSource(MethodCallExpression node)
    {
        if (node.Method.DeclaringType != typeof(CommonFunctions)
            || (node.Method.Name != nameof(CommonFunctions.@in) && node.Method.Name != nameof(CommonFunctions.not_in))
            || node.Arguments is not [_, Expression source])
            return false;

        // A value-list argument is statically typed as a collection (IEnumerable<T>/List<T>/array/...),
        // which never implements IQueryable<T>; a server-source argument is statically typed as
        // IQueryable<T>/IOrderedQueryable<T> or a repository implementing it. This keeps the probe
        // metadata-only (no GetParameters allocation on the preparation hot path).
        var sourceType = source.Type;
        if (sourceType.IsGenericType
            && (sourceType.GetGenericTypeDefinition() == typeof(IQueryable<>)
                || sourceType.GetGenericTypeDefinition() == typeof(IOrderedQueryable<>)))
            return true;

        foreach (var iface in sourceType.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IQueryable<>))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Metadata-only recognition of a value-list membership node, without the element type: only the
    /// argument shapes are inspected (<c>@in</c>/<c>not_in</c>/<c>global_in</c> value list; instance or static
    /// <c>Contains</c> on a non-string collection). The translator's own <see cref="TryGetArguments"/>
    /// additionally proves the element types; this probe does not need them and never calls
    /// <see cref="System.Reflection.MethodInfo.GetGenericArguments"/> or <c>GetParameters</c>.
    /// </summary>
    private static bool TryGetValueListSource(MethodCallExpression node, out Expression valuesExp, out bool isGlobal)
    {
        valuesExp = null!;
        isGlobal = false;

        var declaringType = node.Method.DeclaringType;
        if (declaringType == typeof(CommonFunctions) || declaringType == typeof(ClickHouseFunctions))
        {
            var name = node.Method.Name;
            if (name != nameof(CommonFunctions.@in)
                && name != nameof(CommonFunctions.not_in)
                && name != nameof(CommonFunctions.inUntyped)
                && name != nameof(ClickHouseFunctions.global_in))
                return false;

            if (node.Arguments is not [_, Expression inValues] || inValues.Type.IsAssignableTo(typeof(QueryCommand))
                || IsQueryableSource(node))
                return false;

            valuesExp = inValues;
            isGlobal = name == nameof(ClickHouseFunctions.global_in);
            return true;
        }

        if (node.Method.Name != nameof(Enumerable.Contains) || node.Object?.Type == typeof(string))
            return false;

        if (node.Object is not null)
        {
            if (node.Arguments.Count != 1)
                return false;

            // An instance Contains is a membership test only on a collection receiver. A mapped scalar
            // value with a [SqlFunction] Contains method is a scalar function call (the translator emits
            // the receiver as the first argument), not a value list: the translator's own recognizer also
            // requires an IEnumerable receiver. Metadata-only and allocation-free: a type test, no
            // reflection instantiation.
            if (!IsCollectionReceiver(node.Object.Type))
                return false;

            valuesExp = node.Object;
            return true;
        }

        // Arrays bind to the span overload (MemoryExtensions.Contains) on modern runtimes and to
        // Enumerable.Contains otherwise; both are the same membership test here.
        if (declaringType != typeof(Enumerable) && declaringType != typeof(MemoryExtensions))
            return false;

        if (node.Arguments.Count == 3 && node.Arguments[2] is not ConstantExpression { Value: null })
            return false;

        if (node.Arguments.Count is not (2 or 3))
            return false;

        valuesExp = UnwrapSpanConversion(node.Arguments[0]);
        return true;
    }

    /// <summary>
    /// True for a receiver type an instance collection membership can apply to. Strings are handled by
    /// the string translator and a scalar type carrying an unrelated <c>Contains</c> (a
    /// <see cref="SqlFunctionAttribute"/> method) is not a collection; both are excluded without calling
    /// <see cref="Type.GetInterfaces"/> or any generic-method reflection, so the probe stays
    /// allocation-free.
    /// </summary>
    private static bool IsCollectionReceiver(Type type)
        => type != typeof(string)
            && (type.IsArray || typeof(IEnumerable).IsAssignableFrom(type));

    private sealed class UnkeyedSqlShapeProbe : ExpressionVisitor
    {
        private bool _includeScalarInValues;
        public bool Found { get; private set; }

        public void Reset(bool includeScalarInValues)
        {
            Found = false;
            _includeScalarInValues = includeScalarInValues;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (Found)
                return node;

            Found = SqlShapeDependency.IsUnkeyed(node)
                || (_includeScalarInValues
                    && TryGetArguments(node, out _, out var valuesExp, out var elementType, out _)
                    && !TypeFacts.IsTupleFamily(elementType)
                    && valuesExp is not NewArrayExpression);

            return Found ? node : base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// True when the value an expression folds to is fully determined by the expression shape, i.e.
    /// it cannot change between two executions of a cached plan. Only inline arrays of immutable
    /// values and value-type <c>new</c> expressions over immutable arguments qualify: a captured
    /// member access, a method call (for example <c>Guid.NewGuid()</c>) or a reference-typed constant
    /// (a <see cref="ConstantExpression"/> wrapping a mutable array) may change, so the cached
    /// parameter must be refreshed.
    /// </summary>
    public static bool IsStableValueExpression(Expression expression)
    {
        switch (expression)
        {
            case ConstantExpression constant:
                if (constant.Value is null) return true;
                var type = constant.Value.GetType();
                if (type.IsValueType || type == typeof(string))
                    return true;

                // An array held by a constant node is folded into the plan key by value (the prepared
                // shape compares its elements), so the miss-time elements are the shape's values. A
                // later in-place mutation must not leak into a published plan.
                if (type.IsArray && type.GetArrayRank() == 1 && constant.Value is Array constantArray)
                {
                    var elementType = type.GetElementType()!;
                    if (!elementType.IsValueType && elementType != typeof(string))
                        return false;

                    foreach (var item in constantArray)
                    {
                        if (item is not null && !item.GetType().IsValueType && item is not string)
                            return false;
                    }

                    return true;
                }

                return false;

            case NewArrayExpression array:
                for (var (i, cnt) = (0, array.Expressions.Count); i < cnt; i++)
                {
                    if (!IsStableValueExpression(array.Expressions[i])) return false;
                }
                return true;

            case NewExpression @new when @new.Type.IsValueType:
                for (var (i, cnt) = (0, @new.Arguments.Count); i < cnt; i++)
                {
                    if (!IsStableValueExpression(@new.Arguments[i])) return false;
                }
                return true;

            default:
                return false;
        }
    }
    /// <summary>
    /// Matches a value-list <c>SqlFunctions.Sql.@in</c>/<c>SqlFunctions.Sql.not_in</c> or the ClickHouse
    /// <c>global_in</c> (the subquery overloads are excluded) or an <c>Enumerable.Contains</c> /
    /// <c>MemoryExtensions.Contains</c> / instance <c>Contains</c> on a non-string collection.
    /// <paramref name="isGlobal"/> is true for the <c>global_in</c> form.
    /// </summary>
    public static bool TryGetArguments(MethodCallExpression node, out Expression columnExp, out Expression valuesExp, out Type elementType, out bool isGlobal)
    {
        columnExp = null!;
        valuesExp = null!;
        elementType = null!;
        isGlobal = false;

        if ((node.Method.DeclaringType == typeof(CommonFunctions)
                || node.Method.DeclaringType == typeof(ClickHouseFunctions))
            && (node.Method.Name == nameof(CommonFunctions.@in)
                || node.Method.Name == nameof(CommonFunctions.not_in)
                || node.Method.Name == nameof(CommonFunctions.inUntyped)
                || node.Method.Name == nameof(ClickHouseFunctions.global_in)))
        {
            if (node.Arguments is not [Expression inColumn, Expression inValues]
                || inValues.Type.IsAssignableTo(typeof(QueryCommand))
                || IsQueryableSource(node))
                return false;

            columnExp = inColumn;
            valuesExp = inValues;
            elementType = node.Method.GetGenericArguments()[0];
            isGlobal = node.Method.Name == nameof(ClickHouseFunctions.global_in);
            return true;
        }

        return TryGetContainsArguments(node, out columnExp, out valuesExp, out elementType);
    }

    private static bool TryGetContainsArguments(MethodCallExpression node, out Expression columnExp, out Expression valuesExp, out Type elementType)
    {
        columnExp = null!;
        valuesExp = null!;
        elementType = null!;

        if (node.Method.Name != nameof(Enumerable.Contains))
            return false;

        // string.Contains is handled by the string translator; an instance Contains on string with a
        // char argument would otherwise look like a collection membership test.
        if (node.Object?.Type == typeof(string))
            return false;

        if (node.Object is not null)
        {
            if (node.Arguments.Count != 1)
                return false;

            elementType = node.Method.GetParameters()[0].ParameterType;
            if (!TryGetEnumerableElementType(node.Object.Type, out var collectionElementType)
                || collectionElementType != elementType)
                return false;

            columnExp = node.Arguments[0];
            valuesExp = node.Object;
        }
        else
        {
            // Arrays bind to the span overload (MemoryExtensions.Contains) on modern runtimes and to
            // Enumerable.Contains otherwise; both are the same membership test here. A three-argument
            // span overload carries an IEqualityComparer and is accepted only when it is a constant null
            // (the default equality), which is the same membership test.
            var declaringType = node.Method.DeclaringType;
            if (declaringType != typeof(Enumerable) && declaringType != typeof(MemoryExtensions))
                return false;

            Expression source;
            if (node.Arguments.Count == 2)
                source = node.Arguments[0];
            else if (node.Arguments.Count == 3 && node.Arguments[2] is ConstantExpression { Value: null })
                source = node.Arguments[0];
            else
                return false;

            var genericArgs = node.Method.GetGenericArguments();
            if (genericArgs.Length != 1)
                return false;

            elementType = genericArgs[0];
            valuesExp = UnwrapSpanConversion(source);
            columnExp = node.Arguments[1];
        }

        // Only a captured collection can be materialised at translation time.
        if (valuesExp.Has<ParameterExpression>())
            return false;

        // Without a parameter on the value side the whole call is a constant and is folded elsewhere.
        if (!columnExp.Has<ParameterExpression>())
            return false;

        return true;
    }

    public static InValuesPartition EvaluatePartition(Expression valuesExp, IQueryRegistry queryProvider, Type? elementType = null)
    {
        var value = InValuesEvaluator.Evaluate(valuesExp, queryProvider);

        return elementType is not null && TypeFacts.IsTupleFamily(elementType)
            ? PartitionTuple(value, elementType)
            : Partition(value);
    }

    /// <summary>
    /// Evaluates a tuple-valued value list into its rows. Rejects a null collection
    /// (<see cref="ArgumentNullException"/>), a nullable tuple element, an arity outside the flat renderer
    /// scope (1..7, including the 8-element <c>Rest</c> form), tuple-valued nested components and a null
    /// reference-tuple entry, so an unsupported shape never silently degrades into an all-null row or a
    /// single opaque tuple parameter.
    /// </summary>
    public static InValuesPartition PartitionTuple(object? value, Type elementType)
    {
        // A nullable value-tuple element is recognisable as a tuple family (so it routes away from the
        // scalar path), but the renderer has no null-safe row shape for it: reject it explicitly instead
        // of silently treating the whole row as one opaque scalar/null.
        if (Nullable.GetUnderlyingType(elementType) is not null)
            throw new NotSupportedException(NullableTupleElementNotSupportedMessage);

        if (!TypeFacts.IsTupleLike(elementType))
            throw new NotSupportedException(
                $"Tuple IN/Contains supports flat System.Tuple/System.ValueTuple collections of arity 1..7; '{elementType.Name}' is not supported.");

        var componentTypes = elementType.GetGenericArguments();
        for (var i = 0; i < componentTypes.Length; i++)
        {
            if (TypeFacts.IsTupleFamily(componentTypes[i]))
                throw new NotSupportedException("Tuple IN/Contains does not support tuple-valued nested components.");
        }

        if (value is null)
            throw new ArgumentNullException(nameof(value), "The tuple collection of an IN/Contains predicate must not be null.");

        if (value is not IEnumerable enumerable)
            throw new NotSupportedException("A tuple IN/Contains requires an enumerable collection of tuples.");

        var arity = componentTypes.Length;
        var rows = value is ICollection collection ? new List<object?[]>(collection.Count) : [];
        foreach (var item in enumerable)
            rows.Add(ExtractTupleRow(item, arity));

        return new InValuesPartition(new InValuesTuplePartition(arity, rows));
    }

    private static object?[] ExtractTupleRow(object? item, int arity)
    {
        if (item is null)
            throw new NotSupportedException(
                "A null tuple entry in a tuple IN/Contains collection is not supported; use a non-null tuple entry or filter it out.");

        if (item is not ITuple tuple || tuple.Length != arity)
            throw new NotSupportedException("A tuple IN/Contains collection must contain tuples of the same arity as the left-hand side.");

        var row = new object?[arity];
        for (var i = 0; i < arity; i++)
            row[i] = tuple[i];

        return row;
    }

    public static InValuesPartition Partition(object? value)
    {
        List<object?> nonNull;
        var hasNull = false;

        if (value is IEnumerable enumerable)
        {
            // One list instead of the previous value-list + partition pair; pre-sized when the source
            // exposes its count so the common array/list case does not grow the backing array.
            nonNull = value is ICollection collection ? new List<object?>(collection.Count) : [];
            foreach (var item in enumerable)
            {
                if (item is null)
                    hasNull = true;
                else
                    nonNull.Add(item);
            }
        }
        else if (value is not null)
        {
            nonNull = [value];
        }
        else
        {
            nonNull = [];
        }

        return new InValuesPartition(nonNull, hasNull);
    }

    /// <summary>
    /// Evaluates every shape-dependent captured collection of <paramref name="condition"/> and returns
    /// a hash of their shapes, or <c>0</c> when the condition has none. This covers both value-list
    /// (<c>in</c>/<c>Contains</c>) nodes and captured collections indexed by a query expression
    /// (<c>dict[column]</c>); the evaluated value-list partitions are returned and the evaluated
    /// lookups are stored on <paramref name="command"/> for the renderer to reuse.
    /// </summary>
    /// <param name="condition">The prepared condition to scan.</param>
    /// <param name="command">The command whose plan key the shape belongs to.</param>
    /// <param name="partitions">The evaluated value-list partitions, or <c>null</c>.</param>
    /// <param name="shape">The exact, value-free collection shape, or <c>null</c> if no node matched.</param>
    /// <param name="valuesStable">
    /// Whether every matched value list and lookup collection is shape-stable (an inline array of
    /// immutable values or a value-type <c>new</c> expression). A stable shape cannot change between
    /// two executions of a cached plan, so its partitions and hash need not be re-evaluated on reuse.
    /// </param>
    /// <returns>The shape hash, or <c>0</c> when nothing matched.</returns>
    public static int ComputeShapeHash(Expression condition, QueryCommand command, out Dictionary<Expression, InValuesPartition>? partitions, out InValuesShape? shape, out bool valuesStable)
    {
        var visitor = new ShapeVisitor(command);
        visitor.Visit(condition);
        visitor.Finish();
        partitions = visitor.Partitions;
        valuesStable = visitor.AllValuesStable;
        shape = visitor.Tokens is { } tokens ? new InValuesShape(tokens) : null;
        return shape?.GetHashCode() ?? 0;
    }

    /// <summary>
    /// One captured-collection site recorded at fused lowering: a value-list membership node or a
    /// query-indexed lookup, with the NORMALISED collection expression (and, for a lookup, the
    /// normalised node the renderer keys <see cref="QueryCommand.LookupPartitions"/> by). The
    /// per-execution refresh re-evaluates these descriptors in recording order instead of walking
    /// the prepared condition again, so the shape follows the current captured values.
    /// </summary>
    internal readonly struct ValueSite
    {
        /// <summary>Whether the site is a query-indexed lookup rather than a value list.</summary>
        internal readonly bool IsLookup;
        /// <summary>The normalised lookup node (the partition key), or <see langword="null"/> for a value list.</summary>
        internal readonly Expression? Node;
        /// <summary>The normalised collection expression to evaluate.</summary>
        internal readonly Expression Collection;
        /// <summary>The value-list element type, or <see langword="null"/> for a lookup.</summary>
        internal readonly Type? ElementType;
        /// <summary>Whether the value list is tuple-valued (metadata only, known before evaluation).</summary>
        internal readonly bool IsTuple;
        internal readonly int InstructionIndex;

        internal ValueSite(bool isLookup, Expression? node, Expression collection, Type? elementType, bool isTuple,
            int instructionIndex = -1)
        {
            IsLookup = isLookup;
            Node = node;
            Collection = collection;
            ElementType = elementType;
            IsTuple = isTuple;
            InstructionIndex = instructionIndex;
        }

        internal ValueSite AtInstruction(int index) => new(IsLookup, Node, Collection, ElementType, IsTuple, index);
    }

    /// <summary>
    /// Per-root recorder/evaluator of the captured-collection shapes of one prepared condition.
    /// During the fused WHERE/PREWHERE preparation the shape token writer reserves a slot for every
    /// binary, method-call and index node <em>before</em> the lowering visitor descends (pre-order,
    /// exactly the former refresh-walk order) and completes the slot with the normalised node after
    /// the visitor's <c>Update</c>, so partitions key on the node instances the prepared condition
    /// actually contains. Recording never evaluates a collection: <see cref="Evaluate"/> runs only
    /// after the predicate is finished, and its tuple-rejection scan precedes every evaluation, so
    /// an unsupported tuple is rejected before any captured getter runs. The recorded
    /// <see cref="ValueSite"/> descriptors are stored on the command and re-evaluated by the refresh
    /// (<see cref="EvaluateSites"/>); the <see cref="ShapeVisitor"/> walk remains only as the
    /// fallback for commands without recorded descriptors (clones, rebuilt analyses). Both paths
    /// share <see cref="EvaluateSite"/>, so token order, partitions and the stability bit agree.
    /// </summary>
    internal sealed class ShapeCollector
    {
        private enum ShapeKind { Scalar, Tuple, Lookup }

        private struct Slot
        {
            public Expression Source;
            public ValueSite Site;
        }

        private readonly QueryCommand _command;
        private readonly bool _rejectTupleInValues;
        private readonly bool _collect;
        private List<Slot>? _slots;
        private InValuesShape? _shape;
        private bool _shapeCreated;

        internal ShapeCollector(QueryCommand command, bool rejectTupleInValues = false, bool collect = true)
        {
            _command = command;
            _rejectTupleInValues = rejectTupleInValues;
            _collect = collect;
        }

        /// <summary>The evaluated value-list partitions keyed by collection expression, or <c>null</c>.</summary>
        public Dictionary<Expression, InValuesPartition>? Partitions { get; private set; }

        /// <summary>Whether every matched value list and lookup collection is shape-stable.</summary>
        public bool AllValuesStable { get; private set; } = true;

        /// <summary>The ordered shape tokens collected so far, allocated lazily on the first match.</summary>
        public List<int>? Tokens { get; private set; }

        /// <summary>The exact, value-free collection shape, or <c>null</c> when no node matched.</summary>
        public InValuesShape? Shape
        {
            get
            {
                if (!_shapeCreated)
                {
                    _shapeCreated = true;
                    _shape = Tokens is { } tokens ? new InValuesShape(tokens) : null;
                }

                return _shape;
            }
        }

        /// <summary>The shape hash, or <c>0</c> when nothing matched (the <see cref="ComputeShapeHash"/> return).</summary>
        public int ShapeHash => Shape?.GetHashCode() ?? 0;

        /// <summary>
        /// Cheap metadata pre-filter used before a collector is allocated at all: only a value-list
        /// method (<c>in</c>/<c>Contains</c> family), a <c>get_Item</c> call, an index node or an
        /// array-index binary can become a value site, so a plain WHERE (comparisons and scalar
        /// calls) never allocates a collector or a slot list.
        /// </summary>
        internal static bool IsPotentialValueSite(Expression node)
            => node switch
            {
                MethodCallExpression call => IsAnyValueListSource(call) || call.Method.Name == "get_Item",
                IndexExpression _ => true,
                BinaryExpression { NodeType: ExpressionType.ArrayIndex } _ => true,
                _ => false,
            };

        /// <summary>
        /// Reserves the next pre-order slot for <paramref name="node"/> and tentatively describes it
        /// from the node as seen before lowering updates it. Returns the slot index, or -1 when the
        /// node is not a value site (no slot is allocated then). The caller completes the slot with
        /// the normalised node via <see cref="Complete"/>; a slot that is never completed (an
        /// unsupported subtree) keeps its tentative description and its position.
        /// </summary>
        internal int Reserve(Expression node, int instructionIndex = -1)
        {
            if (!TryDescribe(node, out var site))
                return -1;

            var slots = _slots ??= new List<Slot>(4);
            slots.Add(new Slot { Source = node, Site = site.AtInstruction(instructionIndex) });
            return slots.Count - 1;
        }

        /// <summary>
        /// Completes a reserved slot with the normalised node returned by lowering's <c>Update</c>:
        /// when the node instance changed, the descriptor is re-extracted from the normalised node
        /// (corrected collection expression and lookup partition key), or the slot is deactivated
        /// when the normalised node is no longer a value site. An unchanged instance keeps the
        /// tentative description without re-classifying.
        /// </summary>
        internal void Complete(int slot, Expression normalizedNode)
        {
            var slots = _slots;
            if (slots is null || (uint)slot >= (uint)slots.Count)
                return;

            var entry = slots[slot];
            if (ReferenceEquals(entry.Source, normalizedNode))
                return;

            entry.Source = normalizedNode;
            entry.Site = TryDescribe(normalizedNode, out var site) ? site.AtInstruction(entry.Site.InstructionIndex) : default;
            slots[slot] = entry;
        }

        /// <summary>
        /// Records one already-normalised node (the refresh-walk fallback): the node is final, so
        /// reserving it completes it. Evaluation is deferred to <see cref="Evaluate"/>.
        /// </summary>
        public void Observe(Expression node) => Reserve(node);

        /// <summary>
        /// Snapshots the recorded descriptors in recording order, skipping deactivated slots, or
        /// <c>null</c> when no active site was recorded.
        /// </summary>
        internal ValueSite[]? ToSites()
        {
            var slots = _slots;
            if (slots is null)
                return null;

            var count = 0;
            foreach (var slot in slots)
            {
                if (slot.Site.Collection is not null)
                    count++;
            }

            if (count == 0)
                return null;

            var sites = new ValueSite[count];
            var index = 0;
            foreach (var slot in slots)
            {
                if (slot.Site.Collection is not null)
                    sites[index++] = slot.Site;
            }

            return sites;
        }

        /// <summary>
        /// Throws the pinned unsupported-tuple rejection when <paramref name="sites"/> contains a
        /// tuple value list. Metadata only: no collection is evaluated.
        /// </summary>
        internal static void ThrowIfTupleValueSite(ValueSite[]? sites)
        {
            if (sites is null)
                return;

            foreach (var site in sites)
            {
                if (!site.IsLookup && site.IsTuple)
                    throw new NotSupportedException(SqlServerTupleInNotSupportedMessage);
            }
        }

        /// <summary>
        /// Evaluates the recorded sites for a per-execution refresh and returns the collector holding
        /// the partitions, shape and stability bit. The tuple scan runs before any evaluation when
        /// <paramref name="rejectTupleInValues"/> is set.
        /// </summary>
        internal static ShapeCollector EvaluateSites(QueryCommand command, ValueSite[] sites, bool rejectTupleInValues)
        {
            if (rejectTupleInValues)
                ThrowIfTupleValueSite(sites);
            var collector = new ShapeCollector(command, rejectTupleInValues, collect: true);
            foreach (var site in sites)
                collector.EvaluateSite(site);
            return collector;
        }

        /// <summary>
        /// Runs after recording is finished: first the unsupported-tuple rejection over every
        /// recorded site (before any captured getter runs), then — when collecting — the evaluation
        /// of every site in recording order. In rejection-only mode nothing is evaluated.
        /// </summary>
        internal void Evaluate()
        {
            if (_slots is null)
                return;

            if (_rejectTupleInValues)
            {
                foreach (var slot in _slots)
                {
                    if (slot.Site.Collection is not null && !slot.Site.IsLookup && slot.Site.IsTuple)
                        throw new NotSupportedException(SqlServerTupleInNotSupportedMessage);
                }
            }

            if (!_collect)
                return;

            foreach (var slot in _slots)
            {
                if (slot.Site.Collection is not null)
                    EvaluateSite(slot.Site);
            }
        }

        private static bool TryDescribe(Expression node, out ValueSite site)
        {
            // The former observer order on one node: the value-list handling first, then the lookup
            // handling. (The two recognizers are disjoint by method name/index shape, so at most one
            // descriptor is produced per node.)
            switch (node)
            {
                case MethodCallExpression call:
                    return TryDescribeValueList(call, out site) || TryDescribeLookup(call, out site);

                case IndexExpression index:
                    return TryDescribeLookup(index, out site);

                case BinaryExpression binary when binary.NodeType == ExpressionType.ArrayIndex:
                    return TryDescribeLookup(binary, out site);

                default:
                    site = default;
                    return false;
            }
        }

        private static bool TryDescribeValueList(MethodCallExpression node, out ValueSite site)
        {
            site = default;
            if (!TryGetArguments(node, out _, out var valuesExp, out var elementType, out _))
                return false;

            site = new ValueSite(
                isLookup: false,
                node: null,
                collection: valuesExp,
                elementType: elementType,
                isTuple: TypeFacts.IsTupleFamily(elementType));
            return true;
        }

        // A captured collection indexed by a query expression (dict[column]) is rendered as a CASE whose
        // branch count depends on the collection, so its entry count has to travel in the plan key
        // exactly like an in-list length. Only a query-dependent key needs this: a constant key is
        // folded to a parameter and its shape is already in the expression tree.
        private static bool TryDescribeLookup(Expression node, out ValueSite site)
        {
            site = default;
            if (!DictionaryLookup.TryGetLookup(node, out var collectionExp, out var keyExp)
                || !keyExp.Has<ParameterExpression>())
                return false;

            site = new ValueSite(
                isLookup: true,
                node: node,
                collection: collectionExp,
                elementType: null,
                isTuple: false);
            return true;
        }

        private void EvaluateSite(in ValueSite site)
        {
            if (site.IsLookup)
            {
                if (!IsStableValueExpression(site.Collection))
                    AllValuesStable = false;

                var entries = DictionaryLookup.Evaluate(site.Collection, _command);
                if (site.Node is { } lookupNode)
                {
                    _command.LookupPartitions ??= new Dictionary<Expression, List<LookupEntry>>(ReferenceEqualityComparer.Instance);
                    _command.LookupPartitions[lookupNode] = entries;
                }

                var tokens = Tokens ??= [];
                tokens.Add((int)ShapeKind.Lookup);
                tokens.Add(entries.Count);
                return;
            }

            if (!IsStableValueExpression(site.Collection))
                AllValuesStable = false;

            var partition = EvaluatePartition(site.Collection, _command, site.ElementType);
            Partitions ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);
            Partitions[site.Collection] = partition;

            // A tuple value list is shaped by its arity, row count and per-cell null layout (never by
            // the runtime values), so two collections that produce the same SQL share a plan while a
            // changed null layout re-keys it.
            var valueTokens = Tokens ??= [];
            if (partition.Tuple is { } tuple)
            {
                valueTokens.Add((int)ShapeKind.Tuple);
                valueTokens.Add(tuple.Arity);
                valueTokens.Add(tuple.Rows.Count);
                for (var r = 0; r < tuple.Rows.Count; r++)
                {
                    var row = tuple.Rows[r];
                    for (var c = 0; c < row.Length; c++)
                        valueTokens.Add(row[c] is null ? 1 : 0);
                }
            }
            else
            {
                valueTokens.Add((int)ShapeKind.Scalar);
                valueTokens.Add(partition.NonNull.Count);
                valueTokens.Add(partition.HasNull ? 1 : 0);
            }
        }
    }

    /// <summary>
    /// The fallback refresh scan for commands without recorded value sites: feeds every node of an
    /// already-prepared condition to a <see cref="ShapeCollector"/> in expression-visitor pre-order
    /// (recording only; <see cref="ShapeCollector.Evaluate"/> runs at <see cref="Finish"/>).
    /// </summary>
    private sealed class ShapeVisitor(QueryCommand command) : ExpressionVisitor
    {
        private readonly ShapeCollector _collector = new(command);

        public Dictionary<Expression, InValuesPartition>? Partitions => _collector.Partitions;
        public bool AllValuesStable => _collector.AllValuesStable;
        public List<int>? Tokens => _collector.Tokens;

        /// <summary>Deferred-evaluates every recorded site in recording (pre-order) sequence.</summary>
        public void Finish() => _collector.Evaluate();

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            _collector.Observe(node);
            return base.VisitMethodCall(node);
        }

        protected override Expression VisitIndex(IndexExpression node)
        {
            _collector.Observe(node);
            return base.VisitIndex(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            _collector.Observe(node);
            return base.VisitBinary(node);
        }
    }

    private static bool TryGetEnumerableElementType(Type type, out Type elementType)
    {
        if (type.IsArray)
        {
            elementType = type.GetElementType()!;
            return true;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            elementType = type.GetGenericArguments()[0];
            return true;
        }

        foreach (var interfaceType in type.GetInterfaces())
        {
            if (interfaceType.IsGenericType && interfaceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                elementType = interfaceType.GetGenericArguments()[0];
                return true;
            }
        }

        elementType = null!;
        return false;
    }

    private static Expression UnwrapSpanConversion(Expression expression)
    {
        // MemoryExtensions.Contains takes a ReadOnlySpan<T>, so an array argument is wrapped in a
        // Convert or an op_Implicit call; the underlying collection is what has to be materialised.
        return expression switch
        {
            UnaryExpression { NodeType: ExpressionType.Convert } unary => unary.Operand,
            MethodCallExpression { Method.Name: "op_Implicit", Arguments.Count: 1 } opImplicit => opImplicit.Arguments[0],
            _ => expression
        };
    }
}
