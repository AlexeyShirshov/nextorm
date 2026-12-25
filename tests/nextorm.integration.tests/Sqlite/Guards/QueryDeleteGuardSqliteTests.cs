using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Query DELETE guards executed against a real SQLite database: the single-mapped-table source
/// requirement, the unsupported-options rejection, and the predicate/limit requirements of
/// <c>CreateQueryDelete</c>. Every refusal is asserted on the live provider before any row is
/// touched; the valid shapes actually delete and the remaining rows are read back.
/// </summary>
public sealed class QueryDeleteGuardSqliteTests : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public QueryDeleteGuardSqliteTests()
    {
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-query-delete-guard-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE qd_rows (Id INTEGER PRIMARY KEY, Grp INTEGER NOT NULL, Label TEXT NOT NULL);
                INSERT INTO qd_rows VALUES (1, 1, 'a'), (2, 1, 'b'), (3, 2, 'c'), (4, 2, 'd');
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void DeleteWithWhere_RemovesMatchingRows()
    {
        var deleted = _context.From<QdRow>().Where(r => r.Grp == 1).Delete();

        deleted.Should().Be(2);
        _context.From<QdRow>().OrderBy(r => r.Id).Select(r => r.Id).ToList().Should().Equal(3, 4);
    }

    [Fact]
    public void DeleteWithoutConditionOrLimit_Refuses()
    {
        var act = () => _context.From<QdRow>().Delete();

        FluentActions.Invoking(act).Should().Throw<InvalidOperationException>()
            .WithMessage("*requires an explicit Where predicate or a positive limit*");
    }

    [Fact]
    public void DeleteWithExplicitZeroLimit_Refuses()
    {
        var act = () => _context.From<QdRow>().Where(r => r.Grp == 1).Limit(0).Delete();

        FluentActions.Invoking(act).Should().Throw<InvalidOperationException>()
            .WithMessage("*explicit zero limit*");
    }

    [Fact]
    public void DeleteWithOrderingWithoutLimit_Refuses()
    {
        var act = () => _context.From<QdRow>().Where(r => r.Grp == 1).OrderBy(r => r.Id).Delete();

        FluentActions.Invoking(act).Should().Throw<InvalidOperationException>()
            .WithMessage("*ordering requires a positive limit*");
    }

    [Fact]
    public async Task DeleteAsyncWithOffset_Refuses()
    {
        var act = async () => await _context.From<QdRow>().Where(r => r.Grp == 1).Offset(1).DeleteAsync();

        await act.Should().ThrowAsync<NotSupportedException>()
            .WithMessage("*does not support these query options*");
    }

    /// <summary>Every unsupported query option refuses the DELETE with the options message.</summary>
    [Fact]
    public void DeleteWithUnsupportedOptions_Refuses()
    {
        var source = _context.From<QdRow>();
        var offset = () => source.Where(r => r.Grp == 1).Offset(1).Delete();
        var ties = () => source.Where(r => r.Grp == 1).Limit(1).WithTies().Delete();
        var grouped = () => source.Where(r => r.Grp == 1).GroupBy(r => r.Grp).Delete();
        var having = () => source.Where(r => r.Grp == 1).Having(r => r.Grp >= 1).Delete();
        var distinct = () => source.Where(r => r.Grp == 1).Distinct().Delete();
        var window = () => source.Where(r => r.Grp == 1)
            .Window("w", new Expression<Func<QdRow, object?>>[] { r => r.Grp }).Delete();
        var rowLock = () => source.Where(r => r.Grp == 1).ForUpdate().Delete();
        var timeout = () => source.Where(r => r.Grp == 1).WithCommandTimeout(5).Delete();
        var tag = () => source.Where(r => r.Grp == 1).WithTag("qd").Delete();
        var naming = () => source.Where(r => r.Grp == 1)
            .WithNamingConvention(SnakeCaseNamingConvention.Instance).Delete();
        var quoted = () => source.Where(r => r.Grp == 1).WithQuotedIdentifiers().Delete();
        var keywordCase = () => source.Where(r => r.Grp == 1).WithKeywordCase(KeywordCase.Upper).Delete();
        var scopeHint = () => source.Where(r => r.Grp == 1).WithTablesInScopeHint("x").Delete();
        var component = () => source.Where(r => r.Grp == 1).WithComponent(new RejectedComponent()).Delete();
        var distinctOn = () => source.Where(r => r.Grp == 1).DistinctOn(r => r.Grp).Delete();
        var arrayJoin = () => source.Where(r => r.Grp == 1).ArrayJoin(r => new[] { r.Grp }).Delete();
        var limitBy = () => source.Where(r => r.Grp == 1).LimitBy(1, r => r.Grp).Delete();
        var totals = () => source.Where(r => r.Grp == 1).WithTotals().Delete();
        var preWhere = () => source.Where(r => r.Grp == 1).PreWhere(r => r.Grp == 1).Delete();
        var settings = () => source.Where(r => r.Grp == 1).Settings(("x", "1")).Delete();
        var final = () => source.Where(r => r.Grp == 1).Final().Delete();
        var temporal = () => source.Where(r => r.Grp == 1).ForSystemTime(TemporalClause.All()).Delete();
        var tableSample = () => _context.From<QdRow>(o => o.TableSample(50, TableSampleMethod.Bernoulli))
            .Where(r => r.Grp == 1).Delete();
        var tableHint = () => _context.From<QdRow>(o => o.WithTableHint("nolock"))
            .Where(r => r.Grp == 1).Delete();
        var indexHint = () => _context.From<QdRow>(o => o.WithIndex("ix_qd_grp"))
            .Where(r => r.Grp == 1).Delete();
        var sourceLock = () => _context.From<QdRow>(o => o.ForUpdate())
            .Where(r => r.Grp == 1).Delete();
        var sample = () => _context.From<QdRow>(o => o.Sample(0.5)).Where(r => r.Grp == 1).Delete();

        FluentActions.Invoking(offset).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(ties).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(grouped).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(having).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(distinct).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(window).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(rowLock).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(timeout).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(tag).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(naming).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(quoted).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(keywordCase).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(scopeHint).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(component).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(distinctOn).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(arrayJoin).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(limitBy).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(totals).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(preWhere).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(settings).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(final).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(temporal).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(tableSample).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(tableHint).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(indexHint).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(sourceLock).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
        FluentActions.Invoking(sample).Should().Throw<NotSupportedException>().WithMessage("*does not support these query options*");
    }

    /// <summary>Non-table sources and source overrides refuse the DELETE before any option check.</summary>
    [Fact]
    public void DeleteFromNonTableSources_Refuses()
    {
        var derived = new EntityBuilder<QdRow>(_context, _context.From<QdRow>().Select(r => r))
            .Where(r => r.Grp == 1);
        var rawTable = new EntityBuilder<QdRow>(_context, "qd_rows").Where(r => r.Grp == 1);
        var tableFunction = _context.From(() => SqlFunctions.Sqlite.json_each("[1]"));
        var cte = _context.From<QdRow>().Select(r => new { r.Grp }).AsCte("qd_cte");
        var fromCte = _context.From(cte);
        var joined = _context.From<QdRow>()
            .Join(_context.From<QdRow>(), (a, b) => a.Id == b.Id)
            .Where(p => p.Item1.Grp == 1);
        var tableName = _context.From<QdRow>().WithTableName("qd_rows").Where(r => r.Grp == 1);
        var schema = _context.From<QdRow>().WithSchema("main").Where(r => r.Grp == 1);
        var database = _context.From<QdRow>().WithDatabase("main").Where(r => r.Grp == 1);
        var server = _context.From<QdRow>().WithServer("main").Where(r => r.Grp == 1);

        FluentActions.Invoking(() => derived.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => rawTable.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => tableFunction.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => fromCte.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => joined.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*joined table*");
        FluentActions.Invoking(() => tableName.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => schema.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => database.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
        FluentActions.Invoking(() => server.Delete()).Should().Throw<NotSupportedException>()
            .WithMessage("*single mapped table source*");
    }

    private sealed class RejectedComponent : IQueryComponent
    {
        public Type Slot => typeof(RejectedComponent);

        public QueryComponentContribution Contribution => QueryComponentContribution.ExclusiveRowSource;

        public IQueryComponentDescriptor Prepare(IQueryComponentPrepareContext context) =>
            throw new InvalidOperationException("Query DELETE must reject the component before preparation.");

        public void BuildQuery(IQueryComponentBuildContext context) =>
            throw new InvalidOperationException("Query DELETE must reject the component before rendering.");
    }

    [SqlTable("qd_rows")]
    private sealed class QdRow
    {
        public int Id { get; set; }
        public int Grp { get; set; }
        public string Label { get; set; } = "";
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
