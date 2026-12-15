namespace NextORM.Core;

/// <summary>Selects the sharded migration mode a design-time factory asks the tool to run.</summary>
public enum MigrationBucketMode
{
    /// <summary>Generates one migration history for a single bucket variant.</summary>
    Variant = 0,

    /// <summary>Generates one shared Initial SQL template and snapshot for all buckets.</summary>
    SharedInitial = 1,

    /// <summary>Generates one additive upgrade with separate global and bucket SQL streams.</summary>
    MixedUpgrade = 2,
}

/// <summary>Sharded migration settings for one migration set.</summary>
public sealed class MigrationBucketSettings
{
    /// <summary>Creates sharded migration settings for one bucket target.</summary>
    /// <param name="mode">The sharded mode the tool selects.</param>
    /// <param name="bucketId">The nonnegative 32-bit bucket ID used to project the bucket mapping.</param>
    /// <param name="globalMigrationDirectory">
    /// The directory for the global SQL stream in <see cref="MigrationBucketMode.MixedUpgrade"/> mode;
    /// <see langword="null"/> for the other modes.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode, or <paramref name="bucketId"/> is negative.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="globalMigrationDirectory"/> is missing for mixed bucket upgrades, or is set for another mode.
    /// </exception>
    public MigrationBucketSettings(MigrationBucketMode mode, int bucketId, string? globalMigrationDirectory = null)
    {
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown sharded migration mode.");
        if (bucketId < 0)
            throw new ArgumentOutOfRangeException(nameof(bucketId), bucketId, "A bucket ID must be a nonnegative 32-bit integer.");
        if (mode == MigrationBucketMode.MixedUpgrade)
        {
            if (string.IsNullOrWhiteSpace(globalMigrationDirectory))
                throw new ArgumentException(
                    "A global migration directory is required for mixed bucket upgrades.",
                    nameof(globalMigrationDirectory));
        }
        else if (globalMigrationDirectory is not null)
        {
            throw new ArgumentException(
                "A global migration directory is valid only for mixed bucket upgrades.",
                nameof(globalMigrationDirectory));
        }

        Mode = mode;
        BucketId = bucketId;
        GlobalMigrationDirectory = globalMigrationDirectory;
    }

    /// <summary>Gets the sharded mode the tool runs.</summary>
    public MigrationBucketMode Mode { get; }

    /// <summary>Gets the nonnegative 32-bit bucket ID used to project the bucket mapping.</summary>
    public int BucketId { get; }

    /// <summary>
    /// Gets the directory for the global SQL stream in <see cref="MigrationBucketMode.MixedUpgrade"/> mode,
    /// or <see langword="null"/> for the other modes.
    /// </summary>
    public string? GlobalMigrationDirectory { get; }
}
