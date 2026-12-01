using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;
using NextORM.SqlServer;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class SqlServerVariantVariableTests(ITestOutputHelper output)
{
    [Fact]
    public void VariableScopesUseOneBatchAndTheSameServerSession()
    {
        // Fail closed: this targeted test does not provision any provider or accept a skip.
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        using var connection = new SqlConnection(endpoint);
        connection.Open();
        using var context = new SqlServerDataContext(connection, new DataContextBuilder());
        using var setup = connection.CreateCommand();
        setup.CommandText = "SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int), CAST(@@SPID AS int)";
        int version, spid;
        using (var reader = setup.ExecuteReader())
        {
            reader.Read().Should().BeTrue();
            version = reader.GetInt32(0);
            spid = reader.GetInt32(1);
        }
        version.Should().BeGreaterThanOrEqualTo(16);
        setup.CommandText = "CREATE TABLE #variant_audit (SessionId int NOT NULL)";
        setup.ExecuteNonQuery();

        using var observer = new CommandObserver(connection);
        observer.Start();
        connection.StatisticsEnabled = true;
        connection.ResetStatistics();
        const string raw = "INSERT INTO #variant_audit VALUES (@@SPID)";
        var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
        {
            var seed = batch.Variant.Key == "3" ? 303 : 505;
            var variables = SqlServerVariantVariables.For(batch);
            variables.DeclareInt("value", seed);
            variables.DeclareIntTable("rows");
            variables.InsertInt("rows", "value");
            // Read the initial value as well as the modified value to detect a missed insert.
            variables.ReadIntTable("rows");
            batch.Raw(raw);
            variables.SetInt("value", seed + 10);
            variables.UpdateIntTable("rows", "value");
            variables.ReadInt("value");
            variables.ReadIntTable("rows");
        });
        var trips = (long)connection.RetrieveStatistics()["ServerRoundtrips"]!;
        var sql = observer.Commands.Should().ContainSingle().Which;
        trips.Should().Be(1);
        var statements = sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        statements.Should().HaveCount(18);
        foreach (var index in new[] { 4, 13 })
        {
            statements[index - 1].Should().StartWithEquivalentOf("select ");
            statements[index].Should().Be(raw);
            statements[index + 1].Should().StartWith("SET ");
        }
        foreach (var value in new[] { 303, 313, 313, 505, 515, 515 })
            results.Read<int>().Should().Equal(value);

        setup.CommandText = "SELECT SessionId FROM #variant_audit";
        using var audit = setup.ExecuteReader();
        var sessions = new List<int>();
        while (audit.Read())
            sessions.Add(audit.GetInt32(0));
        sessions.Should().Equal(spid, spid);
        output.WriteLine($"major_version={version}; commands=1; server_roundtrips={trips}; distinct_sessions={sessions.Distinct().Count()}");
    }

    private sealed class CommandObserver(SqlConnection connection)
        : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private IDisposable? _listeners;
        private IDisposable? _subscription;
        private readonly SqlConnection _connection = connection;
        private readonly List<string> _commands = [];
        public IReadOnlyList<string> Commands
        {
            get
            {
                Stop();
                return _commands;
            }
        }

        private void Stop()
        {
            _subscription?.Dispose();
            _listeners?.Dispose();
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "SqlClientDiagnosticListener")
                _subscription = listener.Subscribe(this);
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key.EndsWith("WriteCommandBefore", StringComparison.Ordinal) &&
                value.Value?.GetType().GetProperty("Command")?.GetValue(value.Value) is SqlCommand actual &&
                ReferenceEquals(actual.Connection, _connection))
                _commands.Add(actual.CommandText);
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }
        public void Dispose() => Stop();

        public void Start() => _listeners = DiagnosticListener.AllListeners.Subscribe(this);
    }
}
