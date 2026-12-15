using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Migrations.Tool.Tests;

[Collection("ShardedMigrationCli")]
public sealed class ShardedMigrationMatrixTests
{
    private static readonly MigrationProviderKind[] AllProviders =
    [
        MigrationProviderKind.Sqlite,
        MigrationProviderKind.Postgres,
        MigrationProviderKind.SqlServer,
        MigrationProviderKind.MySql,
        MigrationProviderKind.MariaDb,
        MigrationProviderKind.ClickHouse,
    ];

    private static readonly MigrationBucketMode[] AllModes =
    [
        MigrationBucketMode.Variant,
        MigrationBucketMode.SharedInitial,
        MigrationBucketMode.MixedUpgrade,
    ];

    public static TheoryData<MigrationProviderKind, MigrationBucketMode, bool> Matrix => BuildMatrix();

    public static TheoryData<MigrationProviderKind, MigrationBucketMode> ProviderModes => BuildProviderModes();

    private static TheoryData<MigrationProviderKind, MigrationBucketMode, bool> BuildMatrix()
    {
        var data = new TheoryData<MigrationProviderKind, MigrationBucketMode, bool>();
        foreach (var provider in AllProviders)
        foreach (var mode in AllModes)
        {
            data.Add(provider, mode, false);
            data.Add(provider, mode, true);
        }
        return data;
    }

    private static TheoryData<MigrationProviderKind, MigrationBucketMode> BuildProviderModes()
    {
        var data = new TheoryData<MigrationProviderKind, MigrationBucketMode>();
        foreach (var provider in AllProviders)
        foreach (var mode in AllModes)
            data.Add(provider, mode);
        return data;
    }

    public static TheoryData<MigrationProviderKind> Providers => new(AllProviders);

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Provider_mode_matrix_generates_artifacts_and_handles_unchanged_model(
        MigrationProviderKind provider, MigrationBucketMode mode, bool useFactorySettings)
    {
        using var root = new ShardedTempRoot();
        var placement = ShardedTestSupport.DefaultPlacement(provider);
        switch (mode)
        {
            case MigrationBucketMode.Variant:
                RunVariantScenario(root, provider, placement, useFactorySettings);
                break;
            case MigrationBucketMode.SharedInitial:
                RunSharedInitialScenario(root, provider, placement, useFactorySettings);
                break;
            case MigrationBucketMode.MixedUpgrade:
                RunMixedUpgradeScenario(root, provider, placement, useFactorySettings);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    [Theory]
    [MemberData(nameof(ProviderModes))]
    public void Dry_run_evaluates_selected_result_without_creating_output_directories_or_files(
        MigrationProviderKind provider, MigrationBucketMode mode)
    {
        var placement = ShardedTestSupport.DefaultPlacement(provider);
        using var root = new ShardedTempRoot();

        switch (mode)
        {
            case MigrationBucketMode.Variant:
            {
                Configure(root, provider, placement, [typeof(ShardedBucketEntry)], mode, 52, useFactorySettings: false);
                var pending = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                pending.Exit.Should().Be(2, pending.Stderr);
                pending.Stdout.Should().Contain("Schema changes are pending").And.Contain("version 1");
                pending.Stderr.Should().BeEmpty();
                Directory.Exists(root.Migrations).Should().BeFalse();
                Directory.Exists(root.Snapshots).Should().BeFalse();

                var generated = ShardedTestSupport.RunSharded(mode, 52, []);
                generated.Exit.Should().Be(0, generated.Stderr);
                var tree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);
                var sync = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                sync.Exit.Should().Be(0, sync.Stderr);
                sync.Stdout.Should().Contain("No schema changes");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);

                Configure(root, provider, placement, [typeof(ShardedBucketEntryExpanded)], mode, 52, useFactorySettings: false);
                var next = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                next.Exit.Should().Be(2, next.Stderr);
                next.Stdout.Should().Contain("version 2");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);
                break;
            }
            case MigrationBucketMode.SharedInitial:
            {
                Configure(root, provider, placement, [typeof(ShardedBucketEntry)], mode, 52, useFactorySettings: false);
                var pending = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                pending.Exit.Should().Be(2, pending.Stderr);
                pending.Stdout.Should().Contain("Schema changes are pending").And.Contain("version 1");
                Directory.Exists(root.Migrations).Should().BeFalse();
                Directory.Exists(root.Snapshots).Should().BeFalse();

                var generated = ShardedTestSupport.RunSharded(mode, 52, []);
                generated.Exit.Should().Be(0, generated.Stderr);
                var tree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);
                var sync = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                sync.Exit.Should().Be(0, sync.Stderr);
                sync.Stdout.Should().Contain("No schema changes");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);

