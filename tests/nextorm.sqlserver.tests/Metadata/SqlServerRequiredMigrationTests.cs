using Xunit;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerRequiredMigrationTests
{
    [Fact]
    public void Required_addition_needs_an_explicit_empty_table_precondition()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var sql = directory.CreateSubdirectory("sql").FullName;
            var snapshots = directory.CreateSubdirectory("snap").FullName;
            var options = new DataContextBuilder();
            var initial = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            FluentActions.Invoking(() => SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded)))
                .Should().Throw<NotSupportedException>().WithMessage("*required column*stock*stored_amount*existing rows*backfill*");
            var added = SqlServerMigrationHistory.GenerateForEmptyTables(options, sql, snapshots, typeof(Expanded))!.Value;
            added.Version.Should().Be(2);
            added.Sql.Should().Contain("must be empty").And.Contain("stored_amount").And.Contain("bigint NOT NULL");
            added.Snapshot.Should().Contain("\"Name\":\"stored_amount\",\"Type\":\"bigint\",\"Nullable\":false");
        }
        finally { directory.Delete(recursive: true); }
    }

    [SqlTable("stock")]
    public sealed class Base { public int Item { get; set; } }

    [SqlTable("stock")]
    public sealed class Expanded
    {
        public int Item { get; set; }
        [Column("stored_amount")]
        [ValueConverter(typeof(NumberConverter))]
        public int Amount { get; set; }
    }
    public sealed class NumberConverter : ValueConverter<int, long>
    {
        public override long ConvertToProvider(int model) => model;
        public override int ConvertFromProvider(long provider) => checked((int)provider);
    }
}
