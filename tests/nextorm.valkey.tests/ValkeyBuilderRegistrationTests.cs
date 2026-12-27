using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using Valkey.Glide;
using Xunit;

namespace NextORM.Valkey.Tests;

// DCX-003-VALKEY: the Valkey context is registered on DataSessionBuilder (UseValkey, assigning
// Factory) and created through CreateDataSession; the builder-created context runs a
// representative query through the registered scripted transport, validation and
// disposal/ownership semantics match direct construction, and every builder option category is
// applied or explicitly refused. GlideClient cannot be constructed without a server, so the
// public (GlideClient, ownsClient) overload is covered by its validation equivalence with the
// direct constructor plus the shared internal transport seam the registration factory builds on.
public sealed class ValkeyBuilderRegistrationTests
{
    private sealed class NoopQueryInterceptor : IQueryInterceptor
    {
    }

    private sealed class NoopPreparationInterceptor : IQueryPreparationInterceptor
    {
        public void OnPreparation(in QueryPreparationObservation observation)
        {
        }
    }

    private sealed class NoopEntityAccessPolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession) => false;
    }

    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        public List<string> Categories { get; } = [];

        public ILogger CreateLogger(string categoryName)
        {
            Categories.Add(categoryName);
            return NullLogger.Instance;
        }

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class NullLogger : ILogger
    {
        public static NullLogger Instance { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }
    }

    public sealed class Document
    {
        public string Text { get; set; } = "";
        public long Sequence { get; set; }
    }

    private sealed class ScriptedTransport : IValkeyTransport
    {
        internal SearchRequest? LastRequest { get; private set; }
        internal int SearchCalls { get; private set; }

        public ValueTask<ValkeyIndexSchema> Schema(string index, CancellationToken cancellationToken)
            => ValueTask.FromResult(new ValkeyIndexSchema(index, ValkeyStorageKind.Hash,
                new Dictionary<string, ValkeySchemaField>
                {
                    ["body"] = new("text", ValkeyFieldKind.Text, true, false),
                    ["seq"] = new("sequence", ValkeyFieldKind.Numeric, true, false),
                }));

        public ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            SearchCalls++;
            return ValueTask.FromResult(new SearchPage(1, request.Count == 0 ? [] :
                [new("item:1"u8.ToArray(), 0.25, new Dictionary<string, object?>
                {
                    ["body"] = "hello"u8.ToArray(),
                })]));
        }

        public ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
            string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<IReadOnlyDictionary<string, object?>>>([]);
    }

    private static EntityBuilder<Document> FromText(ValkeyDataSession context) =>
        context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Text).HasValkeyField("body", "text", ValkeyFieldKind.Text);
        });

    [Fact]
    public void BuilderCreatesValkeyContextThroughFactory_AndRunsRepresentativeQueryThroughRegisteredTransport()
    {
        var transport = new ScriptedTransport();
        var builder = new DataSessionBuilder();
        builder.UseValkey(transport).Should().BeSameAs(builder);
        builder.SessionFactory.Should().NotBeNull("UseValkey assigns the builder Factory (DCX-003-VALKEY)");

        using var context = (ValkeyDataSession)builder.CreateDataSession();
        FromText(context).Select(row => row.Text).ToList().Should().Equal("hello");

        transport.SearchCalls.Should().Be(1);
        transport.LastRequest!.Index.Should().Be("documents");
    }

    [Fact]
    public void PublicUseValkey_NullClientValidationMatchesDirectConstruction()
    {
        var direct = () => new ValkeyDataSession((GlideClient)null!, ownsClient: true);
        direct.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("client");

        var builder = new DataSessionBuilder();
        var registered = () => builder.UseValkey((GlideClient)null!, ownsClient: true);
        registered.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("client");

        var nullBuilder = () => ValkeyDataSessionOptionsBuilderExtensions.UseValkey(null!, (GlideClient)null!, ownsClient: false);
        nullBuilder.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("builder");
    }

    [Fact]
    public void DirectConstruction_IsPreservedWithDefaults()
    {
        using var context = new ValkeyDataSession(new ScriptedTransport());
        context.QueryCacheEnabled.Should().BeTrue();
        context.LogSensitiveData.Should().BeFalse();
        context.Logger.Should().BeNull();
        context.CommandLogger.Should().BeNull();

        FromText(context).Select(row => row.Text).ToList().Should().Equal("hello");
    }

    [Fact]
    public void BuilderOptions_LoggerFactorySensitiveDataAndQueryCache_AreApplied()
    {
        var loggerFactory = new RecordingLoggerFactory();
        var builder = new DataSessionBuilder().UseValkey(new ScriptedTransport());
        builder.UseLoggerFactory(loggerFactory).LogSensitiveData(true).UseQueryCache(enabled: false);

        using var context = (ValkeyDataSession)builder.CreateDataSession();

        context.QueryCacheEnabled.Should().BeFalse();
        context.LogSensitiveData.Should().BeTrue();
        context.Logger.Should().NotBeNull();
        context.CommandLogger.Should().NotBeNull();
        loggerFactory.Categories.Should().Contain(c => c.Contains(nameof(ValkeyDataSession)));
    }

    [Theory]
    [InlineData("query interceptors")]
    [InlineData("preparation interceptors")]
    [InlineData("entity access policies")]
    [InlineData("command timeout")]
    [InlineData("naming convention")]
    [InlineData("identifier quoting")]
    [InlineData("SQL keyword case")]
    [InlineData("multiline batch SQL")]
    public void BuilderOptions_UnsupportedConfiguredOptions_AreRefusedAtCreation(string refusedOption)
    {
        var builder = new DataSessionBuilder().UseValkey(new ScriptedTransport());
        switch (refusedOption)
        {
            case "query interceptors":
                builder.AddInterceptor(new NoopQueryInterceptor());
                break;
            case "preparation interceptors":
                builder.AddPreparationInterceptor(new NoopPreparationInterceptor());
                break;
            case "entity access policies":
                builder.AddEntityAccessPolicy(new NoopEntityAccessPolicy());
                break;
            case "command timeout":
                builder.UseCommandTimeout(5);
                break;
            case "naming convention":
                builder.UseNamingConvention(SnakeCaseNamingConvention.Instance);
                break;
            case "identifier quoting":
                builder.UseQuotedIdentifiers();
                break;
            case "SQL keyword case":
                builder.UseKeywordCase(KeywordCase.Upper);
                break;
            case "multiline batch SQL":
                builder.UseMultilineBatchSql();
                break;
        }

        var act = () => builder.CreateDataSession();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*Valkey*{refusedOption}*no configured option is silently ignored*");
    }

    [Fact]
    public async Task Disposal_BuilderCreatedMatchesDirect_SyncAsyncIdempotentAndNoTransportCallsAfterDispose()
    {
        var events = new List<string>();

        // Direct construction (sync dispose).
        var directTransport = new ScriptedTransport();
        var direct = new ValkeyDataSession(directTransport);
        FromText(direct).Count().Should().Be(1);
        direct.Dispose();
        FluentActions.Invoking(() => FromText(direct).Count()).Should().Throw<ObjectDisposedException>();
        events.Add($"direct-sync:search={directTransport.SearchCalls}");
        FluentActions.Invoking(() => direct.Dispose()).Should().NotThrow();
        await direct.DisposeAsync();
        events.Add($"direct-sync+async:search={directTransport.SearchCalls}");

        // Builder-created through the registration factory (async dispose first).
        var builderTransport = new ScriptedTransport();
        var builderCreated = (ValkeyDataSession)new DataSessionBuilder()
            .UseValkey(builderTransport)
            .CreateDataSession();
        FromText(builderCreated).Count().Should().Be(1);
        await builderCreated.DisposeAsync();
        FluentActions.Invoking(() => FromText(builderCreated).Count()).Should().Throw<ObjectDisposedException>();
        events.Add($"builder-async:search={builderTransport.SearchCalls}");
        FluentActions.Invoking(() => builderCreated.Dispose()).Should().NotThrow();
        await builderCreated.DisposeAsync();
        events.Add($"builder-async+sync:search={builderTransport.SearchCalls}");

        events.Should().Equal(
            "direct-sync:search=1",
            "direct-sync+async:search=1",
            "builder-async:search=1",
            "builder-async+sync:search=1");
    }
}
