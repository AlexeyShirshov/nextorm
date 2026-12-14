using FluentAssertions;
using LINQPad.Extensibility.DataContext;
using Microsoft.Data.Sqlite;
using NextORM.LINQPad;
using Xunit;

namespace NextORM.LINQPad.Tests;

/// <summary>
/// Corrective receipts for the two Step 3 recheck defects (attempt n=2/3):
/// `463-s3-explorer-fk-missing` — a known SQLite foreign key must be rendered as a
/// relationship item in the Dynamic Schema Explorer; and
/// `463-s3-default-inner-exception` — the default host-facing connection error must
/// not carry the original exception (structured cause retained), while the explicit
/// SQL-tab opt-in may carry it. Disposable temp databases; synthetic values only.
/// </summary>
public sealed class Step3CorrectiveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"nextorm-linqpad-s3fix-{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public Step3CorrectiveTests()
    {
        Directory.CreateDirectory(_dir);
        _dbPath = Path.Combine(_dir, "fk.db");
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE authors (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE books (id INTEGER PRIMARY KEY, author_id INTEGER NOT NULL REFERENCES authors(id), title TEXT NOT NULL, year INTEGER);
            INSERT INTO authors (id, name) VALUES (1, 'Ada');
            INSERT INTO books (id, author_id, title, year) VALUES (10, 1, 'Notes', 1843);
            """;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Temp cleanup is best effort.
        }
    }

    private static void EnsureHostRuntime()
    {
        const string hostRuntime = @"C:\Program Files\LINQPad9\LINQPad.Runtime.dll";
        if (!File.Exists(hostRuntime))
        {
            Assert.Skip("installed LINQPad 9 runtime not present");
        }

        System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(hostRuntime);
    }

    [Fact]
    public void SchemaReader_ShouldReadForeignKeyFromFixture()
    {
        var tables = SqliteSchemaReader.Read(_dbPath);

        var books = tables.Should().ContainSingle(t => t.Name == "books").Subject;
        books.ForeignKeys.Should().ContainSingle(fk =>
            fk.FromColumn == "author_id" && fk.ToTable == "authors" && fk.ToColumn == "id");
        var authors = tables.Should().ContainSingle(t => t.Name == "authors").Subject;
        authors.ForeignKeys.Should().BeEmpty();
    }

    [Fact]
    public void DynamicExplorer_ShouldRenderForeignKeyRelationship()
    {
        EnsureHostRuntime();
        var tables = SqliteSchemaReader.Read(_dbPath);
        var items = InvokeExplorerBuilder(tables);

        object Prop(object o, string name) => o.GetType().GetProperty(name)!.GetValue(o)!;
        var booksMatches = items.Where(i => (string)Prop(i, "SqlName") == "books").ToList();
        booksMatches.Should().ContainSingle();
        var children = ((System.Collections.IEnumerable)Prop(booksMatches[0], "Children")).Cast<object>().ToList();
        var links = children
            .Where(c => Prop(c, "Kind").ToString() == nameof(ExplorerItemKind.ReferenceLink))
            .ToList();
        links.Should().ContainSingle();
        var linkText = (string)Prop(links[0], "Text");
        linkText.Should().Contain("author_id");
        linkText.Should().Contain("authors");
    }

    private static List<object> InvokeExplorerBuilder(object tables)
    {
        var method = typeof(NextormDriverSupport).GetMethod(
            nameof(NextormDriverSupport.BuildSchemaExplorer),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var result = method!.Invoke(null, [tables])!;
        return ((System.Collections.IEnumerable)result).Cast<object>().ToList();
    }

    [Fact]
    public void ConnectionFailure_Default_ShouldNotCarryOriginalException()
    {
        var config = NextormConnectionConfig.ForPath(_dbPath, SqliteOpenMode.ReadOnly, showParameterValues: false);
        var original = new SqliteException("raw-sensitive-connection-text", 14);

        var error = NextormDriverSupport.ConnectionFailure("dynamic", config, original);

        error.InnerException.Should().BeNull();
        error.Message.Should().Contain("connection failed");
        error.Message.Should().Contain("unable to open database file");
        error.Message.Should().NotContain("raw-sensitive-connection-text");
    }

    [Fact]
    public void HostFacingConnectionError_ShouldNeverCarryOriginal_AndTabSinkKeepsRawOnlyOnOptIn()
    {
        const string secret = "raw-sensitive-connection-text";

        // (a) The general host-facing error object carries no original exception in
        // EITHER setting; the structured actionable cause remains.
        foreach (var show in new[] { false, true })
        {
            var config = NextormConnectionConfig.ForPath(_dbPath, SqliteOpenMode.ReadOnly, showParameterValues: show);
            var original = new SqliteException(secret, 14);

            var error = NextormDriverSupport.ConnectionFailure("dynamic", config, original);

            error.InnerException.Should().BeNull("the host-facing boundary never attaches the original exception (showParameterValues={0})", show);
            error.Message.Should().Contain("connection failed");
            error.Message.Should().Contain("unable to open database file");
            error.Message.Should().NotContain(secret);
        }

        // (b) The permitted sink: raw failure text reaches the SQL translation tab
        // only under the explicit opt-in, and never the persistent log sink.
        var failure = new InvalidOperationException($"boom {secret}");
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString());
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM authors WHERE name = '{secret}'";

        var tab = new StringWriter();
        var log = new List<string>();
        // n=3/3: CommandFailed throws the sanitized host-facing error after writing sinks.
        var thrown = Record.Exception(() =>
            new SqlTranslationInterceptor(tab, log.Add, showParameterValues: false).CommandFailed(default, command, failure));
        thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().NotContain(secret);
        thrown.InnerException.Should().BeNull();
        tab.ToString().Should().NotContain(secret);
        tab.ToString().Should().NotContain("boom");
        string.Join("\n", log).Should().NotContain(secret);

        var optInTab = new StringWriter();
        var optInLog = new List<string>();
        var optInThrown = Record.Exception(() =>
            new SqlTranslationInterceptor(optInTab, optInLog.Add, showParameterValues: true).CommandFailed(default, command, failure));
        optInThrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().NotContain(secret,
            "even under the opt-in the host error stays structured; raw text is tab-only");
        optInThrown.InnerException.Should().BeNull();
        optInTab.ToString().Should().Contain(secret);
        optInTab.ToString().Should().Contain("boom");
        string.Join("\n", optInLog).Should().NotContain(secret);
        string.Join("\n", optInLog).Should().NotContain("boom");
    }
}
