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
}
