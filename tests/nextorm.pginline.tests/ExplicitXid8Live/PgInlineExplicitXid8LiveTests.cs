using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Issue #668 live proof: an explicitly typed <c>PgParameter.Xid8</c> used bare on the raw
/// route (no SQL cast or typing context) must be accepted by the existing raw binding path
/// and transmitted with type <c>pg_catalog.xid8</c> (OID 5069), as observed by the server
/// itself through <c>pg_typeof(@p)</c>. The CLR <see cref="ulong"/> control keeps the
/// accepted #639 inference path comparable under the same invocation.
/// </summary>
public sealed class PgInlineExplicitXid8LiveTests
{
    [Fact]
    public void ExplicitXid8Parameter_TransmitsAsXid8_ServerTypeObservation()
    {
        WithContext(db =>
        {
            // The PgInline factory declares xid8 (OID 5069) client-side and the
            // argument itself carries that type into the raw binding.
            var explicitXid8 = global::PgInline.PgParameter.Xid8(42UL);
            explicitXid8.TypeOid.Should().Be(5069u);
            PgInlineSqlTranslator.ToPgParameter(explicitXid8).TypeOid.Should().Be(5069u);

            // The server observes the transmitted parameter itself as xid8:
            // pg_typeof reads the parameter's own type, not a SQL-context type
            // (the ::text cast applies to pg_typeof's result, not to @p).
            using var result = db.ExecuteRaw(
                "select pg_typeof(@p)::text as t",
                new ProcedureParameter("p", explicitXid8));
            result.Read<string>().Should().Equal("xid8");
        });
    }

    [Fact]
    public void ClrUlongParameter_TransmitsAsXid8_ServerTypeObservation()
    {
        WithContext(db =>
        {
            // Control: the accepted CLR-ulong inference path (#639), unchanged by #668.
            ulong value = 42UL;
            PgInlineSqlTranslator.ToPgParameter(value).TypeOid.Should().Be(5069u);

            using var result = db.ExecuteRaw(
                "select pg_typeof(@p)::text as t",
                new ProcedureParameter("p", value));
            result.Read<string>().Should().Equal("xid8");
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-explicit-xid8-");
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
