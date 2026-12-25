using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.AotScenarios;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.ClickHouse;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class AotNativeRunTests
{
    private static readonly string[] ScenarioIds = new[]
    {
        "interface-entity",
        "captured-predicate",
        "binding-hit-owner-change",
        "binding-repeat-hit",
        "binding-innull",
        "binding-prepared-batch",
        "pg-streaming-cancel",
        "pg-async-list-cancel",
        "pg-async-scalar-cancel",
        "pg-batch-lifecycle",
        "materializer-pinned-ctor",
        "materializer-fallback-ctor",
        "materializer-dbnull-default",
        "materializer-hit-reuse",
        "scalar558-delegate",
        "scalar558-async-delegate",
        "batch558-mapper",
        "raw558-scalar-entity",
        "raw558-pg-record",
        "raw558-lazy-cursor",
        "raw558-char-scalar",
        "raw558-mssql",
        "raw558-mysql",
        "raw558-mariadb",
        "raw558-clickhouse",
        "publish-miss-hit",
        "publish-cachefalse",
        "publish-datacte",
        "publish-atomic-concurrent",
        "publish-purge-republish",
        "anonymous-projection",
        "nullable-scalar",
        "sqlite-json",
        "aot-numeric-operator",
        "groupby-aggregates",
        "selectgroup-keyed",
        "selectgroup-having",
        "extreme-min",
        "extreme-max",
        "extreme-group",
        "correlated-any",
        "correlated-count",
        "correlated-scalar-first",
        "correlated-sum",
        "correlated-nested-depth2",
        "correlated-exists",
        "correlated-outer-member",
        "join-into",
        "load-with-single-query",
        "load-with-nested-single-query",
        "generated-row-materializer",
        "streaming-writers",
        "inmemory-filter",
        "inmemory-join",
        "inmemory-group-aggregate",
        "inmemory-sort-project",
        "inmemory-nullable-navigation",
        "inmemory-correlated-capture",
        "inmemory-setop",
    }.Concat(AotScenarioCatalog.Sqlite.Select(scenario => scenario.Id)).ToArray();

    private static (long, long, long) BindingCounters()
    {
        var type = typeof(Parameter).Assembly.GetType("NextORM.Core.ParameterBindingCounters")!;
        long Read(string name) => (long)type.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        return (Read("LayoutHitBinds"), Read("LookupHitBinds"), Read("BakedRuntimeBinds"));
    }

    private sealed class BindingHolder
    {
        public int Value;
    }

    private sealed class CountingBox
    {
        public int Reads;
        public int Value { get { Reads++; return 2; } }
    }

    private sealed class AtomicPrepCounter555 : IQueryPreparationInterceptor
    {
        public int Publications;
        public QueryPreparationEvents Events => QueryPreparationEvents.CacheProbe | QueryPreparationEvents.Publication | QueryPreparationEvents.Result;
        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.None;
        public void OnPreparation(in QueryPreparationObservation observation)
        {
            if (observation.Event == QueryPreparationEvents.Publication)
                Interlocked.Increment(ref Publications);
        }
    }

    private sealed class AtomicBox555
    {
        public int Value;
    }

    private static object? PlanRefOf555(object prep)
    {
        var type = prep.GetType();
        if (!type.Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal))
            return prep;
        try
        {
            var prop = type.GetProperty("Plan", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (prop?.GetValue(prep) is { } plan)
                return plan;
            var field = type.GetField("<Plan>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            return field?.GetValue(prep) ?? prep;
        }
        catch
        {
            return prep;
        }
    }


    private sealed class CountingPrepInterceptor : IQueryPreparationInterceptor
    {
        public int Probes;
        public int Publications;
        public QueryPreparationEvents Events => QueryPreparationEvents.CacheProbe | QueryPreparationEvents.Publication | QueryPreparationEvents.Result;
        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.None;
        public void OnPreparation(in QueryPreparationObservation observation)
        {
            if (observation.Event == QueryPreparationEvents.CacheProbe)
                Probes++;
            else if (observation.Event == QueryPreparationEvents.Publication)
                Publications++;
        }
    }

    private sealed class MatCtorDto
    {
        public MatCtorDto(long id, string name) { Id = id; Name = name; Origin = "A(long,string)"; }
        public MatCtorDto(string name, long id) { Id = id; Name = name; Origin = "B(string,long)"; }

        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string Origin { get; set; } = "";
    }

    private sealed class Raw558Pt
    {
        public int A { get; set; }
        public string? B { get; set; }
    }

    [Table("b558rawn_char")]
    private sealed class Raw558CharRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("code")]
        public char Code { get; set; }
    }

    [Table("b558rawn_ms")]
    private sealed class Raw558MsRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    [Table("b558rawn_my")]
    private sealed class Raw558MyRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    [Table("b558rawn_maria")]
    private sealed class Raw558MariaRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    [Table("b558rawn_ch")]
    private sealed class Raw558ChRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    [Table("b557_aot_row")]
    private sealed class AotPgRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public int Value { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    // #557 round-3 RC-5 JIT mirror of the runner pg-batch-lifecycle scenario (same values contract).
    private static string RunPgBatchLifecycleMirror()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(route))
            return "skipped-no-route";
        using var pg = new PostgresDataContext(route, new DataContextBuilder());
        using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_row; drop table if exists b557_aot_big; create table b557_aot_row (id integer primary key, value integer, name text); insert into b557_aot_row (id, value, name) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c'); create table b557_aot_big (id integer primary key, value integer); insert into b557_aot_big select g, g from generate_series(1, 100000) g"))
        {
        }

        var preparedBatch = pg.CreateBatchBuilder()
            .Update(pg.CreateUpdateBuilder<AotPgRow>()
                .Set(r => r.Value, 555)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(pg.From<AotPgRow>()
                .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                .Select(x => x.Value))
            .Prepare();
        var completion = preparedBatch.ExecuteAsync(new object?[] { 2 }, CancellationToken.None).GetAwaiter().GetResult();

        var preparedQuery = pg.CreateBatchBuilder()
            .Query(db => db.From<AotPgBigRow>()
                .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                .OrderBy(x => x.Id)
                .Select(x => x.Id))
            .Prepare();
        var sawStarted = false;
        var cancelOutcome = "not-started";
        for (var attempt = 0; attempt < 10 && !sawStarted; attempt++)
        {
            using var cts = new CancellationTokenSource();
            var task = preparedQuery.ToListAsync(new object[] { 1 }, cts.Token);
            sawStarted = !task.IsCompleted;
            if (!sawStarted)
                continue;
            cts.Cancel();
            try
            {
                task.GetAwaiter().GetResult();
                cancelOutcome = "no-exception";
            }
            catch (OperationCanceledException)
            {
                cancelOutcome = "OperationCanceledException";
            }
        }

        using (var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_row; drop table if exists b557_aot_big"))
        {
        }

        return $"completionRecordsAffected={completion.RecordsAffected};cancelStarted={(sawStarted ? "true" : "false")};cancelOutcome={cancelOutcome}";
    }

    [SqlTable("complex_entity")]
    private sealed class FallbackMatDto
    {
        public FallbackMatDto() { }
        public FallbackMatDto(long id, string name) { Id = id; Name = name + "-L"; }

        [Column("id")]
        public long Id { get; set; }
        [Column("somestring")]
        public string? Name { get; set; }
    }

    [Fact]
    public async Task PublishedNativeRunner_UsesParentSqliteDatabase_AndReportsEveryScenario()
    {
        var repositoryRoot = FindRepositoryRoot();
        var hostOs = OperatingSystem.IsWindows() ? "windows" : "linux";
        var runtimeIdentifier = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
        var executableName = OperatingSystem.IsWindows() ? "nextorm.aot.runner.exe" : "nextorm.aot.runner";
        var binaryPath = Environment.GetEnvironmentVariable("NEXTORM_AOT_SQLITE_NATIVE")
            ?? Path.Combine(repositoryRoot, "tests", "nextorm.aot.runner", "bin", hostOs, "Release", "net11.0", runtimeIdentifier, "publish", executableName);
        // The NativeAOT runner is a published evidence artifact, not part of the ordinary build:
        // `dotnet build` never produces it. The CI job passes its package consumer executable with
        // NEXTORM_AOT_EVIDENCE=1; a local run without that variable skips when the binary is absent,
        // while the explicit opt-in path never degrades into a silent skip.
        var publishCommand = $"dotnet publish tests/nextorm.aot.runner -c Release -r {runtimeIdentifier}";
        if (!File.Exists(binaryPath))
        {
            if (Environment.GetEnvironmentVariable("NEXTORM_AOT_EVIDENCE") == "1")
                throw new InvalidOperationException(
                    $"NEXTORM_AOT_EVIDENCE=1 requires the published native binary at {binaryPath}; publish it with `{publishCommand}`.");

            Assert.Skip($"the published NativeAOT runner is missing at {binaryPath}; publish it with `{publishCommand}` (or set NEXTORM_AOT_EVIDENCE=1 to require it).");
        }

        using var isolatedDatabase = SqliteTestProvider.CreateIsolatedDatabase();
        var databasePath = isolatedDatabase.DatabasePath;
        EnsureNestedNavigationRows(databasePath);
        EnsureJoinIntoKeyTypeRows(databasePath);
        if (!OperatingSystem.IsWindows())
        {
            (File.GetUnixFileMode(binaryPath) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute))
                .Should().NotBe(0, "the published native binary must be executable");
        }

        var startInfo = new ProcessStartInfo(binaryPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(databasePath);
        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();
        process.Start().Should().BeTrue("the NativeAOT child process should start");
        var childPid = process.Id;
        var cancellationToken = TestContext.Current.CancellationToken;
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        stopwatch.Stop();

        var scenarioLines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith("scenario=", StringComparison.Ordinal))
            .ToArray();
        var reports = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToArray();
        var reportedConnection = reports.SingleOrDefault(line => line.StartsWith("connection=", StringComparison.Ordinal));
        var childDatabasePath = Path.Combine(Path.GetDirectoryName(databasePath)!, $"nextorm.integration.{childPid}.db");
        var nativeReports = scenarioLines.ToDictionary(ParseScenarioId, ParseReport, StringComparer.Ordinal);
        var jitResults = RunJitScenarios(databasePath);
        var jitManyToManyResults = RunManyToManyJitScenarios(databasePath);
        // Diagnostics only: persist both arms before the fail-closed assertions, so a red scenario can be
        // inspected (native stdout, JIT exception/message) without weakening the gate.
        var diagnosticDirectory = Environment.GetEnvironmentVariable("NEXTORM_AOT_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(diagnosticDirectory))
        {
            Directory.CreateDirectory(diagnosticDirectory);
            File.WriteAllText(Path.Combine(diagnosticDirectory, "native-stdout.log"), stdout);
            File.WriteAllText(
                Path.Combine(diagnosticDirectory, "jit-results.log"),
                string.Join(
                    Environment.NewLine,
                    jitResults.Select(pair =>
                        $"scenario={pair.Key}\tstatus={pair.Value.Status}\texception={pair.Value.Exception}\tmessage={pair.Value.Message}\tvalues={pair.Value.Values}")));
        }

        // Fail-closed gate: a native scenario that fails or diverges from its JIT control fails this
        // test, not only the written oracle. Without this a native-only preparation failure would still
        // leave the harness green.
        foreach (var id in ScenarioIds)
        {
            var native = nativeReports[id];
            native.GetValueOrDefault("status").Should().Be(
                "pass",
                $"native scenario '{id}' must pass; message: {native.GetValueOrDefault("message")}");
            // The child reports an escaped `values` field, so the control is escaped the same way; a
            // value with CRLF (the streaming-writers CSV) would otherwise compare raw against escaped.
            native.GetValueOrDefault("values").Should().Be(
                Escape(jitResults[id].Values),
                $"scenario '{id}' must match its JIT control");
        }
        const string nestedGraphOracle = "graph=10[1:20,100:null];20[2:10];30[];commands=1";
        jitResults["load-with-nested-single-query"].Values.Should().Be(nestedGraphOracle);
        nativeReports["load-with-nested-single-query"].GetValueOrDefault("values").Should().Be(Escape(nestedGraphOracle));

        var oracle = BuildOracle(repositoryRoot, databasePath, childPid, jitResults, nativeReports);

        var evidenceDirectory = Environment.GetEnvironmentVariable("NEXTORM_AOT_EVIDENCE_DIR");
        if (string.IsNullOrWhiteSpace(evidenceDirectory))
            evidenceDirectory = Path.Combine("/tmp/opencode", "nextorm-aot", Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(evidenceDirectory);
        var evidencePath = Path.Combine(evidenceDirectory, "native-run.log");
        var oraclePath = Path.Combine(evidenceDirectory, "oracle.md");
        var log = new StringBuilder()
            .AppendLine($"command: {binaryPath}")
            .AppendLine($"args[0]: {databasePath}")
            .AppendLine($"parent db path: {databasePath}")
            .AppendLine($"child process id: {childPid}")
            .AppendLine($"duration: {stopwatch.Elapsed}")
            .AppendLine($"exit code: {process.ExitCode}")
            .AppendLine("--- stdout ---")
            .Append(stdout)
            .AppendLine("--- stderr ---")
            .Append(stderr)
            .AppendLine("--- JIT control ---")
            .AppendLine(string.Join(Environment.NewLine, jitResults.Select(FormatJitReport)))
            .AppendLine("--- JIT many-to-many control ---")
            .AppendLine(string.Join(Environment.NewLine, jitManyToManyResults.Select(pair => $"{pair.Key}\tvalues={Escape(pair.Value)}")))
            .AppendLine($"--- child-specific db check: {childDatabasePath}; exists={File.Exists(childDatabasePath)} ---")
            .ToString();
        await WriteNewEvidenceAsync(evidencePath, log, cancellationToken);
        await WriteNewEvidenceAsync(oraclePath, oracle, cancellationToken);

        process.ExitCode.Should().Be(0, $"the harness must complete; raw child output is in {evidencePath}");
        scenarioLines.Should().HaveCount(ScenarioIds.Length, "the runner must report exactly once per declared scenario");
        scenarioLines.Select(line => line.Split('\t')[0].Replace("scenario=", "", StringComparison.Ordinal))
            .Should().BeEquivalentTo(ScenarioIds, options => options.WithStrictOrdering());
        var componentReports = reports
            .Where(line => line.StartsWith("component-slice=", StringComparison.Ordinal))
            .Select(ParseReport)
            .ToDictionary(report => report.GetValueOrDefault("component-slice", ""), StringComparer.Ordinal);
        componentReports.Should().ContainKey("nextorm.extensions.SelectWhereMin");
        componentReports["nextorm.extensions.SelectWhereMin"].GetValueOrDefault("status").Should().Be("pass");
        componentReports.Should().ContainKey("nextorm.extensions.SelectWhereMax");
        componentReports["nextorm.extensions.SelectWhereMax"].GetValueOrDefault("status").Should().Be("pass");
        // The streaming terminals write flat projections with the direct column writers; a native-only
        // regression there must fail this harness, not only the child's own output.
        componentReports.Should().ContainKey("CsvStreamOptions");
        componentReports["CsvStreamOptions"].GetValueOrDefault("status").Should().Be("pass");
        componentReports.Should().ContainKey("JsonShapePlan");
        componentReports["JsonShapePlan"].GetValueOrDefault("status").Should().Be("pass");
        componentReports.Should().ContainKey("join-into-many-to-many-join-into");
        componentReports["join-into-many-to-many-join-into"].GetValueOrDefault("status").Should().Be("pass");
        componentReports["join-into-many-to-many-join-into"].GetValueOrDefault("values").Should().Be(
            jitManyToManyResults["join-into-many-to-many-join-into"]);
        componentReports.Should().ContainKey("join-into-many-to-many");
        componentReports["join-into-many-to-many"].GetValueOrDefault("status").Should().Be("pass");
        componentReports["join-into-many-to-many"].GetValueOrDefault("values").Should().Be(
            jitManyToManyResults["join-into-many-to-many"]);
        componentReports.Should().ContainKey("join-into-many-to-many-composite-join-into");
        componentReports["join-into-many-to-many-composite-join-into"].GetValueOrDefault("status").Should().Be("pass");
        componentReports["join-into-many-to-many-composite-join-into"].GetValueOrDefault("values").Should().Be(
            jitManyToManyResults["join-into-many-to-many-composite-join-into"]);
        componentReports.Should().ContainKey("join-into-many-to-many-composite");
        componentReports["join-into-many-to-many-composite"].GetValueOrDefault("status").Should().Be("pass");
        componentReports["join-into-many-to-many-composite"].GetValueOrDefault("values").Should().Be(
            jitManyToManyResults["join-into-many-to-many-composite"]);
        var keyTypeGraphOracles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["join-into-key-int-int"] =
                "graph=1500001000[1500001300,1500001300,1500001301];1500001001[];commands=1",
            ["join-into-key-int-long"] =
                "graph=1[9000000001,9000000001];2[];commands=1",
            ["join-into-key-converted-int"] =
                "graph=-3[];7[];12.5[1,1,2];commands=1",
            ["join-into-key-nullable-composite"] =
                "graph=null/1[];1/2[10];commands=1",
        };
        foreach (var (scenario, values) in jitManyToManyResults.Where(pair => pair.Key.StartsWith("join-into-key-", StringComparison.Ordinal)))
        {
            values.Should().Be(keyTypeGraphOracles[scenario], $"the JIT {scenario} graph is an exact semantic oracle");
            componentReports.Should().ContainKey(scenario);
            componentReports[scenario].GetValueOrDefault("status").Should().Be("pass");
            componentReports[scenario].GetValueOrDefault("values").Should().Be(values);
        }
        reportedConnection.Should().Be($"connection={databasePath}", "the child must report the parent's database path");
        File.Exists(childDatabasePath).Should().BeFalse("the child must not derive its own process-specific database");
    }

    private static void EnsureNestedNavigationRows(string databasePath)
    {
        using var connection = new SqliteConnection(string.Format(SqliteTestProvider.ConnectionString, databasePath));
        connection.Open();
        using (var columns = connection.CreateCommand())
        {
            columns.CommandText = "pragma table_info('person')";
            using var reader = columns.ExecuteReader();
            var hasAmount = false;
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "amount", StringComparison.OrdinalIgnoreCase))
                {
                    hasAmount = true;
                    break;
                }
            }

            if (!hasAmount)
            {
                using var addColumn = connection.CreateCommand();
                addColumn.CommandText = "alter table person add column amount text null";
                addColumn.ExecuteNonQuery();
            }
        }

        using (var seedAmounts = connection.CreateCommand())
        {
            seedAmounts.CommandText =
                "update person set amount = case id when 10 then 'v=12.5' when 20 then 'v=-3' when 30 then 'v=7' else amount end";
            seedAmounts.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.CommandText =
            "insert into orders (id, buyer_id, approver_id) values (100, 10, 999) " +
            "on conflict(id) do update set buyer_id = excluded.buyer_id, approver_id = excluded.approver_id";
        command.ExecuteNonQuery();
    }

    private static void EnsureJoinIntoKeyTypeRows(string databasePath)
    {
        using var connection = new SqliteConnection(string.Format(SqliteTestProvider.ConnectionString, databasePath));
        connection.Open();

        foreach (var commandText in new[]
        {
            "create table if not exists aot_key_int_long_parent (id integer primary key)",
            "create table if not exists aot_key_int_long_child (id integer primary key)",
            "create table if not exists aot_key_int_long_link (id integer primary key, parent_id integer not null, child_id integer not null)",
            "create table if not exists aot_key_converted_link (id integer primary key, parent_id text not null, child_id integer not null)",
            "create table if not exists aot_key_nullable_parent (id integer primary key, tenant_id integer null)",
            "create table if not exists aot_key_nullable_child (id integer primary key)",
            "create table if not exists aot_key_nullable_link (id integer primary key, parent_tenant integer null, parent_id integer not null, child_id integer not null)",
            "delete from aot_key_int_long_link",
            "delete from aot_key_int_long_child",
            "delete from aot_key_int_long_parent",
            "delete from aot_key_converted_link",
            "delete from aot_key_nullable_link",
            "delete from aot_key_nullable_child",
            "delete from aot_key_nullable_parent",
            "insert into aot_key_int_long_parent (id) values (1), (2)",
            "insert into aot_key_int_long_child (id) values (9000000001), (9000000002)",
            "insert into aot_key_int_long_link (id, parent_id, child_id) values (101, 1, 9000000001), (102, 1, 9000000001), (103, 1, 9999999999)",
            "insert into aot_key_converted_link (id, parent_id, child_id) values (201, 'v=12.5', 1), (202, 'v=12.5', 1), (203, 'v=12.5', 2), (204, 'v=12.5', 999)",
            "insert into aot_key_nullable_parent (id, tenant_id) values (1, null), (2, 1)",
            "insert into aot_key_nullable_child (id) values (10), (20)",
            "insert into aot_key_nullable_link (id, parent_tenant, parent_id, child_id) values (301, 1, 2, 10), (302, null, 1, 20)"
        })
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            command.ExecuteNonQuery();
        }
    }

    private static async Task WriteNewEvidenceAsync(string path, string contents, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var bytes = Encoding.UTF8.GetBytes(contents);
        await stream.WriteAsync(bytes, cancellationToken);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "nextorm.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate repository root from test output directory.");
    }

    private static InMemoryDataContext CreateAotMemContext()
    {
        var memCtx = new InMemoryDataContext();
        memCtx.From<AotMemCity>().WithData(new[]
        {
            new AotMemCity { Id = 1, Name = "Riga" },
            new AotMemCity { Id = 2, Name = "Oslo" },
        });
        memCtx.From<AotMemPerson>().WithData(new[]
        {
            new AotMemPerson { Id = 1, Name = "Ann", Age = 25, CityId = 1 },
            new AotMemPerson { Id = 2, Name = "Bob", Age = 35, CityId = 1 },
            new AotMemPerson { Id = 3, Name = "Cy", Age = 45, CityId = 2 },
            new AotMemPerson { Id = 4, Name = "Dee", Age = null, CityId = 2 },
        });
        memCtx.From<AotMemNode>(b => b.HasOne(n => n.Parent, n => n.ParentId));
        memCtx.From<AotMemNode>().WithData(new[]
        {
            new AotMemNode { Id = 1, ParentId = 0, Name = "root" },
            new AotMemNode { Id = 2, ParentId = 1, Name = "mid" },
            new AotMemNode { Id = 3, ParentId = 2, Name = "leaf" },
        });
        return memCtx;
    }

    [Table("b557_aot_big")]
    private sealed class AotPgBigRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public int Value { get; set; }
    }

    private sealed class PgBarrierInterceptor(
        ManualResetEventSlim entered, ManualResetEventSlim release) : IQueryInterceptor
    {
        private int _fired;

        public void CommandExecuted(CommandEventData eventData, System.Data.Common.DbCommand command, TimeSpan elapsed)
        {
            if (Interlocked.Exchange(ref _fired, 1) == 0)
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(60));
            }
        }
    }

    // #557 round-2 RC-5 JIT mirror of the runner pg-async-*-cancel scenarios (same values contract).
    private static string RunPgStartedCancelMirror(bool list)
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(route))
            return "skipped-no-route";
        using var pg = new PostgresDataContext(route, new DataContextBuilder());
        using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_big; create table b557_aot_big (id integer primary key, value integer); insert into b557_aot_big select g, g from generate_series(1, 100000) g"))
        {
        }

        var prepared = pg.GetPreparedQueryCommand(
            pg.From<AotPgBigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
            false, true, CancellationToken.None);
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        pg.AddInterceptor(new PgBarrierInterceptor(entered, release));
        using var cts = new CancellationTokenSource();
        Task task;
        if (list)
            task = Task.Run(() => prepared.ToListAsync(pg, cts.Token, new object[] { 1 }));
        else
            task = Task.Run(() => prepared.ExecuteScalarAsync(pg, throwIfNull: true, cts.Token, new object[] { 1 }));
        string outcome;
        var started = false;
        try
        {
            if (!entered.Wait(TimeSpan.FromSeconds(30)))
                return "barrier-timeout";
            started = !task.IsCompleted;
            cts.Cancel();
        }
        finally
        {
            release.Set();
        }

        try
        {
            task.GetAwaiter().GetResult();
            outcome = "no-exception";
        }
        catch (OperationCanceledException)
        {
            outcome = "OperationCanceledException";
        }

        var intact = pg.From<AotPgBigRow>().Where(x => x.Id == 3).Select(x => x.Id).First() == 3;
        using (var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_big"))
        {
        }

        return $"started={(started ? "true" : "false")};outcome={outcome};completedResultIntact={(intact ? "true" : "false")}";
    }

    private static Dictionary<string, JitScenarioResult> RunJitScenarios(string databasePath)
    {
        using var context = new SqliteDataContext(
            string.Format(SqliteTestProvider.ConnectionString, databasePath), new DataContextBuilder());
        var results = new Dictionary<string, JitScenarioResult>(StringComparer.Ordinal)
        {
            ["interface-entity"] = CaptureJit(() =>
                string.Join(",", context.From<ISimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList())),
            ["captured-predicate"] = CaptureJit(() =>
            {
                var minimum = 5;
                var count = context.From<SimpleEntity>().Where(x => x.Id > minimum).Count();
                return $"minimum={minimum},count={count}";
            }),
            ["anonymous-projection"] = CaptureJit(() =>
            {
                var rows = context.From<IComplexEntity>().OrderBy(x => x.Id)
                    .Select(x => new { x.Id, x.String }).ToList();
                return string.Join(";", rows.Select(row => $"id={row.Id},string={row.String}"));
            }),
            ["nullable-scalar"] = CaptureJit(() =>
            {
                var values = context.From<IComplexEntity>().OrderBy(x => x.Id).Select(x => x.Int).ToList();
                return string.Join(",", values.Select(value => value?.ToString() ?? "null"));
            }),
            ["sqlite-json"] = CaptureJit(() =>
            {
                var value = context.From<SimpleEntity>().Where(x => x.Id == 1)
                    .Select(x => new
                    {
                        Extract = SqlFunctions.Sqlite.json_extract<string>("{\"a\":\"hello\"}", "$.a"),
                        Text = SqlFunctions.Sqlite.json_get_text("{\"a\":\"hello\"}", "$.a")
                    }).First();
                return $"extract={value.Extract},text={value.Text}";
            }),
            ["aot-numeric-operator"] = CaptureJit(() =>
            {
                var left = System.Linq.Expressions.Expression.Parameter(typeof(decimal?), "a");
                var right = System.Linq.Expressions.Expression.Parameter(typeof(decimal?), "b");
                var body = System.Linq.Expressions.Expression.MakeBinary(
                    System.Linq.Expressions.ExpressionType.Divide, left, right);
                var divide = System.Linq.Expressions.Expression
                    .Lambda<Func<decimal?, decimal?, decimal?>>(body, left, right)
                    .Compile();
                return $"decimalOperatorResolution=available;divide={divide(3m, 2m)?.ToString() ?? "null"}";
            }),
            ["groupby-aggregates"] = CaptureJit(() =>
            {
                var groups = context.From<IComplexEntity>().GroupBy(x => x.Int)
                    .Having(g => SqlFunctions.Sql.count() > 1)
                    .Select(g => new { g.Int, Count = SqlFunctions.Sql.count(), Sum = SqlFunctions.Sql.sum(g.Id) })
                    .ToList();
                return string.Join(";", groups.Select(group =>
                    $"int={group.Int?.ToString() ?? "null"},count={group.Count},sum={group.Sum}"));
            }),
            ["selectgroup-keyed"] = CaptureJit(() =>
            {
                var groups = context.From<IComplexEntity>()
                    .SelectGroup(x => new { x.Int, Count = SqlFunctions.Sql.count() })
                    .ToList();
                return string.Join(";", groups
                    .OrderBy(group => group.Int is null ? 1 : 0)
                    .ThenBy(group => group.Int)
                    .Select(group => $"int={group.Int?.ToString() ?? "null"},count={group.Count}"));
            }),
            ["selectgroup-having"] = CaptureJit(() =>
            {
                var groups = context.From<IComplexEntity>()
                    .SelectGroupHaving(
                        x => new { x.Int, Count = SqlFunctions.Sql.count() },
                        result => result.Count > 1)
                    .ToList();
                return string.Join(";", groups
                    .OrderBy(group => group.Int is null ? 1 : 0)
                    .ThenBy(group => group.Int)
                    .Select(group => $"int={group.Int?.ToString() ?? "null"},count={group.Count}"));
            }),
            ["extreme-min"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .SelectWhereMin(row => row.Id)
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
            }),
            ["extreme-max"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .SelectWhereMax(row => row.Id)
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
            }),
            ["extreme-group"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .SelectWhereMin(row => row.Id, groupBy: row => row.Id % 2)
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
            }),
            ["correlated-any"] = CaptureJit(() =>
            {
                var ids = context.From<SimpleEntity>()
                    .Where(row => context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Any())
                    .OrderBy(row => row.Id)
                    .Select(row => row.Id)
                    .ToList();
                return string.Join(";", ids);
            }),
            ["correlated-count"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .Select(row => new { row.Id, N = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Count() })
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.N}"));
            }),
            ["correlated-scalar-first"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .Select(row => new { row.Id, V = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Select(inner => inner.Id).FirstOrDefault() })
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.V}"));
            }),
            ["correlated-sum"] = CaptureJit(() =>
            {
                var rows = context.From<SimpleEntity>()
                    .Select(row => new { row.Id, S = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Sum(inner => inner.Numeric) })
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.S?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}"));
            }),
            ["correlated-nested-depth2"] = CaptureJit(() =>
            {
                var ids = context.From<SimpleEntity>()
                    .Where(outer => context.From<IComplexEntity>().Where(inner => context.From<SimpleEntity>().Where(leaf => leaf.Id == outer.Id && leaf.Id == inner.Int).Any()).Any())
                    .OrderBy(outer => outer.Id)
                    .Select(outer => outer.Id)
                    .ToList();
                return string.Join(";", ids);
            }),
            ["correlated-exists"] = CaptureJit(() =>
            {
                var ids = context.From<SimpleEntity>()
                    .Where(outer => SqlFunctions.Sql.exists(context.From<IComplexEntity>().Where(inner => inner.Int == outer.Id)))
                    .OrderBy(outer => outer.Id)
                    .Select(outer => outer.Id)
                    .ToList();
                return string.Join(";", ids);
            }),
            ["streaming-writers"] = CaptureJit(() =>
            {
                using var csvOutput = new MemoryStream();
                context.From<SimpleEntity>().Where(x => x.Id <= 3).OrderBy(x => x.Id).WriteCsv(csvOutput, new CsvStreamOptions());
                using var jsonOutput = new MemoryStream();
                context.From<SimpleEntity>().Where(x => x.Id <= 3).OrderBy(x => x.Id).WriteJson(jsonOutput, new JsonStreamOptions());
                return $"csv={Encoding.UTF8.GetString(csvOutput.ToArray())}|json={Encoding.UTF8.GetString(jsonOutput.ToArray())}";
            }),
            ["inmemory-filter"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(",", memCtx.From<AotMemPerson>().Where(x => x.Age > 30).Select(x => x.Id).ToList());
            }),
            ["inmemory-join"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(";", memCtx.From<AotMemPerson>().Join(memCtx.From<AotMemCity>(), (a, b) => a.CityId == b.Id).Where(p => p.Item1.Age > 30).Select(p => p.Item1.Name + "@" + p.Item2.Name).ToList());
            }),
            ["inmemory-group-aggregate"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(";", memCtx.From<AotMemPerson>().GroupBy(x => x.CityId).Select(x => new { x.CityId, Count = SqlFunctions.Sql.count() }).ToList().Select(r => $"{r.CityId}:{r.Count}"));
            }),
            ["inmemory-sort-project"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(",", memCtx.From<AotMemPerson>().OrderByDescending(x => x.Name).Select(x => x.Name).ToList());
            }),
            ["inmemory-nullable-navigation"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(";", memCtx.From<AotMemNode>().OrderBy(n => n.Id).Select(n => n.Parent!.Name).ToList().Select(v => v ?? "null"));
            }),
            ["inmemory-correlated-capture"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                var minAge = 30;
                string RunOnce() => string.Join(",", memCtx.From<AotMemPerson>()
                    .Where(it => SqlFunctions.Sql.exists(memCtx.From<AotMemPerson>().Where(s => s.Id == it.Id && s.Age > minAge)))
                    .Select(it => it.Id)
                    .ToList());
                var first = RunOnce();
                minAge = 40;
                var second = RunOnce();
                return $"first={first};second={second}";
            }),
            ["inmemory-setop"] = CaptureJit(() =>
            {
                using var memCtx = CreateAotMemContext();
                return string.Join(",", memCtx.From<AotMemPerson>().Where(x => x.Id <= 2).Select(x => x.Id).Union(memCtx.From<AotMemPerson>().Where(x => x.Id >= 3).Select(x => x.Id)).ToList());
            }),
            ["binding-hit-owner-change"] = CaptureJit(() =>
            {
                var holder = new BindingHolder { Value = 2 };
                string RunOnce() => string.Join(",", context.From<SimpleEntity>().Where(x => x.Id > holder.Value).Select(x => x.Id).ToList());
                var first = RunOnce();
                var before = BindingCounters();
                holder.Value = 5;
                var second = RunOnce();
                var after = BindingCounters();
                return $"first={first};second={second};layout={after.Item1 - before.Item1};lookup={after.Item2 - before.Item2};baked={after.Item3 - before.Item3}";
            }),
            ["binding-repeat-hit"] = CaptureJit(() =>
            {
                var holder = new BindingHolder { Value = 3 };
                string RunOnce() => string.Join(",", context.From<SimpleEntity>().Where(x => x.Id >= holder.Value && x.Id <= holder.Value).Select(x => x.Id).ToList());
                var first = RunOnce();
                holder.Value = 4;
                var second = RunOnce();
                return $"first={first};second={second}";
            }),
            ["binding-innull"] = CaptureJit(() =>
            {
                var ids = new List<int?> { 1, null, 3 };
                return string.Join(",", context.From<SimpleEntity>().Where(x => ids.Contains((int?)x.Id)).Select(x => x.Id).ToList());
            }),
            ["binding-prepared-batch"] = CaptureJit(() =>
            {
                var prepared = context.CreateBatchBuilder()
                    .Query(db => db.From<SimpleEntity>().Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id))
                    .Prepare();
                return $"first={string.Join(",", prepared.ToList(1))};second={string.Join(",", prepared.ToList(3))}";
            }),
            ["pg-streaming-cancel"] = CaptureJit(() =>
            {
                // #557 B2 RC-5 JIT mirror of the runner scenario (same values contract).
                var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                using var pg = new PostgresDataContext(route, new DataContextBuilder());
                using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_row; create table b557_aot_row (id integer primary key); insert into b557_aot_row (id) values (1), (2), (3), (4), (5)"))
                {
                }

                var prepared = pg.From<AotPgRow>()
                    .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                    .OrderBy(x => x.Id)
                    .Select(x => x.Id)
                    .PrepareStreaming();
                using var cts = new CancellationTokenSource();
                var enumerator = prepared.ToAsyncEnumerable(pg, cts.Token, new object[] { 1 }).GetAsyncEnumerator();
                try
                {
                    var received = new List<int>();
                    while (received.Count < 2)
                    {
                        if (!enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                            break;
                        received.Add(enumerator.Current);
                    }

                    cts.Cancel();
                    string outcome;
                    try
                    {
                        enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult();
                        outcome = "no-exception";
                    }
                    catch (OperationCanceledException)
                    {
                        outcome = "OperationCanceledException";
                    }

                    return $"received={received.Count};rowsRemaining=3;outcome={outcome}";
                }
                finally
                {
                    enumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    using var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_row");
                }
            }),
            ["pg-async-list-cancel"] = CaptureJit(() => RunPgStartedCancelMirror(list: true)),
            ["pg-async-scalar-cancel"] = CaptureJit(() => RunPgStartedCancelMirror(list: false)),
            ["pg-batch-lifecycle"] = CaptureJit(() => RunPgBatchLifecycleMirror()),
            ["materializer-pinned-ctor"] = CaptureJit(() =>
            {
                var rows = context.From<IComplexEntity>().OrderBy(x => x.Id)
                    .Select(x => new MatCtorDto(x.String ?? "", x.Id)).ToList();
                return string.Join(";", rows.Select(r => $"{r.Origin}:{r.Id}:{r.Name}"));
            }),
            ["materializer-fallback-ctor"] = CaptureJit(() =>
            {
                var rows = context.From<FallbackMatDto>().OrderBy(x => x.Id).Select(x => x).ToList();
                return string.Join(";", rows.Select(r => $"{r.Id}:{r.Name}"));
            }),
            ["materializer-dbnull-default"] = CaptureJit(() =>
            {
                var firstInt = context.From<IComplexEntity>().OrderBy(x => x.Id).Select(x => x.Int).FirstOrDefault();
                var nullCount = context.From<IComplexEntity>().Where(x => x.Int == null).Count();
                return $"firstInt={firstInt?.ToString() ?? "null"};nullCount={nullCount}";
            }),
            ["materializer-hit-reuse"] = CaptureJit(() =>
            {
                long Read(string name) => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                string RunOnce()
                {
                    var cmd = (QueryCommand<long>)context.From<IComplexEntity>().Where(x => x.Id > 100000).Select(x => x.Id);
                    var prep = context.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
                    return string.Join(",", context.ToList(prep, default(ReadOnlySpan<object?>)));
                }
                context.PurgeQueryCache();
                var builds0 = Read("Builds"); var hits0 = Read("Hits");
                _ = RunOnce();
                var builds1 = Read("Builds");
                context.PurgeQueryCache();
                var rows = RunOnce();
                return $"rows=[{rows}];builds={Read("Builds") - builds0};firstBuilds={builds1 - builds0};hits={Read("Hits") - hits0}";
            }),
            ["scalar558-delegate"] = CaptureJit(() =>
            {
                // #558 B2 C06 JIT mirror of the runner scalar558-delegate scenario (same markers).
                long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                var before = Invocations();
                var scalar = context.From<SimpleEntity>().Where(x => x.Id == 1).Select(x => x.Id).ExecuteScalar();
                var afterScalar = Invocations();
                var first = context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault();
                var afterFirst = Invocations();
                var count = context.From<SimpleEntity>().Where(x => x.Id >= 1).Count();
                var afterCount = Invocations();
                var any = context.From<SimpleEntity>().Where(x => x.Id == 1).Any();
                var afterAny = Invocations();
                return $"scalar={scalar};scalarInv={afterScalar - before};first={first};firstInv={afterFirst - afterScalar};count={count};countInv={afterCount - afterFirst};any={any};anyInv={afterAny - afterCount}";
            }),
            ["scalar558-async-delegate"] = CaptureJit(() =>
            {
                // #558 B2 round-1 C06 JIT mirror of the runner scalar558-async-delegate scenario.
                long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                var before = Invocations();
                var scalar = ((QueryCommand<int>)context.From<SimpleEntity>().Where(x => x.Id == 1).Select(x => x.Id))
                    .ExecuteScalarAsync(CancellationToken.None).GetAwaiter().GetResult();
                var afterScalar = Invocations();
                var first = ((QueryCommand<int>)context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id))
                    .FirstOrDefaultAsync(CancellationToken.None).GetAwaiter().GetResult();
                var afterFirst = Invocations();
                var count = context.From<SimpleEntity>().Where(x => x.Id >= 1).CountAsync().GetAwaiter().GetResult();
                var afterCount = Invocations();
                return $"scalar={scalar};scalarInv={afterScalar - before};first={first};firstInv={afterFirst - afterScalar};count={count};countInv={afterCount - afterFirst}";
            }),
            ["batch558-mapper"] = CaptureJit(() =>
            {
                // #558 B2 round-1 C06 JIT mirror of the runner batch558-mapper scenario.
                long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                var prepared = context.CreateBatchBuilder()
                    .Query(db => db.From<SimpleEntity>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id))
                    .Prepare();
                var beforePrepared = Invocations();
                var preparedRows = prepared.ToList(3);
                var afterPrepared = Invocations();
                var beforeFluent = Invocations();
                var fluentResult = context.CreateBatchBuilder()
                    .AddQuery(context.From<SimpleEntity>().Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
                    .Execute();
                var afterFluent = Invocations();
                return $"prepared=[{string.Join(",", preparedRows)}];preparedInv={afterPrepared - beforePrepared};fluent=[{string.Join(",", fluentResult.Read<int>())}];fluentInv={afterFluent - beforeFluent}";
            }),
            ["raw558-scalar-entity"] = CaptureJit(() =>
            {
                // #558 B3 C13 JIT mirror of the runner raw558-scalar-entity scenario.
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                var beforeScalar = Builds();
                int[] ids;
                using (var scalarResult = context.ExecuteRaw("select id from simple_entity order by id"))
                    ids = scalarResult.Read<int>().ToArray();
                var afterScalar = Builds();
                var beforeEntity = Builds();
                SimpleEntity[] rows;
                using (var entityResult = context.ExecuteRaw("select id from simple_entity order by id"))
                    rows = entityResult.Read<SimpleEntity>().ToArray();
                var afterEntity = Builds();
                return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
            }),
            ["raw558-pg-record"] = CaptureJit(() =>
            {
                // #558 B3 round-1 C13 JIT mirror of the runner raw558-pg-record scenario.
                var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using var pg = new PostgresDataContext(route, new DataContextBuilder());
                var beforeRow = Builds();
                Tuple<int, string> row;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text) as v"))
                    row = result.Read<Tuple<int, string>>()[0];
                var afterRow = Builds();
                var beforeRow3 = Builds();
                Tuple<int, string, int> row3;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer) as v"))
                    row3 = result.Read<Tuple<int, string, int>>()[0];
                var afterRow3 = Builds();
                var beforeRow4 = Builds();
                Tuple<int, string, int, bool> row4;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean) as v"))
                    row4 = result.Read<Tuple<int, string, int, bool>>()[0];
                var afterRow4 = Builds();
                var beforeRow5 = Builds();
                Tuple<int, string, int, bool, long> row5;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint) as v"))
                    row5 = result.Read<Tuple<int, string, int, bool, long>>()[0];
                var afterRow5 = Builds();
                var beforeRow6 = Builds();
                Tuple<int, string, int, bool, long, decimal> row6;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint, 2.5::numeric) as v"))
                    row6 = result.Read<Tuple<int, string, int, bool, long, decimal>>()[0];
                var afterRow6 = Builds();
                var beforeRow7 = Builds();
                Tuple<int, string, int, bool, long, decimal, Guid> row7;
                using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint, 2.5::numeric, '11111111-2222-3333-4444-555555555555'::uuid) as v"))
                    row7 = result.Read<Tuple<int, string, int, bool, long, decimal, Guid>>()[0];
                var afterRow7 = Builds();
                var beforeRow1 = Builds();
                Tuple<int> row1;
                using (var result = pg.ExecuteRaw("select row(7::integer) as v"))
                    row1 = result.Read<Tuple<int>>()[0];
                var afterRow1 = Builds();
                return $"row={row.Item1},{row.Item2};rowBuilds={afterRow - beforeRow};row3={row3.Item1},{row3.Item2},{row3.Item3};row3Builds={afterRow3 - beforeRow3};row4={row4.Item1},{row4.Item2},{row4.Item3},{row4.Item4};row4Builds={afterRow4 - beforeRow4};row5={row5.Item1},{row5.Item2},{row5.Item3},{row5.Item4},{row5.Item5};row5Builds={afterRow5 - beforeRow5};row6={row6.Item1},{row6.Item2},{row6.Item3},{row6.Item4},{row6.Item5},{row6.Item6.ToString(System.Globalization.CultureInfo.InvariantCulture)};row6Builds={afterRow6 - beforeRow6};row7={row7.Item1},{row7.Item2},{row7.Item3},{row7.Item4},{row7.Item5},{row7.Item6.ToString(System.Globalization.CultureInfo.InvariantCulture)},{row7.Item7};row7Builds={afterRow7 - beforeRow7};row1={row1.Item1};row1Builds={afterRow1 - beforeRow1}";
            }),
            ["raw558-lazy-cursor"] = CaptureJit(() =>
            {
                // #558 B3 round-1 C13 JIT mirror of the runner raw558-lazy-cursor scenario.
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                var beforeLazy = Builds();
                var lazyIds = new List<int>();
                using (var result = context.ExecuteRaw("select id from simple_entity order by id"))
                {
                    var lazyEnumerator = result.ReadAsync<int>().GetAsyncEnumerator();
                    try
                    {
                        while (lazyEnumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                            lazyIds.Add(lazyEnumerator.Current);
                    }
                    finally
                    {
                        lazyEnumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    }
                }
                var afterLazy = Builds();
                var beforeCursor = Builds();
                var cursorIds = new List<int>();
                using (var result = context.ExecuteRaw("select id from simple_entity order by id"))
                {
                    foreach (var set in result)
                    {
                        var cursorEnumerator = set.ReadAsync<int>().GetAsyncEnumerator();
                        try
                        {
                            while (cursorEnumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                                cursorIds.Add(cursorEnumerator.Current);
                        }
                        finally
                        {
                            cursorEnumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
                        }
                    }
                }
                var afterCursor = Builds();
                return $"lazy=[{string.Join(",", lazyIds)}];lazyBuilds={afterLazy - beforeLazy};cursor=[{string.Join(",", cursorIds)}];cursorBuilds={afterCursor - beforeCursor}";
            }),
            ["raw558-char-scalar"] = CaptureJit(() =>
            {
                // Round 12 JIT mirror of the runner raw558-char-scalar scenario.
                long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using (var s1 = context.ExecuteRaw("drop table if exists b558rawn_char")) { }
                using (var s2 = context.ExecuteRaw("create table b558rawn_char (id integer primary key, code text)")) { }
                using (var s3 = context.ExecuteRaw("insert into b558rawn_char (id, code) values (1, 'x'), (2, 'y')")) { }
                var before = Invocations();
                var first = context.From<Raw558CharRow>().OrderBy(x => x.Id).Select(x => x.Code).First();
                var after = Invocations();
                return $"char={first};invocations={after - before}";
            }),
            ["raw558-mssql"] = CaptureJit(() =>
            {
                var route = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using var ms = new SqlServerDataContext(route, new DataContextBuilder());
                using (var s1 = ms.ExecuteRaw("if object_id('b558rawn_ms') is not null drop table b558rawn_ms")) { }
                using (var s2 = ms.ExecuteRaw("create table b558rawn_ms (id int primary key, value int, name nvarchar(100))")) { }
                using (var s3 = ms.ExecuteRaw("insert into b558rawn_ms (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
                var beforeScalar = Builds();
                int[] ids;
                using (var result = ms.ExecuteRaw("select id from b558rawn_ms order by id"))
                    ids = result.Read<int>().ToArray();
                var afterScalar = Builds();
                var beforeEntity = Builds();
                Raw558MsRow[] rows;
                using (var result = ms.ExecuteRaw("select id, name from b558rawn_ms order by id"))
                    rows = result.Read<Raw558MsRow>().ToArray();
                var afterEntity = Builds();
                return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
            }),
            ["raw558-mysql"] = CaptureJit(() =>
            {
                var route = Environment.GetEnvironmentVariable("NEXTORM_MYSQL_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using var my = new MySqlDataContext(route, new DataContextBuilder());
                using (var s1 = my.ExecuteRaw("drop table if exists b558rawn_my")) { }
                using (var s2 = my.ExecuteRaw("create table b558rawn_my (id int primary key, value int, name text)")) { }
                using (var s3 = my.ExecuteRaw("insert into b558rawn_my (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
                var beforeScalar = Builds();
                int[] ids;
                using (var result = my.ExecuteRaw("select id from b558rawn_my order by id"))
                    ids = result.Read<int>().ToArray();
                var afterScalar = Builds();
                var beforeEntity = Builds();
                Raw558MyRow[] rows;
                using (var result = my.ExecuteRaw("select id, name from b558rawn_my order by id"))
                    rows = result.Read<Raw558MyRow>().ToArray();
                var afterEntity = Builds();
                return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
            }),
            ["raw558-mariadb"] = CaptureJit(() =>
            {
                var route = Environment.GetEnvironmentVariable("NEXTORM_MARIADB_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using var maria = new MariaDbDataContext(route, new DataContextBuilder());
                using (var s1 = maria.ExecuteRaw("drop table if exists b558rawn_maria")) { }
                using (var s2 = maria.ExecuteRaw("create table b558rawn_maria (id int primary key, value int, name text)")) { }
                using (var s3 = maria.ExecuteRaw("insert into b558rawn_maria (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
                var beforeScalar = Builds();
                int[] ids;
                using (var result = maria.ExecuteRaw("select id from b558rawn_maria order by id"))
                    ids = result.Read<int>().ToArray();
                var afterScalar = Builds();
                var beforeEntity = Builds();
                Raw558MariaRow[] rows;
                using (var result = maria.ExecuteRaw("select id, name from b558rawn_maria order by id"))
                    rows = result.Read<Raw558MariaRow>().ToArray();
                var afterEntity = Builds();
                return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
            }),
            ["raw558-clickhouse"] = CaptureJit(() =>
            {
                var route = Environment.GetEnvironmentVariable("NEXTORM_CLICKHOUSE_CONNECTION");
                if (string.IsNullOrWhiteSpace(route))
                    return "skipped-no-route";
                long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
                    + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
                    .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
                using var ch = new ClickHouseDataContext(route, new DataContextBuilder());
                using (var s1 = ch.ExecuteRaw("drop table if exists b558rawn_ch")) { }
                using (var s2 = ch.ExecuteRaw("create table b558rawn_ch (id Int32, value Int32, name Nullable(String)) engine = Memory")) { }
                using (var s3 = ch.ExecuteRaw("insert into b558rawn_ch (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
                var beforeScalar = Builds();
                int[] ids;
                using (var result = ch.ExecuteRaw("select id from b558rawn_ch order by id"))
                    ids = result.Read<int>().ToArray();
                var afterScalar = Builds();
                var beforeEntity = Builds();
                Raw558ChRow[] rows;
                using (var result = ch.ExecuteRaw("select id, name from b558rawn_ch order by id"))
                    rows = result.Read<Raw558ChRow>().ToArray();
                var afterEntity = Builds();
                return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
            }),
            // #554 corrective + round 2 (554-native-hit-set): the JIT control mirrors
            // the runner's signals exactly — store holder-count deltas for Set, and
            // for a factual hit the layout-bind counter delta + Bound wrapper type,
            // with a Cache=false recompilation control in the same batch.
            ["publish-miss-hit"] = CaptureJit(() =>
            {
                static bool IsBound(object prep) => prep.GetType().Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal);
                var counter = new CountingPrepInterceptor();
                using var pctx = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath),
                    new DataContextBuilder().AddPreparationInterceptor(counter));
                pctx.PurgeQueryCache();
                var box = new CountingBox();
                var cmd1 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                var (p0, u0) = (counter.Probes, counter.Publications);
                var baked0 = BindingCounters().Item3;
                _ = pctx.GetPreparedQueryCommand(cmd1, false, true, CancellationToken.None);
                var missPublish = counter.Publications - u0;
                var missBaked = BindingCounters().Item3 - baked0;
                var cmd2 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                var (p1, u1) = (counter.Probes, counter.Publications);
                var layout0 = BindingCounters().Item1;
                var prep2 = pctx.GetPreparedQueryCommand(cmd2, false, true, CancellationToken.None);
                var hitLookup = counter.Probes - p1;
                var hitPublish = counter.Publications - u1;
                var hitLayout = BindingCounters().Item1 - layout0;
                var hitBound = IsBound(prep2) ? 1 : 0;
                var cmd3 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                cmd3.Cache = false;
                var (p2, u2) = (counter.Probes, counter.Publications);
                var layoutPre = BindingCounters().Item1;
                var prep3 = pctx.GetPreparedQueryCommand(cmd3, false, true, CancellationToken.None);
                var recompLookup = counter.Probes - p2;
                var recompPublish = counter.Publications - u2;
                var recompLayout = BindingCounters().Item1 - layoutPre;
                var recompBound = IsBound(prep3) ? 1 : 0;
                return $"missPublish={missPublish};missBaked={missBaked};hitLookup={hitLookup};hitPublish={hitPublish};hitLayout={hitLayout};hitBound={hitBound};recompileLookup={recompLookup};recompilePublish={recompPublish};recompileLayout={recompLayout};recompileBound={recompBound}";
            }),
            ["publish-cachefalse"] = CaptureJit(() =>
            {
                static bool IsBound(object prep) => prep.GetType().Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal);
                var counter = new CountingPrepInterceptor();
                using var pctx = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath),
                    new DataContextBuilder().AddPreparationInterceptor(counter));
                pctx.PurgeQueryCache();
                var box = new CountingBox();
                var cmd = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                cmd.Cache = false;
                var (p0, u0) = (counter.Probes, counter.Publications);
                var r0 = box.Reads;
                var layout0 = BindingCounters().Item1;
                var prep = pctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
                return $"publish={counter.Publications - u0};lookup={counter.Probes - p0};cacheAfter={cmd.Cache};getterReads={box.Reads - r0};layout={BindingCounters().Item1 - layout0};bound={(IsBound(prep) ? 1 : 0)}";
            }),
            ["publish-datacte"] = CaptureJit(() =>
            {
                var pgCounter = new CountingPrepInterceptor();
                using var pg = new PostgresDataContext(
                    "Host=localhost;Port=5432;Database=nextorm;Username=nextorm;Password=nextorm",
                    new DataContextBuilder().AddPreparationInterceptor(pgCounter));
                pg.PurgeQueryCache();
                var box = new CountingBox();
                QueryCommand<int> DataCte()
                {
                    var insert = pg.With("ins", pg.CreateInsertBuilder<SimpleEntity>()
                        .Value(x => x.Id, 5)
                        .Returning(x => new { x.Id }));
                    return (QueryCommand<int>)insert.From("ins").Where(r => r.Id > box.Value).Select(r => r.Id);
                }
                QueryCommand<int> CteRead()
                {
                    var body = pg.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                    return (QueryCommand<int>)pg.With("recent", body).From("recent").Select(t => t["id"].AsInt);
                }
                var dc1 = DataCte();
                var (p0, u0) = (pgCounter.Probes, pgCounter.Publications);
                var preDc1 = box.Reads;
                _ = pg.GetPreparedQueryCommand(dc1, false, true, CancellationToken.None);
                var dcLookup1 = pgCounter.Probes - p0;
                var dcPublish1 = pgCounter.Publications - u0;
                var dcReads = box.Reads - preDc1;
                var dc2 = DataCte();
                var (p1, u1) = (pgCounter.Probes, pgCounter.Publications);
                _ = pg.GetPreparedQueryCommand(dc2, false, true, CancellationToken.None);
                var dcLookup2 = pgCounter.Probes - p1;
                var dcPublish2 = pgCounter.Publications - u1;
                var cr1 = CteRead();
                var (p2, u2) = (pgCounter.Probes, pgCounter.Publications);
                var preCr1 = box.Reads;
                _ = pg.GetPreparedQueryCommand(cr1, false, true, CancellationToken.None);
                var crLookup = pgCounter.Probes - p2;
                var crPublish = pgCounter.Publications - u2;
                var crReads1 = box.Reads - preCr1;
                var cr2 = CteRead();
                var (p3, u3) = (pgCounter.Probes, pgCounter.Publications);
                var preCr2 = box.Reads;
                _ = pg.GetPreparedQueryCommand(cr2, false, true, CancellationToken.None);
                return $"dataCteLookup1={dcLookup1};dataCtePublish1={dcPublish1};dataCteLookup2={dcLookup2};dataCtePublish2={dcPublish2};cteReadLookup={crLookup};cteReadPublish={crPublish};cteReadHitLookup={pgCounter.Probes - p3};cteReadHitPublish={pgCounter.Publications - u3};dcReads={dcReads};crReadsMiss={crReads1};crReadsHit={box.Reads - preCr2}";
            }),
            ["publish-atomic-concurrent"] = CaptureJit(() =>
            {
                var counter = new AtomicPrepCounter555();
                using (var purgeCtx = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath), new DataContextBuilder()))
                    purgeCtx.PurgeQueryCache();
                var allIds = context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
                const int n = 8;
                using var gate = new ManualResetEventSlim(false);
                var results = new string?[n];
                var planRefs = new object?[n];
                var tasks = new Task[n];
                for (var i = 0; i < n; i++)
                {
                    var idx = i;
                    tasks[idx] = Task.Run(() =>
                    {
                        using var c = new SqliteDataContext(
                            string.Format(SqliteTestProvider.ConnectionString, databasePath),
                            new DataContextBuilder().AddPreparationInterceptor(counter));
                        var box = new AtomicBox555 { Value = idx };
                        var cmd = (QueryCommand<int>)c.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
                        gate.Wait();
                        var prep = c.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
                        var rows = c.ToList(prep, default(ReadOnlySpan<object?>));
                        planRefs[idx] = PlanRefOf555(prep);
                        results[idx] = string.Join(",", rows);
                    });
                }
                gate.Set();
                Task.WaitAll(tasks);
                var capturedPublishTotal = counter.Publications;
                var samePlanCaptured = planRefs.All(pr => ReferenceEquals(pr, planRefs[0]));
                var rowsOk = true;
                for (var i = 0; i < n; i++)
                {
                    var expected = string.Join(",", allIds.Where(id => id > i));
                    if (results[i] != expected)
                        rowsOk = false;
                }
                using (var purgeCtx2 = new SqliteDataContext(string.Format(SqliteTestProvider.ConnectionString, databasePath), new DataContextBuilder()))
                    purgeCtx2.PurgeQueryCache();
                var literalRefs = new object?[4];
                var literalBound = 0;
                var litPub0 = counter.Publications;
                var litTasks = new Task[4];
                for (var i = 0; i < 4; i++)
                {
                    var idx = i;
                    litTasks[idx] = Task.Run(() =>
                    {
                        using var c = new SqliteDataContext(string.Format(SqliteTestProvider.ConnectionString, databasePath),
                            new DataContextBuilder().AddPreparationInterceptor(counter));
                        var cmd = (QueryCommand<int>)c.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
                        var prep = c.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
                        if (prep.GetType().Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal))
                            Interlocked.Increment(ref literalBound);
                        literalRefs[idx] = prep;
                    });
                }
                Task.WaitAll(litTasks);
                var literalSamePlan = literalRefs.All(p => ReferenceEquals(p, literalRefs[0]));
                var literalPublishTotal = counter.Publications - litPub0;
                return $"n={n};publishTotal={capturedPublishTotal};rowsOk={rowsOk};samePlanCaptured={samePlanCaptured};literalSamePlan={literalSamePlan};literalPublishTotal={literalPublishTotal};literalBound={literalBound};values={string.Join("|", results)}";
            }),
            ["publish-purge-republish"] = CaptureJit(() =>
            {
                var counter = new AtomicPrepCounter555();
                using var pctx = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath),
                    new DataContextBuilder().AddPreparationInterceptor(counter));
                pctx.PurgeQueryCache();
                var cmdA = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 2).Select(x => x.Id);
                var u0 = counter.Publications;
                var prepA = pctx.GetPreparedQueryCommand(cmdA, false, true, CancellationToken.None);
                var publishA = counter.Publications - u0;
                var rowsA = string.Join(",", pctx.ToList(prepA, default(ReadOnlySpan<object?>)));
                pctx.PurgeQueryCache();
                var cmdB = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
                var u1 = counter.Publications;
                var prepB = pctx.GetPreparedQueryCommand(cmdB, false, true, CancellationToken.None);
                var publishB = counter.Publications - u1;
                var rowsB = string.Join(",", pctx.ToList(prepB, default(ReadOnlySpan<object?>)));
                var cmdC = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
                var u2 = counter.Publications;
                var prepC = pctx.GetPreparedQueryCommand(cmdC, false, true, CancellationToken.None);
                var publishC = counter.Publications - u2;
                var rowsC = string.Join(",", pctx.ToList(prepC, default(ReadOnlySpan<object?>)));
                return $"publishA={publishA};publishB={publishB};publishC={publishC};sameRefBC={ReferenceEquals(prepB, prepC)};rowsA={rowsA};rowsB={rowsB};rowsC={rowsC}";
            }),
            ["generated-row-materializer"] = CaptureJit(() =>
            {
                // The native runner projects this shape through a [RowMaterializer] DTO, so its rows are
                // materialized by generated code; this control uses the expression path. Equal values
                // therefore prove the generated materializer reproduces the built-in one row for row.
                var rows = context.From<IComplexEntity>()
                    .OrderBy(x => x.Id)
                    .Select(x => new { x.Id, x.Int, x.String, x.Numeric })
                    .ToList();
                return string.Join(";", rows.Select(row =>
                    $"{row.Id}:{row.Int?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}:{row.String ?? "null"}:{row.Numeric?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}"));
            }),
            ["correlated-outer-member"] = CaptureJit(() =>
            {
                var rows = context.From<AotNavOrder>()
                    .Join<AotNavPerson>((order, person) => order.BuyerId == person.Id)
                    .Select(projection => new { projection.Item1.Id, N = context.From<AotNavOrder>().Where(inner => inner.BuyerId == projection.Item2.Id).Count() })
                    .ToList();
                return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.N}"));
            }),
            ["join-into"] = CaptureJit(() =>
            {
                var counter = new AotQueryCounter();
                context.AddInterceptor(counter);
                var parents = context.From<AotRelCustomer>()
                    .OrderBy(customer => customer.Id)
                    .JoinInto(
                        context.From<AotRelOrder>(),
                        (customer, order) => customer.Id == order.BuyerId,
                        customer => customer.Orders)
                    .ToList();
                return FormatRelCustomerGraph(parents, counter.CommandCount);
            }),
            ["load-with-single-query"] = CaptureJit(() =>
            {
                using var eagerContext = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath),
                    new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
                var counter = new AotQueryCounter();
                eagerContext.AddInterceptor(counter);
                var parents = eagerContext.From<AotRelCustomer>()
                    .OrderBy(customer => customer.Id)
                    .LoadWith(customer => customer.Orders)
                    .ToList();
                return FormatRelCustomerGraph(parents, counter.CommandCount);
            }),
            ["load-with-nested-single-query"] = CaptureJit(() =>
            {
                using var eagerContext = new SqliteDataContext(
                    string.Format(SqliteTestProvider.ConnectionString, databasePath),
                    new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
                var counter = new AotQueryCounter();
                eagerContext.AddInterceptor(counter);
                var parents = eagerContext.From<AotRelCustomer>()
                    .OrderBy(customer => customer.Id)
                    .LoadWith(
                        customer => customer.Orders,
                        childContext => childContext.From<AotRelOrder>().LoadWith(order => order.Approver))
                    .ToList();
                return FormatNestedRelCustomerGraph(parents, counter.CommandCount);
            })
        };

        // The shared catalog runs on both arms: the native binary executes the same declarations, so a
        // capability is only proven when these two produce the same text.
        foreach (var scenario in AotScenarioCatalog.Sqlite)
            results[scenario.Id] = CaptureJit(() => scenario.Run(context)?.ToString() ?? "null");

        return results;
    }

    private static Dictionary<string, string> RunManyToManyJitScenarios(string databasePath)
    {
        var connectionString = string.Format(SqliteTestProvider.ConnectionString, databasePath);
        var results = new Dictionary<string, string>(StringComparer.Ordinal);

        using (var context = new SqliteDataContext(
                   connectionString,
                   new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery)))
        {
            RegisterJunctionNavigation(context);
            var counter = new AotQueryCounter();
            context.AddInterceptor(counter);
            var parents = context.From<AotJunctionParent>()
                .Where(parent => parent.Id == 1_500_001_000 || parent.Id == 1_500_001_001)
                .OrderBy(parent => parent.Id)
                .JoinInto(
                    context.From<AotJunctionTag>(),
                    (parent, tag) => parent.Id > 0,
                    parent => parent.Tags)
                .ToList();
            results["join-into-many-to-many-join-into"] = FormatJunctionGraph(parents, counter.CommandCount);
        }

        using (var context = new SqliteDataContext(
                   connectionString,
                   new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery)))
        {
            RegisterJunctionNavigation(context);
            var counter = new AotQueryCounter();
            context.AddInterceptor(counter);
            var parents = context.From<AotJunctionParent>()
                .Where(parent => parent.Id == 1_500_001_000 || parent.Id == 1_500_001_001)
                .OrderBy(parent => parent.Id)
                .LoadWith(parent => parent.Tags)
                .ToList();
            results["join-into-many-to-many"] = FormatJunctionGraph(parents, counter.CommandCount);
        }

        EnsureCompositeJunctionTables(databasePath);
        using (var context = new SqliteDataContext(
                   connectionString,
                   new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery)))
        {
            RegisterCompositeJunctionNavigation(context);
            var counter = new AotQueryCounter();
            context.AddInterceptor(counter);
            var parents = context.From<AotCompositeJunctionParent>()
                .Where(parent => parent.Id == 1_500_002_000 || parent.Id == 1_500_002_001)
                .OrderBy(parent => parent.Id)
                .JoinInto(
                    context.From<AotCompositeJunctionTag>(),
                    (parent, tag) => parent.Id > 0,
                    parent => parent.Tags)
                .ToList();
            results["join-into-many-to-many-composite-join-into"] = FormatCompositeJunctionGraph(parents, counter.CommandCount);
        }

        using (var context = new SqliteDataContext(
                   connectionString,
                   new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery)))
        {
            RegisterCompositeJunctionNavigation(context);
            var counter = new AotQueryCounter();
            context.AddInterceptor(counter);
            var parents = context.From<AotCompositeJunctionParent>()
                .Where(parent => parent.Id == 1_500_002_000 || parent.Id == 1_500_002_001)
                .OrderBy(parent => parent.Id)
                .LoadWith(parent => parent.Tags)
                .ToList();
            results["join-into-many-to-many-composite"] = FormatCompositeJunctionGraph(parents, counter.CommandCount);
        }

        foreach (var pair in RunJoinIntoKeyTypeMatrix(databasePath))
            results[pair.Key] = pair.Value;

        return results;
    }

    private static Dictionary<string, string> RunJoinIntoKeyTypeMatrix(string databasePath)
    {
        using var context = new SqliteDataContext(
            string.Format(SqliteTestProvider.ConnectionString, databasePath), new DataContextBuilder());
        var counter = new AotQueryCounter();
        context.AddInterceptor(counter);

        context.From<AotJunctionTag>();
        context.From<AotJunctionLink>();
        context.From<AotJunctionParent>(builder => builder
            .HasManyThrough<AotJunctionTag, AotJunctionLink, int, int>(
                parent => parent.Tags, parent => parent.Id, link => link.ParentId, tag => tag.Id, link => link.ChildId));

        context.From<AotIntLongChild>();
        context.From<AotIntLongLink>();
        context.From<AotIntLongParent>(builder => builder
            .HasManyThrough<AotIntLongChild, AotIntLongLink, int, long>(
                parent => parent.Children, parent => parent.Id, link => link.ParentId, child => child.Id, link => link.ChildId));

        context.From<AotConvertedKeyLink>();

        context.From<AotNullableKeyChild>();
        context.From<AotNullableKeyLink>();
        context.From<AotNullableKeyParent>(builder => builder
            .HasManyThrough<AotNullableKeyChild, AotNullableKeyLink>(
                parent => parent.Children,
                parent => new { TenantId = parent.TenantId, Id = parent.Id },
                link => new { TenantId = link.ParentTenant, Id = link.ParentId },
                child => child.Id,
                link => link.ChildId));

        var results = new Dictionary<string, string>(StringComparer.Ordinal);

        var intParents = context.From<AotJunctionParent>()
            .Where(parent => parent.Id == 1_500_001_000 || parent.Id == 1_500_001_001)
            .OrderBy(parent => parent.Id)
            .JoinInto(context.From<AotJunctionTag>(), (parent, tag) => parent.Id > 0, parent => parent.Tags)
            .ToList();
        results["join-into-key-int-int"] = FormatKeyGraph(
            intParents, parent => parent.Id, parent => parent.Tags, tag => tag.Id, counter.CommandCount);
        counter.Reset();

        var intLongParents = context.From<AotIntLongParent>()
            .OrderBy(parent => parent.Id)
            .JoinInto(context.From<AotIntLongChild>(), (parent, child) => parent.Id > 0, parent => parent.Children)
            .ToList();
        results["join-into-key-int-long"] = FormatKeyGraph(
            intLongParents, parent => parent.Id, parent => parent.Children, child => child.Id, counter.CommandCount);
        counter.Reset();

        var convertedParents = context.From<AotRelCustomer>()
            .OrderBy(parent => parent.Amount)
            .JoinInto(
                context.From<AotRelOrder>(),
                (parent, child) => parent.Id > 0,
                parent => parent.Orders,
                options => options.ManyToMany<AotRelCustomer, AotRelOrder, AotConvertedKeyLink, decimal, int>(
                    parent => parent.Amount, link => link.ParentId, child => child.Id, link => link.ChildId))
            .ToList();
        var convertedGraph = string.Join(";", convertedParents.OrderBy(parent => parent.Amount)
            .Select(parent =>
                $"{parent.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                $"[{string.Join(",", parent.Orders.Select(child => child.Id).OrderBy(id => id))}]"));
        results["join-into-key-converted-int"] = $"graph={convertedGraph};commands={counter.CommandCount}";
        counter.Reset();

        var nullableParents = context.From<AotNullableKeyParent>()
            .OrderBy(parent => parent.Id)
            .JoinInto(context.From<AotNullableKeyChild>(), (parent, child) => parent.Id > 0, parent => parent.Children)
            .ToList();
        var nullableGraph = string.Join(";", nullableParents
            .OrderBy(parent => parent.TenantId is null ? 0 : 1)
            .ThenBy(parent => parent.Id)
            .Select(parent =>
                $"{parent.TenantId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}/{parent.Id}" +
                $"[{string.Join(",", parent.Children.Select(child => child.Id).OrderBy(id => id))}]"));
        results["join-into-key-nullable-composite"] = $"graph={nullableGraph};commands={counter.CommandCount}";

        return results;
    }

    private static string FormatKeyGraph<TParent, TChild>(
        IEnumerable<TParent> parents,
        Func<TParent, long> parentId,
        Func<TParent, IEnumerable<TChild>> children,
        Func<TChild, long> childId,
        int commandCount)
    {
        var graph = string.Join(";", parents.OrderBy(parentId)
            .Select(parent => $"{parentId(parent)}[{string.Join(",", children(parent).Select(childId).OrderBy(id => id))}]"));
        return $"graph={graph};commands={commandCount}";
    }

    private static void RegisterJunctionNavigation(IDataContext context)
    {
        context.From<AotJunctionTag>();
        context.From<AotJunctionLink>();
        context.From<AotJunctionParent>(builder => builder
            .HasManyThrough<AotJunctionTag, AotJunctionLink, int, int>(
                parent => parent.Tags, parent => parent.Id, link => link.ParentId, tag => tag.Id, link => link.ChildId));
    }

    private static void RegisterCompositeJunctionNavigation(IDataContext context)
    {
        context.From<AotCompositeJunctionTag>();
        context.From<AotCompositeJunctionLink>();
        context.From<AotCompositeJunctionParent>(builder => builder
            .HasManyThrough<AotCompositeJunctionTag, AotCompositeJunctionLink>(
                parent => parent.Tags,
                parent => new { parent.ParentKeyA, parent.ParentKeyB },
                link => new { link.ParentKeyA, link.ParentKeyB },
                tag => new { tag.TagKeyA, tag.TagKeyB },
                link => new { link.TagKeyA, link.TagKeyB }));
    }

    private static void EnsureCompositeJunctionTables(string databasePath)
    {
        using var connection = new SqliteConnection(string.Format(SqliteTestProvider.ConnectionString, databasePath));
        connection.Open();
        foreach (var commandText in new[]
        {
            "CREATE TABLE IF NOT EXISTS aot_composite_parent (id INTEGER PRIMARY KEY, parent_key_a INTEGER NOT NULL, parent_key_b INTEGER NOT NULL, name TEXT NULL)",
            "CREATE TABLE IF NOT EXISTS aot_composite_tag (id INTEGER PRIMARY KEY, tag_key_a INTEGER NOT NULL, tag_key_b INTEGER NOT NULL, name TEXT NULL)",
            "CREATE TABLE IF NOT EXISTS aot_composite_link (id INTEGER PRIMARY KEY, parent_key_a INTEGER NOT NULL, parent_key_b INTEGER NOT NULL, tag_key_a INTEGER NOT NULL, tag_key_b INTEGER NOT NULL)"
        })
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            command.ExecuteNonQuery();
        }
    }

    private static string FormatJunctionGraph(IEnumerable<AotJunctionParent> parents, int commandCount)
    {
        var graph = string.Join(";", parents.OrderBy(parent => parent.Id)
            .Select(parent => $"{parent.Id}[{string.Join(",", parent.Tags.OrderBy(tag => tag.Id).Select(tag => $"{tag.Id}:{tag.Name}"))}]"));
        return $"graph={graph};commands={commandCount}";
    }

    private static string FormatCompositeJunctionGraph(IEnumerable<AotCompositeJunctionParent> parents, int commandCount)
    {
        var graph = string.Join(";", parents.OrderBy(parent => parent.Id)
            .Select(parent => $"{parent.Id}[{string.Join(",", parent.Tags.OrderBy(tag => tag.Id).Select(tag => $"{tag.Id}:{tag.Name}"))}]"));
        return $"graph={graph};commands={commandCount}";
    }

    private static JitScenarioResult CaptureJit(Func<string> action)
    {
        try
        {
            return new JitScenarioResult("pass", action(), "", "");
        }
        catch (Exception ex)
        {
            var detail = ex;
            while (detail.InnerException is not null)
                detail = detail.InnerException;
            var message = ReferenceEquals(detail, ex)
                ? ex.Message
                : $"{ex.Message} InnerException={detail.GetType().FullName}: {detail.Message}";
            return new JitScenarioResult("fail", "", ex.GetType().FullName ?? ex.GetType().Name, message);
        }
    }

    private static string FormatRelCustomerGraph(IEnumerable<AotRelCustomer> parents, int commandCount)
    {
        var graph = string.Join(";", parents
            .OrderBy(parent => parent.Id)
            .Select(parent => $"{parent.Id}[{string.Join(",", parent.Orders.Select(order => order.Id).OrderBy(id => id))}]"));
        return $"graph={graph};commands={commandCount}";
    }

    private static string FormatNestedRelCustomerGraph(IEnumerable<AotRelCustomer> parents, int commandCount)
    {
        var graph = string.Join(";", parents.OrderBy(parent => parent.Id)
            .Select(parent =>
                $"{parent.Id}[{string.Join(",", parent.Orders.OrderBy(order => order.Id).Select(order =>
                    $"{order.Id}:{order.Approver?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}"))}]"));
        return $"graph={graph};commands={commandCount}";
    }

    private static string ParseScenarioId(string line) =>
        ParseReport(line).GetValueOrDefault("scenario", "");

    private static Dictionary<string, string> ParseReport(string line) => line.Split('\t')
        .Select(part => part.Split('=', 2))
        .Where(parts => parts.Length == 2)
        .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

    private static string FormatJitReport(KeyValuePair<string, JitScenarioResult> item) =>
        $"scenario={item.Key}\tstatus={item.Value.Status}\tvalues={Escape(item.Value.Values)}\texception={Escape(item.Value.Exception)}\tmessage={Escape(item.Value.Message)}\tframe=jit";

    private static string BuildOracle(
        string repositoryRoot,
        string databasePath,
        int childPid,
        Dictionary<string, JitScenarioResult> jit,
        Dictionary<string, Dictionary<string, string>> native)
    {
        var childDatabasePath = Path.Combine(Path.GetDirectoryName(databasePath)!, $"nextorm.integration.{childPid}.db");
        var lines = new List<string>
        {
            "# JIT/native semantic oracle",
            "",
            $"Parent SQLite DatabasePath: `{databasePath}`.",
            $"Native child PID: `{childPid}`; child-specific database `{childDatabasePath}` exists: `{File.Exists(childDatabasePath)}`.",
            "The JIT control executes the same query shapes in the adapter against the same seeded parent SQLite file. Comparison uses scenario status and escaped `values`; native failure is never relabeled as success.",
            "",
            "| scenario | JIT expected status / values | native status / values | equivalence |",
            "|---|---|---|---|"
        };
        foreach (var id in ScenarioIds)
        {
            var j = jit[id];
            var n = native[id];
            var nativeStatus = n.GetValueOrDefault("status", "missing");
            var nativeValues = n.GetValueOrDefault("values", "");
            var jitValues = Escape(j.Values);
            var verdict = nativeStatus != "pass" ? "native-failed"
                : j.Status != "pass" || !string.Equals(nativeValues, jitValues, StringComparison.Ordinal) ? "different"
                : "equal";
            lines.Add($"| {id} | `{j.Status}` / `{jitValues}` | `{nativeStatus}` / `{nativeValues}` | **{verdict}** |");
        }
        lines.Add("");
        lines.Add($"No child reseed: the child's reported connection path is `{databasePath}`; child-PID database exists: `{File.Exists(childDatabasePath)}`.");
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\")
        .Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

    private readonly record struct JitScenarioResult(string Status, string Values, string Exception, string Message);

    private sealed class AotQueryCounter : IQueryInterceptor
    {
        private int _commandCount;

        public int CommandCount => System.Threading.Volatile.Read(ref _commandCount);

        public void CommandExecuting(CommandEventData eventData, System.Data.Common.DbCommand command)
            => System.Threading.Interlocked.Increment(ref _commandCount);

        public void Reset()
            => System.Threading.Interlocked.Exchange(ref _commandCount, 0);
    }
}

[SqlTable("orders")]
public sealed class AotNavOrder
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
    [Column("buyer_id")]
    public int BuyerId { get; set; }
    [Column("approver_id")]
    public int ApproverId { get; set; }
    public AotNavPerson? Buyer { get; set; }
}

[SqlTable("person")]
public sealed class AotNavPerson
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
    [Column("name")]
    public string? Name { get; set; }
}

public sealed class AotMemPerson
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("age")]
    public int? Age { get; set; }

    [Column("city_id")]
    public int CityId { get; set; }
}

public sealed class AotMemCity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";
}

public sealed class AotMemNode
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    public AotMemNode? Parent { get; set; }
}
