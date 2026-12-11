using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// #514: engine <c>OfType</c>/<c>Cast</c> type selection over mapped sources. Statically decidable
/// filtering is folded into SQL (a scalar <c>OfType</c> adds the element <c>IS NOT NULL</c> filter over
/// a derived source; a statically incompatible <c>OfType</c> selects no rows), a <c>Cast</c> keeps the
/// source SQL unchanged and converts per element at materialization, and a narrowing derived target —
/// which the mapping cannot identify without discriminator/subtype-union metadata — is refused with a
/// <see cref="NotSupportedException"/> bound to that limitation, through the builder, the command, and
/// native LINQ alike.
/// </summary>
public class TypeSelectionSqlGenerationTests
{
    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText.Replace("\r\n", "\n");

    [Fact]
    public void ScalarOfType_AddsElementNotNullFilter()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => p.Name).OfType<string>());

        sql.Should().ContainEquivalentOf("is not null");
    }

    [Fact]
    public void ScalarCast_KeepsSourceSqlWithoutNullFilter()
    {
        using var ctx = SqliteTestContext.Create();

        var plain = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => p.Name));
        var cast = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => p.Name).Cast<string>());

        cast.Should().Be(plain);
    }

    [Fact]
    public void IncompatibleOfType_SelectsNoRows()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().OfType<string>());

        sql.Should().ContainEquivalentOf("where 0");
    }

    [Fact]
    public void IncompatibleCast_KeepsSourceSql()
    {
        using var ctx = SqliteTestContext.Create();

        var plain = SqlOf(ctx, ctx.From<TypeSelectionPerson>().ToCommand());
        var cast = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Cast<string>());

        cast.Should().Be(plain);
    }

    [Fact]
    public void SameTypeEntityOfType_KeepsSourceSql()
    {
        using var ctx = SqliteTestContext.Create();

        var plain = SqlOf(ctx, ctx.From<TypeSelectionPerson>().ToCommand());
        var selection = SqlOf(ctx, ctx.From<TypeSelectionPerson>().OfType<TypeSelectionPerson>());

        selection.Should().Be(plain);
    }

    [Fact]
    public void WideningEntityCast_KeepsSourceSql()
    {
        using var ctx = SqliteTestContext.Create();

        var plain = SqlOf(ctx, ctx.From<TypeSelectionEmployee>().ToCommand());
        var cast = SqlOf(ctx, ctx.From<TypeSelectionEmployee>().Cast<TypeSelectionPerson>());

        cast.Should().Be(plain);
    }

    [Fact]
    public void DerivedOfType_RefusesWithMappingBoundReason()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().OfType<TypeSelectionEmployee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*OfType*discriminator*subtype-union*");
    }

    [Fact]
    public void DerivedCast_RefusesWithMappingBoundReason()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().ToCommand().Cast<TypeSelectionEmployee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*Cast*discriminator*subtype-union*");
    }

    [Fact]
    public void LinqDerivedOfType_RefusesUnwrappedAtConstruction()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().AsQueryable().OfType<TypeSelectionEmployee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*discriminator*subtype-union*");
    }

    [Fact]
    public void ObjectSourceOfType_UsesConcreteProjectedTypeFilter()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => (object)p.Name!).OfType<object>());

        sql.Should().ContainEquivalentOf("is not null");
    }

    [Fact]
    public void ObjectSourceOfTypeString_UsesConcreteProjectedTypeFilter()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => (object)p.Name!).OfType<string>());

        sql.Should().ContainEquivalentOf("is not null");
    }

    [Fact]
    public void ChainedSameTypeSelection_MatchesSingleSelectionSql()
    {
        using var ctx = SqliteTestContext.Create();

        var single = SqlOf(ctx, ctx.From<TypeSelectionPerson>().OfType<TypeSelectionPerson>());
        var chained = SqlOf(ctx, ctx.From<TypeSelectionPerson>().OfType<TypeSelectionPerson>().Cast<TypeSelectionPerson>());

        chained.Should().Be(single);
    }

    [Fact]
    public void CastIntThenWhere_PassesNullRowsThroughToTheCast()
    {
        using var ctx = SqliteTestContext.Create();

        var cast = ctx.From<TypeSelectionPerson>().Select(p => p.Score).Cast<int>();
        QueryCommand<int> filtered = ctx.From<int>(cast).Where(x => x > 15);
        var sql = SqlOf(ctx, filtered);

        sql.Should().ContainEquivalentOf("is null");
        sql.Should().ContainEquivalentOf("> 15");
        sql.Should().NotContainEquivalentOf("( >");
    }

    [Fact]
    public void ObjectUndeterminedOfType_RefusesWithConcreteTypeReason()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().Select(p => (object)(p.Name != null ? p.Name : (object)p.Id)).OfType<object>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*concrete projected type the SQL shape does not determine*does not translate to a derived-source column*assignability*");

        // Matched supported control: one concrete boxed element type executes over the same source.
        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => (object)p.Name!).OfType<object>());
        sql.Should().ContainEquivalentOf("is not null");
    }

    [Fact]
    public void CastObjectThenOfTypeString_SelectsNoRows()
    {
        using var ctx = SqliteTestContext.Create();

        // The first cast is widening (cannot fail), so the chain executes: no Person row is a string.
        var sql = SqlOf(ctx, ctx.From<TypeSelectionPerson>().Cast<object>().OfType<string>());

        sql.Should().ContainEquivalentOf("where 0");
    }

    [Fact]
    public void CastIntThenOfTypeLong_RefusesWithCastOrderingReason()
    {
        using var ctx = SqliteTestContext.Create();

        // The first cast (int? -> int) really can fail on a NULL element, so the ordering refusal stays.
        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().Select(p => p.Score).Cast<int>().OfType<long>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*cannot be chained onto a Cast selection*skip elements the cast already failed on*");

        // Matched supported control: the single first cast on the same source executes (SQL kept).
        SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => p.Score).Cast<int>()).Should().NotBeEmpty();
    }

    [Fact]
    public void NarrowingCastChain_RefusesWithFirstFailureOrderingReason()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().Select(p => p.Score).Cast<int>().Cast<long>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*cannot be chained onto a narrowing Cast selection*must surface*");

        // Matched supported control: the single first cast on the same source executes (SQL kept).
        SqlOf(ctx, ctx.From<TypeSelectionPerson>().Select(p => p.Score).Cast<int>()).Should().NotBeEmpty();
    }

    [SqlTable("type_selection_person")]
    public class TypeSelectionPerson
    {
        [Key] public int Id { get; set; }
        public string? Name { get; set; }
        public int? Score { get; set; }
    }

    [SqlTable("type_selection_employee")]
    public class TypeSelectionEmployee : TypeSelectionPerson
    {
        public int Salary { get; set; }
    }
}
