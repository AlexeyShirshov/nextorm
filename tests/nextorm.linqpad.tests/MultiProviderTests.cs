using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Reflection;
using System.Xml.Linq;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using NextORM.Core;
using NextORM.LINQPad;
using Xunit;

namespace NextORM.LINQPad.Tests;

/// <summary>
/// Multi-provider extension proof (offline parts mirror <see cref="Step5PostgresTests"/>):
/// provider-aware configuration parsing/round-trip for SQL Server, MySQL, MariaDB and
/// ClickHouse, generated-source factory choice and CLR type mapping per provider, structured
/// failure summaries that never echo exception text, and connection-factory parity. The live
/// parts are env-gated (<c>NEXTORM_SQLSERVER_CONNECTION</c>, <c>NEXTORM_MYSQL_CONNECTION</c>,
/// <c>NEXTORM_MARIADB_CONNECTION</c>, <c>NEXTORM_CLICKHOUSE_CONNECTION</c>): when set they read
/// the seeded authors/books fixture back through both the compiled dynamic context (schema
/// reader → generated source → live query) and the static factory path, and never write.
/// Synthetic credentials only in the offline cases.
/// </summary>
public sealed class MultiProviderTests
{
    private const string SqlServerConnectionString =
        "Server=127.0.0.1,1433;Database=nextormtest;User Id=synthetic-user;Password=synthetic-pass;TrustServerCertificate=True;Encrypt=False";
    private const string MySqlConnectionString =
        "Server=127.0.0.1;Port=3306;Database=nextormtest;User ID=synthetic-user;Password=synthetic-pass";
    private const string ClickHouseConnectionString =
        "Host=127.0.0.1;Port=8123;Database=nextormtest;Username=synthetic-user;Password=synthetic-pass";

