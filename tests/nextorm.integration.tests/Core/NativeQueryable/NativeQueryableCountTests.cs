using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class NativeQueryableCountTests(ITestOutputHelper output)
{
    [Fact]
    public void CountExecutesNativeScalarAndReusesPlanWithoutCachingValue()
    {
        WithSource((source, observer, setupCommand) =>
        {
            var root = source.AsQueryable();
            observer.Commands.Should().BeEmpty();

            var empty = Queryable.Count(root);
            empty.Should().Be(0);
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.ToUpperInvariant().Should().Contain("COUNT(").And.Contain("SIMPLE_ENTITY");
            var cold = observer.Initialized;
            cold.Should().BeGreaterThan(0);

            setupCommand.CommandText = "insert into simple_entity (id) values (42), (43);";
            setupCommand.ExecuteNonQuery();
            observer.Commands.Clear();

            var populated = Queryable.Count(root);
            populated.Should().Be(2);
            observer.Commands.Should().Equal(sql);
            var warm = observer.Initialized - cold;
            warm.Should().Be(0);

            observer.Commands.Clear();
            var native = source.Count();
            native.Should().Be(populated);
            observer.Commands.Should().Equal(sql);
            output.WriteLine($"BCL cold={empty}, warm={populated}, native={native}; initialized cold={cold}, warm={warm}; each executed one command: {sql}");
        });
    }

    [Fact]
    public void ProviderRecreatesOwnedRootAndExecutesCountThroughBothOverloads()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (42), (43);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var provider = root.Provider;
            provider.CreateQuery(root.Expression).Should().BeSameAs(root);
            provider.CreateQuery<ISimpleEntity>(root.Expression).Should().BeSameAs(root);
            observer.Commands.Should().BeEmpty();

            Expression<Func<IQueryable<ISimpleEntity>, int>> count = rows => Queryable.Count(rows);
            var call = Expression.Call(((MethodCallExpression)count.Body).Method, root.Expression);
            provider.Execute(call).Should().Be(2);
            provider.Execute<int>(call).Should().Be(2);
            observer.Commands.Should().HaveCount(2);
            observer.Commands[1].Should().Be(observer.Commands[0]);
            observer.Commands[0].ToUpperInvariant().Should().Contain("COUNT(");

            var foreignRoot = source.AsQueryable();
            var foreignCall = call.Update(null, [foreignRoot.Expression]);
            FluentActions.Invoking(() => provider.Execute(foreignCall)).Should().Throw<NotSupportedException>()
                .WithMessage("*terminal Queryable operators*");
            observer.Commands.Should().HaveCount(2);
        });
    }

    [Fact]
    public void CountAfterWhereAndSelectExecutesEquivalentNativeScalar()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (42), (43);";
            setupCommand.ExecuteNonQuery();

            var query = source.AsQueryable().Where(row => row.Id == 42).Select(row => row.Id);
            var command = source.Where(row => row.Id == 42).Select(row => row.Id);
            var context = command.DataContext!;
            var expected = context.From(command).Count();
            expected.Should().Be(1);
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.ToUpperInvariant().Should().Contain("COUNT(").And.Contain("WHERE");
            observer.Commands.Clear();

            query.Count().Should().Be(expected);
            Expression<Func<IQueryable<int>, int>> count = rows => Queryable.Count(rows);
            var call = Expression.Call(((MethodCallExpression)count.Body).Method, query.Expression);
            query.Provider.Execute(call).Should().Be(expected);
            observer.Commands.Should().Equal(sql, sql);
        });
    }

    [Fact]
    public void LongCountExecutesOnTheRootAndAProjectionThroughBothOverloads()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (42), (43);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var projection = root.Where(row => row.Id == 42).Select(row => row.Id);
            var command = source.Where(row => row.Id == 42).Select(row => row.Id);
            var expectedRoot = source.LongCount();
            var expectedProjection = command.DataContext!.From(command).LongCount();
            expectedRoot.Should().Be(2L);
            expectedProjection.Should().Be(1L);
            var nativeSql = observer.Commands.ToArray();
            observer.Commands.Clear();

            root.LongCount().Should().Be(expectedRoot);
            projection.LongCount().Should().Be(expectedProjection);
            ExecuteUntypedLongCount(root).Should().Be(expectedRoot);
            ExecuteUntypedLongCount(projection).Should().Be(expectedProjection);
            observer.Commands.Should().Equal(nativeSql.Concat(nativeSql));
        });
    }

    private static object? ExecuteUntypedLongCount<T>(IQueryable<T> query)
    {
        Expression<Func<IQueryable<T>, long>> count = rows => Queryable.LongCount(rows);
        var call = Expression.Call(((MethodCallExpression)count.Body).Method, query.Expression);
        return query.Provider.Execute(call);
    }

    [Fact]
    public void ChainedFiltersPreserveEveryPredicateForProjectionAndLongCount()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var query = root.Where(row => row.Id > 1).Where(row => row.Id < 3);
            var recreated = (IQueryable<ISimpleEntity>)query.Provider.CreateQuery(query.Expression);
            observer.Commands.Should().BeEmpty();

            var expectedSource = source.Where(row => row.Id > 1).Where(row => row.Id < 3);
            var expected = expectedSource.Select(row => row.Id).ToArray();
            expected.Should().Equal(2);
            var expectedCount = expectedSource.LongCount();
            expectedCount.Should().Be(1L);
            var nativeSql = observer.Commands.ToArray();
            observer.Commands.Clear();

            recreated.Select(row => row.Id).ToArray().Should().Equal(expected);
            query.LongCount().Should().Be(expectedCount);
            root.Where(row => row.Id > 1).LongCount(row => row.Id < 3).Should().Be(expectedCount);
            observer.Commands.Should().Equal(nativeSql[0], nativeSql[1], nativeSql[1]);
        });
    }

    [Fact]
    public void DistinctProjectionCanBeEnumeratedAndCountedNatively()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var query = source.AsQueryable().Select(row => row.Id % 2).Distinct();
            var recreated = (IQueryable<int>)query.Provider.CreateQuery(query.Expression);
            observer.Commands.Should().BeEmpty();

            var command = source.Select(row => row.Id % 2).Distinct();
            var expected = command.ToArray();
            var context = command.DataContext!;
            var expectedCount = context.From(command).Count();
            var expectedLongCount = context.From(command).LongCount();
            expected.Should().BeEquivalentTo(new[] { 0, 1 });
            expectedCount.Should().Be(2);
            expectedLongCount.Should().Be(2L);
            var nativeSql = observer.Commands.ToArray();
            observer.Commands.Clear();

            recreated.ToArray().Should().BeEquivalentTo(expected);
            query.Count().Should().Be(expectedCount);
            query.LongCount().Should().Be(expectedLongCount);
            observer.Commands.Should().Equal(nativeSql);
        });
    }

    [Fact]
    public void OrderingUsesNewPrimaryAndPreservesEarlierOrderForTies()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6), (8);";
            setupCommand.ExecuteNonQuery();

            var projection = source.AsQueryable().Select(row => new { row.Id, Parity = row.Id % 2, Remainder = row.Id % 3 });
            var ordered = projection.OrderByDescending(row => row.Id)
                .OrderBy(row => row.Parity)
                .ThenByDescending(row => row.Remainder);
            var recreated = ordered.Provider.CreateQuery(ordered.Expression);
            recreated.Should().BeAssignableTo<IOrderedQueryable>();
            observer.Commands.Should().BeEmpty();

            var native = source.Select(row => new { row.Id, Parity = row.Id % 2, Remainder = row.Id % 3 })
                .OrderBy(row => row.Parity)
                .ThenByDescending(row => row.Remainder)
                .ThenByDescending(row => row.Id).ToArray();
            native.Select(row => row.Id).Should().Equal(8, 2, 4, 6, 5, 1, 3);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            ordered.ToArray().Should().Equal(native);
            Enumerable.Cast<object>(recreated).ToArray().Should().Equal(native.Cast<object>());
            observer.Commands.Should().Equal(sql, sql);
        });
    }

    [Fact]
    public void PagingComposesAndEmptyWindowsStayEmpty()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6);";
            setupCommand.ExecuteNonQuery();

            var projection = source.AsQueryable().Select(row => new { row.Id }).OrderBy(row => row.Id);
            var query = projection.Skip(1).Take(3).Skip(1).Skip(-1).Take(4);
            observer.Commands.Should().BeEmpty();

            var command = source.Select(row => new { row.Id }).OrderBy(row => row.Id).Page(2, 2);
            var expected = command.ToArray();
            expected.Select(row => row.Id).Should().Equal(3, 4);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            query.ToArray().Should().Equal(expected);
            observer.Commands.Should().Equal(sql);
            query.Count().Should().Be(2);
            observer.Commands.Clear();
            projection.Take(0).ToArray().Should().BeEmpty();
            projection.Take(2).Skip(2).Count().Should().Be(0);
            source.AsQueryable().Select(row => row.Id).Take(-1).ToArray().Should().BeEmpty();
            projection.Take(0).Take(4).Distinct().LongCount().Should().Be(0L);
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void NativeCommandCanRoundTripWithItsComposedShape()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var command = source.Select(row => new { Parity = row.Id % 2 }).Distinct();
            var root = command.AsQueryable();
            root.ToQueryCommand().Should().BeSameAs(command);
            var query = root.OrderByDescending(row => row.Parity).Take(1);
            var translated = query.ToQueryCommand();
            translated.Should().NotBeSameAs(command);
            observer.Commands.Should().BeEmpty();

            var expected = command.OrderByDescending(row => row.Parity).Limit(1).ToArray();
            expected.Select(row => row.Parity).Should().Equal(1);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            translated.ToArray().Should().Equal(expected);
            query.ToArray().Should().Equal(expected);
            observer.Commands.Should().Equal(sql, sql);
            root.Count().Should().Be(2);

            using var output = new MemoryStream();
            translated.WriteJson(output);
            using var json = System.Text.Json.JsonDocument.Parse(output.ToArray());
            json.RootElement.GetArrayLength().Should().Be(1);
            json.RootElement[0].GetProperty("Parity").GetInt32().Should().Be(1);

            FluentActions.Invoking(() => new[] { 1 }.AsQueryable().ToQueryCommand())
                .Should().Throw<ArgumentException>().WithParameterName("query");
            observer.Commands.Clear();
            var empty = query.Take(0).ToQueryCommand();
            observer.Commands.Should().BeEmpty();
            empty.ToArray().Should().BeEmpty();
            observer.Commands.Should().ContainSingle();
            query.ToArray().Should().Equal(expected);

            var aggregate = source.Select(row => SqlFunctions.Sql.count()).AsQueryable();
            aggregate.ToArray().Should().Equal(3);
            aggregate.Take(0).ToQueryCommand().ToArray().Should().BeEmpty();
        });
    }

    [Fact]
    public void SetOperatorsCombineNativeProjectionsFromTheSameContext()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setupCommand.ExecuteNonQuery();

            var left = source.AsQueryable().Where(row => row.Id <= 3).Select(row => row.Id);
            var right = source.AsQueryable().Where(row => row.Id >= 3).Select(row => row.Id);
            var union = left.Union(right);
            var concat = left.Concat(right);
            var intersect = left.Intersect(right);
            var except = left.Except(right);
            observer.Commands.Should().BeEmpty();

            union.ToArray().Should().BeEquivalentTo(new[] { 1, 2, 3, 4 });
            concat.ToArray().Should().BeEquivalentTo(new[] { 1, 2, 3, 3, 4 });
            intersect.ToArray().Should().Equal(3);
            except.ToArray().Should().BeEquivalentTo(new[] { 1, 2 });
            concat.Count().Should().Be(5);
            observer.Commands.Should().HaveCount(5);
            observer.Commands[0].ToUpperInvariant().Should().Contain("UNION");
            observer.Commands[1].ToUpperInvariant().Should().Contain("UNION ALL");
            observer.Commands[2].ToUpperInvariant().Should().Contain("INTERSECT");
            observer.Commands[3].ToUpperInvariant().Should().Contain("EXCEPT");

            left.Union(right.Take(0)).ToArray().Should().BeEquivalentTo(new[] { 1, 2, 3 });
            left.Intersect(right.Take(0)).Count().Should().Be(0);
            FluentActions.Invoking(() => left.Union(new[] { 5 }))
                .Should().Throw<NotSupportedException>().WithMessage("*two native NextORM queries*");
        });
    }

    [Fact]
    public void SetOperationsPreserveNestedGroupingAndOuterPaging()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setup.ExecuteNonQuery();

            var root = source.AsQueryable();
            var low = root.Where(row => row.Id < 3).Select(row => row.Id);
            var middle = root.Where(row => row.Id >= 2 && row.Id <= 3).Select(row => row.Id);
            var high = root.Where(row => row.Id > 2).Select(row => row.Id);
            var grouped = low.Except(middle.Union(high));
            var page = low.Concat(middle).Concat(high).OrderByDescending(id => id).Skip(1).Take(3);
            observer.Commands.Should().BeEmpty();

            grouped.ToArray().Should().Equal(1);
            page.ToQueryCommand().ToArray().Should().Equal(3, 3, 2);
            observer.Commands.Should().HaveCount(2);
            observer.Commands[0].Should().ContainEquivalentOf("except").And.ContainEquivalentOf("union");
            observer.Commands[1].Should().ContainEquivalentOf("union all").And.ContainEquivalentOf("order by");
        });
    }

    [Fact]
    public void SetOperationsCombineTheRowsOfEachInputPage()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var root = source.AsQueryable();
            var left = root.OrderByDescending(row => row.Id).Skip(1).Take(2).Select(row => row.Id % 3);
            var right = root.OrderBy(row => row.Id).Take(2).Select(row => row.Id);

            left.Union(right).OrderBy(id => id).ToQueryCommand().ToArray().Should().Equal(0, 1, 2);
            left.Concat(right).OrderBy(id => id).ToArray().Should().Equal(0, 1, 1, 2);
            left.Intersect(right).ToArray().Should().Equal(1);
            left.Except(right).ToArray().Should().Equal(0);
            left.Union(right.Take(0)).OrderBy(id => id).ToArray().Should().Equal(0, 1);
            observer.Commands.Should().HaveCount(5);
        });
    }

    [Fact]
    public void StandaloneDefaultIfEmptyUsesFallbackOnlyForMissingScalarRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var values = source.AsQueryable().OrderByDescending(row => row.Id).Select(row => row.Id);
            values.Skip(1).Take(2).DefaultIfEmpty(9).ToQueryCommand().ToArray().Should().Equal(2, 1);
            values.Where(value => value > 3).DefaultIfEmpty().ToArray().Should().Equal(0);
            values.Take(0).DefaultIfEmpty(9).Where(value => value > 8).Single().Should().Be(9);

            var nullableValues = source.AsQueryable().Where(row => row.Id == 1)
                .Select(row => row.Id == 1 ? null : (int?)row.Id);
            nullableValues.DefaultIfEmpty(9).ToArray().Should().Equal([(int?)null]);
            observer.Commands[0].Should().ContainEquivalentOf("left join");
        });
    }

    [Fact]
    public void StandaloneDefaultIfEmptyUsesExplicitNamedProjectionDefaults()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var page = rows.OrderByDescending(row => row.Id)
                .Select(row => new NamedProjection { Key = row.Id, Value = row.Id % 2 }).Skip(1).Take(2);
            var fallback = new NamedProjection { Key = 9, Value = 1 };
            page.DefaultIfEmpty(fallback).ToQueryCommand().ToArray().Select(row => (row.Key, row.Value))
                .Should().Equal((2, 0), (1, 1));
            page.DefaultIfEmpty(fallback).Where(row => row.Key < 3)
                .Select(row => row.Key).ToArray().Should().Equal(2, 1);
            page.Take(0).DefaultIfEmpty(fallback).Where(row => row.Value == 1).Select(row => row.Key)
                .Single().Should().Be(9);
            page.Take(0).DefaultIfEmpty(new NamedProjection { Key = 11, Value = 1 })
                .Where(row => row.Value == 1).Select(row => row.Key).Single().Should().Be(11);

            var nullable = rows.Where(row => row.Id == 1)
                .Select(row => new { A = row.Id == 1 ? null : (int?)row.Id, B = (string?)null });
            var defaultRow = new { A = (int?)9, B = (string?)"default" };
            nullable.DefaultIfEmpty(defaultRow).ToArray()
                .Should().Equal(new { A = (int?)null, B = (string?)null });
            nullable.Where(row => row.A == 7).DefaultIfEmpty(defaultRow).ToArray().Should().Equal(defaultRow);
            observer.Commands.Should().HaveCount(6).And.OnlyContain(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void StandaloneDefaultIfEmptyPreservesMappedRowsAndMaterializesMissingRowsAsNull()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (0), (1), (2);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable().OrderByDescending(row => row.Id);
            var defaults = rows.DefaultIfEmpty();
            defaults.ToQueryCommand().ToArray().Select(row => row!.Id).Should().Equal(2, 1, 0);
            defaults.Last()!.Id.Should().Be(0);
            defaults.Select(row => row!.Id).ToArray().Should().Equal(2, 1, 0);

            rows.Where(row => row.Id > 2).DefaultIfEmpty().Single().Should().BeNull();
            rows.Take(0).DefaultIfEmpty(null).ToQueryCommand().ToArray().Should().Equal([(ISimpleEntity?)null]);
            observer.Commands.Should().HaveCount(5).And.OnlyContain(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void StandaloneDefaultIfEmptyUsesExplicitMappedDefaults()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (0), (1), (2);";
            setup.ExecuteNonQuery();

            var rows = source.DataProvider.From<DefaultMappedRow>().AsQueryable().OrderByDescending(row => row.Key);
            var fallback = new DefaultMappedRow { Key = 9 };
            rows.DefaultIfEmpty(fallback).ToQueryCommand().ToArray()
                .Select(row => row.Key).Should().Equal(2, 1, 0);
            rows.Where(row => row.Key > 2).DefaultIfEmpty(fallback).Where(row => row.Key == 9)
                .Select(row => row.Key).Single().Should().Be(9);
            rows.Take(0).DefaultIfEmpty(new DefaultMappedRow { Key = 12 }).Single().Key.Should().Be(12);
            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase));
        });
    }

    [SqlTable("simple_entity")]
    public sealed class DefaultMappedRow
    {
        [Column("id")]
        public int Key { get; set; }
    }

    [Fact]
    public void CommandBackedScalarTerminalsKeepOnlyRowSelectingOrder()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var ordered = source.OrderByDescending(row => row.Id).Select(row => row.Id);
            var query = ordered.AsQueryable();

            query.Count().Should().Be(3);
            query.LongCount().Should().Be(3);
            query.Any().Should().BeTrue();
            query.Any(value => value == 1).Should().BeTrue();
            query.All(value => value > 0).Should().BeTrue();
            observer.Commands.Should().HaveCount(5);
            observer.Commands.Should().OnlyContain(sql => !sql.Contains("order by", StringComparison.OrdinalIgnoreCase));

            var page = ordered.Limit(1).AsQueryable();
            page.Count().Should().Be(1);
            page.Any(value => value == 1).Should().BeFalse();
            observer.Commands[^2].Should().ContainEquivalentOf("order by");
            observer.Commands[^1].Should().ContainEquivalentOf("order by");

            var hiddenKeyPage = source.OrderByDescending(row => row.Id).Limit(1)
                .Select(row => row.Id % 3).AsQueryable();
            hiddenKeyPage.Count(value => value == 0).Should().Be(1);
            hiddenKeyPage.LongCount(value => value == 1).Should().Be(0);
        });
    }

    [Fact]
    public void RowTerminalsApplyToTheCombinedResultsOfSetOperations()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var root = source.AsQueryable();
            var low = root.Where(row => row.Id <= 2).Select(row => row.Id);
            var high = root.Where(row => row.Id >= 2).Select(row => row.Id);
            var overlap = low.Intersect(high);
            overlap.Single().Should().Be(2);
            low.Except(low).FirstOrDefault().Should().Be(0);
            low.Union(high).First().Should().BeOneOf(1, 2, 3);

            var repeated = overlap.Concat(overlap);
            FluentActions.Invoking(() => repeated.SingleOrDefault()).Should().Throw<InvalidOperationException>();
            repeated.ToQueryCommand().ToArray().Should().Equal(2, 2);
            observer.Commands.Should().HaveCount(5);
        });
    }

    [Fact]
    public void PositionalOperatorsUseOrderedSetResults()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable().Select(row => row.Id);
            var combined = rows.Where(id => id <= 2).Union(rows.Where(id => id >= 2));
            var ordered = combined.OrderBy(id => id);

            ordered.ElementAt(1).Should().Be(2);
            ordered.ElementAt(^1).Should().Be(3);
            ordered.Reverse().ToQueryCommand().ToArray().Should().Equal(3, 2, 1);

            var nativeOrdered = combined.ToQueryCommand().OrderByDescending(1).AsQueryable();
            nativeOrdered.ElementAt(0).Should().Be(3);
            nativeOrdered.ElementAt(^1).Should().Be(1);
            nativeOrdered.Last().Should().Be(1);
            nativeOrdered.Skip(1).Take(1).ToArray().Should().Equal(2);
            observer.Commands.Should().HaveCount(7).And.OnlyContain(sql =>
                sql.Contains("union", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void TakeRangePreservesOrderAndComposesWithNativePaging()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);
            ordered.Take(1..3).ToArray().Should().Equal(2, 3);
            ordered.Take(1..^1).ToArray().Should().Equal(2, 3, 4);
            ordered.Take(^3..^1).ToQueryCommand().ToArray().Should().Equal(3, 4);
            ordered.Take(1..4).Take(^2..).ToArray().Should().Equal(3, 4);
            ordered.Take(..).ToArray().Should().Equal(1, 2, 3, 4, 5);
            ordered.Take(^10..^1).ToArray().Should().Equal(1, 2, 3, 4);
            observer.Commands.Should().HaveCount(6);
            observer.Commands.Clear();

            ordered.Take(3..1).ToArray().Should().BeEmpty();
            ordered.Take(^1..^3).Count().Should().Be(0);
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void TakeRangeFromTailToHeadUsesThePositionsOfTheInputPage()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);
            ordered.Take(^3..4).ToQueryCommand().ToArray().Should().Equal(3, 4);
            ordered.Take(^2..2).ToArray().Should().BeEmpty();
            ordered.Take(^10..2).ToArray().Should().Equal(1, 2);
            ordered.Skip(1).Take(3).Take(^2..2).ToArray().Should().Equal(3);
            ordered.Take(^3..4).Count().Should().Be(2);
            ordered.Take(^3..4).Where(id => id >= 3).Take(^1..).ToArray().Should().Equal(4);
            observer.Commands.Should().HaveCount(6);
        });
    }

    [Fact]
    public void MixedTakeRangeKeepsMappedAndNamedRowsComposable()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderByDescending(row => row.Id);
            ordered.Take(^3..4).ToQueryCommand().ToArray().Select(row => row.Id).Should().Equal(3, 2);
            ordered.Take(^2..2).ToArray().Should().BeEmpty();

            var page = ordered.Select(row => new NamedProjection { Key = row.Id, Value = row.Id % 2 }).Skip(1).Take(4);
            var slice = page.Take(^3..3);
            slice.ToArray().Select(row => (row.Key, row.Value)).Should().Equal((3, 1), (2, 0));
            slice.Where(row => row.Value == 0).Select(row => row.Key).ToArray().Should().Equal(2);
            page.Take(^2..3).Select(row => row.Key).ToArray().Should().Equal(2);

            observer.Commands.Should().HaveCount(5).And.OnlyContain(sql =>
                sql.Contains("row_number", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void MixedTakeRangeUsesSortKeysOmittedByNamedProjections()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderByDescending(row => row.Id);
            var named = ordered.Select(row => new NamedProjection { Key = -row.Id, Value = row.Id % 2 });
            var anonymous = ordered.Select(row => new { Value = -row.Id });

            named.Skip(1).Take(4).Take(^3..3).ToQueryCommand().ToArray()
                .Select(row => (row.Key, row.Value)).Should().Equal((-3, 1), (-2, 0));
            anonymous.Take(^3..4).Select(row => row.Value).ToArray().Should().Equal(-3, -2);
            anonymous.Take(^1..2).ToArray().Should().BeEmpty();
            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("row_number", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void MixedTakeRangeUsesSortKeysOmittedByTheScalarProjection()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var values = source.AsQueryable().OrderByDescending(row => row.Id).Select(row => row.Id % 2);
            values.Take(^3..4).ToQueryCommand().ToArray().Should().Equal(1, 0);
            values.Skip(1).Take(3).Take(^2..2).ToArray().Should().Equal(1);
            observer.Commands.Should().HaveCount(2);
        });
    }

    [Fact]
    public void NamedProjectionKeepsExposedSortKeysAcrossDerivedQueries()
    {
        WithSource((source, _, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var page = source.AsQueryable().OrderByDescending(row => row.Id)
                .Select(row => new NamedProjection { Key = row.Id, Value = row.Id % 2 })
                .Skip(1).Take(3);

            page.Where(row => row.Value == 0).ToQueryCommand().ToArray().Select(row => row.Key).Should().Equal(4, 2);
            page.Reverse().ToArray().Select(row => row.Key).Should().Equal(2, 3, 4);
            page.Select(row => row.Key).ToArray().Should().Equal(4, 3, 2);
        });
    }

    private sealed class NamedProjection
    {
        public int Key { get; init; }
        public int Value { get; init; }
    }

    [Fact]
    public void DerivedScalarPageRebindsComputedSortKeys()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var page = source.OrderBy(row => row.Id % 2).OrderByDescending(row => row.Id)
                .Limit(4).Select(row => row.Id).AsQueryable();
            var filtered = page.Where(id => id > 2);

            filtered.ToQueryCommand().ToArray().Should().Equal(4, 5, 3);
            filtered.Select(id => id + 10).ToArray().Should().Equal(14, 15, 13);
            observer.Commands.Should().HaveCount(2);
        });
    }

    [Fact]
    public void DerivedNamedPagesRebindComputedSortKeys()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.OrderBy(row => row.Id % 2).OrderByDescending(row => row.Id).Limit(4);
            var anonymous = ordered.Select(row => new { Key = row.Id }).AsQueryable();
            var named = ordered.Select(row => new NamedProjection { Key = row.Id, Value = row.Id * 2 }).AsQueryable();

            anonymous.Where(row => row.Key > 2).Select(row => row.Key).ToArray().Should().Equal(4, 5, 3);
            named.Where(row => row.Key > 2).Select(row => row.Value).ToArray().Should().Equal(8, 10, 6);
            observer.Commands.Should().HaveCount(2);
        });
    }

    [Fact]
    public void NamedProjectionKeepsHiddenSortKeysAcrossDerivedQueries()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var page = source.AsQueryable().OrderByDescending(row => row.Id)
                .Select(row => new NamedProjection { Value = row.Id % 3 })
                .Skip(1).Take(3);

            page.Where(row => row.Value != 0).ToQueryCommand().ToArray().Select(row => row.Value).Should().Equal(1, 2);
            page.Select(row => row.Value).ToArray().Should().Equal(1, 0, 2);
            page.Reverse().ToArray().Select(row => row.Value).Should().Equal(2, 0, 1);
            observer.Commands.Should().HaveCount(3);
        });
    }

    [Fact]
    public void ExplicitRowDefaultsApplyOnlyToEmptySqlResults()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var values = source.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);
            values.Take(0).FirstOrDefault(-1).Should().Be(-1);
            observer.Commands.Should().BeEmpty();

            values.FirstOrDefault(value => value > 3, -1).Should().Be(-1);
            values.LastOrDefault(value => value < 3, -1).Should().Be(2);
            values.Take(2).LastOrDefault(-1).Should().Be(2);
            values.Where(value => value < 0).SingleOrDefault(-1).Should().Be(-1);
            values.SingleOrDefault(value => value == 3, -1).Should().Be(3);
            FluentActions.Invoking(() => values.SingleOrDefault(-1)).Should().Throw<InvalidOperationException>();

            var nullableValues = source.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id == 1 ? null : (int?)row.Id);
            nullableValues.FirstOrDefault((int?)9).Should().BeNull();
            observer.Commands.Should().HaveCount(7);
        });
    }

    [Fact]
    public void SelectManyNamedNullDefaultDistinguishesMissingRowsFromNullColumns()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var named = source.Select(row => new { Value = row.Id == 2 ? (int?)null : row.Id }).AsQueryable();
            var ordered = rows.OrderBy(row => row.Id);
            ordered.SelectMany(_ => named.OrderByDescending(match => match.Value == null)
                    .DefaultIfEmpty(), (_, match) => match != null ? match.Value : -1)
                .ToQueryCommand().ToArray().Should().Equal(null, 1, null, 1);
            ordered.SelectMany(_ => named.Where(match => match.Value > 5).DefaultIfEmpty(null),
                    (left, match) => null == match ? -left.Id : match.Value)
                .ToArray().Should().Equal(-1, -2);
            ordered.SelectMany(_ => rows.Select(row => new { Value = (int?)row.Id }).Take(0).DefaultIfEmpty(),
                    (left, match) => match == null ? -left.Id : match.Value)
                .ToArray().Should().Equal(-1, -2);

            var nullable = named.Where(match => match.Value == null);
            nullable.DefaultIfEmpty().ToQueryCommand().ToArray()
                .Should().Equal(new { Value = (int?)null });
            var missing = named.Where(match => match.Value > 5).DefaultIfEmpty(null);
            missing.ToArray().Should().ContainSingle().Which.Should().BeNull();
            missing.Where(match => match == null).Select(match => match == null ? -1 : match.Value)
                .ToArray().Should().Equal(-1);
            nullable.DefaultIfEmpty().Where(match => match != null).Select(match => match!.Value)
                .ToArray().Should().Equal((int?)null);
            ordered.Select(row => new { row.Id }).DefaultIfEmpty().Where(row => row != null)
                .Select(row => row!.Id).ToArray().Should().Equal(1, 2);
            ordered.Where(left => left.Id == 1).SelectMany(_ => nullable.DefaultIfEmpty())
                .ToArray().Should().Equal(new { Value = (int?)null });
            ordered.SelectMany(_ => named.Where(match => match.Value > 5).DefaultIfEmpty(),
                    (left, match) => new { left.Id, Match = match })
                .ToQueryCommand().ToArray().Should().OnlyContain(row => row.Match == null);

            var dto = rows.Select(row => new NamedProjection { Key = row.Id, Value = row.Id * 2 });
            dto.DefaultIfEmpty().ToArray().Select(row => row!.Value).Should().Equal(2, 4);
            dto.Take(0).DefaultIfEmpty().ToArray().Should().ContainSingle().Which.Should().BeNull();
        });
    }

    [Fact]
    public void RowTerminalsPreservePagingAndDoNotMutateTheSuppliedCommand()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var command = source.Select(row => new { row.Id }).OrderByDescending(row => row.Id);
            var root = command.AsQueryable();
            root.First().Id.Should().Be(3);
            root.FirstOrDefault()!.Id.Should().Be(3);
            root.Take(1).Single().Id.Should().Be(3);
            root.Skip(2).SingleOrDefault()!.Id.Should().Be(1);
            FluentActions.Invoking(() => root.Single()).Should().Throw<InvalidOperationException>();
            command.ToArray().Select(row => row.Id).Should().Equal(3, 2, 1);

            var mapped = source.AsQueryable();
            mapped.First(row => row.Id == 2).Id.Should().Be(2);
            mapped.SingleOrDefault(row => row.Id == 8).Should().BeNull();
            mapped.Select(row => new { Twice = row.Id * 2 }).Single(row => row.Twice == 4).Twice.Should().Be(4);

            Expression<Func<IQueryable<int>, int>> first = rows => Queryable.First(rows);
            var projection = source.AsQueryable().Where(row => row.Id == 2).Select(row => row.Id);
            var call = Expression.Call(((MethodCallExpression)first.Body).Method, projection.Expression);
            projection.Provider.Execute(call).Should().Be(2);
            observer.Commands.Should().NotBeEmpty();
            observer.Commands.Clear();

            root.Take(0).FirstOrDefault().Should().BeNull();
            root.Take(0).SingleOrDefault().Should().BeNull();
            FluentActions.Invoking(() => root.Take(0).First()).Should().Throw<InvalidOperationException>()
                .WithMessage("*no elements*");
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void AnyUsesNativeExistenceForPredicatesAndProjectedQueries()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var filtered = root.Where(row => row.Id > 2);
            filtered.Any().Should().BeTrue();
            filtered.Any(row => row.Id < 3).Should().BeFalse();
            root.Any(row => row.Id == 2).Should().BeTrue();

            var projection = filtered.Select(row => row.Id);
            projection.Any().Should().BeTrue();
            Expression<Func<IQueryable<int>, bool>> any = rows => Queryable.Any(rows);
            var call = Expression.Call(((MethodCallExpression)any.Body).Method, projection.Expression);
            projection.Provider.Execute(call).Should().Be(true);
            observer.Commands.Should().HaveCount(5).And.OnlyContain(sql =>
                sql.Contains("EXISTS", StringComparison.OrdinalIgnoreCase));
            observer.Commands.Clear();

            projection.Take(0).Any().Should().BeFalse();
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void AllAndContainsKeepScalarAndNullSemanticsInTheDatabase()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            root.All(row => row.Id > 0).Should().BeTrue();
            root.All(row => row.Id < 3).Should().BeFalse();
            root.Where(row => row.Id < 0).All(row => row.Id == 1).Should().BeTrue();

            var projection = root.Select(row => row.Id == 1 ? (int?)null : row.Id);
            projection.Contains(null).Should().BeTrue();
            projection.Contains(2).Should().BeTrue();
            projection.Contains(4).Should().BeFalse();
            projection.All(value => value > 0).Should().BeFalse();
            projection.Take(0).All(value => value > 0).Should().BeTrue();
            observer.Commands.Should().HaveCount(7).And.OnlyContain(sql =>
                sql.Contains("EXISTS", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void AggregatesUseNativeScalarsAndKeepLinqRulesForEmptyAndNullableInputs()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            root.Where(row => row.Id > 1).Average(row => row.Id).Should().Be(2.5);
            root.Sum(row => row.Id).Should().Be(6);
            root.Min(row => row.Id).Should().Be(1);
            root.Max(row => row.Id).Should().Be(3);

            var projection = root.Select(row => row.Id == 1 ? (int?)null : row.Id);
            projection.Sum().Should().Be(5);
            projection.Average().Should().Be(2.5);
            projection.Min().Should().Be(2);
            projection.Max().Should().Be(3);
            projection.Take(1).Take(0).Sum().Should().Be(0);
            projection.Take(0).Average().Should().BeNull();

            root.Where(row => row.Id < 0).Sum(row => row.Id).Should().Be(0);
            root.Where(row => row.Id == 1).Max(row => (int?)null).Should().BeNull();
            FluentActions.Invoking(() => root.Where(row => row.Id < 0).Average(row => row.Id))
                .Should().Throw<InvalidOperationException>().WithMessage("*no elements*");
            observer.Commands.Should().HaveCount(11);
            observer.Commands[0].ToUpperInvariant().Should().Contain("AVG(");
            observer.Commands[1].ToUpperInvariant().Should().Contain("SUM(");

            Expression<Func<IQueryable<int?>, int?>> sum = rows => Queryable.Sum(rows);
            var call = Expression.Call(((MethodCallExpression)sum.Body).Method, projection.Expression);
            projection.Provider.Execute(call).Should().Be(5);
        });
    }

    [Fact]
    public void StandaloneGroupJoinProjectsSqlSummariesWithoutCollapsingOuterRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.Where(row => row.Id <= 3).Select(row => row.Id)
                .Concat(rows.Where(row => row.Id == 2).Select(row => row.Id))
                .OrderByDescending(id => id);
            var inner = rows.Where(row => row.Id >= 2);
            var query = outer.GroupJoin(inner, id => id == 1 ? (int?)null : id % 2,
                row => row.Id == 4 ? (int?)null : row.Id % 2,
                (id, group) => new { Id = id, Matches = group.LongCount(), HasMatches = group.Any() });

            query.ToQueryCommand().ToArray().Should().Equal(
                new { Id = 3, Matches = 1L, HasMatches = true },
                new { Id = 2, Matches = 1L, HasMatches = true },
                new { Id = 2, Matches = 1L, HasMatches = true },
                new { Id = 1, Matches = 0L, HasMatches = false });

            query.Where(row => row.Matches > 0).Select(row => row.Id).ToArray().Should().Equal(3, 2, 2);

            var empty = outer.GroupJoin(inner.Take(0), id => id, row => row.Id, (id, group) => group.LongCount());
            empty.ToArray().Should().Equal(0L, 0L, 0L, 0L);
            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("group by", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void StandaloneGroupJoinMatchesNullableComponentsOfCompositeKeys()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.Where(row => row.Id < 4).OrderBy(row => row.Id);
            var inner = rows.Where(row => row.Id > 3);
            var query = outer.GroupJoin(inner,
                row => new { Bucket = row.Id % 2, Part = row.Id == 2 ? (int?)null : 1 },
                row => new { Bucket = row.Id % 2, Part = row.Id == 5 ? (int?)1 : null },
                (row, matches) => new { row.Id, Rows = matches.LongCount(), HasMatches = matches.Any() });

            query.ToQueryCommand().ToArray().Should().Equal(
                new { Id = 1, Rows = 1L, HasMatches = true },
                new { Id = 2, Rows = 2L, HasMatches = true },
                new { Id = 3, Rows = 1L, HasMatches = true });
            observer.Commands.Should().ContainSingle(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("group by", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void StandaloneGroupJoinMaterializesNestedCollectionsWithoutMergingOuterOccurrences()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.Where(row => row.Id < 4).Concat(rows.Where(row => row.Id == 2))
                .OrderByDescending(row => row.Id);
            var inner = rows.Where(row => row.Id > 2).OrderByDescending(row => row.Id);
            var query = outer.GroupJoin(inner, row => row.Id == 1 ? (int?)null : 1,
                row => row.Id == 5 ? (int?)null : 1,
                (row, matches) => new { row.Id, Nested = new { Matches = matches } });
            observer.Commands.Should().BeEmpty();

            var result = query.ToArray();
            result.Select(row => row.Id).Should().Equal(3, 2, 2, 1);
            result.Take(3).Should().OnlyContain(row => row.Nested.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 3 }));
            result[3].Nested.Matches.Should().BeEmpty();
            result[1].Nested.Matches.Should().NotBeSameAs(result[2].Nested.Matches);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            var exported = query.ToQueryCommand().ToArray();
            exported.Select(row => row.Id).Should().Equal(3, 2, 2, 1);
            exported[0].Nested.Matches.Select(row => row.Id).Should().Equal(4, 3);
            exported[3].Nested.Matches.Should().BeEmpty();

            observer.Commands.Clear();
            var sequence = query.ToQueryCommand().ToEnumerable();
            observer.Commands.Should().BeEmpty();
            sequence.Select(row => row.Id).Should().Equal(3, 2, 2, 1);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            var reimported = query.ToQueryCommand().AsQueryable();
            reimported.ToArray().Select(row => row.Id).Should().Equal(3, 2, 2, 1);
            FluentActions.Invoking(() => reimported.Where(row => row.Id > 1))
                .Should().Throw<NotSupportedException>().WithMessage("*collection result supports*");

            observer.Commands.Clear();
            var page = query.Where(row => row.Id >= 2).OrderBy(row => row.Id)
                .Skip(1).Take(2).Reverse().ToQueryCommand().ToArray();
            page.Select(row => row.Id).Should().Equal(3, 2);
            page.Should().OnlyContain(row => row.Nested.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 3 }));
            observer.Commands.Should().ContainSingle(sql =>
                sql.Contains("limit", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("left join", StringComparison.OrdinalIgnoreCase));

            query.Take(1..^1).ToArray().Select(row => row.Id).Should().Equal(2, 2);
            query.Take(0).ToArray().Should().BeEmpty();
            FluentActions.Invoking(() => query.Where(row => row.Nested.Matches.First().Id > 0))
                .Should().Throw<NotSupportedException>();

            observer.Commands.Clear();
            var matched = query.Where(row => row.Nested.Matches.Any(match => match.Id == row.Id + 1))
                .Take(2).ToQueryCommand().ToArray();
            matched.Select(row => row.Id).Should().Equal(3, 2);
            matched.Should().OnlyContain(row => row.Nested.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 3 }));
            observer.Commands.Should().ContainSingle(sql =>
                sql.Contains("exists", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("left join", StringComparison.OrdinalIgnoreCase));
            query.Where(row => !row.Nested.Matches.Any()).ToArray().Select(row => row.Id).Should().Equal(1);
            query.Where(row => row.Nested.Matches.All(match => match.Id < 4)).ToArray()
                .Select(row => row.Id).Should().Equal(1);
            query.Where(row => row.Nested.Matches.Count() == 0).ToArray()
                .Select(row => row.Id).Should().Equal(1);
            var minimum = 1;
            var counted = query.Where(row => row.Nested.Matches.Count(match => match.Id > 3) >= minimum
                && row.Nested.Matches.LongCount(match => match.Id > row.Id) == 2L).ToQueryCommand();
            var countedRows = counted.ToArray();
            countedRows.Select(row => row.Id).Should().Equal(2, 2);
            countedRows.Should().OnlyContain(row => row.Nested.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 3 }));
            minimum = 2;
            counted.ToArray().Should().BeEmpty();

            observer.Commands.Clear();
            var ranked = query.OrderBy(row => row.Nested.Matches.Count())
                .ThenBy(row => row.Nested.Matches.LongCount(match => match.Id > row.Id))
                .Skip(1).Take(2).ToQueryCommand().ToArray();
            ranked.Select(row => row.Id).Should().Equal(3, 2);
            ranked.Should().OnlyContain(row => row.Nested.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 3 }));
            observer.Commands.Should().ContainSingle(sql =>
                sql.Contains("count(", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("order by", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("limit", StringComparison.OrdinalIgnoreCase));

            var projected = query.Select(row => new { RowId = row.Id, Items = row.Nested.Matches })
                .Where(row => row.Items.Any(match => match.Id > row.RowId))
                .OrderBy(row => row.RowId).Skip(1).Take(1)
                .Select(row => row.Items).ToQueryCommand().AsQueryable().ToArray();
            projected.Should().ContainSingle().Which.Select(match => match.Id).Should().Equal(4, 3);

            observer.Commands.Clear();
            query.Select(row => row.Id).ToQueryCommand().ToArray().Should().Equal(3, 2, 2, 1);
            observer.Commands.Should().ContainSingle().Which.ToUpperInvariant().Should().NotContain("LEFT JOIN");

            observer.Commands.Clear();
            query.Count().Should().Be(4);
            query.Skip(1).Take(2).LongCount(row => row.Nested.Matches.Any()).Should().Be(2);
            query.Any(row => row.Nested.Matches.Count() == 0).Should().BeTrue();
            query.All(row => row.Nested.Matches.Any()).Should().BeFalse();
            query.Where(row => row.Id != 1).All(row => row.Nested.Matches.Any()).Should().BeTrue();
            observer.Commands.Should().HaveCount(5).And.OnlyContain(sql =>
                !sql.Contains("left join", StringComparison.OrdinalIgnoreCase)
                && !sql.Contains("__nextorm_collection_present", StringComparison.OrdinalIgnoreCase));

            observer.Commands.Clear();
            query.Count(row => row.Nested.Matches.Where(match => match.Id > row.Id).Where(match => match.Id != 4).Any())
                .Should().Be(2);
            query.Count(row => row.Nested.Matches.Where(match => match.Id > row.Id).All(match => match.Id >= 4))
                .Should().Be(2);
            query.Count(row => row.Nested.Matches.Where(match => match.Id > row.Id).LongCount() == 2L)
                .Should().Be(2);
            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                !sql.Contains("left join", StringComparison.OrdinalIgnoreCase));

            observer.Commands.Clear();
            query.First(row => row.Nested.Matches.Any()).Nested.Matches.Select(match => match.Id).Should().Equal(4, 3);
            observer.Commands.Should().ContainSingle(sql =>
                sql.Contains("left join", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("limit", StringComparison.OrdinalIgnoreCase));
            query.Last().Id.Should().Be(1);
            query.Take(2).Last().Id.Should().Be(2);
            query.ElementAt(1).Nested.Matches.Select(match => match.Id).Should().Equal(4, 3);
            query.ElementAt(^1).Id.Should().Be(1);
            query.ElementAtOrDefault(^0).Should().BeNull();
            query.Single(row => row.Id == 3).Nested.Matches.Select(match => match.Id).Should().Equal(4, 3);
            FluentActions.Invoking(() => query.Single(row => row.Id == 2))
                .Should().Throw<InvalidOperationException>().WithMessage("*more than one element*");
            query.Where(row => row.Id < 0).FirstOrDefault(result[0]).Should().BeSameAs(result[0]);

            var empty = rows.Where(row => row.Id == 1).GroupJoin(rows.Take(0),
                left => left.Id, right => right.Id, (_, matches) => matches);
            empty.ToArray().Should().ContainSingle().Which.Should().BeEmpty();
            empty.Where(matches => matches.Any()).ToArray().Should().BeEmpty();
            empty.Where(matches => matches.All(match => match.Id > 0)).ToArray().Should().ContainSingle();
            empty.Where(matches => matches.Count() == 0 && matches.LongCount() == 0L).ToArray().Should().ContainSingle();
            empty.OrderByDescending(matches => matches.Any()).ToArray().Should().ContainSingle().Which.Should().BeEmpty();

            var named = rows.Where(row => row.Id == 3).Select(row => new { Value = row.Id == 3 ? null : (int?)row.Id });
            var namedGroup = rows.Where(row => row.Id == 1).GroupJoin(named,
                left => left.Id > 0, _ => true, (_, matches) => matches);
            namedGroup.ToArray().Should().ContainSingle().Which.Should().Equal(new { Value = (int?)null });
            namedGroup.Where(matches => matches.All(match => match.Value > 0)).ToArray().Should().BeEmpty();
        });
    }

    [Fact]
    public void StandaloneGroupJoinMaterializesScalarOperands()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.Where(row => row.Id <= 3).Select(row => row.Id).OrderByDescending(value => value);
            var inner = rows.Where(row => row.Id >= 3).Select(row => row.Id == 5 ? null : (int?)row.Id)
                .OrderByDescending(value => value);
            var query = outer.GroupJoin(inner, value => value == 1 ? 1 : 2, _ => 2,
                (value, matches) => new { Value = value, Matches = matches });

            var result = query.ToQueryCommand().ToArray();
            result.Select(row => row.Value).Should().Equal(3, 2, 1);
            result[0].Matches.Should().Equal(4, 3, null);
            result[1].Matches.Should().Equal(4, 3, null);
            result[2].Matches.Should().BeEmpty();
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            observer.Commands.Clear();
            var minimum = 3;
            var filtered = query.Where(row => row.Matches.LongCount(value => value >= row.Value) >= minimum)
                .OrderBy(row => row.Matches.Count(value => value > row.Value))
                .ThenBy(row => row.Value).ToQueryCommand();
            filtered.ToArray().Should().BeEmpty();
            minimum = 2;
            var filteredRows = filtered.ToArray();
            filteredRows.Select(row => row.Value).Should().Equal(3, 2);
            filteredRows.Should().OnlyContain(row => row.Matches.SequenceEqual(new int?[] { 4, 3, null }));
            observer.Commands.Should().HaveCount(2).And.OnlyContain(sql =>
                sql.Contains("count(", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("order by", StringComparison.OrdinalIgnoreCase));

            var ranked = query.OrderBy(row => row.Matches.Any(value => value >= row.Value))
                .ThenByDescending(row => row.Matches.Count(value => value > row.Value))
                .Take(2).ToArray();
            ranked.Select(row => row.Value).Should().Equal(1, 2);
            ranked[0].Matches.Should().BeEmpty();
            ranked[1].Matches.Should().Equal(4, 3, null);

            var zero = rows.Where(row => row.Id == 2).Select(row => row.Id - 2);
            var values = outer.GroupJoin(zero, value => value - 2, value => value, (_, matches) => matches).ToArray();
            values[0].Should().BeEmpty();
            values[1].Should().Equal(0);
            values[2].Should().BeEmpty();
        });
    }

    [Fact]
    public void StandaloneGroupJoinMaterializesNamedOuterRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.Select(row => new { Key = row.Id % 2, Code = row.Id * 10 })
                .OrderByDescending(row => row.Code).Take(3);
            var inner = rows.Where(row => row.Id < 4).Select(row => new { Key = row.Id % 2, Value = row.Id });
            var query = outer.GroupJoin(inner, row => row.Key, row => row.Key, (row, matches) => new { Row = row, Matches = matches });

            var result = query.ToArray();
            result.Select(row => row.Row.Code).Should().Equal(50, 40, 30);
            result[0].Matches.Select(row => row.Value).Should().BeEquivalentTo(new[] { 1, 3 });
            result[1].Matches.Select(row => row.Value).Should().Equal(2);
            result[2].Matches.Select(row => row.Value).Should().BeEquivalentTo(new[] { 1, 3 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            var duplicateRows = rows.Where(row => row.Id <= 2).Select(row => new { Key = (int?)null });
            var groups = duplicateRows.GroupJoin(inner, row => row.Key, row => (int?)row.Key, (_, matches) => matches).ToArray();
            groups.Should().HaveCount(2).And.OnlyContain(group => !group.Any());
            groups[0].Should().NotBeSameAs(groups[1]);
        });
    }

    [Fact]
    public void JoinTranslatesScalarKeysAndKeepsBothSourcePredicates()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setupCommand.ExecuteNonQuery();

            var left = source.AsQueryable().Where(row => row.Id <= 3);
            var right = source.AsQueryable().Where(row => row.Id >= 2);
            var query = left.Join(right, row => row.Id, row => row.Id, (l, r) => new { l.Id, Doubled = r.Id * 2 });
            var recreated = query.Provider.CreateQuery(query.Expression);
            observer.Commands.Should().BeEmpty();

            var derived = source.Where(row => row.Id >= 2).ToCommand();
            var expected = source.Where(row => row.Id <= 3)
                .Join(derived, (l, r) => l.Id == r.Id)
                .Select(row => new { row.Item1.Id, Doubled = row.Item2.Id * 2 }).ToArray();
            expected.Select(row => row.Doubled).Should().BeEquivalentTo(new[] { 4, 6 });
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            query.ToArray().Should().BeEquivalentTo(expected);
            Enumerable.Cast<object>(recreated).ToArray().Should().BeEquivalentTo(expected.Cast<object>());
            observer.Commands.Should().Equal(sql, sql);
            query.Count().Should().Be(2);
        });
    }

    [Fact]
    public void JoinTranslatesCompositeKeysWithNullablePartsOnProjectedInputs()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setup.ExecuteNonQuery();

            var left = source.AsQueryable().Where(row => row.Id <= 3)
                .Select(row => new { row.Id, Part = row.Id <= 2 ? (int?)null : row.Id });
            var right = source.AsQueryable().Where(row => row.Id >= 2)
                .Select(row => new { row.Id, Part = row.Id == 2 ? (int?)null : row.Id + 1 });
            var query = left.Join(right,
                row => new { row.Id, row.Part },
                row => new { row.Id, row.Part },
                (l, r) => new { Left = l.Id, Right = r.Id });
            observer.Commands.Should().BeEmpty();

            query.ToQueryCommand().ToArray().Should().Equal(new { Left = 2, Right = 2 });
            observer.Commands.Should().ContainSingle().Which.Should()
                .ContainEquivalentOf("join").And.ContainEquivalentOf("is null");
        });
    }

    [Fact]
    public void GroupByProjectsKeysAndCountsThroughNativeGrouping()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var grouped = root.GroupBy(row => row.Id % 2);
            var recreated = (IQueryable<IGrouping<int, ISimpleEntity>>)grouped.Provider.CreateQuery(grouped.Expression);
            var query = recreated.Select(group => new { Parity = group.Key, Count = group.Count(), LongCount = group.LongCount() });
            var direct = root.GroupBy(row => row.Id % 2, (key, group) =>
                new { Parity = key, Count = group.Count(), LongCount = group.LongCount() });
            observer.Commands.Should().BeEmpty();

            var expected = source.GroupBy(row => row.Id % 2)
                .Select(row => new { Parity = row.Id % 2, Count = SqlFunctions.Sql.count(), LongCount = SqlFunctions.Sql.count_big() })
                .ToArray();
            expected.Should().BeEquivalentTo(new[]
            {
                new { Parity = 0, Count = 1, LongCount = 1L },
                new { Parity = 1, Count = 2, LongCount = 2L },
            });
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            query.ToArray().Should().BeEquivalentTo(expected);
            direct.ToArray().Should().BeEquivalentTo(expected);
            observer.Commands.Should().Equal(sql, sql);
            query.Count().Should().Be(2);

            observer.Commands.Clear();
            var groups = grouped.ToArray();
            groups.Should().HaveCount(2);
            groups.Single(group => group.Key == 0).Select(row => row.Id).Should().Equal(2);
            groups.Single(group => group.Key == 1).Select(row => row.Id).Should().BeEquivalentTo(new[] { 1, 3 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank()");

            observer.Commands.Clear();
            var statistics = grouped.Select(group => new
            {
                Parity = group.Key,
                Sum = group.Sum(row => row.Id),
                NullableSum = group.Sum(row => row.Id > 1 ? (int?)null : row.Id),
                Average = group.Average(row => row.Id),
                Min = group.Min(row => row.Id),
                Max = group.Max(row => row.Id),
            });
            statistics.ToArray().Should().BeEquivalentTo(new[]
            {
                new { Parity = 0, Sum = 2, NullableSum = (int?)0, Average = 2d, Min = 2, Max = 2 },
                new { Parity = 1, Sum = 4, NullableSum = (int?)1, Average = 2d, Min = 1, Max = 3 },
            });
            observer.Commands.Should().ContainSingle().Which.Should()
                .ContainEquivalentOf("group by").And.ContainEquivalentOf("sum(").And.ContainEquivalentOf("avg(");
        });
    }

    [Fact]
    public void WhereAfterOrderingPreservesTheOrderOfSurvivingRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var input = source.Select(row => new { row.Id, Parity = row.Id % 2 });
            var expected = source.DataProvider!.From(input).Where(row => row.Id > 1)
                .Select(row => new { row.Id, row.Parity })
                .OrderBy(row => row.Parity).OrderByDescending(row => row.Id).Limit(3).ToArray();
            expected.Select(row => row.Id).Should().Equal(4, 2, 5);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = input.AsQueryable().OrderBy(row => row.Parity).ThenByDescending(row => row.Id)
                .Where(row => row.Id > 1).Take(3);
            query.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
        });
    }

    [Fact]
    public void WherePreservesAnOrderingKeyOmittedFromItsInputProjection()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderByDescending(row => row.Id);
            ordered.Select(row => row.Id * 2).Where(value => value > 4).ToQueryCommand()
                .ToArray().Should().Equal(10, 8, 6);

            var page = ordered.Skip(1).Select(row => new { Value = row.Id * 2 }).Take(3);
            var filtered = page.Where(row => row.Value != 6).Where(row => row.Value < 9);
            filtered.ToArray().Select(row => row.Value).Should().Equal(8, 4);
            page.ToArray().Select(row => row.Value).Should().Equal(8, 6, 4);

            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
            observer.Commands.Clear();

            FluentActions.Invoking(() => ordered.Select(_ => Guid.NewGuid()).Where(value => value != Guid.Empty).ToArray())
                .Should().Throw<NotSupportedException>().WithMessage("*keys outside the derived result*");
            var nativePage = source.OrderBy(row => row.Id).Page(3, 1).AsQueryable().Select(row => row.Id * 2);
            FluentActions.Invoking(() => nativePage.Where(value => value != 6).ToArray())
                .Should().Throw<NotSupportedException>().WithMessage("*keys outside the derived result*");
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void ProjectionAndPositionalOperatorsPreserveHiddenSortKeys()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6);";
            setup.ExecuteNonQuery();

            var ordered = source.AsQueryable().OrderByDescending(row => row.Id);
            ordered.Select(row => row.Id * 2).Select(value => value + 1)
                .ToArray().Should().Equal(13, 11, 9, 7, 5, 3);

            var page = ordered.Select(row => new { Value = row.Id * 2 }).Skip(1).Take(3);
            page.Select(row => row.Value + 1).ToQueryCommand().ToArray().Should().Equal(11, 9, 7);
            page.OrderBy(row => row.Value % 4).ToArray().Select(row => row.Value).Should().Equal(8, 10, 6);
            page.OrderBy(row => row.Value % 4).ThenBy(row => row.Value)
                .ToArray().Select(row => row.Value).Should().Equal(8, 6, 10);
            page.Reverse().ToArray().Select(row => row.Value).Should().Equal(6, 8, 10);
            page.Last().Value.Should().Be(6);
            page.ElementAt(^2).Value.Should().Be(8);
            page.ToArray().Select(row => row.Value).Should().Equal(10, 8, 6);

            observer.Commands.Should().HaveCount(8).And.OnlyContain(sql =>
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void WhereAfterPagingPreservesTheWindowAndItsOrder()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var input = source.Select(row => new { row.Id });
            var window = input.OrderByDescending(row => row.Id).Page(3, 1);
            var expected = source.DataProvider!.From(window).Where(row => row.Id != 3)
                .Select(row => new { row.Id }).OrderByDescending(row => row.Id).ToArray();
            expected.Select(row => row.Id).Should().Equal(4, 2);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = input.AsQueryable().OrderByDescending(row => row.Id).Skip(1).Take(3)
                .Where(row => row.Id != 3);
            query.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
        });
    }

    [Fact]
    public void FiltersNestedProjectionsWithTheSameRowType()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var context = source.DataProvider!;
            var first = source.Select(row => new { Value = row.Id * 2 });
            var filtered = context.From(first).Where(row => row.Value > 2).Select(row => new { row.Value });
            var second = context.From(filtered).Select(row => new { Value = row.Value + 10 });
            var native = context.From(second).Where(row => row.Value < 19)
                .OrderByDescending(row => row.Value).Select(row => new { row.Value });
            var expected = native.ToArray();
            expected.Select(row => row.Value).Should().Equal(18, 16, 14);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = first.AsQueryable().Where(row => row.Value > 2)
                .Select(row => new { Value = row.Value + 10 })
                .Where(row => row.Value < 19).OrderByDescending(row => row.Value);
            query.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReprojectionPreservesOrderEvenWhenItDoesNotSelectTheSortKey(bool paged)
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var projected = source.Select(row => new { SortKey = row.Id, Value = row.Id * 10 });
            var input = paged ? projected.OrderByDescending(row => row.SortKey).Page(3, 1) : projected;
            var native = source.DataProvider!.From(input).OrderByDescending(row => row.SortKey)
                .Select(row => row.Value);
            var expected = native.ToArray();
            expected.Should().Equal(paged ? [40, 30, 20] : [50, 40, 30, 20, 10]);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            IQueryable<int> query;
            var ordered = projected.AsQueryable().OrderByDescending(row => row.SortKey);
            if (paged)
                query = ordered.Skip(1).Take(3).Select(row => row.Value);
            else
                query = ordered.Select(row => row.Value);

            query.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
            query.Count().Should().Be(expected.Length);
        });
    }

    [Fact]
    public void ScalarReprojectionPreservesOrderAndPaging()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var input = source.Select(row => row.Id * 10);
            var native = source.DataProvider!.From(input.OrderByDescending(value => value).Page(3, 1))
                .OrderByDescending(value => value).Select(value => -value);
            var expected = native.ToArray();
            expected.Should().Equal(-40, -30, -20);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = input.AsQueryable().OrderByDescending(value => value).Skip(1).Take(3)
                .Select(value => -value);
            query.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
        });
    }

    [Fact]
    public void DistinctAfterPagingDeduplicatesOnlyRowsInTheWindow()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setup.ExecuteNonQuery();

            var window = source.OrderBy(row => row.Id).Limit(2).Select(row => new { Bucket = (row.Id - 1) / 2 });
            var expected = source.DataProvider!.From(window).Select(row => new { row.Bucket }).Distinct().ToArray();
            expected.Should().Equal(new { Bucket = 0 });
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var distinct = window.AsQueryable().Distinct();
            distinct.ToQueryCommand().ToArray().Should().Equal(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
            distinct.Count().Should().Be(1);
        });
    }

    [Fact]
    public void GroupByBindsIndividualComponentsOfAnAnonymousKey()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setup.ExecuteNonQuery();

            var expected = source.GroupBy(row => new { Parity = row.Id % 2, Bucket = (row.Id - 1) / 3 })
                .Select(row => new { Parity = row.Id % 2, Bucket = (row.Id - 1) / 3, Count = SqlFunctions.Sql.count() })
                .ToArray();
            expected.Should().HaveCount(3);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = source.AsQueryable().GroupBy(row => new { Parity = row.Id % 2, Bucket = (row.Id - 1) / 3 });
            query.Select(group => new { group.Key.Parity, group.Key.Bucket, Count = group.Count() })
                .ToQueryCommand().ToArray().Should().BeEquivalentTo(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
            query.Count(group => group.Key.Bucket == 0).Should().Be(2);
        });
    }

    [Fact]
    public void GroupEnumerationPreservesOrderInsideAndBetweenGroups()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();
            var ordered = source.AsQueryable().OrderByDescending(row => row.Id).Take(4);
            var groups = ordered.GroupBy(row => row.Id % 2, row => row.Id).ToArray();
            groups.Select(group => group.Key).Should().Equal(1, 0);
            groups[0].Should().Equal(5, 3);
            groups[1].Should().Equal(4, 2);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank");
        });
    }

    [Fact]
    public void GroupEnumerationMaterializesCompositeKeysIncludingAnAllNullKey()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6);";
            setup.ExecuteNonQuery();
            var query = source.AsQueryable()
                .Select(row => new { row.Id, Parity = row.Id % 2 })
                .OrderByDescending(row => row.Id).Take(5)
                .GroupBy(row => new
                {
                    Parity = row.Id > 4 ? (int?)null : row.Parity,
                    Bucket = row.Id > 4 ? (int?)null : row.Id / 4,
                }, row => row.Id);

            for (var run = 0; run < 2; run++)
            {
                var groups = query.ToArray();
                groups.Select(group => (group.Key.Parity, group.Key.Bucket))
                    .Should().Equal((null, null), (0, 1), (1, 0), (0, 0));
                groups[0].Should().Equal(6, 5);
                groups[1].Should().Equal(4);
                groups[2].Should().Equal(3);
                groups[3].Should().Equal(2);
                observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank");
                observer.Commands.Clear();
            }
        });
    }

    [Fact]
    public void GroupEnumerationMaterializesFlatProjectedElements()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            var projected = source.AsQueryable().Select(row => new { row.Id, Parity = row.Id % 2 })
                .OrderByDescending(row => row.Id);
            var groups = projected.GroupBy(row => row.Parity).ToArray();
            groups.Select(group => group.Key).Should().Equal(1, 0);
            groups[0].Should().Equal(new { Id = 3, Parity = 1 }, new { Id = 1, Parity = 1 });
            groups[1].Should().Equal(new { Id = 2, Parity = 0 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank");
        });
    }

    [Fact]
    public void GroupTerminalsEvaluatePredicatesAsHaving()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var grouped = source.AsQueryable().GroupBy(row => row.Id % 2);
            var native = source.GroupBy(row => row.Id % 2).Having(row => SqlFunctions.Sql.count() > 1)
                .Select(row => new { Rows = SqlFunctions.Sql.count_big() });
            source.DataProvider!.From(native).Count().Should().Be(1);
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            grouped.Count(group => group.Count() > 1).Should().Be(1);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
            grouped.Count().Should().Be(2);
            grouped.LongCount(group => group.Key == 1).Should().Be(1L);
            grouped.Any(group => group.Count() > 2).Should().BeFalse();
            grouped.Any().Should().BeTrue();
            grouped.All(group => group.Count() > 0).Should().BeTrue();
            grouped.All(group => group.Key == 1).Should().BeFalse();
        });
    }

    [Fact]
    public void GroupByAfterProjectionSupportsElementAndResultSelectors()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var input = source.Select(row => new { Parity = row.Id % 2, Value = row.Id * 10 });
            var expected = source.DataProvider!.From(input).GroupBy(row => row.Parity)
                .Select(row => new
                {
                    Key = row.Parity,
                    Sum = SqlFunctions.Sql.sum((int?)row.Value) ?? 0,
                    Count = SqlFunctions.Sql.count(),
                })
                .ToArray();
            expected.Should().BeEquivalentTo(new[]
            {
                new { Key = 0, Sum = 20, Count = 1 },
                new { Key = 1, Sum = 40, Count = 2 },
            });
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var query = input.AsQueryable();
            var grouping = query.GroupBy(row => row.Parity, row => row.Value);
            var projected = grouping.Select(group => new { group.Key, Sum = group.Sum(), Count = group.Count() });
            var direct = query.GroupBy(row => row.Parity, row => row.Value,
                (key, group) => new { Key = key, Sum = group.Sum(), Count = group.Count() });

            projected.ToQueryCommand().ToArray().Should().BeEquivalentTo(expected);
            direct.ToArray().Should().BeEquivalentTo(expected);
            observer.Commands.Should().Equal(sql, sql);
            observer.Commands.Clear();

            var groups = grouping.ToArray();
            groups.Single(group => group.Key == 0).Should().Equal(20);
            groups.Single(group => group.Key == 1).Should().BeEquivalentTo(new[] { 10, 30 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank()");
        });
    }

    [Fact]
    public void GroupByKeepsSourceRowsWhoseMappedColumnsAreAllNull()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "create table nullable_group_row (value integer null);"
                + "insert into nullable_group_row (value) values (null), (null), (5);";
            setup.ExecuteNonQuery();

            var groups = source.DataProvider!.From<NullableGroupRow>()
                .AsQueryable().GroupBy(row => row.Value).ToArray();
            groups.Should().HaveCount(2);
            groups.Single(group => group.Key is null).Should()
                .HaveCount(2).And.OnlyContain(row => row != null && row.Value == null);
            groups.Single(group => group.Key == 5).Should().ContainSingle().Which.Value.Should().Be(5);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("dense_rank()");
        });
    }

    [SqlTable("nullable_group_row")]
    private sealed class NullableGroupRow
    {
        public int? Value { get; set; }
    }

    [Fact]
    public void SelectManyExecutesNativeCrossJoinAndKeepsTheCapturedWindow()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var right = source.Where(row => row.Id > 1).Select(row => new { row.Id }).Limit(1);
            var native = source.CrossJoin(right)
                .Select(row => new { Left = row.Item1.Id, Right = row.Item2.Id });
            var expected = native.ToArray();
            expected.Should().HaveCount(3).And.OnlyContain(pair => pair.Right > 1);
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.Should().ContainEquivalentOf("cross join");
            observer.Commands.Clear();

            var captured = right.AsQueryable();
            var query = source.AsQueryable().SelectMany(_ => captured,
                (left, right) => new { Left = left.Id, Right = right.Id });
            observer.Commands.Should().BeEmpty();
            query.ToQueryCommand().ToArray().Should().BeEquivalentTo(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);

            var empty = captured.Take(0);
            source.AsQueryable().SelectMany(_ => empty, (left, right) => left.Id + right.Id)
                .ToQueryCommand().ToArray().Should().BeEmpty();
        });
    }

    [Fact]
    public void SelectManyTranslatesCorrelatedPredicatesToOneJoin()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var input = source.Select(row => new { row.Id, Value = row.Id * 10 });
            var upper = 3;
            var expected = source.Join(input, (left, right) => right.Id > left.Id && right.Id <= upper)
                .Select(row => new { Left = row.Item1.Id, row.Item2.Value }).ToArray();
            expected.Should().BeEquivalentTo(new[]
            {
                new { Left = 1, Value = 20 },
                new { Left = 1, Value = 30 },
                new { Left = 2, Value = 30 },
            });
            var sql = observer.Commands.Should().ContainSingle().Which;
            observer.Commands.Clear();

            var right = input.AsQueryable();
            var query = from left in source.AsQueryable()
                        from item in right.Where(item => item.Id > left.Id).Where(item => item.Id <= upper)
                        select new { Left = left.Id, item.Value };

            query.ToArray().Should().BeEquivalentTo(expected);
            observer.Commands.Should().ContainSingle().Which.Should().Be(sql);
            upper = 2;
            query.ToArray().Should().ContainSingle().Which.Should().Be(new { Left = 1, Value = 20 });
        });
    }

    [Fact]
    public void SelectManyWithoutResultSelectorReadsTheMatchingRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var right = source.AsQueryable();
            var result = source.AsQueryable().SelectMany(left => right.Where(item => item.Id == left.Id));
            result.ToArray().Select(row => row.Id).Should().BeEquivalentTo(new[] { 1, 2, 3 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("join");
        });
    }

    [Fact]
    public void SelectManyFusesCorrelatedCollectionProjectionsIntoTheJoin()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            var all = source.AsQueryable();
            var query = all.OrderBy(left => left.Id).SelectMany(
                left => all.Where(right => right.Id > left.Id).OrderByDescending(right => right.Id)
                    .Select(right => new { right.Id, Score = left.Id * 10 + right.Id }),
                (left, value) => new { Left = left.Id, Right = value.Id, value.Score });
            query.ToQueryCommand().ToArray().Should().Equal(
                new { Left = 1, Right = 3, Score = 13 },
                new { Left = 1, Right = 2, Score = 12 },
                new { Left = 2, Right = 3, Score = 23 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("join");
            observer.Commands.Clear();

            all.SelectMany(left => all.Where(right => right.Id > left.Id).Select(right => right.Id - left.Id))
                .ToArray().Should().BeEquivalentTo([1, 1, 2]);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("join");
            observer.Commands.Clear();

            all.OrderBy(left => left.Id).SelectMany(left => all.OrderByDescending(right => right.Id)
                    .Where(right => right.Id > left.Id)
                    .Select(right => new { Score = left.Id * 10 + right.Id })
                    .Where(value => value.Score != 13),
                (_, value) => value.Score).ToArray().Should().Equal(12, 23);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("join");
            observer.Commands.Clear();

            FluentActions.Invoking(() => all.SelectMany(left => all.Where(right => right.Id > left.Id)
                    .Select(_ => Guid.NewGuid()).Where(value => value != Guid.Empty)).ToArray())
                .Should().Throw<NotSupportedException>().WithMessage("*without function calls*");
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void SelectManyTranslatesIndependentInnerSetOperationsAndPages()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var all = source.AsQueryable();
            var ordered = all.OrderBy(row => row.Id);
            var excluded = all.Where(row => row.Id == 2).Select(row => row.Id % 2);
            ordered.Take(1).SelectMany(_ => all.Select(row => row.Id % 2).Distinct()
                    .Except(excluded))
                .ToQueryCommand().ToArray().Should().Equal(1);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("EXCEPT");
            observer.Commands.Clear();

            ordered.SelectMany(left => all.OrderByDescending(row => row.Id).Take(2)
                    .Where(row => row.Id < left.Id).DefaultIfEmpty(),
                (left, right) => new { left.Id, Match = (int?)right!.Id })
                .ToArray().Should().Equal(new { Id = 1, Match = (int?)null },
                    new { Id = 2, Match = (int?)null }, new { Id = 3, Match = (int?)2 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("LEFT JOIN");
        });
    }

    [Fact]
    public void SelectManyReordersTheInnerPageAndKeepsEarlierTieBreakers()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6), (7), (8);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var page = rows.OrderBy(row => row.Id).Take(1)
                .SelectMany(_ => rows.OrderByDescending(row => row.Id)
                    .OrderBy(row => row.Id % 2).ThenBy(row => row.Id % 3)
                    .Skip(2).Take(4).Select(row => row.Id * 10).DefaultIfEmpty());

            page.ToQueryCommand().ToArray().Should().Equal(80, 20, 30, 70);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("ROW_NUMBER");
        });
    }

    [Fact]
    public void SelectManyAppliesCapturedRangesAndCountsToTheInnerSequence()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var outer = rows.OrderBy(row => row.Id).Take(2);
            var inner = rows.OrderByDescending(row => row.Id);
            var range = 1..4;
            var skip = 1;
            var take = 2;
            outer.SelectMany(_ => inner.Select(row => row.Id * 10).Take(range).Skip(skip).Take(take))
                .ToQueryCommand().ToArray().Should().Equal(30, 20, 30, 20);

            var open = 3..;
            outer.SelectMany(_ => inner.Take(open), (left, right) => left.Id * 10 + right.Id)
                .ToArray().Should().Equal(12, 11, 22, 21);

            var empty = 3..2;
            outer.SelectMany(_ => inner.Select(row => row.Id).Take(empty).DefaultIfEmpty(9))
                .ToArray().Should().Equal(9, 9);
            observer.Commands.Should().HaveCount(3);
        });
    }

    [Fact]
    public void SelectManySlicesIndependentInnerSequencesFromTheEnd()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var inner = rows.OrderByDescending(row => row.Id);
            var outer = rows.OrderBy(row => row.Id).Take(2);
            var tail = ^3..^1;
            var head = 1..^2;
            var mixed = ^3..4;
            var skip = 1;
            outer.SelectMany(_ => inner.Skip(skip).Take(tail).Select(row => row.Id * 10))
                .ToQueryCommand().ToArray().Should().Equal(30, 20, 30, 20);
            outer.SelectMany(_ => inner.Take(head), (left, right) => left.Id * 10 + right.Id)
                .ToArray().Should().Equal(14, 13, 24, 23);
            outer.SelectMany(left => inner.Take(mixed).Where(row => row.Id > left.Id),
                    (left, right) => left.Id * 10 + right.Id)
                .ToArray().Should().Equal(13, 12, 23);
            observer.Commands.Should().HaveCount(3);
        });
    }

    [Fact]
    public void SelectManyDefaultIfEmptyUsesTheScalarProjectionDefault()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var ordered = rows.OrderBy(row => row.Id);
            ordered.SelectMany(_ => rows.Where(row => row.Id == 2).Select(row => row.Id * 10).DefaultIfEmpty(),
                    (row, value) => row.Id + value)
                .ToArray().Should().Equal(21, 22, 23);

            ordered.SelectMany(left => rows.Select(right => right.Id + left.Id).Take(0).DefaultIfEmpty())
                .ToQueryCommand().ToArray().Should().Equal(0, 0, 0);

            ordered.Take(1).SelectMany(_ => rows.Select(row => row.Id * 10)
                    .OrderByDescending(value => value).DefaultIfEmpty())
                .ToArray().Should().Equal(30, 20, 10);

            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("LEFT JOIN", StringComparison.OrdinalIgnoreCase));
            observer.Commands.Clear();

            ordered.Take(1).SelectMany(_ => rows.OrderBy(row => row.Id % 2).ThenByDescending(row => row.Id)
                    .Select(row => row.Id * 10).DefaultIfEmpty())
                .ToQueryCommand().ToArray().Should().Equal(20, 30, 10);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("ROW_NUMBER");
            observer.Commands.Clear();

            var nullsLast = source.Select(row => new { row.Id, Key = row.Id == 1 ? (int?)null : row.Id })
                .OrderBy(row => row.Key, NullsPosition.Last).AsQueryable();
            ordered.Take(1).SelectMany(_ => nullsLast.Select(row => row.Id).DefaultIfEmpty())
                .ToArray().Should().Equal(2, 3, 1);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("ROW_NUMBER");
        });
    }

    [Fact]
    public void SelectManyUsesExplicitScalarDefaultsOnlyForMissingRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var ordered = rows.OrderBy(row => row.Id);
            ordered.Take(1).SelectMany(_ => rows.OrderByDescending(row => row.Id)
                    .Select(row => row.Id == 2 ? (int?)null : row.Id * 10).DefaultIfEmpty(99))
                .ToQueryCommand().ToArray().Should().Equal(30, null, 10);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("ROW_NUMBER");

            IEnumerable<int> empty = rows.Where(row => row.Id < 0).Select(row => row.Id);
            var fallback = 9;
            ordered.SelectMany(_ => empty.DefaultIfEmpty(fallback), (left, value) => left.Id + value)
                .ToArray().Should().Equal(10, 11, 12);
            ordered.SelectMany(left => rows.Select(row => row.Id).Take(0).DefaultIfEmpty(left.Id * 100))
                .ToArray().Should().Equal(100, 200, 300);
        });
    }

    [Fact]
    public void SelectManyUsesExplicitNamedDefaultsOnlyForMissingRows()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();

            var rows = source.AsQueryable();
            var first = rows.OrderBy(row => row.Id).Take(1);
            var fallback = new { Value = (int?)99 };
            first.SelectMany(_ => rows.OrderByDescending(row => row.Id)
                    .Select(row => new { Value = row.Id == 2 ? (int?)null : row.Id }).DefaultIfEmpty(fallback))
                .ToArray().Should().Equal(new { Value = (int?)3 }, new { Value = (int?)null }, new { Value = (int?)1 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            first.SelectMany(_ => rows.Where(row => row.Id < 0)
                    .Select(row => new { Value = (int?)row.Id }).DefaultIfEmpty(fallback))
                .ToQueryCommand().ToArray().Should().Equal(fallback);

            rows.OrderBy(row => row.Id).SelectMany(left => rows
                    .Select(row => new { Value = (int?)row.Id }).Take(0)
                    .DefaultIfEmpty(new { Value = (int?)(-left.Id) }), (_, right) => right.Value)
                .ToArray().Should().Equal(-1, -2, -3);

            var named = source.Select(row => new { Value = (int?)row.Id }).AsQueryable();
            first.SelectMany(_ => named.Where(match => match.Value > 10).DefaultIfEmpty(fallback))
                .ToArray().Should().Equal(fallback);

            var mapped = source.DataProvider.From<DefaultMappedRow>().AsQueryable();
            var mappedFallback = new DefaultMappedRow { Key = 9 };
            first.SelectMany(_ => mapped.OrderByDescending(match => match.Key).DefaultIfEmpty(mappedFallback))
                .ToQueryCommand().ToArray().Select(row => row.Key).Should().Equal(3, 2, 1);
            first.SelectMany(_ => mapped.Where(match => match.Key > 10).DefaultIfEmpty(mappedFallback))
                .Single().Key.Should().Be(9);
        });
    }

    [Fact]
    public void OuterJoinsPreserveUnmatchedRowsAndEmptyOperands()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            var all = source.AsQueryable();
            var filtered = all.Where(row => row.Id == 2);

            all.LeftJoin(filtered, left => left.Id, right => right.Id,
                (left, right) => new { left.Id, Match = (int?)right!.Id })
                .OrderBy(row => row.Id).ToArray().Select(row => row.Match)
                .Should().Equal(null, 2, null);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");
            observer.Commands.Clear();

            filtered.RightJoin(all, left => left.Id, right => right.Id,
                (left, right) => new { right.Id, Match = (int?)left!.Id })
                .OrderBy(row => row.Id).ToArray().Select(row => row.Match)
                .Should().Equal(null, 2, null);
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("right join");

            all.LeftJoin(filtered.Take(0), left => left.Id, right => right.Id, (left, right) => (int?)right!.Id)
                .ToQueryCommand().ToArray().Should().Equal(new int?[] { null, null, null });
            filtered.Take(0).RightJoin(all, left => left.Id, right => right.Id, (left, right) => (int?)left!.Id)
                .ToQueryCommand().ToArray().Should().Equal(new int?[] { null, null, null });

            var scalar = filtered.Select(right => right.Id);
            all.LeftJoin(scalar, left => left.Id, id => id, (left, id) => left.Id * 10 + id)
                .ToArray().Should().BeEquivalentTo(new[] { 10, 22, 30 });
        });
    }

    [Fact]
    public void SelectManyPreservesOrderingAndDefaultIfEmpty()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            var all = source.AsQueryable();
            var outer = all.OrderByDescending(row => row.Id).Take(2);
            var result = outer.SelectMany(left => all.Where(right => right.Id > left.Id).OrderBy(right => right.Id).DefaultIfEmpty(),
                (left, right) => new { left.Id, Match = (int?)right!.Id });
            result.ToArray().Should().Equal(new { Id = 3, Match = (int?)null }, new { Id = 2, Match = (int?)3 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");

            var inner = all.OrderByDescending(row => row.Id).Take(2);
            outer.SelectMany(_ => inner, (left, right) => left.Id * 10 + right.Id)
                .ToQueryCommand().ToArray().Should().Equal(33, 32, 23, 22);

            var ids = all.Select(row => row.Id);
            outer.SelectMany(_ => ids.Where(id => id > 1).OrderByDescending(id => id).Take(2).Skip(1),
                (left, id) => left.Id * 10 + id).ToArray().Should().Equal(32, 22);
            outer.SelectMany(_ => ids.Take(1).Skip(1).DefaultIfEmpty(), (left, id) => left.Id * 10 + id)
                .ToArray().Should().Equal(30, 20);
        });
    }

    [Fact]
    public void GroupJoinFlattensToInnerOrLeftJoin()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            var all = source.AsQueryable();
            var grouped = from left in all
                          join right in all.Where(row => row.Id > 1) on left.Id equals right.Id into matches
                          select new { left, matches };
            observer.Commands.Should().BeEmpty();

            grouped.SelectMany(group => group.matches, (group, row) => group.left.Id + row.Id)
                .ToArray().Should().BeEquivalentTo(new[] { 4, 6 });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf(" join ").And.NotContainEquivalentOf("left join");
            observer.Commands.Clear();

            var query = from entry in grouped
                        from row in entry.matches.DefaultIfEmpty()
                        select new { entry.left.Id, Match = (int?)row!.Id };
            query.ToQueryCommand().ToArray().Should().BeEquivalentTo(new[]
            {
                new { Id = 1, Match = (int?)null }, new { Id = 2, Match = (int?)2 }, new { Id = 3, Match = (int?)3 },
            });
            observer.Commands.Should().ContainSingle().Which.Should().ContainEquivalentOf("left join");
        });
    }

    [Fact]
    public void InMemoryCollectionOperatorsStillRefuseSqlSources()
    {
        WithSource((source, observer, _) =>
        {
            var root = source.AsQueryable();
            FluentActions.Invoking(() => root.SelectMany(row => Enumerable.Range(0, row.Id)))
                .Should().Throw<NotSupportedException>().WithMessage("*only available on the in-memory provider*");
            FluentActions.Invoking(() => root.GroupJoin(root, row => row.Id, row => row.Id,
                    (row, matches) => new { row.Id, Count = matches.Count() }))
                .Should().Throw<NotSupportedException>().WithMessage("*only available on the in-memory provider*");
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void MappedSourceCanBeOrderedAndPagedBeforeProjection()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable().Where(row => row.Id >= 2);
            var window = root.OrderByDescending(row => row.Id).Skip(1).Take(2);
            var projection = window.Select(row => new { Twice = row.Id * 2 });
            observer.Commands.Should().BeEmpty();

            window.ToArray().Select(row => row.Id).Should().Equal(4, 3);
            projection.ToArray().Select(row => row.Twice).Should().Equal(8, 6);
            projection.Count().Should().Be(2);
            observer.Commands.Should().HaveCount(3).And.OnlyContain(sql =>
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
            observer.Commands.Clear();

            root.Take(0).Select(row => row.Id).ToArray().Should().BeEmpty();
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void FilterAfterProjectionUsesTheProjectedColumns()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setupCommand.ExecuteNonQuery();

            var root = source.AsQueryable();
            var projected = root.Select(row => new { row.Id, Twice = row.Id * 2 })
                .Where(row => row.Twice >= 4).Where(row => row.Id < 3);
            var scalar = root.Select(row => row.Id * 2).Where(value => value > 3);
            observer.Commands.Should().BeEmpty();

            projected.ToArray().Should().Equal(new { Id = 2, Twice = 4 });
            projected.Count().Should().Be(1);
            projected.Count(row => row.Id == 2).Should().Be(1);
            scalar.LongCount(value => value >= 6).Should().Be(1L);
            scalar.ToArray().Should().BeEquivalentTo(new[] { 4, 6 });
            source.Select(row => new { row.Id, Twice = row.Id * 2 }).AsQueryable()
                .Where(row => row.Twice == 6).ToArray().Should().Equal(new { Id = 3, Twice = 6 });
            observer.Commands.Should().HaveCount(6).And.OnlyContain(sql =>
                sql.Contains("WHERE", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void ReverseAndPositionalTerminalsHonorNativeOrder()
    {
        WithSource((source, observer, setupCommand) =>
        {
            setupCommand.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4);";
            setupCommand.ExecuteNonQuery();

            var ordered = source.AsQueryable().Select(row => new { row.Id }).OrderByDescending(row => row.Id);
            ordered.Reverse().ToArray().Select(row => row.Id).Should().Equal(1, 2, 3, 4);
            ordered.Last().Id.Should().Be(1);
            ordered.LastOrDefault()!.Id.Should().Be(1);
            ordered.ElementAt(2).Id.Should().Be(2);
            ordered.ElementAt(^2).Id.Should().Be(2);
            ordered.Skip(1).Take(2).ElementAt(1).Id.Should().Be(2);
            ordered.ElementAtOrDefault(9).Should().BeNull();
            FluentActions.Invoking(() => ordered.ElementAt(9))
                .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("index");
            observer.Commands.Should().HaveCount(8).And.OnlyContain(sql =>
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase));
            observer.Commands.Clear();

            ordered.ElementAtOrDefault(-1).Should().BeNull();
            ordered.ElementAtOrDefault(^0).Should().BeNull();
            observer.Commands.Should().BeEmpty();
        });
    }

    [Fact]
    public void OrderingAndFromEndTerminalsOperateInsideTheSelectedPage()
    {
        WithSource((source, observer, setup) =>
        {
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3), (4), (5), (6);";
            setup.ExecuteNonQuery();

            var mappedPage = source.AsQueryable().OrderByDescending(row => row.Id).Skip(1).Take(3);
            mappedPage.OrderBy(row => row.Id % 2).Select(row => row.Id).ToArray().Should().Equal(4, 5, 3);

            var page = mappedPage.Select(row => new { row.Id });
            page.OrderBy(row => row.Id % 2).ThenBy(row => row.Id)
                .ToQueryCommand().ToArray().Select(row => row.Id).Should().Equal(4, 3, 5);
            page.Reverse().ToArray().Select(row => row.Id).Should().Equal(3, 4, 5);
            page.Last().Id.Should().Be(3);
            page.ElementAt(^2).Id.Should().Be(4);
            page.ElementAtOrDefault(^4).Should().BeNull();
            page.ToArray().Select(row => row.Id).Should().Equal(5, 4, 3);

            observer.Commands.Should().HaveCount(6).And.OnlyContain(sql =>
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("LIMIT", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void MappedRootsAndChainedProjectionsExecuteNatively()
    {
        WithSource((source, observer, setup) =>
        {
            var root = source.AsQueryable();
            var filtered = root.Where(row => row.Id > 1);
            var scalar = root.Select(row => row.Id).Select(id => id + 1);
            var named = filtered.Select(row => new { Twice = row.Id * 2 }).Select(row => row.Twice + 1);
            observer.Commands.Should().BeEmpty();

            root.Any().Should().BeFalse();
            setup.CommandText = "insert into simple_entity (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
            observer.Commands.Clear();

            filtered.Count().Should().Be(2);
            root.Count(row => row.Id == 2).Should().Be(1);
            root.Any().Should().BeTrue();
            root.ToArray().Select(row => row.Id).Should().BeEquivalentTo(new[] { 1, 2, 3 });
            filtered.ToArray().Select(row => row.Id).Should().BeEquivalentTo(new[] { 2, 3 });
            scalar.ToArray().Should().BeEquivalentTo(new[] { 2, 3, 4 });
            named.ToQueryCommand().ToArray().Should().BeEquivalentTo(new[] { 5, 7 });

            observer.Commands.Should().HaveCount(7);
            observer.Commands[0].Should().ContainEquivalentOf("count");
            observer.Commands[1].Should().ContainEquivalentOf("count");
            observer.Commands[2].Should().ContainEquivalentOf("exists");
            observer.Commands[5].Should().Contain("+");
            observer.Commands[6].Should().Contain("+");
        });
    }

    [Fact]
    public void UnsupportedShapesRefuseForTheirExpectedReasonsWithoutExecutingSql()
    {
        WithSource((source, observer, _) =>
        {
            var root = source.AsQueryable();
            var projection = Queryable.Select(root, row => row.Id);
            var otherRoot = source.AsQueryable();
            Expression<Func<IQueryable<ISimpleEntity>, int>> count = rows => Queryable.Count(rows);
            var call = Expression.Call(((MethodCallExpression)count.Body).Method, otherRoot.Expression);

            Reject("Count(foreign root)", () => root.Provider.Execute<int>(call), "terminal Queryable operators");
            // Issue-511: the indexed shapes are mapped; without OrderBy they refuse with the typed
            // ordered-source reason before any SQL is emitted.
            Reject("indexed Select without ordering", () => Queryable.Select(root, (row, i) => row.Id + i).ToList(), "ordered source");
            Reject("indexed Where without ordering", () => Queryable.Where(root, (row, i) => row.Id > i).ToList(), "ordered source");
            Reject("foreign projection", () => otherRoot.Provider.CreateQuery(projection.Expression), "directly on its own root");
            observer.Commands.Should().BeEmpty();
            observer.Initialized.Should().Be(0);
            output.WriteLine($"Refusals: executed={observer.Commands.Count}, initialized={observer.Initialized}");
        });
    }

    private void Reject(string shape, Action action, string marker)
    {
        var exception = FluentActions.Invoking(action).Should().Throw<NotSupportedException>()
            .WithMessage($"*{marker}*").Which;
        output.WriteLine($"{shape}: {exception.Message}");
    }

    private static void WithSource(Action<EntityBuilder<ISimpleEntity>, CommandObserver, SqliteCommand> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-queryable-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Pooling=False";
        try
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText = "create table simple_entity (id integer primary key);";
            setup.ExecuteNonQuery();

            var observer = new CommandObserver();
            using var context = new SqliteDataContext(connectionString, new DataContextBuilder().AddInterceptor(observer));
            test(context.From<ISimpleEntity>(), observer, setup);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];
        internal int Initialized { get; private set; }

        public void CommandInitialized(CommandEventData eventData, DbCommand command) => Initialized++;

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }
}
