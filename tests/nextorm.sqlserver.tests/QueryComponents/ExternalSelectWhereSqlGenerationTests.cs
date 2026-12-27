using NextORM.Core;
using NextORM.QueryComponents.ProviderTests;

namespace NextORM.SqlServer.Tests.QueryComponents;

public sealed class ExternalSelectWhereSqlGenerationTests : ExternalSelectWhereSqlGenerationTestsBase
{
    protected override IDataSession CreateContext() => SqlServerTestContext.Create();
}
