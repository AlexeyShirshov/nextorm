using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Xml;

namespace NextORM.Core;

internal sealed record WebExpansion(PropertyInfo Property, string Name, WebMapping Mapping, WebExpansion[] Children,
    Func<IList>? CollectionFactory, Func<WebCollectionOptions>? CollectionOptions, string[]? Fields)
{
    internal static string Render(WebExpansion[] expansions) => string.Join(',', expansions.Select(static expansion =>
    {
        var options = new List<string>();
        if (expansion.CollectionOptions is { } collectionOptions)
        {
            var collection = collectionOptions();
            if (collection.Search is { } search)
                WebCollectionOptions.ValidateNestedSearch(search);
            foreach (var (name, value) in collection.Values())
                if (value is not null)
                    options.Add("$" + name + "=" + value);
        }
        if (expansion.Children.Length != 0)
            options.Add("$expand=" + Render(expansion.Children));
        if (expansion.Fields is { } fields)
            options.Add("$select=" + string.Join(',', fields));
        return options.Count == 0 ? expansion.Name : expansion.Name + "(" + string.Join(';', options) + ")";
    }));
}

internal static class WebResult
{
    internal static async Task<List<T>> Collect<T>(WebContext context, WebReadRequest request, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize, CancellationToken token,
        Action<JsonElement>? firstPage = null, byte[]? initialPayload = null, WebReadBudget? sharedBudget = null)
    {
        var result = new List<T>();
        await foreach (var row in Stream(context, request, take, materialize, token, firstPage,
            initialPayload: initialPayload, sharedBudget: sharedBudget).ConfigureAwait(false))
            result.Add(row);
        return result;
    }

    internal static async IAsyncEnumerable<T> Stream<T>(WebContext context, WebReadRequest request, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize,
        [EnumeratorCancellation] CancellationToken token, Action<JsonElement>? firstPage = null,
        string? trustedResourcePath = null, byte[]? initialPayload = null,
        WebReadBudget? sharedBudget = null)
    {
        token.ThrowIfCancellationRequested();
        if (take == 0 && firstPage is null)
            yield break;

        using var deadline = new CancellationTokenSource(context.ReadDeadline);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var pages = ReadPages(context, request, take, materialize, firstPage, trustedResourcePath, initialPayload,
            sharedBudget, operation.Token).GetAsyncEnumerator();
        await using var cleanup = pages.ConfigureAwait(false);
        while (true)
        {
            bool hasRow;
            try
            {
                hasRow = await pages.MoveNextAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("OData read deadline exceeded.");
            }
            if (!hasRow)
                yield break;
            yield return pages.Current;
        }
    }

    private static async IAsyncEnumerable<T> ReadPages<T>(WebContext context, WebReadRequest request, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize,
        Action<JsonElement>? firstPage,
        string? trustedResourcePath,
        byte[]? initialPayload,
        WebReadBudget? sharedBudget,
        [EnumeratorCancellation] CancellationToken token)
    {
        var count = 0;
        var budget = sharedBudget ?? new WebReadBudget(context.MaterializationLimit);
        var pages = new HashSet<Uri>();
        var url = request.Url;
        while (true)
        {
            using var document = await Page(context, url, pages, budget, token,
                queryBody: pages.Count == 0 ? request.QueryBody : null, initialPayload: initialPayload).ConfigureAwait(false);
            initialPayload = null;
            firstPage?.Invoke(document.RootElement);
            firstPage = null;
            if (take == 0)
                yield break;
            foreach (var item in Required(document.RootElement, "value").EnumerateArray())
            {
                budget.StartMaterialization(token);
                var row = await materialize(item, url, budget, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                yield return row;
                if (++count == take)
                    yield break;
            }
            var next = Next(context, document.RootElement, null, url, trustedResourcePath);
            token.ThrowIfCancellationRequested();
            if (next is null)
                yield break;
            url = next;
        }
    }

    internal static long Count(JsonElement page)
    {
        if ((!page.TryGetProperty("@odata.count", out var value) && !page.TryGetProperty("@count", out value)) ||
            value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var count) || count < 0)
            throw new InvalidDataException("OData response is missing a non-negative count.");
        return count;
    }

    internal static object? FieldValue(JsonElement row, string name, Type type)
    {
        var field = Required(row, name);
        var scalar = Nullable.GetUnderlyingType(type) ?? type;
        if (field.ValueKind == JsonValueKind.String)
        {
            var text = field.GetString()!;
            if (scalar == typeof(TimeSpan))
                return XmlConvert.ToTimeSpan(text);
            if (scalar == typeof(long))
                return XmlConvert.ToInt64(text);
            if (scalar == typeof(decimal))
                return XmlConvert.ToDecimal(text);
            if (scalar == typeof(double))
                return XmlConvert.ToDouble(text);
            if (scalar == typeof(float))
                return XmlConvert.ToSingle(text);
            if (scalar.IsEnum)
                return Enum.Parse(scalar, text);
        }
        var value = field.Deserialize(type);
        if (value is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            throw new InvalidDataException($"OData response returned null for '{name}'.");
        return value;
    }

