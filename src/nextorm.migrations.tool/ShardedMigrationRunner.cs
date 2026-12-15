using System.Globalization;
using System.Text.Json;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Migrations.Tool;

internal static class ShardedMigrationRunner
{
    internal static int Run(
        MigrationDesignTime designTime,
        MigrationToolSettings settings,
        MigrationBucketSettings bucket,
        Type[] models,
        bool dryRun,
        bool snapshotOnly,
        TextWriter output)
    {
        if (settings.RemoveObjects && bucket.Mode != MigrationBucketMode.Variant)
            throw new InvalidOperationException(
                $"RemoveObjects is not supported with {Describe(bucket.Mode)} mode; set RemoveObjects to false or use single-bucket variant mode.");

        if (dryRun && snapshotOnly && bucket.Mode != MigrationBucketMode.Variant)
            throw new InvalidOperationException(
                $"--snapshot-only cannot be combined with --dry-run in {Describe(bucket.Mode)} mode: --snapshot-only is not supported for that mode; no snapshot was written.");

        if (snapshotOnly)
            return RunSnapshotOnly(designTime, settings, bucket, models, dryRun, output);

        return bucket.Mode switch
        {
            MigrationBucketMode.Variant => RunVariant(designTime, settings, bucket, models, dryRun, output),
            MigrationBucketMode.SharedInitial => RunSharedInitial(designTime, settings, bucket, models, dryRun, output),
            MigrationBucketMode.MixedUpgrade => RunMixedUpgrade(designTime, settings, bucket, models, dryRun, output),
            _ => throw new InvalidOperationException($"Unsupported sharded migration mode '{bucket.Mode}'."),
        };
    }

    private static int RunVariant(
        MigrationDesignTime designTime,
        MigrationToolSettings settings,
        MigrationBucketSettings bucket,
        Type[] models,
        bool dryRun,
        TextWriter output)
    {
        var variant = new MappingVariant(bucket.BucketId.ToString(CultureInfo.InvariantCulture));
        var effective = PrepareReadDirectories(settings.MigrationDirectory, settings.SnapshotDirectory);
        try
        {
            var generated = GenerateVariant(
                settings.Provider, designTime.Options, variant, effective.MigrationDirectory,
                effective.SnapshotDirectory, settings.RemoveObjects, models);
            if (generated is null)
            {
                output.WriteLine("No schema changes: the model matches the latest snapshot.");
                return 0;
            }

            var migration = generated.Value;
            if (dryRun)
            {
                output.WriteLine(
                    $"Schema changes are pending: version {migration.Version} would be generated. Run without --dry-run to write it.");
                return 2;
            }

            var hasBaseline = File.Exists(Path.Combine(settings.SnapshotDirectory, "00000_baseline.snapshot.json"));
            var stem = migration.Version == 1 && !hasBaseline ? "00001_initial" : $"{migration.Version:D5}_migration";
            var sqlPath = Path.Combine(settings.MigrationDirectory, stem + ".sql");
            var snapshotPath = Path.Combine(settings.SnapshotDirectory, stem + ".snapshot.json");
            EnsureTargetAbsent(sqlPath);
            EnsureTargetAbsent(snapshotPath);
            WriteArtifacts((sqlPath, migration.Sql), (snapshotPath, migration.Snapshot));
            output.WriteLine($"Generated version {migration.Version}: {sqlPath} and {snapshotPath}.");
            output.WriteLine("Review the SQL, then apply it with goose.");
            return 0;
        }
        finally
        {
            effective.Dispose();
        }
    }

    private static int RunSharedInitial(
        MigrationDesignTime designTime,
        MigrationToolSettings settings,
        MigrationBucketSettings bucket,
        Type[] models,
        bool dryRun,
        TextWriter output)
    {
        RequireModelCount(MigrationBucketMode.SharedInitial, models);
        var effective = PrepareReadDirectories(settings.MigrationDirectory, settings.SnapshotDirectory);
        try
        {
            if (File.Exists(Path.Combine(settings.SnapshotDirectory, "00000_baseline.snapshot.json")))
                throw new InvalidOperationException(
                    "Shared bucket Initial mode does not support a baseline snapshot ('00000_baseline.snapshot.json'); use a separate history or single-bucket variant mode.");

            var generated = GenerateBucketInitial(
                settings.Provider, designTime.Options, bucket.BucketId, effective.MigrationDirectory,
                effective.SnapshotDirectory, models[0]);
            if (generated is null)
            {
                output.WriteLine("No schema changes: the model matches the latest snapshot.");
                return 0;
            }

            var migration = generated.Value;
            if (dryRun)
            {
                output.WriteLine(
                    $"Schema changes are pending: version {migration.Version} would be generated. Run without --dry-run to write it.");
                return 2;
            }

            var stem = $"{migration.Version:D5}_initial";
            var sqlPath = Path.Combine(settings.MigrationDirectory, stem + ".sql");
            var snapshotPath = Path.Combine(settings.SnapshotDirectory, stem + ".snapshot.json");
            EnsureTargetAbsent(sqlPath);
            EnsureTargetAbsent(snapshotPath);
            WriteArtifacts((sqlPath, migration.Sql), (snapshotPath, migration.Snapshot));
            output.WriteLine($"Generated version {migration.Version}: {sqlPath} and {snapshotPath}.");
            output.WriteLine("Review the SQL, then apply it with goose.");
            return 0;
        }
        finally
        {
            effective.Dispose();
        }
    }

