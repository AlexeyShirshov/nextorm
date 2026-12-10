using System.Data.Common;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// #237 (T237) always-quoted contract of <see cref="SqlFunctions.Column{T}"/> on SQLite: the raw name
/// is quoted through the provider delimiter regardless of the command's <c>QuoteIdentifiers</c> option
/// (SQLite aliases keep their single-quoted form, which is the alias syntax, not the identifier one).
/// Full-SQL oracles over a placeholder connection string; no connection is opened.
/// </summary>
public class SqliteIdentifierSafetyTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None)).DbCommand.CommandText);

    /// <summary>Identifier quoting off: the by-name column is still one double-quoted identifier.</summary>
    [Fact]
    public void Column_UnquotedMode_QuotesTheRawName()
    {
        using var ctx = SqliteTestContext.Create();

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "name") }))
            .Should().Be("select \"name\" as 'C'\n from sales");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<int>(t, "1") }))
            .Should().Be("select \"1\" as 'C'\n from sales");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "with space") }))
            .Should().Be("select \"with space\" as 'C'\n from sales");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "order") }))
            .Should().Be("select \"order\" as 'C'\n from sales");
    }

    /// <summary>The dot, the provider delimiter and a SQL-looking payload stay inside one identifier.</summary>
    [Fact]
    public void Column_UnquotedMode_KeepsPunctuationInsideOneIdentifier()
    {
        using var ctx = SqliteTestContext.Create();

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "a.b") }))
            .Should().Be("select \"a.b\" as 'C'\n from sales");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "a\"b") }))
            .Should().Be("select \"a\"\"b\" as 'C'\n from sales");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "0+(SELECT COUNT(*) FROM sys.tables)") }))
            .Should().Be("select \"0+(SELECT COUNT(*) FROM sys.tables)\" as 'C'\n from sales");
    }

    /// <summary>
    /// A raw physical table name is emitted verbatim only while every dotted part is a plain
    /// identifier; a runtime name with punctuation is quoted part by part even with identifier
    /// quoting off, so it can never become SQL text.
    /// </summary>
    [Fact]
    public void From_UnquotedMode_QuotesOnlyNonSimpleTableNames()
    {
        using var ctx = SqliteTestContext.Create();

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = t.GetInt32("id") }))
            .Should().Be("select id\n from sales");

        SqlOf(ctx, ctx.From("main.sales").Select(t => new { C = t.GetInt32("id") }))
            .Should().Be("select id\n from main.sales");

        SqlOf(ctx, ctx.From("sales; drop table x").Select(t => new { C = t.GetInt32("id") }))
            .Should().Be("select id\n from \"sales; drop table x\"");

        SqlOf(ctx, ctx.From("main.sales\" ; drop").Select(t => new { C = t.GetInt32("id") }))
            .Should().Be("select id\n from \"main\".\"sales\"\" ; drop\"");
    }

    /// <summary>Identifier quoting on: the same single escaping pass for the column identifier.</summary>
    [Fact]
    public void Column_QuotedMode_QuotesTheNameExactlyOnce()
    {
        using var ctx = SqliteTestContext.CreateQuoted();

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "name") }))
            .Should().Be("select \"name\" as 'C'\n from \"sales\"");

        SqlOf(ctx, ctx.From("sales").Select(t => new { C = SqlFunctions.Column<string>(t, "a\"b") }))
            .Should().Be("select \"a\"\"b\" as 'C'\n from \"sales\"");
    }
}
