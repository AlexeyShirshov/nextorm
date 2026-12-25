using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Regression coverage for the five recorded <c>count.derived.*</c> gaps: a predicate-less LINQ
/// <c>Count</c> over a scalar projection composed with <c>Distinct</c>, <c>Union</c>,
/// <c>UnionAll</c>/<c>Concat</c>, <c>Intersect</c> or <c>Except</c> must execute the same native
/// outer <c>Count</c> as the corresponding <see cref="QueryCommand{TResult}"/>. Each case also
/// pins the expected cardinality so a count taken before the composition or with the wrong
/// duplicate/orientation semantics fails.
/// </summary>
public sealed class CountDerivedRegressionTests
{
    [Fact]
    public void Count_DerivedDistinct_MatchesNativeOuterCount()
    {
        WithSource((context, observer, left) =>
        {
            // DerivedLeft is 1,2,2,3,4: DISTINCT removes one duplicate, so the count is 4, not 5.
            var leftCommand = left.Select(row => row.Value);
            var command = leftCommand.Distinct();

            AssertNativeAndBridge("distinct", context, observer, command, 4);
            AssertAdapterCount("distinct (native root)", observer, left.AsQueryable().Select(row => row.Value).Distinct(), 4);
            AssertAdapterCount("distinct (bridge root)", observer, leftCommand.AsQueryable().Distinct(), 4);
        });
    }

