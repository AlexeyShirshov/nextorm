using System.Data.Common;
using System.Text;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

/// <summary>
/// #653: a typed INSERT value that calls <c>SqlFunctions.*</c> is rendered inline as a server
/// expression (no client fold, no bound value for the call), a pure CLR value expression keeps
/// folding to a bound parameter, and a refused SQL Server member is rejected at the preflight
/// stage — before any expression is rendered (counting-renderer probe, #654 pattern).
/// </summary>
public class InsertServerExpressionTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    [Fact]
    public void Value_SpidExpression_ShouldRenderInlineServerCall()
    {
        using var ctx = SqlServerTestContext.Create();

        Normalize(ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Age, x => SqlFunctions.SqlServer.spid())
            .ToSql())
            .Should().Be("insert into insert_entity (age) values (@@SPID)");
    }

    [Fact]
    public void Value_PureClrExpression_ShouldStillFoldToParameter()
    {
        using var ctx = SqlServerTestContext.Create();

        Normalize(ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Age, x => 2 + 3)
            .ToSql())
            .Should().Be("insert into insert_entity (age) values (@p0)");
    }

    [Fact]
    public void Value_SpidExpression_WithCountingRenderer_ShouldConsultRenderer()
    {
        var session = new CountingSessionInfo(keyPresent: true);
        using var ctx = new GateContext(session, new GatedSqlServerFunctions());
        session.ResetCounters();

        Normalize(ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Age, x => SqlFunctions.SqlServer.spid())
            .ToSql())
            .Should().Contain("@@SPID");
        session.RenderCalls.Should().BeGreaterThanOrEqualTo(1, "the control proves the counting probe is live");
    }

    [Fact]
    public void Value_RefusedMember_ShouldRefuseAtPreflightBeforeAnyRender()
    {
        var session = new CountingSessionInfo(keyPresent: true);
        using var ctx = new GateContext(session, new GatedSqlServerFunctions());
        session.ResetCounters();

        var act = () => ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Age, x => SqlFunctions.SqlServer.spid())
            .Value(x => x.Name, x => SqlFunctions.SqlServer.session_id())
            .ToSql();

        act.Should().Throw<NotSupportedException>().WithMessage("*session_id*SESSION_ID*is refused*");
        session.SupportsSpidCalls.Should().Be(0, "preflight rejects before the translator consults Supports(key)");
        session.RenderCalls.Should().Be(0, "preflight rejects before any expression is rendered, spid() included");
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

    private sealed class GateContext(ISessionInfoFunctions session, ISqlServerFunctions sqlServer) : DataContext(new DataContextBuilder())
    {
        private readonly ISqlDialect _dialect = new GateDialect(session, sqlServer);

        public override ISqlDialect Dialect => _dialect;

        public override DbParameter CreateParam(string name, object? value)
            => new SqlParameter { ParameterName = name, Value = value };

        protected override DbConnection CreateDbConnection(string? connectionString) => new SqlConnection();
    }
}