                Configure(root, provider, placement, [typeof(ShardedBucketEntryExpanded)], mode, 52, useFactorySettings: false);
                var refused = ShardedTestSupport.RunSharded(mode, 52, ["--dry-run"]);
                refused.Exit.Should().Be(1);
                refused.Stderr.Should().Contain("only an unchanged Initial snapshot");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);
                break;
            }
            case MigrationBucketMode.MixedUpgrade:
            {
                var options = ShardedTestSupport.BuildOptions(provider, placement);
                Directory.CreateDirectory(root.Migrations);
                Directory.CreateDirectory(root.Snapshots);
                var initial = ShardedExpected.GenerateBucketInitial(
                    provider, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;
                File.WriteAllText(root.Sql("00001_initial.sql"), initial.Sql);
                File.WriteAllText(root.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);
                var historyTree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);

                Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], mode, 52, useFactorySettings: false);
                var pending = ShardedTestSupport.RunSharded(mode, 52,
                    ["--dry-run", "--global-migration-directory", root.Globals]);
                pending.Exit.Should().Be(2, pending.Stderr);
                pending.Stdout.Should().Contain("Schema changes are pending").And.Contain("version 2");
                Directory.Exists(root.Globals).Should().BeFalse("dry-run creates no output directory for the global stream");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(historyTree);

                Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedBucketEntry)], mode, 52, useFactorySettings: false);
                var refused = ShardedTestSupport.RunSharded(mode, 52,
                    ["--dry-run", "--global-migration-directory", root.Globals]);
                refused.Exit.Should().Be(1);
                refused.Stderr.Should().Contain("changes in both");
                Directory.Exists(root.Globals).Should().BeFalse();
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(historyTree);

                Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], mode, 52, useFactorySettings: false);
                var generated = ShardedTestSupport.RunSharded(mode, 52,
                    ["--global-migration-directory", root.Globals]);
                generated.Exit.Should().Be(0, generated.Stderr);
                generated.Stdout.Should().Contain("Generated version 2");
                File.Exists(root.Global("00002_mixed.sql")).Should().BeTrue();
                File.Exists(root.Sql("00002_mixed.sql")).Should().BeTrue();
                File.Exists(root.Snapshot("00002_mixed.snapshot.json")).Should().BeTrue();
                var mixedTree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals);

                var unchangedDryRun = ShardedTestSupport.RunSharded(mode, 52,
                    ["--dry-run", "--global-migration-directory", root.Globals]);
                unchangedDryRun.Exit.Should().Be(0, unchangedDryRun.Stderr);
                unchangedDryRun.Stdout.Should().Contain("No schema changes");
                unchangedDryRun.Stderr.Should().BeEmpty();
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(mixedTree);

                var unchangedFull = ShardedTestSupport.RunSharded(mode, 52,
                    ["--global-migration-directory", root.Globals]);
                unchangedFull.Exit.Should().Be(0, unchangedFull.Stderr);
                unchangedFull.Stdout.Should().Contain("No schema changes");
                unchangedFull.Stderr.Should().BeEmpty();
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(mixedTree);

                Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntryLater)], mode, 52, useFactorySettings: false);
                var bucketOnly = ShardedTestSupport.RunSharded(mode, 52,
                    ["--dry-run", "--global-migration-directory", root.Globals]);
                bucketOnly.Exit.Should().Be(1);
                bucketOnly.Stdout.Should().BeEmpty();
                bucketOnly.Stderr.Should().Contain("changes in both");
                ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(mixedTree);
                break;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void Variant_snapshot_only_supports_baseline_manual_target_and_combined_dry_run(MigrationProviderKind provider)
    {
        var placement = ShardedTestSupport.DefaultPlacement(provider);
        using var baselineRoot = new ShardedTempRoot();
        Configure(baselineRoot, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52, useFactorySettings: false);
        var options = ShardedTestSupport.BuildOptions(provider, placement);
        var expectedBaseline = ShardedExpected.GenerateSnapshotOnlyForVariant(
            provider, options, 52, baselineRoot.Migrations, baselineRoot.Snapshots, [typeof(ShardedBucketEntry)]);

        var baselineRun = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, ["--snapshot-only"]);
        baselineRun.Exit.Should().Be(0, baselineRun.Stderr);
        baselineRun.Stdout.Should().Contain("Created baseline snapshot");
        File.Exists(baselineRoot.Snapshot("00000_baseline.snapshot.json")).Should().BeTrue();
        File.ReadAllText(baselineRoot.Snapshot("00000_baseline.snapshot.json")).Should().Be(expectedBaseline.Snapshot);
        Directory.GetFiles(baselineRoot.Snapshots, "*.sql", SearchOption.AllDirectories).Should().BeEmpty();
        ShardedTestSupport.CaptureTree(baselineRoot.Root).Keys
            .Should().Equal(baselineRoot.Snapshot("00000_baseline.snapshot.json"));

        using var dryRoot = new ShardedTempRoot();
        Configure(dryRoot, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52, useFactorySettings: false);
        var combinedDry = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, ["--snapshot-only", "--dry-run"]);
        combinedDry.Exit.Should().Be(2, combinedDry.Stderr);
        combinedDry.Stdout.Should().Contain("Snapshot changes are pending").And.Contain("00000_baseline.snapshot.json");
        Directory.Exists(dryRoot.Migrations).Should().BeFalse();
        Directory.Exists(dryRoot.Snapshots).Should().BeFalse();

        using var root = new ShardedTempRoot();
        Configure(root, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52, useFactorySettings: false);
        var initialRun = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, []);
        initialRun.Exit.Should().Be(0, initialRun.Stderr);
        File.Exists(root.Sql("00001_initial.sql")).Should().BeTrue();
        File.Exists(root.Snapshot("00001_initial.snapshot.json")).Should().BeTrue();
        var manualSql = root.Sql("00002_add_note.sql");
        const string manualContent = "-- +goose Up\n-- manual\n";
        File.WriteAllText(manualSql, manualContent);
        var sqlBefore = File.ReadAllBytes(root.Sql("00001_initial.sql"));
        var snapshotBefore = File.ReadAllBytes(root.Snapshot("00001_initial.snapshot.json"));
        var beforeManualSnapshot = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);

        Configure(root, provider, placement, [typeof(ShardedBucketEntryExpanded)], MigrationBucketMode.Variant, 52, useFactorySettings: false);
        var expectedManual = ShardedExpected.GenerateSnapshotOnlyForVariant(
            provider, options, 52, root.Migrations, root.Snapshots, [typeof(ShardedBucketEntryExpanded)]);
        var dryManual = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, ["--snapshot-only", "--dry-run"]);
        dryManual.Exit.Should().Be(2, dryManual.Stderr);
        dryManual.Stdout.Should().Contain("Snapshot changes are pending").And.Contain(expectedManual.FileName);
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(beforeManualSnapshot);

        var snapshotRun = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, ["--snapshot-only"]);
        snapshotRun.Exit.Should().Be(0, snapshotRun.Stderr);
        snapshotRun.Stdout.Should().Contain("Wrote snapshot for SQL migration");
        snapshotRun.Stdout.Should().Contain(expectedManual.FileName);
        var targetSnapshot = root.Snapshot(expectedManual.FileName);
        File.Exists(targetSnapshot).Should().BeTrue();
        File.ReadAllText(targetSnapshot).Should().Be(expectedManual.Snapshot);
        File.ReadAllText(manualSql).Should().Be(manualContent);
        File.ReadAllBytes(root.Sql("00001_initial.sql")).Should().Equal(sqlBefore);
        File.ReadAllBytes(root.Snapshot("00001_initial.snapshot.json")).Should().Equal(snapshotBefore);

        var unchanged = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, []);
        unchanged.Exit.Should().Be(0, unchanged.Stderr);
        unchanged.Stdout.Should().Contain("No schema changes");

        Configure(root, provider, placement, [typeof(ShardedBucketEntryLater)], MigrationBucketMode.Variant, 52, useFactorySettings: false);
        var later = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, []);
        later.Exit.Should().Be(0, later.Stderr);
        later.Stdout.Should().Contain("Generated version 3");
        File.Exists(root.Sql("00003_migration.sql")).Should().BeTrue();
        File.Exists(root.Snapshot("00003_migration.snapshot.json")).Should().BeTrue();
        File.ReadAllText(root.Sql("00003_migration.sql")).Should().Contain("remark");
    }

    [Fact]
    public void Mixed_upgrade_sequences_versions_and_keeps_global_and_bucket_histories_separate()
    {
        using var root = new ShardedTempRoot();
        var options = ShardedTestSupport.BuildOptions(MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix);
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        var initial = ShardedExpected.GenerateBucketInitial(
            MigrationProviderKind.Sqlite, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;
        File.WriteAllText(root.Sql("00001_initial.sql"), initial.Sql);
        File.WriteAllText(root.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);

        Configure(root, MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix,
            [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var second = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        second.Exit.Should().Be(0, second.Stderr);
        second.Stdout.Should().Contain("Generated version 2");
        File.Exists(root.Global("00002_mixed.sql")).Should().BeTrue();
        File.Exists(root.Sql("00002_mixed.sql")).Should().BeTrue();
        File.Exists(root.Snapshot("00002_mixed.snapshot.json")).Should().BeTrue();

        Configure(root, MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix,
            [typeof(ShardedCategoryLater), typeof(ShardedMixedEntryLater)], MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var third = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        third.Exit.Should().Be(0, third.Stderr);
        third.Stdout.Should().Contain("Generated version 3");
        File.ReadAllText(root.Global("00003_mixed.sql")).Should().Contain("title");
        File.ReadAllText(root.Sql("00003_mixed.sql")).Should().Contain("memo");
        File.ReadAllText(root.Snapshot("00003_mixed.snapshot.json")).Should().Contain("title").And.Contain("memo");
        Directory.GetFiles(root.Globals).Select(Path.GetFileName).Order()
            .Should().Equal("00002_mixed.sql", "00003_mixed.sql");
        Directory.GetFiles(root.Migrations).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.sql", "00002_mixed.sql", "00003_mixed.sql");
        Directory.GetFiles(root.Snapshots).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.snapshot.json", "00002_mixed.snapshot.json", "00003_mixed.snapshot.json");
        File.ReadAllBytes(root.Sql("00001_initial.sql")).Should().Equal(System.Text.Encoding.UTF8.GetBytes(initial.Sql));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void Mixed_upgrade_reports_no_changes_for_unchanged_models_and_refuses_single_scope_changes(
        MigrationProviderKind provider)
    {
        var placement = ShardedTestSupport.DefaultPlacement(provider);
        using var root = new ShardedTempRoot();
        var options = ShardedTestSupport.BuildOptions(provider, placement);
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        var initial = ShardedExpected.GenerateBucketInitial(
            provider, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;
        File.WriteAllText(root.Sql("00001_initial.sql"), initial.Sql);
        File.WriteAllText(root.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);

        Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntry)],
            MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var full = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        full.Exit.Should().Be(0, full.Stderr);
        full.Stdout.Should().Contain("Generated version 2");
        var tree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals);

        var unchangedDryRun = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--dry-run", "--global-migration-directory", root.Globals]);
        unchangedDryRun.Exit.Should().Be(0, unchangedDryRun.Stderr);
        unchangedDryRun.Stdout.Should().Contain("No schema changes");
        unchangedDryRun.Stderr.Should().BeEmpty();
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);

        var unchangedFull = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        unchangedFull.Exit.Should().Be(0, unchangedFull.Stderr);
        unchangedFull.Stdout.Should().Contain("No schema changes");
        unchangedFull.Stderr.Should().BeEmpty();
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);

        Configure(root, provider, placement, [typeof(ShardedCategoryLater), typeof(ShardedMixedEntry)],
            MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var globalOnlyDryRun = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--dry-run", "--global-migration-directory", root.Globals]);
        globalOnlyDryRun.Exit.Should().Be(1);
        globalOnlyDryRun.Stdout.Should().BeEmpty();
        globalOnlyDryRun.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);
        var globalOnlyFull = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        globalOnlyFull.Exit.Should().Be(1);
        globalOnlyFull.Stdout.Should().BeEmpty();
        globalOnlyFull.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);

        Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntryLater)],
            MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var bucketOnlyDryRun = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--dry-run", "--global-migration-directory", root.Globals]);
        bucketOnlyDryRun.Exit.Should().Be(1);
        bucketOnlyDryRun.Stdout.Should().BeEmpty();
        bucketOnlyDryRun.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);
        var bucketOnlyFull = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        bucketOnlyFull.Exit.Should().Be(1);
        bucketOnlyFull.Stdout.Should().BeEmpty();
        bucketOnlyFull.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);

        Configure(root, provider, placement, [typeof(ShardedCategoryLater), typeof(ShardedMixedEntryLater)],
            MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: false);
        var pending = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--dry-run", "--global-migration-directory", root.Globals]);
        pending.Exit.Should().Be(2, pending.Stderr);
        pending.Stdout.Should().Contain("Schema changes are pending").And.Contain("version 3");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(tree);
    }

    [Fact]
    public void Bucket_only_flag_selects_variant_mode_and_help_documents_sharded_modes()
    {
        using var root = new ShardedTempRoot();
        Configure(root, MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix,
            [typeof(ShardedBucketEntry)], bucketMode: null, bucketId: null, useFactorySettings: false);
        var standard = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: false);
        standard.Exit.Should().Be(0, standard.Stderr);
        standard.Stdout.Should().Contain("Generated version 1");
        File.Exists(root.Sql("00001_initial.sql")).Should().BeTrue();

        var helpOutput = new StringWriter();
        MigrationToolRunner.Run(["--help"], helpOutput, new StringWriter()).Should().Be(0);
        var help = helpOutput.ToString();
        help.Should().Contain("--bucket")
            .And.Contain("--bucket-mode")
            .And.Contain("shared-initial")
            .And.Contain("mixed-upgrade")
            .And.Contain("--global-migration-directory")
            .And.Contain("Cannot be combined with --dry-run")
            .And.NotContain("--check");
    }

    [Fact]
    public void Sharded_generation_does_not_emit_credentials_into_output_or_artifacts()
    {
        const string secret = "sup3rs3cr3t-token-532";
        using var root = new ShardedTempRoot();
        var connection = $"Host=west.invalid;Database=unused;Password={secret}";
        Configure(root, MigrationProviderKind.Postgres, BucketPlacementMode.SchemaPerBucket,
            [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52, useFactorySettings: false,
            shardConnection: connection);
        var run = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        run.Exit.Should().Be(0, run.Stderr);
        run.Stdout.Should().NotContain(secret);
        run.Stderr.Should().NotContain(secret);
        foreach (var file in Directory.GetFiles(root.Root, "*", SearchOption.AllDirectories))
            File.ReadAllText(file).Should().NotContain(secret);
    }

    [Fact]
    public void Factory_bucket_settings_configure_all_three_modes_without_cli_shard_flags()
    {
        using var variantRoot = new ShardedTempRoot();
        Configure(variantRoot, MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix,
            [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52, useFactorySettings: true);
        var variant = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: false, includeBucketFlag: false);
        variant.Exit.Should().Be(0, variant.Stderr);
        File.Exists(variantRoot.Sql("00001_initial.sql")).Should().BeTrue();

        using var sharedRoot = new ShardedTempRoot();
        Configure(sharedRoot, MigrationProviderKind.Postgres, BucketPlacementMode.SchemaPerBucket,
            [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 53, useFactorySettings: true);
        var shared = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 53, [], includeModeFlag: false, includeBucketFlag: false);
        shared.Exit.Should().Be(0, shared.Stderr);
        File.ReadAllText(sharedRoot.Sql("00001_initial.sql")).Should().Contain("bucket_${BUCKET}");

        using var mixedRoot = new ShardedTempRoot();
        var options = ShardedTestSupport.BuildOptions(MigrationProviderKind.MySql, BucketPlacementMode.SchemaPerBucket);
        Directory.CreateDirectory(mixedRoot.Migrations);
        Directory.CreateDirectory(mixedRoot.Snapshots);
        var initial = ShardedExpected.GenerateBucketInitial(
            MigrationProviderKind.MySql, options, 52, mixedRoot.Migrations, mixedRoot.Snapshots, typeof(ShardedBucketEntry))!.Value;
        File.WriteAllText(mixedRoot.Sql("00001_initial.sql"), initial.Sql);
        File.WriteAllText(mixedRoot.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);
        Configure(mixedRoot, MigrationProviderKind.MySql, BucketPlacementMode.SchemaPerBucket,
            [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52, useFactorySettings: true,
            globalMigrationDirectory: mixedRoot.Globals);
        var mixed = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52, [], includeModeFlag: false, includeBucketFlag: false);
        mixed.Exit.Should().Be(0, mixed.Stderr);
        File.Exists(mixedRoot.Global("00002_mixed.sql")).Should().BeTrue();
        File.Exists(mixedRoot.Sql("00002_mixed.sql")).Should().BeTrue();
        File.Exists(mixedRoot.Snapshot("00002_mixed.snapshot.json")).Should().BeTrue();
    }

    private static void RunVariantScenario(
        ShardedTempRoot root, MigrationProviderKind provider, BucketPlacementMode placement, bool useFactorySettings)
    {
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        Configure(root, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52, useFactorySettings);
        var options = ShardedTestSupport.BuildOptions(provider, placement);
        var expectedInitial = ShardedExpected.GenerateVariant(
            provider, options, 52, root.Migrations, root.Snapshots, false, [typeof(ShardedBucketEntry)])!.Value;

        var initial = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        initial.Exit.Should().Be(0, initial.Stderr);
        initial.Stdout.Should().Contain("Generated version 1");
        initial.Stderr.Should().BeEmpty();
        var sqlPath = root.Sql("00001_initial.sql");
        var snapshotPath = root.Snapshot("00001_initial.snapshot.json");
        File.Exists(sqlPath).Should().BeTrue();
        File.Exists(snapshotPath).Should().BeTrue();
        File.ReadAllText(sqlPath).Should().Be(expectedInitial.Sql);
        File.ReadAllText(snapshotPath).Should().Be(expectedInitial.Snapshot);
        File.ReadAllText(sqlPath).Should().Contain(ShardedTestSupport.BucketSqlTarget(provider, 52));
        File.ReadAllText(snapshotPath).Should().Contain(ShardedTestSupport.BucketSnapshotToken(provider, 52))
            .And.Contain(ShardedTestSupport.ProviderSnapshotTag(provider));
        var initialTree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);

        var unchanged = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        unchanged.Exit.Should().Be(0, unchanged.Stderr);
        unchanged.Stdout.Should().Contain("No schema changes");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(initialTree);
        Directory.GetFiles(root.Migrations).Should().HaveCount(1);
        Directory.GetFiles(root.Snapshots).Should().HaveCount(1);

        Configure(root, provider, placement, [typeof(ShardedBucketEntryExpanded)], MigrationBucketMode.Variant, 52, useFactorySettings);
        var expectedNext = ShardedExpected.GenerateVariant(
            provider, options, 52, root.Migrations, root.Snapshots, false, [typeof(ShardedBucketEntryExpanded)])!.Value;
        var next = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        next.Exit.Should().Be(0, next.Stderr);
        next.Stdout.Should().Contain("Generated version 2");
        var sql2 = root.Sql("00002_migration.sql");
        var snapshot2 = root.Snapshot("00002_migration.snapshot.json");
        File.Exists(sql2).Should().BeTrue();
        File.Exists(snapshot2).Should().BeTrue();
        File.ReadAllText(sql2).Should().Be(expectedNext.Sql);
        File.ReadAllText(snapshot2).Should().Be(expectedNext.Snapshot);
        File.ReadAllText(sql2).Should().Contain("note").And.Contain(ShardedTestSupport.BucketSqlTarget(provider, 52));
        File.ReadAllText(snapshot2).Should().Contain("\"Name\":\"note\"").And.Contain(ShardedTestSupport.BucketSnapshotToken(provider, 52));
        Convert.ToHexString(File.ReadAllBytes(sqlPath)).Should().Be(initialTree[sqlPath]);
        Convert.ToHexString(File.ReadAllBytes(snapshotPath)).Should().Be(initialTree[snapshotPath]);

        var expandedTree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);
        var unchangedAgain = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        unchangedAgain.Exit.Should().Be(0, unchangedAgain.Stderr);
        unchangedAgain.Stdout.Should().Contain("No schema changes");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(expandedTree);
    }

    private static void RunSharedInitialScenario(
        ShardedTempRoot root, MigrationProviderKind provider, BucketPlacementMode placement, bool useFactorySettings)
    {
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        Configure(root, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52, useFactorySettings);
        var options = ShardedTestSupport.BuildOptions(provider, placement);
        var expectedInitial = ShardedExpected.GenerateBucketInitial(
            provider, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;

        var initial = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        initial.Exit.Should().Be(0, initial.Stderr);
        initial.Stdout.Should().Contain("Generated version 1");
        var sqlPath = root.Sql("00001_initial.sql");
        var snapshotPath = root.Snapshot("00001_initial.snapshot.json");
        File.Exists(sqlPath).Should().BeTrue();
        File.Exists(snapshotPath).Should().BeTrue();
        File.ReadAllText(sqlPath).Should().Be(expectedInitial.Sql);
        File.ReadAllText(snapshotPath).Should().Be(expectedInitial.Snapshot);
        File.ReadAllText(sqlPath).Should().Contain("-- +goose envsub on").And.Contain(ShardedTestSupport.BucketTemplateToken(provider));
        File.ReadAllText(snapshotPath).Should().Contain(ShardedTestSupport.BucketTemplateToken(provider))
            .And.NotContain(ShardedTestSupport.ConcreteBucketToken(provider, 52))
            .And.Contain(ShardedTestSupport.ProviderSnapshotTag(provider));
        var tree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);

        var unchanged = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        unchanged.Exit.Should().Be(0, unchanged.Stderr);
        unchanged.Stdout.Should().Contain("No schema changes");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);

        Configure(root, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 53, useFactorySettings);
        var otherBucket = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 53, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        otherBucket.Exit.Should().Be(0, otherBucket.Stderr);
        otherBucket.Stdout.Should().Contain("No schema changes");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);

        Configure(root, provider, placement, [typeof(ShardedBucketEntryExpanded)], MigrationBucketMode.SharedInitial, 52, useFactorySettings);
        var refused = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, [], includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        refused.Exit.Should().Be(1);
        refused.Stdout.Should().BeEmpty();
        refused.Stderr.Should().Contain("only an unchanged Initial snapshot");
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots).Should().Equal(tree);
    }

    private static void RunMixedUpgradeScenario(
        ShardedTempRoot root, MigrationProviderKind provider, BucketPlacementMode placement, bool useFactorySettings)
    {
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        var options = ShardedTestSupport.BuildOptions(provider, placement);
        var initial = ShardedExpected.GenerateBucketInitial(
            provider, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;
        File.WriteAllText(root.Sql("00001_initial.sql"), initial.Sql);
        File.WriteAllText(root.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);
        var initialTree = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots);

        var expected = ShardedExpected.GenerateMixed(
            provider, options, 52, 1, root.Snapshot("00001_initial.snapshot.json"),
            typeof(ShardedCategory), typeof(ShardedMixedEntry));
        expected.Version.Should().Be(2);

        Configure(root, provider, placement, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52,
            useFactorySettings, globalMigrationDirectory: root.Globals);
        var run = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            useFactorySettings ? [] : ["--global-migration-directory", root.Globals],
            includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        run.Exit.Should().Be(0, run.Stderr);
        run.Stdout.Should().Contain("Generated version 2");
        var globalPath = root.Global("00002_mixed.sql");
        var bucketPath = root.Sql("00002_mixed.sql");
        var snapshotPath = root.Snapshot("00002_mixed.snapshot.json");
        File.Exists(globalPath).Should().BeTrue();
        File.Exists(bucketPath).Should().BeTrue();
        File.Exists(snapshotPath).Should().BeTrue();
        File.ReadAllText(globalPath).Should().Be(expected.GlobalSql);
        File.ReadAllText(bucketPath).Should().Be(expected.BucketSql);
        File.ReadAllText(snapshotPath).Should().Be(expected.Snapshot);
        File.ReadAllText(globalPath).Should().Contain("ledger_categories");
        File.ReadAllText(bucketPath).Should().Contain("-- +goose envsub on")
            .And.Contain(ShardedTestSupport.BucketTemplateToken(provider))
            .And.Contain("external_ref");
        File.ReadAllText(snapshotPath).Should().Contain("ledger_categories")
            .And.Contain(ShardedTestSupport.BucketTemplateToken(provider))
            .And.Contain("external_ref")
            .And.Contain(ShardedTestSupport.ProviderSnapshotTag(provider));
        Convert.ToHexString(File.ReadAllBytes(root.Sql("00001_initial.sql"))).Should().Be(initialTree[root.Sql("00001_initial.sql")]);
        Convert.ToHexString(File.ReadAllBytes(root.Snapshot("00001_initial.snapshot.json"))).Should().Be(initialTree[root.Snapshot("00001_initial.snapshot.json")]);

        var beforeRepeat = ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals);
        var repeat = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            useFactorySettings ? [] : ["--global-migration-directory", root.Globals],
            includeModeFlag: !useFactorySettings, includeBucketFlag: !useFactorySettings);
        repeat.Exit.Should().Be(0, repeat.Stderr);
        repeat.Stdout.Should().Contain("No schema changes");
        repeat.Stderr.Should().BeEmpty();
        ShardedTestSupport.CaptureTree(root.Migrations, root.Snapshots, root.Globals).Should().Equal(beforeRepeat);
    }

    private static void Configure(
        ShardedTempRoot root,
        MigrationProviderKind provider,
        BucketPlacementMode placement,
        Type[] models,
        MigrationBucketMode? bucketMode,
        int? bucketId,
        bool useFactorySettings,
        string? globalMigrationDirectory = null,
        string? shardConnection = null)
    {
        ShardedTestFactory.Configure(
            provider,
            root.Migrations,
            root.Snapshots,
            useFactorySettings ? globalMigrationDirectory : null,
            models,
            useFactorySettings ? bucketMode : null,
            useFactorySettings ? bucketId : null,
            placement,
            removeObjects: false,
            useSharding: true,
            shardConnection: shardConnection);
    }
}

