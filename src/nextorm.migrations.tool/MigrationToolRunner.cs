using System.Reflection;
using System.Runtime.Loader;
using NextORM.Core;
using NextORM.ClickHouse;
using NextORM.LibSql;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Migrations.Tool;

internal static class MigrationToolRunner
{
    private static readonly string Usage =
        "Usage:" + Environment.NewLine +
        "  nextorm-migrate --assembly <application.dll> [--factory <full type name>] [--help]" + Environment.NewLine +
        "  Ordinary mode:" + Environment.NewLine +
        "    nextorm-migrate --assembly <application.dll> [--factory <full type name>]" + Environment.NewLine +
        "        [--dry-run | --snapshot-only [--version <n>]]" + Environment.NewLine +
        "  Sharded single-bucket variant mode (--bucket <id> [--bucket-mode variant]):" + Environment.NewLine +
        "    nextorm-migrate --assembly <application.dll> [--factory <full type name>] --bucket <id>" + Environment.NewLine +
        "        [--bucket-mode variant] [--dry-run] [--snapshot-only]" + Environment.NewLine +
        "    --dry-run and --snapshot-only are each supported and may be combined to evaluate the bucket" + Environment.NewLine +
        "    snapshot without writing (exit 2 when changes are pending, 0 when unchanged); --version is not supported." + Environment.NewLine +
        "  Sharded shared-initial mode:" + Environment.NewLine +
        "    nextorm-migrate --assembly <application.dll> [--factory <full type name>] --bucket <id>" + Environment.NewLine +
        "        --bucket-mode shared-initial [--dry-run]" + Environment.NewLine +
        "  Sharded mixed-upgrade mode:" + Environment.NewLine +
        "    nextorm-migrate --assembly <application.dll> [--factory <full type name>] --bucket <id>" + Environment.NewLine +
        "        --bucket-mode mixed-upgrade --global-migration-directory <dir> [--dry-run]" + Environment.NewLine +
        "  Shared-initial and mixed-upgrade refuse --snapshot-only (alone or with --dry-run) and --version.";

    private static readonly string Help =
        Usage + Environment.NewLine +
        "  --assembly <path>  Built application assembly that contains the design-time factory. Required." + Environment.NewLine +
        "  --factory <type>   Full name of the IMigrationDesignTimeFactory type, including its namespace. Optional." + Environment.NewLine +
        "                     When omitted, the tool selects the only eligible factory in --assembly: a public concrete" + Environment.NewLine +
        "                     class with a public parameterless constructor that implements IMigrationDesignTimeFactory." + Environment.NewLine +
        "                     Pass --factory when the assembly contains several migration sets, for example:" + Environment.NewLine +
        "                     --factory YourApp.BillingMigrationsDesignTime" + Environment.NewLine +
        "  --dry-run          Write no SQL or snapshot files; exit with code 2 when schema changes are pending." + Environment.NewLine +
        "                     Ordinary generation still creates missing migration and snapshot directories; sharded modes" + Environment.NewLine +
        "                     create no output directories and write no files." + Environment.NewLine +
        "  --snapshot-only    Write only the JSON snapshot for the current model; write no SQL and do not connect to a database." + Environment.NewLine +
        "                     With existing SQL history, snapshot the unique unpaired SQL migration at the top of the history" + Environment.NewLine +
        "                     as <sql-stem>.snapshot.json, leaving SQL and earlier snapshots unchanged." + Environment.NewLine +
        "                     With empty migration and snapshot directories, write 00000_baseline.snapshot.json as the baseline" + Environment.NewLine +
        "                     for an existing database; normal generation compares against it and starts real diffs at version 1." + Environment.NewLine +
        "                     Cannot be combined with --dry-run in ordinary mode; with --bucket single-bucket mode it evaluates the" + Environment.NewLine +
        "                     bucket snapshot without writing. Shared bucket Initial and mixed bucket upgrade modes refuse it." + Environment.NewLine +
        "  --version <n>      Positive goose SQL version to snapshot with --snapshot-only. Optional when exactly one unpaired" + Environment.NewLine +
        "                     SQL migration exists; the target must still be the top of a valid managed history." + Environment.NewLine +
        "                     Supported only with ordinary --snapshot-only, not with sharded bucket modes." + Environment.NewLine +
        "  --bucket <id>      Sharded target bucket: a nonnegative 32-bit integer. Also configurable in the design-time factory" + Environment.NewLine +
        "                     through MigrationBucketSettings. Without --bucket-mode it selects single-bucket variant mode." + Environment.NewLine +
        "  --bucket-mode <m>  Sharded mode: variant (one bucket history), shared-initial (one shared Initial SQL template and" + Environment.NewLine +
        "                     snapshot across buckets), or mixed-upgrade (separate global and bucket SQL streams and one target" + Environment.NewLine +
        "                     snapshot). Requires a bucket ID." + Environment.NewLine +
        "  --global-migration-directory <path>" + Environment.NewLine +
        "                     Separate directory for the global SQL stream in mixed-upgrade mode. Required there; valid only" + Environment.NewLine +
        "                     in that mode." + Environment.NewLine +
        "  --help             Print this help.";

