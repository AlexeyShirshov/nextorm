using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// ClickHouse string-JSON extractors refused by the SQLite provider with the precise surface
/// message (native-JSON, JSONPath, or plain JSONExtract*) before any SQL reaches the server;
/// the same functions execute only on a dialect that opts into the surface.
/// </summary>
public sealed class JsonExtractRefusalSqliteTests : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public JsonExtractRefusalSqliteTests()
    {
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-json-extract-guard-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE jrows (Id INTEGER PRIMARY KEY, Json TEXT NOT NULL);
                INSERT INTO jrows VALUES (1, '{"a": 5}');
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void JsonExtractSurfaces_RefuseWithSurfaceMessages()
    {
        var source = _context.From<JRow>();
        var nativePaths = () => source.Select(x => SqlFunctions.ClickHouse.json_all_paths(x.Json)).ToList();
        var nativeDynamic = () => source.Select(x => SqlFunctions.ClickHouse.json_dynamic_paths(x.Json)).ToList();
        var toJsonString = () => source.Select(x => SqlFunctions.ClickHouse.to_json_string(x.Json)).ToList();
        var jsonPathValue = () => source.Select(x => SqlFunctions.ClickHouse.json_value(x.Json, "$.a")).ToList();
        var jsonPathQuery = () => source.Select(x => SqlFunctions.ClickHouse.json_query(x.Json, "$.a")).ToList();
        var plainExtract = () => source.Select(x => SqlFunctions.ClickHouse.json_extract_string(x.Json, "a")).ToList();
        var refusedPretty = () => source.Select(x => SqlFunctions.ClickHouse.pretty_print_json(x.Json)).ToList();
        var refusedUint = () => source.Select(x => SqlFunctions.ClickHouse.json_extract_uint_or_default(x.Json, "a", 3u)).ToList();

        FluentActions.Invoking(nativePaths).Should().Throw<NotSupportedException>()
            .WithMessage("*native-JSON functions*not supported by this provider*");
        FluentActions.Invoking(nativeDynamic).Should().Throw<NotSupportedException>()
            .WithMessage("*native-JSON functions*not supported by this provider*");
        FluentActions.Invoking(toJsonString).Should().Throw<NotSupportedException>()
            .WithMessage("*native-JSON functions*not supported by this provider*");
        FluentActions.Invoking(jsonPathValue).Should().Throw<NotSupportedException>()
            .WithMessage("*JSONPath functions*not supported by this provider*");
        FluentActions.Invoking(jsonPathQuery).Should().Throw<NotSupportedException>()
            .WithMessage("*JSONPath functions*not supported by this provider*");
        FluentActions.Invoking(plainExtract).Should().Throw<NotSupportedException>()
            .WithMessage("*JSONExtract*functions are not supported by this provider*");
        FluentActions.Invoking(refusedPretty).Should().Throw<NotSupportedException>()
            .WithMessage("*pretty_print_json function is refused*25.8*");
        FluentActions.Invoking(refusedUint).Should().Throw<NotSupportedException>()
            .WithMessage("*json_extract_uint_or_default function is refused*");
    }

    [SqlTable("jrows")]
    private sealed class JRow
    {
        public int Id { get; set; }
        public string Json { get; set; } = "";
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
