using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// #514 live semantics over a file-based SQLite database (in-process provider, real SQL and row
/// materialization): engine <c>OfType</c>/<c>Cast</c> and the native LINQ operators mapped onto them,
/// including NULL elements, statically incompatible targets, and composition with
/// <c>Where</c>/<c>OrderBy</c>/<c>Select</c>. The derived <c>Person</c> → <c>Employee</c> selection is
/// the negative mapping control: the mapping carries no discriminator or subtype-union metadata, so
/// both operators refuse with a <see cref="NotSupportedException"/> bound to that limitation.
/// </summary>
[Collection("Sqlite")]
public sealed class TypeSelectionLiveTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ts514-{Guid.NewGuid():N}.db");
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _ctx;

    public TypeSelectionLiveTests()
    {
        _connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        _connection.Open();
        Exec("create table ts514_person (Id integer primary key, Name text, Score integer);"
            + "insert into ts514_person values (1,'Alice',10),(2,NULL,NULL),(3,'Bob',30);"
            + "create table ts514_employee (Id integer primary key, Name text, Score integer, Salary integer);"
            + "insert into ts514_employee values (1,'Alice',10,100),(2,'Carol',20,200);");
        _ctx = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    public void Dispose()
    {
        _ctx.Dispose();
        _connection.Dispose();
        SqliteTempFile.Delete(_path);
    }

    private void Exec(string sql)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------ engine, direct builder/command

    [Fact]
    public void Engine_SameTypeOfType_KeepsEveryEntityRow()
    {
        var rows = _ctx.From<Ts514Person>().OfType<Ts514Person>().ToList();

        rows.Select(p => p.Id).Should().Equal(1, 2, 3);
        rows.Select(p => p.Name).Should().Equal("Alice", null, "Bob");
    }

    [Fact]
    public void Engine_SameTypeCast_KeepsEveryEntityRow()
    {
        var rows = _ctx.From<Ts514Person>().ToCommand().Cast<Ts514Person>().ToList();

        rows.Select(p => p.Id).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Engine_WideningOfType_PreservesSourceRuntimeTypeAndColumns()
    {
        var rows = _ctx.From<Ts514Employee>().OfType<Ts514Person>().ToList();

        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(p => p.GetType() == typeof(Ts514Employee));
        rows.Cast<Ts514Employee>().Select(p => p.Salary).Should().Equal(100, 200);
    }

    [Fact]
    public void Engine_WideningCastToObject_YieldsSourceInstances()
    {
        var rows = _ctx.From<Ts514Person>().Cast<object>().ToList();

        rows.Should().OnlyContain(p => p != null && p.GetType() == typeof(Ts514Person));
    }

    [Fact]
    public void Engine_ScalarOfType_SkipsNullElements()
    {
        var rows = _ctx.From<Ts514Person>().Select(p => p.Name).OfType<string>().ToList();

        rows.Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Engine_ScalarCast_RetainsNullElements()
    {
        var rows = _ctx.From<Ts514Person>().Select(p => p.Name).Cast<string>().ToList();

        rows.Should().Equal("Alice", null, "Bob");
    }

    [Fact]
    public void Engine_IncompatibleOfType_YieldsNoRows()
    {
        _ctx.From<Ts514Person>().OfType<string>().ToList().Should().BeEmpty();
        _ctx.From<Ts514Person>().Select(p => p.Id).OfType<string>().ToList().Should().BeEmpty();
    }

    [Fact]
    public void Engine_IncompatibleCast_FailsWithInvalidCast()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Cast<string>().ToList())
            .Should().Throw<InvalidCastException>()
            .WithMessage("*System.String*");

        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Select(p => p.Id).Cast<string>().ToList())
            .Should().Throw<InvalidCastException>()
            .WithMessage("*System.String*");
    }

    [Fact]
    public void Engine_IncompatibleCastOverEmptySource_YieldsNoRows()
    {
        _ctx.From<Ts514Person>().Where(p => p.Id > 100).Cast<string>().ToList().Should().BeEmpty();
    }

    [Fact]
    public void Engine_ScalarCastNarrowing_ConvertsNonNullAndFailsOnNull()
    {
        var rows = _ctx.From<Ts514Person>().Where(p => p.Score != null).Select(p => p.Score).Cast<int>().ToList();
        rows.Should().Equal(10, 30);

        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Select(p => p.Score).Cast<int>().ToList())
            .Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void Engine_DerivedSelection_RefusesWithMappingBoundReason()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().OfType<Ts514Employee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*discriminator*subtype-union*");

        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Cast<Ts514Employee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*discriminator*subtype-union*");
    }

    // ------------------------------------------------------------------ native LINQ

    [Fact]
    public void Linq_OfTypeAndCast_SameTypeMatchEngine()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Person>().Select(p => p.Id).ToList()
            .Should().Equal(1, 2, 3);
        _ctx.From<Ts514Person>().AsQueryable().Cast<Ts514Person>().ToList()
            .Select(p => p.Id).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Linq_WideningOfType_PreservesSourceRuntimeType()
    {
        var rows = _ctx.From<Ts514Employee>().AsQueryable().OfType<Ts514Person>().ToList();

        rows.Should().OnlyContain(p => p.GetType() == typeof(Ts514Employee));
        rows.Cast<Ts514Employee>().Select(p => p.Salary).Should().Equal(100, 200);
    }

    [Fact]
    public void Linq_ScalarOfType_SkipsNulls_CastRetainsNulls()
    {
        _ctx.From<Ts514Person>().Select(p => p.Name).AsQueryable().OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
        _ctx.From<Ts514Person>().Select(p => p.Name).AsQueryable().Cast<string>().ToList()
            .Should().Equal("Alice", null, "Bob");
    }

    [Fact]
    public void Linq_OfTypeThenWhere_FiltersAfterSelection()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Person>().Where(p => p.Id > 1)
                .Select(p => p.Id).ToList()
            .Should().Equal(2, 3);
    }

    [Fact]
    public void Linq_WhereThenOfType_FiltersBeforeSelection()
    {
        _ctx.From<Ts514Person>().AsQueryable().Where(p => p.Id > 1).OfType<Ts514Person>()
                .Select(p => p.Id).ToList()
            .Should().Equal(2, 3);
    }

    [Fact]
    public void Linq_OfTypeThenOrderBy_OrdersAfterSelection()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Person>()
                .OrderByDescending(p => p.Id).Select(p => p.Id).ToList()
            .Should().Equal(3, 2, 1);
    }

    [Fact]
    public void Linq_OrderByThenOfType_OrdersBeforeSelection()
    {
        _ctx.From<Ts514Person>().AsQueryable().OrderByDescending(p => p.Id)
                .OfType<Ts514Person>().Select(p => p.Id).ToList()
            .Should().Equal(3, 2, 1);
    }

    [Fact]
    public void Linq_OfTypeThenSelect_ProjectsAfterSelection()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Person>().Select(p => p.Name).ToList()
            .Should().Equal("Alice", null, "Bob");
    }

    [Fact]
    public void Linq_OrderBySelectThenScalarOfType_PreservesOrderAndSkipsNull()
    {
        var rows = _ctx.From<Ts514Person>().AsQueryable()
            .OrderBy(p => p.Name).Select(p => p.Name).OfType<string>().ToList();

        rows.Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Linq_IncompatibleOfType_CountIsZero()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<string>().Count().Should().Be(0);
    }

    [Fact]
    public void Linq_ScalarOfType_CountSkipsNull()
    {
        _ctx.From<Ts514Person>().Select(p => p.Name).AsQueryable().OfType<string>().Count().Should().Be(2);
    }

    [Fact]
    public void Linq_IncompatibleCast_FailsOnEnumeration()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().AsQueryable().Cast<string>().ToList())
            .Should().Throw<InvalidCastException>()
            .WithMessage("*System.String*");
    }

    [Fact]
    public void Linq_IncompatibleCastCount_FailsInsteadOfCounting()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().AsQueryable().Cast<string>().Count())
            .Should().Throw<InvalidCastException>()
            .WithMessage("*incompatible*");
    }

    [Fact]
    public void Linq_DerivedOfType_RefusesUnwrappedAtConstruction()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Employee>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*discriminator*subtype-union*");
    }

    // ------------------------------------------------------------------ step 3: refusal eligibility + downstream NULL cast

    [Fact]
    public void Engine_ObjectSelectOfType_SkipsNullElements()
    {
        _ctx.From<Ts514Person>().Select(p => (object)p.Name!).OfType<object>().ToList()
            .Should().Equal("Alice", "Bob");
        _ctx.From<Ts514Person>().Select(p => (object)p.Name!).OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Linq_ObjectSelectOfType_SkipsNullElements()
    {
        _ctx.From<Ts514Person>().AsQueryable().Select(p => (object)p.Name!).OfType<object>().ToList()
            .Should().Equal("Alice", "Bob");
        _ctx.From<Ts514Person>().AsQueryable().Select(p => (object)p.Name!).OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Engine_OfTypeThenCastSameType_KeepsEveryRow()
    {
        _ctx.From<Ts514Person>().OfType<Ts514Person>().Cast<Ts514Person>().ToList()
            .Select(p => p.Id).Should().Equal(1, 2, 3);
        _ctx.From<Ts514Person>().Cast<Ts514Person>().OfType<Ts514Person>().ToList()
            .Select(p => p.Id).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Linq_OfTypeThenCastSameType_KeepsEveryRow()
    {
        _ctx.From<Ts514Person>().AsQueryable().OfType<Ts514Person>().Cast<Ts514Person>()
                .Select(p => p.Id).ToList()
            .Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Engine_CastIntThenWhere_ExposesNullFailure()
    {
        var cast = _ctx.From<Ts514Person>().Select(p => p.Score).Cast<int>();

        FluentActions.Invoking(() => _ctx.From<int>(cast).Where(x => x > 15).ToList())
            .Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void Linq_CastIntThenWhere_ExposesNullFailure()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().AsQueryable()
                .Select(p => p.Score).Cast<int>().Where(x => x > 15).ToList())
            .Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void Engine_CastIntThenWhere_WithUpstreamExclusion_ReturnsValues()
    {
        var cast = _ctx.From<Ts514Person>().Where(p => p.Score != null).Select(p => p.Score).Cast<int>();

        _ctx.From<int>(cast).Where(x => x > 15).ToList().Should().Equal(30);
    }

    [Fact]
    public void Linq_CastIntThenWhere_WithUpstreamExclusion_ReturnsValues()
    {
        _ctx.From<Ts514Person>().AsQueryable()
            .Where(p => p.Score != null).Select(p => p.Score).Cast<int>().Where(x => x > 15).ToList()
            .Should().Equal(30);
    }

    // ---- step 3 correction (round 2): widening Cast -> OfType executes ----

    [Fact]
    public void Engine_CastObjectThenOfTypeString_YieldsNoRows()
    {
        _ctx.From<Ts514Person>().Cast<object>().OfType<string>().ToList().Should().BeEmpty();
        _ctx.From<Ts514Person>().Cast<object>().OfType<Ts514Person>().ToList()
            .Select(p => p.Id).Should().Equal(1, 2, 3);
        _ctx.From<Ts514Person>().Select(p => p.Name).Cast<object>().OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Linq_CastObjectThenOfTypeString_YieldsNoRows()
    {
        _ctx.From<Ts514Person>().AsQueryable().Cast<object>().OfType<string>().ToList().Should().BeEmpty();
        _ctx.From<Ts514Person>().AsQueryable().Cast<object>().OfType<Ts514Person>().Select(p => p.Id).ToList()
            .Should().Equal(1, 2, 3);
    }

    [Fact]
    public void CastIntThenOfType_RefusesWithCastOrderingReason()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Select(p => p.Score).Cast<int>().OfType<long>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*cannot be chained onto a Cast selection*skip elements the cast already failed on*");
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().AsQueryable().Select(p => p.Score).Cast<int>().OfType<long>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*cannot be chained onto a Cast selection*");
    }

    [Fact]
    public void ObjectConditionalOfType_RefusesWithTranslationReason()
    {
        FluentActions.Invoking(() => _ctx.From<Ts514Person>().Select(p => (object)(p.Name != null ? (object)p.Name! : (object)p.Score!)).OfType<object>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*does not translate to a derived-source column*assignability*");
    }

    [SqlTable("ts514_person")]
    public class Ts514Person
    {
        [Key] public int Id { get; set; }
        public string? Name { get; set; }
        public int? Score { get; set; }
    }

    [SqlTable("ts514_employee")]
    public class Ts514Employee : Ts514Person
    {
        public int Salary { get; set; }
    }
}
