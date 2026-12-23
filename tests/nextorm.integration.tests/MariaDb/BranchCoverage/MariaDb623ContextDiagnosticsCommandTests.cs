using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.QueryComponents;

namespace NextORM.Integration.Tests;

/// <summary>
/// #623 live MariaDB lane: direct <see cref="MariaDbDataContext"/> evidence for the
/// context, diagnostics, command and engine-role pairs
/// (<c>DCX-001/002/003/004</c>, <c>DOB-001/003/005</c>, <c>DCM-002/004</c>,
/// <c>SPE-001/003</c>). Follows the existing MariaDB pattern
/// (<c>MariaDbDialectBranchCoverage3Tests</c>): explicit skip unless
/// <see cref="MariaDbContainer"/> is available, class-owned <c>m623_ctx</c> table.
/// MySQL evidence is never presented as MariaDB evidence: every fact here runs
/// against the MariaDB server through a MariaDB context (or, for <c>PIN-001</c>,
/// the dedicated EF bridge file).
/// </summary>
public sealed class MariaDb623ContextDiagnosticsCommandTests : IDisposable
{
    private const string CreateTableSql =
        "create table m623_ctx (id int not null primary key, label varchar(50) not null, score int null)";

    private const string SeedSql =
        "insert into m623_ctx (id, label, score) values (1, 'one', 10), (2, 'two', 20), (3, 'three', 30)";

    public MariaDb623ContextDiagnosticsCommandTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");
        SeedDatabase();
    }

    public void Dispose() => DropTable();

    // DCX-001-MARIADB: creation, use and disposal of a MariaDB context that owns
    // its connection (analogue: SQLite ConnectionManagementTests disposal facts).
    [Fact]
    public void Dcx001_OwnConnection_ShouldCreateUseAndDisposeConnection()
    {
        var context = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        context.Should().BeAssignableTo<IDataContext>();

        var connection = context.GetConnection();
        context.EnsureConnectionOpen();
        connection.State.Should().Be(ConnectionState.Open);

        context.From<MariaDb623Row>().OrderBy(x => x.Id).Select(x => x.Label).ToList()
            .Should().Equal("one", "two", "three");

        context.Dispose();

        connection.State.Should().Be(ConnectionState.Closed);
    }

    // DCX-004-MARIADB: a caller-supplied DbConnection is used as-is and is not
    // disposed by the context (MariaDbDataContext DbConnection ctor ownership).
    [Fact]
    public void Dcx004_SuppliedConnection_ShouldNotBeDisposedByContext()
    {
        using var supplied = new MySqlConnection(MariaDbContainer.ConnectionString);
        supplied.Open();

        using (var context = new MariaDbDataContext(supplied, new DataContextBuilder()))
        {
            context.GetConnection().Should().BeSameAs(supplied);
            context.From<MariaDb623Row>().Where(x => x.Id == 2).Select(x => x.Label).ToList()
                .Should().Equal("two");
        }

        supplied.State.Should().Be(ConnectionState.Open);

        using var command = supplied.CreateCommand();
        command.CommandText = "select count(*) from m623_ctx";
        Convert.ToInt32(command.ExecuteScalar()).Should().Be(3);
    }

    // DCX-002-MARIADB: IDataContext registration through DI with the MariaDB
    // UseMariaDb branch (the shared DiProviderConfigurator has no MariaDB branch,
    // so this wires UseMariaDb directly, like the ClickHouse equivalent).
    [Fact]
    public void Dcx002_DiRegistration_ShouldResolveMariaDbContextAndRunQuery()
    {
        var services = new ServiceCollection();
        services.AddSingleton<DiCreationCounters>();
        services.AddScoped<DiRecordingInterceptor>();
        services.AddNextOrmContext(builder => builder
            .UseMariaDb(MariaDbContainer.ConnectionString)
            .AddInterceptor<DiRecordingInterceptor>());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<IDataContext>();
        var interceptor = scope.ServiceProvider.GetRequiredService<DiRecordingInterceptor>();

        context.Should().BeOfType<MariaDbDataContext>();
        context.PurgeQueryCache();
        context.From<MariaDb623Row>().OrderBy(x => x.Id).Select(x => x.Label).ToList()
            .Should().Equal("one", "two", "three");

        interceptor.Initialized.Should().BeTrue();
        interceptor.Executing.Should().BeTrue();
        interceptor.Executed.Should().BeTrue();
    }

    // DCX-003-MARIADB: DataContextBuilder.UseMariaDb(connectionString) selects a
    // MariaDbDataContext with the MariaDB dialect and executes against the server.
    [Fact]
    public void Dcx003_UseMariaDbBuilder_ShouldCreateMariaDbContextAndQuery()
    {
        using var context = new DataContextBuilder()
            .UseMariaDb(MariaDbContainer.ConnectionString)
            .CreateDataContext();

        context.Should().BeOfType<MariaDbDataContext>();
        ((MariaDbDataContext)context).Dialect.Should().BeOfType<MariaDbDialect>();

        context.From<MariaDb623Row>().Where(x => x.Id == 3).Select(x => x.Label).ToList()
            .Should().Equal("three");
    }

    // DOB-001-MARIADB: the configured logger records the executed MariaDB command.
    // The sink is cleared immediately before the single traced query, so the
    // "Executing query" record asserted below is the log of that executed command.
    [Fact]
    public void Dob001_ExecutedCommand_ShouldBeLogged()
    {
        var sink = new CapturingLogSink();
        using var factory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Debug);
            builder.AddProvider(sink);
        });
        using var context = new MariaDbDataContext(
            MariaDbContainer.ConnectionString,
            new DataContextBuilder().UseLoggerFactory(factory));
        context.PurgeQueryCache();
        sink.Clear();

        context.From<MariaDb623Row>().Where(x => x.Id == 2).Select(x => x.Label).ToList()
            .Should().Equal("two");

        sink.Messages.Should().Contain(message =>
            message.Contains("Executing query:", StringComparison.Ordinal)
            && message.Contains("m623_ctx", StringComparison.Ordinal));
    }

    // DOB-003-MARIADB: IConnectionInterceptor opening/opened on a MariaDB connection.
    [Fact]
    public void Dob003_ConnectionInterceptor_ShouldRaiseOpeningAndOpened()
    {
        var interceptor = new RecordingConnectionInterceptor();
        using var context = new MariaDbDataContext(
            MariaDbContainer.ConnectionString,
            new DataContextBuilder().AddInterceptor(interceptor));

        context.EnsureConnectionOpen();

        interceptor.Events.Should().Equal("opening", "opened");
        interceptor.LastEventData.DataContext.Should().BeSameAs(context);
        interceptor.LastEventData.Connection.Should().BeSameAs(context.GetConnection());
    }

    // DOB-005-MARIADB: IEntityAccessPolicy observes MariaDB reads and can deny them
    // before any command executes (analogue: EntityAccessInterceptorTests on SQLite).
    [Fact]
    public void Dob005_EntityAccessPolicy_ShouldObserveAndDenyMariaDbReads()
    {
        var policy = new RecordingPolicy();
        using (var context = new MariaDbDataContext(
            MariaDbContainer.ConnectionString,
            new DataContextBuilder().AddEntityAccessPolicy(policy)))
        {
            context.From<MariaDb623Row>().Where(x => x.Id == 1).Select(x => x.Label).ToList()
                .Should().Equal("one");
        }

        policy.Requests.Should().Contain((typeof(MariaDb623Row), EntityOperation.Select));

        var denyingPolicy = new RecordingPolicy { DenySelect = true };
        using var deniedContext = new MariaDbDataContext(
            MariaDbContainer.ConnectionString,
            new DataContextBuilder().AddEntityAccessPolicy(denyingPolicy));

        FluentActions.Invoking(() => deniedContext.From<MariaDb623Row>()
                .Where(x => x.Id == 1).Select(x => x.Label).ToList())
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied*");
    }

    // DCM-002-MARIADB: ExecuteProcedure over a MariaDB stored procedure created by
    // this class (input + output + result set, analogue: MySqlSpecificTests).
    [Fact]
    public void Dcm002_ExecuteProcedure_ShouldReadSetAndOutput()
    {
        var procedure = "m623_p_" + Guid.NewGuid().ToString("N")[..20];
        ExecuteSql($"drop procedure if exists {procedure}");
        ExecuteSql($"create procedure {procedure}(in p_id int, out p_label varchar(50)) begin select p_id as value; set p_label = 'label'; end");

        try
        {
            using var context = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());

            using var result = context.ExecuteProcedure(
                procedure,
                [
                    new ProcedureParameter("p_id", 7, DbType: DbType.Int32),
                    new ProcedureParameter("p_label", null, Direction: ParameterDirection.Output, DbType: DbType.String, Size: 50),
                ]);

            result.Read<int>().Should().Equal(7);
            result.OutputParameters.Should().ContainSingle();
            result.OutputParameters[0].Value.Should().Be("label");
        }
        finally
        {
            ExecuteSql($"drop procedure if exists {procedure}");
        }
    }

    // DCM-004-MARIADB: a MariaDB batch of two read queries materialises both
    // result sets in order (MariaDb dialect reports SupportsBatch; the unit
    // assertion lives in the mariadb.tests BatchSqlGenerationTests).
    [Fact]
    public void Dcm004_BatchReadQueries_ShouldMaterialiseEverySetInOrder()
    {
        using var context = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());

        var result = context.CreateBatchBuilder()
            .AddQuery(context.From<MariaDb623Row>().Where(x => x.Id == 1).Select(x => x.Label))
            .AddQuery(context.From<MariaDb623Row>().Where(x => x.Id == 3).Select(x => x.Label))
            .Execute();

        result.ResultSetCount.Should().Be(2);
        result.Read<string>().Should().Equal("one");
        result.Read<string>().Should().Equal("three");
    }

    // SPE-001-MARIADB: planning and execution are separate roles — a command
    // prepared through one MariaDB context executes on another MariaDB context
    // with per-execution parameters (analogue: PreparedCommandCache suite).
    [Fact]
    public void Spe001_PlannedOnOneContext_ShouldExecuteOnAnotherWithOwnParameters()
    {
        using var preparing = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        using var executing = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());

        var query = preparing.From<MariaDb623Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id);
        var preparedObject = query.PrepareBuffered(
            new PrepareOptions { Cache = PreparedCommandCache.Connection }, CancellationToken.None);
        var prepared = (DbPreparedQueryCommand<int>)((PreparedBufferedQueryCommand<int>)preparedObject).Command;

        prepared.SqlStmt.Should().Contain("m623_ctx");
        executing.ToList(prepared, new object?[] { 2 }).Should().Equal(2);
        executing.ToList(prepared, new object?[] { 3 }).Should().Equal(3);
    }

    // SPE-003-MARIADB: a query component's BuildQuery structurally builds the
    // MariaDB query — a counting wrapper around the extreme-row component must
    // be invoked while the MariaDB query executes and returns the minimum row.
    [Fact]
    public void Spe003_ComponentBuildQuery_ShouldRunAndShapeMariaDbQuery()
    {
        using var context = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        context.PurgeQueryCache();

        var extremeCommand = (QueryCommand<MariaDb623Row>)context.From<MariaDb623Row>()
            .ExternalSelectWhereMin(x => x.Score);
        var inner = extremeCommand.Components.Should().ContainSingle().Subject;
        var counter = new BuildCountingComponent(inner);

        var rows = context.From<MariaDb623Row>().WithComponent(counter).Select(x => x.Score).ToList();

        counter.Count.Should().BeGreaterThan(0);
        rows.Should().Equal(10);
    }

    private static void SeedDatabase()
    {
        DropTable();
        ExecuteSql(CreateTableSql);
        ExecuteSql(SeedSql);
    }

    private static void DropTable() => ExecuteSql("drop table if exists m623_ctx");

    private static void ExecuteSql(string sql)
    {
        using var connection = new MySqlConnection(MariaDbContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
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

    private sealed class RecordingPolicy : IEntityAccessPolicy
    {
        public bool DenySelect { get; set; }

        public List<(Type EntityType, EntityOperation Operation)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation));
            return DenySelect && operation == EntityOperation.Select;
        }
    }

    private sealed class BuildCountingComponent(IQueryComponent inner) : IQueryComponent
    {
        public int Count { get; private set; }

        public Type Slot => inner.Slot;

        public QueryComponentContribution Contribution => inner.Contribution;

        public IQueryComponentDescriptor Prepare(IQueryComponentPrepareContext context) => inner.Prepare(context);

        public void BuildQuery(IQueryComponentBuildContext context)
        {
            Count++;
            inner.BuildQuery(context);
        }
    }

    private sealed class CapturingLogSink : ILoggerProvider
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages => _messages;

        public void Clear() => _messages.Clear();

        public ILogger CreateLogger(string categoryName) => new Sink(this);

        public void Dispose()
        {
        }

        private sealed class Sink(CapturingLogSink owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => owner._messages.Add(formatter(state, exception));
        }
    }

    /// <summary>The class-owned MariaDB table row.</summary>
    [SqlTable("m623_ctx")]
    public sealed class MariaDb623Row
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = string.Empty;

        [Column("score")]
        public int? Score { get; set; }
    }
}
