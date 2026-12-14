using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Migrations.Tool.Tests;

public sealed class MigrationToolTests
{
    [Fact]
    public void Generates_initial_pair_then_reports_no_changes()
    {
        using var history = new TemporaryHistory();
        history.UseModels(typeof(Inventory));

        var (exit, stdout, _) = RunTool();
        exit.Should().Be(0);
        stdout.Should().Contain("Generated version 1");
        File.ReadAllText(history.Sql("00001_initial.sql"))
            .Should().Contain("CREATE TABLE \"main\".\"inventory\"");
        File.Exists(history.Snapshot("00001_initial.snapshot.json")).Should().BeTrue();

        var (exitAgain, stdoutAgain, _) = RunTool();
        exitAgain.Should().Be(0);
        stdoutAgain.Should().Contain("No schema changes");
        Directory.GetFiles(history.MigrationDirectory, "*.sql").Should().HaveCount(1);
    }

    [Fact]
    public void Check_mode_writes_nothing_on_drift_and_passes_when_in_sync()
    {
        using var history = new TemporaryHistory();
        history.UseModels(typeof(Inventory));

        var (driftExit, driftStdout, _) = RunTool(checkOnly: true);
        driftExit.Should().Be(2);
        driftStdout.Should().Contain("pending");
        Directory.GetFiles(history.MigrationDirectory, "*.sql").Should().BeEmpty();

        RunTool().exit.Should().Be(0);
        var (syncExit, syncStdout, _) = RunTool(checkOnly: true);
        syncExit.Should().Be(0);
        syncStdout.Should().Contain("No schema changes");
        Directory.GetFiles(history.MigrationDirectory, "*.sql").Should().HaveCount(1);
    }

    [Fact]
    public void Adding_then_removing_a_model_writes_followup_versions()
    {
        using var history = new TemporaryHistory();
        history.UseModels(typeof(Inventory));
        RunTool().exit.Should().Be(0);

        history.UseModels(typeof(Inventory), typeof(AuditEntry));
        RunTool().exit.Should().Be(0);
        File.ReadAllText(history.Sql("00002_migration.sql"))
            .Should().Contain("CREATE TABLE \"main\".\"audit_log\"");

        history.UseModels([typeof(Inventory)], removeObjects: true);
        RunTool().exit.Should().Be(0);
        File.ReadAllText(history.Sql("00003_migration.sql"))
            .Should().Contain("data loss: dropping table").And.Contain("DROP TABLE");
    }

    [Fact]
    public void Unknown_factory_type_exits_with_error()
    {
        using var history = new TemporaryHistory();
        history.UseModels(typeof(Inventory));

        var (exit, _, stderr) = RunTool(factoryTypeName: "No.Such.Factory");
        exit.Should().Be(1);
        stderr.Should().Contain("No.Such.Factory").And.Contain("was not found");
    }

    [Fact]
    public void Postgres_provider_dispatches_to_its_generator()
    {
        using var history = new TemporaryHistory();
        history.UseModels([typeof(Inventory)], removeObjects: false, MigrationProviderKind.Postgres);

        var (exit, stdout, _) = RunTool();
        exit.Should().Be(0);
        stdout.Should().Contain("Generated version 1");
        File.ReadAllText(history.Sql("00001_initial.sql"))
            .Should().Contain("CREATE TABLE \"public\".\"inventory\"");
    }

    [Fact]
    public void Missing_assembly_file_exits_with_error()
    {
        var (exit, _, stderr) = RunTool(assemblyPath: "/nonexistent/YourApp.dll");
        exit.Should().Be(1);
        stderr.Should().Contain("not found");
    }

    [Fact]
    public void Factory_type_without_the_interface_exits_with_error()
    {
        using var history = new TemporaryHistory();
        history.UseModels(typeof(Inventory));

        var (exit, _, stderr) = RunTool(factoryTypeName: typeof(Inventory).FullName!);
        exit.Should().Be(1);
        stderr.Should().Contain("IMigrationDesignTimeFactory");
    }

    [Fact]
    public void Throwing_factory_constructor_reports_its_message()
    {
        var (exit, _, stderr) = RunTool(factoryTypeName: typeof(ThrowingFactory).FullName!);
        exit.Should().Be(1);
        stderr.Should().Contain("factory boom");
    }

