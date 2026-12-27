namespace NextORM.Core;

/// <summary>
/// Supplies the mapping options, models, and settings a migration tool needs at design time.
/// Implement this interface in the application that owns the models, expose a parameterless
/// public constructor, and point the tool at the implementation type.
/// </summary>
public interface IMigrationDesignTimeFactory
{
    /// <summary>Creates the design-time inputs from the application's own mapping configuration.</summary>
    /// <returns>The mapping options, target models, and generation settings.</returns>
    MigrationDesignTime CreateMigrationDesignTime();
}

/// <summary>
/// The design-time inputs for one migration generation: the application's mapping options, the
/// complete target model list, and where the generated artifacts belong.
/// </summary>
public sealed class MigrationDesignTime
{
    /// <summary>Creates design-time inputs from the application's mapping options and models.</summary>
    /// <param name="options">The same mapping options the application passes to its data context.</param>
    /// <param name="models">Every model type in the target migration set.</param>
    /// <param name="settings">The provider and directories for this migration set.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The model list is empty.</exception>
    public MigrationDesignTime(DataContextBuilder options, IReadOnlyList<Type> models, MigrationToolSettings settings)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(settings);
        if (models.Count == 0)
            throw new ArgumentException("At least one model type is required.", nameof(models));
        Options = options;
        Models = models;
        Settings = settings;
    }

    /// <summary>Gets the same mapping options the application passes to its data context.</summary>
    public DataContextBuilder Options { get; }

    /// <summary>Gets every model type in the target migration set.</summary>
    public IReadOnlyList<Type> Models { get; }

    /// <summary>Gets the provider and directories for this migration set.</summary>
    public MigrationToolSettings Settings { get; }
}

/// <summary>Selects the provider whose migration generator a tool calls.</summary>
public enum MigrationProviderKind
{
    /// <summary>SQLite migrations from <c>SqliteMigrationHistory</c>.</summary>
    Sqlite,

    /// <summary>PostgreSQL migrations from <c>PostgresMigrationHistory</c>.</summary>
    Postgres,

    /// <summary>SQL Server migrations from <c>SqlServerMigrationHistory</c>.</summary>
    SqlServer,

    /// <summary>MySQL migrations from <c>MySqlMigrationHistory</c>.</summary>
    MySql,

    /// <summary>MariaDB migrations from <c>MariaDbMigrationHistory</c>.</summary>
    MariaDb,

    /// <summary>ClickHouse migrations from <c>ClickHouseMigrationHistory</c>.</summary>
    ClickHouse,

    /// <summary>libSQL migrations from <c>LibSqlMigrationHistory</c>.</summary>
    LibSql,
}

/// <summary>Settings for one migration set: its provider, artifact directories, and removal opt-in.</summary>
public sealed class MigrationToolSettings
{
    /// <summary>Creates settings for one migration set.</summary>
    /// <param name="provider">The provider whose migration generator to call.</param>
    /// <param name="migrationDirectory">The directory that holds the versioned goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory that holds the paired schema snapshots.</param>
    /// <param name="removeObjects">Whether generation may emit removal migrations with data-loss warnings.</param>
    /// <exception cref="ArgumentException">A directory is empty or whitespace.</exception>
    public MigrationToolSettings(MigrationProviderKind provider, string migrationDirectory, string snapshotDirectory, bool removeObjects = false)
    {
        if (string.IsNullOrWhiteSpace(migrationDirectory))
            throw new ArgumentException("A migration directory is required.", nameof(migrationDirectory));
        if (string.IsNullOrWhiteSpace(snapshotDirectory))
            throw new ArgumentException("A snapshot directory is required.", nameof(snapshotDirectory));
        Provider = provider;
        MigrationDirectory = migrationDirectory;
        SnapshotDirectory = snapshotDirectory;
        RemoveObjects = removeObjects;
    }

    /// <summary>Gets the provider whose migration generator to call.</summary>
    public MigrationProviderKind Provider { get; }

    /// <summary>Gets the directory that holds the versioned goose SQL files.</summary>
    public string MigrationDirectory { get; }

    /// <summary>Gets the directory that holds the paired schema snapshots.</summary>
    public string SnapshotDirectory { get; }

    /// <summary>Gets whether generation may emit removal migrations with data-loss warnings.</summary>
    public bool RemoveObjects { get; }

    /// <summary>
    /// Gets the sharded mode, bucket target and optional global stream directory, or <see langword="null"/>
    /// for ordinary unsharded generation.
    /// </summary>
    public MigrationBucketSettings? Bucket { get; init; }

    /// <summary>
    /// Gets whether ordinary generation opts in to repeat-safe (idempotent) SQL for the operations the
    /// selected provider currently supports. The default is <see langword="false"/>, which preserves the
    /// existing unconditional SQL and history contracts. Enabling this option for an unsupported provider,
    /// mode or operation is an explicit generation error, never silently unguarded SQL. Snapshot-only
    /// generation emits no SQL and is unaffected.
    /// </summary>
    public bool Idempotent { get; init; }
}
