using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

namespace Middle.Space;

public sealed class WorkingFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public static Type[] Models { get; set; } = [typeof(WorkingFixtureModel)];

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder(),
        Models,
        new MigrationToolSettings(MigrationProviderKind.Sqlite, MigrationDirectory, SnapshotDirectory));
}

[Table("working_fixture_item")]
public sealed class WorkingFixtureModel
{
    [Column("score")]
    public int Score { get; set; }
}
