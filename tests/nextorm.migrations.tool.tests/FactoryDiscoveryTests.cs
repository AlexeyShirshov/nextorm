using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Middle.Space;
using Oddly.Named.DesignSpace;
using Throwing.Only.Candidate;

namespace NextORM.Migrations.Tool.Tests;

public sealed class FactoryDiscoveryTests
{
    [Fact]
    public void Single_eligible_factory_is_selected_automatically_and_generates_the_pair()
    {
        using var history = new FixtureDirectories();
        ZebraFactory.MigrationDirectory = history.MigrationDirectory;
        ZebraFactory.SnapshotDirectory = history.SnapshotDirectory;
        ZebraFactory.Models = [typeof(SingleFixtureModel)];
        var assembly = FixturePath("nextorm.migrations.tool.fixtures.single.dll");

        var (exit, stdout, stderr) = RunTool(assembly);

        exit.Should().Be(0, stderr);
        stdout.Should().Contain("Generated version 1");
        stderr.Should().BeEmpty();
        File.ReadAllText(Path.Combine(history.MigrationDirectory, "00001_initial.sql"))
            .Should().Contain("CREATE TABLE \"main\".\"single_fixture_item\"");
        File.Exists(Path.Combine(history.SnapshotDirectory, "00001_initial.snapshot.json")).Should().BeTrue();

        var (exitAgain, stdoutAgain, _) = RunTool(assembly);
        exitAgain.Should().Be(0);
        stdoutAgain.Should().Contain("No schema changes");
        Directory.GetFiles(history.MigrationDirectory, "*.sql").Should().HaveCount(1);
    }

    [Fact]
    public void Dry_run_without_factory_keeps_exit_codes_and_writes_no_files()
    {
        using var history = new FixtureDirectories();
        ZebraFactory.MigrationDirectory = history.MigrationDirectory;
        ZebraFactory.SnapshotDirectory = history.SnapshotDirectory;
        ZebraFactory.Models = [typeof(SingleFixtureModel)];
        var assembly = FixturePath("nextorm.migrations.tool.fixtures.single.dll");

        var (driftExit, driftStdout, _) = RunTool(assembly, "--dry-run");
        driftExit.Should().Be(2);
        driftStdout.Should().Contain("Schema changes are pending").And.Contain("Run without --dry-run");
        history.Files().Should().BeEmpty();
        Directory.Exists(history.MigrationDirectory).Should().BeTrue();
        Directory.Exists(history.SnapshotDirectory).Should().BeTrue();

        var (writeExit, _, _) = RunTool(assembly);
        writeExit.Should().Be(0);
        var filesBefore = history.Files().Order().ToArray();
        filesBefore.Should().HaveCount(2);

        var (syncExit, syncStdout, _) = RunTool(assembly, "--dry-run");
        syncExit.Should().Be(0);
        syncStdout.Should().Contain("No schema changes");
        history.Files().Order().Should().Equal(filesBefore);
    }

    [Fact]
    public void Zero_eligible_factories_are_reported_with_requirements_and_dependencies_are_not_scanned()
    {
        var none = FixturePath("nextorm.migrations.tool.fixtures.none.dll");
        var dependency = FixturePath("nextorm.migrations.tool.fixtures.single.dll");
        Path.GetDirectoryName(none).Should().Be(Path.GetDirectoryName(dependency));

        var (exit, stdout, stderr) = RunTool(none);

        exit.Should().Be(1);
        stdout.Should().BeEmpty();
        stderr.Should().Contain("No eligible IMigrationDesignTimeFactory");
        stderr.Should().Contain("public concrete class");
        stderr.Should().Contain("parameterless constructor");

        var (dependencyExit, _, dependencyStderr) = RunTool(none, "--factory", typeof(ZebraFactory).FullName!);
        dependencyExit.Should().Be(1);
        dependencyStderr.Should().Contain($"Factory type '{typeof(ZebraFactory).FullName}' was not found");
    }

