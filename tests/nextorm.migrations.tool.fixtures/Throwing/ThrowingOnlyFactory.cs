using NextORM.Core;

namespace Throwing.Only.Candidate;

public sealed class ThrowingOnlyFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public ThrowingOnlyFactory() => throw new InvalidOperationException("auto factory boom");

    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}
