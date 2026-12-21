using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Text;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// #589: an expression INSERT under an active target filter is allowed only when every column the
/// filter reads is assigned as a direct same-name source read — the written value is then the source
/// value the pre-execution validation already checked. Omitted, constant and computed filter columns
/// keep the frozen fail-closed refusal (the S9 shape in <see cref="MergeAssignmentTests"/>).
/// Provider-free rendering only; the live PostgreSQL behaviour is covered by the integration suite.
/// </summary>
public class MergeExpressionInsertFilterTests
{
    private const string TenantKey = "meif_tenant";

    [SqlTable("meif_scoped")]
    private sealed class Scoped
    {
        [Key]
        public int Id { get; set; }

        public string? Name { get; set; }

        public int TenantId { get; set; }
    }

    /// <summary>A dialect that supports the general multi-branch <c>MERGE</c> (SQL Server/PostgreSQL-like).</summary>
    private sealed class FullMergeDialect : SqlDialectBase
    {
        public static readonly FullMergeDialect Instance = new();

        public override bool SupportsMergeStatement => true;

        public override bool SupportsMergeConditionalBranches => true;

        public override string MakeParam(string name) => "@" + name;

        public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
        {
        }
    }

    private sealed class RenderingContext(ISqlDialect dialect) : DataContext(new DataContextBuilder())
    {
        public int ConnectionAttempts { get; private set; }

        public override ISqlDialect Dialect => dialect;

        public override DbParameter CreateParam(string name, object? value)
            => throw new NotSupportedException("The render-only test context never mints a command parameter.");

        protected override DbConnection CreateDbConnection(string? connectionString)
        {
            ConnectionAttempts++;
            throw new InvalidOperationException("The test context must not open a connection.");
        }
    }

    private static RenderingContext CreateContext()
    {
        var ctx = new RenderingContext(FullMergeDialect.Instance);
        ctx.Properties[TenantKey] = 1;
        ctx.From<Scoped>(b => b.HasQueryFilter("tenant", (e, c) => e.TenantId == (int)c.Properties[TenantKey]));
        return ctx;
    }

    [Fact]
    public void DirectSourceReadFilterColumn_ShouldBuildWithFilterInOn()
    {
        using var ctx = CreateContext();

        var sql = ctx.CreateMergeBuilder<Scoped>()
            .Using(new Scoped { Id = 1, Name = "a", TenantId = 1 })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = source.TenantId, Name = source.Name })
            .ToSql();

        sql.Should().Contain("target.TenantId = @", "the active filter stays in the MERGE ON");
        sql.Should().Contain("when not matched then insert (Id, TenantId, Name) values (source.Id, source.TenantId, source.Name)");
        ctx.ConnectionAttempts.Should().Be(0);
    }

    [Fact]
    public void ConstantFilterColumn_ShouldRefuseBeforeExecution()
    {
        using var ctx = CreateContext();

        var act = () => ctx.CreateMergeBuilder<Scoped>()
            .Using(new Scoped { Id = 1, Name = "a", TenantId = 1 })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = 2, Name = source.Name })
            .Merge();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*MERGE expression INSERT with active target filters is not supported*IgnoreFilters()*");
        ctx.ConnectionAttempts.Should().Be(0, "the refusal precedes any command execution");
    }

    [Fact]
    public void ComputedFilterColumn_ShouldRefuseBeforeExecution()
    {
        using var ctx = CreateContext();

        var act = () => ctx.CreateMergeBuilder<Scoped>()
            .Using(new Scoped { Id = 1, Name = "a", TenantId = 1 })
            .On((t, s) => t.Id == s.Id)
            .WhenMatched().ThenUpdate()
            .WhenNotMatched().ThenInsert(source => new { Id = source.Id, TenantId = source.TenantId + 0, Name = source.Name })
            .Merge();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*MERGE expression INSERT with active target filters is not supported*IgnoreFilters()*");
        ctx.ConnectionAttempts.Should().Be(0, "the refusal precedes any command execution");
    }
}
