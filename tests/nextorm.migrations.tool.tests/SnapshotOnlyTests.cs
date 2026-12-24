using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.LibSql;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.SqlServer;
using NextORM.Sqlite;

namespace NextORM.Migrations.Tool.Tests;

public sealed class SnapshotOnlyTests
{
    [Fact]
    public void Manual_snapshot_only_writes_matching_snapshot_and_continuation_uses_next_version()
    {
        using var history = new HistoryDirectories();
        var initialRun = Run(history, [typeof(InventoryV1)]);
        initialRun.exit.Should().Be(0, initialRun.stderr);
        File.Exists(history.Sql("00001_initial.sql")).Should().BeTrue();
        File.Exists(history.Snapshot("00001_initial.snapshot.json")).Should().BeTrue();
        var sqlBefore = File.ReadAllBytes(history.Sql("00001_initial.sql"));
        var snapshotBefore = File.ReadAllBytes(history.Snapshot("00001_initial.snapshot.json"));

        var rejected = Run(history, [typeof(InventoryV2)]);
        rejected.exit.Should().Be(1);
        rejected.stderr.Should().Contain("SQLite additive migration requires a nullable non-key column")
            .And.Contain("priority");
        Directory.GetFiles(history.MigrationDirectory).Should().Equal(history.Sql("00001_initial.sql"));
        File.ReadAllBytes(history.Sql("00001_initial.sql")).Should().Equal(sqlBefore);
        File.ReadAllBytes(history.Snapshot("00001_initial.snapshot.json")).Should().Equal(snapshotBefore);

        var manualSql = history.Sql("00002_manual_add_priority.sql");
        const string manualContent = "-- +goose Up\n-- manual SQLite rebuild for priority\n";
        File.WriteAllText(manualSql, manualContent);

        var snapshotRun = Run(history, [typeof(InventoryV2)], "--snapshot-only");
        snapshotRun.exit.Should().Be(0, snapshotRun.stderr);
        snapshotRun.stdout.Should().Contain("00002_manual_add_priority.snapshot.json");
        var targetSnapshot = history.Snapshot("00002_manual_add_priority.snapshot.json");
        File.Exists(targetSnapshot).Should().BeTrue();
        Directory.GetFiles(history.MigrationDirectory).Should().BeEquivalentTo([history.Sql("00001_initial.sql"), manualSql]);
        File.ReadAllText(manualSql).Should().Be(manualContent);
        File.ReadAllBytes(history.Sql("00001_initial.sql")).Should().Equal(sqlBefore);
        File.ReadAllBytes(history.Snapshot("00001_initial.snapshot.json")).Should().Equal(snapshotBefore);

        var expected = ExpectedSqliteSnapshot(typeof(InventoryV2));
        File.ReadAllText(targetSnapshot).Should().Be(expected);
        File.ReadAllText(targetSnapshot).Should().Contain("\"Name\":\"priority\"");

        var unchanged = Run(history, [typeof(InventoryV2)]);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");
        File.ReadAllText(targetSnapshot).Should().Be(expected);
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(2);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(2);

        var later = Run(history, [typeof(InventoryV3)]);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 3");
        File.Exists(history.Sql("00003_migration.sql")).Should().BeTrue();
        File.ReadAllText(history.Sql("00003_migration.sql")).Should().Contain("ADD COLUMN").And.Contain("remark");
        var versionThreeSnapshot = history.Snapshot("00003_migration.snapshot.json");
        File.Exists(versionThreeSnapshot).Should().BeTrue();
        File.ReadAllText(versionThreeSnapshot).Should().Contain("\"Name\":\"remark\"").And.Contain("\"Name\":\"priority\"");
    }

    [Fact]
    public void Baseline_snapshot_only_creates_only_00000_baseline_and_first_real_migration_starts_at_version_one()
    {
        using var history = new HistoryDirectories();
        Directory.CreateDirectory(history.MigrationDirectory);
        Directory.CreateDirectory(history.SnapshotDirectory);

        var baselineRun = Run(history, [typeof(ScaffoldProduct)], "--snapshot-only");
        baselineRun.exit.Should().Be(0, baselineRun.stderr);
        baselineRun.stdout.Should().Contain("Created baseline snapshot");
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        Directory.GetFiles(history.SnapshotDirectory).Should().Equal(history.Snapshot("00000_baseline.snapshot.json"));
        var baselinePath = history.Snapshot("00000_baseline.snapshot.json");
        File.ReadAllText(baselinePath).Should().Be(ExpectedSqliteSnapshot(typeof(ScaffoldProduct)));
        var baselineBytes = File.ReadAllBytes(baselinePath);

        var unchanged = Run(history, [typeof(ScaffoldProduct)]);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        File.ReadAllBytes(baselinePath).Should().Equal(baselineBytes);

        var expanded = Run(history, [typeof(ScaffoldProductWithDescription)]);
        expanded.exit.Should().Be(0, expanded.stderr);
        expanded.stdout.Should().Contain("Generated version 1");
        Directory.GetFiles(history.MigrationDirectory).Should().Equal(history.Sql("00001_migration.sql"));
        File.ReadAllText(history.Sql("00001_migration.sql")).Should().Contain("ADD COLUMN").And.Contain("description");
        File.Exists(history.Snapshot("00001_migration.snapshot.json")).Should().BeTrue();
        File.Exists(history.Snapshot("00001_initial.snapshot.json")).Should().BeFalse();
        File.ReadAllBytes(baselinePath).Should().Equal(baselineBytes);

        var secondUnchanged = Run(history, [typeof(ScaffoldProductWithDescription)]);
        secondUnchanged.exit.Should().Be(0, secondUnchanged.stderr);
        secondUnchanged.stdout.Should().Contain("No schema changes");

        var later = Run(history, [typeof(ScaffoldProductWithDescriptionAndTag)]);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 2");
        File.Exists(history.Sql("00002_migration.sql")).Should().BeTrue();
        File.Exists(history.Snapshot("00002_migration.snapshot.json")).Should().BeTrue();
        Directory.GetFiles(history.MigrationDirectory).Select(Path.GetFileName)
            .Should().NotContain(name => name!.Contains("initial", StringComparison.Ordinal));
    }

