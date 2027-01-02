using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

// Probe for issue #668 S1 (contract-record.md r3): an explicitly typed Xid8
// parameter used bare (without SQL cast or typing context) on the raw route.
// The probe records the actual outcome against the r3 code-grounded prediction:
// the current route has no explicit Xid8 selector, so a PgParameter instance
// falls through ToPgParameter's default branch and is refused, while the
// accepted CLR-ulong inference path transmits the parameter itself as xid8.
// A CI failure of either fact distinguishes the live behavior from prediction.
public sealed class PgInlineBareXid8ProbeLiveTests
{
    [Fact]
    public void ExplicitXid8ParameterInstance_IsRefusedByRawBinding()
    {
        WithContext(db =>
        {
            // The PgInline factory declares xid8 (OID 5069) client-side.
            var explicitXid8 = global::PgInline.PgParameter.Xid8(42UL);
            explicitXid8.TypeOid.Should().Be(5069u);

            // Predicted refusal (r3): no PgParameter case in ToPgParameter, so the
            // raw route refuses the instance instead of transmitting it as xid8.
            FluentActions.Invoking(() =>
                {
                    using var result = db.ExecuteRaw(
                        "select pg_typeof(@p)::text as t",
                        new ProcedureParameter("p", explicitXid8));
                    result.Read<string>();
                })
                .Should().Throw<NotSupportedException>()
                .WithMessage("*cannot bind a parameter of type*PgInline.PgParameter*");
        });
    }

    [Fact]
    public void ClrUlongParameter_TransmitsAsXid8_ServerTypeObservation()
    {
        WithContext(db =>
        {
            // Control: the accepted CLR-ulong inference path (not the #668 target).
            // Client declaration is xid8 (OID 5069)...
            ulong value = 42UL;
            PgInlineSqlTranslator.ToPgParameter(value).TypeOid.Should().Be(5069u);

            // ...and the server observes the transmitted parameter itself as xid8:
            // pg_typeof reads the parameter's own type, not a SQL-context type
            // (the ::text cast applies to pg_typeof's result, not to @p).
            using var result = db.ExecuteRaw(
                "select pg_typeof(@p)::text as t",
                new ProcedureParameter("p", value));
            result.Read<string>().Should().Equal("xid8");
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-bare-xid8-probe-");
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
}
