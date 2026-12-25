using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// #653 (shared render path): a typed INSERT value that calls <c>SqlFunctions.*</c> renders the
/// server call inline on SQLite too, while a pure CLR value expression keeps folding to a bound
/// parameter (the client fold would have produced the constant <c>5</c> for <c>2 + 3</c>).
/// </summary>
public class InsertServerExpressionTests
{
    [Fact]
    public void Value_SqliteHexExpression_ShouldRenderInlineServerCall()
    {
        using var ctx = SqliteTestContext.Create();

        ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Name, x => SqlFunctions.Sqlite.hex("a"))
            .ToSql()
            .Should().Be("insert into insert_entity (name) values (hex('a'))");
    }

    [Fact]
    public void Value_PureClrExpression_ShouldStillFoldToParameter()
    {
        using var ctx = SqliteTestContext.Create();

        ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Age, x => 2 + 3)
            .ToSql()
            .Should().Be("insert into insert_entity (age) values ($p0)");
    }
}
