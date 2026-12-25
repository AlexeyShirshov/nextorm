using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Nodes;
using NextORM.Core;
using NextORM.Postgres;
using P02.Generated;

if (args is not [("initial" or "compare"), var root])
    throw new ArgumentException("Usage: initial|compare <history-root>");

var migrations = Path.Combine(root, "migrations");
var snapshots = Path.Combine(root, "snapshots");
var options = new DataContextBuilder();

if (args[0] == "initial")
{
    Directory.CreateDirectory(migrations);
    Directory.CreateDirectory(snapshots);
    var initial = PostgresMigrationHistory.Generate(options, migrations, snapshots, false, typeof(InitialItem))
        ?? throw new InvalidOperationException("Empty history did not produce Initial.");
    using var sql = new StreamWriter(File.Open(Path.Combine(migrations, "00001_initial.sql"), FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open(Path.Combine(snapshots, "00001_initial.snapshot.json"), FileMode.CreateNew));
    sql.Write(initial.Sql);
    snapshot.Write(initial.Snapshot);
    Console.WriteLine($"Initial version={initial.Version}; one SQL file and one snapshot created.");
    return;
}

var scratch = Directory.CreateTempSubdirectory("nextorm-p02-");
try
{
    var emptySql = scratch.CreateSubdirectory("migrations");
    var emptySnapshots = scratch.CreateSubdirectory("snapshots");
    var scaffoldInitial = PostgresMigrationHistory.Generate(options, emptySql.FullName, emptySnapshots.FullName,
        false, typeof(ScaffoldItems)) ?? throw new InvalidOperationException("Scaffold model did not produce a snapshot in empty history.");
    var saved = File.ReadAllText(Path.Combine(snapshots, "00001_initial.snapshot.json"));
    Console.WriteLine($"Saved snapshot: {saved}");
    Console.WriteLine($"Scaffold normalized snapshot: {scaffoldInitial.Snapshot}");
    var next = PostgresMigrationHistory.Generate(options, migrations, snapshots, false, typeof(ScaffoldItems));
    Console.WriteLine($"Same history: SQL results={(next.HasValue ? 1 : 0)}, snapshot results={(next.HasValue ? 1 : 0)}");
    if (next.HasValue || !JsonNode.DeepEquals(JsonNode.Parse(saved), JsonNode.Parse(scaffoldInitial.Snapshot)))
        Environment.ExitCode = 1;
}
finally
{
    scratch.Delete(recursive: true);
}

[Table("scaffold_items", Schema = "public")]
sealed class InitialItem
{
    [Key]
    [Column("id", TypeName = "integer")]
    public int Id { get; set; }

    [Column("note", TypeName = "text")]
    public string? Note { get; set; }
}
