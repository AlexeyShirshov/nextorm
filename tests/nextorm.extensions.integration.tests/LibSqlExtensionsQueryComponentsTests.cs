using FluentAssertions;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.LibSql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Runs the <c>SelectWhereMin</c>/<c>SelectWhereMax</c> live checks on libSQL
/// (PEX-003-LIBSQL) over the identical <c>extrema_entity</c> fixture as
/// <see cref="ExtensionsQueryComponentsLiveTests"/>. Like the MariaDB ex-class it owns its context
/// and seeding, and skips cleanly when <c>NEXTORM_LIBSQL_DIRECT</c> is not set.
/// </summary>
[Collection("LibSql extensions live")]
public sealed class LibSqlExtensionsQueryComponentsTests : IDisposable
{
    private static readonly object Gate = new();
    private static bool _seeded;
    private readonly LibSqlDataContext _ctx;

    public LibSqlExtensionsQueryComponentsTests()
    {
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_DIRECT");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(endpoint),
            "Set NEXTORM_LIBSQL_DIRECT to a dedicated, empty network sqld fixture.");
        _ctx = new DataContextBuilder().UseLibSql(endpoint!).CreateDataContext() as LibSqlDataContext
            ?? throw new InvalidOperationException("UseLibSql must create a LibSqlDataContext.");
        EnsureSeeded();
    }

    private void EnsureSeeded()
    {
        if (_seeded) return;
        lock (Gate)
        {
            if (_seeded) return;
            Run("drop table if exists extrema_entity");
            Run("create table extrema_entity (id integer primary key, score integer null, category text null, label text not null)");
            Run("insert into extrema_entity (id, score, category, label) values " +
                "(1, null, 'a', 'one'), (2, 5, 'a', 'two'), (3, 9, 'a', 'three'), (4, 9, 'a', 'four'), " +
                "(5, 3, 'b', 'five'), (6, 1, 'b', 'six'), (7, null, null, 'seven'), (8, 7, null, 'eight'), " +
                "(9, 4, 'c', 'nine'), (10, 1, 'b', 'ten'), (11, null, 'd', 'eleven')");
            _seeded = true;
        }
    }

    private void Run(string sql)
    {
        using var result = _ctx.ExecuteRaw(sql);
    }

    private EntityBuilder<ExtremaEntity> E => _ctx.From<ExtremaEntity>();

    public void Dispose() => _ctx.Dispose();

    private static int[] Ids(IEnumerable<ExtremaEntity> rows) => rows.Select(e => e.Id).OrderBy(id => id).ToArray();

    // PEX-003-LIBSQL: SelectWhereMin / SelectWhereMax for a single key.
    [Fact]
    public void MinOne_And_MaxAll_Scalar_Global()
    {
        var min = E.SelectWhereMin(e => e.Score).ToList();
        min.Should().ContainSingle();
        min[0].Score.Should().Be(1);
        min[0].Id.Should().BeOneOf(6, 10);

        var max = E.SelectWhereMax(e => e.Score, ExtremeRowTies.All).ToList();
        Ids(max).Should().Equal(3, 4);
    }

    [Fact]
    public void CompositeKey_Grouped_ComparesLexicographicallyPerGroup()
    {
        var rows = E.SelectWhereMax(
            e => new { e.Category, e.Score },
            ExtremeRowTies.All,
            e => new { e.Category, e.Label }).ToList();

        Ids(rows).Should().Equal(2, 3, 4, 5, 6, 9, 10);
    }

    [Fact]
    public void Projection_All_KeepsTheTiedWinners()
    {
        var rows = E.SelectWhereMin(e => e.Score, e => new { e.Id, e.Label }, ExtremeRowTies.All).ToList();

        rows.Select(x => (x.Id, x.Label)).OrderBy(x => x.Id).Should().Equal((6, "six"), (10, "ten"));
    }

    [Fact]
    public void GroupedAll_KeepsTheNullGroup()
    {
        var rows = E.SelectWhereMax(e => e.Score, ExtremeRowTies.All, e => e.Category).ToList();

        Ids(rows).Should().Equal(3, 4, 5, 8, 9);
        rows.Should().Contain(e => e.Category == null);
    }
}
