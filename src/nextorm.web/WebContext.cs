using System.Net.Http;
using System.Reflection;

namespace NextORM.Core;

/// <summary>Reads entities from an OData v4 service using standard Nextorm entity metadata.</summary>
public sealed class WebContext : IDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _root;
    internal TimeSpan ReadDeadline { get; }
    internal int MaterializationLimit { get; }
    internal IEntityMetadataProvider MetadataProvider { get; init; } = new DefaultEntityMetadataProvider();
    internal INamingConvention? NamingConvention { get; init; }

    /// <summary>Creates a context for a trusted service root. Automatic redirects and cookies are disabled.</summary>
    public WebContext(Uri serviceRoot) : this(serviceRoot, TimeSpan.FromSeconds(60), 10_000)
    {
    }

    internal WebContext(Uri serviceRoot, TimeSpan readDeadline, int materializationLimit)
    {
        ArgumentNullException.ThrowIfNull(serviceRoot);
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
        _client.DefaultRequestHeaders.Add("OData-Version", "4.0");
        _client.DefaultRequestHeaders.Add("OData-MaxVersion", "4.0");
    }

    /// <summary>Starts a typed read-only query.</summary>
    public WebQuery<TEntity> From<TEntity>() where TEntity : class, new() => new(this, Mapping(typeof(TEntity)));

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

    internal Uri Continuation(Uri page, string link)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(page, link, out var uri) || !IsServiceUri(uri))
            throw new InvalidDataException("OData continuation is outside the configured service root or is invalid.");
        return uri;
    }

    private bool IsServiceUri(Uri uri) => uri.Scheme == _root.Scheme && uri.IdnHost == _root.IdnHost &&
        uri.Port == _root.Port && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        uri.AbsolutePath.StartsWith(_root.AbsolutePath, StringComparison.Ordinal) &&
        !uri.AbsolutePath.Contains('%') && !uri.AbsolutePath.Contains('\\') &&
        !uri.AbsolutePath.Split('/').Any(static s => s.StartsWith('$'));

    internal async Task<byte[]> Read(Uri uri, CancellationToken token)
    {
        // The service is trusted to provide data within its own root, not to choose another destination.
        // Count is the only provider-generated request with a $ path segment.
        using var response = await _client.GetAsync(uri, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"OData service rejected the read (HTTP {(int)response.StatusCode}).", null, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }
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
