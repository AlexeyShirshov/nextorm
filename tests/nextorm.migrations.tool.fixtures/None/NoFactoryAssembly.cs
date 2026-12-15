using NextORM.Core;

namespace NoCandidates.DesignSpace;

public static class DependencyProbe
{
    public static Type EligibleFactoryType => typeof(Oddly.Named.DesignSpace.ZebraFactory);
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
