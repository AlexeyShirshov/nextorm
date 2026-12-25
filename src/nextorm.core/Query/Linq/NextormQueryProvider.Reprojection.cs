using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static EntityBuilder<T> DerivePreservingOrder<T>(QueryCommand<T> input, out Sorting[]? outputSorting)
        => TryDerivePreservingOrder(input, out outputSorting) ?? throw MissingDerivedSortKey();

    private static EntityBuilder<T>? TryDerivePreservingOrder<T>(QueryCommand<T> input, out Sorting[]? outputSorting)
    {
        var context = input.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        outputSorting = null;
        // The in-memory derived enumerator consumes its input in sequence order. SQL must order
        // the outer SELECT explicitly, even if the inner ordering already selected a page.
        if (context is InMemoryDataContext || input.Sorting is not { Length: > 0 } sorting)
            return context.From(input);

        outputSorting = TryBindDerivedSorting(input, sorting);
        return outputSorting is null ? null : context.From(WithoutPresentationOrder(input));
    }

    private static Sorting[]? TryBindDerivedSorting<T>(QueryCommand<T> input, Sorting[] sorting)
    {
        var rebound = new Sorting[sorting.Length];
        for (var i = 0; i < sorting.Length; i++)
        {
            var key = FindDerivedSortKey<T>(input.ProjectionExpression, sorting[i]);
            if (key is null)
                return null;

            rebound[i] = new Sorting(key, sorting[i].NullsPosition, sorting[i].Comparison) { Direction = sorting[i].Direction };
        }

        return rebound;
    }

    private static NotSupportedException MissingDerivedSortKey() =>
        new("NextORM LINQ cannot preserve ordering on keys outside the derived result.");

    private static QueryCommand<T> WithoutPresentationOrder<T>(QueryCommand<T> input)
    {
        if (input.DataContext is not InMemoryDataContext && input.Sorting is { Length: > 0 }
            && input.Paging.IsEmpty && input.DistinctOn is null && input.LimitBy is null)
        {
            // An unpaged ORDER BY does not choose rows and SQL Server disallows it in a derived
            // table. Move it to the consumer without changing the original command.
            input = input.Page(0, 0);
            input.SetSorting(null);
        }

        return input;
    }

    private static LambdaExpression? FindDerivedSortKey<T>(LambdaExpression? projection, Sorting sort)
    {
        var key = sort.SortExpression as LambdaExpression;
        // A same-CLR-type key is already over the exposed result only for identity projections,
        // direct projected members, or shapes that are not mapped entities. A mapped projection
        // that rebuilds the same type (x => new Row { Id = -x.Id }) still carries a source key and
        // must go through the projected-column transport below.
        if (key?.Parameters is [{ Type: var type }] && type == typeof(T)
            && (projection is null || projection.Body is ParameterExpression
                || (RawMapperFactory.IsScalarType(typeof(T)) && TypeFacts.UnwrapConvert(key.Body) is ParameterExpression)
                || IsKeyOverProjectedIdentity(projection, key)
                || !IsMappedProjection(projection)))
            return key;

        var row = Expression.Parameter(typeof(T), "row");
        // Remove the boxing used by the ORDER BY API, but keep casts that change the key.
        var expression = key?.Body is UnaryExpression { NodeType: ExpressionType.Convert, Type: var target } box
            && target == typeof(object) ? box.Operand : key?.Body;
        Expression? output = null;
        List<(Expression Input, Expression Output)>? columns = null;
        var shape = projection?.Body;
        if (QueryCommand.TryGetNamedRowPresence(shape, out var nullableRow, out var presence))
        {
            if (SemanticExpressionEqualityComparer.Instance.Equals(presence, expression))
                output = ReadNamedRowPresence(row);
            shape = nullableRow.IfTrue;
        }

        if (output is null && shape is NewExpression constructor
            && (constructor.Members as IReadOnlyList<MemberInfo> ?? GetConstructorProjectionMembers(constructor)) is { } members)
        {
            var ordinal = sort.ColumnIndex is not null && constructor.Arguments.All(arg => RawMapperFactory.IsScalarType(arg.Type))
                ? sort.ColumnIndex : null;
            for (var i = 0; i < members.Count; i++)
            {
                if (ordinal == i + 1 || SemanticExpressionEqualityComparer.Instance.Equals(constructor.Arguments[i], expression)
                    || IsDistinctByCarrierValueMember(constructor.Arguments[i], expression))
                {
                    output = Expression.MakeMemberAccess(row, members[i]);
                    break;
                }

                (columns ??= []).Add((constructor.Arguments[i], Expression.MakeMemberAccess(row, members[i])));
            }
        }
        else if (output is null && shape is MemberInitExpression initializer)
        {
            var ordinal = sort.ColumnIndex is not null && initializer.Bindings.All(static binding =>
                binding is MemberAssignment assignment && RawMapperFactory.IsScalarType(assignment.Expression.Type))
                    ? sort.ColumnIndex : null;
            for (var i = 0; i < initializer.Bindings.Count; i++)
            {
                if (initializer.Bindings[i] is not MemberAssignment assignment)
                    continue;

                var member = Expression.MakeMemberAccess(row, assignment.Member);
                if (ordinal == i + 1 || SemanticExpressionEqualityComparer.Instance.Equals(assignment.Expression, expression)
                    || IsDistinctByCarrierValueMember(assignment.Expression, expression))
                {
                    output = member;
                    break;
                }

                (columns ??= []).Add((assignment.Expression, member));
            }
        }
        else if (RawMapperFactory.IsScalarType(typeof(T)))
        {
            var body = projection?.Body;
            if (sort.ColumnIndex == 1
                || (body is not null && SemanticExpressionEqualityComparer.Instance.Equals(body, expression)))
                output = row;
            else if (body is not null)
                columns = [(body, row)];
        }
        else if (IsWholeMappedJoinItem<T>(projection))
        {
            columns = [(projection!.Body, row)];
        }

        if (output is null && columns is not null && key?.Parameters is [var source] && expression is not null)
        {
            // Reuse projected columns in a computed key, but reject any remaining source reads.
            var rebound = new BindProjectedColumns(columns).Visit(expression);
            if (!new UsesParameter(source).Check(rebound))
                output = rebound;
        }

        if (output is null)
            return null;

        return Expression.Lambda<Func<T, object?>>(Expression.Convert(output, typeof(object)), row);
    }

    // A DistinctBy result projection reads each member through the carrier's Value slot
    // (carrier.Value.Member); a sort over the result member binds to that slot's column.
    private static bool IsDistinctByCarrierValueMember(Expression binding, Expression? sortExpression) =>
        sortExpression is MemberExpression { Expression: ParameterExpression } sortMember
        && binding is MemberExpression
        {
            Expression: MemberExpression
            {
                Member.Name: "Value",
                Expression: ParameterExpression carrier
            }
        } bound
        && carrier.Type.IsGenericType
        && carrier.Type.GetGenericTypeDefinition() == typeof(DistinctByCarrier<>)
        && bound.Member.Name == sortMember.Member.Name;

    private static bool IsMappedProjection(LambdaExpression? projection)
        => projection?.Body is NewExpression or MemberInitExpression
            && DataContextCache.Metadata.TryGetValue(projection.Body.Type, out _);

    private static bool IsKeyOverProjectedIdentity(LambdaExpression projection, LambdaExpression key)
    {
        var shape = TypeFacts.UnwrapConvert(projection.Body);
        var bindings = new Dictionary<string, Expression>(StringComparer.Ordinal);
        if (shape is NewExpression { Members: { } members } constructor)
        {
            for (var i = 0; i < members.Count && i < constructor.Arguments.Count; i++)
                bindings[members[i].Name] = constructor.Arguments[i];
        }
        else if (shape is MemberInitExpression initializer)
        {
            foreach (var binding in initializer.Bindings)
                if (binding is MemberAssignment assignment)
                    bindings[assignment.Member.Name] = assignment.Expression;
        }
        else
        {
            return false;
        }

        var reader = new ProjectedKeyMemberReader(key.Parameters[0], bindings);
        reader.Visit(key.Body);
        return reader.SawMember && reader.AllMembersDirect;
    }

    private sealed class ProjectedKeyMemberReader(
        ParameterExpression source, Dictionary<string, Expression> bindings) : ExpressionVisitor
    {
        internal bool SawMember;
        internal bool AllMembersDirect = true;

        protected override Expression VisitMember(MemberExpression node)
        {
            if (ReferenceEquals(node.Expression, source))
            {
                SawMember = true;
                if (!bindings.TryGetValue(node.Member.Name, out var bound)
                    || TypeFacts.UnwrapConvert(bound) is not ParameterExpression)
                {
                    AllMembersDirect = false;
                }
            }

            return base.VisitMember(node);
        }
    }

    private sealed class BindProjectedColumns(List<(Expression Input, Expression Output)> columns) : ExpressionVisitor
    {
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is not null)
            {
                foreach (var (input, output) in columns)
                {
                    if (node.NodeType == input.NodeType && node.Type == input.Type
                        && SemanticExpressionEqualityComparer.Instance.Equals(node, input))
                        return output;
                }
            }

            return base.Visit(node);
        }
    }

    private static QueryCommand<TResult> ReadDerived<TResult>(
        EntityBuilder<TResult> source, QueryCommand<TResult> input)
    {
        if (RawMapperFactory.IsScalarType(typeof(TResult)) || input.ProjectionExpression is null
            || input.ProjectionExpression.Body is ParameterExpression
            || IsWholeMappedJoinItem<TResult>(input.ProjectionExpression))
            return source.ToCommand();

        return source.Select(Reproject<TResult>(input.ProjectionExpression.Body));
    }

    private static bool IsWholeMappedJoinItem<T>(LambdaExpression? projection) =>
        projection?.Body is MemberExpression { Expression: ParameterExpression input } member
        && member.Type == typeof(T)
        && typeof(IProjection).IsAssignableFrom(input.Type)
        && DataContextCache.Metadata.TryGetValue(typeof(T), out var metadata)
        && metadata.Properties.Count > 0;

    private static QueryCommand<TResult> WrapResult<TResult>(QueryCommand<TResult> input)
    {
        var context = input.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return ReadDerived(context.From(input), input);
    }

    private static QueryCommand<TResult>? TryWrapOrderedPage<TResult>(QueryCommand<TResult> input)
    {
        var sorting = input.Sorting is { Length: > 0 } keys ? TryBindDerivedSorting(input, keys) : [];
        if (sorting is null)
            return null;

        var result = WrapResult(WithoutPresentationOrder(input));
        if (sorting.Length > 0)
            result.SetSorting(sorting);

        return result;
    }

    private static (MethodCallExpression Select, LambdaExpression Projection, Expression Source)? FindInlineProjection(
        Expression expression)
    {
        var windows = new Stack<MethodCallExpression>();
        while (expression is MethodCallExpression window
            && (IsOperator(window, SkipDefinition) || IsOperator(window, TakeDefinition)
                || IsOperator(window, TakeRangeDefinition)))
        {
            windows.Push(window);
            expression = window.Arguments[0];
        }

        if (expression is not MethodCallExpression select || !IsOperator(select, SelectDefinition)
            || select.Arguments[1] is not UnaryExpression { Operand: LambdaExpression projection }
            || !CanInlineFilteredProjection(projection.Body))
            return null;

        var rowType = projection.Parameters[0].Type;
        Expression input = select.Arguments[0];
        // Moving a simple projection past a positional window leaves the selected rows unchanged.
        foreach (var window in windows)
            input = Expression.Call(window.Method.GetGenericMethodDefinition().MakeGenericMethod(rowType), input, window.Arguments[1]);

        return (select, projection, input);
    }

    // Constructor projections without a member list (KeyValuePair<,>, positional records) name their
    // outputs through the constructor parameters matching the readable properties.
    private static MemberInfo[]? GetConstructorProjectionMembers(NewExpression constructor)
    {
        if (constructor.Constructor is null)
            return null;

        var parameters = constructor.Constructor.GetParameters();
        if (parameters.Length == 0 || parameters.Length != constructor.Arguments.Count)
            return null;

        var members = new MemberInfo[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var member = constructor.Type.GetProperty(parameters[i].Name!,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) as MemberInfo
                ?? constructor.Type.GetField(parameters[i].Name!,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (member is null)
                return null;

            members[i] = member;
        }

        return members;
    }

    private static QueryCommand<TResult> ExportEmpty<TResult>(QueryCommand<TResult> input)
    {
        // Filter the complete result, not its inputs: an aggregate can produce a row from no inputs.
        var source = input.Page(0, 0);
        source.Paging = default;
        source.SetSorting(null);
        var context = source.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return ReadDerived(context.From(source).Where(static _ => false), source);
    }

    private static Expression<Func<TResult, TResult>> Reproject<TResult>(Expression original)
    {
        var row = Expression.Parameter(typeof(TResult), "row");
        var nullable = QueryCommand.TryGetNamedRowPresence(original, out var nullableRow, out _);
        if (nullable)
            original = nullableRow!.IfTrue;

        Expression projection;
        if (original is NewExpression { Members: not null } constructor)
        {
            projection = constructor.Update(constructor.Members.Select(member => Expression.MakeMemberAccess(row, member)));
        }
        else if (original is NewExpression plain && GetConstructorProjectionMembers(plain) is { } plainMembers)
        {
            projection = plain.Update(plainMembers.Select(member => Expression.MakeMemberAccess(row, member)));
        }
        else if (original is MemberInitExpression initializer && initializer.NewExpression.Arguments.Count == 0
            && initializer.Bindings.All(static binding => binding is MemberAssignment))
        {
            projection = initializer.Update(initializer.NewExpression,
                initializer.Bindings.Select(binding => Expression.Bind(binding.Member, Expression.MakeMemberAccess(row, binding.Member))));
        }
        else
        {
            throw new NotSupportedException("NextORM LINQ requires named output columns to reproject a derived source.");
        }

        if (nullable)
            projection = Expression.Condition(NamedRowIsPresent(ReadNamedRowPresence(row)), projection,
                Expression.Constant(null, typeof(TResult)));

        return Expression.Lambda<Func<TResult, TResult>>(projection, row);
    }
}
