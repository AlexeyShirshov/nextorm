using FluentAssertions;

namespace NextORM.Migrations.Tool.Tests;

public sealed class HelpUsageTests
{
    private const string LegacyUsageAlternative = "[--dry-run|--snapshot-only [--version <n>]|--help]";

    [Fact]
    public void Help_usage_distinguishes_ordinary_variant_and_shared_or_mixed_modes()
    {
        var (exit, usage, help) = CaptureHelp();
        exit.Should().Be(0);

        usage.Should().NotContain(LegacyUsageAlternative);
        usage.Should().NotContain("--dry-run|--snapshot-only");
        usage.Should().NotContain("--snapshot-only|--dry-run");
        usage.Should().Contain("Ordinary mode:")
            .And.Contain("[--dry-run | --snapshot-only [--version <n>]]")
            .And.Contain("Sharded single-bucket variant mode (--bucket <id> [--bucket-mode variant]):")
            .And.Contain("[--bucket-mode variant] [--dry-run] [--snapshot-only]")
            .And.Contain("--dry-run and --snapshot-only are each supported and may be combined")
            .And.Contain("snapshot without writing (exit 2 when changes are pending, 0 when unchanged); --version is not supported.")
            .And.Contain("Sharded shared-initial mode:")
            .And.Contain("--bucket-mode shared-initial [--dry-run]")
            .And.Contain("Sharded mixed-upgrade mode:")
            .And.Contain("--bucket-mode mixed-upgrade --global-migration-directory <dir> [--dry-run]")
            .And.Contain("Shared-initial and mixed-upgrade refuse --snapshot-only (alone or with --dry-run) and --version.");

        help.Should().Contain("Cannot be combined with --dry-run in ordinary mode")
            .And.Contain("Shared bucket Initial and mixed bucket upgrade modes refuse it");
    }

    [Fact]
    public void Missing_assembly_error_repeats_usage_with_mode_specific_snapshot_only_rules()
    {
        var stderr = new StringWriter();
        MigrationToolRunner.Run([], new StringWriter(), stderr).Should().Be(1);
        var error = stderr.ToString();

        error.Should().Contain("--assembly is required.");
        error.Should().Contain("Ordinary mode:")
            .And.Contain("--dry-run and --snapshot-only are each supported and may be combined")
            .And.Contain("Shared-initial and mixed-upgrade refuse --snapshot-only (alone or with --dry-run) and --version.")
            .And.NotContain(LegacyUsageAlternative)
            .And.NotContain("--dry-run|--snapshot-only");
    }

    private static (int exit, string usage, string help) CaptureHelp()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = MigrationToolRunner.Run(["--help"], stdout, stderr);
        stderr.ToString().Should().BeEmpty();
        var help = stdout.ToString();
        var index = help.IndexOf("  --assembly <path>", StringComparison.Ordinal);
        index.Should().BeGreaterThan(0);
        return (exit, help[..index], help);
    }
}
