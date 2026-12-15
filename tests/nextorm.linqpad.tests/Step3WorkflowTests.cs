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
/// Step 3 user-facing-workflow proof: the dialog-chosen access mode and SQL-tab
/// opt-in are preserved exactly (never widened on edit), configuration errors are
/// worded for the user without echoing values, the connection probe distinguishes
/// an unopenable database, teardown releases both the wrapper context and its
/// inner <see cref="IDataContext"/> even when one of them misbehaves, and the
/// Schema Explorer items for both modes are queryable nodes carrying SQL names
/// and type declarations. Disposable temp databases only; synthetic values only.
/// </summary>
public sealed class Step3WorkflowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"nextorm-linqpad-s3-{Guid.NewGuid():N}");
    private readonly string _dbPath;

    public Step3WorkflowTests()
    {
        Directory.CreateDirectory(_dir);
        _dbPath = Path.Combine(_dir, "s3.db");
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
    public void DialogFactory_ShouldPreserveChosenModeAndOptInThroughRoundTrip()
    {
        var config = NextormConnectionConfig.ForPath(_dbPath, SqliteOpenMode.ReadOnly, showParameterValues: true);

        new SqliteConnectionStringBuilder(config.ConnectionString).Mode.Should().Be(SqliteOpenMode.ReadOnly);
        config.OpenMode.Should().Be(SqliteOpenMode.ReadOnly);
        config.ShowParameterValues.Should().BeTrue();

        var driverData = new XElement("DriverData");
        config.WriteTo(driverData);
        var roundTripped = NextormConnectionConfig.TryParse(driverData, null, null);
        roundTripped.Should().NotBeNull();
        roundTripped!.OpenMode.Should().Be(SqliteOpenMode.ReadOnly);
        roundTripped.ShowParameterValues.Should().BeTrue();

        // Editing must not widen: a saved ReadOnly config re-parsed keeps ReadOnly
        // as the effective default the dialog seeds from.
        var saved = NextormConnectionConfig.TryParse(
            new XElement("DriverData",
                new XElement("Provider", "sqlite"),
                new XElement("ConnectionString", $"Data Source={_dbPath};Mode=ReadOnly")),
            null,
            null);
        saved!.OpenMode.Should().Be(SqliteOpenMode.ReadOnly);
    }

    [Fact]
    public void ConfigurationError_ShouldNameProviderAndKeywordWithoutEchoingValues()
    {
        // The multi-provider extension: MySQL (and SQL Server, MariaDB, ClickHouse) became
        // supported, so the unsupported-provider example is now valkey; the keyword-only
        // echo intent is unchanged.
        var providerError = Record.Exception(() => NextormConnectionConfig.TryParse(
            new XElement("DriverData", new XElement("Provider", "valkey")), null, null))!;
        NextormDriverSupport.FormatConfigurationError(providerError)
            .Should().Be("unsupported provider 'valkey' (only 'sqlite', 'postgres', 'sqlserver', 'mysql', 'mariadb' and 'clickhouse' are supported)");

        const string secret = "synthetic-secret-value-999";
        var keywordError = Record.Exception(() => NextormConnectionConfig.ForSqlite(
            $"Data Source={_dbPath};BogusOption={secret}"))!;
        var summary = NextormDriverSupport.FormatConfigurationError(keywordError);
        summary.Should().Be("the connection string carries the unsupported option 'bogusoption'");
        summary.Should().NotContain(secret, "configuration wording echoes keyword names only, never values");
    }

    [Fact]
    public void TestConnection_ShouldDistinguishOpenableFromMissingDatabase()
    {
        var good = NextormDriverSupport.TestConnection(NextormConnectionConfig.ForPath(_dbPath));
        good.Succeeded.Should().BeTrue();

        var missingPath = Path.Combine(_dir, "missing.db");
        var missing = NextormDriverSupport.TestConnection(
            NextormConnectionConfig.ForPath(missingPath, SqliteOpenMode.ReadWrite, showParameterValues: false));
        missing.Succeeded.Should().BeFalse();
        missing.Summary.Should().Contain("unable to open database file");
        missing.Summary.Should().Contain("(SQLite 14");
        missing.Summary.Should().NotContain("missing.db", "the structured summary never echoes the path");
        File.Exists(missingPath).Should().BeFalse("a ReadWrite probe must not create the file");

        var created = NextormDriverSupport.TestConnection(
            NextormConnectionConfig.ForPath(missingPath, SqliteOpenMode.ReadWriteCreate, showParameterValues: false));
        created.Succeeded.Should().BeTrue();
        File.Exists(missingPath).Should().BeTrue("the explicitly chosen create mode may create the file");

        // The connection label must say *connection* failed, distinct from a query.
        var failure = NextormDriverSupport.ConnectionFailure(
            "dynamic",
            NextormConnectionConfig.ForPath(missingPath, SqliteOpenMode.ReadWrite, showParameterValues: false),
            new SqliteException("synthetic free-form text that must not leak", 14));
        failure.Message.Should().Contain("connection failed");
        failure.Message.Should().Contain("unable to open database file");
        failure.Message.Should().NotContain("synthetic free-form text");
    }

    [Fact]
    public void FailureSummary_ShouldPhraseKnownSqliteCodesWithoutMessageText()
    {
        SqlTranslationInterceptor.DescribeSqliteErrorCode(8).Should().Be("attempt to write a readonly database");
        SqlTranslationInterceptor.DescribeSqliteErrorCode(14).Should().Be("unable to open database file");
        SqlTranslationInterceptor.DescribeSqliteErrorCode(12345).Should().BeNull();

        var summary = SqlTranslationInterceptor.FormatFailureSummary(new SqliteException("boom synthetic-secret", 8));
        summary.Should().Be("SqliteException (SQLite 8: attempt to write a readonly database)");
        summary.Should().NotContain("synthetic-secret");
    }

    [Fact]
    public void TearDown_ShouldDisposeInnerContextWhenWrapperForgets()
    {
        using var inner = (DataContext)NextormSqliteContextFactory.Create($"Data Source={_dbPath}");
        var innerDisposed = false;
        inner.Disposed += (_, _) => innerDisposed = true;
        var wrapper = new ForgettingWrapper(inner);

        NextormDriverSupport.TearDownContext(wrapper, "static");

        wrapper.WasDisposed.Should().BeTrue("teardown disposes the context object itself");
        innerDisposed.Should().BeTrue("teardown also releases the owned IDataContext the wrapper forgot");
    }

    [Fact]
    public void TearDown_ShouldStillDisposeInnerWhenWrapperDisposeThrows()
    {
        using var inner = (DataContext)NextormSqliteContextFactory.Create($"Data Source={_dbPath}");
        var innerDisposed = false;
        inner.Disposed += (_, _) => innerDisposed = true;
        var wrapper = new ThrowingWrapper(inner);

        var act = () => NextormDriverSupport.TearDownContext(wrapper, "dynamic");
        act.Should().NotThrow("teardown failures are logged structured, never thrown into the host");
        innerDisposed.Should().BeTrue();
    }

    [Fact]
    public void TearDown_ShouldDisposeContextThatIsItsOwnDataContextOnceSafely()
    {
        var context = (DataContext)NextormSqliteContextFactory.Create($"Data Source={_dbPath}");
        var disposedCount = 0;
        context.Disposed += (_, _) => disposedCount++;

        NextormDriverSupport.TearDownContext(context, "dynamic");
        NextormDriverSupport.TearDownContext(context, "dynamic");

        disposedCount.Should().Be(1, "Nextorm disposal is idempotent and teardown must not double-dispose");
    }

    [Fact]
    public void ClearConnectionPools_ShouldRunWithoutThrowing()
    {
        NextormDriverSupport.ClearConnectionPools("dynamic").Should().BeTrue();
    }

    // ExplorerItem is a host type: this test process has no LINQPad runtime
    // unless the host install is present (the csproj copies it to the output
    // only when it exists). The builders are therefore invoked by reflection
    // and their items read property-by-property; when the runtime assembly is
    // unavailable the test skips instead of failing — the in-host GUI run is
    // the primary schema proof for such environments.

    [Fact]
    public void DynamicSchema_ShouldBeQueryableNodesWithSqlNamesAndTypes()
    {
        try
        {
            DynamicSchemaAssertions();
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException)
        {
            Assert.Skip($"LINQPad host runtime assembly is not available to this test process: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void DynamicSchemaAssertions()
    {
        var items = InvokeBuilder("BuildSchemaExplorer", [SqliteSchemaReader.Read(_dbPath)]);

        items.Select(i => GetString(i, "Text")).Should().Equal("authors");
        var authors = items[0];
        GetBool(authors, "IsEnumerable").Should().BeTrue("QueryableObject nodes need IsEnumerable for the host query-snippet menu");
        GetString(authors, "DragText").Should().Be("Authors");
        GetString(authors, "SqlName").Should().Be("authors");
        var children = GetItems(authors, "Children");
        children.Select(c => GetString(c, "SqlName")).Should().Equal("id", "name");
        children.Select(c => GetString(c, "SqlTypeDeclaration")).Should().Equal("INTEGER", "TEXT");
    }

    [Fact]
    public void StaticSchema_ShouldReflectEntityBuildersWithSqlNames()
    {
        try
        {
            StaticSchemaAssertions();
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException)
        {
            Assert.Skip($"LINQPad host runtime assembly is not available to this test process: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void StaticSchemaAssertions()
    {
        var items = InvokeBuilder("BuildStaticSchemaExplorer", [typeof(FakeStaticContext), null, "static"]);

        items.Select(i => GetString(i, "Text")).Should().Equal("Authors", "Books");
        var authors = items[0];
        GetBool(authors, "IsEnumerable").Should().BeTrue();
        GetString(authors, "DragText").Should().Be("Authors");
        GetString(authors, "SqlName").Should().Be("authors");
        var children = GetItems(authors, "Children");
        children.Select(c => GetString(c, "Text")).Should().Equal("Id", "Name");
        children.Select(c => GetString(c, "SqlName")).Should().Equal("id", "name");
        children.Select(c => GetString(c, "SqlTypeDeclaration")).Should().Equal("Int64", "String");
        GetString(items[1], "SqlName").Should().Be("books");
    }

    private static List<object> InvokeBuilder(string methodName, object?[] args)
    {
        try
        {
            return InvokeBuilderCore(methodName, args);
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException
            || (ex is System.Reflection.TargetInvocationException tie && tie.InnerException is FileNotFoundException or FileLoadException))
        {
            // The test host does not probe a bare copy of the host runtime; load
            // the installed LINQPad 9 runtime explicitly where present, then retry
            // once. Absent an install, the FileNotFoundException propagates and
            // the caller skips with the reason recorded.
            const string hostRuntime = @"C:\Program Files\LINQPad9\LINQPad.Runtime.dll";
            if (!File.Exists(hostRuntime))
                throw;
            System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(hostRuntime);
            return InvokeBuilderCore(methodName, args);
        }
    }

    private static List<object> InvokeBuilderCore(string methodName, object?[] args)
    {
        var method = typeof(NextormDriverSupport).GetMethod(methodName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException($"builder method {methodName} not found");
        var result = method.Invoke(null, args);
        return ((System.Collections.IEnumerable)result!).Cast<object>().ToList();
    }

    private static string? GetString(object item, string property)
        => item.GetType().GetProperty(property)?.GetValue(item) as string;

    private static bool GetBool(object item, string property)
        => item.GetType().GetProperty(property)?.GetValue(item) is true;

    private static List<object> GetItems(object item, string property)
    {
        var value = item.GetType().GetProperty(property)?.GetValue(item);
        return ((System.Collections.IEnumerable)value!).Cast<object>().ToList();
    }

    private sealed class ForgettingWrapper(IDataContext inner) : IDisposable
    {
        public IDataContext Db { get; } = inner;

        public bool WasDisposed { get; private set; }

        public void Dispose() => WasDisposed = true;
    }

    private sealed class ThrowingWrapper(IDataContext inner) : IDisposable
    {
        public IDataContext Db { get; } = inner;

        public void Dispose() => throw new InvalidOperationException("synthetic teardown failure");
    }

    private sealed class FakeStaticContext
    {
        public IDataContext? Db { get; set; }

        public EntityBuilder<IAuthorRow> Authors => throw new NotImplementedException();

        public EntityBuilder<IBookRow> Books => throw new NotImplementedException();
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
