using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #647 live full-text search on SQL Server: <c>CONTAINSTABLE</c>/<c>FREETEXTTABLE</c> as FROM
/// sources and <c>CONTAINS</c>/<c>FREETEXT</c> predicates against a real full-text index.
/// Every fact owns the scratch database <c>nextorm_647_fts_scratch</c> (catalog, table and
/// full-text index created only there and dropped in cleanup, verified absent afterwards).
/// </summary>
/// <remarks>
/// Stock <c>mcr.microsoft.com/mssql/server</c> images do not include the Full-Text Search component
/// (<c>SERVERPROPERTY('IsFullTextInstalled') = 0</c>; <c>CREATE FULLTEXT INDEX</c> fails with error
/// 7609), so these facts skip unless the connected endpoint reports FTS installed. Point
/// <c>NEXTORM_SQLSERVER_CONNECTION</c> at an FTS-capable endpoint — the suite never manages that
/// container's lifecycle.
/// </remarks>
[Collection("SqlServer")]
public sealed class SqlServerFullTextLiveTests : ProviderTestSuite
{
    private const string ScratchDatabase = "nextorm_647_fts_scratch";
    private const string Table = "fts647_doc";

    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    /// <summary>The full-text table inside the scratch database: <c>body</c> carries the full-text index.</summary>
    [SqlTable(Table)]
    public sealed class Fts647Doc
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("body")]
        public string Body { get; set; } = string.Empty;
    }

    [Fact]
    public void Containstable_ShouldMatchWholeWordsOnlyExcludePrefixAndOrderByRank()
    {
        RunInScratch(context =>
        {
            // Whole-word arm: "quick" matches rows 1, 4 and 5. Row 2 carries only the prefix
            // "quicksilver", which a substring renderer would wrongly match.
            var hits = context
                .From(() => SqlFunctions.SqlServer.containstable<int>(Table, "body", "\"quick\""))
                .Join(context.From<Fts647Doc>(), (k, c) => k.Key == c.Id)
                .OrderByDescending(p => p.Item1.Rank)
                .Select(p => new { p.Item2.Id, p.Item1.Rank })
                .ToList();

            hits.Select(h => h.Id).OrderBy(id => id).Should().Equal(1, 4, 5);
            hits.Select(h => h.Id).Should().NotContain(2, "quicksilver is a different word than quick");
            hits.Select(h => h.Rank).Should().BeInDescendingOrder();
            hits.Single(h => h.Id == 4).Rank.Should().BeGreaterThan(hits.Single(h => h.Id == 1).Rank,
                "row 4 repeats quick four times, so its rank must outrank the single occurrence in row 1");

            // Phrase arm: only row 1 carries the adjacent phrase; row 5 reverses the words.
            var phrase = context
                .From(() => SqlFunctions.SqlServer.containstable<int>(Table, "body", "\"quick brown\""))
                .Select(r => new { r.Key })
                .ToList();
            phrase.Select(r => r.Key).Should().Equal(1);

            // Absent-word arm.
            var misses = context
                .From(() => SqlFunctions.SqlServer.containstable<int>(Table, "body", "\"zebra\""))
                .Select(r => new { r.Key })
                .ToList();
            misses.Should().BeEmpty();
        });
    }

    [Fact]
    public void Freetexttable_ShouldMatchStoredWordsAndMissAbsentWords()
    {
        RunInScratch(context =>
        {
            var quick = context
                .From(() => SqlFunctions.SqlServer.freetexttable<int>(Table, "body", "quick"))
                .OrderByDescending(r => r.Rank)
                .Select(r => new { r.Key, r.Rank })
                .ToList();
            quick.Select(r => r.Key).OrderBy(k => k).Should().Equal(1, 4, 5);
            quick.Select(r => r.Key).Should().NotContain(2, "quicksilver is a different word than quick");
            quick.Select(r => r.Rank).Should().BeInDescendingOrder();

            var brown = context
                .From(() => SqlFunctions.SqlServer.freetexttable<int>(Table, "body", "brown"))
                .Select(r => new { r.Key })
                .ToList();
            brown.Select(r => r.Key).OrderBy(k => k).Should().Equal(1, 5);

            var misses = context
                .From(() => SqlFunctions.SqlServer.freetexttable<int>(Table, "body", "zebra"))
                .Select(r => new { r.Key })
                .ToList();
            misses.Should().BeEmpty();
        });
    }

    [Fact]
    public void ContainsFreetextPredicates_ShouldMatchWholeWordsAndMissAbsentWords()
    {
        RunInScratch(context =>
        {
            var containsQuick = context.From<Fts647Doc>()
                .Where(x => SqlFunctions.Sql.contains(x.Body, "quick"))
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .ToList();
            containsQuick.Should().Equal(1, 4, 5);

            var containsPhrase = context.From<Fts647Doc>()
                .Where(x => SqlFunctions.Sql.contains(x.Body, "\"quick brown\""))
                .Select(x => x.Id)
                .ToList();
            containsPhrase.Should().Equal(1);

            var freetextBrown = context.From<Fts647Doc>()
                .Where(x => SqlFunctions.Sql.freetext(x.Body, "brown"))
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .ToList();
            freetextBrown.Should().Equal(1, 5);

            context.From<Fts647Doc>()
                .Where(x => SqlFunctions.Sql.contains(x.Body, "zebra"))
                .Select(x => x.Id)
                .ToList()
                .Should().BeEmpty();
            context.From<Fts647Doc>()
                .Where(x => SqlFunctions.Sql.freetext(x.Body, "zebra"))
                .Select(x => x.Id)
                .ToList()
                .Should().BeEmpty();
        });
    }

    [Fact]
    public void ScratchDatabase_ShouldBeDroppedAndVerifiedAbsentAfterUse()
    {
        RequireFullTextInstalled();
        CreateScratchDatabase();
        try
        {
            SeedScratchDatabase(ScratchConnectionString());
            WaitForFullTextPopulation(ScratchConnectionString());
        }
        finally
        {
            DropScratchDatabase();
        }

        AssertScratchDatabaseAbsent();
    }

    private void RunInScratch(Action<SqlServerDataContext> body)
    {
        RequireFullTextInstalled();
        CreateScratchDatabase();
        try
        {
            SeedScratchDatabase(ScratchConnectionString());
            WaitForFullTextPopulation(ScratchConnectionString());
            using var context = new SqlServerDataContext(
                ScratchConnectionString(), new DataContextBuilder());
            body(context);
        }
        finally
        {
            DropScratchDatabase();
        }

        AssertScratchDatabaseAbsent();
    }

    private static void RequireFullTextInstalled()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT CAST(SERVERPROPERTY('IsFullTextInstalled') AS int)";
        var installed = Convert.ToInt32(command.ExecuteScalar());

        Assert.SkipUnless(installed == 1,
            "Requires an FTS-capable SQL Server endpoint (mssql-server-fts installed). Stock " +
            "mcr.microsoft.com/mssql/server images report IsFullTextInstalled=0 and " +
            "CREATE FULLTEXT INDEX fails with error 7609; point NEXTORM_SQLSERVER_CONNECTION " +
            "at the FTS container built from the issue #647 recipe.");
    }

    private static string ScratchConnectionString()
        => new SqlConnectionStringBuilder(SqlServerContainer.ConnectionString)
        {
            InitialCatalog = ScratchDatabase,
        }.ConnectionString;

    private static void CreateScratchDatabase()
    {
        DropScratchDatabase();
        ExecuteAdmin($"CREATE DATABASE [{ScratchDatabase}]");
    }

    private static void DropScratchDatabase()
    {
        SqlConnection.ClearAllPools();
        ExecuteAdmin(
            $"IF DB_ID(N'{ScratchDatabase}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE [{ScratchDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{ScratchDatabase}]; END");
    }

    private static void AssertScratchDatabaseAbsent()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using (var byId = connection.CreateCommand())
        {
            // SQL NULL surfaces as DBNull through SqlClient, so compare the IS NULL bit, not the raw scalar.
            byId.CommandText = "SELECT CASE WHEN DB_ID(@name) IS NULL THEN 1 ELSE 0 END";
            byId.Parameters.AddWithValue("@name", ScratchDatabase);
            Convert.ToInt32(byId.ExecuteScalar()).Should().Be(1,
                "the scratch database must be dropped in cleanup (DB_ID must be NULL)");
        }

        using var count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name = @name";
        count.Parameters.AddWithValue("@name", ScratchDatabase);
        Convert.ToInt32(count.ExecuteScalar()).Should().Be(0);
    }

    private static void SeedScratchDatabase(string connectionString)
    {
        Execute(connectionString,
            $"""
            CREATE TABLE dbo.{Table}
            (
                id int NOT NULL CONSTRAINT PK_fts647_doc PRIMARY KEY,
                body nvarchar(max) NOT NULL
            );
            INSERT INTO dbo.{Table} (id, body) VALUES
                (1, N'the quick brown fox jumps over'),
                (2, N'quicksilver is a metal'),
                (3, N'lazy dogs sleep soundly'),
                (4, N'quick quick quick quick'),
                (5, N'brown quick reversal here');
            CREATE FULLTEXT CATALOG fts647_cat AS DEFAULT;
            CREATE FULLTEXT INDEX ON dbo.{Table} (body) KEY INDEX PK_fts647_doc
                WITH CHANGE_TRACKING AUTO;
            """);
    }

    private static void WaitForFullTextPopulation(string connectionString)
    {
        // Index population is asynchronous; poll the whole-word arm until all matching rows are
        // visible (rows 1, 4 and 5) so the facts assert query semantics, not crawl timing.
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var count = Scalar(connectionString,
                $"SELECT COUNT(*) FROM CONTAINSTABLE(dbo.{Table}, body, N'\"quick\"')");
            if (count >= 3)
                return;
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException(
                    "Full-text index did not populate within 60 seconds for the whole-word quick arm.");
            Thread.Sleep(500);
        }
    }

    private static int Scalar(string connectionString, string sql)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void ExecuteAdmin(string sql)
        => Execute(SqlServerContainer.ConnectionString, sql);

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 180;
        command.ExecuteNonQuery();
    }
}
