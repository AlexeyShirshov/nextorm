using NextORM.Core;

namespace Alpha.Arbitrary.Naming;

public sealed class ThrowingAlphaFactory : IMigrationDesignTimeFactory
{
    public ThrowingAlphaFactory() => throw new InvalidOperationException("alpha constructor invoked");

    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}
