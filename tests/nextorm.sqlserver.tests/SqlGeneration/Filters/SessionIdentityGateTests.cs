using System.Data.Common;
using System.Text;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

/// <summary>
/// #654 permanent gate coverage in the SQL Server suite: refusal of <c>spid()</c> by the
/// <see cref="ISqlServerFunctions.SupportsSessionIdentity"/> gate must be distinguishable from
/// refusal by the session-info key check. The translator checks the gate
/// (<c>SessionInfoFunctionTranslator</c>, before <c>Supports(key)</c>), so with the gate OFF and
/// the <c>sqlserver.spid</c> key present in the renderer the refusal must happen without the
/// renderer ever being consulted; with the gate ON and the key absent the renderer is consulted
/// and <c>Render</c> is never called.
/// </summary>
public class SessionIdentityGateTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None)).DbCommand.CommandText);

    /// <summary>
    /// Gate OFF + key present: the precondition renderer answers <c>true</c> for
    /// <c>sqlserver.spid</c>, yet translation refuses before any <c>Supports</c>/<c>Render</c> call —
    /// the refusal is the gate, not the key check.
    /// </summary>
    [Fact]
    public void Spid_WithGateOffAndKeyPresent_ShouldRefuseAtGateBeforeSupports()
    {
        var session = new CountingSessionInfo(keyPresent: true);
        var flagless = new FlaglessSqlServerFunctions();

        ((ISqlServerFunctions)flagless).SupportsSessionIdentity.Should().BeFalse();
        session.Supports("sqlserver.spid").Should().BeTrue("the key is present in the translator");
        flagless.Supports("spid").Should().BeTrue();
        session.ResetCounters();

        using var ctx = new GateContext(session, flagless);
        var cmd = ctx.From<IComplexEntity>().Select(x => new { V = SqlFunctions.SqlServer.spid() });
        Func<string> act = () => SqlOf(ctx, cmd);

        act.Should().Throw<NotSupportedException>().WithMessage("*spid*");
        session.SupportsSpidCalls.Should().Be(0, "the gate is checked before Supports(key)");
        session.RenderCalls.Should().Be(0);
    }

    /// <summary>Gate ON + key present (control): translation consults the renderer and emits <c>@@SPID</c>.</summary>
    [Fact]
    public void Spid_WithGateOnAndKeyPresent_ShouldRenderSpidThroughGate()
    {
        var session = new CountingSessionInfo(keyPresent: true);
        var gated = new GatedSqlServerFunctions();

        ((ISqlServerFunctions)gated).SupportsSessionIdentity.Should().BeTrue();
        session.ResetCounters();

        using var ctx = new GateContext(session, gated);
        var cmd = ctx.From<IComplexEntity>().Select(x => new { V = SqlFunctions.SqlServer.spid() });

        SqlOf(ctx, cmd).Should().Contain("@@SPID");
        session.SupportsSpidCalls.Should().BeGreaterThanOrEqualTo(1);
        session.RenderCalls.Should().BeGreaterThanOrEqualTo(1);
    }

    /// <summary>
    /// Gate ON + key absent (negative control): translation consults <c>Supports(key)</c> and refuses
    /// at the key check without rendering — the distinct signature of the second refusal site.
    /// </summary>
    [Fact]
    public void Spid_WithGateOnAndKeyAbsent_ShouldRefuseAtKeyCheckAfterSupports()
    {
        var session = new CountingSessionInfo(keyPresent: false);
        var gated = new GatedSqlServerFunctions();

        ((ISqlServerFunctions)gated).SupportsSessionIdentity.Should().BeTrue();
        session.Supports("sqlserver.spid").Should().BeFalse("the key is absent from the renderer");
        session.ResetCounters();

        using var ctx = new GateContext(session, gated);
        var cmd = ctx.From<IComplexEntity>().Select(x => new { V = SqlFunctions.SqlServer.spid() });
        Func<string> act = () => SqlOf(ctx, cmd);

        act.Should().Throw<NotSupportedException>().WithMessage("*spid*");
        session.SupportsSpidCalls.Should().BeGreaterThanOrEqualTo(1, "the key check consults Supports(key)");
        session.RenderCalls.Should().Be(0);
    }

    /// <summary>Counting session-info renderer: records <c>sqlserver.spid</c> consultations per act.</summary>
    private sealed class CountingSessionInfo(bool keyPresent) : ISessionInfoFunctions
    {
        public int SupportsSpidCalls { get; private set; }

        public int RenderCalls { get; private set; }

        public void ResetCounters()
        {
            SupportsSpidCalls = 0;
            RenderCalls = 0;
        }

        public bool Supports(string name)
        {
            if (name == "sqlserver.spid")
                SupportsSpidCalls++;
            return name == "sqlserver.spid" && keyPresent;
        }

        public string Render(string name)
        {
            RenderCalls++;
            return name == "sqlserver.spid" ? "@@SPID" : "@@SERVERNAME";
        }
    }

    /// <summary>Keeps the default <see cref="ISqlServerFunctions.SupportsSessionIdentity"/> (<c>false</c>).</summary>
    private sealed class FlaglessSqlServerFunctions : ISqlServerFunctions
    {
        public bool Supports(string name) => name == "spid";

        public string Render(string name, IReadOnlyList<string> args) => "@@SPID";
    }

    /// <summary>Opts into the session-identity surface explicitly.</summary>
    private sealed class GatedSqlServerFunctions : ISqlServerFunctions
    {
        bool ISqlServerFunctions.SupportsSessionIdentity => true;

        public bool Supports(string name) => name == "spid";

        public string Render(string name, IReadOnlyList<string> args) => "@@SPID";
    }

    private sealed class GateDialect(ISessionInfoFunctions session, ISqlServerFunctions sqlServer) : SqlDialectBase
    {
        public override string MakeParam(string name) => "@" + name;

        public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
        {
        }

        public override ISessionInfoFunctions? SessionInfoFunctions => session;

        public override ISqlServerFunctions? SqlServerFunctions => sqlServer;
    }

    private sealed class GateContext : DataContext
    {
        private readonly ISqlDialect _dialect;

        public GateContext(ISessionInfoFunctions session, ISqlServerFunctions sqlServer)
            : base(new DataContextBuilder())
        {
            _dialect = new GateDialect(session, sqlServer);
        }

        public override ISqlDialect Dialect => _dialect;

        public override DbParameter CreateParam(string name, object? value)
            => new SqlParameter { ParameterName = name, Value = value };

        protected override DbConnection CreateDbConnection(string? connectionString) => new SqlConnection();
    }
}
