using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Reflection handles the row-numbering component emits into its structural expression tree. Resolved
/// once for the process; the members are the public engine surface the component itself uses.
/// </summary>
internal static class RowNumberingReflection
{
    internal static readonly MethodInfo Asc =
        typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.asc), BindingFlags.Public | BindingFlags.Instance)!;

    internal static readonly MethodInfo Desc =
        typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.desc), BindingFlags.Public | BindingFlags.Instance)!;

    internal static readonly MethodInfo RowNumber =
        typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.row_number), Type.EmptyTypes)!;

    internal static readonly MethodInfo Over = typeof(WindowFunction<int>).GetMethod(
        nameof(WindowFunction<int>.Over),
        [typeof(Expression<Func<object?>>[]), typeof(WindowOrder[]), typeof(WindowFrame)])!;

    internal static readonly MethodInfo ColumnOfInt =
        ((Func<object, string, int>)SqlFunctions.Column<int>).Method;
}

/// <summary>
/// The engine capability behind positional numbering: an exclusive row-source reshape that lowers the
/// command to a derived <c>row_number() over (order by ...)</c> source and exposes the 1-based position
/// as a synthetic column. The command's projection and condition then read that column by alias.
/// </summary>
/// <typeparam name="TEntity">The mapped entity element type of the numbered source.</typeparam>
internal sealed class RowNumberComponent<TEntity> : IQueryComponent, IQueryComponentShape, IExclusiveRowSourceSupportsPaging
{
    private static readonly Lazy<string> LazyColumnAlias = new(ComputeColumnAlias);

    private readonly LambdaExpression? _predicate;
    private readonly Paging _preNumberingPaging;

    /// <summary>Creates the component, optionally with an outer predicate over the numbered row.</summary>
    /// <param name="predicate">A predicate over the entity row and the synthetic index column, or <c>null</c>.</param>
    /// <param name="preNumberingPaging">
    /// The page already applied to the logical sequence before the numbering step. It is applied inside
    /// the numbered derived source so the positions are those of the page; paging added to the command
    /// after this component (the command's own <see cref="QueryCommand.Paging"/>) stays outside and
    /// keeps the assigned positions.
    /// </param>
    internal RowNumberComponent(LambdaExpression? predicate = null, Paging preNumberingPaging = default)
    {
        _predicate = predicate;
        _preNumberingPaging = preNumberingPaging;
    }

    /// <summary>The per-entity synthetic column alias shared by the API surface and the component.</summary>
    internal static string ColumnAlias => LazyColumnAlias.Value;

    /// <summary>Builds the <c>index</c> accessor expression over the current entity parameter.</summary>
    internal static Expression CreateIndexAccessor(ParameterExpression entity) =>
        Expression.Call(null, RowNumberingReflection.ColumnOfInt, entity, Expression.Constant(ColumnAlias));

    /// <summary>Builds the 1-based index accessor offset by <paramref name="offset"/> (provider zero-base).</summary>
    internal static Expression CreateIndexAccessor(ParameterExpression entity, int offset) =>
        Expression.Subtract(CreateIndexAccessor(entity), Expression.Constant(offset));

    /// <inheritdoc/>
    public Type Slot => typeof(RowNumberComponent<TEntity>);

    /// <inheritdoc/>
    public QueryComponentContribution Contribution => QueryComponentContribution.ExclusiveRowSource;

    /// <inheritdoc/>
    public object? ShapeState => new RowNumberShape(_preNumberingPaging);

    /// <inheritdoc/>
    public int ShapeSelectorCount => _predicate is null ? 0 : 1;

    /// <inheritdoc/>
    public LambdaExpression[] ShapeSelectors => _predicate is null ? [] : [_predicate];

    /// <inheritdoc/>
    public LambdaExpression GetShapeSelector(int index) => index == 0 && _predicate is not null
        ? _predicate
        : throw new ArgumentOutOfRangeException(nameof(index), index, "The numbering component has no selector at this index.");

    /// <inheritdoc/>
    public IQueryComponentDescriptor Prepare(IQueryComponentPrepareContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Validate(context.Command);

        var comparer = context.ExpressionComparer;
        var hash = new HashCode();
        hash.Add(Slot);
        hash.Add(GetType());
        hash.Add(nameof(RowNumberComponent<TEntity>));
        hash.Add(_preNumberingPaging);
        if (_predicate is not null)
            hash.Add(_predicate, comparer);

        return new Descriptor(this, _predicate, comparer, hash.ToHashCode());
    }

