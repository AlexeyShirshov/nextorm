using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Live proof (CI on a glibc-capable host) of the direct-<c>$n</c> contract on PgInline routes:
/// caller-written positional placeholders are refused before the engine on every raw surface,
/// named <c>@name</c> placeholders keep binding, and <c>$n</c> look-alikes inside literal text
/// stay literal. Local hosts without the pinned engine runtime cannot execute these facts.
/// </summary>
public sealed class PgInlineDirectDollarLiveTests
{
    [Fact]
    public void FacadeRawSurfacesRefuseDirectPositionalAndStillBindNamed()
    {
        WithContext(db =>
        {
            // Named @name binding is the supported form on FromSql/WithSql/ExecuteRaw.
            db.FromSql("select id from direct_rows where id = @target order by id", new { target = 2 })
                .Select(x => x.GetInt32("id")).ToList().Should().Equal(2);
            db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql("select id from direct_rows where id = @target order by id", new { target = 2 })
                .ToList().Should().Equal(2);
            using (var named = db.ExecuteRaw(
                       "select id from direct_rows where id = @target order by id",
                       new ProcedureParameter("target", 2)))
            {
                named.Read<int>().Should().Equal(2);
            }

            // Direct $1 on each facade raw surface is a contractual refusal, not an engine bind.
            FluentActions.Invoking(() => db.FromSql(
                    "select id from direct_rows where id = $1", new { target = 2 })
                .Select(x => x.GetInt32("id")).ToList())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*outside the PgInline contract*named '@name'*");
            FluentActions.Invoking(() => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                    .WithSql("select id from direct_rows where id = $1", new { target = 2 }).ToList())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");
            FluentActions.Invoking(() =>
                {
                    using var direct = db.ExecuteRaw(
                        "select id from direct_rows where id = $1",
                        new ProcedureParameter("target", 2));
                    _ = direct.Read<int>();
                })
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");

            // A mixed @name + $n statement is refused as a whole.
            FluentActions.Invoking(() => db.FromSql(
                    "select id from direct_rows where id = @target and id <> $1", new { target = 2 })
                .Select(x => x.GetInt32("id")).ToList())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");

            // An unterminated dollar tag ($target) is refused by the same boundary.
            FluentActions.Invoking(() => db.FromSql(
                    "select id from direct_rows where label = $target order by id")
                .Select(x => x.GetInt32("id")).ToList())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*dollar placeholder '$target'*");

            // $n inside a string literal is literal text, not a placeholder: the seeded
            // '$1' label row is found by the literal comparison.
            db.FromSql("select id from direct_rows where label = '$1' order by id")
                .Select(x => x.GetInt32("id")).ToList().Should().Equal(1);
        });
    }

    [Fact]
    public void NativeExecutorRefusesDirectPositionalInExecuteRawBatchAndCopy()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-direct-dollar-native-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(directory.FullName);
            executor.Execute("""
                create table direct_rows (id integer primary key, label text not null);
                insert into direct_rows values (1, '$1'), (2, 'two');
                """);

            executor.ExecuteRaw("select id from direct_rows where id = @target", new ProcedureParameter("target", 2))
                .Scalar<int>().Should().Be(2);

            FluentActions.Invoking(() => executor.ExecuteRaw(
                    "select id from direct_rows where id = $1", new ProcedureParameter("target", 2)).Scalar<int>())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");

            FluentActions.Invoking(() => executor.ExecuteRaw(
                    "select id from direct_rows where id = $0", new ProcedureParameter("target", 2)).Scalar<int>())
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$0'*");

            FluentActions.Invoking(() => executor.ExecuteBatch(
                    [new PgInlineBatchStatement(
                        "insert into direct_rows (id, label) values ($1, @label)",
                        new ProcedureParameter("label", "three"))],
                    PgInlineBatchMode.Atomic))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");
            executor.ExecuteRaw("select count(*) from direct_rows").Scalar<long>()
                .Should().Be(2);

            FluentActions.Invoking(() => executor.CopyFrom(
                    "COPY direct_rows FROM STDIN WHERE id = $1", new MemoryStream()))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");
            FluentActions.Invoking(() => executor.CopyTo(
                    "COPY (SELECT id FROM direct_rows WHERE id = $1) TO STDOUT", new MemoryStream()))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*direct positional placeholder '$1'*");

            // A $1 inside a literal on the COPY route is preserved literal text.
            var destination = new MemoryStream();
            var copied = executor.CopyTo("COPY (SELECT '$1') TO STDOUT", destination);
            copied.Rows.Should().Be(1);
            Encoding.UTF8.GetString(destination.ToArray()).Should().Contain("$1");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-direct-dollar-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            db.Engine.Execute("""
                create table direct_rows (id integer primary key, label text not null);
                insert into direct_rows values (1, '$1'), (2, 'two'), (3, 'three');
                """);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("direct_rows")]
    private sealed class DirectRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
