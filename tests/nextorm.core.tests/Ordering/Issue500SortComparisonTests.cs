using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq.Expressions;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Issue #500 core surfaces: the in-memory provider honours an explicit ordinal comparison for
/// string keys (and refuses it for non-string keys), an undefined comparison value is rejected by
/// name, a dialect without ordinal support refuses instead of silently ignoring the request, the
/// <see cref="Sorting"/> copy constructor preserves the comparison, the repository starter/order
/// overloads carry it, and a bounded delete ordered ordinally deletes the ordinal-first row of a
/// <c>NOCASE</c> column.
/// </summary>
public sealed class Issue500SortComparisonTests
{
    public sealed class Row
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Grp { get; set; }
    }

    private sealed class RowRepositories(IDataContext dataContext) : RepositoryContext(dataContext)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    private static Row[] SampleRows() =>
    [
        new Row { Id = 1, Name = "a" },
        new Row { Id = 2, Name = "B" },
        new Row { Id = 3, Name = "C" },
    ];

    [Fact]
    public void InMemory_Ordinal_ShouldOrderByCodePoint()
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());

        ctx.From<Row>().OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Name).ToList()
            .Should().Equal("B", "C", "a");
        ctx.From<Row>().OrderByDescending(x => x.Name, SortComparison.Ordinal).Select(x => x.Name).ToList()
            .Should().Equal("a", "C", "B");
    }

    [Fact]
    public void InMemory_OrdinalIgnoreCase_ShouldFoldCase()
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());

        ctx.From<Row>().OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => x.Name).ToList()
            .Should().Equal("a", "B", "C");
    }

    [Fact]
    public void InMemory_OrdinalOnNonStringKey_ShouldRefuseWithTheReason()
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());

        var act = () => ctx.From<Row>().OrderBy(x => x.Id, SortComparison.Ordinal).ToList();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Ordinal sort comparison*string*");
    }

    [Fact]
    public void Sorting_UndefinedComparison_ShouldThrowWithTheParameterName()
    {
        Expression<Func<Row, object?>> key = x => x.Name;
        const SortComparison Invalid = (SortComparison)42;

        var setProperty = () => { var s = new Sorting(key); s.Comparison = Invalid; };
        setProperty.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("comparison")
            .WithMessage("*42*");

        var construct = () => { _ = new Sorting(key, NullsPosition.Default, Invalid); };
        construct.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("comparison");
    }

    [Fact]
    public void SortingCopyConstructor_ShouldPreserveTheComparison()
    {
        Expression<Func<Row, object?>> key = x => x.Name;
        var original = new Sorting(key, NullsPosition.Last, SortComparison.OrdinalIgnoreCase)
        {
            Direction = OrderDirection.Desc
        };

        var copy = new Sorting(in original, key, null);

        copy.Comparison.Should().Be(SortComparison.OrdinalIgnoreCase);
        copy.NullsPosition.Should().Be(NullsPosition.Last);
        copy.Direction.Should().Be(OrderDirection.Desc);
    }

    [Fact]
    public void UnsupportedDialect_ShouldRefuseInsteadOfSilentlyIgnoring()
    {
        using var ctx = new RenderingContext(OrdinallessDialect.Instance);

        var act = () => ((DbPreparedQueryCommand<string?>)ctx.GetPreparedQueryCommand(
                ctx.From<Row>().OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Name),
                false, false, CancellationToken.None))
            .DbCommand;

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Ordinal sort comparison*not supported*OrdinallessDialect*");
    }

    [Fact]
    public void RepositoryOrdering_ShouldApplyTheComparison()
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());
        var rows = new RowRepositories(ctx).Rows;

        rows.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Name).ToList()
            .Should().Equal("B", "C", "a");
        rows.OrderBy(x => x.Name, OrderDirection.Desc, NullsPosition.Default, SortComparison.Ordinal)
            .Select(x => x.Name).ToList()
            .Should().Equal("a", "C", "B");
    }

    // D500-01 matrix (in-memory execution): both explicit modes on the subsequent (ThenBy) key for
    // the entity form and for the repository form, identified by the theory parameters.
    [Theory]
    [InlineData(SortComparison.Ordinal, "B,C,a")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "a,B,C")]
    public void InMemory_EntityThenBy_BothModes_ShouldOrderTheSubsequentKey(SortComparison comparison, string expected)
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());

        var names = ctx.From<Row>().OrderBy(x => x.Grp).ThenBy(x => x.Name, comparison)
            .Select(x => x.Name).ToList();

        string.Join(",", names).Should().Be(expected);
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "B,C,a")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "a,B,C")]
    public void InMemory_RepositoryThenBy_BothModes_ShouldOrderTheSubsequentKey(SortComparison comparison, string expected)
    {
        using var ctx = new InMemoryDataContext();
        ctx.From<Row>().WithData(SampleRows());
        var rows = new RowRepositories(ctx).Rows;

        var names = rows.Query().OrderBy(x => x.Grp).ThenBy(x => x.Name, comparison)
            .Select(x => x.Name).ToList();

        string.Join(",", names).Should().Be(expected);
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, 2, "1,3")]
    [InlineData(SortComparison.OrdinalIgnoreCase, 1, "2,3")]
    public void BoundedDelete_BothModes_ShouldDeleteTheFirstRowInThatComparison(SortComparison comparison, int deletedId, string remainingIds)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText =
                "create table i500_del (id integer primary key, name text collate nocase);" +
                "insert into i500_del values (1, 'a'), (2, 'B'), (3, 'C');";
            cmd.ExecuteNonQuery();
        }

        using var ctx = new SqliteDataContext(connection, new DataContextBuilder());
        ctx.CreateDeleteBuilder<DeleteRow>()
            .OrderBy(x => x.Name, comparison)
            .Limit(1)
            .Delete()
            .Should().Be(1);

        var remaining = ctx.From<DeleteRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
        string.Join(",", remaining).Should().Be(remainingIds);
        remaining.Should().NotContain(deletedId);
    }

    [Fact]
    public void BoundedDelete_OrdinalOrder_ShouldDeleteTheOrdinalFirstRow()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText =
                "create table i500_del (id integer primary key, name text collate nocase);" +
                "insert into i500_del values (1, 'a'), (2, 'B'), (3, 'C');";
            cmd.ExecuteNonQuery();
        }

        using var ctx = new SqliteDataContext(connection, new DataContextBuilder());
        ctx.CreateDeleteBuilder<DeleteRow>()
            .OrderBy(x => x.Name, SortComparison.Ordinal)
            .Limit(1)
            .Delete()
            .Should().Be(1);

        // The ordinal-first row 'B' (id 2) is deleted, not the NOCASE-first row 'a' (id 1).
        ctx.From<DeleteRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList()
            .Should().Equal(1, 3);
    }

    [SqlTable("i500_del")]
    private sealed class DeleteRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    /// <summary>A dialect with no ordinal comparison support: the fail-closed default.</summary>
    private sealed class OrdinallessDialect : SqlDialectBase
    {
        internal static readonly OrdinallessDialect Instance = new();

        public override string MakeParam(string name) => "@" + name;

        public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
        {
        }
    }

    /// <summary>Render-only context: the connection is never opened; SQL is read from the prepared command.</summary>
    private sealed class RenderingContext(ISqlDialect dialect)
        : DataContext(null, new SqliteConnection("Data Source=:memory:"), new DataContextBuilder())
    {
        public override ISqlDialect Dialect => dialect;

        public override DbParameter CreateParam(string name, object? value) => new SqliteParameter(name, value ?? DBNull.Value);

        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new SqliteConnection(connectionString);
    }
}