    private static int RunMixedUpgrade(
        MigrationDesignTime designTime,
        MigrationToolSettings settings,
        MigrationBucketSettings bucket,
        Type[] models,
        bool dryRun,
        TextWriter output)
    {
        RequireModelCount(MigrationBucketMode.MixedUpgrade, models);
        if (string.IsNullOrWhiteSpace(bucket.GlobalMigrationDirectory))
            throw new InvalidOperationException(
                "Mixed bucket upgrade mode requires a separate global migration directory: pass --global-migration-directory <path> or set MigrationBucketSettings.GlobalMigrationDirectory in the design-time factory.");
        if (File.Exists(bucket.GlobalMigrationDirectory))
            throw new InvalidOperationException(
                $"The global migration directory path '{bucket.GlobalMigrationDirectory}' is a file, not a directory.");

        var history = ReadMixedHistory(settings.MigrationDirectory, settings.SnapshotDirectory);
        (long Version, string GlobalSql, string BucketSql, string Snapshot) release;
        try
        {
            release = GenerateMixedUpgrade(
                settings.Provider, designTime.Options, bucket.BucketId, history.Version, history.SnapshotPath,
                models[0], models[1]);
        }
        catch (NotSupportedException ex) when (IsMixedBothScopeChangeRefusal(ex))
        {
            if (!IsUnchangedMixedUpgrade(
                    settings.Provider, designTime.Options, bucket.BucketId, history.SnapshotPath,
                    models[0], models[1]))
                throw;

            output.WriteLine("No schema changes: the model matches the latest snapshot.");
            return 0;
        }

        if (dryRun)
        {
            output.WriteLine(
                $"Schema changes are pending: version {release.Version} would be generated. Run without --dry-run to write it.");
            return 2;
        }

        var stem = $"{release.Version:D5}_mixed";
        var globalPath = Path.Combine(bucket.GlobalMigrationDirectory, stem + ".sql");
        var bucketPath = Path.Combine(settings.MigrationDirectory, stem + ".sql");
        var snapshotPath = Path.Combine(settings.SnapshotDirectory, stem + ".snapshot.json");
        EnsureTargetAbsent(globalPath);
        EnsureTargetAbsent(bucketPath);
        EnsureTargetAbsent(snapshotPath);
        WriteArtifacts((globalPath, release.GlobalSql), (bucketPath, release.BucketSql), (snapshotPath, release.Snapshot));
        output.WriteLine($"Generated version {release.Version}: global {globalPath}, bucket {bucketPath}, snapshot {snapshotPath}.");
        output.WriteLine("Review the SQL, then apply the global script once and the bucket script to each bucket with goose.");
        return 0;
    }