public sealed class ShardedTestFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;
    public static string SnapshotDirectory { get; set; } = string.Empty;
    public static string? GlobalMigrationDirectory { get; set; }
    public static Type[] Models { get; set; } = [typeof(ShardedBucketEntry)];
    public static MigrationProviderKind Provider { get; set; } = MigrationProviderKind.Sqlite;
    public static MigrationBucketMode? BucketMode { get; set; }
    public static int? BucketId { get; set; }
    public static BucketPlacementMode PlacementMode { get; set; } = BucketPlacementMode.TableSuffix;
    public static bool RemoveObjects { get; set; }
    public static bool UseSharding { get; set; } = true;
    public static string ShardConnectionString { get; set; } = "Host=west.invalid;Database=unused";

    public static void Configure(
        MigrationProviderKind provider,
        string migrationDirectory,
        string snapshotDirectory,
        string? globalMigrationDirectory,
        Type[] models,
        MigrationBucketMode? bucketMode = null,
        int? bucketId = null,
        BucketPlacementMode? placementMode = null,
        bool removeObjects = false,
        bool useSharding = true,
        string? shardConnection = null)
    {
        Provider = provider;
        MigrationDirectory = migrationDirectory;
        SnapshotDirectory = snapshotDirectory;
        GlobalMigrationDirectory = globalMigrationDirectory;
        Models = models;
        BucketMode = bucketMode;
        BucketId = bucketId;
        PlacementMode = placementMode ?? ShardedTestSupport.DefaultPlacement(provider);
        RemoveObjects = removeObjects;
        UseSharding = useSharding;
        ShardConnectionString = shardConnection ?? "Host=west.invalid;Database=unused";
    }

    public MigrationDesignTime CreateMigrationDesignTime()
    {
        var options = ShardedTestSupport.BuildOptions(Provider, PlacementMode, ShardConnectionString, UseSharding);
        var settings = new MigrationToolSettings(Provider, MigrationDirectory, SnapshotDirectory, RemoveObjects)
        {
            Bucket = BucketMode is { } mode && BucketId is { } id
                ? new MigrationBucketSettings(mode, id, mode == MigrationBucketMode.MixedUpgrade ? GlobalMigrationDirectory : null)
                : null,
        };
        return new MigrationDesignTime(options, Models, settings);
    }
}

