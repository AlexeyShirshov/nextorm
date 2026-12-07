using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class AppRawPolicyTests
{
    [Fact]
    public Task StartupPolicy_IsSharedByDirectBuilderAndScopedContexts()
        => RawPolicyProcess.Run<AppRawPolicyTests>(nameof(StartupPolicy_IsSharedByDirectBuilderAndScopedContexts), restricted =>
        {
            const string connectionString = "Data Source=:memory:";
            using var direct = new SqliteDataContext(connectionString, new DataContextBuilder());
            DataContext.DisallowRawSql.Should().Be(restricted);

            FluentActions.Invoking(() => DataContext.ConfigureRawSqlPolicy(!restricted))
                .Should().Throw<InvalidOperationException>().WithMessage("The process-wide raw SQL policy is already set.");
            FluentActions.Invoking(() => DataContext.ConfigureRawSqlPolicy(restricted))
                .Should().Throw<InvalidOperationException>().WithMessage("The process-wide raw SQL policy is already set.");

            using var standaloneConnection = new SqliteConnection(connectionString);
            using var firstConnection = new SqliteConnection(connectionString);
            using var secondConnection = new SqliteConnection(connectionString);
            using var standalone = (DataContext)new DataContextBuilder().UseSqlite(standaloneConnection).CreateDataContext();
            var firstServices = new ServiceCollection();
            firstServices.AddNextOrmContext(builder => builder.UseSqlite(firstConnection));
            var secondServices = new ServiceCollection();
            secondServices.AddKeyedNextOrmContext(builder => builder.UseSqlite(secondConnection), "other");
            using var firstHost = firstServices.BuildServiceProvider();
            using var secondHost = secondServices.BuildServiceProvider();
            using var firstScope = firstHost.CreateScope();
            using var secondScope = secondHost.CreateScope();
            var scoped = (DataContext)firstScope.ServiceProvider.GetRequiredService<IDataContext>();
            var keyed = (DataContext)secondScope.ServiceProvider.GetRequiredKeyedService<IDataContext>("other");
            foreach (var context in new[] { direct, standalone, scoped, keyed })
                DataContext.DisallowRawSql.Should().Be(restricted);
        }, bothPolicies: true);

    [Fact]
    public Task CompetingStartupCalls_ChooseExactlyOnePolicy()
        => RawPolicyProcess.Run<AppRawPolicyTests>(nameof(CompetingStartupCalls_ChooseExactlyOnePolicy), async _ =>
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var allowed = Configure(false);
            var restricted = Configure(true);
            start.SetResult();
            var allowedWon = await allowed;
            var restrictedWon = await restricted;

            allowedWon.Should().NotBe(restrictedWon);
            using var first = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
            using var second = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
            DataContext.DisallowRawSql.Should().Be(restrictedWon);
            DataContext.DisallowRawSql.Should().Be(restrictedWon);

            async Task<bool> Configure(bool disallowRawSql)
            {
                await start.Task;
                try
                {
                    DataContext.ConfigureRawSqlPolicy(disallowRawSql);
                    return true;
                }
                catch (InvalidOperationException error)
                {
                    error.Message.Should().Be("The process-wide raw SQL policy is already set.");
                    return false;
                }
            }
        }, configureInChild: false);
}
