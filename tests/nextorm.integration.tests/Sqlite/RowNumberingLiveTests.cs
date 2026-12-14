namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class RowNumberingLiveTests : RowNumberingLiveSuiteBase
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;
}