    /// <inheritdoc/>
    public void BuildQuery(IQueryComponentBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cmd = context.Command;
        Validate(cmd);
        if (cmd.From is null)
            throw new NotSupportedException("Positional numbering requires a resolved source in the command.");

        var entityType = typeof(TEntity);
        var entityParam = Expression.Parameter(entityType, "x");
        var sorting = cmd.Sorting!;
        var rankExpression = BuildRankExpression(entityParam, sorting);

        var baseSelects = BuildEntityColumns(entityParam, cmd);
        var rankSelect = new SelectExpression(typeof(int))
        {
            Index = baseSelects.Length,
            PropertyName = ColumnAlias,
            Expression = rankExpression,
        };

        var existingCondition = cmd.GetComponentPreparedCondition();
        var paging = _preNumberingPaging;
        if (!paging.IsEmpty)
        {
            // The page selects the logical sequence first; numbering then runs over the page rows, so a
            // number is the position in the sequence the user wrote after Skip/Take, not the global one.
            var paged = cmd.Clone();
            paged.Components = null;
            paged.Paging = paging;
            paged.SetComponentSelectList(baseSelects);
            paged.SetComponentPreparedCondition(existingCondition);

            var numbered = cmd.Clone();
            numbered.Components = null;
            numbered.From = new FromExpression(paged);
            numbered.Paging = default;
            numbered.SetComponentSorting(null);
            numbered.SetComponentPreparedCondition(null);
            numbered.SetComponentSelectList([.. BuildEntityColumns(entityParam, cmd), rankSelect]);

            cmd.From = new FromExpression(numbered);
        }
        else
        {
            var numbered = cmd.Clone();
            numbered.Components = null;
            numbered.Paging = default;
            numbered.SetComponentSorting(null);
            numbered.SetComponentPreparedCondition(existingCondition);
            numbered.SetComponentSelectList([.. baseSelects, rankSelect]);

            cmd.From = new FromExpression(numbered);
        }

        cmd.SetComponentPreparedCondition(_predicate);
    }

    private static Expression BuildRankExpression(ParameterExpression entityParam, Sorting[] sorting)
    {
        var sqlProperty = Expression.Property(null, typeof(SqlFunctions), "Sql");
        var rankCall = Expression.Call(sqlProperty, RowNumberingReflection.RowNumber);

        var orderCalls = new Expression[sorting.Length];
        for (var i = 0; i < sorting.Length; i++)
        {
            var key = (LambdaExpression)sorting[i].SortExpression!;
            var body = new ParameterReplacer(key.Parameters[0], entityParam).Visit(key.Body)!;
            var orderLambda = Expression.Lambda<Func<object?>>(Expression.Convert(body, typeof(object)));
            var direction = sorting[i].Direction == OrderDirection.Desc
                ? RowNumberingReflection.Desc
                : RowNumberingReflection.Asc;
            orderCalls[i] = Expression.Call(sqlProperty, direction, Expression.Quote(orderLambda));
        }

        var orderArray = Expression.NewArrayInit(typeof(WindowOrder), orderCalls);
        return Expression.Call(
            rankCall,
            RowNumberingReflection.Over,
            Expression.Constant(null, typeof(Expression<Func<object?>>[])),
            orderArray,
            Expression.Constant(null, typeof(WindowFrame)));
    }

    private static SelectExpression[] BuildEntityColumns(ParameterExpression entityParam, QueryCommand cmd)
    {
        var entityType = typeof(TEntity);
        if (!DataContextCache.Metadata.TryGetValue(entityType, out var metadata))
            throw new NotSupportedException(
                $"Positional numbering requires a mapped entity source; '{entityType}' has no registered mapping.");

        var naming = (cmd.DataContext as DataContext)?.NamingConvention;
        return metadata.Properties
            .Where(property => !property.IsDynamicColumnsStore)
            .SelectMany(property => property.RangeColumns is { } range
                ? new[] { range.LowerColumn, range.UpperColumn }
                : new[] { (property.IsColumnNameAuto ? naming?.ColumnName(property.ColumnName) : null) ?? property.ColumnName })
            .Distinct(StringComparer.Ordinal)
            .Select((name, index) => new SelectExpression(typeof(int))
            {
                Index = index,
                PropertyName = name,
                Expression = Expression.Call(null, RowNumberingReflection.ColumnOfInt, entityParam, Expression.Constant(name)),
            })
            .ToArray();
    }