    private static int RunSnapshotOnly(
        MigrationDesignTime designTime,
        MigrationToolSettings settings,
        MigrationBucketSettings bucket,
        Type[] models,
        bool dryRun,
        TextWriter output)
    {
        if (bucket.Mode != MigrationBucketMode.Variant)
        {
            var reason = bucket.Mode == MigrationBucketMode.SharedInitial
                ? "a shared bucket Initial requires the shared SQL template"
                : "a mixed bucket upgrade requires the global and bucket SQL streams";
            throw new NotSupportedException(
                $"--snapshot-only is not supported in {Describe(bucket.Mode)} mode: {reason}; no snapshot was written.");
        }

        var variant = new MappingVariant(bucket.BucketId.ToString(CultureInfo.InvariantCulture));
        var effective = PrepareReadDirectories(settings.MigrationDirectory, settings.SnapshotDirectory);
        try
        {
            var target = GenerateSnapshotOnlyForVariant(
                settings.Provider, designTime.Options, variant, effective.MigrationDirectory,
                effective.SnapshotDirectory, models);
            var targetStem = target.FileName.EndsWith(".snapshot.json", StringComparison.Ordinal)
                ? target.FileName[..^".snapshot.json".Length]
                : target.FileName;
            var targetPath = Path.Combine(settings.SnapshotDirectory, target.FileName);
            var siblingPath = Path.Combine(settings.SnapshotDirectory, targetStem + ".json");
            if (File.Exists(targetPath))
                throw new InvalidOperationException(
                    $"Snapshot already exists for SQL migration '{targetStem}': '{target.FileName}'.");
            if (File.Exists(siblingPath))
                throw new InvalidOperationException(
                    $"Snapshot already exists for SQL migration '{targetStem}': '{Path.GetFileName(siblingPath)}'.");

            if (dryRun)
            {
                output.WriteLine(
                    $"Snapshot changes are pending: {target.FileName} would be written. Run without --dry-run to write it.");
                return 2;
            }

            WriteArtifacts((targetPath, target.Snapshot));
            output.WriteLine(target.FileName == "00000_baseline.snapshot.json"
                ? $"Created baseline snapshot {targetPath}."
                : $"Wrote snapshot for SQL migration {targetPath}.");
            return 0;
        }
        finally
        {
            effective.Dispose();
        }
    }

    private static void RequireModelCount(MigrationBucketMode mode, Type[] models)
    {
        if (mode == MigrationBucketMode.SharedInitial && models.Length != 1)
            throw new InvalidOperationException(
                $"Shared bucket Initial mode requires exactly one bucket-local model; the design-time factory supplied {models.Length}.");
        if (mode == MigrationBucketMode.MixedUpgrade && models.Length != 2)
            throw new InvalidOperationException(
                $"Mixed bucket upgrade mode requires exactly two models in order [globalModel, bucketModel]; the design-time factory supplied {models.Length}.");
    }

    private static string Describe(MigrationBucketMode mode) => mode switch
    {
        MigrationBucketMode.Variant => "single-bucket variant",
        MigrationBucketMode.SharedInitial => "shared bucket Initial",
        MigrationBucketMode.MixedUpgrade => "mixed bucket upgrade",
        _ => $"sharded ({mode})",
    };

