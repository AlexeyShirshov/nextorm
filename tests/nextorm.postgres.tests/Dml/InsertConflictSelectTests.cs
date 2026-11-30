using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class InsertConflictSelectTests
{
    [Fact]
    public void RendersConflictSelectWithOnlyConflictKey()
    {
        using var context = PostgresTestContext.CreateVersioned<Postgres19Marker>(new Version(19, 0));
        var sql = context.CreateInsertBuilder<IInsertEntity>()
            .Value(row => row.Name, "new")
            .Returning(row => row.Name)
            .OnConflictDoSelect(row => row.Name)
            .ToSql();

        sql.Should().EndWith("on conflict (name) do select returning name");
    }

    [Theory]
    [InlineData(ConflictSelectLock.None, "")]
    [InlineData(ConflictSelectLock.Update, " for update")]
    [InlineData(ConflictSelectLock.NoKeyUpdate, " for no key update")]
    [InlineData(ConflictSelectLock.Share, " for share")]
    [InlineData(ConflictSelectLock.KeyShare, " for key share")]
    public void RendersConflictSelectWithProjectedReturning(ConflictSelectLock mode, string clause)
    {
        using var context = PostgresTestContext.CreateVersioned<Postgres19Marker>(new Version(19, 0));
        var threshold = 20;
        var sql = context.CreateInsertBuilder<IInsertEntity>()
            .Value(row => row.Name, "new")
            .Value(row => row.Age, 10)
            .Returning(row => row.Name)
            .OnConflictDoSelect(row => row.Name, row => row.Age > threshold, mode)
            .ToSql();

        sql.Should().Contain($"on conflict (name) do select{clause} where ")
            .And.Contain("t1.age").And.EndWith("returning name").And.NotContain("do update");
    }

    [Fact]
    public void RefusesGloballyFilteredTargetEvenWhenIncomingValidationIsDisabled()
    {
        using var context = PostgresTestContext.CreateVersioned<FilteredContextMarker>(new Version(19, 0));
        context.From<FilteredTarget>(mapping => mapping.HasQueryFilter("visible", (row, _) => row.Age >= 18));
        var operation = context.CreateInsertBuilder<FilteredTarget>()
            .IgnoreFilters()
            .Value(row => row.Name, "new")
            .Returning(row => row.Name)
            .OnConflictDoSelect(row => row.Name, null);

        FluentActions.Invoking(operation.ToSql).Should().Throw<NotSupportedException>()
            .WithMessage("*target with global query filters*");
    }

    [Fact]
    public void RefusesOlderConfiguredServer()
    {
        using var context = PostgresTestContext.CreateVersioned<Postgres18Marker>(new Version(18, 0));
        var operation = context.CreateInsertBuilder<IInsertEntity>()
            .Value(row => row.Name, "new")
            .Returning(row => row.Name)
            .OnConflictDoSelect(row => row.Name, null);

        FluentActions.Invoking(operation.ToSql).Should().Throw<NotSupportedException>()
            .WithMessage("*configured for server version 19 or later*");
    }

    private sealed class Postgres18Marker;
    private sealed class Postgres19Marker;
    private sealed class FilteredContextMarker;

    [SqlTable("conflict_select_filtered_target")]
    public sealed class FilteredTarget
    {
        public string? Name { get; set; }
        public int Age { get; set; }
    }
}
