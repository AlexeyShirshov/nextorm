using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresTableRenameLiveTests
{
    private const string Old = "pdca_531_s3_old";
    private const string New = "pdca_531_s3_new";
    private const string Index = "pdca_531_s3_value_idx";

    [Fact]
    public void Ordinary_migration_renames_table_and_preserves_rows_and_index()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured,
            "This live migration check requires the existing wslc PostgreSQL endpoint.");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder().UsePostgres();
            using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(OldEntity))!.Value;
            Apply(initial.Sql);
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            Apply($"CREATE INDEX {Index} ON public.{Old} (value);");
            Apply($"INSERT INTO public.{Old} (id, value) VALUES (1, 'alpha'), (2, 'βета');");
            var before = Observe(Old);
            var transition = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(NewEntity))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Be($"-- +goose Up\nALTER TABLE \"public\".\"{Old}\" RENAME TO \"{New}\";\n");
            Apply(transition.Sql);
            var after = Observe(New);
            var oldAbsent = Scalar<bool>($"SELECT to_regclass('public.{Old}') IS NULL;");
            oldAbsent.Should().BeTrue();
            before.Rows.Should().Be("""[[1, "alpha"], [2, "βета"]]""");
            after.Rows.Should().Be(before.Rows);
            after.TableOid.Should().Be(before.TableOid);
            after.IndexOid.Should().Be(before.IndexOid);
            before.IndexDefinition.Should().Contain($"ON public.{Old} ").And.Contain("(value)");
            after.IndexDefinition.Should().Be(before.IndexDefinition.Replace($"ON public.{Old} ", $"ON public.{New} ", StringComparison.Ordinal));
            var server = Scalar<string>("SELECT current_setting('server_version');");
            var directory = Environment.GetEnvironmentVariable("NEXTORM_TEST_EVIDENCE_DIR");
            if (!string.IsNullOrWhiteSpace(directory))
            {
                File.WriteAllText(Path.Combine(directory, "postgres-table-rename-live.json"),
                    JsonSerializer.Serialize(new { Server = server, Initial = initial.Sql, InitialSnapshot = initial.Snapshot,
                        Sql = transition.Sql, Snapshot = transition.Snapshot, Before = before, After = after, OldAbsent = oldAbsent },
                        new JsonSerializerOptions { WriteIndented = true }));
            }
            transaction.Rollback();

            void Apply(string statement)
            {
                using var command = new NpgsqlCommand(statement, connection, transaction);
                command.ExecuteNonQuery();
            }

            T Scalar<T>(string statement)
            {
                using var command = new NpgsqlCommand(statement, connection, transaction);
                return (T)command.ExecuteScalar()!;
            }

            LiveState Observe(string table) => new(
                Scalar<long>($"SELECT 'public.{table}'::regclass::oid::bigint;"),
                Scalar<long>($"SELECT indexrelid::bigint FROM pg_index WHERE indrelid = 'public.{table}'::regclass AND indexrelid = 'public.{Index}'::regclass;"),
                Scalar<string>($"SELECT pg_get_indexdef('public.{Index}'::regclass);"),
                Scalar<string>($"SELECT jsonb_agg(jsonb_build_array(id, value) ORDER BY id)::text FROM public.{table};"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed record LiveState(long TableOid, long IndexOid, string IndexDefinition, string Rows);

    [SqlTable(Old)]
    public sealed class OldEntity
    {
        [Key, Column("id")]
        public int Id { get; set; }
        [Column("value")]
        public string? Value { get; set; }
    }

    [SqlTable(New), RenameFrom(Old)]
    public sealed class NewEntity
    {
        [Key, Column("id")]
        public int Id { get; set; }
        [Column("value")]
        public string? Value { get; set; }
    }
}
