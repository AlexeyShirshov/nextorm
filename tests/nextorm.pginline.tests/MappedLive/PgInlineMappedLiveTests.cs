using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineMappedLiveTests
{
    [Fact]
    public void PostgreSqlEnumProjectsToDeclaredClrEnumMember()
    {
        WithContext(db =>
        {
            db.Engine.Execute("create type mapped_state as enum ('Ready', 'Waiting')");
            db.Engine.Execute("create table mapped_enum_rows (id integer primary key, value mapped_state)");
            db.Engine.Execute("insert into mapped_enum_rows values (1, 'Ready'), (2, 'Waiting')");

            var actual = db.From<EnumRow>().OrderBy(x => x.Id).Select(x => x.Value).ToList();

            actual.Should().Equal(MappedState.Ready, MappedState.Waiting);
        });
    }

    [Fact]
    public void PostgreSqlIntervalProjectsToExactTimeSpan()
    {
        WithContext(db =>
        {
            db.Engine.Execute("create table mapped_interval_rows (id integer primary key, value interval)");
            db.Engine.Execute("insert into mapped_interval_rows values (1, interval '-1 day -2 hours -3 microseconds')");

            var actual = db.From<IntervalRow>().Select(x => x.Value).ToList();

            actual.Should().ContainSingle().Which.Should().Be(-TimeSpan.FromHours(26) - TimeSpan.FromMicroseconds(3));
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-mapped-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private enum MappedState { Ready, Waiting }

    [SqlTable("mapped_enum_rows")]
    private sealed class EnumRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("value"), ValueConverter(typeof(EnumToStringConverter<MappedState>))]
        public MappedState Value { get; set; }
    }

    [SqlTable("mapped_interval_rows")]
    private sealed class IntervalRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public TimeSpan Value { get; set; }
    }
}
