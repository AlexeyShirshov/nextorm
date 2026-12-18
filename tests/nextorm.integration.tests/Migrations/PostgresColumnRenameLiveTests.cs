using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresColumnRenameLiveTests
{
    private const string Table = "pdca_531_s2_column_rename";
    private const string Index = "pdca_531_s2_column_rename_remark_idx";
    private const string Check = "pdca_531_s2_column_rename_remark_check";

    [Fact]
    public void Ordinary_migration_applies_explicit_rename_and_preserves_rows_and_dependencies()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured,
            "This live migration check requires the existing wslc PostgreSQL endpoint.");

        var root = Directory.CreateTempSubdirectory();
        var sql = root.CreateSubdirectory("sql").FullName;
        var snapshots = root.CreateSubdirectory("snapshots").FullName;
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();

        var tableCreated = false;
        try
        {
            var options = new DataContextBuilder().UsePostgres();
            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false,
                typeof(ColumnRenameBefore))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            Execute(initial.Sql);
            tableCreated = true;
            Execute($"CREATE INDEX \"{Index}\" ON \"public\".\"{Table}\" (\"remark\");");
            Execute($"ALTER TABLE \"public\".\"{Table}\" ADD CONSTRAINT \"{Check}\" CHECK (\"remark\" <> '');");
            Execute($"INSERT INTO \"public\".\"{Table}\" (\"id\", \"remark\") VALUES (1, 'alpha'), (2, 'βета');");

            var before = Observe(columnName: "remark");
            var transition = PostgresMigrationHistory.Generate(options, sql, snapshots, false,
                typeof(ColumnRenameAfter))!.Value;
            File.WriteAllText(Path.Combine(sql, "2_rename.sql"), transition.Sql);
            File.WriteAllText(Path.Combine(snapshots, "2_rename.snapshot.json"), transition.Snapshot);
            Execute(transition.Sql);
            var after = Observe(columnName: "memo");

            transition.Sql.Should().Contain($"ALTER TABLE \"public\".\"{Table}\" RENAME COLUMN \"remark\" TO \"memo\";")
                .And.NotContain("DROP COLUMN").And.NotContain("ADD COLUMN");
            after.RelationOid.Should().Be(before.RelationOid);
            after.Rows.Should().Equal(before.Rows);
            after.Columns.Should().Contain("id").And.Contain("memo").And.NotContain("remark");
            after.IndexDefinition.Should().Contain("(memo)").And.NotContain("(remark)");
            after.CheckDefinition.Should().Contain("memo").And.NotContain("remark");

            var evidenceDirectory = Environment.GetEnvironmentVariable("NEXTORM_TEST_EVIDENCE_DIR");
            if (!string.IsNullOrWhiteSpace(evidenceDirectory))
            {
                Directory.CreateDirectory(evidenceDirectory);
                File.WriteAllText(Path.Combine(evidenceDirectory, "postgres-column-rename-live.json"),
                    JsonSerializer.Serialize(new
                    {
                        Provider = "PostgreSQL",
                        MigrationGeneratedBy = "PostgresMigrationHistory.Generate",
                        GeneratedSql = transition.Sql,
                        GeneratedSnapshot = transition.Snapshot,
                        Before = before,
                        After = after,
                    }, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        finally
        {
            if (tableCreated)
                Execute($"DROP TABLE \"public\".\"{Table}\";");
        }

        void Execute(string commandText)
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            command.ExecuteNonQuery();
        }

        LiveState Observe(string columnName)
        {
            var relationOid = ReadScalar<long>(
                $"SELECT 'public.\"{Table}\"'::regclass::oid::bigint;");
            var rows = ReadRows($"SELECT \"id\"::text, \"{columnName}\" FROM \"public\".\"{Table}\" ORDER BY \"id\";");
            var columns = ReadStrings(
                $"SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '{Table}' ORDER BY ordinal_position;");
            var indexDefinition = ReadScalar<string>(
                $"SELECT pg_get_indexdef('{Index}'::regclass);");
            var checkDefinition = ReadScalar<string>(
                $"SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = '{Check}' AND conrelid = 'public.\"{Table}\"'::regclass;");
            return new LiveState(relationOid, rows, columns, indexDefinition, checkDefinition);
        }

        T ReadScalar<T>(string commandText)
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            return (T)command.ExecuteScalar()!;
        }

        Row[] ReadRows(string commandText)
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            using var reader = command.ExecuteReader();
            var rows = new List<Row>();
            while (reader.Read())
                rows.Add(new Row(reader.GetString(0), reader.GetString(1)));
            return [.. rows];
        }

        string[] ReadStrings(string commandText)
        {
            using var command = connection.CreateCommand();
            command.CommandText = commandText;
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(reader.GetString(0));
            return [.. rows];
        }
    }

    private sealed record Row(string Id, string Value);

    private sealed record LiveState(long RelationOid, Row[] Rows, string[] Columns,
        string IndexDefinition, string CheckDefinition);

    [SqlTable(Table)]
    public sealed class ColumnRenameBefore
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("remark")]
        public string? Remark { get; set; }
    }

    [SqlTable(Table)]
    public sealed class ColumnRenameAfter
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public string? Memo { get; set; }
    }
}