    [Fact]
    public void Baseline_history_manual_snapshot_only_pairs_target_and_next_generation_uses_max_sql_plus_one()
    {
        using var history = new HistoryDirectories();
        Run(history, [typeof(ScaffoldProduct)], "--snapshot-only").exit.Should().Be(0);
        var baselinePath = history.Snapshot("00000_baseline.snapshot.json");
        var baselineBytes = File.ReadAllBytes(baselinePath);
        File.WriteAllText(history.Sql("00005_manual_priority.sql"), "-- +goose Up\n-- manual\n");

        var snapshotRun = Run(history, [typeof(ScaffoldProductWithDescription)], "--snapshot-only");
        snapshotRun.exit.Should().Be(0, snapshotRun.stderr);
        var manualSnapshot = history.Snapshot("00005_manual_priority.snapshot.json");
        File.Exists(manualSnapshot).Should().BeTrue();
        File.ReadAllText(manualSnapshot).Should().Be(ExpectedSqliteSnapshot(typeof(ScaffoldProductWithDescription)));
        File.ReadAllBytes(baselinePath).Should().Equal(baselineBytes);

        var unchanged = Run(history, [typeof(ScaffoldProductWithDescription)]);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");

        var later = Run(history, [typeof(ScaffoldProductWithDescriptionAndTag)]);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 6");
        File.Exists(history.Sql("00006_migration.sql")).Should().BeTrue();
        File.Exists(history.Snapshot("00006_migration.snapshot.json")).Should().BeTrue();
    }

