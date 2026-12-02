using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class BatchTableVariableDialectTests
{
    [Fact]
    public void RejectsTableVariablesOnSqlite()
    {
        using var ctx = SqliteTestContext.Create();
        FluentActions.Invoking(() => ctx.CreateBatchBuilder().DeclareTableVariable<ISimpleEntity>("r"))
            .Should().Throw<NotSupportedException>().WithMessage("*require SQL Server*");
    }
}
