using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// #514 live semantics on a server provider (PostgreSQL): the same engine/LINQ type-selection matrix
/// as the SQLite live suite, over real server SQL and row materialization. The derived
/// <c>Person</c> → <c>Employee</c> selection is the negative mapping control (no discriminator or
/// subtype-union metadata in the mapping) and refuses with a mapping-bound
/// <see cref="NotSupportedException"/>.
/// </summary>
[Collection("Postgres")]
public sealed class TypeSelectionPostgresLiveTests
{
    [Fact]
    public void EngineAndLinq_TypeSelectionMatrix()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Seed(connection);
        using var ctx = new PgTypeSelectionContext(connection);

        // Same-type and widening selections execute through the engine; widened rows keep their
        // source runtime type and derived columns.
        ctx.From<Ts514PgEmployee>().OfType<Ts514PgPerson>().ToList()
            .Should().OnlyContain(p => p.GetType() == typeof(Ts514PgEmployee));
        ctx.From<Ts514PgEmployee>().AsQueryable().Cast<Ts514PgPerson>().Select(p => p.Name).ToList()
            .Should().Equal("Alice", "Carol");

        // Scalar NULL semantics: OfType skips, Cast retains.
        ctx.From<Ts514PgPerson>().Select(p => p.Name).OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
        ctx.From<Ts514PgPerson>().Select(p => p.Name).Cast<string>().ToList()
            .Should().Equal("Alice", null, "Bob");
        ctx.From<Ts514PgPerson>().Select(p => p.Name).AsQueryable().OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");

        // Statically incompatible: OfType empty, Cast fails per element (and on Count).
        ctx.From<Ts514PgPerson>().AsQueryable().OfType<string>().Count().Should().Be(0);
        FluentActions.Invoking(() => ctx.From<Ts514PgPerson>().Cast<string>().ToList())
            .Should().Throw<InvalidCastException>().WithMessage("*System.String*");
        FluentActions.Invoking(() => ctx.From<Ts514PgPerson>().AsQueryable().Cast<string>().Count())
            .Should().Throw<InvalidCastException>().WithMessage("*incompatible*");

        // Composition with Where / OrderBy / Select around the selection.
        ctx.From<Ts514PgPerson>().AsQueryable().OfType<Ts514PgPerson>()
                .Where(p => p.Id > 1).Select(p => p.Id).ToList()
            .Should().Equal(2, 3);
        ctx.From<Ts514PgPerson>().AsQueryable().OrderByDescending(p => p.Id)
                .OfType<Ts514PgPerson>().Select(p => p.Id).ToList()
            .Should().Equal(3, 2, 1);
        ctx.From<Ts514PgPerson>().AsQueryable().OfType<Ts514PgPerson>()
                .OrderByDescending(p => p.Id).Select(p => p.Id).ToList()
            .Should().Equal(3, 2, 1);

