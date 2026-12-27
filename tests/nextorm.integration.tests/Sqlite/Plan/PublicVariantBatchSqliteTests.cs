using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class PublicVariantBatchSqliteTests
{
    [Fact]
    public void PublicBatchKeepsTemporaryStateAndVerbatimRawInOneExecution()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={file};Pooling=False";
        try
        {
            using (var setup = new SqliteConnection(connectionString))
            {
                setup.Open();
                ExecuteSetup(setup, """
                    CREATE TABLE Seed_3 (Tenant TEXT, Value INTEGER);
                    CREATE TABLE Seed_5 (Tenant TEXT, Value INTEGER);
                    INSERT INTO Seed_3 VALUES ('three', 303);
                    INSERT INTO Seed_5 VALUES ('five', 505);
                    CREATE TABLE audit (TablesInScope INTEGER);
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", connectionString);
            var builder = new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);
            const string raw = "INSERT INTO audit SELECT count(*) FROM sqlite_temp_master WHERE name = 'work'";
            const string table = "work";

            var result = context.CreateBatchBuilder()
                .CreateTempTable(table, context.From<Seed>(new MappingVariant("3")).Select(row => row))
                .Raw(raw)
                .Raw("update work set Value = Value + 10")
                .AddQuery(context.From(table).Select(t => t.GetInt32("Value")))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            result.Read<int>().Should().Equal(313);
            result.Read<int>().Should().Equal(515);
            var execution = context.Calls.Should().ContainSingle().Which;
            var statements = execution.Sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            statements.Should().HaveCount(12);
            foreach (var index in new[] { 2, 8 })
            {
                statements[index].Should().Be(raw);
                statements[index - 1].Should().StartWith("create temporary table");
                statements[index + 1].Should().StartWith("update ");
            }

            using (var probe = new SqliteConnection(connectionString))
            {
                probe.Open();
                using var command = probe.CreateCommand();
                command.CommandText = "SELECT group_concat(TablesInScope, ',') FROM audit";
                command.ExecuteScalar().Should().Be("1,1");
            }

            var manager = context.ManagerFor(new("3"), [typeof(Seed)], CommandKind.Write);
            using var session = manager.GetConnection().CreateCommand();
            session.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name = 'work'";
            session.ExecuteScalar().Should().Be(0L);
        }
        finally
        {
            File.Delete(file);
        }
    }


    [Fact]
    public void ParameterizedRawBetweenCreateAndRead_BindsInOneExecution()
    {
        // Unified declaration: a parameterized Raw step runs between the temp-table creation
        // and its read for every variant with the same bound value; the engine gives each
        // variant's copy its own parameter name inside the one physical batch.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE Seed (Value INTEGER);
            INSERT INTO Seed VALUES (303), (505);
            CREATE TEMP TABLE audit (Value INTEGER);
            """);
        const string table = "work";
        database.Calls.Clear();

        var result = context.CreateBatchBuilder()
            .CreateTempTable(table, context.From<Seed>().Select(row => new { row.Value }))
            .Raw("INSERT INTO audit VALUES (@p)", [new ProcedureParameter("p", 42)])
            .AddQuery(context.From(table).Select(t => t.GetInt32("Value")))
            .Raw("DROP TABLE IF EXISTS work")
            .AcrossBuckets([new("3"), new("5")])
            .Execute();

        result.Read<int>().Should().Equal(303, 505);
        result.Read<int>().Should().Equal(303, 505);
        var execution = database.Calls.Should().ContainSingle().Which;
        execution.Connection.Should().BeSameAs(database);
        execution.Kind.Should().Be("reader");
        var statements = execution.Sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        statements.Should().HaveCount(10);
        statements[0].Should().StartWith("drop");
        statements[1].Should().StartWith("create temporary table");
        statements[2].Should().Be("INSERT INTO audit VALUES (@p__v0)");
        statements[5].Should().StartWith("drop");
        statements[6].Should().StartWith("create temporary table");
        statements[7].Should().Be("INSERT INTO audit VALUES (@p__v1)");
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(Value, ',') FROM audit";
        probe.ExecuteScalar().Should().Be("42,42");
        probe.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name = 'work'";
        probe.ExecuteScalar().Should().Be(0L);
    }


    [Fact]
    public void ParameterizedRawWithSameNameAcrossVariants_BindsBothInOneGroup()
    {
        // Unified declaration: both variants bind the same-named raw parameter; the engine
        // uniquifies each variant copy inside the one physical batch instead of refusing.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE Seed (Value INTEGER);
            INSERT INTO Seed VALUES (303);
            CREATE TEMP TABLE audit (Value INTEGER);
            """);
        const string table = "work";
        database.Calls.Clear();

        var result = context.CreateBatchBuilder()
            .CreateTempTable(table, context.From<Seed>().Select(row => new { row.Value }))
            .Raw("INSERT INTO audit VALUES (@p)", [new ProcedureParameter("p", 7)])
            .AddQuery(context.From(table).Select(t => t.GetInt32("Value")))
            .Raw("DROP TABLE IF EXISTS work")
            .AcrossBuckets([new("3"), new("5")])
            .Execute();

        result.Read<int>().Should().Equal(303);
        result.Read<int>().Should().Equal(303);
        database.Calls.Should().ContainSingle();
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(Value, ',') FROM audit";
        probe.ExecuteScalar().Should().Be("7,7");
    }


    [Fact]
    public void ParameterizedRawWithCaseDistinctNames_BindsBothNamesInOneBatch()
    {
        // Defect 649-SQLITE-RAW-ALIAS-FALSE-COLLISION regression: Microsoft.Data.Sqlite binds
        // @P and @p as separate parameters, so both must bind in one physical batch and sum.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE Seed (Value INTEGER);
            INSERT INTO Seed VALUES (303);
            CREATE TEMP TABLE audit (Value INTEGER);
            """);
        const string table = "work";
        database.Calls.Clear();

        var result = context.CreateBatchBuilder()
            .CreateTempTable(table, context.From<Seed>().Select(row => new { row.Value }))
            .Raw("INSERT INTO audit VALUES (@P + @p)", [new ProcedureParameter("P", 10), new ProcedureParameter("p", 20)])
            .AddQuery(context.From(table).Select(t => t.GetInt32("Value")))
            .Raw("DROP TABLE IF EXISTS work")
            .AcrossBuckets([new("3")])
            .Execute();

        result.Read<int>().Should().Equal(303);
        database.Calls.Should().ContainSingle();
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT Value FROM audit";
        probe.ExecuteScalar().Should().Be(30L);
    }


    [Fact]
    public void ParameterizedRawWithPrefixedDistinctNames_BindsBothInOneBatch()
    {
        // Defect 649-SQLITE-RAW-PREFIX-COLLAPSE regression: Microsoft.Data.Sqlite binds explicit
        // @p and $p descriptors independently in one physical batch.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE Seed (Value INTEGER);
            INSERT INTO Seed VALUES (303);
            CREATE TEMP TABLE audit (Value INTEGER);
            """);
        const string table = "work";
        database.Calls.Clear();

        var result = context.CreateBatchBuilder()
            .CreateTempTable(table, context.From<Seed>().Select(row => new { row.Value }))
            .Raw("INSERT INTO audit VALUES (@p + $p)", [new ProcedureParameter("@p", 10), new ProcedureParameter("$p", 20)])
            .AddQuery(context.From(table).Select(t => t.GetInt32("Value")))
            .Raw("DROP TABLE IF EXISTS work")
            .AcrossBuckets([new("3")])
            .Execute();

        result.Read<int>().Should().Equal(303);
        database.Calls.Should().ContainSingle();
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT Value FROM audit";
        probe.ExecuteScalar().Should().Be(30L);
    }


    [Fact]
    public void MixedTypedAndRawWithDistinctExplicitPrefix_BindsEachValueToItsPlaceholder()
    {
        // Issue #649 cycle 2 (649-A3): a typed step renders its generated name with the $ prefix
        // ($b0_min = 5), while an explicit @b0_min raw binding is a distinct binding (100). Both
        // must bind their own values in the one physical command.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE simple_entity (id INTEGER);
            INSERT INTO simple_entity VALUES (1), (10);
            CREATE TABLE archive (id INTEGER);
            """);
        database.Calls.Clear();
        var min = 5;

        var rows = context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<MixedEntity>().Set(x => x.Id, 42).Where(x => x.Id > min))
            .Raw("INSERT INTO archive VALUES (@b0_min)", [new ProcedureParameter("@b0_min", 100)])
            .Query(context.From<MixedEntity>().Select(x => new { x.Id }))
            .ToList();

        rows.Select(row => row.Id).Should().Equal(1, 42);
        var execution = database.Calls.Should().ContainSingle().Which;
        execution.Sql.Should().Contain("$b0_min").And.Contain("@b0_min");
        execution.Parameters.Should().Contain("$b0_min=5 DbType=String Size=0");
        execution.Parameters.Should().Contain("@b0_min=100 DbType=String Size=0");
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(id) FROM simple_entity ORDER BY id";
        probe.ExecuteScalar().Should().Be("1,42");
        probe.CommandText = "SELECT group_concat(id) FROM archive";
        probe.ExecuteScalar().Should().Be("100");
    }

    [Fact]
    public void MixedTypedAndRawWithSameDollarName_RefusesBeforeSqlIsSent()
    {
        // Issue #649 cycle 2 (649-NAMES): the typed step's rendered name is $b0_min, so a raw
        // $b0_min descriptor is the same full name in one physical batch and must be refused
        // before any SQL is sent.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE simple_entity (id INTEGER);
            INSERT INTO simple_entity VALUES (1), (10);
            CREATE TABLE archive (id INTEGER);
            """);
        database.Calls.Clear();
        var min = 5;
        var batch = context.CreateBatchBuilder()
            .Update(context.CreateUpdateBuilder<MixedEntity>().Set(x => x.Id, 42).Where(x => x.Id > min))
            .Raw("INSERT INTO archive VALUES ($b0_min)", [new ProcedureParameter("$b0_min", 100)])
            .Query(context.From<MixedEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToList();

        act.Should().Throw<InvalidOperationException>().WithMessage("*$b0_min*conflicts*");
        database.Calls.Should().BeEmpty();
    }

    [Fact]
    public void ParameterizedRawSize_TruncatesLikeExecuteRaw()
    {
        // Issue #649 cycle 2 (649-BIND): Size=2 truncates "hello" to "he" on both the standalone
        // ExecuteRaw path and the parameterized batch Raw path (Microsoft.Data.Sqlite 10.0.12).
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE texts (v TEXT);
            CREATE TABLE simple_entity (id INTEGER);
            INSERT INTO simple_entity VALUES (1), (10);
            """);
        database.Calls.Clear();

        context.ExecuteRaw("INSERT INTO texts VALUES (@v)", new ProcedureParameter("@v", "hello", Size: 2));
        var executeRawParameters = database.Calls.Should().ContainSingle().Which.Parameters;
        database.Calls.Clear();

        context.CreateBatchBuilder()
            .Raw("INSERT INTO texts VALUES (@v)", [new ProcedureParameter("@v", "hello", Size: 2)])
            .Query(context.From<MixedEntity>().Select(x => new { x.Id }))
            .ToList();
        var rawParameters = database.Calls.Should().ContainSingle().Which.Parameters;

        executeRawParameters.Should().Equal("@v=hello DbType=String Size=2");
        rawParameters.Should().Equal("@v=hello DbType=String Size=2");
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(v) FROM texts";
        probe.ExecuteScalar().Should().Be("he,he");
    }

    [Fact]
    public void ParameterizedRawDbTypeAndSize_MatchExecuteRawCreatedParameters()
    {
        // Issue #649 cycle 2 (649-BIND): the created DbParameter carries the descriptor's DbType
        // and Size identically on the ExecuteRaw path and the batch Raw path. The descriptor
        // (DbType=String over an Int32 value, Size=2) is discriminating: a lost override would
        // change the recorded DbType/Size property values.
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE texts (v TEXT);
            CREATE TABLE simple_entity (id INTEGER);
            INSERT INTO simple_entity VALUES (1), (10);
            """);
        database.Calls.Clear();

        context.ExecuteRaw("INSERT INTO texts VALUES (@v)",
            new ProcedureParameter("@v", 12345, DbType: DbType.String, Size: 2));
        var executeRawParameters = database.Calls.Should().ContainSingle().Which.Parameters;
        database.Calls.Clear();

        context.CreateBatchBuilder()
            .Raw("INSERT INTO texts VALUES (@v)", [new ProcedureParameter("@v", 12345, DbType: DbType.String, Size: 2)])
            .Query(context.From<MixedEntity>().Select(x => new { x.Id }))
            .ToList();
        var rawParameters = database.Calls.Should().ContainSingle().Which.Parameters;

        executeRawParameters.Should().Equal("@v=12345 DbType=String Size=2");
        rawParameters.Should().Equal("@v=12345 DbType=String Size=2");
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(v) FROM texts";
        probe.ExecuteScalar().Should().Be("12345,12345");
    }

    [Fact]
    public void ExplicitReadAndSelectedAcrossBucketsUseOneIdenticalBatchOnTheSameConnection()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={file};Pooling=False";
        try
        {
            using (var initial = new SqliteConnection(connectionString))
            {
                initial.Open();
                ExecuteSetup(initial, """
                    CREATE TABLE RoutedSeed_3 (Id INTEGER, Tenant TEXT);
                    CREATE TABLE RoutedSeed_5 (Id INTEGER, Tenant TEXT);
                    INSERT INTO RoutedSeed_3 VALUES (3, 'three');
                    INSERT INTO RoutedSeed_5 VALUES (5, 'five');
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", connectionString);
            var builder = new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);
            var min = 2;
            var manual = context.CreateBatchBuilder()
                .AddQuery(context.From<RoutedSeed>(new MappingVariant("3")).Where(row => row.Id >= min).Select(row => row.Tenant))
                .AcrossBuckets([new("3"), new("5")])
                .Execute();
            manual.Read<string>().Should().Equal("three");
            manual.Read<string>().Should().Equal("five");
            var first = context.Calls.Should().ContainSingle().Which;
            context.Calls.Clear();

            var fanOut = context.From<RoutedSeed>().AcrossBuckets([3, 5], parallelism: null)
                .Where(row => row.Id >= min).Select(row => row.Tenant).ToList();
            fanOut.SelectMany(rows => rows).Should().Equal("three", "five");
            var second = context.Calls.Should().ContainSingle().Which;
            second.Kind.Should().Be("reader");
            second.Connection.Should().BeSameAs(first.Connection);
            second.Sql.Should().Be(first.Sql);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static void ExecuteSetup(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class Seed
    {
        public string Tenant { get; set; } = string.Empty;
        public int Value { get; set; }
    }

    [SqlTable("simple_entity")]
    private sealed class MixedEntity
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedSeed
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
    }

    private sealed record Execution(DbConnection? Connection, string Kind, string Sql, IReadOnlyList<string> Parameters);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public List<Execution> Calls { get; } = [];
        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, List<Execution> calls)
        : SqliteConnection(connectionString)
    {
        public List<Execution> Calls { get; } = calls;
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this);

        private sealed class ObservedCommand(ObservedConnection owner) : SqliteCommand(null, owner)
        {
            private int _depth;
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));
            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);
            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> execute)
            {
                if (_depth++ == 0)
                {
                    var parameters = Parameters.Cast<DbParameter>()
                        .Select(p => $"{p.ParameterName}={p.Value} DbType={p.DbType} Size={p.Size}")
                        .ToList();
                    owner.Calls.Add(new(Connection, kind, CommandText, parameters));
                }
                try
                {
                    return execute();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }
}
