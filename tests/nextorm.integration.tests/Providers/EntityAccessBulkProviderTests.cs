using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live deny/allow checks for the provider native bulk entry points that bypass the base
/// <see cref="DataContext"/> implementation. Each test uses a session-owned temporary table; no
/// permanent external fixture is created or altered.
/// </summary>
[Collection("SqlServer")]
public sealed class SqlServerEntityAccessBulkTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBulkInsert_DenialLeavesTheTargetEmpty(bool asynchronous)
    {
        Assert.SkipUnless(SqlServerContainer.IsExternallyConfigured, "Requires an external SQL Server endpoint.");
        var policy = new EntityAccessBulkScenario.InsertPolicy();
        using var context = SqlServerTestProvider.Instance.CreateContext(new DataContextBuilder().AddEntityAccessPolicy(policy));
        var table = "#access_bulk_" + Guid.NewGuid().ToString("N");
        T305Sql.Execute(context, $"create table {table} (id int not null)");
        try
        {
            await EntityAccessBulkScenario.Run(context, policy, table, asynchronous);
        }
        finally
        {
            T305Sql.Execute(context, $"drop table if exists {table}");
        }
    }
}

[Collection("MySql")]
public sealed class MySqlEntityAccessBulkTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBulkInsert_DenialLeavesTheTargetEmpty(bool asynchronous)
    {
        Assert.SkipUnless(MySqlContainer.IsExternallyConfigured, "Requires an external MySQL endpoint.");
        var policy = new EntityAccessBulkScenario.InsertPolicy();
        using var context = MySqlTestProvider.Instance.CreateContext(new DataContextBuilder().AddEntityAccessPolicy(policy));
        var table = "access_bulk_" + Guid.NewGuid().ToString("N");
        T305Sql.Execute(context, $"create temporary table {table} (id int not null)");
        try
        {
            await EntityAccessBulkScenario.Run(context, policy, table, asynchronous);
        }
        finally
        {
            T305Sql.Execute(context, $"drop temporary table if exists {table}");
        }
    }
}

[Collection("ClickHouse")]
public sealed class ClickHouseEntityAccessBulkTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBulkInsert_DenialLeavesTheTargetEmpty(bool asynchronous)
    {
        Assert.SkipUnless(ClickHouseContainer.IsExternallyConfigured, "Requires an external ClickHouse endpoint.");
        var policy = new EntityAccessBulkScenario.InsertPolicy();
        using var context = ClickHouseTestProvider.Instance.CreateContext(new DataContextBuilder().AddEntityAccessPolicy(policy));
        var table = "access_bulk_" + Guid.NewGuid().ToString("N");
        T305Sql.Execute(context, $"create table {table} (id Int32) engine = MergeTree order by id");
        try
        {
            await EntityAccessBulkScenario.Run(context, policy, table, asynchronous, BulkInsertTargetKind.Regular);
        }
        finally
        {
            T305Sql.Execute(context, $"drop table if exists {table}");
        }
    }
}

internal static class EntityAccessBulkScenario
{
    public static async Task Run(IDataContext context, InsertPolicy policy, string table, bool asynchronous,
        BulkInsertTargetKind targetKind = BulkInsertTargetKind.LocalTemporary)
    {
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o
                .Mode(BulkInsertMode.Native)
                .TargetKind(targetKind)
                .Table(table))
            .Values([new AccessBulkRow { Id = 42 }, new AccessBulkRow { Id = 43 }]);

        async Task<int> Write() => asynchronous
            ? await bulk.BulkInsertAsync(TestContext.Current.CancellationToken)
            : bulk.BulkInsert();

        await FluentActions.Awaiting(() => Write()).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(AccessBulkRow)}'*");
        Count(context, table).Should().Be(0);
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(AccessBulkRow), EntityOperation.Insert, context));

        policy.Allowed = true;
        (await Write()).Should().Be(2);
        Count(context, table).Should().Be(2);
        policy.Requests.Should().Equal(
            (typeof(AccessBulkRow), EntityOperation.Insert, context),
            (typeof(AccessBulkRow), EntityOperation.Insert, context));
    }

    private static long Count(IDataContext context, string table)
    {
        var dataContext = (DataContext)context;
        dataContext.EnsureConnectionOpen();
        using var command = dataContext.CreateCommand($"select count(*) as v from {table}");
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    [SqlTable("access_bulk_rows")]
    private sealed class AccessBulkRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }
    }

    internal sealed class InsertPolicy : IEntityAccessPolicy, IQueryInterceptor
    {
        public bool Allowed { get; set; }
        public List<(Type, EntityOperation, IDataContext)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation, dataContext));
            return !Allowed;
        }
    }
}
