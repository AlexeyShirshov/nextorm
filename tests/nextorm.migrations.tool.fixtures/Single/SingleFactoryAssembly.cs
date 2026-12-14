using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

namespace Oddly.Named.DesignSpace;

public sealed class ZebraFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;

    public static string SnapshotDirectory { get; set; } = string.Empty;

    public static Type[] Models { get; set; } = [typeof(SingleFixtureModel)];

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder(),
        Models,
        new MigrationToolSettings(MigrationProviderKind.Sqlite, MigrationDirectory, SnapshotDirectory));
}

[Table("single_fixture_item")]
public sealed class SingleFixtureModel
{
    [Column("quantity")]
    public int Quantity { get; set; }
}

internal sealed class HiddenFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}

public abstract class AbstractFactory : IMigrationDesignTimeFactory
{
    public abstract MigrationDesignTime CreateMigrationDesignTime();
}

public class OpenGenericFactory<T> : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}

public sealed class NoParameterlessConstructorFactory : IMigrationDesignTimeFactory
{
    public NoParameterlessConstructorFactory(int value) => Value = value;

    public int Value { get; }

    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}

public sealed class PrivateParameterlessConstructorFactory : IMigrationDesignTimeFactory
{
    private PrivateParameterlessConstructorFactory()
    {
    }

    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}

public sealed class NotAFactory
{
    public NotAFactory()
    {
    }
}