    [Fact]
    public void Help_and_missing_arguments_have_stable_exit_codes()
    {
        var helpOutput = new StringWriter();
        MigrationToolRunner.Run(["--help"], helpOutput, new StringWriter()).Should().Be(0);
        helpOutput.ToString().Should().Contain("nextorm-migrate");

        MigrationToolRunner.Run([], new StringWriter(), new StringWriter()).Should().Be(1);
        MigrationToolRunner.Run(["--bogus"], new StringWriter(), new StringWriter()).Should().Be(1);
    }

    private static (int exit, string stdout, string stderr) RunTool(
        bool checkOnly = false, string? factoryTypeName = null, string? assemblyPath = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var args = new List<string>
        {
            "--assembly", assemblyPath ?? typeof(TestFactory).Assembly.Location,
            "--factory", factoryTypeName ?? typeof(TestFactory).FullName!,
        };
        if (checkOnly)
            args.Add("--check");
        var exit = MigrationToolRunner.Run(args.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private sealed class TemporaryHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

        public string MigrationDirectory => Path.Combine(_root.FullName, "migrations");

        public string SnapshotDirectory => Path.Combine(_root.FullName, "snapshots");

        public void UseModels(params Type[] models) => UseModels(models, removeObjects: false);

        public void UseModels(Type[] models, bool removeObjects, MigrationProviderKind provider = MigrationProviderKind.Sqlite)
        {
            TestFactory.MigrationDirectory = MigrationDirectory;
            TestFactory.SnapshotDirectory = SnapshotDirectory;
            TestFactory.Models = models;
            TestFactory.RemoveObjects = removeObjects;
            TestFactory.Provider = provider;
        }

        public string Sql(string name) => Path.Combine(MigrationDirectory, name);

        public string Snapshot(string name) => Path.Combine(SnapshotDirectory, name);

        public void Dispose() => _root.Delete(recursive: true);
    }
}

public sealed class TestFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public static Type[] Models { get; set; } = [typeof(Inventory)];

    public static bool RemoveObjects { get; set; }

    public static MigrationProviderKind Provider { get; set; } = MigrationProviderKind.Sqlite;

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder(),
        Models,
        new MigrationToolSettings(Provider, MigrationDirectory, SnapshotDirectory, RemoveObjects));
}

[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}

[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}

public sealed class ThrowingFactory : IMigrationDesignTimeFactory
{
    public ThrowingFactory() => throw new InvalidOperationException("factory boom");

    public MigrationDesignTime CreateMigrationDesignTime() =>
        throw new NotSupportedException("Unreachable: the constructor always throws.");
}

public sealed class MigrationDesignTimeValidationTests
{
    private static readonly MigrationToolSettings ValidSettings =
        new(MigrationProviderKind.Sqlite, "migrations", "snapshots");

    [Fact]
    public void Null_arguments_are_rejected()
    {
        FluentActions.Invoking(() => new MigrationDesignTime(null!, [typeof(Inventory)], ValidSettings))
            .Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => new MigrationDesignTime(new DataContextBuilder(), null!, ValidSettings))
            .Should().Throw<ArgumentNullException>().WithParameterName("models");
        FluentActions.Invoking(() => new MigrationDesignTime(new DataContextBuilder(), [typeof(Inventory)], null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("settings");
    }

    [Fact]
    public void Empty_model_list_is_rejected()
    {
        FluentActions.Invoking(() => new MigrationDesignTime(new DataContextBuilder(), [], ValidSettings))
            .Should().Throw<ArgumentException>().WithParameterName("models");
    }

    [Theory]
    [InlineData("", "snapshots", "migrationDirectory")]
    [InlineData("migrations", " ", "snapshotDirectory")]
    public void Blank_directories_are_rejected(string migrationDirectory, string snapshotDirectory, string parameterName)
    {
        FluentActions.Invoking(() => new MigrationToolSettings(
                MigrationProviderKind.Sqlite, migrationDirectory, snapshotDirectory))
            .Should().Throw<ArgumentException>().WithParameterName(parameterName);
    }
}
