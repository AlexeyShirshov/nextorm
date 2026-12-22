using FluentAssertions;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.LibSql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Runs the shared <see cref="SelectGroupLiveOracles"/> exact-value checks on libSQL
/// (PEX-001-LIBSQL / PEX-002-LIBSQL). libSQL has no <see cref="ITestProvider"/> container suite in
/// this project, so — like the MariaDB classes — this class owns its context and seeding over the
/// identical <c>extrema_entity</c> fixture, and skips cleanly when the opt-in
/// <c>NEXTORM_LIBSQL_DIRECT</c> endpoint is not set.
/// </summary>
[CollectionDefinition("LibSql extensions live", DisableParallelization = true)]
public sealed class LibSqlExtensionsLiveCollection;

[Collection("LibSql extensions live")]
public sealed class LibSqlSelectGroupLiveTests : IDisposable
{
    private static readonly object Gate = new();
    private static bool _seeded;
    private readonly LibSqlDataContext _ctx;

    public LibSqlSelectGroupLiveTests()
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

    // PEX-001-LIBSQL: SelectGroup by property with count().
    [Fact]
    public void KeyedGrouping_ExactRows() => SelectGroupLiveOracles.KeyedGrouping(E);

    // PEX-002-LIBSQL: SelectGroupHaving with a count comparison.
    [Fact]
    public void SelectGroupHaving_Keyed_ExactRows() => SelectGroupLiveOracles.SelectGroupHaving(E);

    [Fact]
    public void SelectGroupHaving_GlobalAggregation_ExactTotalAndHavingOutcome() => SelectGroupLiveOracles.SelectGroupHavingGlobalAggregation(E);

    [Fact]
    public void SelectGroupHaving_ConstantProjection_OneRowAndEmptyInput() => SelectGroupLiveOracles.SelectGroupHavingConstantProjection(E);

    [Fact]
    public void HavingCombined_ExactSurvivingGroups() => SelectGroupLiveOracles.HavingCombined(E);

    [Fact]
    public void GlobalAggregation_ExactTotalAndHavingOutcome() => SelectGroupLiveOracles.GlobalAggregation(E);

    [Fact]
    public void ConstantProjection_OneRowAndEmptyInput() => SelectGroupLiveOracles.ConstantProjection(E);

    [Fact]
    public void NullableKey_NullGroupOnce() => SelectGroupLiveOracles.NullableKey(E);

    [Fact]
    public void OrderingTake_ExactPage() => SelectGroupLiveOracles.OrderingTake(E);
}
