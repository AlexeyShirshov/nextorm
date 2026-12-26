using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class VariantBatchRefusalSqliteTests
{
    [Fact]
    public void EmptyDuplicateAndNullVariants_Refuse()
    {
        var file = NewDatabase();
        try
        {
            using var context = CreateContext(file);
            var batch = context.CreateBatchBuilder()
                .AddQuery(context.From<VariantSeed>(new MappingVariant("3")).Select(row => row.Value));

            FluentActions.Invoking(() => batch.AcrossBuckets([]))
                .Should().Throw<ArgumentException>().WithMessage("*one or more distinct variants*");
            FluentActions.Invoking(() => batch.AcrossBuckets([new("3"), new("3")]))
                .Should().Throw<ArgumentException>().WithMessage("*one or more distinct variants*");
            FluentActions.Invoking(() => batch.AcrossBuckets(null!))
                .Should().Throw<ArgumentNullException>().WithParameterName("variants");
        }
        finally
        {
            File.Delete(file);
        }
    }


    [Fact]
    public void ForeignContextSource_Refuses()
    {
        var file = NewDatabase();
        try
        {
            var address = $"Data Source={file};Pooling=False";
            using var context = CreateContext(file);
            using var foreignConnection = new SqliteConnection(address);
            foreignConnection.Open();
            using var foreign = new SqliteDataContext(foreignConnection, new DataContextBuilder());
            var foreignQuery = foreign.From<VariantSeed>().Select(row => row.Value);

            FluentActions.Invoking(() => context.CreateBatchBuilder().AddQuery(foreignQuery))
                .Should().Throw<ArgumentException>()
                .WithMessage("*different data context*");
        }
        finally
        {
            File.Delete(file);
        }
    }


    [Fact]
    public void DeclarationValidation_RefusesAndTempLifetime()
    {
        var file = NewDatabase();
        try
        {
            using var context = CreateContext(file);

            FluentActions.Invoking(() => context.CreateBatchBuilder()
                    .AcrossBuckets([new("3")]).Execute())
                .Should().Throw<InvalidOperationException>().WithMessage("*at least one result-bearing query*");

            // The unified builder has no managed-temporary lifetime rule: a temp table created
            // without an explicit drop simply remains on the session after the batch.
            var result = context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<VariantSeed>(new MappingVariant("3")).Select(row => row))
                .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
                .AcrossBuckets([new("3")])
                .Execute();
            result.Read<int>().Should().Equal(303);
            var manager = context.ManagerFor(new("3"), [typeof(VariantSeed)], CommandKind.Write);
            using (var session = manager.GetConnection().CreateCommand())
            {
                session.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name = 'work'";
                session.ExecuteScalar().Should().Be(1L);
                session.CommandText = "DROP TABLE IF EXISTS work";
                session.ExecuteNonQuery();
            }

            FluentActions.Invoking(() => context.CreateBatchBuilder()
                    .AddQuery(context.From(context.From("work").Select(t => new { V = t.GetInt32("Value") })).Select(row => row.V))
                    .AcrossBuckets([new("3")])
                    .Execute())
                .Should().Throw<SqliteException>().WithMessage("*no such table*work*");
        }
        finally
        {
            File.Delete(file);
        }
    }


    [Fact]
    public async Task BatchRawStepsRejectedUnderDisallowedPolicy_InChildProcess()
    {
        const string scenarioKey = "NEXTORM_PILOT_RAW_POLICY_TEST";
        var scenario = $"{typeof(VariantBatchRefusalSqliteTests).FullName}.{nameof(BatchRawStepsRejectedUnderDisallowedPolicy_InChildProcess)}";
        if (Environment.GetEnvironmentVariable(scenarioKey) == scenario)
        {
            DataContext.ConfigureRawSqlPolicy(true);
            using var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            using (var seed = connection.CreateCommand())
            {
                seed.CommandText = """
                    CREATE TABLE raw_seed (id INTEGER);
                    INSERT INTO raw_seed VALUES (17);
                    CREATE TABLE raw_dst (id INTEGER PRIMARY KEY, value INTEGER);
                    """;
                seed.ExecuteNonQuery();
            }
            using var context = new SqliteDataContext(connection, new DataContextBuilder());
            const string refusal = "Raw SQL execution is disabled for this data context.";
            var typed = context.From<RawSeed>().Select(row => row.Id);
            var raw = context.FromSql("select 1 as id").Select(row => row["id"].AsInt);
            var explicitRaw = context.CreateBatchBuilder().Raw("create table unexpected (id integer)").AddQuery(typed);
            var nestedRaw = context.CreateBatchBuilder().AddQuery(typed).AddQuery(raw);
            var typedBatch = context.CreateBatchBuilder().AddQuery(typed);

            FluentActions.Invoking(() => explicitRaw.Execute())
                .Should().Throw<InvalidOperationException>().WithMessage(refusal);
            FluentActions.Invoking(() => nestedRaw.Execute())
                .Should().Throw<InvalidOperationException>().WithMessage(refusal);
            var result = typedBatch.Execute();
            result.Read<int>().Should().Equal(17);

            var createTableBatch = context.CreateBatchBuilder()
                .CreateTempTable("raw_tmp", typed)
                .AddQuery(typed);
            createTableBatch.Execute().Read<int>().Should().Equal(17);

            var insertValuesBatch = context.CreateBatchBuilder()
                .Insert(context.CreateInsertBuilder<RawDst>().Value(r => r.Id, 18).Value(r => r.Value, 7))
                .AddQuery(typed);
            insertValuesBatch.Execute();

            var insertFromSelectBatch = context.CreateBatchBuilder()
                .Insert(context.CreateInsertBuilder<RawDst>()
                    .Values(context.From<RawSeed>(), s => new RawDst { Id = s.Id + 100, Value = s.Id }))
                .AddQuery(typed);
            insertFromSelectBatch.Execute();

            context.From<RawDst>().OrderBy(r => r.Id).Select(r => r.Value).ToList()
                .Should().Equal(7, 17);
            Console.WriteLine($"Completed pilot raw policy scenario {scenario}");
            return;
        }

        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        info.ArgumentList.Add(typeof(VariantBatchRefusalSqliteTests).Assembly.Location);
        info.ArgumentList.Add("-method");
        info.ArgumentList.Add(scenario);
        info.Environment[scenarioKey] = scenario;
        info.Environment["DOTNET_GCHeapHardLimit"] = "0x20000000";
        info.Environment["DOTNET_gcServer"] = "0";

        using var child = Process.Start(info)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(120));
        var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = child.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!child.HasExited)
                child.Kill(entireProcessTree: true);
        }

        var stdout = await output;
        var stderr = await errors;
        child.ExitCode.Should().Be(0, "the isolated runner must pass: {0}{1}", stdout, stderr);
        stdout.Should().Contain($"Completed pilot raw policy scenario {scenario}",
            "the isolated runner must execute the intended assertions");
    }

    private static string NewDatabase()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-refusal-{Guid.NewGuid():N}.db");
        using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE VariantSeed_3 (Tenant TEXT, Value INTEGER);
            CREATE TABLE VariantSeed_5 (Tenant TEXT, Value INTEGER);
            INSERT INTO VariantSeed_3 VALUES ('three', 303);
            INSERT INTO VariantSeed_5 VALUES ('five', 505);
            """;
        command.ExecuteNonQuery();
        return file;
    }

    private static SqliteDataContext CreateContext(string file)
    {
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("one", $"Data Source={file};Pooling=False");
        var builder = new DataContextBuilder().UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
        return new SqliteDataContext(builder);
    }

    [ShardKey(nameof(Tenant))]
    private sealed class VariantSeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    [SqlTable("raw_seed")]
    private sealed class RawSeed
    {
        public int Id { get; set; }
    }

    [SqlTable("raw_dst")]
    private sealed class RawDst
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }
}
