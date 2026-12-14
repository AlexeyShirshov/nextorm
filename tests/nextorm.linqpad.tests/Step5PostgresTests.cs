using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using NextORM.Core;
using NextORM.LINQPad;
using Npgsql;

namespace NextORM.LINQPad.Tests;

/// <summary>
/// Step 5 PostgreSQL support proof (offline parts): provider-aware configuration
/// parsing/round-trip, PostgreSQL schema-reading model shape via the live factory
/// when <c>NEXTORM_POSTGRES_CONNECTION</c> is set, generated-source factory choice and
/// PostgreSQL CLR type mapping, and structured PostgreSQL failure summaries that never
/// echo exception text. Synthetic credentials only in the offline cases; the live case
/// reads the seeded authors/books fixture and never writes.
/// </summary>
public sealed class Step5PostgresTests
{
    private const string PgConnectionString =
        "Host=127.0.0.1;Port=5432;Database=nextormtest;Username=synthetic-user;Password=synthetic-pass;Pooling=false";

    [Fact]
    public void ForPostgres_ShouldParseDatabaseAndPreserveOptions()
    {
        var config = NextormConnectionConfig.ForPostgres(PgConnectionString);

        config.Provider.Should().Be("postgres");
        config.IsPostgres.Should().BeTrue();
        config.DatabaseFile.Should().Be("nextormtest");
        config.PostgresSchema.Should().Be("public");

        var builder = new NpgsqlConnectionStringBuilder(config.ConnectionString);
        builder.Database.Should().Be("nextormtest");
        builder.Host.Should().Be("127.0.0.1");
        builder.Port.Should().Be(5432);
        builder.Pooling.Should().BeFalse("every configured option is preserved, never silently discarded");
    }

    [Fact]
    public void TryParse_PostgresDriverData_ShouldRoundTripProviderDatabaseSchemaAndOptIn()
    {
        var config = NextormConnectionConfig.ForPostgres(PgConnectionString, schema: "app", showParameterValues: true);
        var driverData = new XElement("DriverData");
        config.WriteTo(driverData);

        var roundTripped = NextormConnectionConfig.TryParse(driverData, null, null);

        roundTripped.Should().NotBeNull();
        roundTripped!.Provider.Should().Be("postgres");
        roundTripped.DatabaseFile.Should().Be("nextormtest");
        roundTripped.PostgresSchema.Should().Be("app");
        roundTripped.ShowParameterValues.Should().BeTrue();
    }

    [Fact]
    public void TryParse_PostgresWithoutConnectionString_ShouldRequireFullConnectionString()
    {
        var act = () => NextormConnectionConfig.TryParse(
            new XElement("DriverData",
                new XElement("Provider", "postgres"),
                new XElement("DatabaseFile", "nextormtest")),
            null, null);

        act.Should().Throw<ArgumentException>().WithMessage("*requires a connection string*");
        var summary = NextormDriverSupport.FormatConfigurationError(
            Record.Exception(act)!);
        summary.Should().Contain("PostgreSQL requires a full connection string");
    }

    [Fact]
    public void ForPostgres_InvalidOption_ShouldNameKeywordWithoutEchoingValue()
    {
        const string secret = "synthetic-secret-value-999";
        var act = () => NextormConnectionConfig.ForPostgres(
            $"Host=127.0.0.1;Database=nextormtest;BogusOption={secret}");

        var summary = NextormDriverSupport.FormatConfigurationError(Record.Exception(act)!);
        summary.Should().Contain("unsupported option");
        summary.Should().NotContain(secret, "configuration wording echoes keyword names only, never values");
    }

