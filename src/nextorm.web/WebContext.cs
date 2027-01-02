using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace NextORM.Core;

/// <summary>Reads entities from an OData v4 service using standard Nextorm entity metadata.</summary>
public sealed partial class WebContext : IDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _root;
    internal TimeSpan ReadDeadline { get; }
    internal int MaterializationLimit { get; }
    internal bool Supports401 { get; }
    internal IEntityMetadataProvider MetadataProvider { get; init; } = new DefaultEntityMetadataProvider();
    internal INamingConvention? NamingConvention { get; init; }

    /// <summary>Sends initial query options in the body of OData 4.01 POST requests to /$query.</summary>
    public bool UseQueryBody
    {
        get;
        init
        {
            if (value && !Supports401)
                throw new NotSupportedException("OData /$query requires OData 4.01.");
            field = value;
        }
    }

    /// <summary>Creates a context for a trusted service root. Automatic redirects and cookies are disabled.</summary>
    public WebContext(Uri serviceRoot) : this(serviceRoot, TimeSpan.FromSeconds(60), 10_000)
    {
    }

    /// <summary>Creates a context targeting OData 4.0 or 4.01.</summary>
    public WebContext(Uri serviceRoot, Version protocolVersion) : this(serviceRoot, TimeSpan.FromSeconds(60), 10_000,
        protocolVersion ?? throw new ArgumentNullException(nameof(protocolVersion)))
    {
    }

    internal WebContext(Uri serviceRoot, TimeSpan readDeadline, int materializationLimit, Version? protocolVersion = null)
    {
        ArgumentNullException.ThrowIfNull(serviceRoot);
        var version = protocolVersion?.ToString();
        if (version is not (null or "4.0" or "4.1"))
            throw new ArgumentOutOfRangeException(nameof(protocolVersion), "Expected OData version 4.0 or 4.01.");
        Supports401 = version == "4.1";
        if (!serviceRoot.IsAbsoluteUri || serviceRoot.Scheme is not ("http" or "https") ||
            serviceRoot.UserInfo.Length != 0 || serviceRoot.Query.Length != 0 || serviceRoot.Fragment.Length != 0)
            throw new ArgumentException("Expected an HTTP(S) OData service root without credentials, query or fragment.", nameof(serviceRoot));
        _root = new Uri(serviceRoot.AbsoluteUri.TrimEnd('/') + "/");
        ReadDeadline = readDeadline;
        MaterializationLimit = materializationLimit;
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false })
        {
            MaxResponseContentBufferSize = 16 * 1024 * 1024
        };
        var header = Supports401 ? "4.01" : "4.0";
        _client.DefaultRequestHeaders.Add("OData-Version", header);
        _client.DefaultRequestHeaders.Add("OData-MaxVersion", header);
    }

    /// <summary>Starts a typed read-only query.</summary>
    public WebQuery<TEntity> From<TEntity>() where TEntity : class, new() => new(this, Mapping(typeof(TEntity)));

    /// <summary>Reads an OData resource by service-relative path, returning its response body.</summary>
    /// <remarks>Supply a URL-escaped path when it contains reserved characters, and pass option values unescaped.</remarks>
    public Task<byte[]> ReadResource(string path, IReadOnlyDictionary<string, string> options,
        CancellationToken cancellationToken = default)
    {
        var request = QueryRequest(ResourcePath(path), EncodeOptions(options));
        return ReadWithDeadline(request, cancellationToken);
    }

    /// <summary>Streams a JSON collection resource across continuation pages.</summary>
    /// <remarks>Use response property names on the item type, or use <see cref="JsonElement"/> for dynamic results.</remarks>
    public IAsyncEnumerable<TResult> ReadCollection<TResult>(string path, IReadOnlyDictionary<string, string> options,
        CancellationToken cancellationToken = default) => ReadCollection<TResult>(path, options, null, cancellationToken);

    internal IAsyncEnumerable<TResult> ReadCollection<TResult>(string path, IReadOnlyDictionary<string, string> options,
        bool? useQueryBody, CancellationToken cancellationToken)
    {
        var request = QueryRequest(ResourcePath(path), EncodeOptions(options), useQueryBody);
        return WebResult.Stream(this, request, null, static (row, _, _, _) => ValueTask.FromResult(row.Deserialize<TResult>()!),
            cancellationToken, trustedResourcePath: request.Url.AbsolutePath);
    }

    /// <summary>Disposes the owned HTTP client.</summary>
    public void Dispose() => _client.Dispose();

    internal WebMapping Mapping(Type type)
    {
        var metadata = MetadataProvider.GetMetadata(type, MappingVariant.Default);
        var set = metadata.TableName ?? throw new NotSupportedException($"No OData entity set for '{type.Name}'.");
        if (metadata.IsTableNameAuto && NamingConvention is { } convention)
            set = convention.TableName(set, type.IsInterface);

        var properties = new List<(PropertyInfo Property, string Name)>();
        foreach (var property in metadata.Properties)
        {
            var name = property.IsColumnNameAuto && NamingConvention is { } naming
                ? naming.ColumnName(property.ColumnName)
                : property.ColumnName;
            properties.Add((property.PropertyInfo, WebMapping.ValidateName(name)));
        }
        foreach (var relationship in metadata.Relationships)
        {
            if (relationship.Navigation is { } navigation)
            {
                var name = MetadataProvider.GetColumnName(navigation, MappingVariant.Default, NamingConvention);
                properties.Add((navigation, WebMapping.ValidateName(name)));
            }
        }
        return new WebMapping(WebMapping.ValidateName(set), type, properties.ToArray());
    }

    internal Uri RequestUri(string relative) => new(_root, relative);

    internal WebReadRequest QueryRequest(Uri resource, string query, bool? useQueryBody = null)
    {
        if (!(useQueryBody ?? (UseQueryBody && query.Length != 0)))
            return new(WithQuery(resource, query), null);
        if (!Supports401)
            throw new NotSupportedException("OData /$query requires OData 4.01.");
        return new(resource, query);
    }

    private Uri ResourcePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith('/') || path.IndexOfAny(['?', '#', '\\']) >= 0 || Uri.TryCreate(path, UriKind.Absolute, out _) ||
            !Uri.TryCreate(_root, path, out var uri) || !IsWithinRoot(uri) ||
            path.Split('/').Any(static segment => Uri.UnescapeDataString(segment) is "." or ".."))
            throw new ArgumentException("Expected an OData resource path relative to the service root.", nameof(path));
        return uri;
    }

    private static string EncodeOptions(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var query = new List<string>(options.Count);
        foreach (var (name, value) in options)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(value);
            WebMapping.ValidateName(name[0] is '$' or '@' ? name[1..] : name);
            query.Add(name + "=" + Uri.EscapeDataString(value));
        }
        return string.Join('&', query);
    }

    private static Uri WithQuery(Uri uri, string query) =>
        query.Length == 0 ? uri : new UriBuilder(uri) { Query = query }.Uri;

    internal Uri Continuation(Uri page, string link, string? trustedResourcePath = null)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(page, link, out var uri) || !IsWithinRoot(uri) ||
            (uri.AbsolutePath != trustedResourcePath && !IsContinuationPath(uri.AbsolutePath)))
            throw new InvalidDataException("OData continuation is outside the configured service root or is invalid.");
        return uri;
    }

    private bool IsWithinRoot(Uri uri) => uri.Scheme == _root.Scheme && uri.IdnHost == _root.IdnHost &&
        uri.Port == _root.Port && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        uri.AbsolutePath.StartsWith(_root.AbsolutePath, StringComparison.Ordinal);

    private static bool IsContinuationPath(string path) => !path.Contains('%') && !path.Contains('\\') &&
        !path.Split('/').Any(static segment => segment.StartsWith('$'));

    internal Task<byte[]> ReadWithDeadline(WebReadRequest request, CancellationToken cancellationToken) =>
        WithDeadline(token => ReadInitial(request, token), cancellationToken);

    private async Task<TResult> WithDeadline<TResult>(Func<CancellationToken, Task<TResult>> read, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(ReadDeadline);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            operation.Token.ThrowIfCancellationRequested();
            return await read(operation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("OData read deadline exceeded.");
        }
    }

    internal Task<byte[]> ReadInitial(WebReadRequest request, CancellationToken token) =>
        request.QueryBody is { } query ? ReadQueryBody(request.RequestUrl, query, token) : Read(request.Url, token);

    private async Task<byte[]> ReadQueryBody(Uri url, string query, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(query, Encoding.UTF8, "text/plain")
        };
        using var response = await Send(request, token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }

    internal async Task<byte[]> Read(Uri uri, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await Send(request, token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken token)
    {
        var response = await _client.SendAsync(request, token).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;
        var status = response.StatusCode;
        response.Dispose();
        throw new HttpRequestException($"OData service rejected the read (HTTP {(int)status}).", null, status);
    }
}

internal readonly record struct WebReadRequest(Uri Url, string? QueryBody)
{
    internal Uri RequestUrl => QueryBody is null ? Url : new Uri(Url.AbsoluteUri.TrimEnd('/') + "/$query");
}

internal sealed class WebMapping(string set, Type type, (PropertyInfo Property, string Name)[] properties)
{
    internal string Set { get; } = set;
    internal Type Type { get; } = type;
    internal (PropertyInfo Property, string Name)[] Properties { get; } = properties;

    internal (PropertyInfo Property, string Name) Resolve(MemberInfo member)
    {
        foreach (var pair in Properties)
            if (pair.Property == member)
                return pair;
        throw new NotSupportedException($"'{member.Name}' is not a mapped OData property or navigation.");
    }

    internal static string ValidateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
            name.Any(static c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Expected an OData identifier.", nameof(name));
        return name;
    }
}