    private static readonly HashSet<string> HookedResolvers = new(StringComparer.Ordinal);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? assemblyPath = null;
        string? factoryTypeName = null;
        long? snapshotVersion = null;
        int? cliBucketId = null;
        MigrationBucketMode? cliBucketMode = null;
        string? cliGlobalMigrationDirectory = null;
        var dryRun = false;
        var snapshotOnly = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--assembly" when i + 1 < args.Length:
                    assemblyPath = args[++i];
                    break;
                case "--factory" when i + 1 < args.Length:
                    factoryTypeName = args[++i];
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--snapshot-only":
                    snapshotOnly = true;
                    break;
                case "--bucket":
                    if (i + 1 >= args.Length
                        || !int.TryParse(args[i + 1], System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out var parsedBucket))
                    {
                        error.WriteLine("--bucket requires a nonnegative 32-bit integer bucket ID.");
                        return 1;
                    }
                    cliBucketId = parsedBucket;
                    i++;
                    break;
                case "--bucket-mode":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("--bucket-mode requires one of: variant, shared-initial, mixed-upgrade.");
                        return 1;
                    }
                    cliBucketMode = args[++i] switch
                    {
                        "variant" => MigrationBucketMode.Variant,
                        "shared-initial" => MigrationBucketMode.SharedInitial,
                        "mixed-upgrade" => MigrationBucketMode.MixedUpgrade,
                        _ => null,
                    };
                    if (cliBucketMode is null)
                    {
                        error.WriteLine("--bucket-mode requires one of: variant, shared-initial, mixed-upgrade.");
                        return 1;
                    }
                    break;
                case "--global-migration-directory":
                    if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        error.WriteLine("--global-migration-directory requires a non-empty directory path.");
                        return 1;
                    }
                    cliGlobalMigrationDirectory = args[++i];
                    break;
                case "--version" when i + 1 < args.Length:
                    if (!long.TryParse(args[++i], System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out var parsedVersion)
                        || parsedVersion <= 0)
                    {
                        error.WriteLine("--version requires a positive integer SQL migration version.");
                        return 1;
                    }
                    snapshotVersion = parsedVersion;
                    break;
                case "--help" or "-h":
                    output.WriteLine(Help);
                    return 0;
                default:
                    error.WriteLine($"Unknown or incomplete argument '{args[i]}'.");
                    error.WriteLine(Usage);
                    return 1;
            }
        }

        if (snapshotVersion is not null && !snapshotOnly)
        {
            error.WriteLine("--version can be used only with --snapshot-only.");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(assemblyPath))
        {
            error.WriteLine("--assembly is required.");
            error.WriteLine(Usage);
            return 1;
        }

        try
        {
            var designTime = LoadFactory(assemblyPath, factoryTypeName);
            var settings = designTime.Settings;
            var models = designTime.Models.ToArray();
            var bucket = ResolveBucketSettings(
                settings, cliBucketId, cliBucketMode, cliGlobalMigrationDirectory);
            if (bucket is not null)
            {
                if (settings.Idempotent)
                    throw new NotSupportedException("Idempotent migration generation is unsupported in sharded bucket modes; only ordinary PostgreSQL nullable column additions support the idempotent opt-in in this release. Disable Idempotent for sharded generation.");
                if (snapshotVersion is not null)
                    throw new InvalidOperationException(
                        "--version is supported only with ordinary --snapshot-only mode, not with sharded bucket modes.");
                return ShardedMigrationRunner.Run(designTime, settings, bucket, models, dryRun, snapshotOnly, output);
            }

            if (dryRun && snapshotOnly)
            {
                error.WriteLine("--snapshot-only cannot be combined with --dry-run.");
                return 1;
            }

            if (snapshotOnly)
            {
                var target = settings.Provider switch
                {
                    MigrationProviderKind.Sqlite => snapshotVersion is { } sqliteVersion
                        ? SqliteMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, sqliteVersion, models)
                        : SqliteMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.Postgres => snapshotVersion is { } postgresVersion
                        ? PostgresMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, postgresVersion, models)
                        : PostgresMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.SqlServer => snapshotVersion is { } sqlServerVersion
                        ? SqlServerMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, sqlServerVersion, models)
                        : SqlServerMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.MySql => snapshotVersion is { } mySqlVersion
                        ? MySqlMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, mySqlVersion, models)
                        : MySqlMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.MariaDb => snapshotVersion is { } mariaDbVersion
                        ? MariaDbMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, mariaDbVersion, models)
                        : MariaDbMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.ClickHouse => snapshotVersion is { } clickHouseVersion
                        ? ClickHouseMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, clickHouseVersion, models)
                        : ClickHouseMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    MigrationProviderKind.LibSql => snapshotVersion is { } libSqlVersion
                        ? LibSqlMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, libSqlVersion, models)
                        : LibSqlMigrationHistory.GenerateSnapshotOnly(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models),
                    _ => throw new InvalidOperationException($"Unsupported migration provider '{settings.Provider}'."),
                };

                var targetStem = target.FileName.EndsWith(".snapshot.json", StringComparison.Ordinal)
                    ? target.FileName[..^".snapshot.json".Length]
                    : target.FileName;
                var siblingPath = Path.Combine(settings.SnapshotDirectory, targetStem + ".json");
                if (File.Exists(siblingPath))
                    throw new InvalidOperationException(
                        $"Snapshot already exists for SQL migration '{targetStem}': '{Path.GetFileName(siblingPath)}'.");

                Directory.CreateDirectory(settings.MigrationDirectory);
                Directory.CreateDirectory(settings.SnapshotDirectory);
                var targetPath = Path.Combine(settings.SnapshotDirectory, target.FileName);
                WriteNew(targetPath, target.Snapshot);
                output.WriteLine(target.FileName == "00000_baseline.snapshot.json"
                    ? $"Created baseline snapshot {targetPath}."
                    : $"Wrote snapshot for SQL migration {targetPath}.");
                return 0;
            }

            if (settings.Idempotent && settings.Provider is not (MigrationProviderKind.Postgres or MigrationProviderKind.MariaDb))
                throw new NotSupportedException($"Idempotent migration generation is currently supported only for PostgreSQL and a restricted MariaDB Initial; provider '{settings.Provider}' is unsupported. Disable Idempotent or generate the migration without the idempotent opt-in.");
            if (settings.Idempotent && settings.RemoveObjects)
                throw new NotSupportedException("Idempotent migration generation cannot be combined with RemoveObjects; removal migrations are unsupported in idempotent mode. Disable Idempotent or RemoveObjects.");

            Directory.CreateDirectory(settings.MigrationDirectory);
            Directory.CreateDirectory(settings.SnapshotDirectory);

            var generated = settings.Provider switch
            {
                MigrationProviderKind.Sqlite => SqliteMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.Postgres => settings.Idempotent
                    ? PostgresMigrationHistory.GenerateIdempotent(
                        designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models)
                    : PostgresMigrationHistory.Generate(
                        designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.SqlServer => SqlServerMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.MySql => MySqlMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.MariaDb => settings.Idempotent
                    ? MariaDbIdempotentInitial.Generate(designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, models)
                    : MariaDbMigrationHistory.Generate(
                        designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.LibSql => LibSqlMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                _ => throw new InvalidOperationException($"Unsupported migration provider '{settings.Provider}'."),
            };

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
            WriteNew(sqlPath, migration.Sql);
            WriteNew(snapshotPath, migration.Snapshot);
            output.WriteLine($"Generated version {migration.Version}: {sqlPath} and {snapshotPath}.");
            output.WriteLine("Review the SQL, then apply it with goose.");
            return 0;
        }
        catch (Exception ex)
        {
            error.WriteLine(Unwrap(ex).Message);
            return 1;
        }
    }

    private static MigrationBucketSettings? ResolveBucketSettings(
        MigrationToolSettings settings,
        int? cliBucketId,
        MigrationBucketMode? cliBucketMode,
        string? cliGlobalMigrationDirectory)
    {
        var factoryBucket = settings.Bucket;
        if (factoryBucket is null && cliBucketId is null && cliBucketMode is null && cliGlobalMigrationDirectory is null)
            return null;

        if (cliBucketMode is not null && factoryBucket is not null && cliBucketMode != factoryBucket.Mode)
            throw new InvalidOperationException(
                $"Conflicting sharded settings: the design-time factory selects mode '{factoryBucket.Mode}' but --bucket-mode selects '{cliBucketMode}'.");
        if (cliBucketId is not null && factoryBucket is not null && cliBucketId != factoryBucket.BucketId)
            throw new InvalidOperationException(
                $"Conflicting sharded settings: the design-time factory selects bucket ID {factoryBucket.BucketId} but --bucket selects {cliBucketId}.");
        if (cliGlobalMigrationDirectory is not null && factoryBucket?.GlobalMigrationDirectory is not null
            && !string.Equals(cliGlobalMigrationDirectory, factoryBucket.GlobalMigrationDirectory, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Conflicting sharded settings: the design-time factory selects global migration directory '{factoryBucket.GlobalMigrationDirectory}' but --global-migration-directory selects '{cliGlobalMigrationDirectory}'.");

        var mode = cliBucketMode ?? factoryBucket?.Mode;
        if (mode is null)
        {
            if (cliGlobalMigrationDirectory is not null)
                throw new InvalidOperationException(
                    "Settings conflict: --global-migration-directory is valid only with mixed-upgrade mode; pass --bucket-mode mixed-upgrade and --bucket <id>.");
            mode = MigrationBucketMode.Variant;
        }

        var bucketId = cliBucketId ?? factoryBucket?.BucketId;
        if (bucketId is null)
            throw new InvalidOperationException(
                $"Sharded mode '{mode}' requires a bucket ID: pass --bucket <id> or set MigrationBucketSettings.BucketId in the design-time factory.");

        var globalDirectory = cliGlobalMigrationDirectory ?? factoryBucket?.GlobalMigrationDirectory;
        if (mode == MigrationBucketMode.MixedUpgrade)
        {
            if (string.IsNullOrWhiteSpace(globalDirectory))
                throw new InvalidOperationException(
                    "Mixed bucket upgrade mode requires a separate global migration directory: pass --global-migration-directory <path> or set MigrationBucketSettings.GlobalMigrationDirectory in the design-time factory.");
        }
        else if (globalDirectory is not null)
        {
            throw new InvalidOperationException(
                "Settings conflict: a global migration directory is valid only with mixed-upgrade mode.");
        }

        return new MigrationBucketSettings(mode.Value, bucketId.Value, mode == MigrationBucketMode.MixedUpgrade ? globalDirectory : null);
    }

    private static MigrationDesignTime LoadFactory(string assemblyPath, string? factoryTypeName)
    {
        var fullPath = Path.GetFullPath(assemblyPath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Application assembly not found: '{assemblyPath}'.", assemblyPath);

        if (HookedResolvers.Add(fullPath))
        {
            var resolver = new AssemblyDependencyResolver(fullPath);
            AssemblyLoadContext.Default.Resolving += (_, name) =>
            {
                var resolved = resolver.ResolveAssemblyToPath(name);
                return resolved is null ? null : AssemblyLoadContext.Default.LoadFromAssemblyPath(resolved);
            };
        }

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
        if (factoryTypeName is null)
        {
            var selectedType = SelectFactoryType(assembly, assemblyPath);
            return CreateDesignTime(selectedType, selectedType.FullName ?? selectedType.Name);
        }

        var factoryType = assembly.GetType(factoryTypeName, throwOnError: false)
            ?? throw new InvalidOperationException(
                $"Factory type '{factoryTypeName}' was not found in '{assemblyPath}'.");
        return CreateDesignTime(factoryType, factoryTypeName);
    }

    private static Type SelectFactoryType(Assembly assembly, string assemblyPath)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            var loaderMessages = ex.LoaderExceptions
                .Where(exception => exception is not null)
                .Select(exception => exception!.Message)
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var details = loaderMessages.Length == 0 ? ex.Message : string.Join(" ", loaderMessages);
            throw new InvalidOperationException(
                $"Failed to load types from assembly '{assemblyPath}': {details}", ex);
        }

        var candidates = types
            .Where(IsEligibleFactoryType)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();
        if (candidates.Length == 0)
            throw new InvalidOperationException(
                $"No eligible IMigrationDesignTimeFactory was found in '{assemblyPath}'. " +
                "The factory must be a public concrete class with a public parameterless constructor that implements IMigrationDesignTimeFactory.");
        if (candidates.Length > 1)
        {
            var names = string.Join(
                Environment.NewLine,
                candidates.Select(type => $"  {type.FullName ?? type.Name}"));
            throw new InvalidOperationException(
                $"Multiple eligible IMigrationDesignTimeFactory types were found in '{assemblyPath}':{Environment.NewLine}" +
                $"{names}{Environment.NewLine}" +
                "Specify the factory with --factory <full type name>.");
        }

        return candidates[0];
    }

    private static bool IsEligibleFactoryType(Type type) =>
        type.IsVisible
        && type.IsClass
        && !type.IsAbstract
        && !type.ContainsGenericParameters
        && typeof(IMigrationDesignTimeFactory).IsAssignableFrom(type)
        && type.GetConstructor(Type.EmptyTypes) is not null;

    private static MigrationDesignTime CreateDesignTime(Type factoryType, string factoryTypeName)
    {
        if (Activator.CreateInstance(factoryType) is not IMigrationDesignTimeFactory factory)
            throw new InvalidOperationException(
                $"Factory type '{factoryTypeName}' must implement IMigrationDesignTimeFactory and have a parameterless constructor.");
        return factory.CreateMigrationDesignTime()
            ?? throw new InvalidOperationException($"Factory '{factoryTypeName}' returned no design-time settings.");
    }

    private static void WriteNew(string path, string content)
    {
        using var writer = new StreamWriter(File.Open(path, FileMode.CreateNew));
        writer.Write(content);
    }

    private static Exception Unwrap(Exception exception)
    {
        while (exception is TargetInvocationException && exception.InnerException is not null)
            exception = exception.InnerException;
        return exception;
    }
}