    private static void Validate(QueryCommand cmd)
    {
        if (cmd.DataContext is InMemoryDataContext)
            throw new NotSupportedException(
                "Positional numbering requires a relational provider; the in-memory provider is not supported.");

        if (cmd.Sorting is not { Length: > 0 } sorting)
            throw new NotSupportedException(
                "Positional numbering requires an ordered source: call OrderBy before the numbering step. "
                + "An unordered source has no defined row positions.");

        foreach (var sort in sorting)
        {
            if (sort.SortExpression is not LambdaExpression key
                || key.Parameters.Count != 1
                || key.Parameters[0].Type != typeof(TEntity))
            {
                throw new NotSupportedException(
                    "Positional numbering requires expression order keys over the numbered entity; "
                    + "column-index ordering is not supported by the numbering step.");
            }

            if (sort.NullsPosition != NullsPosition.Default)
                throw new NotSupportedException(
                    "Positional numbering does not support an explicit NULL placement on an order key; "
                    + "the window ordering would not match the query ordering.");
            if (sort.Comparison != SortComparison.Default)
                throw new NotSupportedException(
                    "Positional numbering does not support a string-comparison order key; "
                    + "the window ordering would not match the query ordering.");
        }

        if (!DataContextCache.Metadata.TryGetValue(typeof(TEntity), out _))
            throw new NotSupportedException(
                $"Positional numbering requires a mapped entity source; '{typeof(TEntity)}' has no registered mapping.");
        if (cmd.Ctes is { Count: > 0 })
            throw NotCompatible("common table expressions (WITH)");
        if (cmd.GroupingList is { Length: > 0 } || cmd.GroupBy is not null)
            throw NotCompatible("GROUP BY");
        if (cmd.Having is not null)
            throw NotCompatible("HAVING");
        if (cmd.Joins is { Length: > 0 })
            throw NotCompatible("joins");
        if (cmd.IsDistinct)
            throw NotCompatible("DISTINCT");
        if (cmd.DistinctOn is not null)
            throw NotCompatible("DISTINCT ON");
        if (cmd.LimitBy is not null)
            throw NotCompatible("LIMIT BY");
        if (cmd.UnionQuery is not null)
            throw NotCompatible("a set operation on the numbering command itself");
        if (cmd.Windows is { Count: > 0 })
            throw NotCompatible("named windows");
        if (cmd.PreWhere is not null)
            throw NotCompatible("PREWHERE");
        if (cmd.ArrayJoins is { Length: > 0 })
            throw NotCompatible("ARRAY JOIN");
        if (cmd.Hints is { Count: > 0 })
            throw NotCompatible("query hints");
        if (cmd.TableHints is { Count: > 0 } || cmd.IndexHints is { Count: > 0 } || cmd.TablesInScopeHints is { Count: > 0 })
            throw NotCompatible("table/index hints");
        if (cmd.TableSample is not null)
            throw NotCompatible("TABLESAMPLE");
        if (cmd.Temporal is not null)
            throw NotCompatible("temporal clauses");
        if (cmd.Final)
            throw NotCompatible("FINAL");
        if (cmd.SampleRatio is not null || cmd.Settings is { Count: > 0 })
            throw NotCompatible("ClickHouse SAMPLE/SETTINGS");
        if (cmd.ForJsonClause is not null || cmd.ForXmlClause is not null)
            throw NotCompatible("FOR JSON/FOR XML");
    }

    private static NotSupportedException NotCompatible(string modifier) =>
        new($"Positional numbering cannot be combined with {modifier}.");

    private readonly record struct RowNumberShape(Paging Paging);

    private static string ComputeColumnAlias()
    {
        const string seed = "__nextorm_rn";
        if (!DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var metadata))
            return seed;

        var name = seed;
        while (true)
        {
            var collides = false;
            foreach (var property in metadata.Properties)
            {
                if (string.Equals(property.ColumnName, name, StringComparison.OrdinalIgnoreCase))
                {
                    collides = true;
                    break;
                }
            }

            if (!collides)
                return name;
            name += "_";
        }
    }

    private sealed class Descriptor : IQueryComponentDescriptor
    {
        private readonly RowNumberComponent<TEntity> _component;
        private readonly LambdaExpression? _predicate;
        private readonly IEqualityComparer<Expression> _comparer;

        internal Descriptor(
            RowNumberComponent<TEntity> component,
            LambdaExpression? predicate,
            IEqualityComparer<Expression> comparer,
            int structuralHash)
        {
            _component = component;
            _predicate = predicate;
            _comparer = comparer;
            StructuralHash = structuralHash;
        }

        public Type Slot => _component.Slot;
        public Type ComponentType => _component.GetType();
        public QueryComponentContribution Contribution => _component.Contribution;
        public string Discriminator => nameof(RowNumberComponent<TEntity>);
        public int StructuralHash { get; }

        public bool StructurallyEquals(IQueryComponentDescriptor? other)
        {
            if (other is not Descriptor rhs)
                return false;
            if (Slot != rhs.Slot || ComponentType != rhs.ComponentType || Contribution != rhs.Contribution)
                return false;
            if (_predicate is null || rhs._predicate is null)
                return _predicate is null && rhs._predicate is null;
            return _comparer.Equals(_predicate, rhs._predicate);
        }
    }

    private sealed class ParameterReplacer(ParameterExpression oldParameter, ParameterExpression newParameter)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            ReferenceEquals(node, oldParameter) ? newParameter : base.VisitParameter(node);
    }
}
