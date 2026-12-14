using System.Reflection;
using System.Runtime.Loader;
using NextORM.Core;
using NextORM.ClickHouse;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Migrations.Tool;

internal static class MigrationToolRunner
{
    private const string Usage =
        "Usage: nextorm-migrate --assembly <application.dll> --factory <full type name> [--check|--help]";

    private static readonly HashSet<string> HookedResolvers = new(StringComparer.Ordinal);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? assemblyPath = null;
        string? factoryTypeName = null;
        var checkOnly = false;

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
                case "--check":
                    checkOnly = true;
                    break;
                case "--help" or "-h":
                    output.WriteLine(Usage);
                    return 0;
                default:
                    error.WriteLine($"Unknown or incomplete argument '{args[i]}'.");
                    error.WriteLine(Usage);
                    return 1;
            }
        }

        if (string.IsNullOrWhiteSpace(assemblyPath) || string.IsNullOrWhiteSpace(factoryTypeName))
        {
            error.WriteLine("Both --assembly and --factory are required.");
            error.WriteLine(Usage);
            return 1;
        }

        try
        {
            var designTime = LoadFactory(assemblyPath, factoryTypeName);
            var settings = designTime.Settings;
            Directory.CreateDirectory(settings.MigrationDirectory);
            Directory.CreateDirectory(settings.SnapshotDirectory);

            var models = designTime.Models.ToArray();
            var generated = settings.Provider switch
            {
                MigrationProviderKind.Sqlite => SqliteMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.Postgres => PostgresMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.SqlServer => SqlServerMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.MySql => MySqlMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.MariaDb => MariaDbMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                MigrationProviderKind.ClickHouse => ClickHouseMigrationHistory.Generate(
                    designTime.Options, settings.MigrationDirectory, settings.SnapshotDirectory, settings.RemoveObjects, models),
                _ => throw new InvalidOperationException($"Unsupported migration provider '{settings.Provider}'."),
            };

            if (generated is null)
            {
                output.WriteLine("No schema changes: the model matches the latest snapshot.");
                return 0;
            }

            var migration = generated.Value;
            if (checkOnly)
            {
                output.WriteLine(
                    $"Schema changes are pending: version {migration.Version} would be generated. Run without --check to write it.");
                return 2;
            }

            var stem = migration.Version == 1 ? "00001_initial" : $"{migration.Version:D5}_migration";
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

    private static MigrationDesignTime LoadFactory(string assemblyPath, string factoryTypeName)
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
        var factoryType = assembly.GetType(factoryTypeName, throwOnError: false)
            ?? throw new InvalidOperationException(
                $"Factory type '{factoryTypeName}' was not found in '{assemblyPath}'.");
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
