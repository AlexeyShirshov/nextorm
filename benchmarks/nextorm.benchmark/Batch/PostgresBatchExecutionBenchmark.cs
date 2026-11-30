using System.Data.Common;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.PostgreSQL;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Benchmark;

/// <summary>
/// Runs the batch comparisons over TCP against the test database in <c>NEXTORM_POSTGRES_CONNECTION</c>.
/// </summary>
public class PostgresBatchExecutionBenchmark : BatchExecutionBenchmark
{
    protected override DbConnection CreateConnection()
    {
        const string variable = "NEXTORM_POSTGRES_CONNECTION";
        var connectionString = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Set {variable} to a PostgreSQL test server reachable over TCP.");
        }

        // The session owns the temporary fixture and stays open throughout the measurements.
        var options = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, Multiplexing = false };
        return new NpgsqlConnection(options.ConnectionString);
    }

    protected override void VerifyConnection(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT inet_client_addr() IS NOT NULL";
        if (command.ExecuteScalar() is not true)
        {
            throw new InvalidOperationException("The PostgreSQL benchmark requires a TCP connection.");
        }

        Console.WriteLine($"[batch] PostgreSQL {connection.ServerVersion} over TCP");
    }

    protected override DataContext CreateNextormContext(DbConnection connection, DataContextBuilder options)
        => new PostgresDataContext(connection, options);

    protected override IDataProvider GetLinq2DbProvider(DbConnection connection)
        => PostgreSQLTools.GetDataProvider(PostgreSQLVersion.AutoDetect, connection: connection);

    protected override void ConfigureEfCore(DbContextOptionsBuilder options, DbConnection connection)
        => options.UseNpgsql(connection);
}
