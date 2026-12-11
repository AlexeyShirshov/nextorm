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
    public void ObjectSourceOfType_RefusesWithConcreteProjectionReason()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().Select(p => (object)p.Name!).OfType<object>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*object-typed*");
    }

    [Fact]
    public void ChainedTypeSelection_Refuses()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.From<TypeSelectionPerson>().OfType<TypeSelectionPerson>().Cast<TypeSelectionPerson>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*single type selection*");
    }

    [SqlTable("type_selection_person")]
    public class TypeSelectionPerson
    {
        [Key] public int Id { get; set; }
        public string? Name { get; set; }
    }

    [SqlTable("type_selection_employee")]
    public class TypeSelectionEmployee : TypeSelectionPerson
    {
        public int Salary { get; set; }
    }
}