    [Fact]
    public void Multiple_eligible_factories_fail_with_deterministic_sorted_diagnostics_without_instantiation()
    {
        using var history = new FixtureDirectories();
        WorkingFactory.MigrationDirectory = history.MigrationDirectory;
        WorkingFactory.SnapshotDirectory = history.SnapshotDirectory;
        WorkingFactory.Models = [typeof(WorkingFixtureModel)];
        var assembly = FixturePath("nextorm.migrations.tool.fixtures.multiple.dll");

        var (exit, stdout, stderr) = RunTool(assembly);

        exit.Should().Be(1);
        stdout.Should().BeEmpty();
        stderr.Should().Contain("Multiple eligible IMigrationDesignTimeFactory");
        stderr.Should().Contain("--factory");
        stderr.Should().NotContain("alpha constructor invoked");
        stderr.Should().NotContain("zeta constructor invoked");
        var alpha = stderr.IndexOf("Alpha.Arbitrary.Naming.ThrowingAlphaFactory", StringComparison.Ordinal);
        var middle = stderr.IndexOf("Middle.Space.WorkingFactory", StringComparison.Ordinal);
        var zeta = stderr.IndexOf("Zeta.Other.Namespace.ThrowingZetaFactory", StringComparison.Ordinal);
        alpha.Should().BeGreaterThanOrEqualTo(0);
        alpha.Should().BeLessThan(middle);
        middle.Should().BeLessThan(zeta);
        history.Files().Should().BeEmpty();
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();
        Directory.Exists(history.SnapshotDirectory).Should().BeFalse();

        var (secondExit, _, secondStderr) = RunTool(assembly);

        secondExit.Should().Be(1);
        secondStderr.Should().Be(stderr);
    }

    [Fact]
    public void Explicit_selection_still_works_with_other_factories_and_invalid_name_skips_discovery()
    {
        using var history = new FixtureDirectories();
        WorkingFactory.MigrationDirectory = history.MigrationDirectory;
        WorkingFactory.SnapshotDirectory = history.SnapshotDirectory;
        WorkingFactory.Models = [typeof(WorkingFixtureModel)];
        var assembly = FixturePath("nextorm.migrations.tool.fixtures.multiple.dll");

        var (exit, stdout, stderr) = RunTool(assembly, "--factory", typeof(WorkingFactory).FullName!);

        exit.Should().Be(0, stderr);
        stdout.Should().Contain("Generated version 1");
        stderr.Should().BeEmpty();
        File.ReadAllText(Path.Combine(history.MigrationDirectory, "00001_initial.sql"))
            .Should().Contain("CREATE TABLE \"main\".\"working_fixture_item\"");
        var filesBefore = history.Files().Order().ToArray();

        var (invalidExit, invalidStdout, invalidStderr) = RunTool(assembly, "--factory", "Missing.Factory");

        invalidExit.Should().Be(1);
        invalidStdout.Should().BeEmpty();
        invalidStderr.Should().Contain("Factory type 'Missing.Factory' was not found");
        invalidStderr.Should().NotContain("Multiple eligible");
        invalidStderr.Should().NotContain("ThrowingAlphaFactory");
        history.Files().Order().Should().Equal(filesBefore);
    }

    [Fact]
    public void Selected_factory_constructor_error_exits_with_error_without_creating_directories()
    {
        using var history = new FixtureDirectories();
        ThrowingOnlyFactory.MigrationDirectory = history.MigrationDirectory;
        ThrowingOnlyFactory.SnapshotDirectory = history.SnapshotDirectory;
        var assembly = FixturePath("nextorm.migrations.tool.fixtures.throwing.dll");

        var (exit, stdout, stderr) = RunTool(assembly);

        exit.Should().Be(1);
        stdout.Should().BeEmpty();
        stderr.Should().Contain("auto factory boom");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();
        Directory.Exists(history.SnapshotDirectory).Should().BeFalse();
        history.Files().Should().BeEmpty();

        var (dryRunExit, _, dryRunStderr) = RunTool(assembly, "--dry-run");

        dryRunExit.Should().Be(1);
        dryRunStderr.Should().Contain("auto factory boom");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();
        Directory.Exists(history.SnapshotDirectory).Should().BeFalse();
        history.Files().Should().BeEmpty();
    }

