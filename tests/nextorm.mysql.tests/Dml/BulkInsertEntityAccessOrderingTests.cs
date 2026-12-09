using FluentAssertions;
using MySqlConnector;
using NextORM.Core;

namespace NextORM.MySql.Tests;

/// <summary>
/// The entity access decision is the first effect of a native bulk insert: both entry points must raise
/// a denial before the provider prerequisite probes run. Port 1 cannot answer, so a provider request
/// fails as <see cref="MySqlException"/>; the interceptor's <see cref="UnauthorizedAccessException"/>
/// instead proves the decision ran first.
/// </summary>
public class BulkInsertEntityAccessOrderingTests
{
    // Port 1 refuses immediately; AllowLoadLocalInfile satisfies the client prerequisite so the only
    // remaining native step is the read-only server preflight, which must not run before the decision.
    private const string LocalInfileEnabledConnectionString =
        "Server=127.0.0.1;Port=1;Database=nextorm;User ID=nextorm;Password=nextorm;Connection Timeout=1;AllowLoadLocalInfile=true";

    // Without the client prerequisite, Mode.Auto selects the portable path before any provider request.
    private const string LocalInfileDisabledConnectionString =
        "Server=127.0.0.1;Port=1;Database=nextorm;User ID=nextorm;Password=nextorm;Connection Timeout=1";

    [Fact]
    public void BulkInsert_Denied_ShouldDecideBeforeTheNativePrerequisiteProbes()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Native))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_Denied_ShouldDecideBeforeTheNativePrerequisiteProbes()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Native))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_Denied_WithKeepNullsFalse_ShouldDecideBeforeTheCatalogProbe()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<INullableEntity>(o => o.Mode(BulkInsertMode.Native).KeepNulls(false))
            .Values([new NullableEntity { Name = "a" }])
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>();
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(INullableEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_Allowed_ShouldDecideOnceAndThenReachTheProvider()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: true);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Native))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsert();

        // The decision allowed the operation once; the unreachable server then fails the native preflight.
        act.Should().Throw<MySqlException>();
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_Allowed_ShouldDecideOnceAndThenReachTheProvider()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: true);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Native))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<MySqlException>();
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_AutoFallback_ShouldDecideOnce()
    {
        using var ctx = new MySqlDataContext(LocalInfileDisabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: true);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Auto))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsert();

        // The missing client prerequisite selects the portable path; the unreachable server fails the
        // portable INSERT, but the operation was authorized exactly once and the fallback reused it.
        act.Should().Throw<MySqlException>();
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_AutoFallback_ShouldDecideOnce()
    {
        using var ctx = new MySqlDataContext(LocalInfileDisabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: true);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Auto))
            .Values([new InsertEntity { Name = "a", Age = 1 }])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<MySqlException>();
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_PortableEmpty_Denied_ShouldDecideAtEntry()
    {
        using var ctx = new MySqlDataContext(LocalInfileDisabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Portable))
            .Values(Array.Empty<InsertEntity>())
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_PortableEmpty_Denied_ShouldDecideAtEntry()
    {
        using var ctx = new MySqlDataContext(LocalInfileDisabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Portable))
            .Values(Array.Empty<InsertEntity>())
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_PortableKeepNulls_Denied_ShouldDecideBeforeCatalogProbe()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<INullableEntity>(o => o.Mode(BulkInsertMode.Portable).KeepNulls(false))
            .Values([new NullableEntity { Name = "a" }])
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(INullableEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(INullableEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_PortableKeepNulls_Denied_ShouldDecideBeforeCatalogProbe()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<INullableEntity>(o => o.Mode(BulkInsertMode.Portable).KeepNulls(false))
            .Values([new NullableEntity { Name = "a" }])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(INullableEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(INullableEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public void BulkInsert_PortableKeepIdentity_Denied_ShouldDecideBeforeSessionScope()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Action act = () => ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Portable).KeepIdentity())
            .Values([new InsertEntity { Id = 7, Name = "a", Age = 1 }])
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    [Fact]
    public async Task BulkInsertAsync_PortableKeepIdentity_Denied_ShouldDecideBeforeSessionScope()
    {
        using var ctx = new MySqlDataContext(LocalInfileEnabledConnectionString, new DataContextBuilder());
        var policy = new RecordingPolicy(allowed: false);
        ctx.AddInterceptor(policy);

        Func<Task> act = async () => await ctx.CreateBulkInsertBuilder<IInsertEntity>(o => o.Mode(BulkInsertMode.Portable).KeepIdentity())
            .Values([new InsertEntity { Id = 7, Name = "a", Age = 1 }])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(IInsertEntity)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(IInsertEntity), EntityOperation.Insert, (IDataContext)ctx));
    }

    private sealed class RecordingPolicy(bool allowed) : IEntityAccessPolicy, IQueryInterceptor
    {
        public List<(Type, EntityOperation, IDataContext)> Requests { get; } = [];

        public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation, dataContext));
            return allowed;
        }
    }
}
