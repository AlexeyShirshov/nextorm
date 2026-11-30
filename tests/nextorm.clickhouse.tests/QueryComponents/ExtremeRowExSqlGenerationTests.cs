using NextORM.Core;
using NextORM.Extensions.ProviderTests;

namespace NextORM.ClickHouse.Tests.QueryComponents;

public sealed class ExtremeRowExSqlGenerationTests : ExtremeRowExSqlGenerationTestsBase
{
    protected override IDataContext CreateContext() => ClickHouseTestContext.CreateClickHouse();
}
