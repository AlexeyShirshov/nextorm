namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class RowNumberingPostgresLiveTests : RowNumberingLiveSuiteBase
{
    protected override ITestProvider Provider => PostgresTestProvider.Instance;
}
