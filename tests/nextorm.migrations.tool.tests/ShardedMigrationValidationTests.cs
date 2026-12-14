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
public sealed class ShardedMigrationValidationTests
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

    public static TheoryData<MigrationProviderKind> Providers => new(AllProviders);

    [Fact]
    public void Invalid_or_missing_bucket_ids_and_modes_are_rejected_without_artifacts()
    {
        using var root = new ShardedTempRoot();
        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], bucketMode: null, bucketId: null);

        var cases = new (string[] Args, string Expected)[]
        {
            (["--bucket"], "--bucket requires a nonnegative 32-bit integer bucket ID."),
            (["--bucket", "abc"], "--bucket requires a nonnegative 32-bit integer bucket ID."),
            (["--bucket", "-1"], "--bucket requires a nonnegative 32-bit integer bucket ID."),
            (["--bucket", "2147483648"], "--bucket requires a nonnegative 32-bit integer bucket ID."),
            (["--bucket-mode"], "--bucket-mode requires one of: variant, shared-initial, mixed-upgrade."),
            (["--bucket-mode", "bogus", "--bucket", "52"], "--bucket-mode requires one of: variant, shared-initial, mixed-upgrade."),
            (["--bucket-mode", "shared-initial"], "requires a bucket ID"),
            (["--bucket-mode", "mixed-upgrade"], "requires a bucket ID"),
            (["--global-migration-directory"], "--global-migration-directory requires a non-empty directory path."),
            (["--global-migration-directory", " "], "--global-migration-directory requires a non-empty directory path."),
            (["--global-migration-directory", root.Globals], "--global-migration-directory is valid only with mixed-upgrade mode"),
            (["--bucket", "128", "--bucket-mode", "variant"], "outside [0, 128)"),
        };

        foreach (var (args, expected) in cases)
        {
            var run = ShardedTestSupport.RunRaw(args);
            run.Exit.Should().Be(1, $"args: {string.Join(' ', args)}");
            run.Stdout.Should().BeEmpty($"args: {string.Join(' ', args)}");
            run.Stderr.Should().Contain(expected, $"args: {string.Join(' ', args)}");
            AssertUntouched(root);
        }

        FluentActions.Invoking(() => new MigrationBucketSettings(MigrationBucketMode.Variant, -1))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("bucketId");
        FluentActions.Invoking(() => new MigrationBucketSettings((MigrationBucketMode)99, 0))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("mode");
        FluentActions.Invoking(() => new MigrationBucketSettings(MigrationBucketMode.MixedUpgrade, 52))
            .Should().Throw<ArgumentException>().WithParameterName("globalMigrationDirectory");
        FluentActions.Invoking(() => new MigrationBucketSettings(MigrationBucketMode.Variant, 52, "globals"))
            .Should().Throw<ArgumentException>().WithParameterName("globalMigrationDirectory");
    }

    [Fact]
    public void Settings_conflicts_and_incompatible_modes_are_rejected_without_artifacts()
    {
        using var root = new ShardedTempRoot();
        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], bucketMode: null, bucketId: null);

        var mixedMissingGlobal = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52, []);
        mixedMissingGlobal.Exit.Should().Be(1);
        mixedMissingGlobal.Stderr.Should().Contain("global migration directory");
        AssertUntouched(root);

        var globalWithVariant = ShardedTestSupport.RunRaw(
            "--bucket", "52", "--bucket-mode", "variant", "--global-migration-directory", root.Globals);
        globalWithVariant.Exit.Should().Be(1);
        globalWithVariant.Stderr.Should().Contain("only with mixed-upgrade mode");
        AssertUntouched(root);

        var snapshotShared = ShardedTestSupport.RunSharded(
            MigrationBucketMode.SharedInitial, 52, ["--snapshot-only"]);
        snapshotShared.Exit.Should().Be(1);
        snapshotShared.Stderr.Should().Contain("--snapshot-only is not supported in shared bucket Initial mode");
        AssertUntouched(root);

        var snapshotMixed = ShardedTestSupport.RunSharded(
            MigrationBucketMode.MixedUpgrade, 52, ["--snapshot-only", "--global-migration-directory", root.Globals]);
        snapshotMixed.Exit.Should().Be(1);
        snapshotMixed.Stderr.Should().Contain("--snapshot-only is not supported in mixed bucket upgrade mode");
        AssertUntouched(root);

        var bothShared = ShardedTestSupport.RunSharded(
            MigrationBucketMode.SharedInitial, 52, ["--snapshot-only", "--dry-run"]);
        bothShared.Exit.Should().Be(1);
        bothShared.Stderr.Should().Contain("--snapshot-only cannot be combined with --dry-run in shared bucket Initial mode")
            .And.Contain("no snapshot was written");
        AssertUntouched(root);

        var bothMixed = ShardedTestSupport.RunSharded(
            MigrationBucketMode.MixedUpgrade, 52, ["--snapshot-only", "--dry-run", "--global-migration-directory", root.Globals]);
        bothMixed.Exit.Should().Be(1);
        bothMixed.Stderr.Should().Contain("--snapshot-only cannot be combined with --dry-run in mixed bucket upgrade mode");
        AssertUntouched(root);

        var versionSnapshot = ShardedTestSupport.RunSharded(
            MigrationBucketMode.Variant, 52, ["--snapshot-only", "--version", "2"]);
        versionSnapshot.Exit.Should().Be(1);
        versionSnapshot.Stderr.Should().Contain("--version is supported only with ordinary --snapshot-only mode");
        AssertUntouched(root);

        var versionFull = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, ["--version", "2"]);
        versionFull.Exit.Should().Be(1);
        versionFull.Stderr.Should().Contain("--version can be used only with --snapshot-only.");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52);
        var bucketConflict = ShardedTestSupport.RunRaw("--bucket", "53");
        bucketConflict.Exit.Should().Be(1);
        bucketConflict.Stderr.Should().Contain("Conflicting sharded settings");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52);
        var modeConflict = ShardedTestSupport.RunRaw("--bucket", "52", "--bucket-mode", "shared-initial");
        modeConflict.Exit.Should().Be(1);
        modeConflict.Stderr.Should().Contain("Conflicting sharded settings");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52,
            globalMigrationDirectory: Path.Combine(root.Root, "globals-a"));
        var globalConflict = ShardedTestSupport.RunRaw(
            "--bucket", "52", "--bucket-mode", "mixed-upgrade", "--global-migration-directory", root.Globals);
        globalConflict.Exit.Should().Be(1);
        globalConflict.Stderr.Should().Contain("Conflicting sharded settings");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52, removeObjects: true);
        var removeShared = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        removeShared.Exit.Should().Be(1);
        removeShared.Stderr.Should().Contain("RemoveObjects is not supported with shared bucket Initial mode");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52,
            globalMigrationDirectory: root.Globals, removeObjects: true);
        var removeMixed = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52, []);
        removeMixed.Exit.Should().Be(1);
        removeMixed.Stderr.Should().Contain("RemoveObjects is not supported with mixed bucket upgrade mode");
        AssertUntouched(root);

        ConfigureSqlite(root, [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52,
            globalMigrationDirectory: null);
        var factoryMissingGlobal = ShardedTestSupport.RunRaw();
        factoryMissingGlobal.Exit.Should().Be(1);
        factoryMissingGlobal.Stderr.Should().Contain("global migration directory is required");
        AssertUntouched(root);
    }

    [Fact]
    public void Unsupported_sqlite_placement_is_refused_for_all_sharded_modes_without_artifacts()
    {
        using var root = new ShardedTempRoot();
        ShardedTestFactory.Configure(MigrationProviderKind.Sqlite, root.Migrations, root.Snapshots, null,
            [typeof(ShardedBucketEntry)], null, null, BucketPlacementMode.SchemaPerBucket);
        var initial = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        initial.Exit.Should().Be(1);
        initial.Stderr.Should().Contain("TableSuffix");
        AssertUntouched(root);

        ShardedTestFactory.Configure(MigrationProviderKind.Sqlite, root.Migrations, root.Snapshots, null,
            [typeof(ShardedBucketEntry)], null, null, BucketPlacementMode.SchemaPerBucket);
        var variant = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, []);
        variant.Exit.Should().Be(1);
        variant.Stderr.Should().Contain("ordinary mapped table in main");
        AssertUntouched(root);

        using var mixedRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(mixedRoot);
        var tree = ShardedTestSupport.CaptureTree(mixedRoot.Migrations, mixedRoot.Snapshots);
        ShardedTestFactory.Configure(MigrationProviderKind.Sqlite, mixedRoot.Migrations, mixedRoot.Snapshots, mixedRoot.Globals,
            [typeof(ShardedCategory), typeof(ShardedMixedEntry)], MigrationBucketMode.MixedUpgrade, 52,
            BucketPlacementMode.SchemaPerBucket);
        var mixed = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52, []);
        mixed.Exit.Should().Be(1);
        mixed.Stderr.Should().Contain("TableSuffix");
        ShardedTestSupport.CaptureTree(mixedRoot.Migrations, mixedRoot.Snapshots).Should().Equal(tree);
        Directory.Exists(mixedRoot.Globals).Should().BeFalse();
    }

    [Fact]
    public void Model_selection_and_mixed_mapping_conflicts_are_rejected_without_artifacts()
    {
        using var root = new ShardedTempRoot();
        ConfigureSqlite(root, [typeof(ShardedBucketEntry), typeof(ShardedCategory)], MigrationBucketMode.SharedInitial, 52);
        var sharedModels = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        sharedModels.Exit.Should().Be(1);
        sharedModels.Stderr.Should().Contain("requires exactly one bucket-local model");
        AssertUntouched(root);

        ConfigureCli(root, [typeof(ShardedCategory)]);
        var mixedOne = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        mixedOne.Exit.Should().Be(1);
        mixedOne.Stderr.Should().Contain("requires exactly two models");
        AssertUntouched(root);

        ConfigureCli(root, [typeof(ShardedCategory), typeof(ShardedMixedEntry), typeof(ShardedBucketEntry)]);
        var mixedThree = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", root.Globals]);
        mixedThree.Exit.Should().Be(1);
        mixedThree.Stderr.Should().Contain("requires exactly two models");
        AssertUntouched(root);

        using var swappedRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(swappedRoot);
        var swappedTree = ShardedTestSupport.CaptureTree(swappedRoot.Migrations, swappedRoot.Snapshots);
        ConfigureCli(swappedRoot, [typeof(ShardedMixedEntry), typeof(ShardedCategory)]);
        var swapped = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", swappedRoot.Globals]);
        swapped.Exit.Should().Be(1);
        swapped.Stderr.Should().Contain("sharded model 'ShardedMixedEntry'").And.Contain("explicit bucket variant");
        ShardedTestSupport.CaptureTree(swappedRoot.Migrations, swappedRoot.Snapshots).Should().Equal(swappedTree);
        Directory.Exists(swappedRoot.Globals).Should().BeFalse();

        using var oneScopeRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(oneScopeRoot);
        var oneScopeTree = ShardedTestSupport.CaptureTree(oneScopeRoot.Migrations, oneScopeRoot.Snapshots);
        ConfigureCli(oneScopeRoot, [typeof(ShardedCategory), typeof(ShardedBucketEntry)]);
        var oneScope = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", oneScopeRoot.Globals]);
        oneScope.Exit.Should().Be(1);
        oneScope.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(oneScopeRoot.Migrations, oneScopeRoot.Snapshots).Should().Equal(oneScopeTree);
        Directory.Exists(oneScopeRoot.Globals).Should().BeFalse();

        ConfigureCli(oneScopeRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var fullMixed = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", oneScopeRoot.Globals]);
        fullMixed.Exit.Should().Be(0, fullMixed.Stderr);
        fullMixed.Stdout.Should().Contain("Generated version 2");
        var mixedTree = ShardedTestSupport.CaptureTree(oneScopeRoot.Migrations, oneScopeRoot.Snapshots, oneScopeRoot.Globals);
        ConfigureCli(oneScopeRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntryLater)]);
        var bucketOnlyFull = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", oneScopeRoot.Globals]);
        bucketOnlyFull.Exit.Should().Be(1);
        bucketOnlyFull.Stdout.Should().BeEmpty();
        bucketOnlyFull.Stderr.Should().Contain("changes in both");
        ShardedTestSupport.CaptureTree(oneScopeRoot.Migrations, oneScopeRoot.Snapshots, oneScopeRoot.Globals).Should().Equal(mixedTree);
        Directory.GetFiles(oneScopeRoot.Migrations).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.sql", "00002_mixed.sql");
        Directory.GetFiles(oneScopeRoot.Snapshots).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.snapshot.json", "00002_mixed.snapshot.json");
        Directory.GetFiles(oneScopeRoot.Globals).Select(Path.GetFileName).Order().Should().Equal("00002_mixed.sql");
    }

    [Fact]
    public void History_mismatch_is_rejected_without_partial_artifacts()
    {
        using var missingRoot = new ShardedTempRoot();
        ConfigureCli(missingRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var missing = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", missingRoot.Globals]);
        missing.Exit.Should().Be(1);
        missing.Stderr.Should().Contain("requires existing shared history");
        AssertUntouched(missingRoot);

        using var emptyRoot = new ShardedTempRoot();
        Directory.CreateDirectory(emptyRoot.Migrations);
        ConfigureCli(emptyRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var empty = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", emptyRoot.Globals]);
        empty.Exit.Should().Be(1);
        empty.Stderr.Should().Contain("requires existing shared history");
        Directory.Exists(emptyRoot.Snapshots).Should().BeFalse();
        Directory.Exists(emptyRoot.Globals).Should().BeFalse();
        Directory.GetFiles(emptyRoot.Migrations).Should().BeEmpty();

        using var gapRoot = new ShardedTempRoot();
        Directory.CreateDirectory(gapRoot.Migrations);
        Directory.CreateDirectory(gapRoot.Snapshots);
        File.WriteAllText(gapRoot.Sql("00001_initial.sql"), "-- +goose Up\n");
        var gapTree = ShardedTestSupport.CaptureTree(gapRoot.Migrations, gapRoot.Snapshots);
        ConfigureCli(gapRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var gap = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", gapRoot.Globals]);
        gap.Exit.Should().Be(1);
        gap.Stderr.Should().Contain("History mismatch").And.Contain("00001_initial");
        ShardedTestSupport.CaptureTree(gapRoot.Migrations, gapRoot.Snapshots).Should().Equal(gapTree);
        Directory.Exists(gapRoot.Globals).Should().BeFalse();

        using var invalidRoot = new ShardedTempRoot();
        Directory.CreateDirectory(invalidRoot.Migrations);
        Directory.CreateDirectory(invalidRoot.Snapshots);
        File.WriteAllText(invalidRoot.Sql("bad.sql"), "-- +goose Up\n");
        var invalidTree = ShardedTestSupport.CaptureTree(invalidRoot.Migrations, invalidRoot.Snapshots);
        ConfigureCli(invalidRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var invalid = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", invalidRoot.Globals]);
        invalid.Exit.Should().Be(1);
        invalid.Stderr.Should().Contain("Invalid or duplicate goose migration version");
        ShardedTestSupport.CaptureTree(invalidRoot.Migrations, invalidRoot.Snapshots).Should().Equal(invalidTree);

        using var duplicateRoot = new ShardedTempRoot();
        Directory.CreateDirectory(duplicateRoot.Migrations);
        Directory.CreateDirectory(duplicateRoot.Snapshots);
        File.WriteAllText(duplicateRoot.Sql("00001_a.sql"), "-- +goose Up\n");
        File.WriteAllText(duplicateRoot.Sql("1_b.sql"), "-- +goose Up\n");
        var duplicateTree = ShardedTestSupport.CaptureTree(duplicateRoot.Migrations, duplicateRoot.Snapshots);
        ConfigureCli(duplicateRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var duplicate = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", duplicateRoot.Globals]);
        duplicate.Exit.Should().Be(1);
        duplicate.Stderr.Should().Contain("Invalid or duplicate goose migration version");
        ShardedTestSupport.CaptureTree(duplicateRoot.Migrations, duplicateRoot.Snapshots).Should().Equal(duplicateTree);

        using var orphanRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(orphanRoot);
        File.WriteAllText(orphanRoot.Snapshot("00009_orphan.snapshot.json"), "{}");
        var orphanTree = ShardedTestSupport.CaptureTree(orphanRoot.Migrations, orphanRoot.Snapshots);
        ConfigureCli(orphanRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var orphan = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", orphanRoot.Globals]);
        orphan.Exit.Should().Be(1);
        orphan.Stderr.Should().Contain("Snapshot has no unique matching SQL migration");
        ShardedTestSupport.CaptureTree(orphanRoot.Migrations, orphanRoot.Snapshots).Should().Equal(orphanTree);

        using var baselineRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(baselineRoot);
        File.WriteAllText(baselineRoot.Snapshot("00000_baseline.snapshot.json"), "{}");
        var baselineTree = ShardedTestSupport.CaptureTree(baselineRoot.Migrations, baselineRoot.Snapshots);
        ConfigureCli(baselineRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var baseline = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", baselineRoot.Globals]);
        baseline.Exit.Should().Be(1);
        baseline.Stderr.Should().Contain("baseline snapshot");
        ShardedTestSupport.CaptureTree(baselineRoot.Migrations, baselineRoot.Snapshots).Should().Equal(baselineTree);

        using var sharedBaselineRoot = new ShardedTempRoot();
        Directory.CreateDirectory(sharedBaselineRoot.Snapshots);
        File.WriteAllText(sharedBaselineRoot.Snapshot("00000_baseline.snapshot.json"), "{}");
        var sharedBaselineTree = ShardedTestSupport.CaptureTree(sharedBaselineRoot.Snapshots);
        ConfigureSqlite(sharedBaselineRoot, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52);
        var sharedBaseline = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        sharedBaseline.Exit.Should().Be(1);
        sharedBaseline.Stderr.Should().Contain("baseline snapshot");
        ShardedTestSupport.CaptureTree(sharedBaselineRoot.Snapshots).Should().Equal(sharedBaselineTree);
        Directory.Exists(sharedBaselineRoot.Migrations).Should().BeFalse();
    }

    [Fact]
    public void Existing_targets_fail_without_partial_artifacts_or_overwrite()
    {
        using var variantRoot = new ShardedTempRoot();
        Directory.CreateDirectory(variantRoot.Snapshots);
        var sentinel = variantRoot.Snapshot("00001_initial.snapshot.json");
        File.WriteAllText(sentinel, "sentinel-snapshot");
        ConfigureSqlite(variantRoot, [typeof(ShardedBucketEntry)], MigrationBucketMode.Variant, 52);
        var variant = ShardedTestSupport.RunSharded(MigrationBucketMode.Variant, 52, []);
        variant.Exit.Should().Be(1);
        variant.Stderr.Should().Contain("Snapshot has no unique matching SQL migration");
        File.ReadAllText(sentinel).Should().Be("sentinel-snapshot");
        File.Exists(variantRoot.Sql("00001_initial.sql")).Should().BeFalse();
        ShardedTestSupport.CaptureTree(variantRoot.Migrations, variantRoot.Snapshots).Keys
            .Should().Equal(sentinel);

        using var sharedRoot = new ShardedTempRoot();
        Directory.CreateDirectory(sharedRoot.Snapshots);
        var sharedSentinel = sharedRoot.Snapshot("00001_initial.snapshot.json");
        File.WriteAllText(sharedSentinel, "sentinel-snapshot");
        ConfigureSqlite(sharedRoot, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52);
        var shared = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
        shared.Exit.Should().Be(1);
        shared.Stderr.Should().Contain("Snapshot has no unique matching SQL migration");
        File.ReadAllText(sharedSentinel).Should().Be("sentinel-snapshot");
        File.Exists(sharedRoot.Sql("00001_initial.sql")).Should().BeFalse();
        ShardedTestSupport.CaptureTree(sharedRoot.Migrations, sharedRoot.Snapshots).Keys
            .Should().Equal(sharedSentinel);

        using var mixedGlobalRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(mixedGlobalRoot);
        Directory.CreateDirectory(mixedGlobalRoot.Globals);
        var globalSentinel = mixedGlobalRoot.Global("00002_mixed.sql");
        File.WriteAllText(globalSentinel, "sentinel-global");
        var mixedTreeBefore = ShardedTestSupport.CaptureTree(mixedGlobalRoot.Migrations, mixedGlobalRoot.Snapshots);
        ConfigureCli(mixedGlobalRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var mixedGlobal = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", mixedGlobalRoot.Globals]);
        mixedGlobal.Exit.Should().Be(1);
        mixedGlobal.Stderr.Should().Contain("Target artifact already exists");
        File.ReadAllText(globalSentinel).Should().Be("sentinel-global");
        File.Exists(mixedGlobalRoot.Sql("00002_mixed.sql")).Should().BeFalse();
        File.Exists(mixedGlobalRoot.Snapshot("00002_mixed.snapshot.json")).Should().BeFalse();
        ShardedTestSupport.CaptureTree(mixedGlobalRoot.Migrations, mixedGlobalRoot.Snapshots).Should().Equal(mixedTreeBefore);

        using var mixedSnapshotRoot = new ShardedTempRoot();
        WriteSqliteInitialHistory(mixedSnapshotRoot);
        var snapshotSentinel = mixedSnapshotRoot.Snapshot("00002_mixed.snapshot.json");
        File.WriteAllText(snapshotSentinel, "sentinel-snapshot");
        var mixedSnapshotTree = ShardedTestSupport.CaptureTree(mixedSnapshotRoot.Migrations, mixedSnapshotRoot.Snapshots);
        ConfigureCli(mixedSnapshotRoot, [typeof(ShardedCategory), typeof(ShardedMixedEntry)]);
        var mixedSnapshot = ShardedTestSupport.RunSharded(MigrationBucketMode.MixedUpgrade, 52,
            ["--global-migration-directory", mixedSnapshotRoot.Globals]);
        mixedSnapshot.Exit.Should().Be(1);
        mixedSnapshot.Stderr.Should().Contain("Snapshot has no unique matching SQL migration");
        File.ReadAllText(snapshotSentinel).Should().Be("sentinel-snapshot");
        File.Exists(mixedSnapshotRoot.Global("00002_mixed.sql")).Should().BeFalse();
        Directory.Exists(mixedSnapshotRoot.Globals).Should().BeFalse("refusal must not create the global output directory");
        File.Exists(mixedSnapshotRoot.Sql("00002_mixed.sql")).Should().BeFalse();
        ShardedTestSupport.CaptureTree(mixedSnapshotRoot.Migrations, mixedSnapshotRoot.Snapshots).Should().Equal(mixedSnapshotTree);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void Snapshot_only_and_combined_flags_are_refused_for_shared_initial_and_mixed_upgrade(
        MigrationProviderKind provider)
    {
        var placement = ShardedTestSupport.DefaultPlacement(provider);
        using var sharedRoot = new ShardedTempRoot();
        Configure(sharedRoot, provider, placement, [typeof(ShardedBucketEntry)], MigrationBucketMode.SharedInitial, 52);
        var shared = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, ["--snapshot-only"]);
        shared.Exit.Should().Be(1);
        shared.Stderr.Should().Contain("--snapshot-only is not supported in shared bucket Initial mode");
        Directory.Exists(sharedRoot.Migrations).Should().BeFalse();
        Directory.Exists(sharedRoot.Snapshots).Should().BeFalse();
        var bothShared = ShardedTestSupport.RunSharded(
            MigrationBucketMode.SharedInitial, 52, ["--snapshot-only", "--dry-run"]);
        bothShared.Exit.Should().Be(1);
        bothShared.Stderr.Should().Contain("--snapshot-only cannot be combined with --dry-run in shared bucket Initial mode");
        Directory.Exists(sharedRoot.Migrations).Should().BeFalse();
        Directory.Exists(sharedRoot.Snapshots).Should().BeFalse();

        using var mixedRoot = new ShardedTempRoot();
        ShardedTestFactory.Configure(provider, mixedRoot.Migrations, mixedRoot.Snapshots, null,
            [typeof(ShardedCategory), typeof(ShardedMixedEntry)], bucketMode: null, bucketId: null, placementMode: placement);
        var mixed = ShardedTestSupport.RunSharded(
            MigrationBucketMode.MixedUpgrade, 52, ["--snapshot-only", "--global-migration-directory", mixedRoot.Globals]);
        mixed.Exit.Should().Be(1);
        mixed.Stderr.Should().Contain("--snapshot-only is not supported in mixed bucket upgrade mode");
        var bothMixed = ShardedTestSupport.RunSharded(
            MigrationBucketMode.MixedUpgrade, 52,
            ["--snapshot-only", "--dry-run", "--global-migration-directory", mixedRoot.Globals]);
        bothMixed.Exit.Should().Be(1);
        bothMixed.Stderr.Should().Contain("--snapshot-only cannot be combined with --dry-run in mixed bucket upgrade mode");
        AssertUntouched(mixedRoot);
    }

    [Fact]
    public void Cross_shard_foreign_key_restrictions_are_preserved()
    {
        foreach (var provider in AllProviders)
        {
            using var root = new ShardedTempRoot();
            Configure(root, provider, ShardedTestSupport.DefaultPlacement(provider),
                [typeof(ShardedFkChild)], MigrationBucketMode.SharedInitial, 52);
            var run = ShardedTestSupport.RunSharded(MigrationBucketMode.SharedInitial, 52, []);
            run.Exit.Should().Be(0, $"{provider}: {run.Stderr}");
            var sql = File.ReadAllText(root.Sql("00001_initial.sql"));
            var snapshot = File.ReadAllText(root.Snapshot("00001_initial.snapshot.json"));
            sql.Should().NotContain("FOREIGN KEY").And.NotContain("REFERENCES");
            snapshot.Should().NotContain("ForeignKeys").And.NotContain("REFERENCES");
        }

        AssertCrossDatabaseRefusal(MigrationProviderKind.Postgres);
        AssertCrossDatabaseRefusal(MigrationProviderKind.SqlServer);
        AssertCrossDatabaseRefusal(MigrationProviderKind.MySql);
        AssertCrossDatabaseRefusal(MigrationProviderKind.MariaDb);

        using var clickHouseRoot = new ShardedTempRoot();
        Directory.CreateDirectory(clickHouseRoot.Migrations);
        Directory.CreateDirectory(clickHouseRoot.Snapshots);
        var clickHouseOptions = ShardedTestSupport.BuildOptions(MigrationProviderKind.ClickHouse, BucketPlacementMode.SchemaPerBucket);
        FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateWithForeignKey(
                clickHouseOptions, clickHouseRoot.Migrations, clickHouseRoot.Snapshots,
                new ClickHouseMigrationForeignKey("fk_child_parent", "fk_child", "parent_id", "fk_parent", "parent_id"),
                typeof(ShardedFkChild), typeof(ShardedFkParent)))
            .Should().Throw<NotSupportedException>().WithMessage("*not supported*");
        Directory.GetFiles(clickHouseRoot.Migrations).Should().BeEmpty();
        Directory.GetFiles(clickHouseRoot.Snapshots).Should().BeEmpty();
    }

    [Fact]
    public void No_sharded_settings_preserves_ordinary_path_without_bucket_fallback()
    {
        using var root = new ShardedTempRoot();
        ConfigureSqlite(root, [typeof(ShardedBucketEntry)], bucketMode: null, bucketId: null);
        var run = ShardedTestSupport.RunRaw();
        run.Exit.Should().Be(1);
        run.Stdout.Should().BeEmpty();
        run.Stderr.Should().Contain("sharded").And.Contain("GenerateForVariant");
        Directory.GetFiles(root.Migrations, "*.sql").Should().BeEmpty();
        Directory.GetFiles(root.Snapshots, "*.json").Should().BeEmpty();
    }

    private static void AssertCrossDatabaseRefusal(MigrationProviderKind provider)
    {
        var root = Directory.CreateTempSubdirectory("nextorm-cross-fk-");
        try
        {
            var sql = Path.Combine(root.FullName, "migrations");
            var snapshots = Path.Combine(root.FullName, "snapshots");
            Directory.CreateDirectory(sql);
            Directory.CreateDirectory(snapshots);
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            var connectionA = provider == MigrationProviderKind.Postgres
                ? "Host=offline.invalid;Database=ledger_a"
                : "Server=offline.invalid;Database=ledger_a";
            var connectionB = provider == MigrationProviderKind.Postgres
                ? "Host=offline.invalid;Database=ledger_b"
                : "Server=offline.invalid;Database=ledger_b";
            topology.AddShard("west", connectionA);
            topology.AddShard("a", connectionB);
            topology.Ring.GetShard(52).Should().Be("west");
            topology.Ring.GetShard(53).Should().Be("a");
            var options = ShardedTestSupport.BuildOptions(provider, BucketPlacementMode.SchemaPerBucket, useSharding: false)
                .UseSharding(topology)
                .UseVariantResolver(new Bucket52And53Resolver());

            NotSupportedException? refusal = null;
            switch (provider)
            {
                case MigrationProviderKind.Postgres:
                    refusal = Record.Exception(() => PostgresMigrationHistory.GenerateWithForeignKey(
                        options, sql, snapshots,
                        new PostgresMigrationForeignKey("fk_child_parent", "bucket_52", "fk_child", "parent_id",
                            "bucket_53", "fk_parent", "parent_id"),
                        typeof(ShardedFkChild), typeof(ShardedFkParent))) as NotSupportedException;
                    break;
                case MigrationProviderKind.SqlServer:
                    refusal = Record.Exception(() => SqlServerMigrationHistory.GenerateWithForeignKey(
                        options, sql, snapshots,
                        new SqlServerMigrationForeignKey("fk_child_parent", "bucket_52", "fk_child", "parent_id",
                            "bucket_53", "fk_parent", "parent_id"),
                        typeof(ShardedFkChild), typeof(ShardedFkParent))) as NotSupportedException;
                    break;
                case MigrationProviderKind.MySql:
                    refusal = Record.Exception(() => MySqlMigrationHistory.GenerateWithForeignKey(
                        options, sql, snapshots,
                        new MySqlMigrationForeignKey("fk_child_parent", "bucket_52", "fk_child", "parent_id",
                            "bucket_53", "fk_parent", "parent_id"),
                        typeof(ShardedFkChild), typeof(ShardedFkParent))) as NotSupportedException;
                    break;
                case MigrationProviderKind.MariaDb:
                    refusal = Record.Exception(() => MariaDbMigrationHistory.GenerateWithForeignKey(
                        options, sql, snapshots,
                        new MySqlMigrationForeignKey("fk_child_parent", "bucket_52", "fk_child", "parent_id",
                            "bucket_53", "fk_parent", "parent_id"),
                        typeof(ShardedFkChild), typeof(ShardedFkParent))) as NotSupportedException;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(provider), provider, null);
            }

            refusal.Should().NotBeNull($"{provider} must refuse a cross-shard foreign key");
            var message = refusal!.Message;
            (message.Contains("cross-database", StringComparison.OrdinalIgnoreCase)
                || message.Contains("one database", StringComparison.OrdinalIgnoreCase)).Should().BeTrue(
                $"{provider} diagnostic should identify the cross-database restriction: {message}");
            Directory.GetFiles(sql).Should().BeEmpty();
            Directory.GetFiles(snapshots).Should().BeEmpty();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class Bucket52And53Resolver : IEntityVariantResolver
    {
        public MappingVariant Resolve(Type entityType) =>
            new(entityType == typeof(ShardedFkChild) ? "52" : "53");

        public MappingVariant Resolve(Type entityType, object entity) => Resolve(entityType);

        public MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => Resolve(entityType);
    }

    private static void WriteSqliteInitialHistory(ShardedTempRoot root)
    {
        Directory.CreateDirectory(root.Migrations);
        Directory.CreateDirectory(root.Snapshots);
        var options = ShardedTestSupport.BuildOptions(MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix);
        var initial = ShardedExpected.GenerateBucketInitial(
            MigrationProviderKind.Sqlite, options, 52, root.Migrations, root.Snapshots, typeof(ShardedBucketEntry))!.Value;
        File.WriteAllText(root.Sql("00001_initial.sql"), initial.Sql);
        File.WriteAllText(root.Snapshot("00001_initial.snapshot.json"), initial.Snapshot);
    }

    private static void ConfigureSqlite(
        ShardedTempRoot root,
        Type[] models,
        MigrationBucketMode? bucketMode,
        int? bucketId,
        string? globalMigrationDirectory = null,
        bool removeObjects = false)
    {
        Configure(root, MigrationProviderKind.Sqlite, BucketPlacementMode.TableSuffix, models, bucketMode, bucketId,
            globalMigrationDirectory, removeObjects);
    }

    private static void ConfigureCli(ShardedTempRoot root, Type[] models)
    {
        ShardedTestFactory.Configure(
            MigrationProviderKind.Sqlite, root.Migrations, root.Snapshots, null, models,
            bucketMode: null, bucketId: null, BucketPlacementMode.TableSuffix, removeObjects: false, useSharding: true);
    }

    private static void Configure(
        ShardedTempRoot root,
        MigrationProviderKind provider,
        BucketPlacementMode placement,
        Type[] models,
        MigrationBucketMode? bucketMode,
        int? bucketId,
        string? globalMigrationDirectory = null,
        bool removeObjects = false)
    {
        ShardedTestFactory.Configure(
            provider, root.Migrations, root.Snapshots, globalMigrationDirectory, models,
            bucketMode, bucketId, placement, removeObjects, useSharding: true);
    }

    private static void AssertUntouched(ShardedTempRoot root)
    {
        Directory.Exists(root.Migrations).Should().BeFalse();
        Directory.Exists(root.Snapshots).Should().BeFalse();
        Directory.Exists(root.Globals).Should().BeFalse();
        ShardedTestSupport.CaptureTree(root.Root).Should().BeEmpty();
    }
}

[Table("fk_child")]
[ShardKey(nameof(Id))]
public sealed class ShardedFkChild
{
    [Key]
    [Column("child_id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }
}

[Table("fk_parent")]
[ShardKey(nameof(Id))]
public sealed class ShardedFkParent
{
    [Key]
    [Column("parent_id")]
    public int Id { get; set; }
}
