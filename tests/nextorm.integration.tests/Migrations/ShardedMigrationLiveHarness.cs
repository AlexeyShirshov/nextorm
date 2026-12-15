using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Globalization;
using System.Text;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.Migrations.Tool;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[CollectionDefinition("ShardedMigrations", DisableParallelization = true)]
public sealed class ShardedMigrationsCollection
{
}

public sealed class ShardedLiveFactory : IMigrationDesignTimeFactory
{
    public static MigrationProviderKind Provider { get; set; }

    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public static Type[] Models { get; set; } = [];

    public static BucketPlacementMode PlacementMode { get; set; }

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        ShardedLiveSupport.BuildOptions(Provider, PlacementMode),
        Models,
        new MigrationToolSettings(Provider, MigrationDirectory, SnapshotDirectory));
}

internal static class ShardedLiveSupport
{
    internal static DataContextBuilder BuildOptions(MigrationProviderKind provider, BucketPlacementMode placement)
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
        var topology = new ShardTopology(128, placement);
        topology.AddShard("west", "Host=offline.invalid;Database=unused");
        return options.UseSharding(topology);
    }

    internal static (int Exit, string Stdout, string Stderr) RunCli(
        MigrationProviderKind provider,
        BucketPlacementMode placement,
        Type[] models,
        string migrationDirectory,
        string snapshotDirectory,
        MigrationBucketMode mode,
        int bucketId,
        params string[] extraArgs)
    {
        ShardedLiveFactory.Provider = provider;
        ShardedLiveFactory.PlacementMode = placement;
        ShardedLiveFactory.Models = models;
        ShardedLiveFactory.MigrationDirectory = migrationDirectory;
        ShardedLiveFactory.SnapshotDirectory = snapshotDirectory;

        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var args = new List<string>
        {
            "--assembly", typeof(ShardedLiveFactory).Assembly.Location,
            "--factory", typeof(ShardedLiveFactory).FullName!,
            "--bucket", bucketId.ToString(CultureInfo.InvariantCulture),
            "--bucket-mode", mode switch
            {
                MigrationBucketMode.Variant => "variant",
                MigrationBucketMode.SharedInitial => "shared-initial",
                MigrationBucketMode.MixedUpgrade => "mixed-upgrade",
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
            },
        };
        args.AddRange(extraArgs);
        var exit = MigrationToolRunner.Run(args.ToArray(), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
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
}

public sealed record LiveBucketRow(int Id, string Description, string? ExternalRef);

public abstract class ShardedLiveDatabase : IDisposable
{
    private DbConnection? _connection;

    protected ShardedLiveDatabase(string connectionString)
    {
        ConnectionString = connectionString;
        Root = Directory.CreateTempSubdirectory("nextorm532-live-").FullName;
        Migrations = Path.Combine(Root, "migrations");
        Snapshots = Path.Combine(Root, "snapshots");
        Globals = Path.Combine(Root, "globals");
    }

    protected ShardedLiveDatabase()
    {
        ConnectionString = string.Empty;
        Root = Directory.CreateTempSubdirectory("nextorm532-live-").FullName;
        Migrations = Path.Combine(Root, "migrations");
        Snapshots = Path.Combine(Root, "snapshots");
        Globals = Path.Combine(Root, "globals");
    }

    public const string BucketTable = "migr532_ledger_entries";
    public const string GlobalTable = "migr532_ledger_categories";
    public const string SentinelTable = "sentinel_migr532";
    public const string SentinelValue = "sentinel-ok";
    public const int BucketA = 52;
    public const int BucketB = 53;

    public abstract MigrationProviderKind Provider { get; }
    public abstract BucketPlacementMode PlacementMode { get; }

    public string ConnectionString { get; protected set; }
    public string Root { get; }
    public string Migrations { get; }
    public string Snapshots { get; }
    public string Globals { get; }

    protected DbConnection Connection
    {
        get
        {
            if (_connection is null)
            {
                _connection = OpenBaseConnection();
                _connection.Open();
            }
            return _connection;
        }
    }

    public abstract void Provision();
    public abstract void Cleanup();
    public abstract IReadOnlyList<string> CaptureInventory();
    public abstract IReadOnlyList<string> ReadBucketColumns(int bucket);
    public abstract IReadOnlyList<string> ReadGlobalColumns();
    public abstract IReadOnlyList<string> BucketScopeTables(int bucket);

    public string ConcreteBucketToken(int bucket) => Provider == MigrationProviderKind.Sqlite
        ? $"{BucketTable}_{bucket}"
        : $"bucket_{bucket}";

    public string TemplateToken() => Provider == MigrationProviderKind.Sqlite
        ? $"{BucketTable}_${{BUCKET}}"
        : "bucket_${BUCKET}";

    public virtual IReadOnlyList<string> ExpectedBucketScopeTables(int bucket) => [BucketTable];

    protected abstract DbConnection OpenBaseConnection();
    protected abstract DbConnection OpenAdminConnection();
    protected abstract string QualifiedBucketTable(int bucket);
    protected abstract string QualifiedGlobalTable();
    protected abstract string QuoteIdentifier(string name);

    public string? ReadSentinel() => QueryScalar($"SELECT val FROM {SentinelTable}");

    public IReadOnlyList<LiveBucketRow> ReadBucketRows(int bucket, bool includeExternalRef)
    {
        var sql = $"SELECT {QuoteIdentifier("entry_id")}, {QuoteIdentifier("description")}"
            + (includeExternalRef ? $", {QuoteIdentifier("external_ref")}" : string.Empty)
            + $" FROM {QualifiedBucketTable(bucket)} ORDER BY {QuoteIdentifier("entry_id")}";
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<LiveBucketRow>();
        while (reader.Read())
        {
            var id = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
            var description = Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture) ?? string.Empty;
            string? externalRef = null;
            if (includeExternalRef && !reader.IsDBNull(2))
                externalRef = Convert.ToString(reader.GetValue(2), CultureInfo.InvariantCulture);
            rows.Add(new LiveBucketRow(id, description, externalRef));
        }
        return rows;
    }

    public void InsertBucketRow(int bucket, int id, string description, string? externalRef, bool includeExternalRef)
    {
        var columns = $"{QuoteIdentifier("entry_id")}, {QuoteIdentifier("description")}"
            + (includeExternalRef ? $", {QuoteIdentifier("external_ref")}" : string.Empty);
        var values = $"{id}, '{EscapeLiteral(description)}'"
            + (includeExternalRef ? externalRef is null ? ", NULL" : $", '{EscapeLiteral(externalRef)}'" : string.Empty);
        ExecuteOn(Connection, $"INSERT INTO {QualifiedBucketTable(bucket)} ({columns}) VALUES ({values})");
    }

    public void Execute(string sql, int? bucket)
    {
        foreach (var statement in SplitStatements(sql, bucket))
            ExecuteOn(Connection, statement);
    }

    public void ExecuteOnBase(string sql) => ExecuteOn(Connection, sql);

    protected IReadOnlyList<string> QueryStrings(string sql)
    {
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
            values.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture) ?? string.Empty);
        return values;
    }

    protected string? QueryScalar(string sql)
    {
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    protected static void ExecuteOn(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    protected static void EnsureClosedAndClearPools(DbConnection connection)
    {
        var type = connection.GetType();
        try
        {
            var clear = type.GetMethod("ClearAllPools", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            clear?.Invoke(null, null);
        }
        catch
        {
            // Pool cleanup is best effort; connection-specific fixtures also disable pooling.
        }
    }

    protected static string EscapeLiteral(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    protected static IReadOnlyList<string> SplitStatements(string sql, int? bucket)
    {
        var text = sql.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (bucket is { } bucketId)
        {
            text = text.Replace("${BUCKET}", bucketId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
        else if (text.Contains("${BUCKET}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("SQL contains an unsubstituted ${BUCKET} placeholder.");
        }

        var code = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            if (line.TrimStart().StartsWith("--", StringComparison.Ordinal))
                continue;
            code.Append(line).Append('\n');
        }

        var statements = new List<string>();
        var current = new StringBuilder();
        char? endQuote = null;
        var content = code.ToString();
        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (endQuote is { } closing)
            {
                current.Append(character);
                if (character == closing)
                    endQuote = null;
                continue;
            }
            if (character is '\'' or '"' or '`')
            {
                endQuote = character;
                current.Append(character);
            }
            else if (character == '[')
            {
                endQuote = ']';
                current.Append(character);
            }
            else if (character == ';')
            {
                Flush();
            }
            else
            {
                current.Append(character);
            }
        }
        Flush();

        void Flush()
        {
            var statement = current.ToString().Trim();
            current.Clear();
            if (statement.Length != 0)
                statements.Add(statement);
        }

        return statements;
    }

    public void Dispose()
    {
        try
        {
            if (_connection is not null)
            {
                try { _connection.Close(); } catch { }
                try { _connection.Dispose(); } catch { }
                _connection = null;
            }
            Cleanup();
        }
        finally
        {
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

internal static class ShardedLiveScenarios
{
    public static void Variant(ShardedLiveDatabase db)
    {
        db.Provision();
        var inventory = db.CaptureInventory();
        var sentinel = db.ReadSentinel();
        sentinel.Should().Be(ShardedLiveDatabase.SentinelValue);

        var initial = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntry)],
            db.Migrations, db.Snapshots, MigrationBucketMode.Variant, ShardedLiveDatabase.BucketA);
        initial.Exit.Should().Be(0, initial.Stderr);
        initial.Stdout.Should().Contain("Generated version 1");
        var initialSql = File.ReadAllText(Path.Combine(db.Migrations, "00001_initial.sql"));
        var initialSnapshot = Path.Combine(db.Snapshots, "00001_initial.snapshot.json");
        File.Exists(initialSnapshot).Should().BeTrue();
        initialSql.Should().Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketA));
        initialSql.Should().Contain(ShardedLiveDatabase.BucketTable);
        File.ReadAllText(initialSnapshot).Should().Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketA));

        db.Execute(initialSql, bucket: null);
        db.BucketScopeTables(ShardedLiveDatabase.BucketA).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketA));
        db.ReadBucketColumns(ShardedLiveDatabase.BucketA).Should().Contain("entry_id").And.Contain("description");
        db.InsertBucketRow(ShardedLiveDatabase.BucketA, 1, "bucket-52-initial", null, includeExternalRef: false);

        var otherMigrations = Path.Combine(db.Root, "history-53", "migrations");
        var otherSnapshots = Path.Combine(db.Root, "history-53", "snapshots");
        var other = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntry)],
            otherMigrations, otherSnapshots, MigrationBucketMode.Variant, ShardedLiveDatabase.BucketB);
        other.Exit.Should().Be(0, other.Stderr);
        other.Stdout.Should().Contain("Generated version 1");
        var otherSql = File.ReadAllText(Path.Combine(otherMigrations, "00001_initial.sql"));
        otherSql.Should().Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketB));
        File.ReadAllText(Path.Combine(otherSnapshots, "00001_initial.snapshot.json"))
            .Should().Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketB));
        db.Execute(otherSql, bucket: null);
        db.BucketScopeTables(ShardedLiveDatabase.BucketB).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketB));
        db.InsertBucketRow(ShardedLiveDatabase.BucketB, 2, "bucket-53-initial", null, includeExternalRef: false);

        db.ReadBucketRows(ShardedLiveDatabase.BucketA, includeExternalRef: false)
            .Should().Equal(new LiveBucketRow(1, "bucket-52-initial", null));
        db.ReadBucketRows(ShardedLiveDatabase.BucketB, includeExternalRef: false)
            .Should().Equal(new LiveBucketRow(2, "bucket-53-initial", null));

        var next = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntryUpgraded)],
            db.Migrations, db.Snapshots, MigrationBucketMode.Variant, ShardedLiveDatabase.BucketA);
        next.Exit.Should().Be(0, next.Stderr);
        next.Stdout.Should().Contain("Generated version 2");
        var upgradeSql = File.ReadAllText(Path.Combine(db.Migrations, "00002_migration.sql"));
        upgradeSql.Should().Contain("external_ref").And.Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketA));
        File.ReadAllText(Path.Combine(db.Snapshots, "00002_migration.snapshot.json"))
            .Should().Contain("external_ref").And.Contain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketA));
        db.Execute(upgradeSql, bucket: null);

        db.ReadBucketRows(ShardedLiveDatabase.BucketA, includeExternalRef: true)
            .Should().Equal(new LiveBucketRow(1, "bucket-52-initial", null));
        db.ReadBucketColumns(ShardedLiveDatabase.BucketA).Should().Contain("external_ref");
        db.ReadBucketColumns(ShardedLiveDatabase.BucketB).Should().NotContain("external_ref");
        db.ReadBucketRows(ShardedLiveDatabase.BucketB, includeExternalRef: false)
            .Should().Equal(new LiveBucketRow(2, "bucket-53-initial", null));

        var historyBefore = ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots);
        var unchanged = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntryUpgraded)],
            db.Migrations, db.Snapshots, MigrationBucketMode.Variant, ShardedLiveDatabase.BucketA);
        unchanged.Exit.Should().Be(0, unchanged.Stderr);
        unchanged.Stdout.Should().Contain("No schema changes");
        ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots).Should().Equal(historyBefore);

        db.CaptureInventory().Should().Equal(inventory);
        db.ReadSentinel().Should().Be(sentinel);
    }

    public static void SharedInitial(ShardedLiveDatabase db)
    {
        db.Provision();
        var inventory = db.CaptureInventory();
        var sentinel = db.ReadSentinel();
        sentinel.Should().Be(ShardedLiveDatabase.SentinelValue);

        var initial = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntry)],
            db.Migrations, db.Snapshots, MigrationBucketMode.SharedInitial, ShardedLiveDatabase.BucketA);
        initial.Exit.Should().Be(0, initial.Stderr);
        initial.Stdout.Should().Contain("Generated version 1");
        var sqlPath = Path.Combine(db.Migrations, "00001_initial.sql");
        var snapshotPath = Path.Combine(db.Snapshots, "00001_initial.snapshot.json");
        var sql = File.ReadAllText(sqlPath);
        var snapshot = File.ReadAllText(snapshotPath);
        sql.Should().Contain("${BUCKET}").And.Contain("-- +goose envsub on");
        snapshot.Should().Contain(db.TemplateToken()).And.NotContain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketA))
            .And.NotContain(db.ConcreteBucketToken(ShardedLiveDatabase.BucketB));
        var tree = ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots);

        var unchanged = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntry)],
            db.Migrations, db.Snapshots, MigrationBucketMode.SharedInitial, ShardedLiveDatabase.BucketB);
        unchanged.Exit.Should().Be(0, unchanged.Stderr);
        unchanged.Stdout.Should().Contain("No schema changes");
        ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots).Should().Equal(tree);

        db.Execute(sql, ShardedLiveDatabase.BucketA);
        db.Execute(sql, ShardedLiveDatabase.BucketB);
        db.BucketScopeTables(ShardedLiveDatabase.BucketA).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketA));
        db.BucketScopeTables(ShardedLiveDatabase.BucketB).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketB));
        db.ReadBucketColumns(ShardedLiveDatabase.BucketA).Should().Contain("entry_id").And.Contain("description");
        db.ReadBucketColumns(ShardedLiveDatabase.BucketB).Should().Contain("entry_id").And.Contain("description");

        db.InsertBucketRow(ShardedLiveDatabase.BucketA, 1, "shared-52", null, includeExternalRef: false);
        db.InsertBucketRow(ShardedLiveDatabase.BucketB, 2, "shared-53", null, includeExternalRef: false);
        db.ReadBucketRows(ShardedLiveDatabase.BucketA, includeExternalRef: false)
            .Should().Equal(new LiveBucketRow(1, "shared-52", null));
        db.ReadBucketRows(ShardedLiveDatabase.BucketB, includeExternalRef: false)
            .Should().Equal(new LiveBucketRow(2, "shared-53", null));

        db.CaptureInventory().Should().Equal(inventory);
        db.ReadSentinel().Should().Be(sentinel);
    }

    public static void MixedUpgrade(ShardedLiveDatabase db)
    {
        db.Provision();
        var inventory = db.CaptureInventory();
        var sentinel = db.ReadSentinel();
        sentinel.Should().Be(ShardedLiveDatabase.SentinelValue);

        var initial = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode, [typeof(LiveShardedBucketEntry)],
            db.Migrations, db.Snapshots, MigrationBucketMode.SharedInitial, ShardedLiveDatabase.BucketA);
        initial.Exit.Should().Be(0, initial.Stderr);
        var initialSqlPath = Path.Combine(db.Migrations, "00001_initial.sql");
        var initialSnapshotPath = Path.Combine(db.Snapshots, "00001_initial.snapshot.json");
        var initialSql = File.ReadAllText(initialSqlPath);
        db.Execute(initialSql, ShardedLiveDatabase.BucketA);
        db.Execute(initialSql, ShardedLiveDatabase.BucketB);
        db.InsertBucketRow(ShardedLiveDatabase.BucketA, 1, "before-mixed-52", null, includeExternalRef: false);
        db.InsertBucketRow(ShardedLiveDatabase.BucketB, 2, "before-mixed-53", null, includeExternalRef: false);
        var initialSqlBytes = File.ReadAllBytes(initialSqlPath);
        var initialSnapshotBytes = File.ReadAllBytes(initialSnapshotPath);

        var mixed = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode,
            [typeof(LiveShardedGlobalCategory), typeof(LiveShardedBucketEntryUpgraded)],
            db.Migrations, db.Snapshots, MigrationBucketMode.MixedUpgrade, ShardedLiveDatabase.BucketA,
            "--global-migration-directory", db.Globals);
        mixed.Exit.Should().Be(0, mixed.Stderr);
        mixed.Stdout.Should().Contain("Generated version 2");
        var globalSqlPath = Path.Combine(db.Globals, "00002_mixed.sql");
        var bucketSqlPath = Path.Combine(db.Migrations, "00002_mixed.sql");
        var mixedSnapshotPath = Path.Combine(db.Snapshots, "00002_mixed.snapshot.json");
        File.Exists(globalSqlPath).Should().BeTrue();
        File.Exists(bucketSqlPath).Should().BeTrue();
        File.Exists(mixedSnapshotPath).Should().BeTrue();
        var globalSql = File.ReadAllText(globalSqlPath);
        var bucketSql = File.ReadAllText(bucketSqlPath);
        var mixedSnapshot = File.ReadAllText(mixedSnapshotPath);
        globalSql.Should().Contain(ShardedLiveDatabase.GlobalTable);
        bucketSql.Should().Contain("${BUCKET}").And.Contain("external_ref").And.Contain("-- +goose envsub on");
        mixedSnapshot.Should().Contain(db.TemplateToken())
            .And.Contain(ShardedLiveDatabase.GlobalTable)
            .And.Contain("external_ref");
        File.ReadAllBytes(initialSqlPath).Should().Equal(initialSqlBytes);
        File.ReadAllBytes(initialSnapshotPath).Should().Equal(initialSnapshotBytes);

        db.Execute(globalSql, bucket: null);
        db.Execute(bucketSql, ShardedLiveDatabase.BucketA);
        db.Execute(bucketSql, ShardedLiveDatabase.BucketB);

        db.ReadGlobalColumns().Should().Contain("category_id").And.Contain("title");
        db.BucketScopeTables(ShardedLiveDatabase.BucketA).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketA));
        db.BucketScopeTables(ShardedLiveDatabase.BucketB).Should().Equal(db.ExpectedBucketScopeTables(ShardedLiveDatabase.BucketB));
        db.ReadBucketColumns(ShardedLiveDatabase.BucketA).Should().Contain("external_ref");
        db.ReadBucketColumns(ShardedLiveDatabase.BucketB).Should().Contain("external_ref");
        db.ReadBucketRows(ShardedLiveDatabase.BucketA, includeExternalRef: true)
            .Should().Equal(new LiveBucketRow(1, "before-mixed-52", null));
        db.ReadBucketRows(ShardedLiveDatabase.BucketB, includeExternalRef: true)
            .Should().Equal(new LiveBucketRow(2, "before-mixed-53", null));

        var historyBefore = ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots, db.Globals);
        var unchangedDryRun = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode,
            [typeof(LiveShardedGlobalCategory), typeof(LiveShardedBucketEntryUpgraded)],
            db.Migrations, db.Snapshots, MigrationBucketMode.MixedUpgrade, ShardedLiveDatabase.BucketA,
            "--dry-run", "--global-migration-directory", db.Globals);
        unchangedDryRun.Exit.Should().Be(0, unchangedDryRun.Stderr);
        unchangedDryRun.Stdout.Should().Contain("No schema changes");
        unchangedDryRun.Stderr.Should().BeEmpty();
        ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots, db.Globals).Should().Equal(historyBefore);

        var repeat = ShardedLiveSupport.RunCli(
            db.Provider, db.PlacementMode,
            [typeof(LiveShardedGlobalCategory), typeof(LiveShardedBucketEntryUpgraded)],
            db.Migrations, db.Snapshots, MigrationBucketMode.MixedUpgrade, ShardedLiveDatabase.BucketA,
            "--global-migration-directory", db.Globals);
        repeat.Exit.Should().Be(0, repeat.Stderr);
        repeat.Stdout.Should().Contain("No schema changes");
        repeat.Stderr.Should().BeEmpty();
        ShardedLiveSupport.CaptureTree(db.Migrations, db.Snapshots, db.Globals).Should().Equal(historyBefore);
        Directory.GetFiles(db.Globals).Select(Path.GetFileName).Order().Should().Equal("00002_mixed.sql");
        Directory.GetFiles(db.Migrations).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.sql", "00002_mixed.sql");
        Directory.GetFiles(db.Snapshots).Select(Path.GetFileName).Order()
            .Should().Equal("00001_initial.snapshot.json", "00002_mixed.snapshot.json");

        db.CaptureInventory().Should().Equal(inventory);
        db.ReadSentinel().Should().Be(sentinel);
    }
}

[Table("migr532_ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class LiveShardedBucketEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";
}

[Table("migr532_ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class LiveShardedBucketEntryUpgraded
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";

    [Column("external_ref")]
    public string? ExternalRef { get; set; }
}

[Table("migr532_ledger_categories")]
public sealed class LiveShardedGlobalCategory
{
    [Key]
    [Column("category_id")]
    public int Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";
}
