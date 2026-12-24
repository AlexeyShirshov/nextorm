using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// DOB-001-CH / DOB-003-CH / DOB-004-CH / DOB-005-CH (issue #624): diagnostics and access policy
/// against a real ClickHouse server — executed-command SQL logging, the connection interceptor,
/// the query-preparation interceptor and the entity access policy. ClickHouse does not derive
/// <see cref="CommonTestSuite"/>, so each shape is re-pinned here over its own Memory-engine table,
/// mirroring the SQLite InterceptorTests / EntityAccessInterceptorTests / logging facts.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseDiagnosticsTests : IDisposable
{
    private readonly IDataContext _seedContext;

    public ClickHouseDiagnosticsTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _seedContext = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _seedContext.Dispose();

    /// <summary>DOB-001-CH: the executed SQL command is logged through the configured logger.</summary>
    [Fact]
    public void ExecutedCommand_ShouldBeLoggedThroughLoggerFactory()
    {
        var sink = new CapturingLogSink();
        using var factory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Debug).AddProvider(sink));
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder().UseLoggerFactory(factory));

        var values = context.From<Ch624DiagRow>()
            .Where(x => x.Id == 1)
            .Select(x => x.Value)
            .ToList();

        values.Should().Equal(10);
        sink.Messages.Should().ContainSingle(
            message => message.StartsWith("Executing query:", StringComparison.Ordinal)
                && message.Contains("ch624_diag", StringComparison.Ordinal),
            "the executed command must be logged once, as one formatted record carrying its SQL");
    }

    /// <summary>DOB-003-CH: <see cref="IConnectionInterceptor"/> sees opening then opened, once.</summary>
    [Fact]
    public void ConnectionInterceptor_ShouldRaiseOpeningAndOpenedOnce()
    {
        var interceptor = new RecordingConnectionInterceptor();
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder().AddInterceptor(interceptor));

        context.EnsureConnectionOpen();

        interceptor.Events.Should().Equal("opening", "opened");
        interceptor.LastEventData.DataContext.Should().BeSameAs(context);
        interceptor.LastEventData.Connection.Should().BeSameAs(context.GetConnection());

        context.EnsureConnectionOpen();

        interceptor.Events.Should().Equal(new[] { "opening", "opened" },
            "a second open of the same connection must not raise the callbacks again");
    }

    /// <summary>DOB-003-CH (async arm): the callbacks also fire on the async open path.</summary>
    [Fact]
    public async Task ConnectionInterceptor_OnAsyncOpen_ShouldRaiseOpeningAndOpened()
    {
        var interceptor = new RecordingConnectionInterceptor();
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder().AddInterceptor(interceptor));

        await context.EnsureConnectionOpenAsync(TestContext.Current.CancellationToken);

        interceptor.Events.Should().Equal("opening", "opened");
    }

    /// <summary>DOB-004-CH: preparation is observed through <see cref="IQueryPreparationInterceptor"/>.</summary>
    [Fact]
    public void PreparationInterceptor_ShouldObserveMissProbeAndPublication()
    {
        var receiver = new TimedPreparationReceiver();
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder()
                .AddPreparationInterceptor(new FaultingPreparationReceiver())
                .AddPreparationInterceptor(receiver));
        context.PurgeQueryCache();

        var values = context.From<Ch624DiagRow>()
            .OrderBy(x => x.Id)
            .Select(x => x.Value)
            .ToList();

        values.Should().Equal(10, 20);

        var results = receiver.Observations.Where(x => x.Event == QueryPreparationEvents.Result);
        results.Should().ContainSingle().Which.Outcome.Should().Be(QueryPreparationOutcome.Miss);
        receiver.Observations[^1].Elapsed.Should().NotBeNull();
        receiver.Observations.Count(x => x.Event == QueryPreparationEvents.CacheProbe).Should().BeGreaterThan(1);
        receiver.Observations.Should().Contain(x => x.Event == QueryPreparationEvents.Publication);
        receiver.Observations.Where(x => x.Event != QueryPreparationEvents.Result)
            .Should().OnlyContain(x => x.Elapsed == null);
    }

    /// <summary>DOB-005-CH: <c>AddEntityAccessPolicy</c> registers a policy consulted per execution.</summary>
    [Fact]
    public void AddEntityAccessPolicy_ShouldRegisterPolicyWithoutAnInterceptor()
    {
        var policy = new PlainPolicy();
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder().AddEntityAccessPolicy(policy));

        context.From<Ch624DiagRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);
        context.From<Ch624DiagRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);

        policy.Requests.Should().Equal(
            (typeof(Ch624DiagRow), EntityOperation.Select),
            (typeof(Ch624DiagRow), EntityOperation.Select));
    }

    /// <summary>DOB-005-CH (denied arm): a denying policy stops the read before any command runs.</summary>
    [Fact]
    public void DenyingEntityAccessPolicy_ShouldPreventExecution()
    {
        var interceptor = new AccessInterceptor { DeniedOperation = EntityOperation.Select };
        using var context = new ClickHouseDataContext(
            ClickHouseContainer.ConnectionString,
            new DataContextBuilder().AddInterceptor(interceptor));

        // Earlier facts in this class warmed the shared plan cache for this exact shape under
        // contexts carrying no audit interceptor; a cached plan without access requirements
        // executed here would fail provenance before the policy is consulted (the
        // prepared-without-audit contract). Purge so this fact prepares fresh under the denying
        // interceptor and the policy itself is the refusal, as in the SQLite analogue.
        context.PurgeQueryCache();

        List<int> Read() => context.From<Ch624DiagRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList();

        FluentActions.Invoking(Read).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(Ch624DiagRow)}'*");
        interceptor.CommandsExecuted.Should().Be(0);

        interceptor.DeniedOperation = null;
        Read().Should().Equal(10);
        interceptor.CommandsExecuted.Should().Be(1);
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_diag");
        Execute("create table ch624_diag (id Int32, value Int32) engine = Memory");
        Execute("insert into ch624_diag (id, value) values (1, 10), (2, 20)");
    }

    private void Execute(string sql)
    {
        ((DataContext)_seedContext).EnsureConnectionOpen();
        using var cmd = ((DataContext)_seedContext).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Captures each formatted log record atomically (one entry per Log call, under lock).</summary>
    private sealed class CapturingLogSink : ILoggerProvider
    {
        private readonly object _gate = new();
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_gate)
                {
                    return [.. _messages];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(CapturingLogSink owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                lock (owner._gate)
                {
                    owner._messages.Add(message);
                }
            }
        }
    }

    private sealed class RecordingConnectionInterceptor : IConnectionInterceptor
    {
        public List<string> Events { get; } = [];
        public ConnectionEventData LastEventData { get; private set; }

        public void ConnectionOpening(ConnectionEventData eventData)
        {
            Events.Add("opening");
            LastEventData = eventData;
        }

        public void ConnectionOpened(ConnectionEventData eventData)
        {
            Events.Add("opened");
            LastEventData = eventData;
        }
    }

    private sealed class TimedPreparationReceiver : IQueryPreparationInterceptor
    {
        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.Result;
        internal List<QueryPreparationObservation> Observations { get; } = [];
        public void OnPreparation(in QueryPreparationObservation observation) => Observations.Add(observation);
    }

    private sealed class FaultingPreparationReceiver : IQueryPreparationInterceptor
    {
        public void OnPreparation(in QueryPreparationObservation observation)
            => throw new InvalidOperationException("Preparation receiver failed.");
    }

    private sealed class PlainPolicy : IEntityAccessPolicy
    {
        public List<(Type, EntityOperation)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation));
            return false;
        }
    }

    private sealed class AccessInterceptor : IEntityAccessPolicy, IQueryInterceptor
    {
        public EntityOperation? DeniedOperation { get; set; }
        public int CommandsExecuted { get; private set; }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
            => operation == DeniedOperation;

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => CommandsExecuted++;
    }
}

[SqlTable("ch624_diag")]
internal sealed class Ch624DiagRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("value")]
    public int Value { get; set; }
}
