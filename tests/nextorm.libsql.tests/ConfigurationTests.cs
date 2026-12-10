using System.Data;
using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("Data Source=local.db")]
    [InlineData("Data Source=http://localhost;Replica Path=")]
    [InlineData("Data Source=http://localhost;Replica Path=:memory:")]
    [InlineData("Data Source=http://localhost;Replica Path=replica.db;Sync Interval=30")]
    [InlineData("Data Source=http://localhost;ReplicaPath=replica.db")]
    public void RejectsInvalidModeConfiguration(string connectionString)
    {
        var act = () => new DataContextBuilder().UseLibSql(connectionString).CreateDataContext();
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("Data Source=http://localhost:1")]
    [InlineData("Data Source=http://localhost:1;Replica Path=replica.db;Sync Interval=0")]
    public void RegistrationIsLazyAndUsesIndependentDialect(string connectionString)
    {
        using var context = new DataContextBuilder().UseLibSql(connectionString).CreateDataContext();
        var libSql = context.Should().BeOfType<LibSqlDataContext>().Subject;
        libSql.GetConnection().State.Should().Be(ConnectionState.Closed);
        libSql.Dialect.MakeParam("name").Should().Be("$name");
        libSql.Dialect.ConcatStringOperator.Should().Be("||");
        libSql.Dialect.SupportsRegex.Should().BeFalse();
        libSql.Dialect.SupportsStoredProcedures.Should().BeFalse();
        libSql.Dialect.SupportsTableValuedParameters.Should().BeFalse();
    }

    [Fact]
    public async Task PushOnClosedReplicaDoesNotBootstrap()
    {
        await using var context = (LibSqlDataContext)new DataContextBuilder()
            .UseLibSql("Data Source=http://localhost:1;Replica Path=replica.db")
            .CreateDataContext();

        await FluentActions.Awaiting(() => context.Push()).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Open the local replica before calling Push.");
        context.GetConnection().State.Should().Be(ConnectionState.Closed);
    }

    [Fact]
    public async Task SyncOnDisposedReplicaDoesNotReopenIt()
    {
        var context = (LibSqlDataContext)new DataContextBuilder()
            .UseLibSql("Data Source=http://localhost:1;Replica Path=replica.db")
            .CreateDataContext();
        await context.DisposeAsync();

        await FluentActions.Awaiting(() => context.Sync()).Should().ThrowAsync<ObjectDisposedException>();
    }
}
