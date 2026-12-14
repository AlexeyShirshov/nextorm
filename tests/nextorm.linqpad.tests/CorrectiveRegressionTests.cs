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
/// Regression proof for the corrective round: explicit SQLite access restrictions are
/// preserved and enforced in both context paths, supported options reject clearly,
/// path-vs-connection-string inputs stay distinct, SQL diagnostics are redacted by
/// default (opt-in shows values in the tab only), and generated C# literals escape
/// line terminators with colliding/oversized names still compiling. All databases
/// are disposable temp files; all secret-looking values are synthetic.
/// </summary>
public sealed class CorrectiveRegressionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"nextorm-linqpad-fix-{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public CorrectiveRegressionTests()
    {
        Directory.CreateDirectory(_dir);
        _dbPath = Path.Combine(_dir, "fix.db");
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE authors (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
            INSERT INTO authors (id, name) VALUES (1, 'Ada'), (2, 'Alan');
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

    [Fact]
    public void ConnectionString_ShouldPreserveExplicitReadOnlyMode()
    {
        var config = NextormConnectionConfig.ForSqlite($"Data Source={_dbPath};Mode=ReadOnly");

        var parsed = new SqliteConnectionStringBuilder(config.ConnectionString);
        parsed.DataSource.Should().Be(_dbPath);
        parsed.Mode.Should().Be(SqliteOpenMode.ReadOnly);
    }

    [Fact]
    public void ConnectionString_ShouldDefaultToReadWriteForFileBackedPath()
    {
        var fromString = NextormConnectionConfig.ForSqlite($"Data Source={_dbPath}");
        new SqliteConnectionStringBuilder(fromString.ConnectionString).Mode.Should().Be(SqliteOpenMode.ReadWrite);

        var fromPath = NextormConnectionConfig.ForPath(_dbPath);
        fromPath.DatabaseFile.Should().Be(_dbPath);
        new SqliteConnectionStringBuilder(fromPath.ConnectionString).Mode.Should().Be(SqliteOpenMode.ReadWrite);
    }

    [Fact]
    public void ConnectionString_ShouldRejectUnsupportedOptionClearly()
    {
        var act = () => NextormConnectionConfig.ForSqlite($"Data Source={_dbPath};BogusOption=1");

        var exception = act.Should().Throw<ArgumentException>().Which;
        exception.Message.Should().Contain("unsupported");
        exception.Message.Should().ContainEquivalentOf("BogusOption");
    }

    [Fact]
    public async Task Factory_ReadOnlyRestriction_ShouldAllowReadsAndBlockWrites()
    {
        var readOnly = $"Data Source={_dbPath};Mode=ReadOnly";
        using var db = NextormSqliteContextFactory.Create(readOnly);

        var names = await db.From<IAuthorRow>()
            .OrderBy(a => a.Id)
            .Select(a => a.Name)
            .ToListAsync(TestContext.Current.CancellationToken);
        names.Should().Equal("Ada", "Alan");

        // The same normalized string the driver hands to static contexts carries the restriction.
        var config = NextormConnectionConfig.ForSqlite(readOnly);
        using var raw = new SqliteConnection(config.ConnectionString);
        raw.Open();
        using var insert = raw.CreateCommand();
        insert.CommandText = "INSERT INTO authors (id, name) VALUES (99, 'Mallory')";
        var act = () => insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<SqliteException>();
    }

    [Fact]
    public void Factory_DefaultMode_ShouldNotCreateMissingDatabaseFile()
    {
        var missing = Path.Combine(_dir, "missing.db");
        var config = NextormConnectionConfig.ForPath(missing);

        var act = () =>
        {
            using var connection = new SqliteConnection(config.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM authors";
            command.ExecuteScalar();
        };

        act.Should().Throw<SqliteException>();
        File.Exists(missing).Should().BeFalse("the default mode opens an existing database and must not create one");
    }

    [Fact]
    public async Task PathContainingEquals_ShouldBeTreatedAsPathNotConnectionString()
    {
        var equalsPath = Path.Combine(_dir, "a=b.db");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = equalsPath }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE authors (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
                INSERT INTO authors (id, name) VALUES (1, 'Ada');
                """;
            command.ExecuteNonQuery();
        }

        var driverData = new XElement("DriverData",
            new XElement("Provider", "sqlite"),
            new XElement("DatabaseFile", equalsPath));
        var config = NextormConnectionConfig.TryParse(driverData, null, null);
        config.Should().NotBeNull();
        config!.DatabaseFile.Should().Be(equalsPath);

        using var db = NextormSqliteContextFactory.Create(config.ConnectionString);
        var names = await db.From<IAuthorRow>()
            .Select(a => a.Name)
            .ToListAsync(TestContext.Current.CancellationToken);
        names.Should().Equal("Ada");
    }

    [Fact]
    public void TryParse_ConnectionStringElement_ShouldPreserveMode()
    {
        var driverData = new XElement("DriverData",
            new XElement("Provider", "sqlite"),
            new XElement("ConnectionString", $"Data Source={_dbPath};Mode=ReadOnly"));

        var config = NextormConnectionConfig.TryParse(driverData, null, null);

        config.Should().NotBeNull();
        new SqliteConnectionStringBuilder(config!.ConnectionString).Mode.Should().Be(SqliteOpenMode.ReadOnly);
    }

    [Fact]
    public void TryParse_ShowParameterValuesOptIn_ShouldParseStrictly()
    {
        var optedIn = new XElement("DriverData",
            new XElement("Provider", "sqlite"),
            new XElement("DatabaseFile", _dbPath),
            new XElement("ShowParameterValues", "true"));
        NextormConnectionConfig.TryParse(optedIn, null, null)!.ShowParameterValues.Should().BeTrue();

        var invalid = new XElement("DriverData",
            new XElement("Provider", "sqlite"),
            new XElement("DatabaseFile", _dbPath),
            new XElement("ShowParameterValues", "yes-please"));
        var act = () => NextormConnectionConfig.TryParse(invalid, null, null);
        act.Should().Throw<InvalidOperationException>().WithMessage("*ShowParameterValues*");
    }

    [Fact]
    public void SanitizeSql_ShouldReplaceLiteralsAndKeepIdentifiersAndAliases()
    {
        SqlTranslationInterceptor.SanitizeSql("select * from t where name = 'Ada' and id > 1 and price > 1.50")
            .Should().Be("select * from t where name = ? and id > ? and price > ?");

        SqlTranslationInterceptor.SanitizeSql("select t1.name as 'AuthorName' from authors as 't1' where t1.id = $id0")
            .Should().Be("select t1.name as 'AuthorName' from authors as 't1' where t1.id = $id0");

        SqlTranslationInterceptor.SanitizeSql("where name = 'o''brien-secret'")
            .Should().Be("where name = ?");

        SqlTranslationInterceptor.SanitizeSql("where data = X'DEADBEEF'")
            .Should().Be("where data = ?");
    }

    [Fact]
    public async Task Interceptor_ShouldRedactByDefaultAndShowValuesOnlyOnOptIn()
    {
        const string secret = "synthetic-secret-value-12345";

        async Task<(string Tab, string Log)> RunWithShow(bool show)
        {
            using var db = (DataContext)NextormSqliteContextFactory.Create($"Data Source={_dbPath}");
            var tab = new StringWriter();
            var log = new List<string>();
            db.AddInterceptor(new SqlTranslationInterceptor(tab, log.Add, show));

            _ = await db.From<IAuthorRow>()
                .Where(a => a.Name == secret)
                .Select(a => a.Name)
                .ToListAsync(TestContext.Current.CancellationToken);
            return (tab.ToString(), string.Join("\n", log));
        }

        var (redactedTab, redactedLog) = await RunWithShow(show: false);
        redactedTab.Should().NotContain(secret);
        redactedLog.Should().NotContain(secret);

        var (optInTab, optInLog) = await RunWithShow(show: true);
        optInTab.Should().Contain(secret, "the explicit opt-in shows raw values in the SQL tab only");
        optInLog.Should().NotContain(secret, "the persisted log stays sanitized even on opt-in");
    }

    [Fact]
    public void Interceptor_Failure_ShouldEmitStructuredInfoByDefaultAndRawMessageOnlyOnOptInTab()
    {
        const string secret = "synthetic-secret-r3-12345";
        var failure = new InvalidOperationException($"boom {secret} \"{secret}\" tail-{secret}");
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString());
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM authors WHERE name = '{secret}'";

        var tab = new StringWriter();
        var log = new List<string>();
        var interceptor = new SqlTranslationInterceptor(tab, log.Add, showParameterValues: false);
        // n=3/3: CommandFailed now throws the sanitized host-facing error after writing sinks.
        var thrown = Record.Exception(() => interceptor.CommandFailed(default, command, failure));
        thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().NotContain(secret);
        thrown.InnerException.Should().BeNull("the original exception is never attached to the host-facing error");

        tab.ToString().Should().Contain("FAILED:");
        tab.ToString().Should().Contain(nameof(InvalidOperationException));
        tab.ToString().Should().NotContain(secret, "default failure output is structured allowlisted info, never free-form exception text");
        tab.ToString().Should().NotContain("boom");
        string.Join("\n", log).Should().NotContain(secret, "the persistent log never receives the failure message");
        string.Join("\n", log).Should().NotContain("boom");

        var optInTab = new StringWriter();
        var optInLog = new List<string>();
        var optInInterceptor = new SqlTranslationInterceptor(optInTab, optInLog.Add, showParameterValues: true);
        var optInThrown = Record.Exception(() => optInInterceptor.CommandFailed(default, command, failure));
        optInThrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().NotContain(secret,
            "even under the opt-in the host error stays structured; raw text is tab-only");
        optInThrown.InnerException.Should().BeNull();

        optInTab.ToString().Should().Contain(secret, "the explicit opt-in shows the raw failure message in the tab only");
        optInTab.ToString().Should().Contain("boom");
        string.Join("\n", optInLog).Should().NotContain(secret, "the persistent log stays sanitized even on opt-in");
        string.Join("\n", optInLog).Should().NotContain("boom", "the persistent log never receives the failure message in any mode");
    }

    [Fact]
    public void Generator_ShouldEscapeLineTerminatorsInStringLiterals()
    {
        var tables = new List<SqliteTableModel>
        {
            new("weird\ntable", [new SqliteColumnModel("col\r\nname", "INTEGER", true, 1)]),
        };

        var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic");

        source.Should().Contain("weird\\ntable");
        source.Should().Contain("col\\r\\nname");
        source.Should().NotContain("[SqlTable(\"weird\ntable\")]");
        Compile(source).Success.Should().BeTrue();
    }

    [Fact]
    public void Generator_ShouldEscapeUnicodeLineTerminatorsInStringLiterals()
    {
        var tables = new List<SqliteTableModel>
        {
            new("a\u2028b\u2029c\u0085d", [new SqliteColumnModel("x\u2028y", "INTEGER", true, 1)]),
        };

        var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic");

        source.Should().Contain("a\\u2028b\\u2029c\\u0085d");
        source.Should().NotContain("\u2028");
        source.Should().NotContain("\u2029");
        source.Should().NotContain("\u0085");
        Compile(source).Success.Should().BeTrue();
    }

    [Fact]
    public void Generator_ShouldDeduplicateCollidingAndReservedNames()
    {
        var tables = new List<SqliteTableModel>
        {
            new("authors", [new SqliteColumnModel("id", "INTEGER", true, 1), new SqliteColumnModel("a_b", "TEXT", false, 0), new SqliteColumnModel("a-b", "TEXT", false, 0)]),
            new("author", [new SqliteColumnModel("id", "INTEGER", true, 1)]),
            new("db", [new SqliteColumnModel("id", "INTEGER", true, 1)]),
        };

        var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic");

        source.Should().Contain("public interface IAuthor2");
        source.Should().Contain("string? AB2 { get; set; }");
        source.Should().Contain("Db2 => _db.From<IDb>();");
        source.Should().NotContain("EntityBuilder<IDb> Db =>");
        Compile(source).Success.Should().BeTrue();
    }

    [Fact]
    public void Generator_ShouldHandleOversizedNames()
    {
        var longName = "t" + new string('x', 300);
        var tables = new List<SqliteTableModel>
        {
            new(longName, [new SqliteColumnModel("c" + new string('y', 300), "INTEGER", true, 1)]),
        };

        var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic");

        source.Should().Contain(longName);
        Compile(source).Success.Should().BeTrue();
    }

    private static (bool Success, string Errors) Compile(string source)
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
            $"NextormDynamicFix-{Guid.NewGuid():N}",
            [tree],
            references,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        var errors = string.Join("; ", emit.Diagnostics
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .Select(d => d.GetMessage()));
        return (emit.Success, errors);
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
}
