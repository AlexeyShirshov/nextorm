namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #625 PostgreSQL lane: executes every inherited <see cref="Issue625LiveBase"/> fact
/// against the live PostgreSQL provider (QLN-002/003-PG, DMP-002-PG, DOB-001/003/004/005-PG;
/// QLN-001-PG keeps its previously mapped method and also runs here).
/// </summary>
public sealed class Postgres625LiveTests : Issue625LiveBase
{
    protected override ITestProvider Provider => PostgresTestProvider.Instance;
}