    [Fact]
    public void Invalid_assembly_image_is_reported_as_an_error()
    {
        using var history = new FixtureDirectories();
        var assembly = Path.Combine(history.Root, "not-an-assembly.dll");
        File.WriteAllText(assembly, "not a PE file");

        var (exit, stdout, stderr) = RunTool(assembly);

        exit.Should().Be(1);
        stdout.Should().BeEmpty();
        stderr.Should().NotBeEmpty();
        stderr.Should().NotContain("No eligible IMigrationDesignTimeFactory");
        stderr.Should().NotContain("Multiple eligible IMigrationDesignTimeFactory");
    }

    [Fact]
    public void Type_load_failure_is_reported_as_an_error_not_an_empty_selection()
    {
        using var history = new FixtureDirectories();
        var platformReferences = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => Path.GetFileName(path) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "netstandard.dll")
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToArray();
        platformReferences.Should().NotBeEmpty();

        var dependencyCompilation = CSharpCompilation.Create(
            "nextorm.migrations.tool.fixtures.missingdep",
            [CSharpSyntaxTree.ParseText(
                "namespace MissingDependency { public class BaseType { } }",
                cancellationToken: TestContext.Current.CancellationToken)],
            platformReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var dependencyReference = MetadataReference.CreateFromImage(Compile(dependencyCompilation));

        var brokenCompilation = CSharpCompilation.Create(
            "nextorm.migrations.tool.fixtures.brokentypes",
            [CSharpSyntaxTree.ParseText(
                "public sealed class Broken : MissingDependency.BaseType { }",
                cancellationToken: TestContext.Current.CancellationToken)],
            [.. platformReferences, dependencyReference],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var assemblyPath = Path.Combine(history.Root, "nextorm.migrations.tool.fixtures.brokentypes.dll");
        File.WriteAllBytes(assemblyPath, Compile(brokenCompilation));

        var (exit, stdout, stderr) = RunTool(assemblyPath);

        exit.Should().Be(1);
        stdout.Should().BeEmpty();
        stderr.Should().Contain("Failed to load types from assembly");
        stderr.Should().Contain("nextorm.migrations.tool.fixtures.brokentypes.dll");
        stderr.Should().NotContain("No eligible IMigrationDesignTimeFactory");
        stderr.Should().NotContain("Multiple eligible IMigrationDesignTimeFactory");
    }

    [Fact]
    public void Missing_assembly_argument_is_rejected_and_help_describes_discovery()
    {
        var stderr = new StringWriter();
        MigrationToolRunner.Run(["--factory", "Any.Factory"], new StringWriter(), stderr).Should().Be(1);
        stderr.ToString().Should().Contain("--assembly");

        var helpOutput = new StringWriter();
        MigrationToolRunner.Run(["--help"], helpOutput, new StringWriter()).Should().Be(0);
        var help = helpOutput.ToString();
        help.Should().Contain("--assembly");
        help.Should().Contain("--factory");
        help.Should().Contain("--dry-run");
        help.Should().NotContain("--check");
        help.Should().Contain("Optional");
        help.Should().Contain("only eligible");
        help.Should().Contain("--factory YourApp.BillingMigrationsDesignTime");
    }

    private static byte[] Compile(CSharpCompilation compilation)
    {
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        return stream.ToArray();
    }

    private static string FixturePath(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        File.Exists(path).Should().BeTrue($"fixture assembly '{fileName}' should be available next to the test assembly");
        return path;
    }

    private static (int exit, string stdout, string stderr) RunTool(string assemblyPath, params string[] extraArgs)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var args = new List<string> { "--assembly", assemblyPath };
        args.AddRange(extraArgs);
        var exit = MigrationToolRunner.Run(args.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private sealed class FixtureDirectories : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

        public string Root => _root.FullName;

        public string MigrationDirectory => Path.Combine(_root.FullName, "migrations");

        public string SnapshotDirectory => Path.Combine(_root.FullName, "snapshots");

        public string[] Files() => Directory.GetFiles(_root.FullName, "*", SearchOption.AllDirectories);

        public void Dispose() => _root.Delete(recursive: true);
    }
}
