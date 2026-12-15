using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.LINQPad;

namespace NextORM.LINQPad.Tests;

/// <summary>
/// Unit proof for the pieces the LINQPad host exercises in-process: connection config parsing,
/// SQLite schema reading, dynamic source generation (compiled here with Roslyn), and live
/// filtering/projection/JOIN queries through the shared context factory on a real SQLite file.
/// The in-host LINQPad runs are recorded separately as step evidence.
/// </summary>
public sealed class LinqPadDriverTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"nextorm-linqpad-{Guid.NewGuid():N}.db");

    public LinqPadDriverTests()
    {
        using var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE authors (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE books (id INTEGER PRIMARY KEY, title TEXT NOT NULL, author_id INTEGER NOT NULL, year INTEGER NULL);
            INSERT INTO authors (id, name) VALUES (1, 'Ada'), (2, 'Alan'), (3, 'Grace');
            INSERT INTO books (id, title, author_id, year) VALUES (1, 'Notes', 1, 1843), (2, 'Sketch', 1, 1842), (3, 'Machines', 2, 1936), (4, 'Compilers', 3, NULL);
            """;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
        {
            try
            {
                File.Delete(_dbPath + suffix);
            }
            catch (IOException)
            {
                // Temp-file cleanup is best effort.
            }
        }
    }

    [Fact]
    public void ForSqlite_ShouldAcceptBarePathAndConnectionString()
    {
        var fromPath = NextormConnectionConfig.ForSqlite(_dbPath);
        fromPath.Provider.Should().Be("sqlite");
        fromPath.DatabaseFile.Should().Be(_dbPath);
        fromPath.ConnectionString.Should().Contain(_dbPath);

        var fromString = NextormConnectionConfig.ForSqlite($"Data Source={_dbPath}");
        fromString.DatabaseFile.Should().Be(_dbPath);
    }

    [Fact]
    public void TryParse_ShouldReadDriverDataAndRejectOtherProviders()
    {
        var driverData = new XElement("DriverData",
            new XElement("Provider", "sqlite"),
            new XElement("DatabaseFile", _dbPath));
        var config = NextormConnectionConfig.TryParse(driverData, null, null);
        config.Should().NotBeNull();
        config!.DatabaseFile.Should().Be(_dbPath);

        // The multi-provider extension: MySQL (and SQL Server, MariaDB, ClickHouse) became
        // supported providers, so the unsupported-provider example is now valkey — the
        // non-relational provider the scope excludes; the rejection intent is unchanged.
        var act = () => NextormConnectionConfig.TryParse(
            new XElement("DriverData", new XElement("Provider", "valkey")), null, null);
        act.Should().Throw<InvalidOperationException>().WithMessage("*valkey*not supported*");

        NextormConnectionConfig.TryParse(new XElement("DriverData"), null, null).Should().BeNull();
    }

    [Fact]
    public void SchemaReader_ShouldReturnTablesAndColumns()
    {
        var tables = SqliteSchemaReader.Read(_dbPath);
        tables.Select(t => t.Name).Should().Equal("authors", "books");
        tables[0].Columns.Select(c => c.Name).Should().Equal("id", "name");
        tables[0].Columns[0].PrimaryKeyOrdinal.Should().Be(1);
        tables[1].Columns[3].Name.Should().Be("year");
        tables[1].Columns[3].NotNull.Should().BeFalse();
    }

    [Fact]
    public void SourceGenerator_ShouldEmitEntitiesAndContext()
    {
        var source = DynamicContextSourceGenerator.Generate(SqliteSchemaReader.Read(_dbPath), "NextormDynamic");

        source.Should().Contain("[SqlTable(\"authors\")]");
        source.Should().Contain("public interface IAuthor");
        source.Should().Contain("[Key]");
        source.Should().Contain("long Id { get; set; }");
        source.Should().Contain("string Name { get; set; }");
        source.Should().Contain("long? Year { get; set; }");
        source.Should().Contain("public EntityBuilder<IAuthor> Authors => _db.From<IAuthor>();");
        source.Should().Contain("public EntityBuilder<IBook> Books => _db.From<IBook>();");
        source.Should().Contain("public void Dispose() => _db.Dispose();");
    }

    [Fact]
    public void GeneratedSource_ShouldCompileAgainstDriverAssemblies()
    {
        var source = DynamicContextSourceGenerator.Generate(SqliteSchemaReader.Read(_dbPath), "NextormDynamic");
        var outputPath = Path.Combine(Path.GetTempPath(), $"NextormDynamic-{Guid.NewGuid():N}.dll");
        try
        {
            var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken);
            var references = new List<Microsoft.CodeAnalysis.MetadataReference>();
            var trusted = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty;
            foreach (var path in trusted.Split(Path.PathSeparator))
                references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
            references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(IDataContext).Assembly.Location));
            references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(NextORM.Sqlite.SqliteDataContext).Assembly.Location));
            references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(NextormSqliteContextFactory).Assembly.Location));

            var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
                "NextormDynamicTest",
                [tree],
                references,
                new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
            Microsoft.CodeAnalysis.Emit.EmitResult emit;
            using (var stream = File.Create(outputPath))
            {
                emit = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
            }

            emit.Success.Should().BeTrue($"generated source should compile: {string.Join("; ", emit.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.GetMessage()))}");

            var assembly = System.Reflection.Assembly.Load(File.ReadAllBytes(outputPath));
            var contextType = assembly.GetType("NextormDynamic.NextormDynamicContext");
            contextType.Should().NotBeNull();
            contextType!.GetProperty("Authors").Should().NotBeNull();
            contextType.GetProperty("Books").Should().NotBeNull();
            contextType.GetProperty("Db").Should().NotBeNull();
            assembly.GetType("NextormDynamic.IAuthor").Should().NotBeNull();
            assembly.GetType("NextormDynamic.IBook").Should().NotBeNull();
        }
        finally
        {
            try
            {
                File.Delete(outputPath);
            }
            catch (IOException)
            {
                // The loaded assembly may keep the file; temp cleanup is best effort.
            }
        }
    }

    [Fact]
    public async Task Factory_ShouldRunFilteringProjectionAndJoinOnRealSqlite()
    {
        using var db = NextormSqliteContextFactory.Create($"Data Source={_dbPath}");

        var filtered = await db.From<IAuthorRow>()
            .Where(a => a.Id > 1)
            .OrderBy(a => a.Id)
            .Select(a => new { a.Id, a.Name })
            .ToListAsync(TestContext.Current.CancellationToken);
        filtered.Select(r => r.Name).Should().Equal("Alan", "Grace");

        var joined = await db.From<IBookRow>()
            .Join(db.From<IAuthorRow>(), (b, a) => b.AuthorId == a.Id)
            .Where(p => p.Item1.Year != null)
            .OrderBy(p => p.Item1.Id)
            .Select(p => new { Title = p.Item1.Title, Author = p.Item2.Name })
            .ToListAsync(TestContext.Current.CancellationToken);
        joined.Select(r => r.Title).Should().Equal("Notes", "Sketch", "Machines");
        joined.Single(r => r.Title == "Notes").Author.Should().Be("Ada");
    }

    [SqlTable("authors")]
    private interface IAuthorRow
    {
        [Key]
        [Column("id")]
        long Id { get; set; }

        [Column("name")]
        string Name { get; set; }
    }

    [SqlTable("books")]
    private interface IBookRow
    {
        [Key]
        [Column("id")]
        long Id { get; set; }

        [Column("title")]
        string Title { get; set; }

        [Column("author_id")]
        long AuthorId { get; set; }

        [Column("year")]
        long? Year { get; set; }
    }
}