    [Fact]
    public void Explicit_version_names_full_stem_with_leading_zeros_and_suffix_and_missing_sql_is_distinct()
    {
        using var history = new HistoryDirectories();
        Run(history, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(history.Sql("00002_add_note.sql"), "-- +goose Up\n-- manual\n");

        var explicitRun = RunRaw(history, [typeof(InventoryV2)], ["--snapshot-only", "--version", "2"]);
        explicitRun.exit.Should().Be(0, explicitRun.stderr);
        var manualSnapshot = history.Snapshot("00002_add_note.snapshot.json");
        File.Exists(manualSnapshot).Should().BeTrue();
        File.ReadAllText(manualSnapshot).Should().Be(ExpectedSqliteSnapshot(typeof(InventoryV2)));

        Run(history, [typeof(InventoryV2)]).exit.Should().Be(0);
        File.WriteAllText(history.Sql("00010_custom_suffix.sql"), "-- +goose Up\n-- manual suffix\n");
        var inferredRun = Run(history, [typeof(InventoryV3)], "--snapshot-only");
        inferredRun.exit.Should().Be(0, inferredRun.stderr);
        File.Exists(history.Snapshot("00010_custom_suffix.snapshot.json")).Should().BeTrue();
        File.ReadAllText(history.Snapshot("00010_custom_suffix.snapshot.json"))
            .Should().Be(ExpectedSqliteSnapshot(typeof(InventoryV3)));

        var before = CaptureTree(history);
        var missing = RunRaw(history, [typeof(InventoryV3)], ["--snapshot-only", "--version", "9"]);
        missing.exit.Should().Be(1);
        missing.stderr.Should().Contain("No SQL migration with version 9");
        CaptureTree(history).Should().Equal(before);
    }

    [Fact]
    public void Ambiguous_missing_existing_snapshot_and_invalid_history_diagnostics_are_distinct_and_write_nothing()
    {
        using var ambiguous = new HistoryDirectories();
        Run(ambiguous, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(ambiguous.Sql("00002_first.sql"), "-- +goose Up\nSELECT 1;\n");
        File.WriteAllText(ambiguous.Sql("00003_second.sql"), "-- +goose Up\nSELECT 2;\n");
        var ambiguousBefore = CaptureTree(ambiguous);

        var multiple = Run(ambiguous, [typeof(InventoryV2)], "--snapshot-only");
        multiple.exit.Should().Be(1);
        multiple.stderr.Should().Contain("Multiple unpaired SQL migrations").And.Contain("00002_first.sql").And.Contain("00003_second.sql");
        CaptureTree(ambiguous).Should().Equal(ambiguousBefore);

        var notTop = RunRaw(ambiguous, [typeof(InventoryV2)], ["--snapshot-only", "--version", "2"]);
        notTop.exit.Should().Be(1);
        notTop.stderr.Should().Contain("not the highest version");
        CaptureTree(ambiguous).Should().Equal(ambiguousBefore);

        var hasGap = RunRaw(ambiguous, [typeof(InventoryV2)], ["--snapshot-only", "--version", "3"]);
        hasGap.exit.Should().Be(1);
        hasGap.stderr.Should().Contain("has no matching snapshot");
        CaptureTree(ambiguous).Should().Equal(ambiguousBefore);

        using var existing = new HistoryDirectories();
        Run(existing, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(existing.Sql("00002_manual.sql"), "-- +goose Up\n-- manual\n");
        File.WriteAllText(existing.Snapshot("00002_manual.snapshot.json"), "{\"sentinel\":\"snapshot\"}");
        var existingBefore = CaptureTree(existing);
        var duplicateSnapshot = Run(existing, [typeof(InventoryV2)], "--snapshot-only");
        duplicateSnapshot.exit.Should().Be(1);
        duplicateSnapshot.stderr.Should().Contain("Snapshot already exists for SQL migration '00002_manual'");
        CaptureTree(existing).Should().Equal(existingBefore);

        using var alternate = new HistoryDirectories();
        Run(alternate, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(alternate.Sql("00002_alternate.sql"), "-- +goose Up\n-- manual\n");
        File.WriteAllText(alternate.Snapshot("00002_alternate.json"), "{\"sentinel\":\"alternate\"}");
        var alternateBefore = CaptureTree(alternate);
        var alternateBlocked = RunRaw(alternate, [typeof(InventoryV2)], ["--snapshot-only", "--version", "2"]);
        alternateBlocked.exit.Should().Be(1);
        alternateBlocked.stderr.Should().Contain("Snapshot already exists for SQL migration '00002_alternate'")
            .And.Contain("00002_alternate.json");
        CaptureTree(alternate).Should().Equal(alternateBefore);

        var missingTarget = Run(alternate, [typeof(InventoryV2)], "--snapshot-only");
        missingTarget.exit.Should().Be(1);
        missingTarget.stderr.Should().Contain("no unpaired SQL migration");
        CaptureTree(alternate).Should().Equal(alternateBefore);

        using var duplicateVersion = new HistoryDirectories();
        Run(duplicateVersion, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(duplicateVersion.Sql("00002_a.sql"), "-- +goose Up\n");
        File.WriteAllText(duplicateVersion.Sql("2_b.sql"), "-- +goose Up\n");
        var duplicateBefore = CaptureTree(duplicateVersion);
        var duplicate = Run(duplicateVersion, [typeof(InventoryV2)], "--snapshot-only");
        duplicate.exit.Should().Be(1);
        duplicate.stderr.Should().Contain("Invalid or duplicate goose migration version");
        CaptureTree(duplicateVersion).Should().Equal(duplicateBefore);

        using var orphan = new HistoryDirectories();
        Run(orphan, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(orphan.Snapshot("00002_orphan.snapshot.json"), "{}");
        var orphanBefore = CaptureTree(orphan);
        var orphanRun = Run(orphan, [typeof(InventoryV2)], "--snapshot-only");
        orphanRun.exit.Should().Be(1);
        orphanRun.stderr.Should().Contain("Snapshot has no unique matching SQL migration").And.Contain("00002_orphan.snapshot.json");
        CaptureTree(orphan).Should().Equal(orphanBefore);
    }

    [Fact]
    public void Baseline_requires_empty_history_and_orphans_outside_baseline_remain_errors()
    {
        using var history = new HistoryDirectories();
        Run(history, [typeof(ScaffoldProduct)], "--snapshot-only").exit.Should().Be(0);
        var baselinePath = history.Snapshot("00000_baseline.snapshot.json");
        var baselineBytes = File.ReadAllBytes(baselinePath);
        var before = CaptureTree(history);

        var secondBaseline = Run(history, [typeof(ScaffoldProductWithDescription)], "--snapshot-only");
        secondBaseline.exit.Should().Be(1);
        secondBaseline.stderr.Should().Contain("Baseline snapshot already exists");
        CaptureTree(history).Should().Equal(before);
        File.ReadAllBytes(baselinePath).Should().Equal(baselineBytes);

        File.WriteAllText(history.Snapshot("00001_orphan.snapshot.json"), "{}");
        var orphanBefore = CaptureTree(history);
        var orphanRun = Run(history, [typeof(ScaffoldProduct)], "--snapshot-only");
        orphanRun.exit.Should().Be(1);
        orphanRun.stderr.Should().Contain("Snapshot has no unique matching SQL migration").And.Contain("00001_orphan.snapshot.json");
        CaptureTree(history).Should().Equal(orphanBefore);

        var normalOrphan = Run(history, [typeof(ScaffoldProduct)]);
        normalOrphan.exit.Should().Be(1);
        normalOrphan.stderr.Should().Contain("Snapshot has no unique matching SQL migration");
        CaptureTree(history).Should().Equal(orphanBefore);

        using var reservedAlternate = new HistoryDirectories();
        Directory.CreateDirectory(reservedAlternate.MigrationDirectory);
        Directory.CreateDirectory(reservedAlternate.SnapshotDirectory);
        File.WriteAllText(reservedAlternate.Snapshot("00000_baseline.json"), "{}");
        var alternateBefore = CaptureTree(reservedAlternate);
        var alternateRun = Run(reservedAlternate, [typeof(ScaffoldProduct)], "--snapshot-only");
        alternateRun.exit.Should().Be(1);
        alternateRun.stderr.Should().Contain("Snapshot has no unique matching SQL migration").And.Contain("00000_baseline.json");
        CaptureTree(reservedAlternate).Should().Equal(alternateBefore);

        using var managed = new HistoryDirectories();
        Run(managed, [typeof(InventoryV1)]).exit.Should().Be(0);
        var managedBefore = CaptureTree(managed);
        var noTarget = Run(managed, [typeof(InventoryV1)], "--snapshot-only");
        noTarget.exit.Should().Be(1);
        noTarget.stderr.Should().Contain("no unpaired SQL migration");
        CaptureTree(managed).Should().Equal(managedBefore);
        File.Exists(managed.Snapshot("00000_baseline.snapshot.json")).Should().BeFalse();
    }

    [Fact]
    public void Incompatible_cli_flags_and_help_are_deterministic_without_partial_artifacts()
    {
        using var history = new HistoryDirectories();

        var conflict = RunRaw(history, [typeof(InventoryV1)], ["--snapshot-only", "--dry-run"]);
        conflict.exit.Should().Be(1);
        conflict.stderr.Should().Contain("--snapshot-only cannot be combined with --dry-run");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();
        Directory.Exists(history.SnapshotDirectory).Should().BeFalse();

        var versionWithoutMode = RunRaw(history, [typeof(InventoryV1)], ["--version", "2"]);
        versionWithoutMode.exit.Should().Be(1);
        versionWithoutMode.stderr.Should().Contain("--version can be used only with --snapshot-only");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();

        var invalidVersion = RunRaw(history, [typeof(InventoryV1)], ["--snapshot-only", "--version", "0"]);
        invalidVersion.exit.Should().Be(1);
        invalidVersion.stderr.Should().Contain("--version requires a positive integer");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();

        var removedSpelling = RunRaw(history, [typeof(InventoryV1)], ["--snapshot-only", "--check"]);
        removedSpelling.exit.Should().Be(1);
        removedSpelling.stderr.Should().Contain("Unknown or incomplete argument '--check'");
        Directory.Exists(history.MigrationDirectory).Should().BeFalse();

        var help = new StringWriter();
        MigrationToolRunner.Run(["--help"], help, new StringWriter()).Should().Be(0);
        var text = help.ToString();
        text.Should().Contain("--snapshot-only")
            .And.Contain("--version <n>")
            .And.Contain("00000_baseline.snapshot.json")
            .And.Contain("Cannot be combined with --dry-run")
            .And.Contain("valid managed history");
    }

    [Fact]
    public void Unsupported_mapping_fails_without_partial_artifacts()
    {
        using var empty = new HistoryDirectories();
        var baselineFailure = Run(empty, [typeof(UnsupportedCollationModel)], "--snapshot-only");
        baselineFailure.exit.Should().Be(1);
        baselineFailure.stderr.Should().Contain("SQLite Initial cannot represent the special mapping of 'label'");
        Directory.Exists(empty.MigrationDirectory).Should().BeFalse();
        Directory.Exists(empty.SnapshotDirectory).Should().BeFalse();

        using var history = new HistoryDirectories();
        Run(history, [typeof(InventoryV1)]).exit.Should().Be(0);
        File.WriteAllText(history.Sql("00002_manual.sql"), "-- +goose Up\n-- manual\n");
        var before = CaptureTree(history);
        var manualFailure = Run(history, [typeof(UnsupportedCollationModel)], "--snapshot-only");
        manualFailure.exit.Should().Be(1);
        manualFailure.stderr.Should().Contain("cannot represent the special mapping");
        CaptureTree(history).Should().Equal(before);
    }

    [Theory]
    [InlineData(MigrationProviderKind.Sqlite)]
    [InlineData(MigrationProviderKind.Postgres)]
    [InlineData(MigrationProviderKind.SqlServer)]
    [InlineData(MigrationProviderKind.MySql)]
    [InlineData(MigrationProviderKind.MariaDb)]
    [InlineData(MigrationProviderKind.ClickHouse)]
    [InlineData(MigrationProviderKind.LibSql)]
    public void All_supported_providers_create_baseline_and_continue_version_one_with_provider_metadata(MigrationProviderKind provider)
    {
        using var history = new HistoryDirectories();
        var expectedInitial = ExpectedSnapshot(provider, typeof(ProviderWidget));

        var baselineRun = Run(history, [typeof(ProviderWidget)], "--snapshot-only", provider: provider);
        baselineRun.exit.Should().Be(0, baselineRun.stderr);
        var baselinePath = history.Snapshot("00000_baseline.snapshot.json");
        File.Exists(baselinePath).Should().BeTrue();
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        var baselineText = File.ReadAllText(baselinePath);
        baselineText.Should().Be(expectedInitial);
        baselineText.Should().Contain(ExpectedProviderTag(provider))
            .And.Contain($"\"Schema\":\"{ExpectedSchema(provider)}\"")
            .And.Contain("provider_widgets")
            .And.Contain($"\"Name\":\"amount\",\"Type\":\"{ExpectedAmountType(provider)}\"");

        var unchanged = Run(history, [typeof(ProviderWidget)], provider: provider);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");

        var expanded = Run(history, [typeof(ProviderWidgetExpanded)], provider: provider);
        expanded.exit.Should().Be(0, expanded.stderr);
        expanded.stdout.Should().Contain("Generated version 1");
        File.Exists(history.Sql("00001_migration.sql")).Should().BeTrue();
        File.Exists(history.Snapshot("00001_migration.snapshot.json")).Should().BeTrue();
        var expandedSnapshot = File.ReadAllText(history.Snapshot("00001_migration.snapshot.json"));
        expandedSnapshot.Should().Be(ExpectedSnapshot(provider, typeof(ProviderWidgetExpanded)));
        expandedSnapshot.Should().Contain(ExpectedProviderTag(provider)).And.Contain("\"Name\":\"note\"");

        var later = Run(history, [typeof(ProviderWidgetLater)], provider: provider);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 2");
    }

    [Theory]
    [InlineData(MigrationProviderKind.Sqlite)]
    [InlineData(MigrationProviderKind.Postgres)]
    [InlineData(MigrationProviderKind.SqlServer)]
    [InlineData(MigrationProviderKind.MySql)]
    [InlineData(MigrationProviderKind.MariaDb)]
    [InlineData(MigrationProviderKind.ClickHouse)]
    [InlineData(MigrationProviderKind.LibSql)]
    public void Manual_snapshot_only_roundtrips_for_all_providers(MigrationProviderKind provider)
    {
        using var history = new HistoryDirectories();
        var initial = Run(history, [typeof(ProviderWidget)], provider: provider);
        initial.exit.Should().Be(0, initial.stderr);
        var sqlBefore = File.ReadAllBytes(history.Sql("00001_initial.sql"));
        var snapshotBefore = File.ReadAllBytes(history.Snapshot("00001_initial.snapshot.json"));
        File.WriteAllText(history.Sql("00002_manual_note.sql"), "-- +goose Up\n-- manual\n");

        var snapshotRun = RunRaw(history, [typeof(ProviderWidgetExpanded)], ["--snapshot-only", "--version", "2"], provider);
        snapshotRun.exit.Should().Be(0, snapshotRun.stderr);
        var manualSnapshot = history.Snapshot("00002_manual_note.snapshot.json");
        File.Exists(manualSnapshot).Should().BeTrue();
        var expected = ExpectedSnapshot(provider, typeof(ProviderWidgetExpanded));
        File.ReadAllText(manualSnapshot).Should().Be(expected);
        File.ReadAllBytes(history.Sql("00001_initial.sql")).Should().Equal(sqlBefore);
        File.ReadAllBytes(history.Snapshot("00001_initial.snapshot.json")).Should().Equal(snapshotBefore);

        var unchanged = Run(history, [typeof(ProviderWidgetExpanded)], provider: provider);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");

        var later = Run(history, [typeof(ProviderWidgetLater)], provider: provider);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 3");
    }

    [Fact]
    public void Manual_snapshot_only_preserves_managed_foreign_keys_across_supported_fk_providers()
    {
        var providers = new[]
        {
            MigrationProviderKind.Sqlite,
            MigrationProviderKind.Postgres,
            MigrationProviderKind.SqlServer,
            MigrationProviderKind.MySql,
            MigrationProviderKind.MariaDb,
        };
        foreach (var provider in providers)
        {
            using var history = new HistoryDirectories();
            Directory.CreateDirectory(history.MigrationDirectory);
            Directory.CreateDirectory(history.SnapshotDirectory);
            var options = new DataContextBuilder();
            var initial = GenerateWithForeignKey(provider, options, history, typeof(FkParent), typeof(FkChildV1));
            File.WriteAllText(history.Sql("00001_initial.sql"), initial.Sql);
            File.WriteAllText(history.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);
            File.WriteAllText(history.Sql("00002_manual_note.sql"), "-- +goose Up\n-- manual\n");

            var snapshotOnly = GenerateSnapshotOnly(provider, options, history, typeof(FkParent), typeof(FkChildV2));
            snapshotOnly.FileName.Should().Be("00002_manual_note.snapshot.json");
            snapshotOnly.Snapshot.Should().Contain("\"fk_parent\"").And.Contain("\"note\"");

            File.WriteAllText(history.Snapshot(snapshotOnly.FileName), snapshotOnly.Snapshot);
            var run = Run(history, [typeof(FkParent), typeof(FkChildV2)], provider: provider);
            run.exit.Should().Be(0, $"{provider}: {run.stderr}");
            run.stdout.Should().Contain("No schema changes");
            var later = Run(history, [typeof(FkParent), typeof(FkChildV3)], provider: provider);
            later.exit.Should().Be(0, $"{provider}: {later.stderr}");
            later.stdout.Should().Contain("Generated version 3");
            File.ReadAllText(history.Snapshot("00003_migration.snapshot.json")).Should().Contain("\"fk_parent\"");
        }
    }

    [Fact]
    public void Snapshot_only_for_variant_reuses_projection_and_baseline_numbering()
    {
        using var history = new HistoryDirectories();
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Host=west.invalid;Database=unused");
        var options = new DataContextBuilder().UsePostgres().UseSharding(topology);
        var variant = new MappingVariant("52");

        var baseline = PostgresMigrationHistory.GenerateSnapshotOnlyForVariant(
            options, variant, history.MigrationDirectory, history.SnapshotDirectory, typeof(BucketEntry));
        baseline.FileName.Should().Be("00000_baseline.snapshot.json");
        var expected = ExpectedSnapshot(MigrationProviderKind.Postgres, typeof(BucketEntry), variant: variant);
        baseline.Snapshot.Should().Be(expected);
        Directory.CreateDirectory(history.MigrationDirectory);
        Directory.CreateDirectory(history.SnapshotDirectory);
        File.WriteAllText(history.Snapshot(baseline.FileName), baseline.Snapshot);

        var unchanged = PostgresMigrationHistory.GenerateForVariant(
            options, variant, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(BucketEntry));
        unchanged.Should().BeNull();

        var next = PostgresMigrationHistory.GenerateForVariant(
            options, variant, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(BucketEntryExpanded))!.Value;
        next.Version.Should().Be(1);
        next.Sql.Should().Contain("ALTER TABLE \"bucket_52\".\"ledger_entries\" ADD COLUMN \"note\" text;");
        File.WriteAllText(Path.Combine(history.MigrationDirectory, "1_generated.sql"), next.Sql);
        File.WriteAllText(history.Snapshot("1_generated.snapshot.json"), next.Snapshot);

        File.WriteAllText(history.Sql("2_manual_note.sql"), "-- +goose Up\n-- manual\n");
        var manual = PostgresMigrationHistory.GenerateSnapshotOnlyForVariant(
            options, variant, history.MigrationDirectory, history.SnapshotDirectory, typeof(BucketEntryExpanded));
        manual.FileName.Should().Be("2_manual_note.snapshot.json");
        manual.Snapshot.Should().Be(next.Snapshot);
    }

    [Fact]
    public void Baseline_live_sqlite_database_with_goose_applies_first_real_migration_and_preserves_data()
    {
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live baseline scenario.");
            return;
        }

        using var history = new HistoryDirectories();
        var dbPath = Path.Combine(history.Root, "shop.db");
        using (var connection = new SqliteConnection($"Data Source={dbPath}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE products (
                    id INTEGER NOT NULL PRIMARY KEY,
                    name TEXT NOT NULL
                );
                INSERT INTO products (id, name) VALUES (1, 'Notebook'), (2, 'Pen');
                """;
            command.ExecuteNonQuery();
        }

        Directory.CreateDirectory(history.MigrationDirectory);
        Directory.CreateDirectory(history.SnapshotDirectory);
        var baselineRun = Run(history, [typeof(ScaffoldProduct)], "--snapshot-only");
        baselineRun.exit.Should().Be(0, baselineRun.stderr);
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        Directory.GetFiles(history.SnapshotDirectory).Should().Equal(history.Snapshot("00000_baseline.snapshot.json"));

        var unchanged = Run(history, [typeof(ScaffoldProduct)]);
        unchanged.exit.Should().Be(0, unchanged.stderr);
        unchanged.stdout.Should().Contain("No schema changes");

        var expanded = Run(history, [typeof(ScaffoldProductWithDescription)]);
        expanded.exit.Should().Be(0, expanded.stderr);
        expanded.stdout.Should().Contain("Generated version 1");
        File.Exists(history.Sql("00001_migration.sql")).Should().BeTrue();
        Directory.GetFiles(history.MigrationDirectory).Select(Path.GetFileName)
            .Should().NotContain(name => name!.Contains("initial", StringComparison.Ordinal));

        RunGoose(goose, history.MigrationDirectory, dbPath, "up").Should().Be(0);

        using (var connection = new SqliteConnection($"Data Source={dbPath}"))
        {
            connection.Open();
            using var columns = connection.CreateCommand();
            columns.CommandText = "PRAGMA table_info(products);";
            var columnNames = new List<string>();
            using (var reader = columns.ExecuteReader())
            {
                while (reader.Read())
                    columnNames.Add(reader.GetString(1));
            }
            columnNames.Should().Contain("description").And.Contain("id").And.Contain("name");

            using var rows = connection.CreateCommand();
            rows.CommandText = "SELECT id, name FROM products ORDER BY id;";
            var actual = new List<(long Id, string Name)>();
            using (var reader = rows.ExecuteReader())
            {
                while (reader.Read())
                    actual.Add((reader.GetInt64(0), reader.GetString(1)));
            }
            actual.Should().Equal((1L, "Notebook"), (2L, "Pen"));

            using var versions = connection.CreateCommand();
            versions.CommandText = "SELECT version_id FROM goose_db_version WHERE is_applied = 1 AND version_id > 0 ORDER BY version_id;";
            var applied = new List<long>();
            using (var reader = versions.ExecuteReader())
            {
                while (reader.Read())
                    applied.Add(reader.GetInt64(0));
            }
            applied.Should().Equal(1L);
        }

        var later = Run(history, [typeof(ScaffoldProductWithDescriptionAndTag)]);
        later.exit.Should().Be(0, later.stderr);
        later.stdout.Should().Contain("Generated version 2");
        File.Exists(history.Sql("00002_migration.sql")).Should().BeTrue();
        File.Exists(history.Snapshot("00002_migration.snapshot.json")).Should().BeTrue();
    }

    private static (int exit, string stdout, string stderr) Run(
        HistoryDirectories history, Type[] models, string? extraArg = null,
        MigrationProviderKind provider = MigrationProviderKind.Sqlite)
    {
        var extras = extraArg is null ? [] : new[] { extraArg };
        return RunRaw(history, models, extras, provider);
    }

    private static (int exit, string stdout, string stderr) RunRaw(
        HistoryDirectories history, Type[] models, string[] extras,
        MigrationProviderKind provider = MigrationProviderKind.Sqlite)
    {
        SnapshotFactory.MigrationDirectory = history.MigrationDirectory;
        SnapshotFactory.SnapshotDirectory = history.SnapshotDirectory;
        SnapshotFactory.Models = models;
        SnapshotFactory.Provider = provider;
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var args = new List<string>
        {
            "--assembly", typeof(SnapshotFactory).Assembly.Location,
            "--factory", typeof(SnapshotFactory).FullName!,
        };
        args.AddRange(extras);
        var exit = MigrationToolRunner.Run(args.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private static string ExpectedSqliteSnapshot(Type model)
    {
        using var scratch = new HistoryDirectories();
        Directory.CreateDirectory(scratch.MigrationDirectory);
        Directory.CreateDirectory(scratch.SnapshotDirectory);
        return SqliteMigrationHistory.Generate(
            new DataContextBuilder(), scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot;
    }

    private static string ExpectedSnapshot(
        MigrationProviderKind provider, Type model, MappingVariant? variant = null)
    {
        using var scratch = new HistoryDirectories();
        Directory.CreateDirectory(scratch.MigrationDirectory);
        Directory.CreateDirectory(scratch.SnapshotDirectory);
        var options = new DataContextBuilder();
        if (provider == MigrationProviderKind.Postgres && variant is not null)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            topology.AddShard("west", "Host=west.invalid;Database=unused");
            options = new DataContextBuilder().UsePostgres().UseSharding(topology);
        }

        return provider switch
        {
            MigrationProviderKind.Sqlite => variant is null
                ? SqliteMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : SqliteMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.Postgres => variant is null
                ? PostgresMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : PostgresMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.SqlServer => variant is null
                ? SqlServerMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : SqlServerMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.MySql => variant is null
                ? MySqlMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : MySqlMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.MariaDb => variant is null
                ? MariaDbMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : MariaDbMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.ClickHouse => variant is null
                ? ClickHouseMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : ClickHouseMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            MigrationProviderKind.LibSql => variant is null
                ? LibSqlMigrationHistory.Generate(options, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot
                : LibSqlMigrationHistory.GenerateForVariant(options, variant.Value, scratch.MigrationDirectory, scratch.SnapshotDirectory, false, model)!.Value.Snapshot,
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

    private static string ExpectedProviderTag(MigrationProviderKind provider) => provider switch
    {
        MigrationProviderKind.Sqlite => "\"Tables\":[",
        MigrationProviderKind.Postgres => "\"Provider\":\"postgresql\"",
        MigrationProviderKind.SqlServer => "\"Provider\":\"sqlserver\"",
        MigrationProviderKind.MySql => "\"Provider\":\"mysql\"",
        MigrationProviderKind.MariaDb => "\"Provider\":\"mariadb\"",
        MigrationProviderKind.ClickHouse => "\"Provider\":\"clickhouse\"",
        MigrationProviderKind.LibSql => "\"Provider\":\"libsql\"",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    private static string ExpectedSchema(MigrationProviderKind provider) => provider switch
    {
        MigrationProviderKind.Sqlite => "main",
        MigrationProviderKind.LibSql => "main",
        MigrationProviderKind.Postgres => "public",
        MigrationProviderKind.SqlServer => "dbo",
        MigrationProviderKind.MySql => "",
        MigrationProviderKind.MariaDb => "",
        MigrationProviderKind.ClickHouse => "",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    private static string ExpectedAmountType(MigrationProviderKind provider) => provider switch
    {
        MigrationProviderKind.Sqlite => "TEXT",
        MigrationProviderKind.Postgres => "numeric",
        MigrationProviderKind.SqlServer => "decimal(38,18)",
        MigrationProviderKind.MySql => "decimal(65,30)",
        MigrationProviderKind.MariaDb => "decimal(65,30)",
        MigrationProviderKind.ClickHouse => "Decimal(38,10)",
        MigrationProviderKind.LibSql => "TEXT",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    private static (long Version, string Sql, string Snapshot) GenerateWithForeignKey(
        MigrationProviderKind provider, DataContextBuilder options, HistoryDirectories history,
        params Type[] models)
    {
        return provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateWithForeignKey(
                options, history.MigrationDirectory, history.SnapshotDirectory,
                new SqliteMigrationForeignKey("fk_parent", "fk_child", "parent_id", "fk_parent", "id"),
                models)!.Value,
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateWithForeignKey(
                options, history.MigrationDirectory, history.SnapshotDirectory,
                new PostgresMigrationForeignKey("fk_parent", "public", "fk_child", "parent_id",
                    "public", "fk_parent", "id"), models)!.Value,
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateWithForeignKey(
                options, history.MigrationDirectory, history.SnapshotDirectory,
                new SqlServerMigrationForeignKey("fk_parent", "dbo", "fk_child", "parent_id",
                    "dbo", "fk_parent", "id"), models)!.Value,
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateWithForeignKey(
                options, history.MigrationDirectory, history.SnapshotDirectory,
                new MySqlMigrationForeignKey("fk_parent", "", "fk_child", "parent_id",
                    "", "fk_parent", "id"), models)!.Value,
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateWithForeignKey(
                options, history.MigrationDirectory, history.SnapshotDirectory,
                new MySqlMigrationForeignKey("fk_parent", "", "fk_child", "parent_id",
                    "", "fk_parent", "id"), models)!.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

    private static (string FileName, string Snapshot) GenerateSnapshotOnly(
        MigrationProviderKind provider, DataContextBuilder options, HistoryDirectories history,
        params Type[] models)
    {
        return provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateSnapshotOnly(
                options, history.MigrationDirectory, history.SnapshotDirectory, models),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

    private static Dictionary<string, string> CaptureTree(HistoryDirectories history)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var dir in new[] { history.MigrationDirectory, history.SnapshotDirectory })
        {
            if (!Directory.Exists(dir))
                continue;
            foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                result[file] = Convert.ToHexString(File.ReadAllBytes(file));
        }
        return result;
    }

    private static string? FindGoose()
    {
        var configured = Environment.GetEnvironmentVariable("NEXTORM_GOOSE_BIN");
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? configured : null;
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "goose", "goose.exe" })
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    private static int RunGoose(string goose, string migrationDirectory, string databasePath, string command)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = goose,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.StartInfo.ArgumentList.Add("-dir");
        process.StartInfo.ArgumentList.Add(migrationDirectory);
        process.StartInfo.ArgumentList.Add("sqlite3");
        process.StartInfo.ArgumentList.Add(databasePath);
        process.StartInfo.ArgumentList.Add(command);
        process.Start();
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"goose failed with exit {process.ExitCode}: {output}{error}");
        return process.ExitCode;
    }

    private sealed class HistoryDirectories : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nextorm-snapshot-only-");

        public string Root => _root.FullName;

        public string MigrationDirectory => Path.Combine(_root.FullName, "migrations");

        public string SnapshotDirectory => Path.Combine(_root.FullName, "snapshots");

        public string Sql(string name) => Path.Combine(MigrationDirectory, name);

        public string Snapshot(string name) => Path.Combine(SnapshotDirectory, name);

        public void Dispose() => _root.Delete(recursive: true);
    }
}

public sealed class SnapshotFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public static Type[] Models { get; set; } = [typeof(InventoryV1)];

    public static MigrationProviderKind Provider { get; set; } = MigrationProviderKind.Sqlite;

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder(),
        Models,
        new MigrationToolSettings(Provider, MigrationDirectory, SnapshotDirectory));
}

[Table("snapshot_inventory")]
public sealed class InventoryV1
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("quantity")]
    public int Quantity { get; set; }
}

[Table("snapshot_inventory")]
public sealed class InventoryV2
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("quantity")]
    public int Quantity { get; set; }

    [Column("priority")]
    public int Priority { get; set; }
}

[Table("snapshot_inventory")]
public sealed class InventoryV3
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("quantity")]
    public int Quantity { get; set; }

    [Column("priority")]
    public int Priority { get; set; }

    [Column("remark")]
    public string? Remark { get; set; }
}

[Table("products")]
public sealed class ScaffoldProduct
{
    [Key]
    [Column("id", TypeName = "INTEGER")]
    public int Id { get; set; }

    [Column("name", TypeName = "TEXT")]
    public string Name { get; set; } = "";
}

[Table("products")]
public sealed class ScaffoldProductWithDescription
{
    [Key]
    [Column("id", TypeName = "INTEGER")]
    public int Id { get; set; }

    [Column("name", TypeName = "TEXT")]
    public string Name { get; set; } = "";

    [Column("description", TypeName = "TEXT")]
    public string? Description { get; set; }
}

[Table("products")]
public sealed class ScaffoldProductWithDescriptionAndTag
{
    [Key]
    [Column("id", TypeName = "INTEGER")]
    public int Id { get; set; }

    [Column("name", TypeName = "TEXT")]
    public string Name { get; set; } = "";

    [Column("description", TypeName = "TEXT")]
    public string? Description { get; set; }

    [Column("tag", TypeName = "TEXT")]
    public string? Tag { get; set; }
}

[Table("provider_widgets")]
public sealed class ProviderWidget
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("amount")]
    public decimal Amount { get; set; }
}

[Table("provider_widgets")]
public sealed class ProviderWidgetExpanded
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("note")]
    public string? Note { get; set; }
}

[Table("provider_widgets")]
public sealed class ProviderWidgetLater
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("note")]
    public string? Note { get; set; }

    [Column("rank")]
    public int? Rank { get; set; }
}

[Table("fk_parent")]
public sealed class FkParent
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
}

[Table("fk_child")]
public sealed class FkChildV1
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }
}

[Table("fk_child")]
public sealed class FkChildV2
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("note")]
    public string? Note { get; set; }
}

[Table("fk_child")]
public sealed class FkChildV3
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("note")]
    public string? Note { get; set; }

    [Column("extra")]
    public string? Extra { get; set; }
}

[Table("ledger_entries", Schema = "ledger")]
[ShardKey(nameof(Id))]
public sealed class BucketEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";
}

[Table("ledger_entries", Schema = "ledger")]
[ShardKey(nameof(Id))]
public sealed class BucketEntryExpanded
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("note")]
    public string? Note { get; set; }
}

[Table("unsupported_collation")]
public sealed class UnsupportedCollationModel
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Collation("binary")]
    [Column("label")]
    public string Label { get; set; } = "";
}
