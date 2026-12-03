using System.Globalization;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace NextORM.Core;

/// <summary>A typed, read-only OData query. Only translated shapes are executed.</summary>
public sealed class WebQuery<TEntity> where TEntity : class, new()
{
    private readonly WebContext _context;
    private readonly WebMapping _map;
    private readonly string[] _filters;
    private readonly string? _order;
    private readonly string? _search;
    private readonly int? _skip;
    private readonly int? _take;
    private readonly WebExpansion[] _expand;

    internal WebQuery(WebContext context, WebMapping map) : this(context, map, [], null, null, null, null, []) { }

    private WebQuery(WebContext context, WebMapping map, string[] filters, string? order, string? search,
        int? skip, int? take, WebExpansion[] expand) =>
        (_context, _map, _filters, _order, _search, _skip, _take, _expand) =
        (context, map, filters, order, search, skip, take, expand);

    /// <summary>Filters rows on the service.</summary>
    public WebQuery<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        BeforePaging();
        return new(_context, _map, [.. _filters, new WebFilter(_context, _map, predicate.Parameters[0]).Render(predicate.Body)],
            _order, _search, _skip, _take, _expand);
    }

    /// <summary>Orders rows by a mapped field.</summary>
    public WebQuery<TEntity> OrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        BeforePaging();
        if (_order is not null)
            throw new NotSupportedException("Only one OData OrderBy is supported.");
        var (property, name) = Field(keySelector);
        if (!WebFilter.IsScalar(property.PropertyType))
            throw new NotSupportedException("OData OrderBy supports only a mapped scalar field.");
        return new(_context, _map, _filters, name, _search, _skip, _take, _expand);
    }

    /// <summary>Sends a complete OData search expression to the service.</summary>
    public WebQuery<TEntity> Search(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        BeforePaging();
        if (_search is not null)
            throw new NotSupportedException("Only one OData Search expression is supported.");
        return new(_context, _map, _filters, _order, expression, _skip, _take, _expand);
    }

    /// <summary>Skips rows on the service, before Take.</summary>
    public WebQuery<TEntity> Skip(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (_take.HasValue)
            throw new NotSupportedException("OData Skip after Take is not supported.");
        return new(_context, _map, _filters, _order, _search, checked((_skip ?? 0) + count), _take, _expand);
    }

    /// <summary>Limits the number of rows returned.</summary>
    public WebQuery<TEntity> Take(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(_context, _map, _filters, _order, _search, _skip, Math.Min(_take ?? count, count), _expand);
    }

    /// <summary>Expands a mapped collection and optionally its nested navigations.</summary>
    public WebQuery<TEntity> LoadWith<TChild>(Expression<Func<TEntity, ICollection<TChild>>> navigation)
        where TChild : class, new() => AddExpansion<TChild>(navigation, true, null);

    /// <summary>Expands a mapped collection and its configured nested navigations.</summary>
    public WebQuery<TEntity> LoadWith<TChild>(Expression<Func<TEntity, ICollection<TChild>>> navigation,
        Func<WebQuery<TChild>, WebQuery<TChild>> children) where TChild : class, new()
    {
        ArgumentNullException.ThrowIfNull(children);
        return AddExpansion(navigation, true, children);
    }

    /// <summary>Expands a mapped reference.</summary>
    [OverloadResolutionPriority(-1)]
    public WebQuery<TEntity> LoadWith<TChild>(Expression<Func<TEntity, TChild?>> navigation)
        where TChild : class, new() => AddExpansion<TChild>(navigation, false, null);

    /// <summary>Expands a mapped reference and its configured nested navigations.</summary>
    [OverloadResolutionPriority(-1)]
    public WebQuery<TEntity> LoadWith<TChild>(Expression<Func<TEntity, TChild?>> navigation,
        Func<WebQuery<TChild>, WebQuery<TChild>> children) where TChild : class, new()
    {
        ArgumentNullException.ThrowIfNull(children);
        return AddExpansion(navigation, false, children);
    }

    private WebQuery<TEntity> AddExpansion<TChild>(LambdaExpression navigation, bool collection,
        Func<WebQuery<TChild>, WebQuery<TChild>>? configure) where TChild : class, new()
    {
        ArgumentNullException.ThrowIfNull(navigation);
        var (property, name) = Field(navigation);
        var map = _context.Mapping(typeof(TChild));
        var listType = typeof(List<TChild>);
        if (property.SetMethod is not { IsPublic: true } ||
            (collection ? !property.PropertyType.IsAssignableFrom(listType) : property.PropertyType != typeof(TChild)))
            throw new NotSupportedException($"OData expansion '{name}' requires an assignable writable navigation.");
        if (_expand.Any(e => e.Name == name))
            throw new NotSupportedException($"OData expansion '{name}' was already requested.");
        var child = new WebQuery<TChild>(_context, map);
        if (configure is not null)
            child = configure(child) ?? throw new NotSupportedException("OData LoadWith child configuration returned no query.");
        if (!ReferenceEquals(child._context, _context) || !ReferenceEquals(child._map, map) || child._filters.Length != 0 || child._search is not null ||
            child._order is not null || child._take.HasValue || child._skip.HasValue)
            throw new NotSupportedException("Nested OData LoadWith supports only further expansions.");
        var expansion = new WebExpansion(property, name, map, child._expand,
            collection ? static () => new List<TChild>() : null);
        return new(_context, _map, _filters, _order, _search, _skip, _take, [.. _expand, expansion]);
    }

    /// <summary>Projects mapped scalar fields. Only the requested fields are retrieved.</summary>
    public WebProjection<TResult> Select<TResult>(Expression<Func<TEntity, TResult>> selector)
    {
        var (fields, project) = BindProjection<TResult>(selector);
        return new(token => WebResult.Collect(_context, UriFor(false, _take, fields),
            _take, (item, _, _, _) => ValueTask.FromResult(project(item)), token));
    }

    internal IAsyncEnumerable<TResult> StreamProjection<TResult>(string fields, Func<JsonElement, TResult> project,
        CancellationToken token) => WebResult.Stream(_context, UriFor(false, _take, fields), _take,
        (item, _, _, _) => ValueTask.FromResult(project(item)), token);

    internal (string Fields, Func<JsonElement, TResult> Project) BindProjection<TResult>(LambdaExpression selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_expand.Length != 0)
            throw new NotSupportedException("OData Select with LoadWith is not supported.");
        var fields = new List<string>();
        var row = Expression.Parameter(typeof(JsonElement));
        var body = selector.Body switch
        {
            NewExpression n when n.Arguments.Count > 0 => n.Update(n.Arguments.Select(Bind)),
            MemberInitExpression m when m.NewExpression.Arguments.Count == 0 && m.Bindings.Count != 0 =>
                m.Update(m.NewExpression, m.Bindings.Select(b => b is MemberAssignment a
                    ? a.Update(Bind(a.Expression)) : throw UnsupportedProjection())),
            _ => Bind(selector.Body)
        };
        var project = Expression.Lambda<Func<JsonElement, TResult>>(Expression.Convert(body, typeof(TResult)), row)
            .Compile(preferInterpretation: true);
        return (string.Join(',', fields.Distinct(StringComparer.Ordinal)), project);

        Expression Bind(Expression expression)
        {
            if (expression is not MemberExpression { Member: System.Reflection.PropertyInfo property } member ||
                member.Expression != selector.Parameters[0] || !WebFilter.IsScalar(property.PropertyType))
                throw UnsupportedProjection();
            var name = _map.Resolve(property).Name;
            fields.Add(name);
            var read = ((Func<JsonElement, string, Type, object?>)WebResult.FieldValue).Method;
            // Deserialize with the exact projected member's type, not the destination's type.
            return Expression.Convert(Expression.Call(read, row, Expression.Constant(name), Expression.Constant(property.PropertyType, typeof(Type))), property.PropertyType);
        }
    }

    /// <summary>Reads the projected entity list, including all required continuation pages.</summary>
    public Task<List<TEntity>> ToList(CancellationToken cancellationToken = default) =>
        WebResult.Collect(_context, UriFor(false, _take, null), _take,
            async (item, url, budget, token) => (TEntity)await WebResult.Entity(_context, _map, _expand, item, url, budget, token).ConfigureAwait(false),
            cancellationToken);

    internal IAsyncEnumerable<TResult> StreamEntities<TResult>(CancellationToken token) =>
        WebResult.Stream(_context, UriFor(false, _take, null), _take,
            async (item, url, budget, ct) => (TResult)await WebResult.Entity(_context, _map, _expand, item, url, budget, ct).ConfigureAwait(false),
            token);

    internal WebQuery<TEntity> WithCommand(Expression? predicate, Sorting[]? sorting, Paging paging, WebQueryOptions? options)
    {
        var filters = predicate switch
        {
            null => [],
            LambdaExpression { Parameters.Count: 1 } condition =>
                new[] { new WebFilter(_context, _map, condition.Parameters[0]).Render(condition.Body) },
            _ => throw SourceDataContext.Unsupported()
        };
        var order = sorting is { Length: > 0 } sorts
            ? string.Join(',', sorts.Select(sort =>
            {
                if (sort is not { NullsPosition: NullsPosition.Default, SortExpression: LambdaExpression key })
                    throw SourceDataContext.Unsupported();
                var (property, name) = Field(key);
                if (!WebFilter.IsScalar(property.PropertyType))
                    throw SourceDataContext.Unsupported();
                return sort.Direction == OrderDirection.Desc ? name + " desc" : name;
            })) : null;
        return new(_context, _map, filters, order, options?.Search,
            paging.Offset == 0 ? null : paging.Offset,
            paging.Limit == 0 ? null : paging.Limit, options?.Expansions ?? []);
    }

    /// <summary>Reads the server's collection count for the filter and search.</summary>
    public async Task<int> Count(CancellationToken cancellationToken = default)
    {
        var count = await LongCount(cancellationToken).ConfigureAwait(false);
        return count <= int.MaxValue ? (int)count : throw new InvalidDataException("OData count response is not a non-negative Int32.");
    }

    internal async Task<long> LongCount(CancellationToken cancellationToken)
    {
        if (_skip.HasValue || _take.HasValue || _expand.Length != 0)
            throw new NotSupportedException("OData scalar Count does not support paging or eager loading.");
        using var deadline = new CancellationTokenSource(_context.ReadDeadline);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        byte[] bytes;
        try
        {
            bytes = await _context.Read(UriFor(true, null, null), operation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("OData read deadline exceeded.");
        }
        if (!long.TryParse(Encoding.UTF8.GetString(bytes), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count < 0)
            throw new InvalidDataException("OData count response is not a non-negative integer.");
        return count;
    }

    /// <summary>Checks existence with a bounded server request, without materializing an entity.</summary>
    public async Task<bool> Any(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_expand.Length != 0)
            throw new NotSupportedException("OData Any does not support eager loading.");
        return _take != 0 && (await WebResult.Collect(_context, UriFor(false, 1, null), 1,
            static (_, _, _, _) => ValueTask.FromResult(true), cancellationToken).ConfigureAwait(false)).Count != 0;
    }

    private Uri UriFor(bool count, int? take, string? select)
    {
        var options = new List<string>();
        Add("filter", _filters.Length == 0 ? null : string.Join(" and ", _filters));
        Add("search", _search);
        if (!count)
        {
            Add("orderby", _order);
            Add("skip", _skip?.ToString(CultureInfo.InvariantCulture));
            Add("top", take?.ToString(CultureInfo.InvariantCulture));
            Add("select", select);
            Add("expand", _expand.Length == 0 ? null : WebExpansion.Render(_expand));
        }
        return _context.RequestUri(_map.Set + (count ? "/$count" : "") + (options.Count == 0 ? "" : "?" + string.Join('&', options)));

        void Add(string option, string? value)
        {
            if (value is not null)
                options.Add("$" + option + "=" + Uri.EscapeDataString(value));
        }
    }

    private (System.Reflection.PropertyInfo Property, string Name) Field(LambdaExpression lambda)
    {
        var body = lambda.Body is UnaryExpression { NodeType: ExpressionType.Convert, Type: var type, Method: null } box
            && type == typeof(object) ? box.Operand : lambda.Body;
        return lambda.Parameters.Count == 1 && body is MemberExpression member && member.Expression == lambda.Parameters[0]
            ? _map.Resolve(member.Member) : throw new NotSupportedException("Expected a mapped OData property selector.");
    }

    private void BeforePaging()
    {
        if (_skip.HasValue || _take.HasValue)
            throw new NotSupportedException("OData filtering, searching or ordering after paging is not supported.");
    }

    private static NotSupportedException UnsupportedProjection() => new("OData Select supports only mapped scalar fields.");
}

/// <summary>A read-only projection of mapped OData fields.</summary>
public sealed class WebProjection<TResult>
{
    private readonly Func<CancellationToken, Task<List<TResult>>> _collect;

    internal WebProjection(Func<CancellationToken, Task<List<TResult>>> collect) => _collect = collect;

    /// <summary>Reads the projected rows.</summary>
    public Task<List<TResult>> ToList(CancellationToken cancellationToken = default) => _collect(cancellationToken);
}