    [Fact]
    public void Generator_Postgres_ShouldEmitPostgresFactoryAndMapPostgresTypes()
    {
        var tables = new[]
        {
            new SqliteTableModel("things",
            [
                new SqliteColumnModel("id", "integer", NotNull: true, PrimaryKeyOrdinal: 1),
                new SqliteColumnModel("name", "text", NotNull: true, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("payload", "bytea", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("created_at", "timestamp without time zone", NotNull: false, PrimaryKeyOrdinal: 0),
                new SqliteColumnModel("uid", "uuid", NotNull: false, PrimaryKeyOrdinal: 0),
            ]),
        };

        var pgSource = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic", postgres: true);
        pgSource.Should().Contain("NextormPostgresContextFactory.Create(connectionString)");
        pgSource.Should().NotContain("NextormSqliteContextFactory.Create");
        pgSource.Should().Contain("long Id { get; set; }");
        pgSource.Should().Contain("string Name { get; set; }");
        pgSource.Should().Contain("byte[]? Payload { get; set; }");
        pgSource.Should().Contain("DateTime? CreatedAt { get; set; }");
        pgSource.Should().Contain("Guid? Uid { get; set; }");

        var sqliteSource = DynamicContextSourceGenerator.Generate(tables, "NextormDynamic");
        sqliteSource.Should().Contain("NextormSqliteContextFactory.Create(connectionString)");
    }

    [Fact]
    public void FailureSummary_Postgres_ShouldPhraseKnownSqlStatesWithoutMessageText()
    {
        SqlTranslationInterceptor.DescribePostgresSqlState("28P01").Should().Be("invalid password");
        SqlTranslationInterceptor.DescribePostgresSqlState("3D000").Should().Be("database does not exist");
        SqlTranslationInterceptor.DescribePostgresSqlState("XX000").Should().BeNull();

        var known = SqlTranslationInterceptor.FormatFailureSummary(
            new PostgresException("boom synthetic-secret", "ERROR", "ERROR", "28P01"));
        known.Should().Be("PostgresException (Postgres 28P01: invalid password)");
        known.Should().NotContain("synthetic-secret");

        var unknown = SqlTranslationInterceptor.FormatFailureSummary(
            new PostgresException("boom synthetic-secret", "ERROR", "ERROR", "XX000"));
        unknown.Should().Be("PostgresException (Postgres XX000)");
        unknown.Should().NotContain("synthetic-secret");
    }

    [Fact]
    public void ConnectionFailure_Postgres_ShouldNamePhaseAndCauseWithoutExceptionText()
    {
        var failure = NextormDriverSupport.ConnectionFailure(
            "dynamic",
            NextormConnectionConfig.ForPostgres(PgConnectionString),
            new PostgresException("synthetic free-form text that must not leak", "ERROR", "ERROR", "3D000"));

        failure.Message.Should().Contain("connection failed");
        failure.Message.Should().Contain("PostgreSQL database 'nextormtest'");
        failure.Message.Should().Contain("database does not exist");
        failure.Message.Should().NotContain("synthetic free-form text");
        failure.Message.Should().NotContain("synthetic-pass");
    }

    [Fact]
    public void TestConnection_PostgresUnreachable_ShouldFailStructuredWithoutCredentials()
    {
        var config = NextormConnectionConfig.ForPostgres(
            "Host=127.0.0.1;Port=1;Database=nextormtest;Username=synthetic-user;Password=synthetic-pass;Timeout=3");

        var result = NextormDriverSupport.TestConnection(config);

        result.Succeeded.Should().BeFalse();
        result.Summary.Should().NotContain("synthetic-pass");
        result.Summary.Should().NotContain("synthetic-user");
    }

    [Fact]
    public void Interceptor_PostgresFailure_ShouldKeepMarkerOutOfDefaultTabAndPersistentLogButAllowOptInTab()
    {
        const string marker = "synthetic-secret-marker-xyz";
        var failure = new PostgresException($"boom {marker}", "ERROR", "ERROR", "22012");

        string[] RunTab(bool showParameterValues, List<string> persistentLog)
        {
            using var tab = new StringWriter();
            var interceptor = new SqlTranslationInterceptor(tab, persistentLog.Add, showParameterValues);
            using var command = new NpgsqlCommand($"select id from authors where name = '{marker}' and 10 / (id - 1) > 0");
            command.Parameters.AddWithValue("p1", marker);
            var eventData = new CommandEventData(null!, command.CommandText);
            // n=3/3: CommandFailed throws the sanitized host-facing error after writing sinks.
            var thrown = Record.Exception(() => interceptor.CommandFailed(eventData, command, failure));
            thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().NotContain(marker);
            thrown.InnerException.Should().BeNull();
            return [tab.ToString(), .. persistentLog];
        }

        var defaultLog = new List<string>();
        var defaultLines = RunTab(showParameterValues: false, defaultLog);
        var defaultJoined = string.Join("\n", defaultLines);
        defaultJoined.Should().NotContain(marker, "the marker stays out of the default SQL tab and the persistent log");
        defaultJoined.Should().Contain("FAILED: PostgresException (Postgres 22012: division by zero)");

        var optInLog = new List<string>();
        var optInLines = RunTab(showParameterValues: true, optInLog);
        var optInTab = optInLines[0];
        var optInPersistent = string.Join("\n", optInLines.Skip(1));
        optInTab.Should().Contain(marker, "raw values/messages are allowed in the SQL tab only under the explicit opt-in");
        optInPersistent.Should().NotContain(marker, "the persistent log stays sanitized even under opt-in");
    }

    [Fact]
    public void HostBoundary_PostgresFailures_ShouldHandOnlySanitizedExceptionsInBothSettings()
    {
        // Closes the security-review boundary gap: for PostgreSQL server failures
        // (3D000 / 28P01 / 22012) and a non-server NpgsqlException, the host-facing
        // connection error must carry no original exception (in either the default
        // or the opt-in setting) and only the structured allowlisted cause; raw
        // failure text may appear solely in the opt-in SQL tab, never in the
        // persistent log. All markers synthetic.
        const string secret = "synthetic-secret-marker-xyz";
        var config = NextormConnectionConfig.ForPostgres(PgConnectionString);
        Exception[] failures =
        [
            new PostgresException($"boom {secret}", "ERROR", "ERROR", "3D000"),
            new PostgresException($"boom {secret}", "ERROR", "ERROR", "28P01"),
            new PostgresException($"boom {secret}", "ERROR", "ERROR", "22012"),
            new NpgsqlException($"boom {secret}"),
        ];

        foreach (var failure in failures)
        {
            var summary = SqlTranslationInterceptor.FormatFailureSummary(failure);
            summary.Should().NotContain(secret, "the structured summary never embeds free-form exception text");

            foreach (var mode in new[] { "dynamic", "static" })
            {
                var hostError = NextormDriverSupport.ConnectionFailure(mode, config, failure);
                hostError.InnerException.Should().BeNull(
                    "the original exception is never attached to the host-facing error, in either setting");
                hostError.Message.Should().Contain("connection failed");
                hostError.Message.Should().Contain(summary);
                hostError.Message.Should().NotContain(secret);

                var direct = NextormDriverSupport.HostFacingConnectionError($"Nextorm ({mode}): connection failed — {summary}");
                direct.InnerException.Should().BeNull();
            }

            // Query-failure sinks: default tab structured, opt-in tab raw, persistent log sanitized.
            foreach (var showParameterValues in new[] { false, true })
            {
                using var tab = new StringWriter();
                var persistentLog = new List<string>();
                var interceptor = new SqlTranslationInterceptor(tab, persistentLog.Add, showParameterValues);
                using var command = new NpgsqlCommand($"select id from authors where name = '{secret}'");
                var eventData = new CommandEventData(null!, command.CommandText);
                // n=3/3: the query path now also throws only the sanitized error.
                var queryThrown = Record.Exception(() => interceptor.CommandFailed(eventData, command, failure));
                queryThrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain(summary);
                queryThrown.Message.Should().NotContain(secret);
                queryThrown.InnerException.Should().BeNull("the original provider exception never reaches the host, in either setting");

                var tabText = tab.ToString();
                var logText = string.Join("\n", persistentLog);
                logText.Should().NotContain(secret, "the persistent log stays sanitized in both settings");
                if (showParameterValues)
                {
                    tabText.Should().Contain(secret, "raw failure text is confined to the opt-in SQL tab");
                }
                else
                {
                    tabText.Should().NotContain(secret, "the default SQL tab shows only the structured summary");
                    tabText.Should().Contain($"FAILED: {summary}");
                }
            }
        }

        SqlTranslationInterceptor.FormatFailureSummary(new NpgsqlException(secret))
            .Should().Be("NpgsqlException", "a non-server failure collapses to its type name only");
    }

    [Fact]
    public async Task QueryFailure_MarkerInsideExceptionMessage_ShouldStayOutOfHostErrorAndPersistentLog()
    {
        // S5-03 regression (n=3/3): the synthetic marker is inside the provider
        // exception MESSAGE itself ("no such table: <marker>"), not merely a SQL
        // value. Through a real query execution with the interceptor attached, the
        // host-facing error must be the sanitized structured error in both
        // settings; the raw message may appear only in the opt-in SQL tab; the
        // persistent log must never receive failure text. (The marker as a table
        // identifier legitimately appears in SQL text; failure text must not.)
        const string marker = "synthetic-secret-marker-xyz";
        var dbPath = Path.Combine(Path.GetTempPath(), $"nextorm-linqpad-s5-{Guid.NewGuid():N}.db");
        try
        {
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE authors (id INTEGER PRIMARY KEY, name TEXT NOT NULL);";
                command.ExecuteNonQuery();
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            foreach (var show in new[] { false, true })
            {
                using var db = (DataContext)NextormSqliteContextFactory.Create($"Data Source={dbPath}");
                var tab = new StringWriter();
                var log = new List<string>();
                db.AddInterceptor(new SqlTranslationInterceptor(tab, log.Add, show));

                Func<Task> act = () => db.From<IMissingMarkerRow>().Select(r => r.Id).ToListAsync(TestContext.Current.CancellationToken);
                var error = await act.Should().ThrowAsync<InvalidOperationException>();
                error.Which.Message.Should().Contain("Nextorm query failed");
                error.Which.Message.Should().Contain("SqliteException (SQLite 1");
                error.Which.Message.Should().NotContain(marker, "the marker inside the provider message never reaches the host error");
                error.Which.Message.Should().NotContain("no such table");
                error.Which.InnerException.Should().BeNull();

                var tabText = tab.ToString();
                var logText = string.Join("\n", log);
                logText.Should().NotContain("no such table", "failure text never reaches the persistent log in either setting");
                if (show)
                {
                    tabText.Should().Contain($"no such table: {marker}", "raw failure text is confined to the opt-in SQL tab");
                }
                else
                {
                    // The marker legitimately appears in the SQL text as the quoted
                    // table identifier (schema names are kept by design); the
                    // boundary is about failure MESSAGE text.
                    tabText.Should().NotContain("no such table", "the default tab shows only the structured summary for the failure");
                    tabText.Should().Contain("FAILED: SqliteException (SQLite 1");
                }
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { File.Delete(dbPath); } catch (IOException) { /* best effort */ }
        }
    }

    [Fact]
    public async Task LivePostgres_WhenConfigured_ShouldReadSchemaAndRunTypedFilterProjectionJoin()
    {
        var connectionString = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            Assert.Skip("NEXTORM_POSTGRES_CONNECTION is not set; live PostgreSQL proof runs in the LINQPad harness instead.");

        var tables = PostgresSchemaReader.Read(connectionString, "public");
        tables.Select(t => t.Name).Should().Equal("authors", "books");
        var books = tables.Single(t => t.Name == "books");
        books.ForeignKeys.Should().ContainSingle(fk =>
            fk.FromColumn == "author_id" && fk.ToTable == "authors" && fk.ToColumn == "id");
        books.Columns.Single(c => c.Name == "id").PrimaryKeyOrdinal.Should().Be(1);

        using var db = NextormPostgresContextFactory.Create(connectionString);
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

    [SqlTable("synthetic-secret-marker-xyz")]
    private interface IMissingMarkerRow
    {
        [Key]
        [Column("id")]
        long Id { get; set; }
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
