using System.Globalization;
using System.Collections;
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
    private readonly string[]? _fields;
    private readonly bool? _useQueryBody;

    internal WebQuery(WebContext context, WebMapping map) : this(context, map, [], null, null, null, null, []) { }

    private WebQuery(WebContext context, WebMapping map, string[] filters, string? order, string? search,
        int? skip, int? take, WebExpansion[] expand, string[]? fields = null, bool? useQueryBody = null) =>
        (_context, _map, _filters, _order, _search, _skip, _take, _expand, _fields, _useQueryBody) =
        (context, map, filters, order, search, skip, take, expand, fields, useQueryBody);

    /// <summary>Overrides whether the initial request uses POST to /$query or GET.</summary>
    public WebQuery<TEntity> WithQueryBody(bool enabled = true) =>
        new(_context, _map, _filters, _order, _search, _skip, _take, _expand, _fields, enabled);

    /// <summary>Filters rows on the service.</summary>
    public WebQuery<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        BeforePaging();
        return new(_context, _map, [.. _filters, new WebFilter(_context, _map, predicate.Parameters[0]).Render(predicate.Body)],
            _order, _search, _skip, _take, _expand, _fields, _useQueryBody);
    }

    /// <summary>Orders rows by a supported scalar expression on the service.</summary>
    public WebQuery<TEntity> OrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        BeforePaging();
        if (_order is not null)
            throw new NotSupportedException("Only one OData OrderBy is supported.");
        return new(_context, _map, _filters, WebCollectionOptions.SortKey(_context, _map, keySelector), _search, _skip, _take, _expand, _fields, _useQueryBody);
    }

    /// <summary>Sends a complete OData search expression to the service.</summary>
    public WebQuery<TEntity> Search(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        BeforePaging();
        if (_search is not null)
            throw new NotSupportedException("Only one OData Search expression is supported.");
        return new(_context, _map, _filters, _order, expression, _skip, _take, _expand, _fields, _useQueryBody);
    }

    /// <summary>Skips rows on the service, before Take.</summary>
    public WebQuery<TEntity> Skip(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (_take.HasValue)
            throw new NotSupportedException("OData Skip after Take is not supported.");
        return new(_context, _map, _filters, _order, _search, checked((_skip ?? 0) + count), _take, _expand, _fields, _useQueryBody);
    }

    /// <summary>Limits the number of rows returned.</summary>
    public WebQuery<TEntity> Take(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(_context, _map, _filters, _order, _search, _skip, Math.Min(_take ?? count, count), _expand, _fields, _useQueryBody);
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
        if (!ReferenceEquals(child._context, _context))
            throw new NotSupportedException("OData LoadWith requires a query for the mapped navigation.");
        if (child._useQueryBody is not null)
            throw new NotSupportedException("Set the OData request method on the parent LoadWith query.");
        var options = child.Options;
        if (!collection && !options.IsEmpty)
            throw new NotSupportedException("OData LoadWith query options require a collection navigation.");
        var expansion = new WebExpansion(property, name, map, child._expand,
            collection ? static () => new List<TChild>() : null,
            options.IsEmpty ? null : () => options, child._fields);
        return new(_context, _map, _filters, _order, _search, _skip, _take, [.. _expand, expansion], _fields, _useQueryBody);
    }

    /// <summary>Loads only the selected scalar properties into the entity, including inside LoadWith.</summary>
    public WebQuery<TEntity> SelectFields(params Expression<Func<TEntity, object?>>[] selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(selectors.Length);
        return new(_context, _map, _filters, _order, _search, _skip, _take, _expand,
            WebCollectionOptions.SelectFields(_map, selectors), _useQueryBody);
    }

    /// <summary>Projects mapped fields and supported scalar expressions on the service.</summary>
    public WebProjection<TResult> Select<TResult>(Expression<Func<TEntity, TResult>> selector)
    {
        var projection = BindProjection<TResult>(selector);
        return new(token => WebResult.Collect(_context, RequestFor(false, _take, projection.Fields, projection.Compute?.Invoke()),
            _take, (item, _, _, _) => ValueTask.FromResult(projection.Project(item)), token));
    }

    internal IAsyncEnumerable<TResult> StreamProjection<TResult>(string fields, string? compute, Func<JsonElement, TResult> project,
        CancellationToken token) => WebResult.Stream(_context, RequestFor(false, _take, fields, compute), _take,
        (item, _, _, _) => ValueTask.FromResult(project(item)), token);

    internal (string Fields, Func<string>? Compute, Func<JsonElement, TResult> Project) BindProjection<TResult>(LambdaExpression selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_expand.Length != 0)
            throw new NotSupportedException("OData Select with LoadWith is not supported.");
        var fields = new List<string>();
        var computed = new List<(Expression Expression, string Alias)>();
        var filter = new WebFilter(_context, _map, selector.Parameters[0]);
        var aliasIndex = 0;
        var project = WebResult.BindProjection<TResult>(selector, Bind);
        return (string.Join(',', fields.Distinct(StringComparer.Ordinal)), computed.Count == 0 ? null : RenderCompute, project);

        string RenderCompute() => string.Join(',', computed.Select(item => filter.Render(item.Expression) + " as " + item.Alias));

        string Bind(Expression expression)
        {
            if (!WebFilter.IsScalar(expression.Type))
                throw UnsupportedProjection();
            string name;
            if (expression is MemberExpression { Member: System.Reflection.PropertyInfo property } member &&
                member.Expression == selector.Parameters[0])
                name = _map.Resolve(property).Name;
            else
            {
                // Reserve aliases across the mapping, including fields visited later in the projection.
                do
                    name = "NextormComputed" + (aliasIndex++).ToString(CultureInfo.InvariantCulture);
                while (_map.Properties.Any(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase)));
                _ = filter.Render(expression);
                computed.Add((expression, name));
            }
            fields.Add(name);
            return name;
        }
    }

    /// <summary>Reads the projected entity list, including all required continuation pages.</summary>
    public Task<List<TEntity>> ToList(CancellationToken cancellationToken = default) =>
        WebResult.Collect(_context, RequestFor(false, _take, null), _take,
            async (item, url, budget, token) => (TEntity)await WebResult.Entity(_context, _map, _expand, item, url, budget, token, _fields).ConfigureAwait(false),
            cancellationToken);

    /// <summary>Reads the rows and the total matching count before Skip and Take in the same request.</summary>
    public async Task<(IReadOnlyList<TEntity> Rows, long TotalCount)> ToListWithCount(CancellationToken cancellationToken = default)
    {
        long count = 0;
        var rows = await WebResult.Collect(_context, RequestFor(false, _take, null, includeCount: true), _take,
            async (item, url, budget, token) => (TEntity)await WebResult.Entity(_context, _map, _expand, item, url, budget, token, _fields)
                .ConfigureAwait(false), cancellationToken, page => count = WebResult.Count(page)).ConfigureAwait(false);
        return (rows, count);
    }

    /// <summary>Applies an OData aggregation pipeline and reads its dynamic result as mapped JSON objects.</summary>
    /// <remarks>Pass a trusted transformation expression. Existing Where filters run before the pipeline.</remarks>
    public WebProjection<TResult> Apply<TResult>(string transformation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transformation);
        if (_order is not null || _search is not null || _skip is not null || _take is not null || _expand.Length != 0 || _fields is not null)
            throw new NotSupportedException("Call Apply on an OData source configured only with Where.");
        if (Options.Filter is { } filter)
            transformation = "filter(" + filter + ")/" + transformation;
        var options = new Dictionary<string, string> { ["$apply"] = transformation };
        return new(async token =>
        {
            var rows = new List<TResult>();
            await foreach (var row in _context.ReadCollection<TResult>(_map.Set, options, _useQueryBody, token).ConfigureAwait(false))
                rows.Add(row);
            return rows;
        });
    }

    internal IAsyncEnumerable<TResult> StreamEntities<TResult>(CancellationToken token) =>
        WebResult.Stream(_context, RequestFor(false, _take, null), _take,
            async (item, url, budget, ct) => (TResult)await WebResult.Entity(_context, _map, _expand, item, url, budget, ct, _fields).ConfigureAwait(false),
            token);

    internal WebBatchRead BatchRead<TResult>((string Fields, Func<string>? Compute, Func<JsonElement, TResult> Project) selector)
    {
        var request = RequestFor(false, _take, selector.Fields, selector.Compute?.Invoke(), batch: true);
        return new(request, typeof(TResult), async (payload, budget, token) => await WebResult.Collect(
            _context, request, _take, Materialize, token, initialPayload: payload, sharedBudget: budget).ConfigureAwait(false));

        async ValueTask<TResult> Materialize(JsonElement item, Uri page, WebReadBudget budget, CancellationToken token) =>
            selector.Project is { } project ? project(item) :
            (TResult)await WebResult.Entity(_context, _map, _expand, item, page, budget, token, _fields).ConfigureAwait(false);
    }

    internal WebBatchRead BatchCount<TResult>(bool longCount) =>
        new(RequestFor(true, null, null, batch: true), typeof(TResult), (payload, budget, token) =>
        {
            budget.StartPage();
            budget.AddBytes(payload.Length);
            budget.StartMaterialization(token);
            var count = ParseCount(payload);
            object value = longCount ? (object)count : ToInt32Count(count);
            return Task.FromResult<IList>(new List<TResult> { (TResult)value });
        });

    internal WebQuery<TEntity> WithCommand(Expression? predicate, Sorting[]? sorting, Paging paging, WebQueryOptions? options)
    {
        var collection = WebCollectionOptions.Translate(_context, _map, predicate, sorting, paging, options?.Search);
        return new(_context, _map, collection.Filter is { } filter ? [filter] : [], collection.Order,
            collection.Search, collection.Skip, collection.Take, options?.Expansions ?? [],
            options?.Fields is { } fields ? WebCollectionOptions.SelectFields(_map, fields) : null, options?.UseQueryBody);
    }

    /// <summary>Reads the server's collection count for the filter and search.</summary>
    public async Task<int> Count(CancellationToken cancellationToken = default)
    {
        var count = await LongCount(cancellationToken).ConfigureAwait(false);
        return ToInt32Count(count);
    }

    internal async Task<long> LongCount(CancellationToken cancellationToken)
    {
        if (_skip.HasValue || _take.HasValue || _expand.Length != 0)
            throw new NotSupportedException("OData scalar Count does not support paging or eager loading.");
        var bytes = await _context.ReadWithDeadline(RequestFor(true, null, null), cancellationToken).ConfigureAwait(false);
        return ParseCount(bytes);
    }

    private static int ToInt32Count(long count) => count <= int.MaxValue ? (int)count :
        throw new InvalidDataException("OData count response is not a non-negative Int32.");

    private static long ParseCount(byte[] bytes)
    {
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
        return _take != 0 && (await WebResult.Collect(_context, RequestFor(false, 1, null), 1,
            static (_, _, _, _) => ValueTask.FromResult(true), cancellationToken).ConfigureAwait(false)).Count != 0;
    }

    private WebReadRequest RequestFor(bool count, int? take, string? select, string? compute = null,
        bool includeCount = false, bool batch = false)
    {
        var options = new List<string>();
        foreach (var (name, value) in (Options with { Take = take }).Values())
            if (!count || name is "filter" or "search")
                Add(name, value);
        if (!count)
        {
            Add("select", select ?? (_fields is null ? null : string.Join(',', _fields)));
            Add("compute", compute);
            Add("count", includeCount ? "true" : null);
            Add("expand", _expand.Length == 0 ? null : WebExpansion.Render(_expand));
        }
        return _context.QueryRequest(_context.RequestUri(_map.Set + (count ? "/$count" : "")),
            string.Join('&', options), _useQueryBody ?? (batch ? false : null));

        void Add(string option, string? value)
        {
            if (value is not null)
                options.Add("$" + option + "=" + Uri.EscapeDataString(value));
        }
    }

    private WebCollectionOptions Options =>
        new(_filters.Length == 0 ? null : string.Join(" and ", _filters), _search, _order, _skip, _take);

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

    private static NotSupportedException UnsupportedProjection() => new("OData Select requires a supported scalar projection.");
}

/// <summary>A read-only projection of mapped OData fields.</summary>
public sealed class WebProjection<TResult>
{
    private readonly Func<CancellationToken, Task<List<TResult>>> _collect;

    internal WebProjection(Func<CancellationToken, Task<List<TResult>>> collect) => _collect = collect;

    /// <summary>Reads the projected rows.</summary>
    public Task<List<TResult>> ToList(CancellationToken cancellationToken = default) => _collect(cancellationToken);
}
