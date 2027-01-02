using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// S3 remainder live proof (CI on a glibc-capable host) for contract-v3 rows the S2 live
/// facts did not execute on facade surfaces. One <see cref="Fact"/> per v3 row (corrective
/// round S3-V3-ROW-OBSERVABILITY): each row's outcome is reported independently by xUnit, so
/// an early failure (e.g. on the baseline, where direct <c>$n</c> was passed to the engine)
/// can never mask the observation of a later row. Every assertion keeps the exact v3 expected
/// outcome of the pre-restructure version: direct <c>$n</c> forms are contractual refusals
/// before the engine, undeclared <c>@name</c> is refused by name, literal/comment look-alikes
/// stay literal, and named/literal prepared forms bind/execute. Row-to-case binding is in
/// the S3 row-coverage evidence artifact.
/// </summary>
public sealed class PgInlineDirectDollarRemainderLiveTests
{
    // FS-REP
    [Fact]
    public void FromSql_RepeatedDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseFromSql(db,
            "select id from direct_rows where id = $1 or id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // FS-OOB-RANGE
    [Fact]
    public void FromSql_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseFromSql(db,
            "select id from direct_rows where id = $2 order by id",
            "*direct positional placeholder '$2'*"));

    // FS-OOB-ZERO
    [Fact]
    public void FromSql_ZeroDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseFromSql(db,
            "select id from direct_rows where id = $0 order by id",
            "*direct positional placeholder '$0'*"));

    // FS-ATUNDECLARED (QSL-003 own)
    [Fact]
    public void FromSql_UndeclaredNamedPlaceholder_IsRefusedByName() =>
        WithContext(db => RefuseFromSql(db,
            "select id from direct_rows where id = @missing order by id",
            "*cannot bind placeholder '@missing'*"));

    // WS-REP
    [Fact]
    public void WithSql_RepeatedDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseWithSql(db,
            "select id from direct_rows where id = $1 or id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // WS-OOB-RANGE
    [Fact]
    public void WithSql_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseWithSql(db,
            "select id from direct_rows where id = $2 order by id",
            "*direct positional placeholder '$2'*"));

    // WS-OOB-ZERO
    [Fact]
    public void WithSql_ZeroDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseWithSql(db,
            "select id from direct_rows where id = $0 order by id",
            "*direct positional placeholder '$0'*"));

    // WS-MIX
    [Fact]
    public void WithSql_MixedNamedAndDirect_IsRefusedAsWhole() =>
        WithContext(db => RefuseWithSql(db,
            "select id from direct_rows where id = @target and id <> $1 order by id",
            "*direct positional placeholder '$1'*"));

    // WS-ATUNDECLARED (QSL-002 own)
    [Fact]
    public void WithSql_UndeclaredNamedPlaceholder_IsRefusedByName() =>
        WithContext(db => RefuseWithSql(db,
            "select id from direct_rows where id = @missing order by id",
            "*cannot bind placeholder '@missing'*"));

    // WS-LITQ (QSL-002 own): $n look-alikes in a string literal and a trailing comment are
    // literal text on this route, not placeholders; the '$1' label row wins.
    [Fact]
    public void WithSql_DollarLookalikesInLiteralAndComment_StayLiteral() =>
        WithContext(db => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
            .WithSql("select id from direct_rows where label = '$1' order by id -- $9", new { target = 2 })
            .ToList().Should().Equal(1));

    // PFS-IN1
    [Fact]
    public void PrepareFromSql_DirectPlaceholder_IsRefused() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // PFS-REP
    [Fact]
    public void PrepareFromSql_RepeatedDirectPlaceholder_IsRefused() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = $1 or id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // PFS-OOB-RANGE
    [Fact]
    public void PrepareFromSql_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = $2 order by id",
            "*direct positional placeholder '$2'*"));

    // PFS-OOB-ZERO
    [Fact]
    public void PrepareFromSql_ZeroDirectPlaceholder_IsRefused() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = $0 order by id",
            "*direct positional placeholder '$0'*"));

    // PFS-MIX
    [Fact]
    public void PrepareFromSql_MixedNamedAndDirect_IsRefusedAsWhole() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = @target and id <> $1 order by id",
            "*direct positional placeholder '$1'*"));

    // PFS-ATUNDECLARED (QSL-002 own): undeclared @name on the prepared form is refused by
    // name at the same BindQuery/Translate boundary as WS-ATUNDECLARED.
    [Fact]
    public void PrepareFromSql_UndeclaredNamedPlaceholder_IsRefusedByName() =>
        WithContext(db => RefusePrepareFromSql(db,
            "select id from direct_rows where id = @missing order by id",
            "*cannot bind placeholder '@missing'*"));

    // PFS-ATNAMED (QSL-002 own): the named prepared form binds @name by value; two different
    // values within this single row's case distinguish real binding from a fixed result.
    [Fact]
    public void PrepareFromSql_NamedPlaceholder_BindsByValue() =>
        WithContext(db =>
        {
            db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .PrepareFromSql("select id from direct_rows where id = @target order by id", new { target = 2 })
                .ToList(db).Should().Equal(2);
            db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .PrepareFromSql("select id from direct_rows where id = @target order by id", new { target = 3 })
                .ToList(db).Should().Equal(3);
        });

    // PFS-LITERAL (QSL-002 own): the no-parameter prepared form executes literal SQL in
    // place of the typed predicate (which alone would yield [1]).
    [Fact]
    public void PrepareFromSql_LiteralSqlWithoutParameters_ExecutesLiteral() =>
        WithContext(db => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
            .PrepareFromSql("select id from direct_rows where id = 3 order by id")
            .ToList(db).Should().Equal(3));

    // PFS-LITQ (QSL-002 own): $n look-alikes in a literal and a comment stay literal.
    [Fact]
    public void PrepareFromSql_DollarLookalikesInLiteralAndComment_StayLiteral() =>
        WithContext(db => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
            .PrepareFromSql("select id from direct_rows where label = '$1' order by id -- $9", new { target = 2 })
            .ToList(db).Should().Equal(1));

    // ERF-REP
    [Fact]
    public void ExecuteRaw_RepeatedDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseExecuteRaw(db,
            "select id from direct_rows where id = $1 or id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // ERF-OOB-RANGE
    [Fact]
    public void ExecuteRaw_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseExecuteRaw(db,
            "select id from direct_rows where id = $2 order by id",
            "*direct positional placeholder '$2'*"));

    // ERF-OOB-ZERO
    [Fact]
    public void ExecuteRaw_ZeroDirectPlaceholder_IsRefused() =>
        WithContext(db => RefuseExecuteRaw(db,
            "select id from direct_rows where id = $0 order by id",
            "*direct positional placeholder '$0'*"));

    // ERF-MIX
    [Fact]
    public void ExecuteRaw_MixedNamedAndDirect_IsRefusedAsWhole() =>
        WithContext(db => RefuseExecuteRaw(db,
            "select id from direct_rows where id = @target and id <> $1 order by id",
            "*direct positional placeholder '$1'*"));

    private static void RefuseFromSql(PgInlineDataSession db, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => db.FromSql(sql, new { target = 2 })
                .Select(x => x.GetInt32("id")).ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void RefuseWithSql(PgInlineDataSession db, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql(sql, new { target = 2 }).ToList())
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void RefusePrepareFromSql(PgInlineDataSession db, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => db.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .PrepareFromSql(sql, new { target = 2 })
                .ToList(db))
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void RefuseExecuteRaw(PgInlineDataSession db, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() =>
            {
                using var refused = db.ExecuteRaw(sql, new ProcedureParameter("target", 2));
                _ = refused.Read<int>();
            })
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-direct-dollar-remainder-");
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
