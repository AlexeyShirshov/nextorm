using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Regression coverage for the three bridge translation gaps fixed by
/// issue-20-querycommand-bridge-fixes. Each case is compared against the native QueryCommand form
/// over the same SQLite data and preserves the exact expected values and ordering.
/// </summary>
public sealed class BridgeTranslationRegressionTests : IDisposable
{
    private readonly string _path;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public BridgeTranslationRegressionTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"nextorm-bridge-fixes-{Guid.NewGuid():N}.db");
        _connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        _connection.Open();

        using var setup = _connection.CreateCommand();
        setup.CommandText =
            "create table sample (Id integer primary key); insert into sample values (1),(2),(3);"
            + "create table Row (Id integer primary key); insert into Row values (1),(2),(3),(4),(5);";
        setup.ExecuteNonQuery();

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void ScalarWhereOverRawAccessorUsesTheEmittedColumnName()
    {
        var scalar = _context.From("sample").Select(x => x["Id"].AsInt);
        var native = _context.From(scalar).Where(x => x <= 2).Select(x => x);
        var bridge = scalar.AsQueryable().Where(x => x <= 2).ToQueryCommand();

        native.ToArray().Order().Should().Equal(1, 2);
        bridge.ToArray().Order().Should().Equal(1, 2);
    }

    [Fact]
    public void ReverseAfterReprojectedOrderedPageUsesTheProjectedSequence()
    {
        var source = _context.From<Row>();
        var nativePage = source.OrderBy(r => r.Id + 0).Limit(2).Select(r => new Row { Id = -r.Id });
        var bridgeRows = source.AsQueryable().OrderBy(r => r.Id + 0).Take(2).Select(r => new Row { Id = -r.Id });

        var native = _context.From(nativePage).OrderBy(r => r.Id).Limit(1).Select(r => r.Id).ToArray();
        var bridge = bridgeRows.Reverse().Take(1).ToQueryCommand().ToArray().Select(r => r.Id);

        native.Should().Equal(-2);
        bridge.Should().Equal(native);
    }

    [Fact]
    public void ScalarGroupJoinOrderByCorrelatedAnyKeepsTheOuterScalarBound()
    {
        var source = _context.From<Row>();
        var outer = source.Where(x => x.Id <= 2).Select(x => x.Id).AsQueryable().OrderByDescending(x => x);
        var inner = source.Where(x => x.Id >= 3)
            .Select(x => x.Id == 5 ? null : (int?)x.Id)
            .AsQueryable().OrderByDescending(x => x);

        var grouped = outer.GroupJoin(inner, v => v == 1 ? 1 : 2, _ => 2,
            (v, matches) => new { Value = v, Matches = matches });
        var bridge = grouped.OrderBy(x => x.Matches.Any(v => v >= x.Value))
            .Take(2).Select(x => x.Value).ToQueryCommand().ToArray();

        var native = _context.FromSql(
                "select o.Id as Id from Row o where o.Id<=2 "
                + "order by exists(select 1 from Row i where i.Id>=3 and i.Id<>5 and o.Id<>1 and i.Id>=o.Id) "
                + "limit 2")
            .Select(x => x.GetInt32("Id"))
            .ToArray();

        native.Should().Equal(1, 2);
        bridge.Should().Equal(native);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        if (File.Exists(_path))
            File.Delete(_path);
    }

    public sealed class Row
    {
        public int Id { get; init; }
    }
}
