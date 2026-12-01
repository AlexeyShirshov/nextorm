using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Postgres.Tests;

public sealed class PostgresMigrationHistoryTests
{
    [Fact]
    public void Offline_history_generates_initial_additions_and_explicit_removals()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            void Save((long Version, string Sql, string Snapshot) value)
            {
                File.WriteAllText(Path.Combine(sql, $"{value.Version}_generated.sql"), value.Sql);
                File.WriteAllText(Path.Combine(snapshots, $"{value.Version}_generated.snapshot.json"), value.Snapshot);
            }

            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            initial.Sql.Should().Contain("\"public\".\"stock\"").And.Contain("\"stored_number\" bigint NOT NULL");
            Save(initial);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var added = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Audit))!.Value;
            added.Version.Should().Be(3);
            added.Sql.Should().Contain("ADD COLUMN \"note\" text;").And.Contain("CREATE TABLE \"public\".\"audit\"");
            Save(added);
            var removed = PostgresMigrationHistory.Generate(options, sql, snapshots, true, typeof(Base))!.Value;
            removed.Sql.Should().Contain("data loss: dropping table \"public\".\"audit\"")
                .And.Contain("data loss: dropping column \"public\".\"stock\".\"note\"");
            Save(removed);
            PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)).Should().BeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class Base
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberConverter))]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    public sealed class Expanded
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberConverter))]
        public int Number { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("audit")]
    public sealed class Audit
    {
        public int Quantity { get; set; }
    }

    public sealed class NumberConverter : ValueConverter<int, long>
    {
        public override long ConvertToProvider(int model) => model;
        public override int ConvertFromProvider(long provider) => checked((int)provider);
    }
}