internal sealed class ShardedTempRoot : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nextorm-sharded-");

    public string Root => _root.FullName;
    public string Migrations => Path.Combine(Root, "migrations");
    public string Snapshots => Path.Combine(Root, "snapshots");
    public string Globals => Path.Combine(Root, "globals");
    public string Sql(string name) => Path.Combine(Migrations, name);
    public string Snapshot(string name) => Path.Combine(Snapshots, name);
    public string Global(string name) => Path.Combine(Globals, name);

    public void Dispose()
    {
        try { _root.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

internal static class ShardedTestSupport
{
    internal static (int Exit, string Stdout, string Stderr) RunSharded(
        MigrationBucketMode mode, int bucketId, string[] extraArgs,
        bool includeModeFlag = true, bool includeBucketFlag = true)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var args = new List<string>
        {
            "--assembly", typeof(ShardedTestFactory).Assembly.Location,
            "--factory", typeof(ShardedTestFactory).FullName!,
        };
        if (includeBucketFlag)
        {
            args.Add("--bucket");
            args.Add(bucketId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (includeModeFlag)
        {
            args.Add("--bucket-mode");
            args.Add(ModeToken(mode));
        }
        args.AddRange(extraArgs);
        var exit = MigrationToolRunner.Run(args.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    internal static (int Exit, string Stdout, string Stderr) RunRaw(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var full = new List<string>
        {
            "--assembly", typeof(ShardedTestFactory).Assembly.Location,
            "--factory", typeof(ShardedTestFactory).FullName!,
        };
        full.AddRange(args);
        var exit = MigrationToolRunner.Run(full.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    internal static string ModeToken(MigrationBucketMode mode) => mode switch
    {
        MigrationBucketMode.Variant => "variant",
        MigrationBucketMode.SharedInitial => "shared-initial",
        MigrationBucketMode.MixedUpgrade => "mixed-upgrade",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    internal static BucketPlacementMode DefaultPlacement(MigrationProviderKind provider) =>
        provider == MigrationProviderKind.Sqlite ? BucketPlacementMode.TableSuffix : BucketPlacementMode.SchemaPerBucket;

    internal static DataContextBuilder BuildOptions(
        MigrationProviderKind provider,
        BucketPlacementMode placement,
        string shardConnection = "Host=west.invalid;Database=unused",
        bool useSharding = true)
    {
        var options = new DataContextBuilder();
        options = provider switch
        {
            MigrationProviderKind.Sqlite => options.UseSqlite(),
            MigrationProviderKind.Postgres => options.UsePostgres(),
            MigrationProviderKind.SqlServer => options.UseSqlServer(),
            MigrationProviderKind.MySql => options.UseMySql(),
            MigrationProviderKind.MariaDb => options.UseMariaDb(),
            MigrationProviderKind.ClickHouse => options.UseClickHouse(),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
        if (useSharding)
        {
            var topology = new ShardTopology(128, placement);
            topology.AddShard("west", shardConnection);
            options = options.UseSharding(topology);
        }
        return options;
    }

    internal static Dictionary<string, string> CaptureTree(params string[] directories)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var directory in directories)
        {
            if (!Directory.Exists(directory))
                continue;
            foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                result[file] = Convert.ToHexString(File.ReadAllBytes(file));
        }
        return result;
    }

    internal static string BucketSqlTarget(MigrationProviderKind provider, int bucketId) => provider switch
    {
        MigrationProviderKind.Sqlite => $"\"main\".\"ledger_entries_{bucketId}\"",
        MigrationProviderKind.Postgres => $"\"bucket_{bucketId}\".\"ledger_entries\"",
        MigrationProviderKind.SqlServer => $"[bucket_{bucketId}].[ledger_entries]",
        MigrationProviderKind.MySql or MigrationProviderKind.MariaDb or MigrationProviderKind.ClickHouse =>
            $"`bucket_{bucketId}`.`ledger_entries`",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    internal static string BucketSnapshotToken(MigrationProviderKind provider, int bucketId) => provider switch
    {
        MigrationProviderKind.Sqlite => $"\"Table\":\"ledger_entries_{bucketId}\"",
        _ => $"\"Schema\":\"bucket_{bucketId}\"",
    };

    internal static string ConcreteBucketToken(MigrationProviderKind provider, int bucketId) => provider switch
    {
        MigrationProviderKind.Sqlite => $"ledger_entries_{bucketId}",
        _ => $"bucket_{bucketId}",
    };

    internal static string BucketTemplateToken(MigrationProviderKind provider) => provider switch
    {
        MigrationProviderKind.Sqlite => "ledger_entries_${BUCKET}",
        _ => "bucket_${BUCKET}",
    };

    internal static string ProviderSnapshotTag(MigrationProviderKind provider) => provider switch
    {
        MigrationProviderKind.Sqlite => "\"Tables\":[",
        MigrationProviderKind.Postgres => "\"Provider\":\"postgresql\"",
        MigrationProviderKind.SqlServer => "\"Provider\":\"sqlserver\"",
        MigrationProviderKind.MySql => "\"Provider\":\"mysql\"",
        MigrationProviderKind.MariaDb => "\"Provider\":\"mariadb\"",
        MigrationProviderKind.ClickHouse => "\"Provider\":\"clickhouse\"",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };
}

internal static class ShardedExpected
{
    internal static (long Version, string Sql, string Snapshot)? GenerateVariant(
        MigrationProviderKind provider, DataContextBuilder options, int bucketId,
        string migrationDirectory, string snapshotDirectory, bool removeObjects, Type[] models)
    {
        var variant = new MappingVariant(bucketId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateForVariant(options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

    internal static (long Version, string Sql, string Snapshot)? GenerateBucketInitial(
        MigrationProviderKind provider, DataContextBuilder options, int bucketId,
        string migrationDirectory, string snapshotDirectory, Type model) => provider switch
    {
        MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateBucketInitial(options, bucketId, migrationDirectory, snapshotDirectory, model),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    internal static (long Version, string GlobalSql, string BucketSql, string Snapshot) GenerateMixed(
        MigrationProviderKind provider, DataContextBuilder options, int bucketId, long previousVersion,
        string previousSnapshotPath, Type globalModel, Type bucketModel) => provider switch
    {
        MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateMixedBucketUpgrade(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };

    internal static (string FileName, string Snapshot) GenerateSnapshotOnlyForVariant(
        MigrationProviderKind provider, DataContextBuilder options, int bucketId,
        string migrationDirectory, string snapshotDirectory, Type[] models)
    {
        var variant = new MappingVariant(bucketId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateSnapshotOnlyForVariant(options, variant, migrationDirectory, snapshotDirectory, models),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
    }

}

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class ShardedBucketEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";
}

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class ShardedBucketEntryExpanded
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("note")]
    public string? Note { get; set; }
}

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class ShardedBucketEntryLater
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("note")]
    public string? Note { get; set; }

    [Column("remark")]
    public string? Remark { get; set; }
}

[Table("ledger_categories")]
public sealed class ShardedCategory
{
    [Key]
    [Column("category_id")]
    public int Id { get; set; }
}

[Table("ledger_categories")]
public sealed class ShardedCategoryLater
{
    [Key]
    [Column("category_id")]
    public int Id { get; set; }

    [Column("title")]
    public string? Title { get; set; }
}

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class ShardedMixedEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("external_ref")]
    public string? ExternalRef { get; set; }
}

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class ShardedMixedEntryLater
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("external_ref")]
    public string? ExternalRef { get; set; }

    [Column("memo")]
    public string? Memo { get; set; }
}