        // Negative mapping control: derived narrowing refuses, bound to the missing metadata.
        FluentActions.Invoking(() => ctx.From<Ts514PgPerson>().AsQueryable().OfType<Ts514PgEmployee>())
            .Should().Throw<NotSupportedException>().WithMessage("*discriminator*subtype-union*");
        FluentActions.Invoking(() => ctx.From<Ts514PgPerson>().Cast<Ts514PgEmployee>())
            .Should().Throw<NotSupportedException>().WithMessage("*discriminator*subtype-union*");
    }

    /// <summary>
    /// Step-3 server null semantics on PostgreSQL: boxed-string <c>OfType</c> skipping and the
    /// downstream NULL-cast failure (with the upstream-exclusion control) through the shared
    /// engine paths, engine and native LINQ alike.
    /// </summary>
    [Fact]
    public void Step3ServerNullSemantics_BoxedStringSkipAndDownstreamNullCastFailure()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        SeedStep3(connection);
        using var ctx = new PgTypeSelectionContext(connection);

        // Boxed-string projection selection skips NULL elements (engine and LINQ).
        ctx.From<Ts514PgS3Person>().Select(p => (object)p.Name!).OfType<object>().ToList()
            .Should().Equal("Alice", "Bob");
        ctx.From<Ts514PgS3Person>().Select(p => (object)p.Name!).OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");
        ctx.From<Ts514PgS3Person>().AsQueryable().Select(p => (object)p.Name!).OfType<object>().ToList()
            .Should().Equal("Alice", "Bob");

        // The exact identity chain executes on the server provider too.
        ctx.From<Ts514PgS3Person>().OfType<Ts514PgS3Person>().Cast<Ts514PgS3Person>().ToList()
            .Select(p => p.Id)
            .Should().Equal(1, 2, 3);

        // A downstream predicate must not hide the NULL cast failure (engine and LINQ).
        var cast = ctx.From<Ts514PgS3Person>().Select(p => p.Score).Cast<int>();
        FluentActions.Invoking(() => ctx.From<int>(cast).Where(x => x > 15).ToList())
            .Should().Throw<NullReferenceException>();
        FluentActions.Invoking(() => ctx.From<Ts514PgS3Person>().AsQueryable()
                .Select(p => p.Score).Cast<int>().Where(x => x > 15).ToList())
            .Should().Throw<NullReferenceException>();

        // With explicit upstream NULL exclusion both return the expected values.
        var excluded = ctx.From<Ts514PgS3Person>().Where(p => p.Score != null).Select(p => p.Score).Cast<int>();
        ctx.From<int>(excluded).Where(x => x > 15).ToList().Should().Equal(30);
        ctx.From<Ts514PgS3Person>().AsQueryable()
            .Where(p => p.Score != null).Select(p => p.Score).Cast<int>().Where(x => x > 15).ToList()
            .Should().Equal(30);

        // Round-2 correction: a widening Cast followed by OfType executes on the server provider.
        ctx.From<Ts514PgS3Person>().Cast<object>().OfType<string>().ToList().Should().BeEmpty();
        ctx.From<Ts514PgS3Person>().AsQueryable().Cast<object>().OfType<string>().ToList().Should().BeEmpty();
        ctx.From<Ts514PgS3Person>().Select(p => p.Name).Cast<object>().OfType<string>().ToList()
            .Should().Equal("Alice", "Bob");

        // Heterogeneous object conditional projection: refusal bound to the translation limitation.
        FluentActions.Invoking(() => ctx.From<Ts514PgS3Person>().Select(p => (object)(p.Name != null ? (object)p.Name! : (object)p.Score!)).OfType<object>())
            .Should().Throw<NotSupportedException>()
            .WithMessage("*does not translate to a derived-source column*assignability*");
    }

    private static void SeedStep3(NpgsqlConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText =
            "drop table if exists ts514_pg_s3_person;"
            + "create table ts514_pg_s3_person (id integer primary key, name text, score integer);"
            + "insert into ts514_pg_s3_person values (1,'Alice',10),(2,null,null),(3,'Bob',30);";
        cmd.ExecuteNonQuery();
    }

    private static void Seed(NpgsqlConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText =
            "drop table if exists ts514_pg_employee; drop table if exists ts514_pg_person;"
            + "create table ts514_pg_person (id integer primary key, name text);"
            + "insert into ts514_pg_person values (1,'Alice'),(2,null),(3,'Bob');"
            + "create table ts514_pg_employee (id integer primary key, name text, salary integer);"
            + "insert into ts514_pg_employee values (1,'Alice',100),(2,'Carol',200);";
        cmd.ExecuteNonQuery();
    }

    private sealed class PgTypeSelectionContext(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder());

    [SqlTable("ts514_pg_person")]
    public class Ts514PgPerson
    {
        [Key][Column("id")] public int Id { get; set; }
        [Column("name")] public string? Name { get; set; }
    }

    [SqlTable("ts514_pg_employee")]
    public class Ts514PgEmployee : Ts514PgPerson
    {
        [Column("salary")] public int Salary { get; set; }
    }

    [SqlTable("ts514_pg_s3_person")]
    public class Ts514PgS3Person
    {
        [Key][Column("id")] public int Id { get; set; }
        [Column("name")] public string? Name { get; set; }
        [Column("score")] public int? Score { get; set; }
    }
}