    internal static Func<JsonElement, TResult> BindProjection<TResult>(LambdaExpression selector, Func<Expression, string> fieldName)
    {
        var row = Expression.Parameter(typeof(JsonElement));
        var body = selector.Body switch
        {
            NewExpression n when n.Arguments.Count > 0 => n.Update(n.Arguments.Select(Bind)),
            MemberInitExpression m when m.NewExpression.Arguments.Count == 0 && m.Bindings.Count != 0 =>
                m.Update(m.NewExpression, m.Bindings.Select(b => b is MemberAssignment a
                    ? a.Update(Bind(a.Expression)) : throw SourceDataContext.Unsupported())),
            _ => Bind(selector.Body)
        };
        return Expression.Lambda<Func<JsonElement, TResult>>(Expression.Convert(body, typeof(TResult)), row)
            .Compile(preferInterpretation: true);

        Expression Bind(Expression expression)
        {
            var name = fieldName(expression);
            var read = ((Func<JsonElement, string, Type, object?>)FieldValue).Method;
            return Expression.Convert(Expression.Call(read, row, Expression.Constant(name),
                Expression.Constant(expression.Type, typeof(Type))), expression.Type);
        }
    }

    internal static async ValueTask<object> Entity(WebContext context, WebMapping mapping, WebExpansion[] expansions,
        JsonElement row, Uri url, WebReadBudget budget, CancellationToken token, string[]? fields)
    {
        var result = Activator.CreateInstance(mapping.Type)!;
        foreach (var (property, name) in mapping.Properties)
        {
            token.ThrowIfCancellationRequested();
            if (WebFilter.IsScalar(property.PropertyType) && property.SetMethod is { IsPublic: true } &&
                (fields is null || fields.Contains(name, StringComparer.Ordinal)))
                property.SetValue(result, FieldValue(row, name, property.PropertyType));
        }
        foreach (var expansion in expansions)
        {
            token.ThrowIfCancellationRequested();
            var value = Required(row, expansion.Name);
            if (expansion.CollectionFactory is not { } create)
            {
                if (Next(context, row, expansion.Name, url) is not null)
                    throw new InvalidDataException("Unexpected continuation for an OData reference expansion.");
                var reference = value.ValueKind == JsonValueKind.Null ? null :
                    await ChildEntity(context, expansion, value, url, budget, token).ConfigureAwait(false);
                expansion.Property.SetValue(result, reference);
                continue;
            }
            var collection = create();
            await Append(value, url).ConfigureAwait(false);
            var next = Next(context, row, expansion.Name, url);
            var pages = new HashSet<Uri> { url };
            while (next is { } page)
            {
                using var document = await Page(context, page, pages, budget, token).ConfigureAwait(false);
                await Append(Required(document.RootElement, "value"), page).ConfigureAwait(false);
                next = Next(context, document.RootElement, null, page);
            }
            expansion.Property.SetValue(result, collection);

            async Task Append(JsonElement array, Uri page)
            {
                foreach (var child in array.EnumerateArray())
                    collection.Add(await ChildEntity(context, expansion, child, page, budget, token).ConfigureAwait(false));
            }
        }
        return result;
    }

    private static ValueTask<object> ChildEntity(WebContext context, WebExpansion expansion,
        JsonElement row, Uri url, WebReadBudget budget, CancellationToken token)
    {
        budget.StartMaterialization(token);
        return Entity(context, expansion.Mapping, expansion.Children, row, url, budget, token, expansion.Fields);
    }

    private static JsonElement Required(JsonElement entry, string name) => entry.TryGetProperty(name, out var value)
        ? value : throw new InvalidDataException($"OData response is missing '{name}'.");

    private static Uri? Next(WebContext context, JsonElement entry, string? property, Uri page, string? trustedResourcePath = null)
    {
        if (!entry.TryGetProperty(property + "@odata.nextLink", out var value) &&
            !entry.TryGetProperty(property + "@nextLink", out value))
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("OData continuation is not a URL string.");
        return context.Continuation(page, value.GetString()!, trustedResourcePath);
    }

    private static async Task<JsonDocument> Page(WebContext context, Uri url, HashSet<Uri> pages, WebReadBudget budget,
        CancellationToken token, string? queryBody = null, byte[]? initialPayload = null)
    {
        token.ThrowIfCancellationRequested();
        if (!pages.Add(url))
            throw new InvalidDataException("OData continuation is cyclic.");
        budget.StartPage();
        var bytes = initialPayload ?? await context.ReadInitial(new WebReadRequest(url, queryBody), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        budget.AddBytes(bytes.Length);
        return JsonDocument.Parse(bytes);
    }
}

// One budget for the root feed and every nested continuation in the operation.
internal sealed class WebReadBudget(int materializationLimit)
{
    private int _pages;
    private int _bytes;
    private int _materialized;

    internal void StartMaterialization(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (++_materialized > materializationLimit)
            throw new InvalidDataException("OData result exceeds the materialization limit.");
    }

    internal void StartPage()
    {
        if (++_pages > 10_000)
            throw new InvalidDataException("OData result exceeds the pagination limit.");
    }

    internal void AddBytes(int bytes)
    {
        _bytes += bytes;
        if (_bytes > 128 * 1024 * 1024)
            throw new InvalidDataException("OData result exceeds the response size limit.");
    }
}
