using System.Data.Common;
using System.Diagnostics;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class PostgresGooseIdempotentLiveTests(ITestOutputHelper output)
{
    private const string ScratchDatabase = "nextorm530g_postgres";

    [Fact]
    public void Goose_apply_executes_up_adds_absent_nullable_column_and_records_success()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\") VALUES (1), (2);");

        database.ColumnDefinition("note").Should().BeNull("the column is absent before goose applies Up");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        up.Output.Should().Contain("OK").And.Contain("00001");
        database.ColumnDefinition("note").Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:<null>", "2:<null>");
        database.AppliedJournalVersions().Should().Equal(1L);
    }

    [Fact]
    public void Goose_replay_after_explicit_journal_reset_reexecutes_up_and_preserves_values()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');");

        var firstUp = RunGoose(goose, migrations.MigrationDirectory, "up");
        firstUp.Exit.Should().Be(0, firstUp.Output);
        var before = database.ColumnDefinition("note");
        before.Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.AppliedJournalVersions().Should().Equal(1L);

        database.ExecuteOnScratch("DELETE FROM goose_db_version WHERE version_id = 1 AND is_applied = true");
        database.AppliedJournalVersions().Should().BeEmpty("the explicit dev reset removed the goose record before the repeat");

        var repeat = RunGoose(goose, migrations.MigrationDirectory, "up");

        repeat.Exit.Should().Be(0, repeat.Output);
        repeat.Output.Should().Contain("OK").And.Contain("00001")
            .And.NotContain("no migrations to run", "goose re-executed Up instead of skipping version 1 by its journal");
        database.ColumnDefinition("note").Should().Be(before);
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'stock' AND column_name = 'note'")
            .Should().Be(1);
        database.AppliedJournalVersions().Should().Equal(1L);
    }

    [Fact]
    public void Goose_conflict_on_incompatible_column_shows_drift_diagnostic_and_preserves_object_and_data()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 10), (2, 20);");

        database.ColumnDefinition("note").Should().Be("integer:NO");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().NotBe(0, up.Output);
        up.Output.Should().Contain("NextORM idempotent migration conflict")
            .And.NotContain("syntax error", "the failure is the guard drift diagnostic, not a parse or transport error");
        database.ColumnDefinition("note").Should().Be("integer:NO");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || \"note\"::text FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:10", "2:20");
        database.AppliedJournalVersions().Should().BeEmpty("goose must not record a failed migration as applied");
    }

    [Fact]
    public void Goose_index_apply_creates_target_and_repeat_with_compatible_index_succeeds_without_recreate()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the target index is absent before goose applies Up");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        up.Output.Should().Contain("OK").And.Contain("00001").And.Contain("00002");
        var createdDefinition = database.IndexDefinition("ix_stock_note");
        createdDefinition.Should().NotBeNull("the generated Up created the target index")
            .And.Contain("CREATE INDEX").And.Contain("ix_stock_note").And.Contain("btree").And.Contain("(note)")
            .And.NotContain("UNIQUE");
        var createdOid = database.IndexOid("ix_stock_note");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.AppliedJournalVersions().Should().Equal(1L, 2L);

        database.ExecuteOnScratch("DELETE FROM goose_db_version WHERE version_id IN (1, 2) AND is_applied = true");
        database.AppliedJournalVersions().Should().BeEmpty("the explicit dev reset removed the goose records before the repeat");

        var repeat = RunGoose(goose, migrations.MigrationDirectory, "up");

        repeat.Exit.Should().Be(0, repeat.Output);
        repeat.Output.Should().Contain("OK").And.Contain("00001").And.Contain("00002")
            .And.NotContain("no migrations to run", "goose re-executed Up instead of skipping by its journal");
        database.IndexDefinition("ix_stock_note").Should().Be(createdDefinition, "the compatible index was accepted without recreation");
        database.IndexOid("ix_stock_note").Should().Be(createdOid);
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM pg_catalog.pg_indexes WHERE schemaname = 'public' AND tablename = 'stock' AND indexname = 'ix_stock_note'")
            .Should().Be(1);
        database.AppliedJournalVersions().Should().Equal(1L, 2L);
    }

    [Fact]
    public void Goose_replay_001_002_after_fix_applies_fixed_index_and_keeps_distinguishable_old_remnant()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');");

        // Original 002 before the fix: an unguarded index under a different, distinguishable name.
        File.WriteAllText(Path.Combine(migrations.MigrationDirectory, "00002_migration.sql"),
            "-- +goose Up\nCREATE INDEX \"ix_stock_note_old\" ON \"public\".\"stock\" (\"note\");\n");

        var firstUp = RunGoose(goose, migrations.MigrationDirectory, "up");
        firstUp.Exit.Should().Be(0, firstUp.Output);
        firstUp.Output.Should().Contain("OK").And.Contain("00001").And.Contain("00002");
        database.AppliedJournalVersions().Should().Equal([1L, 2L], "both original migrations were applied before the fix");
        var valuesBeforeReset = database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"");
        valuesBeforeReset.Should().Equal("1:keep-1", "2:keep-2");
        var oldDefinitionBeforeReset = database.IndexDefinition("ix_stock_note_old");
        oldDefinitionBeforeReset.Should().NotBeNull().And.Contain("ix_stock_note_old").And.Contain("(note)");
        var oldOidBeforeReset = database.IndexOid("ix_stock_note_old");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the old remnant is not counted as the target index");

        // Fix 002 in place (same goose version) and explicitly reset both dev journal marks.
        File.WriteAllText(Path.Combine(migrations.MigrationDirectory, "00002_migration.sql"), migrations.IndexSql);
        database.ExecuteOnScratch("DELETE FROM goose_db_version WHERE version_id IN (1, 2) AND is_applied = true");
        database.AppliedJournalVersions().Should().BeEmpty("the explicit dev reset removed both goose records before replay");

        var replay = RunGoose(goose, migrations.MigrationDirectory, "up");

        replay.Exit.Should().Be(0, replay.Output);
        replay.Output.Should().Contain("OK").And.Contain("00001").And.Contain("00002")
            .And.NotContain("no migrations to run", "goose re-executed both migrations instead of skipping by its journal");
        database.ColumnDefinition("note").Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal(valuesBeforeReset);
        var targetDefinition = database.IndexDefinition("ix_stock_note");
        targetDefinition.Should().NotBeNull("the fixed 002 created the target index on replay")
            .And.Contain("ix_stock_note").And.Contain("btree").And.Contain("(note)").And.NotContain("UNIQUE");
        database.IndexOid("ix_stock_note").Should().NotBe(oldOidBeforeReset);
        database.IndexDefinition("ix_stock_note_old").Should().Be(oldDefinitionBeforeReset, "the old-002 remnant was not removed automatically");
        database.IndexOid("ix_stock_note_old").Should().Be(oldOidBeforeReset);
        database.ScalarInt("SELECT count(*) FROM pg_catalog.pg_indexes WHERE schemaname = 'public' AND tablename = 'stock'")
            .Should().Be(2, "exactly the old remnant and the fixed target index exist, with no duplicates");
        database.AppliedJournalVersions().Should().Equal(1L, 2L);
    }

    [Fact]
    public void Goose_index_conflict_on_incompatible_same_name_index_shows_diagnostic_and_preserves_object_and_data()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');"
            + "CREATE UNIQUE INDEX \"ix_stock_note\" ON \"public\".\"stock\" (\"stored_number\");");
        var incompatibleDefinition = database.IndexDefinition("ix_stock_note");
        incompatibleDefinition.Should().NotBeNull().And.Contain("UNIQUE").And.Contain("(stored_number)");
        var incompatibleOid = database.IndexOid("ix_stock_note");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().NotBe(0, up.Output);
        up.Output.Should().Contain("NextORM idempotent migration conflict").And.Contain("ix_stock_note")
            .And.NotContain("syntax error", "the failure is the guard drift diagnostic, not a parse or transport error");
        database.AppliedJournalVersions().Should().NotContain(2L, "goose must not record the failed fixed index migration as applied");
        database.IndexDefinition("ix_stock_note").Should().Be(incompatibleDefinition, "the incompatible index was neither removed nor replaced");
        database.IndexOid("ix_stock_note").Should().Be(incompatibleOid);
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
    }

    [Fact]
    public void Goose_down_removes_only_target_index_and_preserves_column_values_and_old_remnant()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');"
            + "CREATE INDEX \"ix_stock_note_old\" ON \"public\".\"stock\" (\"note\");");
        var oldDefinition = database.IndexDefinition("ix_stock_note_old");
        oldDefinition.Should().NotBeNull().And.Contain("ix_stock_note_old").And.Contain("(note)");
        var oldOid = database.IndexOid("ix_stock_note_old");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the target index is absent before goose applies Up");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        up.Output.Should().Contain("OK").And.Contain("00001").And.Contain("00002");
        var targetDefinition = database.IndexDefinition("ix_stock_note");
        targetDefinition.Should().NotBeNull("the generated Up created the target index")
            .And.Contain("CREATE INDEX").And.Contain("ix_stock_note").And.Contain("btree").And.Contain("(note)")
            .And.NotContain("UNIQUE");
        database.AppliedJournalVersions().Should().Equal(1L, 2L);

        var beforeDown = ObserveIndexDown(database);
        var down = RunGoose(goose, migrations.MigrationDirectory, "down");

        down.Exit.Should().Be(0, down.Output);
        down.Output.Should().Contain("OK").And.Contain("00002")
            .And.NotContain("no migrations to run", "goose executed Down for version 2 instead of skipping by its journal");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the explicit Down removed exactly the target index");
        database.IndexDefinition("ix_stock_note_old").Should().Be(oldDefinition, "the distinguishable old-002 remnant was preserved");
        database.IndexOid("ix_stock_note_old").Should().Be(oldOid);
        database.ColumnDefinition("note").Should().Be("text:YES", "the 001 column was preserved");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM pg_catalog.pg_indexes WHERE schemaname = 'public' AND tablename = 'stock'")
            .Should().Be(1, "exactly the old remnant remains; no other index was raised or dropped");
        database.AppliedJournalVersions().Should().Equal([1L], "goose recorded the Down of exactly version 2");
        output.WriteLine($"Before Down: {beforeDown}");
        output.WriteLine($"Goose Down exit={down.Exit}: {down.Output}");
        output.WriteLine($"After Down: {ObserveIndexDown(database)}");
    }

    [Fact]
    public void Goose_down_without_target_index_succeeds_without_schema_or_data_changes()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');"
            + "CREATE INDEX \"ix_stock_note_old\" ON \"public\".\"stock\" (\"note\");");
        var oldDefinition = database.IndexDefinition("ix_stock_note_old");
        oldDefinition.Should().NotBeNull().And.Contain("ix_stock_note_old");
        var oldOid = database.IndexOid("ix_stock_note_old");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        database.IndexDefinition("ix_stock_note").Should().NotBeNull("the generated Up created the target index");
        database.AppliedJournalVersions().Should().Equal(1L, 2L);

        database.ExecuteOnScratch("DROP INDEX \"public\".\"ix_stock_note\"");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the target index is already absent when Down starts");

        var beforeDown = ObserveIndexDown(database);
        var down = RunGoose(goose, migrations.MigrationDirectory, "down");

        down.Exit.Should().Be(0, down.Output);
        down.Output.Should().Contain("OK").And.Contain("00002")
            .And.NotContain("no migrations to run", "goose executed Down for version 2 instead of skipping by its journal");
        database.IndexDefinition("ix_stock_note").Should().BeNull("the absent target index stays absent");
        database.IndexDefinition("ix_stock_note_old").Should().Be(oldDefinition, "the distinguishable old-002 remnant was preserved");
        database.IndexOid("ix_stock_note_old").Should().Be(oldOid);
        database.ColumnDefinition("note").Should().Be("text:YES", "the 001 column was preserved");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM pg_catalog.pg_indexes WHERE schemaname = 'public' AND tablename = 'stock'")
            .Should().Be(1, "exactly the old remnant remains; the safe no-op Down changed no schema object");
        database.AppliedJournalVersions().Should().Equal([1L], "goose recorded the executed Down of exactly version 2");
        output.WriteLine($"Before Down: {beforeDown}");
        output.WriteLine($"Goose Down exit={down.Exit}: {down.Output}");
        output.WriteLine($"After Down: {ObserveIndexDown(database)}");
    }

    [Fact]
    public void Goose_down_on_incompatible_index_shows_diagnostic_and_preserves_object_data_and_journal() =>
        ObserveDriftDown("CREATE UNIQUE INDEX \"ix_stock_note\" ON \"public\".\"stock\" (\"stored_number\");", "UNIQUE", "(stored_number)");

    [Fact]
    public void Goose_down_does_not_drop_a_nondefault_operator_class() =>
        ObserveDriftDown("CREATE INDEX \"ix_stock_note\" ON \"public\".\"stock\" (\"note\" text_pattern_ops);", "text_pattern_ops");

    [Fact]
    public void Goose_down_does_not_drop_a_nondefault_collation() =>
        ObserveDriftDown("CREATE INDEX \"ix_stock_note\" ON \"public\".\"stock\" (\"note\" COLLATE \"C\");", "COLLATE \"C\"");

    private void ObserveDriftDown(string createIndex, params string[] definitionParts)
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.CreateWithIndex();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');"
            + "CREATE INDEX \"ix_stock_note_old\" ON \"public\".\"stock\" (\"note\");");
        var oldDefinition = database.IndexDefinition("ix_stock_note_old");
        oldDefinition.Should().NotBeNull().And.Contain("ix_stock_note_old");
        var oldOid = database.IndexOid("ix_stock_note_old");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        database.IndexDefinition("ix_stock_note").Should().NotBeNull("the generated Up created the target index");
        database.AppliedJournalVersions().Should().Equal(1L, 2L);

        database.ExecuteOnScratch("DROP INDEX \"public\".\"ix_stock_note\";" + createIndex);
        var incompatibleDefinition = database.IndexDefinition("ix_stock_note");
        incompatibleDefinition.Should().NotBeNull();
        foreach (var part in definitionParts)
            incompatibleDefinition.Should().Contain(part);
        var incompatibleOid = database.IndexOid("ix_stock_note");

        var beforeDown = ObserveIndexDown(database);
        var down = RunGoose(goose, migrations.MigrationDirectory, "down");

        down.Exit.Should().NotBe(0, down.Output);
        down.Output.Should().Contain("NextORM idempotent migration conflict").And.Contain("ix_stock_note")
            .And.NotContain("syntax error", "the failure is the guard drift diagnostic, not a parse or transport error");
        database.AppliedJournalVersions().Should().Equal([1L, 2L], "goose must not record a failed Down of version 2 as rolled back");
        database.IndexDefinition("ix_stock_note").Should().Be(incompatibleDefinition, "the incompatible index was neither removed nor replaced");
        database.IndexOid("ix_stock_note").Should().Be(incompatibleOid);
        database.IndexDefinition("ix_stock_note_old").Should().Be(oldDefinition, "the distinguishable old-002 remnant was preserved");
        database.IndexOid("ix_stock_note_old").Should().Be(oldOid);
        database.ColumnDefinition("note").Should().Be("text:YES", "the 001 column was preserved");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        output.WriteLine($"Before Down: {beforeDown}");
        output.WriteLine($"Goose Down exit={down.Exit}: {down.Output}");
        output.WriteLine($"After Down: {ObserveIndexDown(database)}");
    }

    private static string ObserveIndexDown(ScratchDatabaseFixture database)
    {
        var target = database.IndexDefinition("ix_stock_note") ?? "<absent>";
        var remnant = database.IndexDefinition("ix_stock_note_old") ?? "<absent>";
        var column = database.ColumnDefinition("note");
        var values = database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"");
        var journal = database.AppliedJournalVersions();
        return $"target={target}; targetOid={(target == "<absent>" ? null : database.IndexOid("ix_stock_note"))}; remnant={remnant}; remnantOid={database.IndexOid("ix_stock_note_old")}; column={column}; values=[{string.Join(",", values)}]; applied=[{string.Join(",", journal)}]";
    }

    private static string? FindGoose()
    {
        var configured = Environment.GetEnvironmentVariable("NEXTORM_GOOSE_BIN");
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? configured : null;
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "goose", "goose.exe" })
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    private static (int Exit, string Output) RunGoose(string goose, string migrationDirectory, string command)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = goose,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.StartInfo.ArgumentList.Add("-dir");
        process.StartInfo.ArgumentList.Add(migrationDirectory);
        process.StartInfo.ArgumentList.Add(command);
        process.StartInfo.Environment["GOOSE_DRIVER"] = "postgres";
        process.StartInfo.Environment["GOOSE_DBSTRING"] = GooseConnectionString(ScratchDatabase);
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        var finished = process.WaitForExit(TimeSpan.FromMinutes(2));
        if (!finished)
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("goose did not finish within two minutes.");
        }
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }

    private static string GooseConnectionString(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(PostgresContainer.ConnectionString) { Database = database };
        static string Quote(string value) => "'" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";
        return $"host={Quote(builder.Host ?? string.Empty)} port={builder.Port} user={Quote(builder.Username ?? string.Empty)} password={Quote(builder.Password ?? string.Empty)} dbname={Quote(database)} sslmode=disable";
    }

    private sealed class GeneratedMigrations : IDisposable
    {
        private readonly DirectoryInfo _root;

        private GeneratedMigrations(DirectoryInfo root, string directory, string columnSql = "", string indexSql = "")
        {
            _root = root;
            MigrationDirectory = directory;
            ColumnSql = columnSql;
            IndexSql = indexSql;
        }

        public string MigrationDirectory { get; }

        public string ColumnSql { get; }

        public string IndexSql { get; }

        public static GeneratedMigrations Create()
        {
            var root = Directory.CreateTempSubdirectory("nextorm530g-");
            try
            {
                var sqlDirectory = root.CreateSubdirectory("sql").FullName;
                var snapshotDirectory = root.CreateSubdirectory("snapshots").FullName;
                var options = new DataContextBuilder().UsePostgres();
                var baseline = PostgresMigrationHistory.GenerateSnapshotOnly(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockBase));
                File.WriteAllText(Path.Combine(snapshotDirectory, baseline.FileName), baseline.Snapshot);

                var addition = PostgresMigrationHistory.GenerateIdempotent(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockExpanded))!.Value;
                addition.Version.Should().Be(1);
                addition.Sql.Should().StartWith("-- +goose Up\n");
                File.WriteAllText(Path.Combine(sqlDirectory, "00001_migration.sql"), addition.Sql);
                return new GeneratedMigrations(root, sqlDirectory);
            }
            catch
            {
                root.Delete(recursive: true);
                throw;
            }
        }

        public static GeneratedMigrations CreateWithIndex()
        {
            var root = Directory.CreateTempSubdirectory("nextorm530g-");
            try
            {
                var sqlDirectory = root.CreateSubdirectory("sql").FullName;
                var snapshotDirectory = root.CreateSubdirectory("snapshots").FullName;
                var options = new DataContextBuilder().UsePostgres();
                var baseline = PostgresMigrationHistory.GenerateSnapshotOnly(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockBase));
                File.WriteAllText(Path.Combine(snapshotDirectory, baseline.FileName), baseline.Snapshot);

                var addition = PostgresMigrationHistory.GenerateIdempotent(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockExpanded))!.Value;
                addition.Version.Should().Be(1);
                addition.Sql.Should().StartWith("-- +goose Up\n");
                File.WriteAllText(Path.Combine(sqlDirectory, "00001_migration.sql"), addition.Sql);
                File.WriteAllText(Path.Combine(snapshotDirectory, "00001_migration.snapshot.json"), addition.Snapshot);

                var index = new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note");
                var withIndex = PostgresMigrationHistory.GenerateIdempotentWithIndex(
                    options, sqlDirectory, snapshotDirectory, index, typeof(GooseLiveStockExpanded))!.Value;
                withIndex.Version.Should().Be(2);
                withIndex.Sql.Should().StartWith("-- +goose Up\n");
                File.WriteAllText(Path.Combine(sqlDirectory, "00002_migration.sql"), withIndex.Sql);
                File.WriteAllText(Path.Combine(snapshotDirectory, "00002_migration.snapshot.json"), withIndex.Snapshot);
                return new GeneratedMigrations(root, sqlDirectory, addition.Sql, withIndex.Sql);
            }
            catch
            {
                root.Delete(recursive: true);
                throw;
            }
        }

        public void Dispose() => _root.Delete(recursive: true);
    }

    private sealed class ScratchDatabaseFixture : IDisposable
    {
        public void Provision(string setupSql)
        {
            NpgsqlConnection.ClearAllPools();
            using (var admin = OpenConnection("postgres"))
            {
                admin.Open();
                ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
                ExecuteOn(admin, $"CREATE DATABASE \"{ScratchDatabase}\"");
            }

            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            ExecuteOn(connection, setupSql);
        }

        public void ExecuteOnScratch(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            ExecuteOn(connection, sql);
        }

        public string? ColumnDefinition(string column)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT data_type || ':' || is_nullable FROM information_schema.columns "
                + "WHERE table_schema = 'public' AND table_name = 'stock' AND column_name = @column";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "column";
            parameter.Value = column;
            command.Parameters.Add(parameter);
            return command.ExecuteScalar() as string;
        }

        public string? IndexDefinition(string indexName)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT pg_get_indexdef(i.oid) FROM pg_catalog.pg_class i "
                + "JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace "
                + "WHERE n.nspname = 'public' AND i.relname = @index AND i.relkind = 'i'";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "index";
            parameter.Value = indexName;
            command.Parameters.Add(parameter);
            return command.ExecuteScalar() as string;
        }

        public long? IndexOid(string indexName)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT i.oid FROM pg_catalog.pg_class i "
                + "JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace "
                + "WHERE n.nspname = 'public' AND i.relname = @index AND i.relkind = 'i'";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "index";
            parameter.Value = indexName;
            command.Parameters.Add(parameter);
            var value = command.ExecuteScalar();
            return value is null ? null : Convert.ToInt64(value);
        }

        public int ScalarInt(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt32(command.ExecuteScalar());
        }

        public IReadOnlyList<string> QueryStrings(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(reader.GetString(0));
            return rows;
        }

        public IReadOnlyList<long> AppliedJournalVersions()
        {
            if (ScalarInt("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'goose_db_version'") == 0)
                return [];
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT version_id FROM goose_db_version WHERE is_applied = true AND version_id > 0 ORDER BY version_id";
            using var reader = command.ExecuteReader();
            var rows = new List<long>();
            while (reader.Read())
                rows.Add(reader.GetInt64(0));
            return rows;
        }

        public void Dispose()
        {
            NpgsqlConnection.ClearAllPools();
            try
            {
                using var admin = OpenConnection("postgres");
                admin.Open();
                ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
            }
            catch (DbException)
            {
                // The scratch database is disposable; a failed cleanup is visible in the next run's provision.
            }
        }

        private static DbConnection OpenConnection(string database) => new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(PostgresContainer.ConnectionString) { Database = database, Pooling = false }.ConnectionString);

        private static void ExecuteOn(DbConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    [SqlTable("stock")]
    private sealed class GooseLiveStockBase
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    private sealed class GooseLiveStockExpanded
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.Column("note")]
        public string? Note { get; set; }
    }
}