    [Fact]
    public void Count_DerivedUnion_MatchesNativeOuterCount()
    {
        WithSource((context, observer, left) =>
        {
            // Differential: the two branches hold 8 rows, UNION removes the shared 2 and 3 (and the
            // duplicate 2s inside each branch), so the result is 5, not the sum of the branch sizes.
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Union(rightCommand);

            AssertNativeAndBridge("union", context, observer, command, 5);
            AssertAdapterCount("union (native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Union(right.AsQueryable().Select(row => row.Value)), 5);
            AssertAdapterCount("union (bridge roots)", observer,
                leftCommand.AsQueryable().Union(rightCommand.AsQueryable()), 5);
        });
    }

    [Fact]
    public void Count_DerivedUnionAll_MatchesNativeOuterCount()
    {
        WithSource((context, observer, left) =>
        {
            // UNION ALL keeps every row of both branches (5 + 3), including the shared values and
            // the duplicate 2s, so the count is 8.
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.UnionAll(rightCommand);

            AssertNativeAndBridge("union-all", context, observer, command, 8);
            AssertAdapterCount("union-all (native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Concat(right.AsQueryable().Select(row => row.Value)), 8);
            AssertAdapterCount("union-all (bridge roots)", observer,
                leftCommand.AsQueryable().Concat(rightCommand.AsQueryable()), 8);
        });
    }

    [Fact]
    public void Count_DerivedIntersect_MatchesNativeOuterCount()
    {
        WithSource((context, observer, left) =>
        {
            // DerivedLeft and DerivedRight share 2 and 3, so INTERSECT is 2, not one operand's size.
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Intersect(rightCommand);

            AssertNativeAndBridge("intersect", context, observer, command, 2);
            AssertAdapterCount("intersect (native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Intersect(right.AsQueryable().Select(row => row.Value)), 2);
            AssertAdapterCount("intersect (bridge roots)", observer,
                leftCommand.AsQueryable().Intersect(rightCommand.AsQueryable()), 2);
        });
    }

    [Fact]
    public void Count_DerivedExcept_MatchesNativeOuterCount()
    {
        WithSource((context, observer, left) =>
        {
            // EXCEPT is left-only: {1,2,2,3,4} minus {2,3,5} is {1,4} (2 rows). The reversed
            // operation is {5} (1 row), so an accidental reverse or symmetric difference fails.
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Except(rightCommand);
            var reversed = rightCommand.Except(leftCommand);

            AssertNativeAndBridge("except", context, observer, command, 2);
            AssertAdapterCount("except (native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Except(right.AsQueryable().Select(row => row.Value)), 2);
            AssertAdapterCount("except (bridge roots)", observer,
                leftCommand.AsQueryable().Except(rightCommand.AsQueryable()), 2);

            AssertNativeAndBridge("except reversed", context, observer, reversed, 1);
            AssertAdapterCount("except reversed (native roots)", observer,
                right.AsQueryable().Select(row => row.Value).Except(left.AsQueryable().Select(row => row.Value)), 1);
            AssertAdapterCount("except reversed (bridge roots)", observer,
                rightCommand.AsQueryable().Except(leftCommand.AsQueryable()), 1);
        });
    }

    [Fact]
    public void Count_DerivedDistinct_Empty_MatchesNativeOuterCount()
    {
        WithEmptySource((context, observer, left) =>
        {
            var leftCommand = left.Select(row => row.Value);
            var command = leftCommand.Distinct();

            AssertEmptyNativeAndBridge("distinct (empty)", context, observer, command);
            AssertEmptyAdapterCount("distinct (empty, native root)", observer, left.AsQueryable().Select(row => row.Value).Distinct());
            AssertEmptyAdapterCount("distinct (empty, bridge root)", observer, leftCommand.AsQueryable().Distinct());
        });
    }

    [Fact]
    public void Count_DerivedUnion_Empty_MatchesNativeOuterCount()
    {
        WithEmptySource((context, observer, left) =>
        {
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Union(rightCommand);

            AssertEmptyNativeAndBridge("union (empty)", context, observer, command);
            AssertEmptyAdapterCount("union (empty, native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Union(right.AsQueryable().Select(row => row.Value)));
            AssertEmptyAdapterCount("union (empty, bridge roots)", observer,
                leftCommand.AsQueryable().Union(rightCommand.AsQueryable()));
        });
    }

    [Fact]
    public void Count_DerivedUnionAll_Empty_MatchesNativeOuterCount()
    {
        WithEmptySource((context, observer, left) =>
        {
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.UnionAll(rightCommand);

            AssertEmptyNativeAndBridge("union-all (empty)", context, observer, command);
            AssertEmptyAdapterCount("union-all (empty, native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Concat(right.AsQueryable().Select(row => row.Value)));
            AssertEmptyAdapterCount("union-all (empty, bridge roots)", observer,
                leftCommand.AsQueryable().Concat(rightCommand.AsQueryable()));
        });
    }

    [Fact]
    public void Count_DerivedIntersect_Empty_MatchesNativeOuterCount()
    {
        WithEmptySource((context, observer, left) =>
        {
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Intersect(rightCommand);

            AssertEmptyNativeAndBridge("intersect (empty)", context, observer, command);
            AssertEmptyAdapterCount("intersect (empty, native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Intersect(right.AsQueryable().Select(row => row.Value)));
            AssertEmptyAdapterCount("intersect (empty, bridge roots)", observer,
                leftCommand.AsQueryable().Intersect(rightCommand.AsQueryable()));
        });
    }

    [Fact]
    public void Count_DerivedExcept_Empty_MatchesNativeOuterCount()
    {
        WithEmptySource((context, observer, left) =>
        {
            var right = context.From<DerivedRight>();
            var leftCommand = left.Select(row => row.Value);
            var rightCommand = right.Select(row => row.Value);
            var command = leftCommand.Except(rightCommand);

            AssertEmptyNativeAndBridge("except (empty)", context, observer, command);
            AssertEmptyAdapterCount("except (empty, native roots)", observer,
                left.AsQueryable().Select(row => row.Value).Except(right.AsQueryable().Select(row => row.Value)));
            AssertEmptyAdapterCount("except (empty, bridge roots)", observer,
                leftCommand.AsQueryable().Except(rightCommand.AsQueryable()));
        });
    }

    private static void AssertNativeAndBridge(
        string name,
        SqliteDataContext context,
        CommandObserver observer,
        QueryCommand<int> command,
        int expected)
    {
        observer.Commands.Clear();
        var native = context.From(command).Count();
        native.Should().Be(expected, $"{name}: the native outer Count pins the cardinality");
        observer.Commands.Should().ContainSingle($"{name}: the native Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");

        observer.Commands.Clear();
        var bridge = command.AsQueryable().Count();
        bridge.Should().Be(native, $"{name}: QueryCommand.AsQueryable must return the native outer Count");
        observer.Commands.Should().ContainSingle($"{name}: the bridge Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");
    }

    private static void AssertAdapterCount(string name, CommandObserver observer, IQueryable<int> query, int expected)
    {
        observer.Commands.Clear();
        var actual = query.Count();
        actual.Should().Be(expected, $"{name}: the adapter Count pins the cardinality");
        observer.Commands.Should().ContainSingle($"{name}: the adapter Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");
    }

    private static void AssertEmptyNativeAndBridge(
        string name,
        SqliteDataContext context,
        CommandObserver observer,
        QueryCommand<int> command)
    {
        observer.Commands.Clear();
        var native = context.From(command).Count();
        native.Should().Be(0, $"{name}: the native outer Count on an empty composition must be zero");
        observer.Commands.Should().ContainSingle($"{name}: the native Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");

        observer.Commands.Clear();
        var bridge = command.AsQueryable().Count();
        bridge.Should().Be(0, $"{name}: the bridge Count on an empty composition must be zero");
        bridge.Should().Be(native, $"{name}: the bridge Count must equal the native outer Count");
        observer.Commands.Should().ContainSingle($"{name}: the bridge Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");
    }

    private static void AssertEmptyAdapterCount(string name, CommandObserver observer, IQueryable<int> query)
    {
        observer.Commands.Clear();
        var actual = query.Count();
        actual.Should().Be(0, $"{name}: the adapter Count on an empty composition must be zero");
        observer.Commands.Should().ContainSingle($"{name}: the adapter Count must execute one SQL command")
            .Which.ToUpperInvariant().Should().Contain("COUNT(");
    }

    private static void WithSource(Action<SqliteDataContext, CommandObserver, EntityBuilder<DerivedLeft>> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-count-derived-{Guid.NewGuid():N}.db");
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText =
                "create table DerivedLeft (Value integer not null);"
                + "insert into DerivedLeft values (1),(2),(2),(3),(4);"
                + "create table DerivedRight (Value integer not null);"
                + "insert into DerivedRight values (2),(3),(5);";
            setup.ExecuteNonQuery();

            var observer = new CommandObserver();
            using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(observer));
            test(context, observer, context.From<DerivedLeft>());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void WithEmptySource(Action<SqliteDataContext, CommandObserver, EntityBuilder<DerivedLeft>> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-count-derived-empty-{Guid.NewGuid():N}.db");
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText =
                "create table DerivedLeft (Value integer not null);"
                + "create table DerivedRight (Value integer not null);";
            setup.ExecuteNonQuery();

            var observer = new CommandObserver();
            using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(observer));
            test(context, observer, context.From<DerivedLeft>());
        }
        finally
        {
            File.Delete(path);
        }
    }

    public sealed class DerivedLeft
    {
        public int Value { get; init; }
    }

    public sealed class DerivedRight
    {
        public int Value { get; init; }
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
