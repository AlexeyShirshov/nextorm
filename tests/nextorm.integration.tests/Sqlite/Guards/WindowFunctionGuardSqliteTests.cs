using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Window-function facade execution and null-treatment guards against a real SQLite database:
/// every <c>CommonFunctions</c> window facade renders and computes over the seeded rows, the
/// explicit IGNORE/RESPECT NULLS modifiers refuse on this dialect, and modifier misuse (ranking
/// function, duplicated modifier) refuses before rendering.
/// </summary>
public sealed class WindowFunctionGuardSqliteTests : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public WindowFunctionGuardSqliteTests()
    {
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-window-guard-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE wrows (Id INTEGER PRIMARY KEY, Grp INTEGER NOT NULL, Val INTEGER NULL);
                INSERT INTO wrows VALUES (1, 1, 10), (2, 1, 20), (3, 1, 30), (4, 2, 40);
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void EveryWindowFacade_ComputesOverSeededRows()
    {
        var rows = _context.From<WRow>()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                RowNumber = SqlFunctions.Sql.row_number().Over(SqlFunctions.Sql.asc(() => x.Id)),
                Rank = SqlFunctions.Sql.rank().Over(SqlFunctions.Sql.asc(() => x.Val)),
                Dense = SqlFunctions.Sql.dense_rank().Over(SqlFunctions.Sql.asc(() => x.Val)),
                Tile = SqlFunctions.Sql.ntile(2).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Lag = SqlFunctions.Sql.lag(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Lead = SqlFunctions.Sql.lead(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                First = SqlFunctions.Sql.first_value(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Last = SqlFunctions.Sql.last_value(x.Val).Over(
                    SqlFunctions.Sql.asc(() => x.Id),
                    WindowFrame.Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow)),
                Nth = SqlFunctions.Sql.nth_value(x.Val, 2).Over(
                    SqlFunctions.Sql.asc(() => x.Id),
                    WindowFrame.Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow)),
                PercentRank = SqlFunctions.Sql.percent_rank().Over(SqlFunctions.Sql.asc(() => x.Val)),
                CumeDist = SqlFunctions.Sql.cume_dist().Over(SqlFunctions.Sql.asc(() => x.Val)),
                Sum = SqlFunctions.Sql.sum_over(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Avg = SqlFunctions.Sql.avg_over(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Min = SqlFunctions.Sql.min_over(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Max = SqlFunctions.Sql.max_over(x.Val).Over(SqlFunctions.Sql.asc(() => x.Id)),
                Count = SqlFunctions.Sql.count_over().Over(SqlFunctions.Sql.asc(() => x.Id))
            })
            .ToList();

        rows.Select(r => r.RowNumber).Should().Equal(1, 2, 3, 4);
        rows.Select(r => r.Rank).Should().Equal(1, 2, 3, 4);
        rows.Select(r => r.Dense).Should().Equal(1, 2, 3, 4);
        rows.Select(r => r.Tile).Should().Equal(1, 1, 2, 2);
        rows.Select(r => r.Lag).Should().Equal(new int?[] { null, 10, 20, 30 });
        rows.Select(r => r.Lead).Should().Equal(new int?[] { 20, 30, 40, null });
        rows.Select(r => r.First).Should().Equal(10, 10, 10, 10);
        rows.Select(r => r.Last).Should().Equal(10, 20, 30, 40);
        rows.Select(r => r.Nth).Should().Equal(new int?[] { null, 20, 20, 20 });
        rows.Select(r => r.PercentRank).Should().Equal(new double[] { 0.0, 1.0 / 3, 2.0 / 3, 1.0 });
        rows.Select(r => r.CumeDist).Should().Equal(new double[] { 0.25, 0.5, 0.75, 1.0 });
        rows.Select(r => r.Sum).Should().Equal(10, 30, 60, 100);
        rows.Select(r => r.Avg).Should().Equal(new double?[] { 10.0, 15.0, 20.0, 25.0 });
        rows.Select(r => r.Min).Should().Equal(10, 10, 10, 10);
        rows.Select(r => r.Max).Should().Equal(10, 20, 30, 40);
        rows.Select(r => r.Count).Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void NullTreatmentModifiers_RefuseOnThisDialect()
    {
        var source = _context.From<WRow>();
        var ignore = () => source.Select(x => SqlFunctions.Sql.lag(x.Val).IgnoreNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();
        var respect = () => source.Select(x => SqlFunctions.Sql.lead(x.Val).RespectNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();

        FluentActions.Invoking(ignore).Should().Throw<NotSupportedException>()
            .WithMessage("*PostgreSQL 19*");
        FluentActions.Invoking(respect).Should().Throw<NotSupportedException>()
            .WithMessage("*PostgreSQL 19*");
    }

    [Fact]
    public void NullTreatmentMisuse_RefusesBeforeRendering()
    {
        var source = _context.From<WRow>();
        var ranking = () => source.Select(x => SqlFunctions.Sql.row_number().IgnoreNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();
        var duplicate = () => source.Select(x => SqlFunctions.Sql.lag(x.Val).IgnoreNulls().RespectNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();

        FluentActions.Invoking(ranking).Should().Throw<NotSupportedException>()
            .WithMessage("*Specify one null treatment before OVER*");
        FluentActions.Invoking(duplicate).Should().Throw<NotSupportedException>()
            .WithMessage("*Specify one null treatment before OVER*");
    }

    [SqlTable("wrows")]
    private sealed class WRow
    {
        public int Id { get; set; }
        public int Grp { get; set; }
        public int? Val { get; set; }
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
