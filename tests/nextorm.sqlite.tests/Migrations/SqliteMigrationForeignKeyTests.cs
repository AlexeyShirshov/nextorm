using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteMigrationForeignKeyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Initial_and_follow_up_preserve_opt_in_contract(bool optIn)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var mapping = new DataContextBuilder();
            var key = new SqliteMigrationForeignKey("fk_owner", "child", "OwnerId", "parent", "Id");
            var models = new[] { typeof(Child), typeof(Parent) };
            FluentActions.Invoking(() => SqliteMigrationHistory.GenerateWithForeignKey(mapping, sql, snapshots,
                key with { PrincipalColumn = nameof(Parent.Other) }, models))
                .Should().Throw<NotSupportedException>().WithMessage("*SQLite*fk_owner*single-column primary key*");
            var initial = (optIn ? SqliteMigrationHistory.GenerateWithForeignKey(mapping, sql, snapshots, key, models)
                : SqliteMigrationHistory.Generate(mapping, sql, snapshots, false, models))!.Value;
            using var snapshot = JsonDocument.Parse(initial.Snapshot);
            snapshot.RootElement.TryGetProperty("ForeignKey", out var rawKey).Should().Be(optIn);
            if (optIn)
                rawKey.Deserialize<SqliteMigrationForeignKey>().Should().Be(key);

            using var db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = initial.Sql;
            command.ExecuteNonQuery();
            command.CommandText = "SELECT count(*) FROM pragma_foreign_key_list('child') WHERE [table]='parent' AND [from]='OwnerId' AND [to]='Id'";
            command.ExecuteScalar().Should().Be(optIn ? 1L : 0L);
            command.CommandText = "INSERT INTO child (Id, OwnerId) VALUES (1, 42)";
            if (optIn)
                FluentActions.Invoking(() => command.ExecuteNonQuery()).Should().Throw<SqliteException>()
                    .Which.SqliteExtendedErrorCode.Should().Be(787);
            else
                command.ExecuteNonQuery().Should().Be(1);

            var initialPath = Path.Combine(sql, "1_initial.sql");
            File.WriteAllText(initialPath, initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.json"), initial.Snapshot);
            var manual = Path.Combine(sql, "2_manual.sql");
            File.WriteAllText(manual, "-- +goose Up\nSELECT 1;\n");
            SqliteMigrationHistory.Generate(mapping, sql, snapshots, false, models).Should().BeNull();
            if (!optIn)
                FluentActions.Invoking(() => SqliteMigrationHistory.GenerateWithForeignKey(mapping, sql, snapshots, key, models))
                    .Should().Throw<NotSupportedException>().WithMessage("*SQLite*fk_owner*existing column*rebuilding the table*");
            File.ReadAllText(initialPath).Should().Be(initial.Sql);
            File.ReadAllText(manual).Should().Be("-- +goose Up\nSELECT 1;\n");
            Directory.GetFiles(sql).Should().HaveCount(2);
            Directory.GetFiles(snapshots).Should().HaveCount(1);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("child")]
    public sealed class Child
    {
        [Key] public int Id { get; set; }
        public int OwnerId { get; set; }
    }

    [SqlTable("parent")]
    public sealed class Parent
    {
        [Key] public int Id { get; set; }
        public int Other { get; set; }
    }
}
