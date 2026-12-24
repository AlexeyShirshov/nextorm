using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Preservation regression for defect
/// <c>572-C1-ordinary-builder-negated-captured-null-semantics-changed</c> (Step B45
/// corrective): the ordinary nextorm builder (no EF bridge) keeps its established
/// SQL semantics for a directly negated captured-collection membership over a nullable
/// column with a NULL-free list, i.e. plain <c>NOT IN</c> three-valued logic. Only the
/// EF bridge (<c>ToNextOrm</c>) compensates to EF null-safe negation; that compensation
/// must not leak into the regular builder. Fixture rows (Id, Value):
/// (101, NULL), (102, 10), (103, 20), (104, NULL), (105, 30); captured [10, 20].
/// </summary>
public sealed class NegatedCapturedContainsPreservationTests : IDisposable
{
    [Table("negated_contains_row")]
    private sealed class Row
    {
        public int Id { get; set; }

        public int? Value { get; set; }
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly SqliteDataContext _context;

    public NegatedCapturedContainsPreservationTests()
    {
        _connection.Open();
        using var setup = _connection.CreateCommand();
        setup.CommandText = """
            create table negated_contains_row (id integer primary key, value integer);
            insert into negated_contains_row (id, value) values
              (101, null), (102, 10), (103, 20), (104, null), (105, 30);
            """;
        setup.ExecuteNonQuery();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void NegatedCapturedContains_NullFreeList_PreservesBaselineRows()
    {
        int?[] captured = [10, 20];

        var ids = _context.From<Row>()
            .Where(row => !Enumerable.Contains<int?>(captured, row.Value))
            .OrderBy(row => row.Id)
            .Select(row => row.Id)
            .ToList();

        // Baseline (2acae55d) ordinary-builder result: plain NOT IN is UNKNOWN for the
        // two NULL rows, so only the non-member row 105 qualifies.
        ids.Should().Equal(105);
    }

    [Fact]
    public void PositiveCapturedContains_PreservesRows()
    {
        int?[] captured = [10, 20];

        var ids = _context.From<Row>()
            .Where(row => Enumerable.Contains<int?>(captured, row.Value))
            .OrderBy(row => row.Id)
            .Select(row => row.Id)
            .ToList();

        ids.Should().Equal(102, 103);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
