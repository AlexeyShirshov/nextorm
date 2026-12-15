using NextORM.Core;

namespace Zeta.Other.Namespace;

public sealed class ThrowingZetaFactory : IMigrationDesignTimeFactory
{
    public ThrowingZetaFactory() => throw new InvalidOperationException("zeta constructor invoked");

    public MigrationDesignTime CreateMigrationDesignTime() => throw new NotSupportedException();
}
