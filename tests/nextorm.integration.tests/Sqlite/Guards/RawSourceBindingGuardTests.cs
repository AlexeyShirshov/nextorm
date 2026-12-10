using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// Raw-source binding (<c>From(string)</c>/<c>FromSql</c> + <c>BindEntity</c>) executed against a real
/// SQLite database, plus the composition guard (#492): predicates, sorting, grouping, paging and
/// source modifiers written over the untyped source are carried onto the bound builder, while a named
/// window still rejects the binding instead of silently dropping it.
/// </summary>
[Collection("Sqlite")]
public sealed class RawSourceBindingGuardTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    [Fact]
    public void BoundNamedSource_ShouldExecute()
    {
        var ctx = _sut.DataProvider;

        var ids = ctx.From("simple_entity")
            .BindEntity<SimpleEntity>(new[] { "id" })
            .Where(x => x.Id > 5)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        ids.Should().Equal(6, 7, 8, 9, 10);
    }

    [Fact]
    public void BoundRawSqlSource_ShouldExecute()
    {
        var ctx = _sut.DataProvider;

        var ids = ctx.FromSql("select id from simple_entity where id <= 3")
            .BindEntity<SimpleEntity>(new[] { "id" })
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        ids.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void BoundSource_ShouldReuseThePlanCache()
    {
        var ctx = _sut.DataProvider;

        for (var i = 0; i < 3; i++)
        {
            ctx.From("simple_entity")
                .BindEntity<SimpleEntity>(new[] { "id" })
                .Where(x => x.Id > 7)
                .Count()
                .Should().Be(3);
        }
    }

    [Fact]
    public void ComposedSource_ShouldCarryCompositionAndRejectWindow()
    {
        var ctx = _sut.DataProvider;

        var cases = new (string Name, Func<EntityBuilder<TableAlias>> Compose)[]
        {
            ("predicate", () => ctx.From("simple_entity").Where(t => t["id"].AsInt > 0)),
            ("distinct", () => ctx.From("simple_entity").Distinct()),
            ("limit", () => ctx.From("simple_entity").Limit(1)),
            ("offset", () => ctx.From("simple_entity").Offset(1)),
            ("order by", () => ctx.From("simple_entity").OrderBy(t => t["id"].AsInt)),
            ("group by", () => ctx.From("simple_entity").GroupBy(t => t["id"].AsInt)),
            ("having", () => ctx.From("simple_entity").Having(t => t["id"].AsInt > 0)),
            ("row lock", () => ctx.From("simple_entity").ForUpdate()),
            ("table override", () => ctx.From("simple_entity").WithTableName("simple_entity")),
            ("schema override", () => ctx.From("simple_entity").WithSchema("main")),
            ("database override", () => ctx.From("simple_entity").WithDatabase("main")),
            ("server override", () => ctx.From("simple_entity").WithServer("primary")),
            ("in-scope hint", () => ctx.From("simple_entity").WithTablesInScopeHint("simple_entity"))
        };

        foreach (var (name, compose) in cases)
        {
            compose().BindEntity<SimpleEntity>(new[] { "id" })
                .Should().BeOfType<EntityBuilder<SimpleEntity>>(
                    $"the {name} written over the untyped source is carried onto the bound builder (#492)");
        }

        FluentActions
            .Invoking(() => ctx.From("simple_entity").Window(
                    "w",
                    new Expression<Func<TableAlias, object?>>[] { t => t["id"].AsInt })
                .BindEntity<SimpleEntity>(new[] { "id" }))
            .Should().Throw<InvalidOperationException>("a named window changes the source shape")
            .WithMessage("*must be called immediately after FromSql/From(string)*");

        // The carried predicate actually filters the bound source.
        var ids = ctx.From("simple_entity")
            .Where(t => t["id"].AsInt > 8)
            .BindEntity<SimpleEntity>(new[] { "id" })
            .Select(x => x.Id)
            .ToList();

        ids.Should().Equal(new[] { 9, 10 }, "the predicate written before BindEntity filters the bound source (#492)");
    }

    [Fact]
    public void NestedIn_OverSameTable_ShouldExecute()
    {
        var ctx = _sut.DataProvider;

        var ids = ctx.From<SimpleEntity>()
            .Where(s => SqlFunctions.Sql.@in(
                s.Id,
                ctx.From<SimpleEntity>()
                    .Where(s2 => SqlFunctions.Sql.@in(
                        s2.Id,
                        ctx.From<SimpleEntity>().Select(x => x.Id)))
                    .Select(s2 => s2.Id)))
            .Select(s => s.Id)
            .ToList();

        ids.Should().HaveCount(10, "every seeded simple_entity id is in the nested id set (#491)");
        ids.Should().Contain(1).And.Contain(10);
    }

    [Fact]
    public void BoundDynamicStore_Accesses_ShouldExecute()
    {
        var ctx = _sut.DataProvider;
        var capturedKey = "id";

        // Declared columns are id (mapped) + value (dynamic), so the bound store count is 1.
        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns.Count > 0)
            .Count()
            .Should().Be(10);

        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns.Count > 1)
            .Count()
            .Should().Be(0);

        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns[capturedKey] != null)
            .Count()
            .Should().Be(10);

        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns.ContainsKey("value"))
            .Count()
            .Should().Be(10);

        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns.ContainsKey("missing"))
            .Count()
            .Should().Be(0);

        // A mapped column is never a store key.
        ctx.From("simple_entity")
            .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
            .Where(row => row.Columns.ContainsKey("id"))
            .Count()
            .Should().Be(0);

        FluentActions.Invoking(() => ctx.From("simple_entity")
                .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
                .Where(row => row.Columns.Keys == null)
                .ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*dynamic-columns store member 'Keys' is not supported*");

        FluentActions.Invoking(() => ctx.From("simple_entity")
                .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
                .Where(row => row.Columns.Equals(row.Columns))
                .ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*dynamic-columns store method 'Equals' is not supported*");

        FluentActions.Invoking(() => ctx.From("simple_entity")
                .BindEntity<MilestoneDynamicRow>(new[] { "id", "value" })
                .Where(row => row.Columns[row.Id.ToString()] != null)
                .ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*must be a constant string column name*");
    }

    [Fact]
    public void UnboundDynamicStore_CountAndContainsKey_ShouldThrowButIndexerTranslates()
    {
        var ctx = _sut.DataProvider;

        FluentActions.Invoking(() => ctx.From<MilestoneDynamicRow>()
                .Where(row => row.Columns.Count > 0)
                .ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*Count cannot be translated for an unbound source*");

        FluentActions.Invoking(() => ctx.From<MilestoneDynamicRow>()
                .Where(row => row.Columns.ContainsKey("value"))
                .ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*unbound source*");

        ctx.From<MilestoneDynamicRow>()
            .Where(row => row.Columns["id"] != null)
            .Select(row => row.Id)
            .ToList()
            .Should().HaveCount(10);
    }

    [Fact]
    public void UntypedSetOperations_ShouldComposeAndCount()
    {
        var ctx = _sut.DataProvider;

        ctx.From("simple_entity").Union(ctx.From("simple_entity")).Count().Should().Be(10);
        ctx.From("simple_entity").UnionAll(ctx.From("simple_entity")).Count().Should().Be(20);
        ctx.From("simple_entity").Intersect(ctx.From("simple_entity")).Count().Should().Be(10);
        ctx.From("simple_entity").Except(ctx.From("simple_entity")).Count().Should().Be(0);
        ctx.From("simple_entity").Union(ctx.From("simple_entity")).Intersect(ctx.From("simple_entity")).Count().Should().Be(10);
        ctx.From("simple_entity").Union(ctx.From<SimpleEntity>().Select(x => x.Id)).Count().Should().Be(10);
        ctx.From("simple_entity").UnionAll(ctx.From("simple_entity").ToCommand()).Count().Should().Be(20);

        FluentActions.Invoking(() => ctx.From("simple_entity")
                .IntersectAll(ctx.From("simple_entity")).Count())
            .Should().Throw<NotSupportedException>();

        FluentActions.Invoking(() => ctx.From("simple_entity")
                .ExceptAll(ctx.From("simple_entity")).Count())
            .Should().Throw<NotSupportedException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").Union((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").UnionAll((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").Intersect((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").IntersectAll((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").Except((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").ExceptAll((EntityBuilder<TableAlias>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => ctx.From("simple_entity").Union((QueryCommand<int>)null!))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => EntityBuilderExtensions.UnionAll<TableAlias>(null!, ctx.From("simple_entity")))
            .Should().Throw<ArgumentNullException>();

        FluentActions.Invoking(() => EntityBuilderExtensions.Union<TableAlias, int>(null!, ctx.From<SimpleEntity>().Select(x => x.Id)))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void InvalidBinding_ShouldBeRejected()
    {
        var ctx = _sut.DataProvider;

        FluentActions
            .Invoking(() => ctx.From("simple_entity")
                .BindEntity<TableAlias>(new[] { "id" }))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*cannot target TableAlias*");

        FluentActions
            .Invoking(() => ctx.From(ctx.From("simple_entity"))
                .BindEntity<SimpleEntity>(new[] { "id" }))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*direct FromSql or From(string) source*");

        FluentActions
            .Invoking(() => ctx.From("simple_entity").BindEntity<SimpleEntity>(new[] { "id", " " }))
            .Should().Throw<ArgumentException>()
            .WithMessage("*non-null and non-blank*");

        FluentActions
            .Invoking(() => ctx.From("simple_entity").BindEntity<SimpleEntity>(null!))
            .Should().Throw<ArgumentNullException>()
            .WithMessage("*availableColumns*");
    }

    /// <summary>
    /// SqlBuilder.cs:2203 — a raw-SQL source parameter and a captured variable with the same name would
    /// bind two parameters named <c>id</c>; the build fails closed instead of letting the provider reject
    /// the command. Distinct names execute and return the filtered rows.
    /// </summary>
    [Fact]
    public void DuplicateParameterName_WithRawSqlSource_ShouldBeRejected()
    {
        var ctx = _sut.DataProvider;
        var id = 2;
        var floor = 3;

        FluentActions
            .Invoking(() => ctx.FromSql("select id from simple_entity where id > @id", new { id })
                .Where(t => t["id"].AsInt > id)
                .Select(t => t["id"].AsInt)
                .ToList())
            .Should().Throw<BuildSqlCommandException>()
            .WithMessage("*two parameters named 'id'*");

        ctx.FromSql("select id from simple_entity where id > @floor", new { floor })
            .OrderBy(t => t["id"].AsInt)
            .Select(t => t["id"].AsInt)
            .ToList()
            .Should().Equal(4, 5, 6, 7, 8, 9, 10);
    }
}

/// <summary>A dynamic-store row over the seeded <c>simple_entity</c> table (only the mapped <c>id</c> column physically exists).</summary>
[SqlTable("simple_entity")]
public sealed class MilestoneDynamicRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [DynamicColumns]
    public Dictionary<string, object?> Columns { get; set; } = new();
}
