using System.Data;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using Turso;
using Xunit;

namespace NextORM.LibSql.Tests;

public sealed class LibSqlReplicaTests
{
    [Fact]
    public async Task SyncPullsWithoutUploading_ThenPushPublishesCommittedWrite()
    {
        var endpoint = Required("NEXTORM_LIBSQL_SYNC");
        var root = Directory.CreateTempSubdirectory("nextorm-libsql-");
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            await using var observer = Replica(endpoint, root, "observer");
            await using (await observer.ExecuteRawAsync("create table sync_markers (id text primary key)", [], cancellationToken))
            {
            }
            await observer.Push(cancellationToken);
            await using var local = Replica(endpoint, root, "local");
            await local.EnsureConnectionOpenAsync(cancellationToken);

            await Write(observer, "from-server", cancellationToken);
            await observer.Push(cancellationToken);
            Count(local, "from-server").Should().Be(0);
            await local.Sync(cancellationToken);
            Count(local, "from-server").Should().Be(1);

            using (var transaction = ((ITransactionManager)local).BeginTransaction())
            {
                await Write(local, "from-local", cancellationToken);
                transaction.Commit();
            }
            await local.Sync(cancellationToken);
            await observer.Sync(cancellationToken);
            Count(observer, "from-local").Should().Be(0);
            Count(local, "from-local").Should().Be(1);

            await local.Push(cancellationToken);
            await observer.Sync(cancellationToken);
            Count(observer, "from-local").Should().Be(1);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReplicaAgainstSqld_ReportsDriverFailureWithoutFallback()
    {
        var root = Directory.CreateTempSubdirectory("nextorm-libsql-");
        try
        {
            await using var replica = Replica(Required("NEXTORM_LIBSQL_DIRECT"), root, "unsupported");
            var cancellationToken = TestContext.Current.CancellationToken;
            var failure = await FluentActions.Awaiting(() => replica.EnsureConnectionOpenAsync(cancellationToken))
                .Should().ThrowAsync<TursoSyncException>();
            failure.Which.HttpStatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);
            failure.Which.InnerException.Should().NotBeNull();
            replica.GetConnection().State.Should().Be(ConnectionState.Closed);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static LibSqlDataContext Replica(string connectionString, DirectoryInfo root, string file)
    {
        var settings = new DbConnectionStringBuilder { ConnectionString = connectionString };
        settings["Replica Path"] = Path.Combine(root.FullName, file + ".db");
        settings["Sync Interval"] = 0;
        return LibSqlTestProvider.OpenContext(settings.ConnectionString);
    }

    private static string Required(string variable) => Environment.GetEnvironmentVariable(variable)
        ?? throw new InvalidOperationException($"Set {variable} to the dedicated live fixture connection string.");

    private static async Task Write(LibSqlDataContext db, string id, CancellationToken cancellationToken)
    {
        await using var result = await db.ExecuteRawAsync(
            "insert into sync_markers values ($id)", [new("$id", id)], cancellationToken);
    }

    private static long Count(LibSqlDataContext db, string id)
        => db.FromSql("select count(*) as total from sync_markers where id = $id", new { id })
            .Select(row => row.GetInt64("total")).Single();
}
