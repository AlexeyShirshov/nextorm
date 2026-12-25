using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live SQLite coverage for the native LINQ <c>CountBy</c> and <c>DistinctBy</c> operators.
/// CountBy groups in SQL (NULL keys form one group) and DistinctBy keeps the first row per key
/// in source order when the source is ordered; an unordered source may keep any row per key.
/// </summary>
public sealed class CountByDistinctByTests
{
    [Fact]
    public void CountBy_CountsDuplicatesAndNullKeyGroup()
    {
        WithSource((context, observer, root) =>
        {
            // Cat groups: x -> ids 1,3,7 (3 rows); y -> ids 2,5 (2 rows); NULL -> ids 4,6 (2 rows).
            // Queryable.CountBy requires a notnull TKey, so the NULL group is exercised through a
            // reference-type key whose stored values are NULL.
            var pairs = root.CountBy(row => row.Cat).OrderBy(pair => pair.Key).ToList();

            pairs.Select(pair => ((string?)pair.Key, pair.Value))
                .Should().Equal(((string?)null, 2), ("x", 3), ("y", 2));
            observer.Commands.Should().ContainSingle().Which.ToUpperInvariant().Should().Contain("GROUP BY");
            root.CountBy(row => row.Cat).Count().Should().Be(3);
        });
    }

    [Fact]
    public void CountBy_WithWhereBeforeCountsOnlyFilteredRows()
    {
        WithSource((context, observer, root) =>
        {
            // Ids above 2: 3 (cat x), 4 (NULL), 5 (y), 6 (NULL), 7 (x).
            var pairs = root.Where(row => row.Id > 2).CountBy(row => row.Cat).OrderBy(pair => pair.Key).ToList();

            pairs.Select(pair => ((string?)pair.Key, pair.Value))
                .Should().Equal(((string?)null, 2), ("x", 2), ("y", 1));
        });
    }

    [Fact]
    public void CountBy_WithNullComparerUsesDefaultEquality()
    {
        WithSource((context, observer, root) =>
        {
            var pairs = root.CountBy(row => row.Cat, (IEqualityComparer<string>?)null).OrderBy(pair => pair.Key).ToList();

            pairs.Select(pair => ((string?)pair.Key, pair.Value))
                .Should().Equal(((string?)null, 2), ("x", 3), ("y", 2));
        });
    }

    [Fact]
    public void CountBy_EmptySourceReturnsNoPairs()
    {
        WithSource((context, observer, root) =>
        {
            root.Where(row => row.Id > 100).CountBy(row => row.Cat).ToList().Should().BeEmpty();
        }, empty: true);
    }

    [Fact]
    public void DistinctBy_KeepsFirstOccurrencePerKeyInSourceOrder()
    {
        WithSource((context, observer, root) =>
        {
            // Ordered by Id: grp 10 first at id 1, grp 20 first at id 2, NULL first at id 4.
            var rows = root.OrderBy(row => row.Id).DistinctBy(row => row.Grp).ToList();

            rows.Select(row => row.Id).Should().Equal(1, 2, 4);
            rows.Select(row => row.Label).Should().Equal("a", "b", "d");
            observer.Commands.Should().ContainSingle().Which.ToUpperInvariant().Should().Contain("ROW_NUMBER");
        });
    }

    [Fact]
    public void DistinctBy_UnorderedSourceKeepsOneRowPerKey()
    {
        WithSource((context, observer, root) =>
        {
            // Without an explicit ordering any row per key may win; exactly one row per key must survive.
            var rows = root.DistinctBy(row => row.Grp).ToList();

            rows.Should().HaveCount(3);
            rows.Select(row => row.Grp).Should().BeEquivalentTo(new int?[] { 10, 20, null });
            rows.Should().AllSatisfy(row =>
            {
                var labels = row.Grp == 10 ? new[] { "a", "c", "g" }
                    : row.Grp == 20 ? new[] { "b", "e" }
                    : new[] { "d", "f" };
                row.Label.Should().BeOneOf(labels);
            });
        });
    }