    [Fact]
    public void ForSqlServer_ShouldParseDatabaseAndPreserveOptions()
    {
        var config = NextormConnectionConfig.ForSqlServer(SqlServerConnectionString);

        config.Provider.Should().Be("sqlserver");
        config.IsSqlServer.Should().BeTrue();
        config.DatabaseFile.Should().Be("nextormtest");
        config.Schema.Should().Be("dbo");

        var builder = new SqlConnectionStringBuilder(config.ConnectionString);
        builder.InitialCatalog.Should().Be("nextormtest");
        builder.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public void ForMySqlAndMariaDb_ShouldParseAsDistinctProviders()
    {
        var mysql = NextormConnectionConfig.ForMySql(MySqlConnectionString);
        var mariadb = NextormConnectionConfig.ForMariaDb(MySqlConnectionString);

        mysql.Provider.Should().Be("mysql");
        mysql.IsMySql.Should().BeTrue();
        mysql.IsMySqlFamily.Should().BeTrue();
        mysql.DatabaseFile.Should().Be("nextormtest");
        mysql.Schema.Should().Be("nextormtest", "the MySQL catalog scope is the named database");

        mariadb.Provider.Should().Be("mariadb");
        mariadb.IsMariaDb.Should().BeTrue();
        mariadb.IsMySqlFamily.Should().BeTrue();
        mariadb.DatabaseFile.Should().Be("nextormtest");

        new MySqlConnectionStringBuilder(mysql.ConnectionString).Database.Should().Be("nextormtest");
    }

    [Fact]
    public void ForClickHouse_ShouldParseDatabaseAndPreserveOptions()
    {
        var config = NextormConnectionConfig.ForClickHouse(ClickHouseConnectionString);

        config.Provider.Should().Be("clickhouse");
        config.IsClickHouse.Should().BeTrue();
        config.DatabaseFile.Should().Be("nextormtest");
        config.Schema.Should().Be("nextormtest", "the ClickHouse catalog scope is the named database");
        var builder = new ClickHouseConnectionStringBuilder(config.ConnectionString);
        builder.Database.Should().Be("nextormtest");
        builder.Username.Should().Be("synthetic-user", "ClickHouse.Driver consumes Username=; the historical Usename misspelling binds nothing");
    }

    [Fact]
    public void ForClickHouse_ShouldRejectIgnoredUsenameSpelling()
    {
        var act = () => NextormConnectionConfig.ForClickHouse(
            "Host=127.0.0.1;Port=8123;Database=nextormtest;Usename=synthetic-user;Password=synthetic-pass");

        act.Should().Throw<ArgumentException>().WithMessage("*unsupported ClickHouse connection string option: 'usename'*");
    }

    [Fact]
    public void TryParse_NewProviders_ShouldRoundTripThroughDriverData()
    {
        var cases = new (NextormConnectionConfig Config, string Provider, string Database)[]
        {
            (NextormConnectionConfig.ForSqlServer(SqlServerConnectionString, "app", true), "sqlserver", "nextormtest"),
            (NextormConnectionConfig.ForMySql(MySqlConnectionString, showParameterValues: true), "mysql", "nextormtest"),
            (NextormConnectionConfig.ForMariaDb(MySqlConnectionString, showParameterValues: true), "mariadb", "nextormtest"),
            (NextormConnectionConfig.ForClickHouse(ClickHouseConnectionString, showParameterValues: true), "clickhouse", "nextormtest"),
        };

        foreach (var (config, provider, database) in cases)
        {
            var driverData = new XElement("DriverData");
            config.WriteTo(driverData);

            var roundTripped = NextormConnectionConfig.TryParse(driverData, null, null);

            roundTripped.Should().NotBeNull();
            roundTripped!.Provider.Should().Be(provider);
            roundTripped.DatabaseFile.Should().Be(database);
            roundTripped.ShowParameterValues.Should().BeTrue();
            roundTripped.ConnectionString.Should().Be(config.ConnectionString);
        }

        var sqlServerRoundTrip = NextormConnectionConfig.TryParse(
            DriverDataOf(NextormConnectionConfig.ForSqlServer(SqlServerConnectionString, "app", false)), null, null);
        sqlServerRoundTrip!.Schema.Should().Be("app");
    }

    [Fact]
    public void TryParse_MssqlAlias_ShouldResolveToSqlServer()
    {
        var config = NextormConnectionConfig.TryParse(
            new XElement("DriverData",
                new XElement("Provider", "mssql"),
                new XElement("ConnectionString", SqlServerConnectionString)),
            null, null);

        config.Should().NotBeNull();
        config!.Provider.Should().Be("sqlserver");
    }

    [Fact]
    public void TryParse_NewProviderWithoutConnectionString_ShouldRequireFullConnectionString()
    {
        foreach (var (provider, displayName) in new[]
        {
            ("sqlserver", "SQL Server"), ("mysql", "MySQL"), ("mariadb", "MariaDB"), ("clickhouse", "ClickHouse"),
        })
        {
            var act = () => NextormConnectionConfig.TryParse(
                new XElement("DriverData",
                    new XElement("Provider", provider),
                    new XElement("DatabaseFile", "nextormtest")),
                null, null);

            act.Should().Throw<ArgumentException>().WithMessage("*requires a connection string*");
            NextormDriverSupport.FormatConfigurationError(Record.Exception(act)!)
                .Should().Contain($"{displayName} requires a full connection string");
        }
    }

    [Fact]
    public void NewProvider_InvalidOption_ShouldNameKeywordWithoutEchoingValue()
    {
        const string secret = "synthetic-secret-value-999";
        var acts = new Func<NextormConnectionConfig>[]
        {
            () => NextormConnectionConfig.ForSqlServer($"Server=127.0.0.1;Database=nextormtest;BogusOption={secret}"),
            () => NextormConnectionConfig.ForMySql($"Server=127.0.0.1;Database=nextormtest;BogusOption={secret}"),
            () => NextormConnectionConfig.ForMariaDb($"Server=127.0.0.1;Database=nextormtest;BogusOption={secret}"),
            () => NextormConnectionConfig.ForClickHouse($"Host=127.0.0.1;Database=nextormtest;BogusOption={secret}"),
        };

        foreach (var act in acts)
        {
            var summary = NextormDriverSupport.FormatConfigurationError(Record.Exception(act)!);
            summary.Should().Contain("unsupported option");
            summary.Should().NotContain(secret, "configuration wording echoes keyword names only, never values");
        }
    }

    [Fact]
    public void Generator_NewProviders_ShouldEmitMatchingFactoryAndMapTypes()
    {
        var tables = new[]
        {
            new SqliteTableModel("things",
            [
                new SqliteColumnModel("id", "bigint", NotNull: true, PrimaryKeyOrdinal: 1),
                new SqliteColumnModel("name", "nvarchar", NotNull: true, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("active", "bit", NotNull: true, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("payload", "varbinary(max)", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("score", "decimal", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("created_at", "datetime2", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("uid", "uniqueidentifier", NotNull: false, PrimaryKeyOrdinal: 0),
            ]),
        };

        var expectedFactories = new Dictionary<string, string>
        {
            ["sqlserver"] = "NextormSqlServerContextFactory.Create(connectionString)",
            ["mysql"] = "NextormMySqlContextFactory.Create(connectionString)",
            ["mariadb"] = "NextormMariaDbContextFactory.Create(connectionString)",
            ["clickhouse"] = "NextormClickHouseContextFactory.Create(connectionString)",
        };
        foreach (var (provider, factoryCall) in expectedFactories)
        {
            var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic", provider);
            source.Should().Contain(factoryCall);
            source.Should().NotContain("NextormSqliteContextFactory.Create");
            source.Should().NotContain("NextormPostgresContextFactory.Create");
            DynamicContextSourceGenerator.FactoryNameFor(provider).Should().Be(factoryCall.Split('.')[0]);
        }

        var sqlServerSource = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic", "sqlserver");
        sqlServerSource.Should().Contain("long Id { get; set; }");
        sqlServerSource.Should().Contain("string Name { get; set; }");
        sqlServerSource.Should().Contain("bool Active { get; set; }");
        sqlServerSource.Should().Contain("byte[]? Payload { get; set; }");
        sqlServerSource.Should().Contain("decimal? Score { get; set; }");
        sqlServerSource.Should().Contain("DateTime? CreatedAt { get; set; }");
        sqlServerSource.Should().Contain("Guid? Uid { get; set; }");

        var clickHouseTables = new[]
        {
            new SqliteTableModel("things",
            [
                new SqliteColumnModel("id", "UInt64", NotNull: true, PrimaryKeyOrdinal: 1),
                new SqliteColumnModel("name", "String", NotNull: true, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("note", "Nullable(String)", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("flag", "Bool", NotNull: true, PrimaryKeyOrdinal: 0),
            ]),
        };
        var clickHouseSource = DynamicContextSourceGenerator.Generate(clickHouseTables, "NextormDynamic", "clickhouse");
        clickHouseSource.Should().Contain("ulong Id { get; set; }", "ClickHouse UInt64 materializes as UInt64, not Int64");
        clickHouseSource.Should().Contain("string? Note { get; set; }");
        clickHouseSource.Should().Contain("bool Flag { get; set; }");

        var act = () => DynamicContextSourceGenerator.FactoryNameFor("valkey");
        act.Should().Throw<ArgumentException>().WithMessage("*valkey*not supported*");
    }

    [Fact]
    public void FailureSummary_NewProviders_ShouldPhraseKnownCodesWithoutMessageText()
    {
        SqlTranslationInterceptor.DescribeSqlServerError(18456).Should().Be("login failed");
        SqlTranslationInterceptor.DescribeSqlServerError(208).Should().Be("invalid object name");
        SqlTranslationInterceptor.DescribeSqlServerError(9999).Should().BeNull();
        SqlTranslationInterceptor.DescribeMySqlError(1045).Should().Be("access denied");
        SqlTranslationInterceptor.DescribeMySqlError(1146).Should().Be("table does not exist");
        SqlTranslationInterceptor.DescribeMySqlError(9999).Should().BeNull();

        const string secret = "synthetic-secret-marker-xyz";
        // MySqlException's coded constructor is not public, so the coded-summary shape is
        // pinned through DescribeMySqlError above; here the no-leak host boundary is pinned
        // with a marker-carrying exception of the driver's own.
        var mySqlFailure = new InvalidOperationException($"boom {secret}");
        var summary = SqlTranslationInterceptor.FormatFailureSummary(mySqlFailure);
        summary.Should().Be("InvalidOperationException");
        summary.Should().NotContain(secret);

        var config = NextormConnectionConfig.ForMySql("Server=127.0.0.1;Database=nextormtest;User ID=u;Password=p");
        var failure = NextormDriverSupport.ConnectionFailure("dynamic", config, mySqlFailure);
        failure.InnerException.Should().BeNull("the original exception never crosses the host boundary");
        failure.Message.Should().Contain("connection failed");
        failure.Message.Should().Contain("MySQL database 'nextormtest'");
        failure.Message.Should().NotContain(secret);
        failure.Message.Should().NotContain("Password=p");
    }

    [Fact]
    public void TestConnection_UnreachableNewProviders_ShouldFailStructuredWithoutCredentials()
    {
        var sqlServer = NextormDriverSupport.TestConnection(NextormConnectionConfig.ForSqlServer(
            "Server=127.0.0.1,1;Database=nextormtest;User Id=synthetic-user;Password=synthetic-pass;Connection Timeout=3;TrustServerCertificate=True"));
        sqlServer.Succeeded.Should().BeFalse();
        sqlServer.Summary.Should().NotContain("synthetic-pass");
        sqlServer.Summary.Should().NotContain("synthetic-user");

        var mysql = NextormDriverSupport.TestConnection(NextormConnectionConfig.ForMySql(
            "Server=127.0.0.1;Port=1;Database=nextormtest;User ID=synthetic-user;Password=synthetic-pass;Connection Timeout=3"));
        mysql.Succeeded.Should().BeFalse();
        mysql.Summary.Should().NotContain("synthetic-pass");
    }

    [Fact]
    public void SupportSurface_ShouldCreateProviderConnectionsAndListAssembliesAndNamespaces()
    {
        NextormDriverSupport.CreateConnection(NextormConnectionConfig.ForSqlServer(SqlServerConnectionString))
            .Should().BeOfType<SqlConnection>();
        NextormDriverSupport.CreateConnection(NextormConnectionConfig.ForMySql(MySqlConnectionString))
            .Should().BeOfType<MySqlConnection>();
        NextormDriverSupport.CreateConnection(NextormConnectionConfig.ForMariaDb(MySqlConnectionString))
            .Should().BeOfType<MySqlConnection>();
        NextormDriverSupport.CreateConnection(NextormConnectionConfig.ForClickHouse(ClickHouseConnectionString))
            .Should().BeOfType<ClickHouseConnection>();

        var assemblies = NextormDriverSupport.AssembliesToAdd().ToList();
        assemblies.Should().Contain(
            ["nextorm.sqlserver.dll", "Microsoft.Data.SqlClient.dll", "nextorm.mysql.dll", "MySqlConnector.dll",
             "nextorm.mariadb.dll", "nextorm.clickhouse.dll", "ClickHouse.Driver.dll", "ClickHouse.Driver.Common.dll"]);
        NextormDriverSupport.NamespacesToAdd().Should().Contain(
            ["NextORM.SqlServer", "NextORM.MySql", "NextORM.MariaDb", "NextORM.ClickHouse"]);

        NextormDriverSupport.IsProviderConnectionException(new Npgsql.PostgresException("boom", "ERROR", "ERROR", "08006")).Should().BeTrue();
        NextormDriverSupport.IsProviderConnectionException(new InvalidOperationException("boom")).Should().BeFalse();
    }

    [Fact]
    public async Task LivePostgres_WhenConfigured_ShouldReadSchemaAndQueryBothModes()
    {
        var connectionString = RequireLive("NEXTORM_POSTGRES_CONNECTION");
        var config = NextormConnectionConfig.ForPostgres(connectionString);
        var tables = PostgresSchemaReader.Read(connectionString, config.Schema);
        AssertAuthorBookShape(tables, expectForeignKey: true);
        await LiveDynamicQueryAsync(connectionString, "postgres", tables);
        await LiveStaticQueryAsync(NextormPostgresContextFactory.Create(connectionString));
    }

    [Fact]
    public async Task LiveSqlServer_WhenConfigured_ShouldReadSchemaAndQueryBothModes()
    {
        var connectionString = RequireLive("NEXTORM_SQLSERVER_CONNECTION");
        var config = NextormConnectionConfig.ForSqlServer(connectionString);
        var tables = SqlServerSchemaReader.Read(connectionString, config.Schema);
        AssertAuthorBookShape(tables, expectForeignKey: true);
        await LiveDynamicQueryAsync(connectionString, "sqlserver", tables);
        await LiveStaticQueryAsync(NextormSqlServerContextFactory.Create(connectionString));
    }

    [Fact]
    public async Task LiveMySql_WhenConfigured_ShouldReadSchemaAndQueryBothModes()
    {
        var connectionString = RequireLive("NEXTORM_MYSQL_CONNECTION");
        var tables = MySqlSchemaReader.Read(connectionString);
        AssertAuthorBookShape(tables, expectForeignKey: true);
        await LiveDynamicQueryAsync(connectionString, "mysql", tables);
        await LiveStaticQueryAsync(NextormMySqlContextFactory.Create(connectionString));
    }

    [Fact]
    public async Task LiveMariaDb_WhenConfigured_ShouldReadSchemaAndQueryBothModes()
    {
        var connectionString = RequireLive("NEXTORM_MARIADB_CONNECTION");
        var tables = MySqlSchemaReader.Read(connectionString);
        AssertAuthorBookShape(tables, expectForeignKey: true);
        await LiveDynamicQueryAsync(connectionString, "mariadb", tables);
        await LiveStaticQueryAsync(NextormMariaDbContextFactory.Create(connectionString));
    }

    [Fact]
    public async Task LiveClickHouse_WhenConfigured_ShouldReadSchemaAndQueryBothModes()
    {
        var connectionString = RequireLive("NEXTORM_CLICKHOUSE_CONNECTION");
        var tables = ClickHouseSchemaReader.Read(connectionString);
        AssertAuthorBookShape(tables, expectForeignKey: false);
        await LiveDynamicQueryAsync(connectionString, "clickhouse", tables);
        await LiveClickHouseStaticQueryAsync(NextormClickHouseContextFactory.Create(connectionString));
    }

    private static XElement DriverDataOf(NextormConnectionConfig config)
    {
        var driverData = new XElement("DriverData");
        config.WriteTo(driverData);
        return driverData;
    }

    private static string RequireLive(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
            Assert.Skip($"{variable} is not set; live proof is not run.");
        return value!;
    }

    private static void AssertAuthorBookShape(IReadOnlyList<SqliteTableModel> tables, bool expectForeignKey)
    {
        tables.Select(t => t.Name).Should().Equal("authors", "books");
        var books = tables.Single(t => t.Name == "books");
        books.Columns.Single(c => c.Name == "id").PrimaryKeyOrdinal.Should().Be(1);
        if (expectForeignKey)
        {
            books.ForeignKeys.Should().ContainSingle(fk =>
                fk.FromColumn == "author_id" && fk.ToTable == "authors" && fk.ToColumn == "id");
        }
        else
        {
            books.ForeignKeys.Should().BeEmpty("ClickHouse declares no foreign-key catalog");
        }
    }

    /// <summary>Compiles the generated dynamic context for the provider, instantiates it with
    /// the live connection string and enumerates its Authors property (the dynamic query path).</summary>
    private static async Task LiveDynamicQueryAsync(string connectionString, string provider, IReadOnlyList<SqliteTableModel> tables)
    {
        var source = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic", provider);
        var references = new List<Microsoft.CodeAnalysis.MetadataReference>();
        var trusted = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty;
        foreach (var path in trusted.Split(Path.PathSeparator))
            references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(IDataContext).Assembly.Location));
        var (contextAssembly, factoryAssembly, adoAssembly) = provider switch
        {
            "postgres" => (typeof(NextORM.Postgres.PostgresDataContext).Assembly.Location,
                typeof(NextormPostgresContextFactory).Assembly.Location, typeof(Npgsql.NpgsqlConnection).Assembly.Location),
            "sqlserver" => (typeof(NextORM.SqlServer.SqlServerDataContext).Assembly.Location,
                typeof(NextormSqlServerContextFactory).Assembly.Location, typeof(SqlConnection).Assembly.Location),
            "mysql" => (typeof(NextORM.MySql.MySqlDataContext).Assembly.Location,
                typeof(NextormMySqlContextFactory).Assembly.Location, typeof(MySqlConnection).Assembly.Location),
            "mariadb" => (typeof(NextORM.MariaDb.MariaDbDataContext).Assembly.Location,
                typeof(NextormMariaDbContextFactory).Assembly.Location, typeof(MySqlConnection).Assembly.Location),
            "clickhouse" => (typeof(NextORM.ClickHouse.ClickHouseDataContext).Assembly.Location,
                typeof(NextormClickHouseContextFactory).Assembly.Location, typeof(ClickHouseConnection).Assembly.Location),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(contextAssembly));
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(factoryAssembly));
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(adoAssembly));

        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken);
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            $"NextormDynamic{provider}Live{Guid.NewGuid():N}",
            [tree],
            references,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        compilation = RunNextormGenerators(compilation);
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emit.Success.Should().BeTrue(
            $"generated source should compile: {string.Join("; ", emit.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.GetMessage()))}");

        var assembly = Assembly.Load(stream.ToArray());
        var contextType = assembly.GetType("NextormDynamic.NextormDynamicContext");
        contextType.Should().NotBeNull();
        var constructor = contextType!.GetConstructor([typeof(string)]);
        constructor.Should().NotBeNull();
        using var context = (IDisposable)constructor!.Invoke([connectionString])!;
        var authors = contextType.GetProperty("Authors");
        authors.Should().NotBeNull();
        var authorInterface = assembly.GetType("NextormDynamic.IAuthor");
        authorInterface.Should().NotBeNull();
        var builder = authors!.GetValue(context)!;
        // EntityBuilder<T> does not implement IEnumerable<T>; its materialization entry point
        // is the ToListAsync extension in NextORM.Core, invoked here by reflection over the
        // runtime-generated IAuthor type.
        var toListAsync = typeof(EntityBuilderExtensions).GetMethods()
            .First(m => m.Name == "ToListAsync"
                && m.IsGenericMethodDefinition
                && m.GetParameters().Length >= 2
                && m.GetParameters()[1].ParameterType == typeof(System.Threading.CancellationToken));
        var task = (Task)toListAsync.MakeGenericMethod(authorInterface!)
            .Invoke(null, [builder, TestContext.Current.CancellationToken, Array.Empty<object>()])!;
        await task.ConfigureAwait(true);
        var rows = (IList)task.GetType().GetProperty("Result")!.GetValue(task)!;
        var names = new List<string>();
        foreach (var row in rows)
            names.Add((string)authorInterface!.GetProperty("Name")!.GetValue(row)!);
        names.Should().BeEquivalentTo(["Ada", "Alan", "Grace"]);
        await Task.CompletedTask;
    }

    /// <summary>Runs the Nextorm source generators over the runtime compilation — the same step
    /// the LINQPad host's compilation pipeline performs for driver-generated contexts, and the
    /// step that registers generated implementations for the interface entities (without it
    /// materialization fails with "No generated implementation was registered"). Generator
    /// types are internal to the generator assembly, so they are instantiated by reflection
    /// (the test project references that assembly at runtime for exactly this).</summary>
    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation RunNextormGenerators(
        Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation)
    {
        var generatorAssemblyPath = Path.Combine(AppContext.BaseDirectory, "nextorm.core.sourcegenerator.dll");
        var generatorAssembly = Assembly.LoadFrom(generatorAssemblyPath);
        var incrementalGenerator = typeof(Microsoft.CodeAnalysis.IIncrementalGenerator);
        var generators = generatorAssembly.GetTypes()
            .Where(t => !t.IsAbstract
                && incrementalGenerator.IsAssignableFrom(t)
                && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (Microsoft.CodeAnalysis.IIncrementalGenerator)Activator.CreateInstance(t)!)
            .ToArray();
        generators.Should().NotBeEmpty("the Nextorm generator assembly ships incremental generators");

        Microsoft.CodeAnalysis.GeneratorDriver? driver = null;
        foreach (var candidate in typeof(Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == "Create" && m.GetParameters().Length >= 1))
        {
            var parameterType = candidate.GetParameters()[0].ParameterType;
            object? argument = null;
            if (parameterType == typeof(Microsoft.CodeAnalysis.IIncrementalGenerator[]))
                argument = generators;
            else if (parameterType == typeof(IEnumerable<Microsoft.CodeAnalysis.IIncrementalGenerator>))
                argument = generators;
            else if (parameterType.IsGenericType && parameterType.GetGenericTypeDefinition() == typeof(System.Collections.Immutable.ImmutableArray<>))
            {
                var create = typeof(System.Collections.Immutable.ImmutableArray)
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .First(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1)
                    .MakeGenericMethod(incrementalGenerator);
                argument = create.Invoke(null, [generators]);
            }

            if (argument is null)
                continue;
            try
            {
                driver = (Microsoft.CodeAnalysis.GeneratorDriver)candidate.Invoke(null, [argument])!;
                break;
            }
            catch (TargetInvocationException)
            {
                // Try the next Create overload shape.
            }
        }

        driver.Should().NotBeNull("a CSharpGeneratorDriver factory accepting incremental generators exists in this Roslyn version");
        var runResult = driver!.RunGenerators(compilation).GetRunResult();
        runResult.GeneratedTrees.Should().NotBeEmpty("the interface-entity generator emits registration code for the dynamic interfaces");
        var generatorErrors = runResult.Diagnostics
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .Select(d => d.GetMessage())
            .ToList();
        generatorErrors.Should().BeEmpty("the Nextorm generators run cleanly over the dynamic source: {0}", string.Join("; ", generatorErrors));
        return compilation.AddSyntaxTrees(runResult.GeneratedTrees);
    }

    /// <summary>The static path: a user context built on the provider factory runs the typed
    /// filter/projection/join against the live database.</summary>
    private static async Task LiveStaticQueryAsync(IDataContext db)
    {
        using var owned = db;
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

    /// <summary>The ClickHouse static path: UInt64 columns materialize into ulong-typed
    /// properties (a long property fails the driver's UInt64 cast), so the ClickHouse
    /// static context uses its own unsigned interfaces.</summary>
    private static async Task LiveClickHouseStaticQueryAsync(IDataContext db)
    {
        using var owned = db;
        var filtered = await db.From<IAuthorRowClickHouse>()
            .Where(a => a.Id > 1)
            .OrderBy(a => a.Id)
            .Select(a => new { a.Id, a.Name })
            .ToListAsync(TestContext.Current.CancellationToken);
        filtered.Select(r => r.Name).Should().Equal("Alan", "Grace");

        var joined = await db.From<IBookRowClickHouse>()
            .Join(db.From<IAuthorRowClickHouse>(), (b, a) => b.AuthorId == a.Id)
            .OrderBy(p => p.Item1.Id)
            .Select(p => new { Title = p.Item1.Title, Author = p.Item2.Name })
            .ToListAsync(TestContext.Current.CancellationToken);
        joined.Select(r => r.Title).Should().Equal("Notes", "Sketch", "Machines", "Compilers");
    }

    [SqlTable("authors")]
    private interface IAuthorRowClickHouse
    {
        [Key]
        [Column("id")]
        ulong Id { get; set; }

        [Column("name")]
        string Name { get; set; }
    }

    [SqlTable("books")]
    private interface IBookRowClickHouse
    {
        [Key]
        [Column("id")]
        ulong Id { get; set; }

        [Column("title")]
        string Title { get; set; }

        [Column("author_id")]
        ulong AuthorId { get; set; }

        [Column("year")]
        ulong? Year { get; set; }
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
