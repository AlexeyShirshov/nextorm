using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.MySql;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class MySqlFamilyVariantBatchTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnePayloadKeepsVariantTablesAndSharedReadPath(bool maria)
    {
        var provider = maria ? "mariadb" : "mysql";
        var endpoint = maria ? MariaDbContainer.ConnectionString : MySqlContainer.ConnectionString;
        var prefix = $"s434_08_{Guid.NewGuid():N}";
        // Both theory rows share the process-wide mapping for Seed, on separate databases.
        const string seedTable = "s434_08_variant_batch_seed";
        var auditTable = $"{prefix}_audit";
        var workTable = $"{prefix}_work";
        var settings = new MySqlConnectionStringBuilder(endpoint) { Pooling = false };
        using var setup = new MySqlConnection(settings.ConnectionString);
        setup.Open();
        setup.ServerVersion.Contains("MariaDB", StringComparison.OrdinalIgnoreCase).Should().Be(maria);
        try
        {
            Execute(setup, $"""
                CREATE TABLE `{seedTable}_3` (tenant varchar(20), value int);
                CREATE TABLE `{seedTable}_5` (tenant varchar(20), value int);
                INSERT INTO `{seedTable}_3` VALUES ('three', 303);
                INSERT INTO `{seedTable}_5` VALUES ('five', 505);
                CREATE TABLE `{auditTable}` (row_id int AUTO_INCREMENT PRIMARY KEY, backend bigint);
                CREATE TABLE `{workTable}` (value int);
                INSERT INTO `{workTable}` VALUES (17);
                """);
            using var observed = new PayloadLog();
            using var logFactory = LoggerFactory.Create(x => x.SetMinimumLevel(LogLevel.Trace).AddProvider(observed));
            var sourceBuilder = new MySqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UseLoggerFactory(logFactory);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using DataContext context = maria ? new ObservedMaria(builder, source) : new ObservedMySql(builder, source);
            _ = context.From<Seed>(mapping =>
            {
                mapping.Table(seedTable);
                mapping.Property(row => row.Tenant).HasColumnName("tenant");
                mapping.Property(row => row.Value).HasColumnName("value");
            });
            var manager = context.ManagerFor(new("3"), [typeof(Seed)], CommandKind.Write);
            manager.Should().BeSameAs(context.ManagerFor(new("5"), [typeof(Seed)], CommandKind.Write));
            manager.EnsureConnectionOpen();

            var raw = $"INSERT INTO `{auditTable}` (backend) VALUES (CONNECTION_ID())";
            var values = observed.During(() => context.ExecuteVariantBatch([new("3"), new("5")], batch =>
            {
                var seed = batch.Variant.Key == "3" ? 303 : 505;
                batch.Create(workTable, batch.From<Seed>().Where(row => row.Value == seed).Select(row => row));
                batch.Raw(raw);
                batch.Update<Seed, int>(workTable, row => row.Value, seed + 10, row => row.Value == seed);
                batch.Read<Seed, int>(workTable, row => row.Value);
                batch.Drop(workTable);
            }));
            var stateful = observed.Payloads.Should().ContainSingle().Which;
            values.Read<int>().Should().Equal(313);
            values.Read<int>().Should().Equal(515);
            var pieces = stateful.Sql.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            pieces.Should().HaveCount(10);
            for (var i = 0; i < 2; i++)
            {
                pieces[5 * i].Should().StartWithEquivalentOf("create temporary table")
                    .And.Contain(i == 0 ? $"{seedTable}_3" : $"{seedTable}_5");
                pieces[5 * i + 1].Should().Be(raw);
                pieces[5 * i + 2].Should().StartWithEquivalentOf("update ");
                pieces[5 * i + 3].Should().StartWithEquivalentOf("select ");
                pieces[5 * i + 4].Should().StartWithEquivalentOf("drop ");
            }

            var lower = 300;
            var manual = observed.During(() => context.ExecuteVariantBatch([new("3"), new("5")], batch =>
                batch.AddQuery(batch.From<Seed>().Where(row => row.Value >= lower).Select(row => row.Value))));
            var manualPayload = observed.Payloads.Should().ContainSingle().Which;
            manual.Read<int>().Should().Equal(303);
            manual.Read<int>().Should().Equal(505);
            var across = observed.During(() => context.From<Seed>().AcrossBuckets([3, 5], parallelism: null)
                .Where(row => row.Value >= lower).Select(row => row.Value).ToList());
            var acrossPayload = observed.Payloads.Should().ContainSingle().Which;
            across.SelectMany(rows => rows).Should().Equal(303, 505);
            manualPayload.Sql.Should().Be(acrossPayload.Sql);
            acrossPayload.Session.Should().Be(manualPayload.Session).And.Be(stateful.Session);

            using var query = manager.GetConnection().CreateCommand();
            query.CommandText = $"SELECT CONCAT(COUNT(*), ':', COUNT(DISTINCT backend), ':', MIN(backend)=CONNECTION_ID()) FROM `{auditTable}`";
            query.ExecuteScalar().Should().Be("2:1:1");
            query.CommandText = $"SELECT value FROM `{workTable}`";
            query.ExecuteScalar().Should().Be(17);
            // Temporary objects are invisible to information_schema; check their actual names on this session.
            var names = System.Text.RegularExpressions.Regex.Matches(stateful.Sql, @"__nextorm_temp_[a-f0-9]+")
                .Select(x => x.Value).Distinct(StringComparer.Ordinal).ToArray();
            names.Should().HaveCount(2);
            foreach (var temporary in names)
            {
                query.CommandText = $"SELECT value FROM `{temporary}`";
                var missing = () => query.ExecuteScalar();
                missing.Should().Throw<MySqlException>().Which.Number.Should().Be(1146);
            }
            output.WriteLine($"provider={provider}; stateful_payloads=1; manual_read_payloads=1; across_payloads=1; sessions=1; raw_audit=2:1:1; stateful_results=313,515; read_results=303,505; temp_after=0; sentinel=17");
        }
        finally
        {
            Execute(setup, $"DROP TABLE IF EXISTS `{seedTable}_3`, `{seedTable}_5`, `{auditTable}`, `{workTable}`");
        }
    }

    private static void Execute(MySqlConnection connection, string text)
    {
        using var command = new MySqlCommand(text, connection);
        command.ExecuteNonQuery();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class Seed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    private sealed class ObservedMySql(DataContextBuilder builder, MySqlDataSource source) : MySqlDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
    }

    private sealed class ObservedMaria(DataContextBuilder builder, MySqlDataSource source) : MariaDbDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
    }

    private sealed class PayloadLog : ILoggerProvider, ILogger
    {
        private bool _measuring;
        public List<(string Sql, string Session)> Payloads { get; } = [];
        public T During<T>(Func<T> execute)
        {
            Payloads.Clear();
            _measuring = true;
            try { return execute(); }
            finally { _measuring = false; }
        }
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (_measuring && eventId.Name == "PreparingCommandPayload" &&
                state is IReadOnlyList<KeyValuePair<string, object?>> fields &&
                fields.FirstOrDefault(x => x.Key == "CommandText").Value is string sql &&
                fields.FirstOrDefault(x => x.Key == "SessionId").Value is { } session)
                Payloads.Add((sql, session.ToString()!));
        }
        public void Dispose() { }
    }
}
