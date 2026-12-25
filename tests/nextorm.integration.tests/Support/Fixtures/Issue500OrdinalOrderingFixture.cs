using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>Issue #500 live row: one group key and a case-distinguishing string key.</summary>
[SqlTable("i500_ordinal_live")]
public interface II500OrdinalLiveRow
{
    [Key]
    [Column("id")]
    int Id { get; set; }

    [Column("grp")]
    string? Grp { get; set; }

    [Column("name")]
    string? Name { get; set; }
}

/// <summary>
/// Issue #500 (P02) live scenario body: ordinal string ordering must execute on a real server for
/// every opted-in provider, not only render. The three seeded names separate the two explicit
/// comparisons on every engine: ordinal (binary/code-point) orders <c>B, C, a</c>, while
/// ordinal-ignore-case orders <c>a, B, C</c>; the assertions are by row id in the same execution for
/// the primary-key form and for the subsequent-key (<c>ThenBy</c>) form. The fixture owns and drops
/// its own table, so it never depends on the shared seed data.
/// </summary>
internal static class Issue500OrdinalOrderingFixture
{
    internal const string Table = "i500_ordinal_live";

    internal static void Reset(IDataContext ctx)
    {
        var dialect = ((DataContext)ctx).Dialect;

        Exec(ctx, $"drop table if exists {Table}");
        Exec(ctx, $"create table {Table} (" +
                  $"id {IntType(dialect)}, " +
                  $"grp {TextType(dialect)}, " +
                  $"name {TextType(dialect)}){EngineSuffix(dialect)}");

        Exec(ctx, $"insert into {Table} (id, grp, name) values " +
                  "(1, 'g', 'a'), (2, 'g', 'B'), (3, 'g', 'C')");
    }

    internal static void Cleanup(IDataContext ctx) => Exec(ctx, $"drop table if exists {Table}");

    /// <summary>Both explicit modes on the primary sort key, asserted by row id.</summary>
    internal static void PrimaryKeyBothModes(IDataContext ctx)
    {
        Reset(ctx);
        try
        {
            var e = ctx.From<II500OrdinalLiveRow>();

            e.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Id).ToList()
                .Should().Equal(2, 3, 1);
            e.OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => x.Id).ToList()
                .Should().Equal(1, 2, 3);
        }
        finally
        {
            Cleanup(ctx);
        }
    }

    /// <summary>Both explicit modes on the subsequent (ThenBy) sort key, asserted by row id.</summary>
    internal static void SubsequentKeyBothModes(IDataContext ctx)
    {
        Reset(ctx);
        try
        {
            var e = ctx.From<II500OrdinalLiveRow>();

            e.OrderBy(x => x.Grp).ThenBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Id).ToList()
                .Should().Equal(2, 3, 1);
            e.OrderBy(x => x.Grp).ThenBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => x.Id).ToList()
                .Should().Equal(1, 2, 3);
        }
        finally
        {
            Cleanup(ctx);
        }
    }

    private static string IntType(ISqlDialect dialect) => dialect.GetType().Name switch
    {
        "SqlServerDialect" => "int",
        "MySqlDialect" or "MariaDbDialect" => "int",
        "ClickHouseDialect" => "Int32",
        _ => "integer",
    };

    private static string TextType(ISqlDialect dialect) => dialect.GetType().Name switch
    {
        "SqlServerDialect" => "nvarchar(16)",
        "MySqlDialect" or "MariaDbDialect" => "varchar(16)",
        "ClickHouseDialect" => "String",
        _ => "text",
    };

    private static string EngineSuffix(ISqlDialect dialect) =>
        dialect.GetType().Name == "ClickHouseDialect" ? " engine = Memory" : string.Empty;

    private static void Exec(IDataContext ctx, string sql)
    {
        var dataContext = (DataContext)ctx;
        dataContext.EnsureConnectionOpen();
        using var command = dataContext.CreateCommand(sql);
        command.ExecuteNonQuery();
    }
}
