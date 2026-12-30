using NextORM.Core;
using NextORM.QueryComponents.ProviderTests;

namespace NextORM.MariaDb.Tests.QueryComponents;

public sealed class ExternalSelectWhereSqlGenerationTests : ExternalSelectWhereSqlGenerationTestsBase
{
    protected override IDataSession CreateContext() => MariaDbTestContext.Create();
}
