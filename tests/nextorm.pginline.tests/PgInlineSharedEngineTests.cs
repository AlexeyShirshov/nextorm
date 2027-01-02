using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Pins the refcount behind shared PgInline engines: contexts for one data directory share a
/// single engine instance, the factory runs once per live key, and the engine is disposed when
/// the last acquisition for its key is released. The live engine round-trip is covered by the
/// integration suite; this pins the sharing arithmetic without an engine.
/// </summary>
public class PgInlineSharedEngineTests
{
    [Fact]
    public void Acquire_SameKeyTwice_ShouldOpenOnceAndReturnTheSameEngine()
    {
        var opens = 0;
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            opens++;
            return new FakeEngine(key);
        });

        var first = registry.Acquire("dir-a");
        var second = registry.Acquire("dir-a");

        opens.Should().Be(1);
        second.Should().BeSameAs(first);
    }

    [Fact]
    public void Acquire_DifferentKeys_ShouldOpenSeparateEngines()
    {
        var registry = new EngineRefCount<FakeEngine>(key => new FakeEngine(key));

        var a = registry.Acquire("dir-a");
        var b = registry.Acquire("dir-b");

        b.Should().NotBeSameAs(a);
    }

    [Fact]
    public void Release_ShouldDisposeTheEngineOnlyWhenTheLastReferenceIsReleased()
    {
        var registry = new EngineRefCount<FakeEngine>(key => new FakeEngine(key));
        var first = registry.Acquire("dir-a");
        registry.Acquire("dir-a");

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(0);

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(1);

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(1);
    }

    [Fact]
    public void Acquire_AfterFullRelease_ShouldOpenAFreshEngine()
    {
        var opens = 0;
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            opens++;
            return new FakeEngine(key);
        });

        var first = registry.Acquire("dir-a");
        registry.Release("dir-a");
        var second = registry.Acquire("dir-a");

        opens.Should().Be(2);
        second.Should().NotBeSameAs(first);
    }

    [Fact]
    public void Acquire_ShouldReportCreatedOnlyForTheOpeningAcquisition()
    {
        var registry = new EngineRefCount<FakeEngine>(key => new FakeEngine(key));

        registry.Acquire("dir-a", out var firstCreated);
        registry.Acquire("dir-a", out var secondCreated);
        registry.Acquire("dir-b", out var otherKeyCreated);

        firstCreated.Should().BeTrue();
        secondCreated.Should().BeFalse();
        otherKeyCreated.Should().BeTrue();

        registry.Release("dir-a");
        registry.Release("dir-a");
        registry.Acquire("dir-a", out var reopenedCreated);
        reopenedCreated.Should().BeTrue();
    }

    [Fact]
    public void Acquire_WithFirstOpenHooks_ShouldRunOpeningLogBeforeFactoryAndOpenedAfterConstruction()
    {
        var sequence = new List<string>();
        var connection = new FakeConnection();
        var interceptor = new RecordingConnectionInterceptor(sequence);
        var logger = new RecordingLogger(sequence);
        var eventData = new ConnectionEventData(null!, connection);
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            sequence.Add("factory:open");
            return new FakeEngine(key);
        });
        Action onOpening = () =>
        {
            sequence.Add("acquire:create");
            PgInlineDataSession.RaiseFirstEngineOpening(eventData, [interceptor], logger);
        };
        Action<FakeEngine> onOpened = engine =>
        {
            sequence.Add($"attached:{engine.Key}:{connection.State}");
            PgInlineDataSession.RaiseFirstEngineOpened(eventData, [interceptor]);
        };

        registry.Acquire("dir-a", out var created, onOpening, onOpened);
        registry.Acquire("dir-a", out var createdAgain, onOpening, onOpened);

        created.Should().BeTrue();
        createdAgain.Should().BeFalse();
        sequence.Should().Equal(
            "acquire:create", "opening:Closed", "log:Debug:Opening connection",
            "factory:open", "attached:dir-a:Closed", "opened:Open");
        connection.State.Should().Be(ConnectionState.Open);
    }

    [Fact]
    public void Acquire_WhenFactoryThrows_ShouldRunOpeningAndLogButNoOpenedAndRegisterNothing()
    {
        var sequence = new List<string>();
        var attempts = 0;
        var connection = new FakeConnection();
        var interceptor = new RecordingConnectionInterceptor(sequence);
        var logger = new RecordingLogger(sequence);
        var eventData = new ConnectionEventData(null!, connection);
        var registry = new EngineRefCount<FakeEngine>(_ =>
        {
            attempts++;
            sequence.Add("factory:open-attempt");
            throw new InvalidOperationException("open failed");
        });
        Action onOpening = () => PgInlineDataSession.RaiseFirstEngineOpening(eventData, [interceptor], logger);
        Action<FakeEngine> onOpened = _ => PgInlineDataSession.RaiseFirstEngineOpened(eventData, [interceptor]);

        var first = () => registry.Acquire("dir-a", out _, onOpening, onOpened);
        first.Should().Throw<InvalidOperationException>().WithMessage("open failed");
        sequence.Should().Equal("opening:Closed", "log:Debug:Opening connection", "factory:open-attempt");
        connection.State.Should().Be(ConnectionState.Closed);
        attempts.Should().Be(1);

        // Nothing was registered: a retry re-enters the creation branch (and fires opening again).
        var second = () => registry.Acquire("dir-a", out _, onOpening, onOpened);
        second.Should().Throw<InvalidOperationException>().WithMessage("open failed");
        attempts.Should().Be(2);
    }

    [Fact]
    public void Acquire_WhenOpenedHookThrows_ShouldDisposeConstructedEngineAndRegisterNothing()
    {
        FakeEngine? constructed = null;
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            constructed = new FakeEngine(key);
            return constructed;
        });

        var act = () => registry.Acquire(
            "dir-a", out _, onOpening: null, onOpened: _ => throw new InvalidOperationException("opened hook failed"));

        act.Should().Throw<InvalidOperationException>().WithMessage("opened hook failed");
        constructed.Should().NotBeNull();
        var firstConstructed = constructed!;
        firstConstructed.DisposeCount.Should().Be(1);

        var second = registry.Acquire("dir-a", out var createdAgain);
        createdAgain.Should().BeTrue();
        second.Should().NotBeSameAs(firstConstructed);
        second.DisposeCount.Should().Be(0);
    }

    private sealed class RecordingConnectionInterceptor(List<string> sequence) : IConnectionInterceptor
    {
        public void ConnectionOpening(ConnectionEventData eventData)
            => sequence.Add($"opening:{eventData.Connection.State}");

        public void ConnectionOpened(ConnectionEventData eventData)
            => sequence.Add($"opened:{eventData.Connection.State}");
    }

    private sealed class RecordingLogger(List<string> sequence) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => sequence.Add($"log:{logLevel}:{formatter(state, exception)}");
    }

    private sealed class FakeConnection : DbConnection
    {
        private string _connectionString = string.Empty;
        private ConnectionState _state;

#pragma warning disable CS8765 // The framework annotates this setter as accepting null while the getter return is non-null.
        public override string ConnectionString
        {
            get => _connectionString;
            set => _connectionString = value ?? string.Empty;
        }
#pragma warning restore CS8765

        public override string Database => "fake";

        public override string DataSource => "fake";

        public override string ServerVersion => "fake";

        public override ConnectionState State => _state;

        public override void Open() => _state = ConnectionState.Open;

        public override void Close() => _state = ConnectionState.Closed;

        public override void ChangeDatabase(string databaseName)
            => throw new NotSupportedException("A fake connection has a single database.");

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
            => throw new NotSupportedException("A fake connection has no transactions.");

        protected override DbCommand CreateDbCommand()
            => throw new NotSupportedException("A fake connection has no commands.");
    }

    private sealed class FakeEngine(string key) : IDisposable
    {
        public string Key { get; } = key;

        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }
}
