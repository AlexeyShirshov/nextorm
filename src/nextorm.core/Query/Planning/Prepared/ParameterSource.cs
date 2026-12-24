using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// The closure-free description of one invocation value that does not come from a plain captured
/// member: a folded expression, a static or constant collection, a provider membership operand, a
/// range bound or a raw-source parameter. It records the capture slots the value depends on and keeps
/// the value expression with every closure constant replaced by a slot read, so a cache hit evaluates
/// the current value from the probe's live handles without retaining the miss closure and without
/// re-rendering the statement.
/// </summary>
/// <remarks>
/// The reader expression and its slot list are built once on the miss. Compilation is deferred to the
/// first hit, so a cold miss never pays for a compiled delegate. A source with no slots (a static
/// member or a constant collection) re-evaluates the expression on every hit and therefore observes a
/// mutation exactly as the former parameter re-render did. A raw-source parameter bag is an external
/// value: the reader walks the fresh command to the same raw source instead of capturing the miss bag.
/// </remarks>
internal sealed class ParameterSource
{
    /// <summary>Resolves an external value from the command the invocation executes on.</summary>
    internal delegate bool CommandValueReader(QueryCommand command, out object? value);

    private static readonly object?[] NoHandles = [];

    private readonly LambdaExpression? _reader;
    private readonly CommandValueReader? _commandReader;
    private readonly Func<object?, object?>? _transform;
    private Func<object?[], object?>? _compiled;
    private static readonly ConcurrentDictionary<(Type Type, string Name), PropertyInfo?> RawBagProperties = new();

    private ParameterSource(
        ShapeCapture[] slots,
        LambdaExpression? reader,
        CommandValueReader? commandReader,
        Func<object?, object?>? transform)
    {
        Slots = slots;
        _reader = reader;
        _commandReader = commandReader;
        _transform = transform;
    }

    /// <summary>The capture slots the reader consumes, in the order the compiled reader expects them.</summary>
    internal ShapeCapture[] Slots { get; }

    /// <summary>
    /// The site component of the #556 round-4 evaluated-partition key: <c>null</c> for sources
    /// without a closure-free reader (external command readers keep the evaluation path), the
    /// empty string for a plain captured member chain (one site identity per slot, as before),
    /// and otherwise the rewritten reader's own text plus the transform name. Two computations
    /// over the same ordered slots (for example <c>a.List.Concat(b.List)</c> versus
    /// <c>a.List.Union(b.List)</c>) rewrite to different reader bodies, so their shape-evaluated
    /// partitions stay distinguishable at bind; identical computations keep one key and remain
    /// ambiguous by the caller's rule.
    /// </summary>
    internal string? ReaderSiteKey
    {
        get
        {
            if (_reader is null || _commandReader is not null)
                return null;

            var transform = _transform?.Method.ToString() ?? "";
            return IsPlainMemberChain(_reader.Body)
                ? transform.Length == 0 ? "" : "|" + transform
                : _reader + "|" + transform;
        }
    }

