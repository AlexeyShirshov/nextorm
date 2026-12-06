#nullable enable
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Postgres;

if (args is not [var output])
    throw new ArgumentException("Usage: I06.PostgresHistory <new-history-directory>");

if (Directory.Exists(output))
    throw new IOException("The fixture requires a new history directory.");

var migrations = Directory.CreateDirectory(Path.Combine(output, "migrations")).FullName;
var snapshots = Directory.CreateDirectory(Path.Combine(output, "snapshots")).FullName;
var options = new DataContextBuilder();

Save(1, "initial", PostgresMigrationHistory.Generate(options, migrations, snapshots, false, typeof(Initial)));
Save(2, "add_model", PostgresMigrationHistory.Generate(options, migrations, snapshots, false,
    typeof(Initial), typeof(Added)));
// This fixture has no writers or inserts. When applying the history, keep i06_added empty through v3.
Save(3, "add_columns", PostgresMigrationHistory.GenerateForEmptyTables(options, migrations, snapshots,
    typeof(Initial), typeof(ExpandedAdded)));

void Save(long version, string name, (long Version, string Sql, string Snapshot)? generated)
{
    if (generated is not { } migration || migration.Version != version)
        throw new InvalidOperationException($"Expected generated migration version {version} ({name}).");

    var stem = $"{version:D5}_{name}";
    File.WriteAllText(Path.Combine(migrations, stem + ".sql"), migration.Sql);
    File.WriteAllText(Path.Combine(snapshots, stem + ".snapshot.json"), migration.Snapshot);
    Console.WriteLine($"Generated version {version}: {stem}.sql and {stem}.snapshot.json.");
}

abstract class MappedItem
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("note")]
    public string? Note { get; set; }

    [Column("code")]
    public int Code { get; set; }
}

[Table("i06_initial", Schema = "public")]
sealed class Initial : MappedItem;

[Table("i06_added", Schema = "public")]
sealed class Added : MappedItem;

[Table("i06_added", Schema = "public")]
sealed class ExpandedAdded : MappedItem
{
    [Column("extra_note")]
    public string? ExtraNote { get; set; }

    [Column("extra_code")]
    public int ExtraCode { get; set; }
}
