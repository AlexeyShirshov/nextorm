using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Unified vector distance on a provider without vector search (SQLite): preparation refuses
/// with the provider-named message before any SQL is emitted.
/// </summary>
public sealed class VectorDistanceRefusalSqliteTests : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public VectorDistanceRefusalSqliteTests()
    {
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-vector-guard-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE vrows (Id INTEGER PRIMARY KEY);
                INSERT INTO vrows VALUES (1);
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void VectorDistance_RefusesOnSqlite()
    {
        var left = new PgVector([1f, 2f, 3f]);
        var right = new PgVector([4f, 5f, 6f]);
        var act = () => _context.From<VRow>()
            .Select(x => SqlFunctions.VectorDistance(left, right, VectorDistanceMetric.Cosine)).ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*Vector distance and nearest-neighbor search are not supported by the*provider*");
    }

    [SqlTable("vrows")]
    private sealed class VRow
    {
        public int Id { get; set; }
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