    private static (long Version, string SnapshotPath) ReadMixedHistory(string migrationDirectory, string snapshotDirectory)
    {
        if (File.Exists(migrationDirectory))
            throw new InvalidOperationException($"The migration directory path '{migrationDirectory}' is a file, not a directory.");
        if (File.Exists(snapshotDirectory))
            throw new InvalidOperationException($"The snapshot directory path '{snapshotDirectory}' is a file, not a directory.");
        if (!Directory.Exists(migrationDirectory))
            throw new InvalidOperationException(
                $"Mixed bucket upgrade requires existing shared history with a paired snapshot in '{migrationDirectory}'.");

        var scripts = new Dictionary<long, string>();
        foreach (var file in Directory.EnumerateFiles(migrationDirectory, "*.sql"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var separator = stem.IndexOf('_');
            if (separator <= 0 || separator == stem.Length - 1
                || !long.TryParse(stem.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                || version <= 0 || !scripts.TryAdd(version, stem))
                throw new InvalidDataException($"Invalid or duplicate goose migration version: '{stem}'.");
        }
        if (scripts.Count == 0)
            throw new InvalidOperationException(
                $"Mixed bucket upgrade requires existing shared history with a paired snapshot in '{migrationDirectory}'.");
        if (!Directory.Exists(snapshotDirectory))
            throw new InvalidOperationException(
                $"Mixed bucket upgrade requires a shared snapshot directory with a paired snapshot: '{snapshotDirectory}'.");

        var stems = scripts.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var snapshotsByStem = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(snapshotDirectory, "*.json"))
        {
            var fileName = Path.GetFileName(file);
            if (string.Equals(fileName, "00000_baseline.snapshot.json", StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "Mixed bucket upgrade does not support a baseline snapshot ('00000_baseline.snapshot.json'); shared bucket history requires a paired shared Initial snapshot.");
            var stem = Path.GetFileNameWithoutExtension(file);
            if (stem.EndsWith(".snapshot", StringComparison.Ordinal))
                stem = stem[..^".snapshot".Length];
            if (!stems.ContainsKey(stem) || !snapshotsByStem.TryAdd(stem, file))
                throw new InvalidDataException($"Snapshot has no unique matching SQL migration: '{fileName}'.");
        }
        foreach (var pair in scripts)
        {
            if (!snapshotsByStem.ContainsKey(pair.Value))
                throw new InvalidOperationException(
                    $"History mismatch: SQL migration '{pair.Value}' has no matching snapshot in '{snapshotDirectory}'.");
        }

        var latest = scripts.OrderBy(pair => pair.Key).Last();
        return (latest.Key, snapshotsByStem[latest.Value]);
    }

    private static bool IsMixedBothScopeChangeRefusal(NotSupportedException exception) =>
        exception.Message.Contains("requires changes in both", StringComparison.Ordinal);

    private static bool IsUnchangedMixedUpgrade(
        MigrationProviderKind provider,
        DataContextBuilder options,
        int bucketId,
        string previousSnapshotPath,
        Type globalModel,
        Type bucketModel)
    {
        var probeRoot = Directory.CreateTempSubdirectory("nextorm-migrate-probe-");
        try
        {
            var globalMigrations = Directory.CreateDirectory(Path.Combine(probeRoot.FullName, "global-migrations")).FullName;
            var globalSnapshots = Directory.CreateDirectory(Path.Combine(probeRoot.FullName, "global-snapshots")).FullName;
            var bucketMigrations = Directory.CreateDirectory(Path.Combine(probeRoot.FullName, "bucket-migrations")).FullName;
            var bucketSnapshots = Directory.CreateDirectory(Path.Combine(probeRoot.FullName, "bucket-snapshots")).FullName;

            var globalSnapshot = GenerateSnapshotOnly(
                provider, options, globalMigrations, globalSnapshots, globalModel);
            var bucketInitial = GenerateBucketInitial(
                provider, options, bucketId, bucketMigrations, bucketSnapshots, bucketModel);
            if (bucketInitial is null)
                return false;

            using var previous = JsonDocument.Parse(File.ReadAllText(previousSnapshotPath));
            using var global = JsonDocument.Parse(globalSnapshot);
            using var bucket = JsonDocument.Parse(bucketInitial.Value.Snapshot);
            var previousTables = ReadSnapshotTables(previous.RootElement);
            var desiredTables = ReadSnapshotTables(global.RootElement)
                .Concat(ReadSnapshotTables(bucket.RootElement))
                .ToArray();
            return previousTables.Count == desiredTables.Length
                && desiredTables.All(desired =>
                    previousTables.Any(previousTable => JsonEquals(previousTable, desired)));
        }
        finally
        {
            try { probeRoot.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static List<JsonElement> ReadSnapshotTables(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("Tables", out var tables)
            || tables.ValueKind != JsonValueKind.Array)
            return [];
        return tables.EnumerateArray().ToList();
    }

    private static bool JsonEquals(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
            return false;
        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var leftProperties = left.EnumerateObject().ToList();
                var rightProperties = right.EnumerateObject().ToList();
                if (leftProperties.Count != rightProperties.Count)
                    return false;
                foreach (var property in leftProperties)
                {
                    if (!right.TryGetProperty(property.Name, out var other) || !JsonEquals(property.Value, other))
                        return false;
                }
                return true;
            }
            case JsonValueKind.Array:
            {
                var leftItems = left.EnumerateArray().ToList();
                var rightItems = right.EnumerateArray().ToList();
                return leftItems.Count == rightItems.Count
                    && leftItems.Zip(rightItems).All(pair => JsonEquals(pair.First, pair.Second));
            }
            case JsonValueKind.String:
                return string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal);
            default:
                return string.Equals(left.GetRawText(), right.GetRawText(), StringComparison.Ordinal);
        }
    }

    private static void EnsureTargetAbsent(string path)
    {
        if (File.Exists(path))
            throw new InvalidOperationException(
                $"Target artifact already exists: '{path}'. Refusing to overwrite existing migration history.");
        if (Directory.Exists(path))
            throw new InvalidOperationException($"Target artifact path '{path}' is a directory.");
    }

    private static void WriteArtifacts(params (string Path, string Content)[] artifacts)
    {
        var createdFiles = new List<string>();
        var createdDirectories = new List<string>();
        try
        {
            foreach (var artifact in artifacts)
                EnsureDirectory(Path.GetDirectoryName(artifact.Path)!, createdDirectories);
            foreach (var (path, content) in artifacts)
            {
                using var writer = new StreamWriter(File.Open(path, FileMode.CreateNew));
                createdFiles.Add(path);
                writer.Write(content);
            }
        }
        catch
        {
            foreach (var file in createdFiles)
            {
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            foreach (var directory in createdDirectories.OrderByDescending(path => path.Length))
            {
                try
                {
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory);
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    private static void EnsureDirectory(string path, List<string> createdDirectories)
    {
        if (Directory.Exists(path))
            return;
        if (File.Exists(path))
            throw new IOException($"'{path}' is a file, not a directory.");
        var missing = new Stack<string>();
        var current = path;
        while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
        {
            if (File.Exists(current))
                throw new IOException($"'{current}' is a file, not a directory.");
            missing.Push(current);
            current = Path.GetDirectoryName(current)!;
        }
        while (missing.Count > 0)
        {
            var directory = missing.Pop();
            Directory.CreateDirectory(directory);
            createdDirectories.Add(directory);
        }
    }

    private static EffectiveDirectories PrepareReadDirectories(string migrationDirectory, string snapshotDirectory)
    {
        var created = new List<string>();
        try
        {
            var migration = ResolveReadDirectory(migrationDirectory, "migration", created);
            var snapshot = ResolveReadDirectory(snapshotDirectory, "snapshot", created);
            return new EffectiveDirectories(migration, snapshot, created);
        }
        catch
        {
            foreach (var directory in created)
            {
                try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    private static string ResolveReadDirectory(string configured, string label, List<string> created)
    {
        if (Directory.Exists(configured))
            return configured;
        if (File.Exists(configured))
            throw new InvalidOperationException($"The {label} directory path '{configured}' is a file, not a directory.");
        var temporary = Directory.CreateTempSubdirectory("nextorm-migrate-").FullName;
        created.Add(temporary);
        return temporary;
    }

    private static (long Version, string Sql, string Snapshot)? GenerateVariant(
        MigrationProviderKind provider,
        DataContextBuilder options,
        MappingVariant variant,
        string migrationDirectory,
        string snapshotDirectory,
        bool removeObjects,
        Type[] models) => provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateForVariant(
                options, variant, migrationDirectory, snapshotDirectory, removeObjects, models),
            _ => throw new InvalidOperationException($"Unsupported migration provider '{provider}'."),
        };

    private static (long Version, string Sql, string Snapshot)? GenerateBucketInitial(
        MigrationProviderKind provider,
        DataContextBuilder options,
        int bucketId,
        string migrationDirectory,
        string snapshotDirectory,
        Type model) => provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateBucketInitial(
                options, bucketId, migrationDirectory, snapshotDirectory, model),
            _ => throw new InvalidOperationException($"Unsupported migration provider '{provider}'."),
        };

    private static (long Version, string GlobalSql, string BucketSql, string Snapshot) GenerateMixedUpgrade(
        MigrationProviderKind provider,
        DataContextBuilder options,
        int bucketId,
        long previousVersion,
        string previousSnapshotPath,
        Type globalModel,
        Type bucketModel) => provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateMixedBucketUpgrade(
                options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel),
            _ => throw new InvalidOperationException($"Unsupported migration provider '{provider}'."),
        };

    private static string GenerateSnapshotOnly(
        MigrationProviderKind provider,
        DataContextBuilder options,
        string migrationDirectory,
        string snapshotDirectory,
        Type model) => provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateSnapshotOnly(
                options, migrationDirectory, snapshotDirectory, model).Snapshot,
            _ => throw new InvalidOperationException($"Unsupported migration provider '{provider}'."),
        };

    private static (string FileName, string Snapshot) GenerateSnapshotOnlyForVariant(
        MigrationProviderKind provider,
        DataContextBuilder options,
        MappingVariant variant,
        string migrationDirectory,
        string snapshotDirectory,
        Type[] models) => provider switch
        {
            MigrationProviderKind.Sqlite => SqliteMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.Postgres => PostgresMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.SqlServer => SqlServerMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.MySql => MySqlMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.MariaDb => MariaDbMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.GenerateSnapshotOnlyForVariant(
                options, variant, migrationDirectory, snapshotDirectory, models),
            _ => throw new InvalidOperationException($"Unsupported migration provider '{provider}'."),
        };

    private sealed class EffectiveDirectories(string migrationDirectory, string snapshotDirectory, List<string> temporaryDirectories)
        : IDisposable
    {
        public string MigrationDirectory { get; } = migrationDirectory;

        public string SnapshotDirectory { get; } = snapshotDirectory;

        public void Dispose()
        {
            foreach (var directory in temporaryDirectories)
            {
                try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
