using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// S3 remainder live proof (CI on a glibc-capable host) for contract-v3 rows the S2 live
/// facts did not execute on native surfaces. One <see cref="Fact"/> per v3 row (corrective
/// round S3-V3-ROW-OBSERVABILITY): each row's outcome is reported independently by xUnit, so
/// an early failure (e.g. on the baseline) can never mask a later row. Two additional
/// preservation cases (ERN <c>@name</c> still binds; a refused atomic batch leaves stored
/// rows untouched) keep the assertions the grouped version carried, as their own cases.
/// Native execution goes through <see cref="PgInlinePostgresExecutor"/> with a
/// <see cref="PgInlineDataSession"/> wrapping that executor as the planning context (the
/// FieldStreamingLive pattern): the executor plans neutrally and executes on its own engine,
/// so these are native-route cases, not facade cases. Direct <c>$n</c> is a contractual
/// refusal before the engine on candidate code; <c>@name</c> keeps binding by name.
/// Row-to-case binding is in the S3 row-coverage evidence artifact.
/// </summary>
public sealed class PgInlineNativeDirectDollarRemainderLiveTests
{
    // ERN-REP
    [Fact]
    public void NativeExecuteRaw_RepeatedDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseNativeExecuteRaw(executor,
            "select id from direct_rows where id = $1 or id = $1",
            "*direct positional placeholder '$1'*"));

    // ERN-OOB-RANGE
    [Fact]
    public void NativeExecuteRaw_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseNativeExecuteRaw(executor,
            "select id from direct_rows where id = $2",
            "*direct positional placeholder '$2'*"));

    // ERN-MIX
    [Fact]
    public void NativeExecuteRaw_MixedNamedAndDirect_IsRefusedAsWhole() =>
        WithExecutor(executor => RefuseNativeExecuteRaw(executor,
            "select id from direct_rows where id = @target and id <> $1",
            "*direct positional placeholder '$1'*"));

    // Preservation (compat, not a remainder row): @name on ERN still binds by name.
    [Fact]
    public void NativeExecuteRaw_NamedPlaceholder_StillBindsByName() =>
        WithExecutor(executor => executor
            .ExecuteRaw("select id from direct_rows where id = @target", new ProcedureParameter("target", 2))
            .Scalar<int>().Should().Be(2));

    // EB-IN1: a pure $1 statement (no @name in the text) with a single supplied parameter —
    // distinct from the S2-executed EB-MIX case ($1 together with @label).
    [Fact]
    public void NativeBatch_PureDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseBatch(executor,
            "insert into direct_rows (id, label) values ($1, 'three')",
            "*direct positional placeholder '$1'*"));

    // EB-REP: the same $1 referenced twice inside one batch statement.
    [Fact]
    public void NativeBatch_RepeatedDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseBatch(executor,
            "insert into direct_rows (id, label) values ($1, 'three') " +
            "on conflict (id) do update set label = $1",
            "*direct positional placeholder '$1'*"));

    // EB-OOB-RANGE
    [Fact]
    public void NativeBatch_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseBatch(executor,
            "insert into direct_rows (id, label) values ($2, 'three')",
            "*direct positional placeholder '$2'*"));

    // EB-OOB-ZERO
    [Fact]
    public void NativeBatch_ZeroDirectPlaceholder_IsRefused() =>
        WithExecutor(executor => RefuseBatch(executor,
            "insert into direct_rows (id, label) values ($0, 'three')",
            "*direct positional placeholder '$0'*"));

    // Preservation (compat, not a remainder row): a refused atomic batch inserts nothing.
    [Fact]
    public void NativeBatch_RefusalLeavesStoredRowsUntouched() =>
        WithExecutor(executor =>
        {
            RefuseBatch(executor,
                "insert into direct_rows (id, label) values ($1, 'three')",
                "*direct positional placeholder '$1'*");
            executor.ExecuteRaw("select count(*) from direct_rows").Scalar<long>()
                .Should().Be(2);
        });

    // FSN-ATNAMED (QSL-003 own): native FromSql binds @name; two values within this single
    // row's case distinguish real binding from a fixed result. Executed through the native executor.
    [Fact]
    public void NativeFromSql_NamedPlaceholder_BindsByValue() =>
        WithNativeContext((executor, context) =>
        {
            executor.ToList(context, context.FromSql(
                    "select id from direct_rows where id = @target order by id", new { target = 2 })
                .Select(x => x.GetInt32("id"))).Should().Equal(2);
            executor.ToList(context, context.FromSql(
                    "select id from direct_rows where id = @target order by id", new { target = 1 })
                .Select(x => x.GetInt32("id"))).Should().Equal(1);
        });

    // FSN-LITQ (QSL-003 own): $n look-alikes in a literal and a comment stay literal on the
    // native FromSql route; the '$1' label row wins.
    [Fact]
    public void NativeFromSql_DollarLookalikesInLiteralAndComment_StayLiteral() =>
        WithNativeContext((executor, context) =>
            executor.ToList(context, context.FromSql(
                    "select id from direct_rows where label = '$1' order by id -- $9")
                .Select(x => x.GetInt32("id"))).Should().Equal(1));

    // FSN-IN1
    [Fact]
    public void NativeFromSql_DirectPlaceholder_IsRefused() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // FSN-REP
    [Fact]
    public void NativeFromSql_RepeatedDirectPlaceholder_IsRefused() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = $1 or id = $1 order by id",
            "*direct positional placeholder '$1'*"));

    // FSN-OOB-RANGE
    [Fact]
    public void NativeFromSql_OutOfRangeDirectPlaceholder_IsRefused() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = $2 order by id",
            "*direct positional placeholder '$2'*"));

    // FSN-OOB-ZERO
    [Fact]
    public void NativeFromSql_ZeroDirectPlaceholder_IsRefused() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = $0 order by id",
            "*direct positional placeholder '$0'*"));

    // FSN-MIX
    [Fact]
    public void NativeFromSql_MixedNamedAndDirect_IsRefusedAsWhole() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = @target and id <> $1 order by id",
            "*direct positional placeholder '$1'*"));

    // FSN-ATUNDECLARED (QSL-003 own): undeclared @name on the native FromSql route is
    // refused by name at the same translator boundary as the facade route.
    [Fact]
    public void NativeFromSql_UndeclaredNamedPlaceholder_IsRefusedByName() =>
        WithNativeContext((executor, context) => RefuseNativeFromSql(executor, context,
            "select id from direct_rows where id = @missing order by id",
            "*cannot bind placeholder '@missing'*"));

    // WS-NATIVE-REFUSED (QSL-002 own): a WithSql raw override reaching the native executor
    // is refused by neutral planning before any $n/@name binding question.
    [Fact]
    public void NativeExecutor_WithSqlRawOverride_IsRefused() =>
        WithNativeContext((executor, context) =>
        {
            var withSql = context.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id)
                .WithSql("select id from direct_rows where id = @target order by id", new { target = 2 });
            FluentActions.Invoking(() => executor.ToList(context, withSql))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*neutral planning path does not accept caller-owned raw SQL overrides*");
        });

    // PFS-NATIVE-REFUSED (QSL-002 own): PrepareFromSql attaches the same RawSqlOverride to
    // the underlying QueryCommand and wraps it as a prepared command; the native executor
    // entry takes that QueryCommand, so the prepared form is entered first (creation must
    // succeed) and native execution of the same command then hits the identical refusal.
    [Fact]
    public void NativeExecutor_PrepareFromSqlRawOverride_IsRefused() =>
        WithNativeContext((executor, context) =>
        {
            var preparedSource = context.From<DirectRow>().Where(x => x.Id == 1).Select(x => x.Id);
            _ = preparedSource.PrepareFromSql(
                "select id from direct_rows where id = @target order by id", new { target = 2 },
                TestContext.Current.CancellationToken);
            FluentActions.Invoking(() => executor.ToList(context, preparedSource))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*neutral planning path does not accept caller-owned raw SQL overrides*");
        });

    private static void RefuseNativeExecuteRaw(
        PgInlinePostgresExecutor executor, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => executor
                .ExecuteRaw(sql, new ProcedureParameter("target", 2)).Scalar<int>())
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void RefuseBatch(
        PgInlinePostgresExecutor executor, string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => executor.ExecuteBatch(
                [new PgInlineBatchStatement(sql, new ProcedureParameter("target", 3))],
                PgInlineBatchMode.Atomic))
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void RefuseNativeFromSql(
        PgInlinePostgresExecutor executor, PgInlineDataSession context,
        string sql, string expectedMessagePattern) =>
        FluentActions.Invoking(() => executor.ToList(context,
                context.FromSql(sql, new { target = 2 }).Select(x => x.GetInt32("id"))))
            .Should().Throw<NotSupportedException>()
            .WithMessage(expectedMessagePattern);

    private static void WithExecutor(Action<PgInlinePostgresExecutor> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-direct-dollar-native-remainder-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(directory.FullName);
            Seed(executor);
            run(executor);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void WithNativeContext(Action<PgInlinePostgresExecutor, PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-direct-dollar-native-fromsql-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(directory.FullName);
            using var context = new PgInlineDataSession(executor, new DataSessionBuilder());
            Seed(executor);
            run(executor, context);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void Seed(PgInlinePostgresExecutor executor) =>
        executor.Execute("""
            create table direct_rows (id integer primary key, label text not null);
            insert into direct_rows values (1, '$1'), (2, 'two');
            """);

    [SqlTable("direct_rows")]
    private sealed class DirectRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
