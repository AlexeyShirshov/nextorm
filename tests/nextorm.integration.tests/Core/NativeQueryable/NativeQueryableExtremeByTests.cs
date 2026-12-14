using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #509 live SQLite arm: engine extremum-by-key (<c>MaxBy</c>/<c>MinBy</c>) and the native
/// LINQ provider mapping, with pinned tie, NULL-key and empty-source semantics on a real database.
/// </summary>
public sealed class NativeQueryableExtremeByTests
{
    public sealed class ExtremeRow
    {
        public int Id { get; set; }

        public int Score { get; set; }

        public int? NullableScore { get; set; }

        public string? Name { get; set; }
    }

    [Fact]
    public void Engine_MaxByMinBy_ReturnWholeExtremalElement()
    {
        WithSource((source, observer, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "b"), (3, 5, 5, "c"));

            source.MaxBy(row => row.Score).First().Id.Should().Be(2);
            source.MinBy(row => row.Score).First().Id.Should().Be(1);
            source.MaxBy(row => row.Score).ToList().Should().ContainSingle();
        });
    }

    [Fact]
    public void Engine_EmptySource_YieldsEmptyResult()
    {
        WithSource((source, _, _) =>
        {
            source.MaxBy(row => row.Score).ToList().Should().BeEmpty();
            source.MinBy(row => row.Score).FirstOrDefault().Should().BeNull();
        });
    }

    [Fact]
    public void Engine_UnorderedTies_ResolveByPrimaryKeyDeterministically()
    {
        WithSource((source, _, setup) =>
        {
            // Inserted out of key order on purpose: the documented unordered tie-break is the
            // mapped key ascending, never the dialect's scan order.
            Seed(setup, (3, 9, 9, "c"), (1, 9, 9, "a"), (2, 9, 9, "b"), (4, 1, 1, "d"));

            source.MaxBy(row => row.Score).First().Id.Should().Be(1);
            source.MinBy(row => row.Score).First().Id.Should().Be(4);
        });
    }

    [Fact]
    public void Engine_OrderedTies_ReturnFirstRowInSourceOrder()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (3, 9, 9, "c"), (1, 9, 9, "a"), (2, 9, 9, "b"));

            source.OrderBy(row => row.Name).MaxBy(row => row.Score).First().Id.Should().Be(1);
            source.OrderByDescending(row => row.Name).MaxBy(row => row.Score).First().Id.Should().Be(3);
            source.OrderByDescending(row => row.Id).MinBy(row => row.Score).First().Id.Should().Be(3);
        });
    }

    [Fact]
    public void Engine_NullKeys_CountAsSmallest_AndSqlPinsPlacement()
    {
        WithSource((source, observer, setup) =>
        {
            SeedNullable(setup, (1, null), (2, 7), (3, 2));

            source.MaxBy(row => row.NullableScore).First().Id.Should().Be(2);
            observer.Commands[^1].Should().ContainEquivalentOf("nulls last");
            source.MinBy(row => row.NullableScore).First().Id.Should().Be(1);
            observer.Commands[^1].Should().ContainEquivalentOf("nulls first");
        });
    }

    [Fact]
    public void Engine_AllNullKeys_ReturnDeterministicFirstRow()
    {
        WithSource((source, _, setup) =>
        {
            SeedNullable(setup, (5, null), (6, null));

            source.MaxBy(row => row.NullableScore).First().Id.Should().Be(5);
            source.MinBy(row => row.NullableScore).First().Id.Should().Be(5);
        });
    }

    [Fact]
    public void Engine_WhereComposition_AndStringKey()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "d"), (3, 5, 5, "c"));

            source.Where(row => row.Score < 9).MaxBy(row => row.Score).First().Id.Should().Be(3);
            source.MaxBy(row => row.Name).First().Id.Should().Be(2);
            source.Where(row => row.Score > 100).MaxBy(row => row.Score).ToList().Should().BeEmpty();
        });
    }

    [Fact]
    public void Engine_CommandLevelMaxBy_ExecutesExtremum()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "b"), (3, 5, 5, "c"));

            var command = source.Where(row => row.Id != 2).ToCommand();
            command.MaxBy(row => row.Score).First().Id.Should().Be(3);
            command.MinBy(row => row.Score).First().Id.Should().Be(1);
        });
    }

    [Fact]
    public void Engine_CachedSql_IsDeterministicPinnedOrderingWithLimitOne()
    {
        WithSource((source, observer, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "b"));

            source.MaxBy(row => row.Score).ToList();
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.Should().ContainEquivalentOf("order by score desc").And.ContainEquivalentOf("limit 1");

            observer.Commands.Clear();
            source.MaxBy(row => row.Score).ToList();
            observer.Commands.Should().Equal(sql);
        });
    }

    [Fact]
    public void Provider_MaxByMinBy_MapOntoEngineSemantics()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "b"), (3, 5, 5, "c"));
            var root = source.AsQueryable();

            root.MaxBy(row => row.Score)!.Id.Should().Be(2);
            root.MinBy(row => row.Score)!.Id.Should().Be(1);
            root.Where(row => row.Score < 9).MaxBy(row => row.Score)!.Id.Should().Be(3);
        });
    }

    [Fact]
    public void Provider_OrderedAndSelectComposition_HonorSourceShape()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (3, 9, 9, "c"), (1, 9, 9, "a"), (2, 9, 9, "b"));
            var root = source.AsQueryable();

            root.OrderBy(row => row.Name).MaxBy(row => row.Score)!.Id.Should().Be(1);
            root.OrderByDescending(row => row.Name).MinBy(row => row.Score)!.Id.Should().Be(3);

            var projected = root.Select(row => new { row.Id, row.Score }).MaxBy(row => row.Score)!;
            projected.Score.Should().Be(9);
            projected.Id.Should().Be(1);
        });
    }

    [Fact]
    public void Provider_PagedSource_TakesExtremumOverThePageOnly()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"), (2, 9, 9, "b"), (3, 5, 5, "c"), (4, 100, 100, "d"));
            var root = source.AsQueryable();

            var result = root.OrderBy(row => row.Id).Take(3).MaxBy(row => row.Score)!;

            result.Id.Should().Be(2);
        });
    }

    [Fact]
    public void Provider_NullKeys_FollowComparerDefaultSemantics()
    {
        WithSource((source, _, setup) =>
        {
            SeedNullable(setup, (1, null), (2, 7), (3, 2));
            var root = source.AsQueryable();

            root.MaxBy(row => row.NullableScore)!.Id.Should().Be(2);
            root.MinBy(row => row.NullableScore)!.Id.Should().Be(1);
        });
    }

    [Fact]
    public void Provider_EmptySource_ThrowsAndOrDefaultReturnsDefault()
    {
        WithSource((source, _, _) =>
        {
            var root = source.AsQueryable();

            FluentActions.Invoking(() => root.MaxBy(row => row.Score))
                .Should().Throw<InvalidOperationException>().WithMessage("*no elements*");
            FluentActions.Invoking(() => root.MinBy(row => row.Score))
                .Should().Throw<InvalidOperationException>().WithMessage("*no elements*");
            root.MaxByOrDefault(row => row.Score).Should().BeNull();
            root.MinByOrDefault(row => row.Score).Should().BeNull();
            root.Select(row => row.Score).MaxByOrDefault(score => score).Should().Be(0);
        });
    }

    [Fact]
    public void Provider_ComparerOverloads_RefuseWithReasonWithoutExecuting()
    {
        WithSource((source, observer, setup) =>
        {
            Seed(setup, (1, 3, 3, "a"));
            var root = source.AsQueryable();
            observer.Commands.Clear();

            FluentActions.Invoking(() => root.MaxBy(row => row.Score, Comparer<int>.Default))
                .Should().Throw<NotSupportedException>().WithMessage("*comparer*");
#pragma warning disable SYSLIB0061 // The obsolete IComparer<TSource> overload must still refuse explicitly.
            FluentActions.Invoking(() => root.MinBy(row => row.Score, Comparer<ExtremeRow>.Default))
                .Should().Throw<NotSupportedException>().WithMessage("*comparer*");
#pragma warning restore SYSLIB0061
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void Provider_SingleRowSource_ReturnsThatRow()
    {
        WithSource((source, _, setup) =>
        {
            Seed(setup, (8, 4, 4, "only"));

            source.AsQueryable().MaxBy(row => row.Score)!.Id.Should().Be(8);
            source.AsQueryable().MinBy(row => row.Score)!.Id.Should().Be(8);
        });
    }

    private static void Seed(
        DbCommand setup, params (int Id, int Score, int? NullableScore, string Name)[] rows)
    {
        foreach (var row in rows)
        {
            setup.CommandText =
                $"insert into \"ExtremeRow\" (Id, Score, NullableScore, Name) values ({row.Id}, {row.Score}, {row.NullableScore?.ToString() ?? "null"}, '{row.Name}');";
            setup.ExecuteNonQuery();
        }
    }

    private static void SeedNullable(DbCommand setup, params (int Id, int? NullableScore)[] rows)
    {
        foreach (var row in rows)
        {
            setup.CommandText =
                $"insert into \"ExtremeRow\" (Id, Score, NullableScore, Name) values ({row.Id}, 0, {row.NullableScore?.ToString() ?? "null"}, 'n{row.Id}');";
            setup.ExecuteNonQuery();
        }
    }

    private static void WithSource(Action<EntityBuilder<ExtremeRow>, CommandObserver, SqliteCommand> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-extreme-by-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Pooling=False";
        try
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText =
                "create table \"ExtremeRow\" (Id integer primary key, Score integer not null, NullableScore integer, Name text);";
            setup.ExecuteNonQuery();

            var observer = new CommandObserver();
            using var context = new SqliteDataContext(connectionString, new DataContextBuilder().AddInterceptor(observer));
            test(context.From<ExtremeRow>(), observer, (SqliteCommand)setup);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }
}
