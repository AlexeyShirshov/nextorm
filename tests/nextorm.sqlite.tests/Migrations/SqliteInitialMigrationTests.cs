using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteInitialMigrationTests
{
    [Fact]
    public void Cold_initial_and_snapshot_project_the_same_physical_columns()
    {
        var options = new DataContextBuilder();
        var initial = SqliteInitialMigration.Generate<ColdModel>(options);
        SqliteInitialMigration.Generate<ColdModel>(options).Should().Be(initial);
        initial.Sql.Should().StartWith("-- +goose Up\n").And.Contain("-- +goose Down\n");

        using var snapshot = JsonDocument.Parse(initial.Snapshot);
        snapshot.RootElement.GetProperty("Table").GetString().Should().Be("initial\"table");
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = initial.Sql[..initial.Sql.IndexOf("-- +goose Down", StringComparison.Ordinal)];
        command.ExecuteNonQuery();
        command.CommandText = """PRAGMA table_info('initial"table')""";
        using var rows = command.ExecuteReader();
        var actual = new Dictionary<string, (string Type, bool Nullable)>(StringComparer.Ordinal);
        while (rows.Read())
            actual.Add(rows.GetString(1), (rows.GetString(2), rows.GetInt32(3) == 0));

        actual.Should().BeEquivalentTo(new Dictionary<string, (string Type, bool Nullable)>(StringComparer.Ordinal)
        {
            ["stored_number"] = ("TEXT", false),
            ["optional_text"] = ("TEXT", true),
            ["required_count"] = ("INTEGER", false)
        });
        foreach (var column in snapshot.RootElement.GetProperty("Columns").EnumerateArray())
        {
            var name = column.GetProperty("Name").GetString()!;
            actual[name].Should().Be((column.GetProperty("Type").GetString()!, column.GetProperty("Nullable").GetBoolean()));
        }
        snapshot.RootElement.GetProperty("Columns").GetArrayLength().Should().Be(actual.Count);
    }

    [Table("initial\"table")]
    public sealed class ColdModel
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberToText))]
        public int Number { get; set; }

        [Column("optional_text")]
        public string? Optional { get; set; }

        [Column("required_count")]
        public int Count { get; set; }
    }

    public sealed class NumberToText : ValueConverter<int, string>
    {
        public override string ConvertToProvider(int model) => model.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public override int ConvertFromProvider(string? provider) => int.Parse(provider!, System.Globalization.CultureInfo.InvariantCulture);
    }
}
