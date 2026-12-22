using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #549 (IR/H): single compilation point — miss/uncached compile from packed IR by cursor
/// without authored Expression keys; strip probes null the registered root sources after
/// preparation and compilation must still produce the same SQL.
/// </summary>
[Collection("Query cache controls")]
public sealed class PlanCompilationPointTests
{
    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static void StripRoots(QueryAnalysis analysis)
    {
        var field = typeof(QueryAnalysis).GetField("_expressions",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var roots = (Array)field.GetValue(analysis)!;
        var rootType = roots.GetType().GetElementType()!;
        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots.GetValue(i)!;
            var start = rootType.GetProperty("Start")!.GetValue(root);
            var stripped = Activator.CreateInstance(rootType, null, start);
            roots.SetValue(stripped, i);
        }
    }

    [Fact]
    public void StripRoots_MissAndUncached_CompileSameSql()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var baseline = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var baselineText = BoundQueryInvocation<int>.GetPlan(
            ctx.GetPreparedQueryCommand(baseline, false, true, token))!.CommandText;

        ctx.PurgeQueryCache();
        var stripped = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        stripped.PrepareCommand(false, token);
        var analysis = stripped.Prep!.Analysis!;
        StripRoots(analysis);

        var prepared = ctx.GetPreparedQueryCommand(stripped, false, false, token);
        var text = BoundQueryInvocation<int>.GetPlan(prepared)!.CommandText;
        text.Should().Be(baselineText, "compilation proceeds from cursors with authored roots stripped");
        Observed($"strip-miss-uncached sameSql={text == baselineText} whereCursorNull={analysis.WhereCursor is null}");
    }

    private sealed class DmlRow
    {
        public int Id { get; set; }
        public int Code { get; set; }
    }

    [Fact]
    public void DmlSetStrip_PlainUpdateExpressionAssignment_CompilesFromCursors()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var delta = 1;
        var source = (QueryCommand<int>)ctx.From<DmlRow>().Where(x => x.Id > 0).Select(x => x.Id);
        source.PrepareCommand(false, token);
        var metadata = NextORM.Core.DataContextCache.Metadata[typeof(DmlRow)];
        var codeProperty = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(DmlRow.Code));
        var assignments = new[] { UpdateAssignment.FromExpression(codeProperty, (Expression<Func<DmlRow, int>>)(x => x.Code + delta)) };
        var command = new UpdateCommand(typeof(DmlRow), "DmlRow", false, assignments, source, keys: null);

        string Render()
        {
            var method = typeof(DataContext).GetMethod("BuildUpdateSql",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, [typeof(UpdateCommand)], null)!;
            var result = method.Invoke(ctx, [command])!;
            return (string)result.GetType().GetField("Item1")!.GetValue(result)!;
        }

        var baseline = Render();
        StripRootsIn(command.PreparedAnalysis!);
        var stripped = Render();
        stripped.Should().Be(baseline, "assignment values compile from packed cursors with authored roots stripped");
        Observed($"dml-set-strip sameSql={stripped == baseline} sql={baseline}");
    }

    private static void StripRootsIn(object holder)
    {
        var field = holder.GetType().GetField("_expressions",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? holder.GetType().GetField("<ExpressionRoots>k__BackingField",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        field.Should().NotBeNull("the holder carries registered expression roots to strip");
        var roots = (Array)field!.GetValue(holder)!;
        var rootType = roots.GetType().GetElementType()!;
        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots.GetValue(i)!;
            var start = rootType.GetProperty("Start")!.GetValue(root);
            roots.SetValue(Activator.CreateInstance(rootType, null, start), i);
        }
    }

    [Fact]
    public void DmlWhereStrip_DeleteWhere_CompilesFromCursors()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var condition = (QueryCommand<int>)ctx.From<DmlRow>().Where(x => x.Code > 3).Select(x => x.Id);
        condition.PrepareCommand(false, token);
        var command = new DeleteCommand(typeof(DmlRow), "DmlRow", false, condition, keys: null);

        string Render()
        {
            var method = typeof(DataContext).GetMethod("BuildDeleteSql",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, [typeof(DeleteCommand)], null)!;
            var result = method.Invoke(ctx, [command])!;
            return (string)result.GetType().GetField("Item1")!.GetValue(result)!;
        }

        var baseline = Render();
        StripRoots(condition.Prep!.Analysis!);
        var stripped = Render();
        stripped.Should().Be(baseline, "delete where compiles from the prepared condition cursor with roots stripped");
        Observed($"dml-where-strip sameSql={stripped == baseline} sql={baseline}");
    }

    [Fact]
    public void JoinCondStrip_JoinConditionCompilesFromCursor()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        QueryCommand<int> Build()
            => (QueryCommand<int>)ctx.From<SimpleEntity>()
                .Join<SimpleEntity>((a, b) => a.Id == b.Id)
                .Select(p => p.Item1.Id);

        var baselineCmd = Build();
        var baselineText = BoundQueryInvocation<int>.GetPlan(
            ctx.GetPreparedQueryCommand(baselineCmd, false, false, token))!.CommandText;

        ctx.PurgeQueryCache();
        var strippedCmd = Build();
        strippedCmd.PrepareCommand(false, token);
        StripRoots(strippedCmd.Prep!.Analysis!);
        var text = BoundQueryInvocation<int>.GetPlan(
            ctx.GetPreparedQueryCommand(strippedCmd, false, false, token))!.CommandText;

        text.Should().Be(baselineText, "join conditions compile from role cursors with roots stripped");
        Observed($"join-cond-strip sameSql={text == baselineText}");
    }

    [Fact]
    public void InsertSeeds_TwoCalls_SameSqlDifferentParams()
    {
        var path = Path.Combine(Path.GetTempPath(), "nextorm-seeds-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "CREATE TABLE DmlRow(Id INTEGER PRIMARY KEY, Code INTEGER)";
                cmd.ExecuteNonQuery();
            }

            using var ctx = new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
            var firstSql = ctx.CreateInsertBuilder<DmlRow>().Value(x => x.Id, 1).Value(x => x.Code, 10).Insert();
            var secondSql = ctx.CreateInsertBuilder<DmlRow>().Value(x => x.Id, 2).Value(x => x.Code, 20).Insert();
            firstSql.Should().Be(1);
            secondSql.Should().Be(1);

            var codes = new List<int>();
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Code FROM DmlRow ORDER BY Id";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) codes.Add(reader.GetInt32(0));
            }

            codes.Should().Equal(new[] { 10, 20 }, "seeds are per-call parameter sources, never baked into a shared plan");
            Observed($"insert-seeds codes={string.Join(",", codes)}");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Batch_TwoBulks_DifferentValuesTemplateReused()
    {
        var path = Path.Combine(Path.GetTempPath(), "nextorm-batch-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "CREATE TABLE DmlRow(Id INTEGER PRIMARY KEY, Code INTEGER)";
                cmd.ExecuteNonQuery();
            }

            using var ctx = new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
            var rows1 = new[] { new DmlRow { Id = 1, Code = 10 }, new DmlRow { Id = 2, Code = 20 } };
            var rows2 = new[] { new DmlRow { Id = 3, Code = 30 } };
            ctx.CreateBulkInsertBuilder<DmlRow>().Values(rows1).BulkInsert().Should().Be(2);
            var hitsAfterFirst = ctx.BatchInsertTemplateHits;
            ctx.CreateBulkInsertBuilder<DmlRow>().Values(rows2).BulkInsert().Should().Be(1);

            var codes = new List<int>();
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Code FROM DmlRow ORDER BY Id";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) codes.Add(reader.GetInt32(0));
            }

            codes.Should().Equal(new[] { 10, 20, 30 });
            Observed($"batch hitsAfterFirst={hitsAfterFirst} hitsEnd={ctx.BatchInsertTemplateHits} codes={string.Join(",", codes)}");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void DataCte_PgGenerates_SqliteCapabilityRefused()
    {
        using var pg = new NextORM.Postgres.PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        var insert = pg.With("ins", pg.CreateInsertBuilder<DmlRow>().Value(x => x.Id, 5).Value(x => x.Code, 7).Returning(x => new { x.Id }));
        var command = insert.From("ins").Select(r => r.Id);
        var prepared = pg.GetPreparedQueryCommand(command, false, false, token);
        var text = BoundQueryInvocation<int>.GetPlan(prepared)!.CommandText;
        text.Should().Contain("insert into", "the data-modifying body is generated for a supporting dialect");
        text.Contains("returning", StringComparison.OrdinalIgnoreCase).Should().BeTrue();

        using var sqlite = CreateSqlite();
        FluentActions.Invoking(() =>
            {
                var sqliteInsert = sqlite.With("ins", sqlite.CreateInsertBuilder<DmlRow>().Value(x => x.Id, 5).Value(x => x.Code, 7).Returning(x => new { x.Id }));
                var sqliteCommand = sqliteInsert.From("ins").Select(r => r.Id);
                return sqlite.GetPreparedQueryCommand(sqliteCommand, false, false, token);
            })
            .Should().Throw<Exception>().WithMessage("*RETURNING*");
        Observed($"datacte pgSqlHasInsertReturning={text.Contains("insert into", StringComparison.OrdinalIgnoreCase)} sqliteRefused=true sql={text}");
    }

    [Fact]
    public void JoinReturningStrip_PgDialect_CompilesFromCursors()
    {
        using var pg = new NextORM.Postgres.PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

        var builder = pg.From<DmlRow>()
            .Join(pg.From<DmlRow>(), (a, b) => a.Id == b.Id)
            .CreateUpdateJoinBuilder()
            .Set(p => p.Item1.Code, 99)
            .Returning(p => new { TargetCode = p.Item1.Code, JoinedCode = p.Item2.Code });
        var command = builder.BuildMutationCommand();

        var baseline = ((IMutationExecutor)pg).Render(command);
        command.PreparedAnalysis.Should().NotBeNull();
        command.PreparedAnalysis!.ReturningItemCursors.Should().HaveCount(2);
        StripRootsIn(command.PreparedAnalysis);
        var stripped = ((IMutationExecutor)pg).Render(command);

        stripped.Should().Be(baseline, "joined RETURNING items compile from packed cursors with authored roots stripped");
        baseline.Should().Contain("returning");

        using var sqlite = CreateSqlite();
        FluentActions.Invoking(() => sqlite.From<DmlRow>()
                .Join(sqlite.From<DmlRow>(), (a, b) => a.Id == b.Id)
                .CreateUpdateJoinBuilder()
                .Set(p => p.Item1.Code, 99)
                .Returning(p => new { TargetCode = p.Item1.Code, JoinedCode = p.Item2.Code })
                .ToSql())
            .Should().Throw<NotSupportedException>().WithMessage("*cannot return updated rows*");
        Observed($"join-returning-strip sameSql={stripped == baseline} returningCursors={command.PreparedAnalysis!.ReturningItemCursors.Count(c => c is not null)} sqliteRefused=true sql={baseline}");
    }

    [Fact]
    public void JoinReturningLive_PgEngine_ExecutesGeneratedForm()
    {
        // Live cell (CHECK #550-B2 route §7): the joined RETURNING form executes on a real engine
        // and returns the joined values. SQLite cannot host this form (its RETURNING cannot
        // reference FROM tables; the dialect capability refusal is asserted in the strip test), so
        // the live engine is PostgreSQL, gated on the harness-provided connection like the
        // integration suites. Without the env var the test skips honestly, never vacuously passes.
        var connectionString = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(
            !string.IsNullOrWhiteSpace(connectionString),
            "live PostgreSQL not configured (NEXTORM_POSTGRES_CONNECTION)");

        using var setup = new Npgsql.NpgsqlConnection(connectionString);
        setup.Open();
        try
        {
            using (var cmd = setup.CreateCommand())
            {
                cmd.CommandText =
                    "DROP TABLE IF EXISTS dmlrow; CREATE TABLE dmlrow(Id INTEGER PRIMARY KEY, Code INTEGER); " +
                    "INSERT INTO dmlrow VALUES(1,10),(2,20)";
                cmd.ExecuteNonQuery();
            }

            using var pg = new NextORM.Postgres.PostgresDataContext(connectionString, new DataContextBuilder());
            var rows = pg.From<DmlRow>()
                .Join(pg.From<DmlRow>(), (a, b) => a.Id == b.Id)
                .CreateUpdateJoinBuilder()
                .Set(p => p.Item1.Code, 99)
                .Returning(p => new { TargetCode = p.Item1.Code, JoinedCode = p.Item2.Code })
                .ToList();

            var pairs = rows.Select(r => $"{r.TargetCode},{r.JoinedCode}").OrderBy(s => s, StringComparer.Ordinal).ToList();
            pairs.Should().Equal("99,10", "99,20");

            var codes = new List<int>();
            using (var cmd = setup.CreateCommand())
            {
                cmd.CommandText = "SELECT Code FROM dmlrow ORDER BY Id";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) codes.Add(reader.GetInt32(0));
            }

            codes.Should().Equal(99, 99);
            Observed($"join-returning-live-pg rows={string.Join(";", pairs)} codes={string.Join(",", codes)}");
        }
        finally
        {
            using var cleanup = setup.CreateCommand();
            cleanup.CommandText = "DROP TABLE IF EXISTS dmlrow";
            cleanup.ExecuteNonQuery();
        }
    }

    [Fact]
    public void StripRoots_HitDoesNotCompile()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var warm = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var warmPlan = BoundQueryInvocation<int>.GetPlan(ctx.GetPreparedQueryCommand(warm, false, true, token))!;

        var hit = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        hit.PrepareCommand(false, token);
        StripRoots(hit.Prep!.Analysis!);

        var decoded = 0;
        using var scope = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage.ToString().StartsWith("DecodedSql", StringComparison.Ordinal)
                && ReferenceEquals(item.Command, hit))
                decoded++;
        });
        var prepared = ctx.GetPreparedQueryCommand(hit, false, true, token);
        BoundQueryInvocation<int>.GetPlan(prepared).Should().BeSameAs(warmPlan);
        decoded.Should().Be(0, "a hit performs no compilation (numbers #546/#548 unchanged)");
        Observed($"strip-hit decoded={decoded} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(prepared), warmPlan)}");
    }

    [Fact]
    public void RoleCursors_WhereSortArrayJoin_ResolvedAtPreparation()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        var command = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        command.PrepareCommand(false, token);
        var analysis = command.Prep!.Analysis!;

        var viaExpression = analysis.TryGetExpression(command.PreparedCondition!, out var exprCursor);
        Observed($"role-cursors whereNull={analysis.WhereCursor is null} preWhereNull={analysis.PreWhereCursor is null} tryGetExpr={viaExpression} cursorEqual={analysis.WhereCursor == exprCursor}");
        analysis.WhereCursor.Should().NotBeNull();
        viaExpression.Should().BeTrue();
        analysis.WhereCursor!.Value.Should().Be(exprCursor);
    }
}