    private static bool IsPlainMemberChain(Expression? expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert } convert)
            expression = convert.Operand;

        while (expression is MemberExpression member)
        {
            if (member.Expression is null)
                return true;
            expression = member.Expression;
        }

        return expression is BinaryExpression { NodeType: ExpressionType.ArrayIndex, Left: ParameterExpression };
    }

    /// <summary>
    /// Builds the source of <paramref name="expression"/>, or returns <see langword="null"/> when the
    /// expression cannot be made closure-free (an unsupported node, a query command reference or a
    /// lambda parameter other than the value itself).
    /// </summary>
    /// <param name="expression">The value expression the miss-time render evaluated.</param>
    /// <param name="transform">
    /// An optional post-read projection fixed for the value type (for example a range bound accessor).
    /// It must not close over the invocation.
    /// </param>
    internal static ParameterSource? TryCreate(Expression expression, Func<object?, object?>? transform = null)
    {
        try
        {
            var handles = Expression.Parameter(typeof(object?[]), "handles");
            var rewriter = new ClosureRewriter(handles);
            var body = rewriter.Visit(expression);
            if (body is null || rewriter.Unresolved)
                return null;

            var value = new ParameterParameterVisitor(handles);
            value.Visit(body);
            if (value.HasParameter)
                return null;

            var reader = Expression.Lambda<Func<object?[], object?>>(
                Expression.Convert(body, typeof(object)), handles);
            return new ParameterSource(rewriter.Slots.ToArray(), reader, commandReader: null, transform);
        }
        catch (Exception)
        {
            // A shape the expression compiler cannot rewrite is not provable; such a parameter keeps
            // the direct render and its plan is not published for the binder.
            return null;
        }
    }

    /// <summary>
    /// Builds the source of one capture slot from its descriptor alone (issue #542 RES): the reader
    /// walks the descriptor path from the invocation handle at index 0 (closure slots), or evaluates
    /// the static member chain directly (static slots, no slot consumed). Returns <see langword="null"/>
    /// when the descriptor cannot be turned into a reader.
    /// </summary>
    internal static ParameterSource? FromCaptureSlot(ShapeCapture capture, bool isStatic)
    {
        try
        {
            var handles = Expression.Parameter(typeof(object?[]), "handles");
            Expression expression;
            var start = 0;
            if (isStatic)
            {
                if (capture.Path.Length == 0)
                    return null;

                expression = MemberAccess(null, capture.Path[0]);
                start = 1;
            }
            else
            {
                expression = Expression.Convert(
                    Expression.ArrayIndex(handles, Expression.Constant(0)), capture.ClosureType);
            }

            for (var i = start; i < capture.Path.Length; i++)
                expression = MemberAccess(expression, capture.Path[i]);

            var reader = Expression.Lambda<Func<object?[], object?>>(
                Expression.Convert(expression, typeof(object)), handles);
            return new ParameterSource(isStatic ? [] : [capture], reader, commandReader: null, transform: null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Expression MemberAccess(Expression? root, MemberInfo member)
        => member is PropertyInfo property
            ? Expression.Property(root, property)
            : Expression.Field(root, (FieldInfo)member);

    /// <summary>
    /// Builds the source of an inline <c>byte[]</c> argument whose elements are compile-time byte
    /// literals or captured byte values: the reader composes the current bytes from the live handle
    /// slots so a cached plan refreshes the parameter without re-rendering the statement.
    /// </summary>
    internal static ParameterSource FromByteArrayElements(IReadOnlyList<ShapeCapture?> captures, IReadOnlyList<byte> literals)
    {
        if (captures.Count != literals.Count)
            throw new ArgumentException("Capture and literal element counts must match.", nameof(captures));

        var handles = Expression.Parameter(typeof(object?[]), "handles");
        var slots = new List<ShapeCapture>();
        var elements = new Expression[captures.Count];
        for (var i = 0; i < captures.Count; i++)
        {
            if (captures[i] is { } capture)
            {
                var slot = slots.Count;
                slots.Add(capture);
                Expression value = Expression.Convert(
                    Expression.ArrayIndex(handles, Expression.Constant(slot)), capture.ClosureType);
                foreach (var member in capture.Path)
                    value = Expression.MakeMemberAccess(value, member);
                elements[i] = Expression.Convert(value, typeof(byte));
            }
            else
            {
                elements[i] = Expression.Constant(literals[i], typeof(byte));
            }
        }

        var array = Expression.NewArrayInit(typeof(byte), elements);
        var reader = Expression.Lambda<Func<object?[], object?>>(
            Expression.Convert(array, typeof(object)), handles);
        return new ParameterSource([.. slots], reader, commandReader: null, transform: null);
    }

    /// <summary>Wraps one captured member chain as a source that reads its single live handle.</summary>
    internal static ParameterSource FromCapture(ShapeCapture capture)
    {
        var handles = Expression.Parameter(typeof(object?[]), "handles");
        Expression value = Expression.Convert(
            Expression.ArrayIndex(handles, Expression.Constant(0)), capture.ClosureType);
        foreach (var member in capture.Path)
            value = Expression.MakeMemberAccess(value, member);

        var reader = Expression.Lambda<Func<object?[], object?>>(
            Expression.Convert(value, typeof(object)), handles);
        return new([capture], reader, commandReader: null, transform: null);
    }

    /// <summary>
    /// Builds the source of a parameter bag owned by a raw SQL source. The reader finds the same raw
    /// source on the fresh command (the plan key identifies a raw fragment by its SQL text) and reads
    /// the named public property; the miss bag itself is never retained.
    /// </summary>
    internal static ParameterSource ForRawSourceParameter(string sql, string propertyName)
        => new(
            [],
            reader: null,
            (QueryCommand command, out object? value) => TryReadRawSourceParameter(command, sql, propertyName, out value),
            transform: null);

    /// <summary>Adds a fixed post-read projection without capturing any invocation state.</summary>
    internal ParameterSource WithTransform(Func<object?, object?> transform)
        => new(Slots, _reader, _commandReader, transform);

    /// <summary>
    /// Evaluates the current value from the live handles (and, for an external source, the executing
    /// command). Returns <see langword="false"/> when an external source cannot be resolved.
    /// </summary>
    internal bool TryEvaluate(QueryCommand? command, object?[]? handles, out object? value)
    {
        if (_commandReader is not null)
        {
            if (command is null)
            {
                value = null;
                return false;
            }

            if (!_commandReader(command, out value))
                return false;
        }
        else
        {
            var compiled = _compiled;
            if (compiled is null)
            {
                // The reader is compiled once; a zero-slot form compiles the rewritten expression so a
                // static/constant read stays cheap.
                compiled = _reader?.Compile() as Func<object?[], object?>;
                if (compiled is null)
                {
                    value = null;
                    return false;
                }

                Volatile.Write(ref _compiled, compiled);
            }

            try
            {
                value = compiled(handles ?? NoHandles);
            }
            catch (Exception)
            {
                // A value expression that throws on the hit would have thrown on the miss as well;
                // rejecting the hit lets the planner build an execution-local command instead of
                // binding a stale value.
                value = null;
                return false;
            }
        }

        if (_transform is { } transform)
            value = transform(value);

        return true;
    }

    private static bool TryReadRawSourceParameter(
        QueryCommand command, string sql, string propertyName, out object? value)
    {
        value = null;
        var raw = FindRawSource(command, sql, propertyName);
        if (raw?.Parameters is not { } parameters)
            return false;

        var property = RawBagProperties.GetOrAdd(
            (parameters.GetType(), propertyName),
            static key => key.Type.GetProperty(key.Name, BindingFlags.Public | BindingFlags.Instance));
        if (property is null || !property.CanRead || property.GetIndexParameters().Length != 0)
            return false;

        value = property.GetValue(parameters);
        return true;
    }

    // The plan key identifies a raw fragment by its SQL text, so the fresh command carries the same
    // text with its own bag. The root FROM is the common case and is checked without allocating; only
    // a nested raw source pays for the graph walk.
    private static RawSqlSourceExpression? FindRawSource(QueryCommand command, string sql, string propertyName)
    {
        if (command.From?.RawSqlSource is { } root && Matches(root, sql, propertyName))
            return root;

        HashSet<QueryCommand>? visited = null;
        return Find(command, sql, propertyName, ref visited);

        static RawSqlSourceExpression? Find(
            QueryCommand command, string sql, string propertyName, ref HashSet<QueryCommand>? visited)
        {
            visited ??= new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance);
            if (!visited.Add(command))
                return null;

            if (command.From?.RawSqlSource is { } own && Matches(own, sql, propertyName))
                return own;

            foreach (var join in command.Joins ?? [])
            {
                if (join.From?.RawSqlSource is { } joined && Matches(joined, sql, propertyName))
                    return joined;
                if (join.From?.SubQuery is { } joinSub
                    && Find(joinSub, sql, propertyName, ref visited) is { } nestedJoin)
                    return nestedJoin;
            }

            if (command.From?.SubQuery is { } subQuery
                && Find(subQuery, sql, propertyName, ref visited) is { } nested)
                return nested;

            if (command.ReferencedQueries is { Count: > 0 } referenced)
            {
                for (var i = 0; i < referenced.Count; i++)
                {
                    if (Find(referenced[i], sql, propertyName, ref visited) is { } referencedSource)
                        return referencedSource;
                }
            }

            if (command.Ctes is { Count: > 0 } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                {
                    if (Find(ctes[i].Query, sql, propertyName, ref visited) is { } cteSource)
                        return cteSource;
                }
            }

            if (command.UnionQuery is { } union
                && Find(union, sql, propertyName, ref visited) is { } unionSource)
                return unionSource;

            return null;
        }

        static bool Matches(RawSqlSourceExpression source, string sql, string propertyName)
            => source.Parameters is not null
                && string.Equals(source.Sql, sql, StringComparison.Ordinal)
                && source.Parameters.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance) is not null;
    }

    // Replaces every member chain rooted at a constant closure with a handle read, recording the same
    // capture slot the prepared-shape walk records for that chain.
    private sealed class ClosureRewriter(ParameterExpression handles) : ExpressionVisitor
    {
        internal List<ShapeCapture> Slots { get; } = new(2);

        internal bool Unresolved { get; private set; }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression is not null
                && ValueListBinding.TryCreateCapture(node) is { } capture)
            {
                var index = Slots.FindIndex(existing =>
                    existing.ClosureType == capture.ClosureType && SamePath(existing.Path, capture.Path));
                if (index < 0)
                {
                    index = Slots.Count;
                    Slots.Add(capture);
                }

                Expression value = Expression.Convert(
                    Expression.ArrayIndex(handles, Expression.Constant(index)), capture.ClosureType);
                foreach (var member in capture.Path)
                    value = Expression.MakeMemberAccess(value, member);

                return Expression.Convert(value, node.Type);
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is QueryCommand)
                Unresolved = true;
            return base.VisitConstant(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node.Type == typeof(QueryCommand))
                Unresolved = true;
            return base.VisitParameter(node);
        }
    }

    // A value expression that still depends on a lambda parameter cannot be re-evaluated from a handle.
    private sealed class ParameterParameterVisitor(ParameterExpression handles) : ExpressionVisitor
    {
        internal bool HasParameter { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (!ReferenceEquals(node, handles))
                HasParameter = true;
            return node;
        }
    }

    private static bool SamePath(MemberInfo[] left, MemberInfo[] right)
    {
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (!ReferenceEquals(left[i], right[i]))
                return false;
        }

        return true;
    }
}
