using FluentAssertions;
using Microsoft.Extensions.Logging;

namespace NextORM.Core.Tests;

/// <summary>
/// DCX-003-MEM: the in-memory context is registered on <see cref="DataSessionBuilder"/>
/// (<c>UseInMemoryContext</c>, assigning <see cref="DataSessionBuilder.SessionFactory"/>) and created
/// through <see cref="DataSessionBuilder.CreateDataSession"/>; builder-created contexts run
/// representative seeded queries, validation and disposal match direct construction, and every
/// builder option category is applied or explicitly refused (never silently dropped).
/// </summary>
public class InMemoryBuilderRegistrationTests
{
    private sealed class NoopQueryInterceptor : IQueryInterceptor
    {
    }

    private sealed class NoopConnectionInterceptor : IConnectionInterceptor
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

    private static InMemoryDataSession CreateBuilderContext(Action<DataSessionBuilder>? configure = null)
    {
        var builder = new DataSessionBuilder().UseInMemoryContext();
        configure?.Invoke(builder);
        return (InMemoryDataSession)builder.CreateDataSession();
    }

    [Fact]
    public void BuilderCreatesInMemoryContextThroughFactory_AndRunsRepresentativeSeededQuery()
    {
        var builder = new DataSessionBuilder();
        builder.UseInMemoryContext().Should().BeSameAs(builder);
        builder.SessionFactory.Should().NotBeNull("UseInMemoryContext assigns the builder Factory (DCX-003-MEM)");

        using var context = (InMemoryDataSession)builder.CreateDataSession();
        context.From<SimpleEntity>().WithData(new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        });

        context.From<SimpleEntity>().Where(it => it.Id >= 2).Select(it => it.Id).ToList()
            .Should().Equal(2, 3);
        context.From<SimpleEntity>().Count().Should().Be(3);
    }

    [Fact]
    public void UseInMemoryContext_NullBuilder_ThrowsLikeOtherRegistrations()
    {
        var act = () => InMemoryDataSessionBuilderExtensions.UseInMemoryContext(null!);

        act.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("builder");
    }

    [Fact]
    public void DirectConstruction_IsPreservedWithDefaults()
    {
        using var context = new InMemoryDataSession();
        context.Logger.Should().BeNull();
        context.CommandLogger.Should().BeNull();
        context.QueryCacheEnabled.Should().BeTrue();

        context.From<SimpleEntity>().WithData(new[] { new SimpleEntity { Id = 7 } });
        context.From<SimpleEntity>().Select(it => it.Id).Single().Should().Be(7);
    }

    [Fact]
    public void BuilderOptions_LoggerFactoryAndQueryCache_AreApplied()
    {
        var loggerFactory = new RecordingLoggerFactory();
        using var context = CreateBuilderContext(builder => builder
            .UseLoggerFactory(loggerFactory)
            .UseQueryCache(enabled: false));

        context.QueryCacheEnabled.Should().BeFalse();
        context.Logger.Should().NotBeNull();
        context.CommandLogger.Should().NotBeNull();
        loggerFactory.Categories.Should().Contain(c => c.Contains(nameof(InMemoryDataSession)));
    }

    [Fact]
    public void BuilderOptions_AbsentUnsupportedOptions_DoNotBlockCreation()
    {
        // No interceptors/timeout/naming configured: registration stays valid.
        using var context = CreateBuilderContext();
        context.Should().NotBeNull();
    }

    [Theory]
    [InlineData("query interceptors")]
    [InlineData("connection interceptors")]
    [InlineData("preparation interceptors")]
    [InlineData("entity access policies")]
    [InlineData("command timeout")]
    [InlineData("naming convention")]
    [InlineData("identifier quoting")]
    [InlineData("SQL keyword case")]
    [InlineData("multiline batch SQL")]
    [InlineData("eager-load mode")]
    public void BuilderOptions_UnsupportedConfiguredOptions_AreRefusedAtCreation(string refusedOption)
    {
        var builder = new DataSessionBuilder().UseInMemoryContext();
        switch (refusedOption)
        {
            case "query interceptors":
                builder.AddInterceptor(new NoopQueryInterceptor());
                break;
            case "connection interceptors":
                builder.AddInterceptor(new NoopConnectionInterceptor());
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
            case "eager-load mode":
                builder.UseEagerLoadMode(EagerLoadMode.SingleQuery);
                break;
        }

        var act = () => builder.CreateDataSession();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*in-memory*{refusedOption}*no configured option is silently ignored*");
    }

    [Fact]
    public async Task Disposal_BuilderCreatedMatchesDirect_SyncAsyncAndIdempotent()
    {
        var events = new List<string>();

        var direct = new InMemoryDataSession();
        direct.IsDisposed.Should().BeFalse();
        direct.Dispose();
        events.Add($"direct-sync:{direct.IsDisposed}");
        FluentActions.Invoking(() => direct.Dispose()).Should().NotThrow("direct disposal is idempotent");
        await direct.DisposeAsync();
        events.Add($"direct-async-after-sync:{direct.IsDisposed}");

        var builderCreated = CreateBuilderContext();
        builderCreated.IsDisposed.Should().BeFalse();
        await builderCreated.DisposeAsync();
        events.Add($"builder-async:{builderCreated.IsDisposed}");
        FluentActions.Invoking(() => builderCreated.Dispose()).Should().NotThrow("builder-created disposal is idempotent");
        await builderCreated.DisposeAsync();
        events.Add($"builder-async-after-sync:{builderCreated.IsDisposed}");

        events.Should().Equal(
            "direct-sync:True",
            "direct-async-after-sync:True",
            "builder-async:True",
            "builder-async-after-sync:True");
    }
}
