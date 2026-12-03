using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace NextORM.Core;

internal sealed record WebExpansion(PropertyInfo Property, string Name, WebMapping Mapping, WebExpansion[] Children,
    Func<IList>? CollectionFactory)
{
    internal static string Render(WebExpansion[] expansions) => string.Join(',', expansions.Select(static e =>
        e.Children.Length == 0 ? e.Name : e.Name + "($expand=" + Render(e.Children) + ")"));
}

internal static class WebResult
{
    internal static async Task<List<T>> Collect<T>(WebContext context, Uri url, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize, CancellationToken token)
    {
        var result = new List<T>();
        await foreach (var row in Stream(context, url, take, materialize, token).ConfigureAwait(false))
            result.Add(row);
        return result;
    }

    internal static async IAsyncEnumerable<T> Stream<T>(WebContext context, Uri url, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (take == 0)
            yield break;

        using var deadline = new CancellationTokenSource(context.ReadDeadline);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var pages = ReadPages(context, url, take, materialize, operation.Token).GetAsyncEnumerator();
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

    private static async IAsyncEnumerable<T> ReadPages<T>(WebContext context, Uri url, int? take,
        Func<JsonElement, Uri, WebReadBudget, CancellationToken, ValueTask<T>> materialize,
        [EnumeratorCancellation] CancellationToken token)
    {
        var count = 0;
        var budget = new WebReadBudget(context.MaterializationLimit);
        var pages = new HashSet<Uri>();
        while (true)
        {
            using var document = await Page(context, url, pages, budget, token).ConfigureAwait(false);
            foreach (var item in Required(document.RootElement, "value").EnumerateArray())
            {
                budget.StartMaterialization(token);
                var row = await materialize(item, url, budget, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                yield return row;
                if (++count == take)
                    yield break;
            }
            var next = Next(context, document.RootElement, null, url);
            token.ThrowIfCancellationRequested();
            if (next is null)
                yield break;
            url = next;
        }
    }

    internal static object? FieldValue(JsonElement row, string name, Type type)
    {
        var value = Required(row, name).Deserialize(type);
        if (value is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            throw new InvalidDataException($"OData response returned null for '{name}'.");
        return value;
    }

    internal static async ValueTask<object> Entity(WebContext context, WebMapping mapping, WebExpansion[] expansions,
        JsonElement row, Uri url, WebReadBudget budget, CancellationToken token)
    {
        var result = Activator.CreateInstance(mapping.Type)!;
        foreach (var (property, name) in mapping.Properties)
        {
            token.ThrowIfCancellationRequested();
            if (WebFilter.IsScalar(property.PropertyType) && property.SetMethod is { IsPublic: true })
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
        return Entity(context, expansion.Mapping, expansion.Children, row, url, budget, token);
    }

    private static JsonElement Required(JsonElement entry, string name) => entry.TryGetProperty(name, out var value)
        ? value : throw new InvalidDataException($"OData response is missing '{name}'.");

    private static Uri? Next(WebContext context, JsonElement entry, string? property, Uri page)
    {
        if (!entry.TryGetProperty(property + "@odata.nextLink", out var value))
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("OData continuation is not a URL string.");
        return context.Continuation(page, value.GetString()!);
    }

    private static async Task<JsonDocument> Page(WebContext context, Uri url, HashSet<Uri> pages, WebReadBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!pages.Add(url))
            throw new InvalidDataException("OData continuation is cyclic.");
        budget.StartPage();
        var bytes = await context.Read(url, token).ConfigureAwait(false);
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