    [Fact]
    public void DistinctBy_AfterWhereAndSelectProjection()
    {
        WithSource((context, observer, root) =>
        {
            var rows = root.Where(row => row.Id >= 3)
                .Select(row => new { row.Id, row.Grp, row.Label })
                .OrderBy(row => row.Id)
                .DistinctBy(row => row.Grp)
                .ToList();

            rows.Select(row => row.Id).Should().Equal(3, 4, 5);
            rows.Select(row => row.Label).Should().Equal("c", "d", "e");
        });
    }

    [Fact]
    public void DistinctBy_AfterNamedProjection()
    {
        WithSource((context, observer, root) =>
        {
            var rows = root.OrderBy(row => row.Id)
                .Select(row => new CountByLabel { Id = row.Id, Grp = row.Grp })
                .DistinctBy(row => row.Grp)
                .ToList();

            rows.Select(row => row.Id).Should().Equal(1, 2, 4);
        });
    }

    [Fact]
    public void DistinctBy_AfterScalarProjection()
    {
        WithSource((context, observer, root) =>
        {
            // Grp in Id order is 10, 20, 10, NULL, 20, NULL, 10: first occurrences are 10, 20, NULL.
            var values = root.OrderBy(row => row.Id).Select(row => row.Grp).DistinctBy(grp => grp).ToList();

            values.Should().Equal((int?)10, (int?)20, null);
        });
    }

    [Fact]
    public void DistinctBy_ComposesWithWhereSelectAndTakeAfterwards()
    {
        WithSource((context, observer, root) =>
        {
            var ordered = root.OrderBy(row => row.Id).DistinctBy(row => row.Grp);

            ordered.Where(row => row.Grp != null).Select(row => row.Label).ToList()
                .Should().Equal("a", "b");
            ordered.Take(2).Select(row => row.Id).ToList().Should().Equal(1, 2);
            ordered.Count().Should().Be(3);
        });
    }

    [Fact]
    public void DistinctBy_EmptySourceReturnsNoRows()
    {
        WithSource((context, observer, root) =>
        {
            root.OrderBy(row => row.Id).DistinctBy(row => row.Grp).ToList().Should().BeEmpty();
            root.Select(row => row.Grp).DistinctBy(grp => grp).ToList().Should().BeEmpty();
        }, empty: true);
    }

    [Fact]
    public void CountByAndDistinctBy_WithCustomComparerThrowNotSupported()
    {
        WithSource((context, observer, root) =>
        {
            var countBy = () => root.CountBy(row => row.Cat, StringComparer.OrdinalIgnoreCase).ToList();
            countBy.Should().Throw<NotSupportedException>()
                .WithMessage("*CountBy*does not support a custom IEqualityComparer*");

            var distinctBy = () => root.DistinctBy(row => row.Label, StringComparer.OrdinalIgnoreCase).ToList();
            distinctBy.Should().Throw<NotSupportedException>()
                .WithMessage("*DistinctBy*does not support a custom IEqualityComparer*");
            observer.Commands.Should().BeEmpty();
        });
    }

    private static void WithSource(Action<SqliteDataContext, CommandObserver, IQueryable<CountByRow>> test, bool empty = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-countby-{Guid.NewGuid():N}.db");
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText = "create table count_by_row (id integer not null, grp integer null, label text null, cat text null);"
                + (empty
                    ? string.Empty
                    : "insert into count_by_row values (1,10,'a','x'),(2,20,'b','y'),(3,10,'c','x'),(4,null,'d',null),(5,20,'e','y'),(6,null,'f',null),(7,10,'g','x');");
            setup.ExecuteNonQuery();

            var observer = new CommandObserver();
            using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(observer));
            test(context, observer, context.From<CountByRow>().AsQueryable());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [SqlTable("count_by_row")]
    public sealed class CountByRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("grp")]
        public int? Grp { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("cat")]
        public string Cat { get; set; } = string.Empty;
    }

    public sealed class CountByLabel
    {
        public int Id { get; init; }
        public int? Grp { get; init; }
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];

        public void CommandInitialized(CommandEventData eventData, DbCommand command)
        {
        }

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }
}
