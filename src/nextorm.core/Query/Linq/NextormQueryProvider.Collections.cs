using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo SelectManyDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.SelectMany(rows, row => Array.Empty<TEntity>()))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo SelectManyResultDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.SelectMany(rows, row => Array.Empty<TEntity>(), (left, right) => right))).Body)
        .Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupJoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.GroupJoin(rows, rows, left => left, right => right, (left, group) => left))).Body)
        .Method.GetGenericMethodDefinition();
    private static readonly MethodInfo DefaultIfEmptyDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity?>>>)
            (rows => Queryable.DefaultIfEmpty(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo DefaultIfEmptyValueDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, TEntity, IQueryable<TEntity>>>)
            ((rows, value) => Queryable.DefaultIfEmpty(rows, value))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo EnumerableDefaultIfEmptyDefinition =
        ((MethodCallExpression)((Expression<Func<IEnumerable<TEntity>, IEnumerable<TEntity?>>>)
            (rows => Enumerable.DefaultIfEmpty(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo EnumerableDefaultIfEmptyValueDefinition =
        ((MethodCallExpression)((Expression<Func<IEnumerable<TEntity>, TEntity, IEnumerable<TEntity>>>)
            ((rows, value) => Enumerable.DefaultIfEmpty(rows, value))).Body).Method.GetGenericMethodDefinition();

    private static bool IsCollectionOperator(MethodCallExpression call) =>
        IsOperator(call, SelectManyDefinition) || IsOperator(call, SelectManyResultDefinition)
        || IsOperator(call, GroupJoinDefinition);

    private static bool IsStandaloneDefaultIfEmpty(MethodCallExpression call) =>
        IsOperator(call, DefaultIfEmptyDefinition) || IsOperator(call, DefaultIfEmptyValueDefinition);

    private QueryCommand<TResult> TranslateDefaultIfEmpty<TResult>(MethodCallExpression call)
    {
        var input = TranslateCommandSource<TResult>(call.Arguments[0], out var isEmpty);
        if (input.DataContext is not { } context || context is InMemoryDataContext)
            throw new NotSupportedException("NextORM LINQ DefaultIfEmpty requires a SQL source.");

        TResult fallback = default!;
        if (call.Arguments.Count == 2)
        {
            if (call.Arguments[1] is not ConstantExpression literal)
                throw UnsupportedShape();

            if (literal.Value is not null)
                fallback = (TResult)literal.Value;
        }

        if (isEmpty)
            input = ExportEmpty(input);

        var source = DerivePreservingOrder(input, out var sorting);
        var seed = context.FromSql("select 1 as nextorm_seed");
        if (!RawMapperFactory.IsScalarType(typeof(TResult)))
        {
        if (fallback is not null)
        {
            var rowSource = source.Select(BuildDefaultRowProjection(input));
            return TranslateExplicitRowDefault(rowSource, seed, sorting, fallback);
        }

            if (!typeof(TResult).IsValueType && input.ProjectionExpression?.Body is
                NewExpression { Members.Count: > 0 } or MemberInitExpression { Bindings.Count: > 0 })
            {
                var shape = BuildDefaultRowProjection(input);
                return ProjectNamedDefaultedCollection(seed, outerSorting: null, source, static _ => true,
                    Expression.Parameter(typeof(TableAlias)), shape, static (_, row) => row,
                    sorting ?? [], fallback: null, Expression.Constant(source));
            }

            // Whole-entity join materialization treats an all-NULL row as missing. A
            // non-nullable mapped key ensures a real row cannot look like that padding.
            if (typeof(TResult).IsValueType || !HasMappedEntityKey<TResult>())
                throw new NotSupportedException(
                    "NextORM LINQ DefaultIfEmpty with a null row default requires a mapped reference entity with a non-nullable key.");

            var entity = ProjectCollectionJoin(seed.LeftJoin(ReadDerived(source, input), static (_, _) => true),
                static (_, value) => value, null, sorting ?? [], preserveLeft: true);
            entity.NeedsOuterJoinNullSettings = true;
            return entity;
        }

        var marked = source.Select(static value => new DefaultIfEmptyRow<TResult> { Value = value, Present = 1 });
        var result = seed.LeftJoin(marked, static (_, _) => true)
            .Select(row => row.Item2.Present == 1 ? row.Item2.Value : fallback);
        if (sorting is not null)
        {
            // The fallback is the only row when it appears. Sorting by the returned value
            // preserves the order of real rows and lets later operators rebind that key.
            var projection = result.ProjectionExpression!;
            result.SetSorting(sorting.Select(sort =>
            {
                var key = (LambdaExpression)sort.SortExpression!;
                var body = JoinIntoSpecHelpers.ReplaceParameter(key.Body, key.Parameters[0], projection.Body);
                return new Sorting(Expression.Lambda(body, projection.Parameters), sort.NullsPosition, sort.Comparison)
                    { Direction = sort.Direction };
            }).ToArray());
        }

        return result;
    }

    private static Expression<Func<TResult, TResult>> BuildDefaultRowProjection<TResult>(QueryCommand<TResult> input)
    {
        if (input.ProjectionExpression?.Body is
            NewExpression { Members.Count: > 0 } or MemberInitExpression { Bindings.Count: > 0 })
            return Reproject<TResult>(input.ProjectionExpression.Body);

        if ((input.ProjectionExpression?.Body is null or ParameterExpression
                || IsWholeMappedJoinItem<TResult>(input.ProjectionExpression))
            && typeof(TResult).GetConstructor(Type.EmptyTypes) is { } constructor
            && DataContextCache.Metadata.TryGetValue(typeof(TResult), out var metadata)
            && metadata.Properties.Count > 0)
        {
            var row = Expression.Parameter(typeof(TResult), "row");
            var bindings = new List<MemberBinding>(metadata.Properties.Count);
            foreach (var column in metadata.Properties)
            {
                var property = column.PropertyInfo;
                if (property.SetMethod is not { IsPublic: true } || !RawMapperFactory.IsScalarType(property.PropertyType)
                    || column.Converter is not null || column.DurationUnit is not null || column.RangeColumns is not null
                    || column.IsDynamicColumnsStore)
                    break;

                bindings.Add(Expression.Bind(property, Expression.Property(row, property)));
            }

            if (bindings.Count == metadata.Properties.Count)
            {
                var projection = Expression.MemberInit(Expression.New(constructor), bindings);
                return Expression.Lambda<Func<TResult, TResult>>(projection, row);
            }
        }

        throw new NotSupportedException(
            "NextORM LINQ DefaultIfEmpty requires a flat named projection or a mapped entity with a public parameterless constructor and writable, directly mapped scalar properties.");
    }

    private static QueryCommand<TResult> TranslateExplicitRowDefault<TResult>(
        QueryCommand<TResult> marked, EntityBuilder<TableAlias> seed,
        Sorting[]? sorting, TResult fallback)
    {
        const string presenceName = "__nextorm_default_present";
        var projection = marked.ProjectionExpression!;
        var row = projection.Parameters[0];
        Expression<Func<TResult, bool>> present = value => SqlFunctions.Column<int?>(value!, presenceName) == 1;
        var isPresent = JoinIntoSpecHelpers.ReplaceParameter(present.Body, present.Parameters[0], row);
        Expression<Func<TResult>> defaultValue = () => fallback;
        var selector = new BindNamedDefault(row, isPresent, defaultValue.Body, useOutputNames: false).Visit(projection.Body);
        var result = Expression.Lambda<Func<TableAlias, TResult, TResult>>(
            selector, Expression.Parameter(typeof(TableAlias), "seed"), row);

        // Test the presence marker instead of the projected values. An existing row may
        // have NULL in every column, including the columns used for ordering.
        marked.DerivedOutputColumn = (presenceName, Expression.Constant(1));
        var joined = ProjectJoin(seed.LeftJoin(marked, static (_, _) => true), result, JoinType.Left);
        if (sorting is null)
            return joined;

        var ordered = WrapResult(joined);
        ordered.SetSorting(sorting);
        return ordered;
    }

    private sealed class BindNamedDefault(ParameterExpression row, Expression isPresent, Expression? fallback, bool useOutputNames)
        : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != row)
                return base.VisitMember(node);

            if (!RawMapperFactory.IsScalarType(node.Type))
                throw new NotSupportedException("NextORM LINQ DefaultIfEmpty requires scalar members in a named projection.");

            // A marked collection exposes the projection's aliases, which can differ
            // from the physical columns of a mapped entity with the same CLR type.
            Expression value = useOutputNames
                ? Expression.Call(typeof(SqlFunctions), nameof(SqlFunctions.Column), [node.Type],
                    Expression.Convert(row, typeof(object)), Expression.Constant(node.Member.Name))
                : node;
            if (fallback is null)
                return value;

            var defaultMember = fallback is NewExpression { Members: not null } or MemberInitExpression
                ? new BindProjectionMembers(row, fallback).Visit(node)
                : Expression.MakeMemberAccess(fallback, node.Member);
            return Expression.Condition(isPresent, value, defaultMember);
        }
    }

    private static bool IsNullRowDefault(Expression? expression) =>
        expression is null || TypeFacts.UnwrapConvert(expression) is ConstantExpression { Value: null } or DefaultExpression;

    private static MethodCallExpression ReadNamedRowPresence(Expression row) =>
        Expression.Call(typeof(SqlFunctions), nameof(SqlFunctions.Column), [typeof(long?)],
            Expression.Convert(row, typeof(object)), Expression.Constant(QueryCommand.NamedRowPresenceColumn));

    private static BinaryExpression NamedRowIsPresent(Expression marker) =>
        Expression.NotEqual(marker, Expression.Constant(null, typeof(long?)));

    private static Expression<TDelegate> BindNamedRowNullTests<TDelegate>(Expression<TDelegate> selector, QueryCommand input)
    {
        if (!QueryCommand.TryGetNamedRowPresence(input.ProjectionExpression?.Body, out _, out _))
            return selector;

        var row = selector.Parameters[0];
        var body = new BindCollectionNullTests(row, NamedRowIsPresent(ReadNamedRowPresence(row))).Visit(selector.Body);
        return selector.Update(body, selector.Parameters);
    }

    private sealed class BindCollectionNullTests(ParameterExpression row, Expression present) : ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.Method is null && node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                && ((TypeFacts.UnwrapConvert(node.Left) == row && IsNullRowDefault(node.Right))
                    || (TypeFacts.UnwrapConvert(node.Right) == row && IsNullRowDefault(node.Left))))
                return node.NodeType == ExpressionType.Equal ? Expression.Not(present) : present;

            return base.VisitBinary(node);
        }
    }

    private static bool HasMappedEntityKey<T>() =>
        DataContextCache.Metadata.TryGetValue(typeof(T), out var metadata)
        && metadata.Properties.Any(static property =>
            property.IsKey && property.PropertyInfo.PropertyType is { IsValueType: true } type
            && Nullable.GetUnderlyingType(type) is null);

    private sealed class DefaultIfEmptyRow<T>
    {
        public T Value { get; init; } = default!;
        public int Present { get; init; }
    }

    private bool IsSqlGroupJoinCarrier(MethodCallExpression call) =>
        _source.DataProvider is not InMemoryDataContext && IsOperator(call, GroupJoinDefinition)
        && call.Arguments[4] is UnaryExpression { Operand: LambdaExpression selector }
        && selector.Body is NewExpression { Members: not null } projection
        && projection.Arguments.Contains(selector.Parameters[1]);

    private QueryCommand<TResult> FlattenSqlGroupJoin<TResult>(MethodCallExpression call, MethodCallExpression groupJoin)
    {
        var groupSelector = (LambdaExpression)((UnaryExpression)groupJoin.Arguments[4]).Operand;
        var collection = (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand;
        var carrier = (NewExpression)groupSelector.Body;
        var carrierBinding = new BindProjectionMembers(collection.Parameters[0], carrier);
        var source = TypeFacts.UnwrapConvert(carrierBinding.Visit(collection.Body));
        var preserveLeft = source is MethodCallExpression defaultIfEmpty && IsOperator(defaultIfEmpty, EnumerableDefaultIfEmptyDefinition);
        if (preserveLeft)
            source = ((MethodCallExpression)source).Arguments[0];

        if (source != groupSelector.Parameters[1])
            throw new NotSupportedException("SQL GroupJoin requires SelectMany over its group or over the group with DefaultIfEmpty().");

        var innerType = groupJoin.Method.GetGenericArguments()[1];
        var result = Expression.Parameter(innerType, "inner");
        Expression body = result;
        if (IsOperator(call, SelectManyResultDefinition))
        {
            var selector = (LambdaExpression)((UnaryExpression)call.Arguments[2]).Operand;
            result = selector.Parameters[1];
            var binder = new BindProjectionMembers(selector.Parameters[0], carrier);
            body = binder.Visit(selector.Body);
            if (binder.UsesCarrier || new UsesParameter(groupSelector.Parameters[1]).Check(body))
                throw new NotSupportedException("SQL GroupJoin cannot return the grouped collection as part of a flattened result.");
        }

        var outer = groupSelector.Parameters[0];
        var selectorType = typeof(Func<,,>).MakeGenericType(outer.Type, innerType, typeof(TResult));
        var join = (preserveLeft ? LeftJoinDefinition : JoinDefinition).MakeGenericMethod(
            outer.Type, innerType, groupJoin.Method.GetGenericArguments()[2], typeof(TResult));
        var flattened = Expression.Call(join, groupJoin.Arguments[0], groupJoin.Arguments[1],
            groupJoin.Arguments[2], groupJoin.Arguments[3], Expression.Quote(Expression.Lambda(selectorType, body, outer, result)));
        return TranslateJoin<TResult>(flattened, out _);
    }

    private sealed class BindProjectionMembers(ParameterExpression parameter, Expression projection) : ExpressionVisitor
    {
        public bool UsesCarrier { get; private set; }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression == parameter)
            {
                if (projection is NewExpression { Members: { } members } constructor
                    && members.IndexOf(node.Member) is var index and >= 0)
                    return constructor.Arguments[index];

                if (projection is MemberInitExpression initializer)
                {
                    foreach (var binding in initializer.Bindings)
                    {
                        if (binding is MemberAssignment assignment && assignment.Member == node.Member)
                            return assignment.Expression;
                    }

                    throw new NotSupportedException("NextORM LINQ cannot inline a member that the projection does not assign.");
                }
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            UsesCarrier |= node == parameter;
            return node;
        }
    }

    private sealed class UsesParameter(ParameterExpression parameter) : ExpressionVisitor
    {
        private bool _found;

        public bool Check(Expression expression)
        {
            Visit(expression);
            return _found;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            _found |= node == parameter;
            return node;
        }
    }

    private sealed class SqlGroupJoinCarrier<T>(NextormQueryProvider<TEntity> provider, MethodCallExpression expression)
        : IQueryable<T>, INextormCommandQuery<T>
    {
        public Type ElementType => typeof(T);
        public Expression Expression => expression;
        public IQueryProvider Provider => provider;
        public QueryCommand<T> GetCommand() => provider.TranslateCollection<T>(expression);
        public IEnumerator<T> GetEnumerator() => GetCommand().ToList().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private EntityBuilder<TInput> TranslateCollectionSource<TInput>(Expression expression, out Sorting[]? sorting) =>
        TranslateCollectionSource<TInput>(expression, out sorting, out _);

    private EntityBuilder<TInput> TranslateCollectionSource<TInput>(Expression expression, out Sorting[]? sorting,
        out LambdaExpression? projection)
    {
        sorting = null;
        projection = null;
        if (_rootCommand is null && typeof(TInput) == typeof(TEntity) && IsOwnedSource(expression))
        {
            var source = (EntityBuilder<TInput>)(object)TranslateSource(expression);
            if (source.DataProvider is InMemoryDataContext || (source.Paging.IsEmpty && source.Sorting is not { Count: > 0 }))
                return source;
        }

        var command = TranslateCommandSource<TInput>(expression, out var isEmpty);
        if (command.DataContext is InMemoryDataContext)
            return ToCollectionSource(command, isEmpty);

        projection = command.ProjectionExpression;
        return DerivePreservingOrder(isEmpty ? ExportEmpty(command) : command, out sorting);
    }

    private static EntityBuilder<TInput> ToCollectionSource<TInput>(QueryCommand<TInput> command, bool isEmpty)
    {
        if (command.DataContext is not InMemoryDataContext context)
            throw new NotSupportedException("NextORM LINQ SelectMany and GroupJoin are only available on the in-memory provider.");

        return context.From(isEmpty ? ExportEmpty(command) : command);
    }

    private QueryCommand<TResult> TranslateCollection<TResult>(MethodCallExpression call)
    {
        var arguments = call.Method.GetGenericArguments();
        if (GetCommandElementType(call) != typeof(TResult))
            throw UnsupportedShape();

        if (!IsOperator(call, GroupJoinDefinition)
            && call.Arguments[0] is MethodCallExpression group && IsSqlGroupJoinCarrier(group))
            return FlattenSqlGroupJoin<TResult>(call, group);

        if (IsOperator(call, GroupJoinDefinition))
        {
            Func<MethodCallExpression, QueryCommand<TResult>> groupJoin = TranslateGroupJoin<TEntity, TEntity, int, TResult>;
            return groupJoin.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
                .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
        }

        if (IsOperator(call, SelectManyDefinition))
        {
            Func<MethodCallExpression, QueryCommand<TResult>> flatten = TranslateSelectMany<TEntity, TResult>;
            return flatten.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
                .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
        }

        Func<MethodCallExpression, QueryCommand<TResult>> selectMany = TranslateSelectMany<TEntity, TEntity, TResult>;
        return selectMany.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
            .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
    }

    private QueryCommand<TResult> TranslateSelectMany<TInput, TResult>(MethodCallExpression call)
    {
        var selector = GetCollectionLambda<Func<TInput, IEnumerable<TResult>>>(call.Arguments[1]);
        var left = TranslateCollectionSource<TInput>(call.Arguments[0], out var sorting);
        return left.DataProvider is InMemoryDataContext
            ? left.SelectMany(selector).Select(static value => value)
            : TranslateSqlSelectMany(left, sorting, selector, static (_, right) => right);
    }

    private QueryCommand<TResult> TranslateSelectMany<TInput, TCollection, TResult>(MethodCallExpression call)
    {
        var collection = GetCollectionLambda<Func<TInput, IEnumerable<TCollection>>>(call.Arguments[1]);
        var result = GetCollectionLambda<Func<TInput, TCollection, TResult>>(call.Arguments[2]);
        var left = TranslateCollectionSource<TInput>(call.Arguments[0], out var sorting);
        return left.DataProvider is InMemoryDataContext
            ? left.SelectMany(collection, result).Select(static value => value)
            : TranslateSqlSelectMany(left, sorting, collection, result);
    }

    private static QueryCommand<TResult> TranslateSqlSelectMany<TInput, TCollection, TResult>(
        EntityBuilder<TInput> left,
        Sorting[]? outerSorting,
        Expression<Func<TInput, IEnumerable<TCollection>>> collection,
        Expression<Func<TInput, TCollection, TResult>> result)
    {
        var source = TypeFacts.UnwrapConvert(collection.Body);
        var outer = collection.Parameters[0];
        var preserveLeft = false;
        Expression? fallback = null;
        if (source is MethodCallExpression defaultIfEmpty &&
            (IsStandaloneDefaultIfEmpty(defaultIfEmpty) || IsOperator(defaultIfEmpty, EnumerableDefaultIfEmptyDefinition)
                || IsOperator(defaultIfEmpty, EnumerableDefaultIfEmptyValueDefinition)))
        {
            preserveLeft = true;
            source = TypeFacts.UnwrapConvert(defaultIfEmpty.Arguments[0]);
            if (defaultIfEmpty.Arguments.Count == 2)
                fallback = defaultIfEmpty.Arguments[1];
        }

        var beforeProjection = source;
        while (beforeProjection is MethodCallExpression outerWindow && IsCollectionWindow(outerWindow))
            beforeProjection = outerWindow.Arguments[0];
        while (beforeProjection is MethodCallExpression outerOperator
            && (IsOperator(outerOperator, WhereDefinition) || IsOrdering(outerOperator)))
            beforeProjection = outerOperator.Arguments[0];

        if (beforeProjection is MethodCallExpression select && IsOperator(select, SelectDefinition))
        {
            Func<EntityBuilder<TInput>, Sorting[]?, Expression, MethodCallExpression, ParameterExpression, bool, Expression?,
                Expression<Func<TInput, TCollection, TResult>>, QueryCommand<TResult>> project =
                TranslateProjectedSqlCollection<TInput, TCollection, TCollection, TResult>;
            return project.Method.GetGenericMethodDefinition()
                .MakeGenericMethod(typeof(TInput), select.Method.GetGenericArguments()[0], typeof(TCollection), typeof(TResult))
                .CreateDelegate<Func<EntityBuilder<TInput>, Sorting[]?, Expression, MethodCallExpression, ParameterExpression, bool, Expression?,
                    Expression<Func<TInput, TCollection, TResult>>, QueryCommand<TResult>>>()
                (left, outerSorting, source, select, outer, preserveLeft, fallback, result);
        }

        if (fallback is not null && (RawMapperFactory.IsScalarType(typeof(TCollection)) || !IsNullRowDefault(fallback)))
            return TranslateDefaultedSqlProjection(left, outerSorting, source, outer,
                static (TCollection value) => value, result, fallback);

        var collectionSource = ReadSqlCollection<TCollection>(left.DataProvider, source, outer);
        var (right, innerFilter, ordering, page, slices, isEmpty) = collectionSource;
        if (preserveLeft && !typeof(TCollection).IsValueType && right.ProjectionExpression?.Body is
            NewExpression { Members.Count: > 0 } or MemberInitExpression { Bindings.Count: > 0 })
            return TranslateDefaultedSqlProjection(left, outerSorting, source, outer,
                static (TCollection value) => value, result, fallback: null, collectionSource);

        var match = innerFilter.Body;
        var inner = innerFilter.Parameters[0];
        var condition = Expression.Lambda<Func<TInput, TCollection, bool>>(match, outer, inner);

        if (isEmpty)
        {
            // An empty operand has no matches regardless of the original predicate.
            var empty = ExportEmpty(right);
            var always = Expression.Lambda<Func<TInput, TCollection, bool>>(Expression.Constant(true), outer, inner);
            return ProjectCollectionJoin(preserveLeft ? left.LeftJoin(empty, always)
                : left.CrossJoin(empty), result, outerSorting, [], preserveLeft);
        }

        var rightSource = DerivePreservingOrder(right, out var capturedSorting);
        var sorting = ordering.Concat(capturedSorting ?? []).ToArray();
        if (!page.HasPaging && slices is null)
        {
            right = WithoutPresentationOrder(right);
            var joined = preserveLeft ? left.LeftJoin(right, condition)
                : match is ConstantExpression { Value: true } ? left.CrossJoin(right)
                : left.Join(right, condition);
            return ProjectCollectionJoin(joined, result, outerSorting, sorting, preserveLeft);
        }

        if (slices is null)
            rightSource = ApplyCollectionPage(rightSource, sorting, page.Limit, page.Offset, reverse: false);
        if (!new UsesParameter(outer).Check(match))
        {
            var paged = ReadDerived(match is ConstantExpression { Value: true } ? rightSource : rightSource.Where(innerFilter), right);
            var always = Expression.Lambda<Func<TInput, TCollection, bool>>(Expression.Constant(true), outer, inner);
            return ProjectCollectionJoin(preserveLeft ? left.LeftJoin(paged, always)
                : left.CrossJoin(paged), result, outerSorting, sorting, preserveLeft);
        }

        // The native APPLY preparation binds the free outer parameter as an SQL column.
        var filtered = BuildCollectionFilter(rightSource, innerFilter, right, sorting, page, slices);
        Expression<Func<EntityBuilder<TCollection>, QueryCommand<TCollection>>> read =
            builder => ReadDerived(builder, right);
        var applied = Expression.Lambda<Func<TInput, QueryCommand<TCollection>>>(
            JoinIntoSpecHelpers.ReplaceParameter(read.Body, read.Parameters[0], filtered), outer);
        return ProjectCollectionJoin(preserveLeft ? left.OuterApply(applied) : left.CrossApply(applied),
            result, outerSorting, sorting, preserveLeft);
    }

    private sealed record SqlCollection<T>(QueryCommand<T> Right, Expression<Func<T, bool>> Filter,
        List<Sorting> Ordering, CollectionPage Page, List<CollectionSlice>? Slices, bool IsEmpty);

    private readonly record struct CollectionPage(int? Limit, int Offset)
    {
        public bool HasPaging => Limit is not null || Offset != 0;
    }

    private readonly record struct CollectionSlice(Range Range, CollectionPage After)
    {
        public bool IsEmpty => After.Limit == 0
            || (Range.Start.IsFromEnd && Range.Start.Value == 0)
            || (!Range.End.IsFromEnd && Range.End.Value == 0)
            || (Range.Start.IsFromEnd && Range.End.IsFromEnd && Range.Start.Value <= Range.End.Value);
    }

    private static bool IsCollectionWindow(MethodCallExpression call) =>
        IsOperator(call, TakeDefinition) || IsOperator(call, SkipDefinition) || IsOperator(call, TakeRangeDefinition);

    private static SqlCollection<TCollection> ReadSqlCollection<TCollection>(
        IDataContext? context, Expression source, ParameterExpression outer)
    {
        var windowedSource = source;
        var paging = new Stack<(bool Take, int Count)>();
        List<CollectionSlice>? slices = null;
        bool? isCorrelated = null;
        while (source is MethodCallExpression window && IsCollectionWindow(window))
        {
            var argument = ReadCapturedSource(window.Arguments[1]);
            if (argument is int count)
            {
                paging.Push((IsOperator(window, TakeDefinition), Math.Max(0, count)));
            }
            else if (argument is Range range)
            {
                if (range.Start.IsFromEnd || (range.End.IsFromEnd && range.End.Value != 0))
                {
                    isCorrelated ??= new UsesParameter(outer).Check(windowedSource);
                    if (isCorrelated.Value)
                    {
                        (slices ??= []).Add(new CollectionSlice(range, ReadCollectionPage(paging)));
                        source = window.Arguments[0];
                        continue;
                    }

                    // Reuse the standalone SQL range translator for the complete window chain.
                    source = windowedSource;
                    paging.Clear();
                    break;
                }

                // Stack order matters: Take(start..end) skips first, then caps the remaining rows.
                if (!range.End.IsFromEnd)
                    paging.Push((true, Math.Max(0, range.End.Value - range.Start.Value)));
                paging.Push((false, range.Start.Value));
            }
            else
            {
                throw new NotSupportedException("SQL SelectMany paging requires a fixed or captured count or range.");
            }

            source = window.Arguments[0];
        }

        var ordering = new List<Sorting>();
        var clauseStart = 0;
        var inner = Expression.Parameter(typeof(TCollection), "inner");
        var predicates = new Stack<Expression>();
        while (source is MethodCallExpression operation)
        {
            if (IsOperator(operation, WhereDefinition))
            {
                var predicate = GetCollectionLambda<Func<TCollection, bool>>(operation.Arguments[1]);
                predicates.Push(JoinIntoSpecHelpers.ReplaceParameter(predicate.Body, predicate.Parameters[0], inner));
                source = operation.Arguments[0];
                continue;
            }
            if (!IsOrdering(operation))
                break;

            var key = (LambdaExpression)((UnaryExpression)operation.Arguments[1]).Operand;
            if (new UsesParameter(outer).Check(key.Body))
                throw new NotSupportedException("SQL SelectMany inner sorting keys cannot reference the outer row.");
            var boxed = Expression.Lambda<Func<TCollection, object?>>(Expression.Convert(key.Body, typeof(object)), key.Parameters);
            var direction = IsOperator(operation, OrderByDescendingDefinition) || IsOperator(operation, ThenByDescendingDefinition)
                ? OrderDirection.Desc : OrderDirection.Asc;
            ordering.Add(new Sorting(boxed) { Direction = direction });
            if (IsPrimaryOrdering(operation))
            {
                // Read the latest clause first, but keep its ThenBy keys in their authored order.
                // Earlier clauses still break ties in a stable LINQ ordering.
                ordering.Reverse(clauseStart, ordering.Count - clauseStart);
                clauseStart = ordering.Count;
            }
            source = operation.Arguments[0];
        }
        ordering.Reverse(clauseStart, ordering.Count - clauseStart);

        var operand = BindCapturedQuery(source);
        var provider = FindOperandProvider(operand)
            ?? throw new NotSupportedException("SelectMany over arbitrary CLR collections is only available on the in-memory provider. SQL SelectMany requires a captured native query.");
        if (new UsesParameter(outer).Check(operand))
            throw new NotSupportedException("SQL SelectMany cannot bind an outer row inside this inner query operator.");

        var right = provider.TranslateOperand<TCollection>(operand, out var isEmpty);
        if (!ReferenceEquals(context, right.DataContext))
            throw new NotSupportedException("NextORM LINQ SelectMany operands must use the same data context.");

        var page = ReadCollectionPage(paging);
        isEmpty |= page.Limit == 0;
        if (slices is not null)
        {
            foreach (var slice in slices)
                isEmpty |= slice.IsEmpty;
        }

        var match = predicates.Count == 0 ? Expression.Constant(true) : predicates.Pop();
        while (predicates.TryPop(out var predicate))
            match = Expression.AndAlso(match, predicate);
        return new SqlCollection<TCollection>(right, Expression.Lambda<Func<TCollection, bool>>(match, inner),
            ordering, page, slices, isEmpty);
    }

    private static CollectionPage ReadCollectionPage(Stack<(bool Take, int Count)> paging)
    {
        var offset = 0;
        int? limit = null;
        while (limit != 0 && paging.TryPop(out var step))
        {
            if (step.Take)
                limit = Math.Min(limit ?? step.Count, step.Count);
            else if (limit is { } remaining)
            {
                var skipped = Math.Min(remaining, step.Count);
                offset = checked(offset + skipped);
                limit = remaining - skipped;
            }
            else
                offset = checked(offset + step.Count);
        }

        paging.Clear();
        return new CollectionPage(limit, offset);
    }

    private static EntityBuilder<T> ApplyCollectionPage<T>(EntityBuilder<T> source, Sorting[] sorting,
        int? limit, int offset, bool reverse)
    {
        if (reverse && sorting.Length == 0)
            throw new NotSupportedException("SQL SelectMany ranges with indexes from the end require explicit inner ordering.");

        foreach (var sort in sorting)
        {
            var direction = sort.Direction;
            var nulls = sort.NullsPosition;
            if (reverse)
            {
                direction = direction == OrderDirection.Desc ? OrderDirection.Asc : OrderDirection.Desc;
                nulls = nulls switch
                {
                    NullsPosition.First => NullsPosition.Last,
                    NullsPosition.Last => NullsPosition.First,
                    _ => nulls
                };
            }

            source = source.OrderBy((Expression<Func<T, object?>>)sort.SortExpression!, direction, nulls);
        }

        return source.Page(limit ?? 0, offset);
    }

    private static Expression BindCapturedQuery(Expression source)
    {
        if (ReadCapturedSource(source) is IQueryable { Provider: INextormQueryProvider } query)
            return query.Expression;

        if (source is not MethodCallExpression { Arguments.Count: > 0 } call || call.Method.DeclaringType != typeof(Queryable)
            || !typeof(IQueryable).IsAssignableFrom(call.Type))
            return source;

        var arguments = call.Arguments.ToArray();
        arguments[0] = BindCapturedQuery(arguments[0]);
        if (GetSetOperation(call) != UnionType.None || IsJoin(call) || IsOperator(call, GroupJoinDefinition))
            arguments[1] = BindCapturedQuery(arguments[1]);
        else if (IsCollectionWindow(call) && arguments[1] is not ConstantExpression
            && ReadCapturedSource(arguments[1]) is { } argument && argument is int or Range)
            arguments[1] = Expression.Constant(argument, arguments[1].Type);

        return call.Update(null, arguments);
    }

    private static Expression BuildCollectionFilter<T>(EntityBuilder<T> source, Expression<Func<T, bool>> condition,
        QueryCommand<T> right, Sorting[] sorting, CollectionPage page, List<CollectionSlice>? slices)
    {
        Expression<Func<EntityBuilder<T>, Expression<Func<T, bool>>, EntityBuilder<T>>> where =
            (builder, predicate) => builder.Where(predicate);
        var filtered = Expression.Call(Expression.Constant(source), ((MethodCallExpression)where.Body).Method, Expression.Quote(condition));
        if (slices is null)
            return filtered;

        Expression<Func<EntityBuilder<T>, EntityBuilder<T>>> apply =
            builder => ApplyCollectionSlices(builder, right, sorting, page, slices);
        return JoinIntoSpecHelpers.ReplaceParameter(apply.Body, apply.Parameters[0], filtered);
    }

    private static EntityBuilder<T> ApplyCollectionSlices<T>(EntityBuilder<T> source, QueryCommand<T> shape,
        Sorting[] sorting, CollectionPage page, List<CollectionSlice> slices)
    {
        // The parser sees the last range first. Each range must see only the rows
        // left by the previous one, in their original order.
        for (var index = slices.Count - 1; index >= 0; index--)
        {
            if (page.HasPaging)
                source = DeriveCollectionPage(ApplyCollectionPage(source, sorting, page.Limit, page.Offset, reverse: false), shape);

            var slice = slices[index];
            source = SliceCollectionMatches(source, shape, sorting, slice.Range);
            page = slice.After;
            if (index > 0 || page.HasPaging)
                source = DeriveCollectionPage(source, shape);
        }

        return page.HasPaging
            ? ApplyCollectionPage(source, sorting, page.Limit, page.Offset, reverse: false)
            : source;
    }

    private static EntityBuilder<T> DeriveCollectionPage<T>(EntityBuilder<T> page, QueryCommand<T> shape) =>
        page.DataProvider.From(RawMapperFactory.IsScalarType(typeof(T))
            ? page.Select(static value => value)
            : ReadDerived(page, shape));

    private static EntityBuilder<T> SliceCollectionMatches<T>(EntityBuilder<T> source, QueryCommand<T> shape,
        Sorting[] sorting, Range range)
    {
        if (sorting.Length == 0)
            throw new NotSupportedException("SQL SelectMany ranges with indexes from the end require explicit inner ordering.");

        if (range.End.IsFromEnd)
        {
            if (range.Start.IsFromEnd)
                return ApplyCollectionPage(source, sorting, range.Start.Value - range.End.Value, range.End.Value, reverse: true);

            if (range.Start.Value != 0)
            {
                source = DeriveCollectionPage(
                    ApplyCollectionPage(source, sorting, null, range.Start.Value, reverse: false), shape);
            }

            return ApplyCollectionPage(source, sorting, null, range.End.Value, reverse: true);
        }

        var context = source.DataProvider;
        if (RawMapperFactory.IsScalarType(typeof(T)))
        {
            var selected = BuildTailToHeadRange(source, static (T value) => value, sorting, range.Start.Value, range.End.Value);
            return context.From(WithoutPresentationOrder(selected));
        }

        // The window numbers all matches before the reversed limit selects the tail.
        var tail = ReadDerived(ApplyCollectionPage(source, sorting, range.Start.Value, 0, reverse: true), shape);
        AddRangePosition(tail, sorting);
        return context.From(tail).Where(RangeEndPredicate<T>(
            value => SqlFunctions.Column<long>(value!, RangePositionColumn), range.End.Value));
    }

    private static QueryCommand<TResult> TranslateProjectedSqlCollection<TInput, TInner, TCollection, TResult>(
        EntityBuilder<TInput> left, Sorting[]? outerSorting, Expression source, MethodCallExpression select, ParameterExpression outer,
        bool preserveLeft, Expression? fallback,
        Expression<Func<TInput, TCollection, TResult>> result)
    {
        var projection = GetCollectionLambda<Func<TInner, TCollection>>(select.Arguments[1]);
        var input = MoveCollectionOperators(source, select, projection);
        if (preserveLeft)
            return TranslateDefaultedSqlProjection(left, outerSorting, input, outer, projection, result, fallback);

        var body = JoinIntoSpecHelpers.ReplaceParameter(result.Body, result.Parameters[0], outer);
        body = InlineProjection(body, result.Parameters[1], projection.Body);
        return TranslateSqlSelectMany(left, outerSorting,
            Expression.Lambda<Func<TInput, IEnumerable<TInner>>>(input, outer),
            Expression.Lambda<Func<TInput, TInner, TResult>>(body, outer, projection.Parameters[0]));
    }

    private static QueryCommand<TResult> TranslateDefaultedSqlProjection<TInput, TInner, TCollection, TResult>(
        EntityBuilder<TInput> left, Sorting[]? outerSorting, Expression source, ParameterExpression outer,
        Expression<Func<TInner, TCollection>> projection, Expression<Func<TInput, TCollection, TResult>> result,
        Expression? fallback, SqlCollection<TInner>? collectionSource = null)
    {
        var scalar = RawMapperFactory.IsScalarType(typeof(TCollection));
        var nullRowDefault = !scalar && IsNullRowDefault(fallback);
        if (nullRowDefault && typeof(TCollection).IsValueType)
            throw new NotSupportedException("SQL SelectMany requires an explicit default for a projected value type.");

        var (right, filter, ordering, page, slices, isEmpty) =
            collectionSource ?? ReadSqlCollection<TInner>(left.DataProvider, source, outer);
        if (!scalar && projection.Body == projection.Parameters[0] && typeof(TInner) == typeof(TCollection))
        {
            var shape = BuildDefaultRowProjection(right);
            projection = Expression.Lambda<Func<TInner, TCollection>>(shape.Body, shape.Parameters);
        }

        if (isEmpty)
        {
            if (nullRowDefault)
            {
                var emptySource = right.DataContext!.From(ExportEmpty(right));
                return ProjectNamedDefaultedCollection(left, outerSorting, emptySource, static _ => true, outer,
                    projection, result, [], null, Expression.Constant(emptySource));
            }

            if (fallback is not null)
            {
                var value = JoinIntoSpecHelpers.ReplaceParameter(fallback, outer, result.Parameters[0]);
                var body = InlineProjection(result.Body, result.Parameters[1], value);
                var defaulted = left.Select(Expression.Lambda<Func<TInput, TResult>>(body, result.Parameters[0]));
                defaulted.SetSorting(outerSorting);
                return defaulted;
            }

            var context = right.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            var empty = context.From(ExportEmpty(right)).Select(static _ => default(TCollection)!);
            return ProjectCollectionJoin(left.LeftJoin(empty, static (_, _) => true), result, outerSorting, [], preserveLeft: true);
        }

        var rightSource = DerivePreservingOrder(right, out var capturedSorting);
        var sorting = ordering.Concat(capturedSorting ?? []).ToArray();
        // When a page has at most one match, its order chooses the match but need not be repeated outside.
        var singleMatch = (slices is null ? page : slices[0].After).Limit == 1;
        if (slices is null && page.HasPaging)
            rightSource = ApplyCollectionPage(rightSource, sorting, page.Limit, page.Offset, reverse: false);

        var filtered = BuildCollectionFilter(rightSource, filter, right, sorting, page, slices);
        if (!scalar)
            return ProjectNamedDefaultedCollection(left, outerSorting, rightSource, filter, outer, projection, result,
                singleMatch ? [] : sorting, nullRowDefault ? null : fallback, filtered);

        var projectedSorting = singleMatch ? [] : TryBindDefaultedProjectionSorting(projection, sorting);
        if (fallback is not null || projectedSorting is null)
            return ProjectMarkedDefaultedCollection(left, outerSorting, rightSource, filter, outer, projection, result,
                singleMatch ? [] : sorting, fallback, filtered);

        return JoinDefaultedProjection(left, outerSorting, rightSource, filter, outer, projection, result, projectedSorting, filtered);
    }

    private static QueryCommand<TResult> JoinDefaultedProjection<TInput, TInner, TProjected, TResult>(
        EntityBuilder<TInput> left, Sorting[]? outerSorting, EntityBuilder<TInner> rightSource,
        Expression<Func<TInner, bool>> filter, ParameterExpression outer,
        Expression<Func<TInner, TProjected>> projection, Expression<Func<TInput, TProjected, TResult>> result,
        Sorting[] projectedSorting, Expression filtered, (string Name, Expression Expression)? extraColumn = null)
    {
        var correlated = new UsesParameter(outer);
        if (!correlated.Check(filter.Body) && !correlated.Check(projection.Body))
        {
            var projected = rightSource.Where(filter).Select(projection);
            if (extraColumn is { } column)
                projected.DerivedOutputColumn = column;

            return ProjectCollectionJoin(left.LeftJoin(projected, static (_, _) => true), result,
                outerSorting, projectedSorting, preserveLeft: true);
        }

        // Compute the scalar inside APPLY so the missing row null-extends the computed value.
        Expression<Func<EntityBuilder<TInner>, Expression<Func<TInner, TProjected>>, QueryCommand<TProjected>>> select =
            (builder, selector) => builder.Select(selector);
        Expression projectedBody = Expression.Call(filtered, ((MethodCallExpression)select.Body).Method, Expression.Quote(projection));
        if (extraColumn is { } output)
        {
            Expression<Func<QueryCommand<TProjected>, QueryCommand<TProjected>>> append =
                command => SetCollectionOutput(command, output);
            projectedBody = JoinIntoSpecHelpers.ReplaceParameter(append.Body, append.Parameters[0], projectedBody);
        }

        var applied = Expression.Lambda<Func<TInput, QueryCommand<TProjected>>>(projectedBody, outer);
        return ProjectCollectionJoin(left.OuterApply(applied), result, outerSorting, projectedSorting, preserveLeft: true);
    }

    private static QueryCommand<T> SetCollectionOutput<T>(QueryCommand<T> command,
        (string Name, Expression Expression) output)
    {
        command.DerivedOutputColumn = output;
        return command;
    }

    private static QueryCommand<TResult> ProjectNamedDefaultedCollection<TInput, TInner, TCollection, TResult>(
        EntityBuilder<TInput> left, Sorting[]? outerSorting, EntityBuilder<TInner> rightSource,
        Expression<Func<TInner, bool>> filter, ParameterExpression outer,
        Expression<Func<TInner, TCollection>> projection, Expression<Func<TInput, TCollection, TResult>> result,
        Sorting[] sorting, Expression? fallback, Expression filtered)
    {
        const string presenceName = QueryCommand.NamedRowPresenceColumn;
        var shape = Reproject<TCollection>(projection.Body);
        var present = NamedRowIsPresent(ReadNamedRowPresence(shape.Parameters[0]));
        if (fallback is not null)
            fallback = JoinIntoSpecHelpers.ReplaceParameter(fallback, outer, result.Parameters[0]);

        var defaulted = new BindNamedDefault(shape.Parameters[0], present, fallback, useOutputNames: true).Visit(shape.Body);
        var resultBody = result.Body;
        if (fallback is null)
        {
            // Bind scalar expressions directly. A whole row keeps the marker for materialization.
            resultBody = new BindCollectionNullTests(result.Parameters[1], present).Visit(resultBody);
            var bindMembers = new BindProjectionMembers(result.Parameters[1], defaulted);
            resultBody = bindMembers.Visit(resultBody);
            if (bindMembers.UsesCarrier)
            {
                var nullableRow = Expression.Condition(present, defaulted, Expression.Constant(null, typeof(TCollection)));
                resultBody = JoinIntoSpecHelpers.ReplaceParameter(resultBody, result.Parameters[1], nullableRow);
            }
        }
        else
        {
            resultBody = InlineProjection(resultBody, result.Parameters[1], defaulted);
        }

        resultBody = JoinIntoSpecHelpers.ReplaceParameter(resultBody, shape.Parameters[0], result.Parameters[1]);
        var selector = Expression.Lambda<Func<TInput, TCollection, TResult>>(resultBody, result.Parameters);
        Expression presence = Expression.Constant(1);
        Sorting[] projectedSorting = [];
        if (sorting.Length > 0)
        {
            // An ordinal is both a presence marker and an ordering key when the projection hides the original keys.
            var keys = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, projection.Parameters[0]));
            Expression<Func<WindowOrder[], long>> ordinal = order => SqlFunctions.Sql.RowNumber64().Over(order, null);
            presence = JoinIntoSpecHelpers.ReplaceParameter(ordinal.Body, ordinal.Parameters[0], keys);
            Expression<Func<TCollection, object?>> orderByPosition = match => SqlFunctions.Column<long?>(match!, presenceName);
            projectedSorting = [new Sorting(orderByPosition)];
        }

        var command = JoinDefaultedProjection(left, outerSorting, rightSource, filter, outer, projection, selector,
            projectedSorting, filtered, (presenceName, presence));
        command.NeedsOuterJoinNullSettings = true;
        return command;
    }

    private static QueryCommand<TResult> ProjectMarkedDefaultedCollection<TInput, TInner, TCollection, TResult>(
        EntityBuilder<TInput> left, Sorting[]? outerSorting, EntityBuilder<TInner> rightSource,
        Expression<Func<TInner, bool>> filter, ParameterExpression outer,
        Expression<Func<TInner, TCollection>> projection, Expression<Func<TInput, TCollection, TResult>> result,
        Sorting[] sorting, Expression? fallback, Expression filtered)
    {
        Expression<Func<TCollection, WindowOrder[], OrderedCollectionValue<TCollection>>> template =
            (value, order) => new OrderedCollectionValue<TCollection>
            {
                Value = value,
                Present = 1,
                Position = SqlFunctions.Sql.row_number().Over(order, null)
            };
        var keys = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, projection.Parameters[0]));
        var initializer = (MemberInitExpression)template.Body;
        var projectedBody = JoinIntoSpecHelpers.ReplaceParameter(initializer.Update(initializer.NewExpression,
            initializer.Bindings.Where(binding => binding.Member.Name switch
            {
                nameof(OrderedCollectionValue<TCollection>.Present) => fallback is not null,
                nameof(OrderedCollectionValue<TCollection>.Position) => sorting.Length > 0,
                _ => true
            })), template.Parameters[0], projection.Body);
        projectedBody = JoinIntoSpecHelpers.ReplaceParameter(projectedBody, template.Parameters[1], keys);
        var ranked = Expression.Lambda<Func<TInner, OrderedCollectionValue<TCollection>>>(projectedBody, projection.Parameters);

        var match = Expression.Parameter(typeof(OrderedCollectionValue<TCollection>), "match");
        var value = Expression.Property(match, nameof(OrderedCollectionValue<TCollection>.Value));
        Expression selected = DefaultMissingScalar(value);
        if (fallback is not null)
        {
            var present = Expression.Property(match, nameof(OrderedCollectionValue<TCollection>.Present));
            var defaultValue = JoinIntoSpecHelpers.ReplaceParameter(fallback, outer, result.Parameters[0]);
            selected = Expression.Condition(Expression.Equal(present, Expression.Constant(1)), value, defaultValue);
        }

        var resultBody = JoinIntoSpecHelpers.ReplaceParameter(result.Body, result.Parameters[1], selected);
        var resultSelector = Expression.Lambda<Func<TInput, OrderedCollectionValue<TCollection>, TResult>>(
            resultBody, result.Parameters[0], match);
        Expression<Func<OrderedCollectionValue<TCollection>, object?>> position = row => row.Position;
        return JoinDefaultedProjection(left, outerSorting, rightSource, filter, outer, ranked, resultSelector,
            sorting.Length > 0 ? [new Sorting(position)] : [], filtered);
    }

    private sealed class OrderedCollectionValue<T>
    {
        public T Value { get; init; } = default!;
        public int Present { get; init; }
        public int Position { get; init; }
    }

    private static IEnumerable<Expression> BuildCollectionWindowOrder(Sorting[] sorting, ParameterExpression row)
    {
        Expression<Func<object?, WindowOrder>> ascending = value => SqlFunctions.Sql.asc(() => value);
        Expression<Func<object?, WindowOrder>> descending = value => SqlFunctions.Sql.desc(() => value);
        foreach (var sort in sorting)
        {
            var key = BindCollectionSortKey(sort, row);
            if (sort.NullsPosition != NullsPosition.Default && (!key.Type.IsValueType || Nullable.GetUnderlyingType(key.Type) is not null))
            {
                var nullsFirst = sort.NullsPosition == NullsPosition.First;
                var rank = Expression.Condition(Expression.Equal(key, Expression.Constant(null, key.Type)),
                    Expression.Constant(nullsFirst ? 0 : 1), Expression.Constant(nullsFirst ? 1 : 0));
                yield return JoinIntoSpecHelpers.ReplaceParameter(ascending.Body, ascending.Parameters[0], Expression.Convert(rank, typeof(object)));
            }

            var order = sort.Direction == OrderDirection.Desc ? descending : ascending;
            yield return JoinIntoSpecHelpers.ReplaceParameter(order.Body, order.Parameters[0], Expression.Convert(key, typeof(object)));
        }
    }

    private static Sorting[]? TryBindDefaultedProjectionSorting<TInner, TCollection>(
        Expression<Func<TInner, TCollection>> projection, Sorting[] sorting)
    {
        if (sorting.Length == 0)
            return [];

        Expression<Func<TCollection, object?>> scalar = value => (object?)value;
        var rebound = new Sorting[sorting.Length];
        for (var i = 0; i < sorting.Length; i++)
        {
            var sort = sorting[i];
            if (!SemanticExpressionEqualityComparer.Instance.Equals(BindCollectionSortKey(sort, projection.Parameters[0]), projection.Body))
                return null;

            rebound[i] = new Sorting(scalar, sort.NullsPosition, sort.Comparison) { Direction = sort.Direction };
        }

        return rebound;
    }

    private static Expression BindCollectionSortKey(Sorting sort, ParameterExpression row)
    {
        var key = (LambdaExpression)sort.SortExpression!;
        var body = key.Body is UnaryExpression { NodeType: ExpressionType.Convert, Type: var type } box
            && type == typeof(object) ? box.Operand : key.Body;
        return JoinIntoSpecHelpers.ReplaceParameter(body, key.Parameters[0], row);
    }

    private static Expression InlineProjection(Expression body, ParameterExpression parameter, Expression projection)
    {
        if (projection is NewExpression { Members: not null } or MemberInitExpression)
            body = new BindProjectionMembers(parameter, projection).Visit(body);

        return JoinIntoSpecHelpers.ReplaceParameter(body, parameter, projection);
    }

    private static Expression MoveCollectionOperators<TInner, TCollection>(
        Expression source, MethodCallExpression select, Expression<Func<TInner, TCollection>> projection)
    {
        if (source == select)
            return select.Arguments[0];

        var operation = (MethodCallExpression)source;
        var input = MoveCollectionOperators(operation.Arguments[0], select, projection);
        var method = operation.Method.GetGenericMethodDefinition();
        var argument = operation.Arguments[1];
        if (IsOperator(operation, WhereDefinition))
        {
            // The predicate and the outer SELECT can each evaluate the projection.
            // Only substitute expressions that are safe to evaluate twice.
            if (!CanInlineFilteredProjection(projection.Body))
                throw new NotSupportedException("SQL SelectMany filters over projected values require column expressions without function calls.");

            var predicate = GetCollectionLambda<Func<TCollection, bool>>(argument);
            var body = InlineProjection(predicate.Body, predicate.Parameters[0], projection.Body);
            argument = Expression.Quote(Expression.Lambda<Func<TInner, bool>>(body, projection.Parameters));
        }
        else if (IsOrdering(operation))
        {
            if (!CanInlineFilteredProjection(projection.Body))
                throw new NotSupportedException("SQL SelectMany sorts over projected values require column expressions without function calls.");

            var key = (LambdaExpression)((UnaryExpression)argument).Operand;
            var body = InlineProjection(key.Body, key.Parameters[0], projection.Body);
            return Expression.Call(method.MakeGenericMethod(typeof(TInner), key.ReturnType), input,
                Expression.Quote(Expression.Lambda(body, projection.Parameters)));
        }

        return Expression.Call(method.MakeGenericMethod(typeof(TInner)), input, argument);
    }

    private static bool CanInlineFilteredProjection(Expression projection) => projection switch
    {
        NewExpression { Members: not null } constructor => constructor.Arguments.All(CanInlineFilteredValue),
        MemberInitExpression { NewExpression.Arguments.Count: 0 } initializer =>
            initializer.Bindings.All(static binding =>
                binding is MemberAssignment assignment && CanInlineFilteredValue(assignment.Expression)),
        _ => CanInlineFilteredValue(projection)
    };

    private static bool CanInlineFilteredValue(Expression expression) => expression switch
    {
        ParameterExpression or ConstantExpression => true,
        MemberExpression { Expression: { } owner } => CanInlineFilteredValue(owner),
        UnaryExpression { Method: null } unary => CanInlineFilteredValue(unary.Operand),
        BinaryExpression { Method: null, Conversion: null } binary =>
            CanInlineFilteredValue(binary.Left) && CanInlineFilteredValue(binary.Right),
        ConditionalExpression conditional => CanInlineFilteredValue(conditional.Test)
            && CanInlineFilteredValue(conditional.IfTrue) && CanInlineFilteredValue(conditional.IfFalse),
        _ => false
    };

    private static QueryCommand<TResult> ProjectCollectionJoin<TInput, TCollection, TResult>(
        JoinedEntityBuilder<TInput, TCollection> joined, Expression<Func<TInput, TCollection, TResult>> result,
        Sorting[]? outerSorting, Sorting[] innerSorting, bool preserveLeft)
    {
        var command = ProjectJoin(joined, result, preserveLeft ? JoinType.Left : JoinType.Inner);
        if (outerSorting is null && innerSorting.Length == 0)
            return command;

        var pair = command.ProjectionExpression!.Parameters[0];
        var left = Expression.Property(pair, nameof(Projection<TInput, TCollection>.Item1));
        var right = Expression.Property(pair, nameof(Projection<TInput, TCollection>.Item2));
        command.SetSorting((outerSorting ?? []).Select(sort => BindJoinSort(sort, pair, left))
            .Concat(innerSorting.Select(sort => BindJoinSort(sort, pair, right))).ToArray());
        return command;
    }

    private static Sorting BindJoinSort(Sorting sort, ParameterExpression pair, MemberExpression item)
    {
        var key = (LambdaExpression)sort.SortExpression!;
        return new Sorting(Expression.Lambda(
            JoinIntoSpecHelpers.ReplaceParameter(key.Body, key.Parameters[0], item), pair), sort.NullsPosition, sort.Comparison)
            { Direction = sort.Direction };
    }

    private static object? ReadCapturedSource(Expression source)
    {
        if (source is ConstantExpression constant)
            return constant.Value;

        // Do not invoke a user method or property getter to discover the SQL operand.
        if (source is MemberExpression { Member: FieldInfo field, Expression: { } owner }
            && ReadCapturedSource(owner) is { } target)
            return field.GetValue(target);

        return null;
    }

    private QueryCommand<TResult> TranslateGroupJoin<TInput, TInner, TKey, TResult>(MethodCallExpression call)
    {
        var left = TranslateCollectionSource<TInput>(call.Arguments[0], out var sorting, out var projection);
        var rightCommand = TranslateGroupJoinInner<TInner>(call.Arguments[1], out var isEmpty);

        var outerKey = GetCollectionLambda<Func<TInput, TKey>>(call.Arguments[2]);
        var innerKey = GetCollectionLambda<Func<TInner, TKey>>(call.Arguments[3]);
        var result = GetCollectionLambda<Func<TInput, IEnumerable<TInner>, TResult>>(call.Arguments[4]);
        if (left.DataProvider is InMemoryDataContext)
            return left.GroupJoin(ToCollectionSource(rightCommand, isEmpty), outerKey, innerKey, result)
                .Select(static value => value);

        if (isEmpty)
            rightCommand = ExportEmpty(rightCommand);

        return IsGroupJoinCollectionResult(result)
            ? TranslateMaterializedGroupJoin(left, sorting, projection, rightCommand, outerKey, innerKey, result.Compile())
            : TranslateSqlGroupJoinSummary(left, sorting, rightCommand, outerKey, innerKey, result);
    }

    private QueryCommand<TInner> TranslateGroupJoinInner<TInner>(Expression operand, out bool isEmpty)
    {
        var provider = FindOperandProvider(operand)
            ?? throw new NotSupportedException("NextORM LINQ group joins require two native NextORM queries.");
        var command = provider.TranslateOperand<TInner>(operand, out isEmpty);
        if (!ReferenceEquals(_source.DataProvider, command.DataContext))
            throw new NotSupportedException("NextORM LINQ group join operands must use the same data context.");

        return command;
    }

    private static QueryCommand<TResult> TranslateSqlGroupJoinSummary<TInput, TInner, TKey, TResult>(
        EntityBuilder<TInput> left, Sorting[]? sorting, QueryCommand<TInner> right,
        Expression<Func<TInput, TKey>> outerKey, Expression<Func<TInner, TKey>> innerKey,
        Expression<Func<TInput, IEnumerable<TInner>, TResult>> result)
    {
        var outer = result.Parameters[0];
        var group = result.Parameters[1];
        if (!new UsesParameter(group).Check(result.Body))
        {
            var command = left.Select(Expression.Lambda<Func<TInput, TResult>>(result.Body, outer));
            command.SetSorting(sorting);
            return command;
        }

        if (outerKey.Body is NewExpression && innerKey.Body is NewExpression { Members: not null })
            return TranslateCompositeGroupJoinSummary(left, sorting, right, outerKey, innerKey, result);

        var summary = Expression.Parameter(typeof(GroupJoinSummary<TKey>), "summary");
        var key = Expression.Property(summary, nameof(GroupJoinSummary<TKey>.Key));
        var rows = Expression.Property(summary, nameof(GroupJoinSummary<TKey>.Rows));

        var match = Expression.Lambda<Func<TInput, GroupJoinSummary<TKey>, bool>>(
            MatchScalarKey(outerKey.Body, key, matchNulls: false), outerKey.Parameters[0], summary);
        Expression<Func<TKey, GroupJoinSummary<TKey>>> template = value =>
            new GroupJoinSummary<TKey> { Key = value, Rows = SqlFunctions.Sql.count_big() };
        var project = Expression.Lambda<Func<TInner, GroupJoinSummary<TKey>>>(
            JoinIntoSpecHelpers.ReplaceParameter(template.Body, template.Parameters[0], innerKey.Body), innerKey.Parameters);

        // Group only the inner rows. Joining the summaries keeps each outer occurrence,
        // including duplicates, and an unmatched outer row gets a count of zero.
        var grouped = left.DataProvider.From(WithoutPresentationOrder(right)).GroupBy(innerKey).Select(project);
        var joined = left.LeftJoin(grouped, match);
        var selector = BindGroupJoinResult<TInput, TInner, GroupJoinSummary<TKey>, TResult>(result, summary, rows);
        return ProjectCollectionJoin(joined, selector, sorting, [], preserveLeft: true);
    }

    private static QueryCommand<TResult> TranslateCompositeGroupJoinSummary<TInput, TInner, TKey, TResult>(
        EntityBuilder<TInput> left, Sorting[]? sorting, QueryCommand<TInner> right,
        Expression<Func<TInput, TKey>> outerKey, Expression<Func<TInner, TKey>> innerKey,
        Expression<Func<TInput, IEnumerable<TInner>, TResult>> result)
    {
        const string countName = "__nextorm_group_join_count";
        var innerShape = Reproject<TKey>(innerKey.Body);
        var match = Expression.Lambda<Func<TInput, TKey, bool>>(
            MatchJoinKey(outerKey.Body, innerShape.Body), outerKey.Parameters[0], innerShape.Parameters[0]);
        var grouped = left.DataProvider.From(WithoutPresentationOrder(right)).GroupBy(innerKey).Select(innerKey);
        Expression<Func<long>> count = () => SqlFunctions.Sql.count_big();
        grouped.DerivedOutputColumn = (countName, count.Body);

        Expression<Func<TKey, long?>> rows = key => SqlFunctions.Column<long?>(key!, countName);
        var selector = BindGroupJoinResult<TInput, TInner, TKey, TResult>(result, rows.Parameters[0], rows.Body);
        return ProjectCollectionJoin(left.LeftJoin(grouped, match), selector, sorting, [], preserveLeft: true);
    }

    private static Expression<Func<TInput, TSummary, TResult>> BindGroupJoinResult<TInput, TInner, TSummary, TResult>(
        Expression<Func<TInput, IEnumerable<TInner>, TResult>> result, ParameterExpression summary, Expression rows)
    {
        var group = result.Parameters[1];
        var count = Expression.Coalesce(rows, Expression.Constant(0L));
        var body = new BindGroupJoinSummary(group, count).Visit(result.Body);
        if (new UsesParameter(group).Check(body))
            throw new NotSupportedException(
                "NextORM LINQ SQL GroupJoin results can reference the group through Any() or LongCount(). A standalone GroupJoin with other uses of the group is only available on the in-memory provider.");

        return Expression.Lambda<Func<TInput, TSummary, TResult>>(body, result.Parameters[0], summary);
    }

    private sealed class GroupJoinSummary<TKey>
    {
        public TKey Key { get; init; } = default!;
        public long? Rows { get; init; }
    }

    private sealed class BindGroupJoinSummary(ParameterExpression group, Expression count) : ExpressionVisitor
    {
        private static readonly MethodInfo AnyMethod =
            ((MethodCallExpression)((Expression<Func<IEnumerable<TEntity>, bool>>)
                (rows => Enumerable.Any(rows))).Body).Method.GetGenericMethodDefinition();

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Arguments is [var source] && source == group)
            {
                if (IsOperator(node, GroupLongCountDefinition))
                    return count;
                if (IsOperator(node, AnyMethod))
                    return Expression.GreaterThan(count, Expression.Constant(0L));
            }

            return base.VisitMethodCall(node);
        }
    }

    private static Expression<TDelegate> GetCollectionLambda<TDelegate>(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Quote, Operand: Expression<TDelegate> lambda }
            ? lambda
            : throw UnsupportedShape();
}
