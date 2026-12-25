using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Globalization;
using Microsoft.Data.Sqlite;
using NextORM.AotScenarios;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.ClickHouse;
using NextORM.MariaDb;
using NextORM.MySql;
using NextORM.Postgres;
using NextORM.Sqlite;
using NextORM.SqlServer;
using Npgsql;

if (args.Length != 1)
{
    Console.Error.WriteLine("Expected the parent SQLite connection string as args[0].");
    return 2;
}

Console.WriteLine($"connection={args[0]}");
using var context = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30", new DataContextBuilder());
Run("interface-entity", () =>
{
    var ids = context.From<ISimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
    return string.Join(",", ids);
});
Run("captured-predicate", () =>
{
    var minimum = 5;
    var count = context.From<SimpleEntity>().Where(x => x.Id > minimum).Count();
    return $"minimum={minimum},count={count}";
});
Run("binding-hit-owner-change", () =>
{
    var holder = new BindingHolder { Value = 2 };
    string RunOnce() => string.Join(",", context.From<SimpleEntity>().Where(x => x.Id > holder.Value).Select(x => x.Id).ToList());
    var first = RunOnce();
    var before = BindingCounters();
    holder.Value = 5;
    var second = RunOnce();
    var after = BindingCounters();
    return $"first={first};second={second};layout={after.Item1 - before.Item1};lookup={after.Item2 - before.Item2};baked={after.Item3 - before.Item3}";
});
Run("binding-repeat-hit", () =>
{
    var holder = new BindingHolder { Value = 3 };
    string RunOnce() => string.Join(",", context.From<SimpleEntity>().Where(x => x.Id >= holder.Value && x.Id <= holder.Value).Select(x => x.Id).ToList());
    var first = RunOnce();
    holder.Value = 4;
    var second = RunOnce();
    return $"first={first};second={second}";
});
Run("binding-innull", () =>
{
    var ids = new List<int?> { 1, null, 3 };
    return string.Join(",", context.From<SimpleEntity>().Where(x => ids.Contains((int?)x.Id)).Select(x => x.Id).ToList());
});
Run("binding-prepared-batch", () =>
{
    var prepared = context.CreateBatchBuilder()
        .Query(db => db.From<SimpleEntity>().Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id))
        .Prepare();
    return $"first={string.Join(",", prepared.ToList(1))};second={string.Join(",", prepared.ToList(3))}";
});
Run("pg-streaming-cancel", () =>
{
    // #557 B2 RC-5: addressable NativeAOT scenario for defect 557-C2c-pg-streaming-cancel.
    var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    using var pg = new PostgresDataContext(route, new DataContextBuilder());
    using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_row; create table b557_aot_row (id integer primary key); insert into b557_aot_row (id) values (1), (2), (3), (4), (5)"))
    {
    }

    var prepared = pg.From<AotPgRow>()
        .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
        .OrderBy(x => x.Id)
        .Select(x => x.Id)
        .PrepareStreaming();
    using var cts = new CancellationTokenSource();
    var enumerator = prepared.ToAsyncEnumerable(pg, cts.Token, new object[] { 1 }).GetAsyncEnumerator();
    try
    {
        var received = new List<int>();
        while (received.Count < 2)
        {
            if (!enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                break;
            received.Add(enumerator.Current);
        }

        cts.Cancel();
        string outcome;
        try
        {
            enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult();
            outcome = "no-exception";
        }
        catch (OperationCanceledException)
        {
            outcome = "OperationCanceledException";
        }

        return $"received={received.Count};rowsRemaining=3;outcome={outcome}";
    }
    finally
    {
        enumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
        using var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_row");
    }
});
Run("pg-async-list-cancel", () =>
{
    // #557 B2 round-2 RC-5: started PG async-list cancelled in the buffered branch.
    var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    using var pg = new PostgresDataContext(route, new DataContextBuilder());
    using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_big; create table b557_aot_big (id integer primary key, value integer); insert into b557_aot_big select g, g from generate_series(1, 100000) g"))
    {
    }

    var prepared = pg.GetPreparedQueryCommand(
        pg.From<AotPgBigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
        false, true, CancellationToken.None);
    using var entered = new ManualResetEventSlim(false);
    using var release = new ManualResetEventSlim(false);
    pg.AddInterceptor(new PgBarrierInterceptor(entered, release));
    using var cts = new CancellationTokenSource();
    var task = Task.Run(() => prepared.ToListAsync(pg, cts.Token, new object[] { 1 }));
    string outcome;
    var started = false;
    try
    {
        if (!entered.Wait(TimeSpan.FromSeconds(30)))
            return "barrier-timeout";
        started = !task.IsCompleted;
        cts.Cancel();
    }
    finally
    {
        release.Set();
    }

    try
    {
        task.GetAwaiter().GetResult();
        outcome = "no-exception";
    }
    catch (OperationCanceledException)
    {
        outcome = "OperationCanceledException";
    }

    var intact = pg.From<AotPgBigRow>().Where(x => x.Id == 3).Select(x => x.Id).First() == 3;
    using (var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_big"))
    {
    }

    return $"started={(started ? "true" : "false")};outcome={outcome};completedResultIntact={(intact ? "true" : "false")}";
});
Run("pg-async-scalar-cancel", () =>
{
    // #557 B2 round-2 RC-5: started PG async-scalar cancelled after the value was read.
    var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    using var pg = new PostgresDataContext(route, new DataContextBuilder());
    using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_big; create table b557_aot_big (id integer primary key, value integer); insert into b557_aot_big select g, g from generate_series(1, 100000) g"))
    {
    }

    var prepared = pg.GetPreparedQueryCommand(
        pg.From<AotPgBigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
        false, true, CancellationToken.None);
    using var entered = new ManualResetEventSlim(false);
    using var release = new ManualResetEventSlim(false);
    pg.AddInterceptor(new PgBarrierInterceptor(entered, release));
    using var cts = new CancellationTokenSource();
    var task = Task.Run(() => prepared.ExecuteScalarAsync(pg, throwIfNull: true, cts.Token, new object[] { 1 }));
    string outcome;
    var started = false;
    try
    {
        if (!entered.Wait(TimeSpan.FromSeconds(30)))
            return "barrier-timeout";
        started = !task.IsCompleted;
        cts.Cancel();
    }
    finally
    {
        release.Set();
    }

    try
    {
        task.GetAwaiter().GetResult();
        outcome = "no-exception";
    }
    catch (OperationCanceledException)
    {
        outcome = "OperationCanceledException";
    }

    var intact = pg.From<AotPgBigRow>().Where(x => x.Id == 3).Select(x => x.Id).First() == 3;
    using (var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_big"))
    {
    }

    return $"started={(started ? "true" : "false")};outcome={outcome};completedResultIntact={(intact ? "true" : "false")}";
});
Run("pg-batch-lifecycle", () =>
{
    // #557 round-3 RC-5: addressable PG native batch path (BatchRunner joined/native
    // execution incl. lifecycle observer hooks) on the published binary.
    var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    using var pg = new PostgresDataContext(route, new DataContextBuilder());
    using (var setup = pg.ExecuteRaw("drop table if exists b557_aot_row; drop table if exists b557_aot_big; create table b557_aot_row (id integer primary key, value integer, name text); insert into b557_aot_row (id, value, name) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c'); create table b557_aot_big (id integer primary key, value integer); insert into b557_aot_big select g, g from generate_series(1, 100000) g"))
    {
    }

    var preparedBatch = pg.CreateBatchBuilder()
        .Update(pg.CreateUpdateBuilder<AotPgRow>()
            .Set(r => r.Value, 555)
            .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
        .AddQuery(pg.From<AotPgRow>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Value))
        .Prepare();
    var completion = preparedBatch.ExecuteAsync(new object?[] { 2 }, CancellationToken.None).GetAwaiter().GetResult();

    var preparedQuery = pg.CreateBatchBuilder()
        .Query(db => db.From<AotPgBigRow>()
            .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
            .OrderBy(x => x.Id)
            .Select(x => x.Id))
        .Prepare();
    var sawStarted = false;
    var cancelOutcome = "not-started";
    for (var attempt = 0; attempt < 10 && !sawStarted; attempt++)
    {
        using var cts = new CancellationTokenSource();
        var task = preparedQuery.ToListAsync(new object[] { 1 }, cts.Token);
        sawStarted = !task.IsCompleted;
        if (!sawStarted)
            continue;
        cts.Cancel();
        try
        {
            task.GetAwaiter().GetResult();
            cancelOutcome = "no-exception";
        }
        catch (OperationCanceledException)
        {
            cancelOutcome = "OperationCanceledException";
        }
    }

    using (var cleanup = pg.ExecuteRaw("drop table if exists b557_aot_row; drop table if exists b557_aot_big"))
    {
    }

    return $"completionRecordsAffected={completion.RecordsAffected};cancelStarted={(sawStarted ? "true" : "false")};cancelOutcome={cancelOutcome}";
});
Run("materializer-pinned-ctor", () =>
{
    var rows = context.From<IComplexEntity>().OrderBy(x => x.Id)
        .Select(x => new MatCtorDto(x.String ?? "", x.Id)).ToList();
    return string.Join(";", rows.Select(r => $"{r.Origin}:{r.Id}:{r.Name}"));
});
Run("materializer-fallback-ctor", () =>
{
    var rows = context.From<FallbackMatDto>().OrderBy(x => x.Id).Select(x => x).ToList();
    return string.Join(";", rows.Select(r => $"{r.Id}:{r.Name}"));
});
Run("materializer-dbnull-default", () =>
{
    var firstInt = context.From<IComplexEntity>().OrderBy(x => x.Id).Select(x => x.Int).FirstOrDefault();
    var nullCount = context.From<IComplexEntity>().Where(x => x.Int == null).Count();
    return $"firstInt={firstInt?.ToString() ?? "null"};nullCount={nullCount}";
});
Run("materializer-hit-reuse", () =>
{
    long Read(string name) => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    string RunOnce()
    {
        var cmd = (QueryCommand<long>)context.From<IComplexEntity>().Where(x => x.Id > 100000).Select(x => x.Id);
        var prep = context.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
        return string.Join(",", context.ToList(prep, default(ReadOnlySpan<object?>)));
    }
    context.PurgeQueryCache();
    var builds0 = Read("Builds"); var hits0 = Read("Hits");
    _ = RunOnce();
    var builds1 = Read("Builds");
    context.PurgeQueryCache();
    var rows = RunOnce();
    return $"rows=[{rows}];builds={Read("Builds") - builds0};firstBuilds={builds1 - builds0};hits={Read("Hits") - hits0}";
});
Run("scalar558-delegate", () =>
{
    // #558 B2 C06: addressable NativeAOT scenario for the changed scalar path. The marker counts
    // planner-delegate invocations (RowMaterializerCounters.Invocations via the same reflection
    // the materializer-hit-reuse scenario uses) per scalar terminal: under the #558 fix each
    // non-empty scalar read invokes the plan delegate exactly once, in JIT and NativeAOT alike.
    long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    var before = Invocations();
    var scalar = context.From<SimpleEntity>().Where(x => x.Id == 1).Select(x => x.Id).ExecuteScalar();
    var afterScalar = Invocations();
    var first = context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault();
    var afterFirst = Invocations();
    var count = context.From<SimpleEntity>().Where(x => x.Id >= 1).Count();
    var afterCount = Invocations();
    var any = context.From<SimpleEntity>().Where(x => x.Id == 1).Any();
    var afterAny = Invocations();
    return $"scalar={scalar};scalarInv={afterScalar - before};first={first};firstInv={afterFirst - afterScalar};count={count};countInv={afterCount - afterFirst};any={any};anyInv={afterAny - afterCount}";
});
Run("scalar558-async-delegate", () =>
{
    // #558 B2 round-1 C06: the async scalar path (ExecuteScalarAsync / FirstOrDefaultAsync)
    // through the plan delegate, invocation-counted per terminal.
    long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    var before = Invocations();
    var scalar = ((QueryCommand<int>)context.From<SimpleEntity>().Where(x => x.Id == 1).Select(x => x.Id))
        .ExecuteScalarAsync(CancellationToken.None).GetAwaiter().GetResult();
    var afterScalar = Invocations();
    var first = ((QueryCommand<int>)context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id))
        .FirstOrDefaultAsync(CancellationToken.None).GetAwaiter().GetResult();
    var afterFirst = Invocations();
    var count = context.From<SimpleEntity>().Where(x => x.Id >= 1).CountAsync().GetAwaiter().GetResult();
    var afterCount = Invocations();
    return $"scalar={scalar};scalarInv={afterScalar - before};first={first};firstInv={afterFirst - afterScalar};count={count};countInv={afterCount - afterFirst}";
});
Run("batch558-mapper", () =>
{
    // #558 B2 round-1 C06: batch consumption through the plan delegate (BuildBatchMapper),
    // prepared and fluent, invocation-counted during Execute/ToList.
    long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    var prepared = context.CreateBatchBuilder()
        .Query(db => db.From<SimpleEntity>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id))
        .Prepare();
    var beforePrepared = Invocations();
    var preparedRows = prepared.ToList(3);
    var afterPrepared = Invocations();
    var beforeFluent = Invocations();
    var fluentResult = context.CreateBatchBuilder()
        .AddQuery(context.From<SimpleEntity>().Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
        .Execute();
    var afterFluent = Invocations();
    return $"prepared=[{string.Join(",", preparedRows)}];preparedInv={afterPrepared - beforePrepared};fluent=[{string.Join(",", fluentResult.Read<int>())}];fluentInv={afterFluent - beforeFluent}";
});
Run("raw558-scalar-entity", () =>
{
    // #558 B3 C13: addressable NativeAOT scenario for the changed raw path. The marker counts
    // raw mapper builds (reflection over RowMaterializerCounters, same seam as
    // materializer-hit-reuse): the first scalar and the first entity raw reads each compile
    // their program in typed preparation, before any row is read.
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    var beforeScalar = Builds();
    int[] ids;
    using (var scalarResult = context.ExecuteRaw("select id from simple_entity order by id"))
        ids = scalarResult.Read<int>().ToArray();
    var afterScalar = Builds();
    var beforeEntity = Builds();
    SimpleEntity[] rows;
    using (var entityResult = context.ExecuteRaw("select id from simple_entity order by id"))
        rows = entityResult.Read<SimpleEntity>().ToArray();
    var afterEntity = Builds();
    return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
});
Run("raw558-pg-record", () =>
{
    // #558 B3 round-1 C13: PG anonymous ROW + named composite on the changed raw path.
    var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using var pg = new PostgresDataContext(route, new DataContextBuilder());
    var beforeRow = Builds();
    Tuple<int, string> row;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text) as v"))
        row = result.Read<Tuple<int, string>>()[0];
    var afterRow = Builds();
    var beforeRow3 = Builds();
    Tuple<int, string, int> row3;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer) as v"))
        row3 = result.Read<Tuple<int, string, int>>()[0];
    var afterRow3 = Builds();
    var beforeRow4 = Builds();
    Tuple<int, string, int, bool> row4;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean) as v"))
        row4 = result.Read<Tuple<int, string, int, bool>>()[0];
    var afterRow4 = Builds();
    var beforeRow5 = Builds();
    Tuple<int, string, int, bool, long> row5;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint) as v"))
        row5 = result.Read<Tuple<int, string, int, bool, long>>()[0];
    var afterRow5 = Builds();
    var beforeRow6 = Builds();
    Tuple<int, string, int, bool, long, decimal> row6;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint, 2.5::numeric) as v"))
        row6 = result.Read<Tuple<int, string, int, bool, long, decimal>>()[0];
    var afterRow6 = Builds();
    var beforeRow7 = Builds();
    Tuple<int, string, int, bool, long, decimal, Guid> row7;
    using (var result = pg.ExecuteRaw("select row(7::integer, 'x'::text, 3::integer, true::boolean, 4000000000::bigint, 2.5::numeric, '11111111-2222-3333-4444-555555555555'::uuid) as v"))
        row7 = result.Read<Tuple<int, string, int, bool, long, decimal, Guid>>()[0];
    var afterRow7 = Builds();
    var beforeRow1 = Builds();
    Tuple<int> row1;
    using (var result = pg.ExecuteRaw("select row(7::integer) as v"))
        row1 = result.Read<Tuple<int>>()[0];
    var afterRow1 = Builds();
    // Named composite registration (NpgsqlDataSourceBuilder.MapComposite) is
    // RequiresDynamicCode (IL3050 error at publish) and therefore not reachable in a
    // NativeAOT binary by construction; that configuration is N/A native (see handoff).
    return $"row={row.Item1},{row.Item2};rowBuilds={afterRow - beforeRow};row3={row3.Item1},{row3.Item2},{row3.Item3};row3Builds={afterRow3 - beforeRow3};row4={row4.Item1},{row4.Item2},{row4.Item3},{row4.Item4};row4Builds={afterRow4 - beforeRow4};row5={row5.Item1},{row5.Item2},{row5.Item3},{row5.Item4},{row5.Item5};row5Builds={afterRow5 - beforeRow5};row6={row6.Item1},{row6.Item2},{row6.Item3},{row6.Item4},{row6.Item5},{row6.Item6.ToString(System.Globalization.CultureInfo.InvariantCulture)};row6Builds={afterRow6 - beforeRow6};row7={row7.Item1},{row7.Item2},{row7.Item3},{row7.Item4},{row7.Item5},{row7.Item6.ToString(System.Globalization.CultureInfo.InvariantCulture)},{row7.Item7};row7Builds={afterRow7 - beforeRow7};row1={row1.Item1};row1Builds={afterRow1 - beforeRow1}";
});
Run("raw558-lazy-cursor", () =>
{
    // #558 B3 round-1 C13: lazy ReadAsync and async cursor consumption on the changed raw path.
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    var beforeLazy = Builds();
    var lazyIds = new List<int>();
    using (var result = context.ExecuteRaw("select id from simple_entity order by id"))
    {
        var lazyEnumerator = result.ReadAsync<int>().GetAsyncEnumerator();
        try
        {
            while (lazyEnumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                lazyIds.Add(lazyEnumerator.Current);
        }
        finally
        {
            lazyEnumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
    var afterLazy = Builds();
    var beforeCursor = Builds();
    var cursorIds = new List<int>();
    using (var result = context.ExecuteRaw("select id from simple_entity order by id"))
    {
        foreach (var set in result)
        {
            var cursorEnumerator = set.ReadAsync<int>().GetAsyncEnumerator();
            try
            {
                while (cursorEnumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                    cursorIds.Add(cursorEnumerator.Current);
            }
            finally
            {
                cursorEnumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
    }
    var afterCursor = Builds();
    return $"lazy=[{string.Join(",", lazyIds)}];lazyBuilds={afterLazy - beforeLazy};cursor=[{string.Join(",", cursorIds)}];cursorBuilds={afterCursor - beforeCursor}";
});
Run("raw558-char-scalar", () =>
{
    // Round 12: char scalar through the compiled program (SQLite runner context).
    long Invocations() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Invocations", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using (var s1 = context.ExecuteRaw("drop table if exists b558rawn_char")) { }
    using (var s2 = context.ExecuteRaw("create table b558rawn_char (id integer primary key, code text)")) { }
    using (var s3 = context.ExecuteRaw("insert into b558rawn_char (id, code) values (1, 'x'), (2, 'y')")) { }
    var before = Invocations();
    var first = context.From<Raw558CharRow>().OrderBy(x => x.Id).Select(x => x.Code).First();
    var after = Invocations();
    return $"char={first};invocations={after - before}";
});
Run("raw558-mssql", () =>
{
    // Round-8 task 2: env-gated native probe of the changed raw path on SQL Server.
    var route = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using var ms = new SqlServerDataContext(route, new DataContextBuilder());
    using (var s1 = ms.ExecuteRaw("if object_id('b558rawn_ms') is not null drop table b558rawn_ms")) { }
    using (var s2 = ms.ExecuteRaw("create table b558rawn_ms (id int primary key, value int, name nvarchar(100))")) { }
    using (var s3 = ms.ExecuteRaw("insert into b558rawn_ms (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
    var beforeScalar = Builds();
    int[] ids;
    using (var result = ms.ExecuteRaw("select id from b558rawn_ms order by id"))
        ids = result.Read<int>().ToArray();
    var afterScalar = Builds();
    var beforeEntity = Builds();
    Raw558MsRow[] rows;
    using (var result = ms.ExecuteRaw("select id, name from b558rawn_ms order by id"))
        rows = result.Read<Raw558MsRow>().ToArray();
    var afterEntity = Builds();
    return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
});
Run("raw558-mysql", () =>
{
    var route = Environment.GetEnvironmentVariable("NEXTORM_MYSQL_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using var my = new MySqlDataContext(route, new DataContextBuilder());
    using (var s1 = my.ExecuteRaw("drop table if exists b558rawn_my")) { }
    using (var s2 = my.ExecuteRaw("create table b558rawn_my (id int primary key, value int, name text)")) { }
    using (var s3 = my.ExecuteRaw("insert into b558rawn_my (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
    var beforeScalar = Builds();
    int[] ids;
    using (var result = my.ExecuteRaw("select id from b558rawn_my order by id"))
        ids = result.Read<int>().ToArray();
    var afterScalar = Builds();
    var beforeEntity = Builds();
    Raw558MyRow[] rows;
    using (var result = my.ExecuteRaw("select id, name from b558rawn_my order by id"))
        rows = result.Read<Raw558MyRow>().ToArray();
    var afterEntity = Builds();
    return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
});
Run("raw558-mariadb", () =>
{
    var route = Environment.GetEnvironmentVariable("NEXTORM_MARIADB_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using var maria = new MariaDbDataContext(route, new DataContextBuilder());
    using (var s1 = maria.ExecuteRaw("drop table if exists b558rawn_maria")) { }
    using (var s2 = maria.ExecuteRaw("create table b558rawn_maria (id int primary key, value int, name text)")) { }
    using (var s3 = maria.ExecuteRaw("insert into b558rawn_maria (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
    var beforeScalar = Builds();
    int[] ids;
    using (var result = maria.ExecuteRaw("select id from b558rawn_maria order by id"))
        ids = result.Read<int>().ToArray();
    var afterScalar = Builds();
    var beforeEntity = Builds();
    Raw558MariaRow[] rows;
    using (var result = maria.ExecuteRaw("select id, name from b558rawn_maria order by id"))
        rows = result.Read<Raw558MariaRow>().ToArray();
    var afterEntity = Builds();
    return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
});
Run("raw558-clickhouse", () =>
{
    var route = Environment.GetEnvironmentVariable("NEXTORM_CLICKHOUSE_CONNECTION");
    if (string.IsNullOrWhiteSpace(route))
        return "skipped-no-route";
    long Builds() => (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Builds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!
        + (long)typeof(Parameter).Assembly.GetType("NextORM.Core.RowMaterializerCounters")!
        .GetField("Rebuilds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    using var ch = new ClickHouseDataContext(route, new DataContextBuilder());
    using (var s1 = ch.ExecuteRaw("drop table if exists b558rawn_ch")) { }
    using (var s2 = ch.ExecuteRaw("create table b558rawn_ch (id Int32, value Int32, name Nullable(String)) engine = Memory")) { }
    using (var s3 = ch.ExecuteRaw("insert into b558rawn_ch (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')")) { }
    var beforeScalar = Builds();
    int[] ids;
    using (var result = ch.ExecuteRaw("select id from b558rawn_ch order by id"))
        ids = result.Read<int>().ToArray();
    var afterScalar = Builds();
    var beforeEntity = Builds();
    Raw558ChRow[] rows;
    using (var result = ch.ExecuteRaw("select id, name from b558rawn_ch order by id"))
        rows = result.Read<Raw558ChRow>().ToArray();
    var afterEntity = Builds();
    return $"ids={string.Join(",", ids)};scalarBuilds={afterScalar - beforeScalar};rows={rows.Length};entityBuilds={afterEntity - beforeEntity}";
});
try
{
    var probeDelegate = System.Linq.Expressions.Expression.Lambda<Func<int>>(() => 1).Compile();
    Console.WriteLine($"compile-fallback=delegate={probeDelegate.GetType().FullName}");
}
catch (Exception ex)
{
    Console.WriteLine($"compile-fallback=exception={ex.GetType().FullName}");
}
Run("publish-miss-hit", () =>
{
    // #554 round 3 (554-native-hit-set остаток): lookup/publish are observed via
    // the PUBLIC preparation interceptor (CacheProbe/Publication events recorded
    // by the planner around Search/Set) — no store-size delta as proof. The hit
    // call carries hitLayout=1 (layout bind origin) AND publishDelta=0 in the
    // same call; the Cache=false recompilation control in the same batch reads
    // lookup/publish/layout all zero with a DbPrepared wrapper (discovery inv2/inv3).
    var counter = new CountingPrepInterceptor();
    using var pctx = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30",
        new DataContextBuilder().AddPreparationInterceptor(counter));
    pctx.PurgeQueryCache();
    var box = new CountingBox();
    var cmd1 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
    var (p0, u0) = (counter.Probes, counter.Publications);
    var baked0 = BindingCounters().Item3;
    _ = pctx.GetPreparedQueryCommand(cmd1, false, true, CancellationToken.None);
    var missPublish = counter.Publications - u0;
    var missBaked = BindingCounters().Item3 - baked0;
    var cmd2 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
    var (p1, u1) = (counter.Probes, counter.Publications);
    var layout0 = BindingCounters().Item1;
    var prep2 = pctx.GetPreparedQueryCommand(cmd2, false, true, CancellationToken.None);
    var hitLookup = counter.Probes - p1;
    var hitPublish = counter.Publications - u1;
    var hitLayout = BindingCounters().Item1 - layout0;
    var hitBound = IsBound(prep2) ? 1 : 0;
    var cmd3 = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
    cmd3.Cache = false;
    var (p2, u2) = (counter.Probes, counter.Publications);
    var layoutPre = BindingCounters().Item1;
    var prep3 = pctx.GetPreparedQueryCommand(cmd3, false, true, CancellationToken.None);
    var recompLookup = counter.Probes - p2;
    var recompPublish = counter.Publications - u2;
    var recompLayout = BindingCounters().Item1 - layoutPre;
    var recompBound = IsBound(prep3) ? 1 : 0;
    return $"missPublish={missPublish};missBaked={missBaked};hitLookup={hitLookup};hitPublish={hitPublish};hitLayout={hitLayout};hitBound={hitBound};recompileLookup={recompLookup};recompilePublish={recompPublish};recompileLayout={recompLayout};recompileBound={recompBound}";
});
Run("publish-cachefalse", () =>
{
    var counter = new CountingPrepInterceptor();
    using var pctx = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30",
        new DataContextBuilder().AddPreparationInterceptor(counter));
    pctx.PurgeQueryCache();
    var box = new CountingBox();
    var cmd = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
    cmd.Cache = false;
    var (p0, u0) = (counter.Probes, counter.Publications);
    var r0 = box.Reads;
    var layout0 = BindingCounters().Item1;
    var prep = pctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
    return $"publish={counter.Publications - u0};lookup={counter.Probes - p0};cacheAfter={cmd.Cache};getterReads={box.Reads - r0};layout={BindingCounters().Item1 - layout0};bound={(IsBound(prep) ? 1 : 0)}";
});
Run("publish-datacte", () =>
{
    // PG prepare-only against a placeholder endpoint (supported DataCTE form,
    // prepare only — no execution, no connection): the data-modifying CTE must
    // reach neither Search nor Set (lookupDelta=0 AND publishDelta=0 per call,
    // round 3) while an ordinary CTE read in the same scenario probes once,
    // publishes, then hits. Lookup/publish observed via the public preparation
    // interceptor (CacheProbe/Publication), not store size.
    var pgCounter = new CountingPrepInterceptor();
    using var pg = new PostgresDataContext(
        "Host=localhost;Port=5432;Database=nextorm;Username=nextorm;Password=nextorm",
        new DataContextBuilder().AddPreparationInterceptor(pgCounter));
    pg.PurgeQueryCache();
    var box = new CountingBox();
    QueryCommand<int> DataCte()
    {
        var insert = pg.With("ins", pg.CreateInsertBuilder<SimpleEntity>()
            .Value(x => x.Id, 5)
            .Returning(x => new { x.Id }));
        return (QueryCommand<int>)insert.From("ins").Where(r => r.Id > box.Value).Select(r => r.Id);
    }
    QueryCommand<int> CteRead()
    {
        var body = pg.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        return (QueryCommand<int>)pg.With("recent", body).From("recent").Select(t => t["id"].AsInt);
    }
    var dc1 = DataCte();
    var (p0, u0) = (pgCounter.Probes, pgCounter.Publications);
    var preDc1 = box.Reads;
    _ = pg.GetPreparedQueryCommand(dc1, false, true, CancellationToken.None);
    var dcLookup1 = pgCounter.Probes - p0;
    var dcPublish1 = pgCounter.Publications - u0;
    var dcReads = box.Reads - preDc1;
    var dc2 = DataCte();
    var (p1, u1) = (pgCounter.Probes, pgCounter.Publications);
    _ = pg.GetPreparedQueryCommand(dc2, false, true, CancellationToken.None);
    var dcLookup2 = pgCounter.Probes - p1;
    var dcPublish2 = pgCounter.Publications - u1;
    var cr1 = CteRead();
    var (p2, u2) = (pgCounter.Probes, pgCounter.Publications);
    var preCr1 = box.Reads;
    _ = pg.GetPreparedQueryCommand(cr1, false, true, CancellationToken.None);
    var crLookup = pgCounter.Probes - p2;
    var crPublish = pgCounter.Publications - u2;
    var crReads1 = box.Reads - preCr1;
    var cr2 = CteRead();
    var (p3, u3) = (pgCounter.Probes, pgCounter.Publications);
    var preCr2 = box.Reads;
    _ = pg.GetPreparedQueryCommand(cr2, false, true, CancellationToken.None);
    return $"dataCteLookup1={dcLookup1};dataCtePublish1={dcPublish1};dataCteLookup2={dcLookup2};dataCtePublish2={dcPublish2};cteReadLookup={crLookup};cteReadPublish={crPublish};cteReadHitLookup={pgCounter.Probes - p3};cteReadHitPublish={pgCounter.Publications - u3};dcReads={dcReads};crReadsMiss={crReads1};crReadsHit={box.Reads - preCr2}";
});
Run("publish-atomic-concurrent", () =>
{
    // #555 B2 EQUAL-LIVE (AOT arm): eight threads, own contexts on the same file,
    // distinct marker thresholds, start-gate release. Publications counted by the
    // PUBLIC preparation interceptor (no store delta); rows execute live per call.
    var counter = new AtomicPrepCounter555();
    using (var purgeCtx = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30", new DataContextBuilder()))
        purgeCtx.PurgeQueryCache();
    var allIds = context.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
    const int n = 8;
    using var gate = new ManualResetEventSlim(false);
    var results = new string?[n];
    var planRefs = new object?[n];
    var tasks = new Task[n];
    for (var i = 0; i < n; i++)
    {
        var idx = i;
        tasks[idx] = Task.Run(() =>
        {
            using var c = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30",
                new DataContextBuilder().AddPreparationInterceptor(counter));
            var box = new AtomicBox555 { Value = idx };
            var cmd = (QueryCommand<int>)c.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
            gate.Wait();
            var prep = c.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
            var rows = c.ToList(prep, default(ReadOnlySpan<object?>));
            planRefs[idx] = AtomicPlanRef555.Of(prep);
            results[idx] = string.Join(",", rows);
        });
    }
    gate.Set();
    Task.WaitAll(tasks);
    var capturedPublishTotal = counter.Publications;
    var samePlanCaptured = planRefs.All(pr => ReferenceEquals(pr, planRefs[0]));
    var rowsOk = true;
    for (var i = 0; i < n; i++)
    {
        var expected = string.Join(",", allIds.Where(id => id > i));
        if (results[i] != expected)
            rowsOk = false;
    }
    using (var purgeCtx2 = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30", new DataContextBuilder()))
        purgeCtx2.PurgeQueryCache();
    var literalRefs = new object?[4];
    var literalBound = 0;
    var litPub0 = counter.Publications;
    var litTasks = new Task[4];
    for (var i = 0; i < 4; i++)
    {
        var idx = i;
        litTasks[idx] = Task.Run(() =>
        {
            using var c = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30",
                new DataContextBuilder().AddPreparationInterceptor(counter));
            var cmd = (QueryCommand<int>)c.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
            var prep = c.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
            if (prep.GetType().Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal))
                Interlocked.Increment(ref literalBound);
            literalRefs[idx] = prep;
        });
    }
    Task.WaitAll(litTasks);
    var literalSamePlan = literalRefs.All(p => ReferenceEquals(p, literalRefs[0]));
    var literalPublishTotal = counter.Publications - litPub0;
    return $"n={n};publishTotal={capturedPublishTotal};rowsOk={rowsOk};samePlanCaptured={samePlanCaptured};literalSamePlan={literalSamePlan};literalPublishTotal={literalPublishTotal};literalBound={literalBound};values={string.Join("|", results)}";
});
Run("publish-purge-republish", () =>
{
    // #555 B2 PURGE-NEXT + RC-2 (AOT arm): publish -> purge -> republish ->
    // equal repeat hits without a second publication. Literal forms make the
    // prepared object the plan itself (public holder identity, no reflection);
    // per-call deltas via the public preparation interceptor.
    var counter = new AtomicPrepCounter555();
    using var pctx = new SqliteDataContext($"Data Source='{args[0]}';Default Timeout=30",
        new DataContextBuilder().AddPreparationInterceptor(counter));
    pctx.PurgeQueryCache();
    var cmdA = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 2).Select(x => x.Id);
    var u0 = counter.Publications;
    var prepA = pctx.GetPreparedQueryCommand(cmdA, false, true, CancellationToken.None);
    var publishA = counter.Publications - u0;
    var rowsA = string.Join(",", pctx.ToList(prepA, default(ReadOnlySpan<object?>)));
    pctx.PurgeQueryCache();
    var cmdB = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
    var u1 = counter.Publications;
    var prepB = pctx.GetPreparedQueryCommand(cmdB, false, true, CancellationToken.None);
    var publishB = counter.Publications - u1;
    var rowsB = string.Join(",", pctx.ToList(prepB, default(ReadOnlySpan<object?>)));
    var cmdC = (QueryCommand<int>)pctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
    var u2 = counter.Publications;
    var prepC = pctx.GetPreparedQueryCommand(cmdC, false, true, CancellationToken.None);
    var publishC = counter.Publications - u2;
    var rowsC = string.Join(",", pctx.ToList(prepC, default(ReadOnlySpan<object?>)));
    return $"publishA={publishA};publishB={publishB};publishC={publishC};sameRefBC={ReferenceEquals(prepB, prepC)};rowsA={rowsA};rowsB={rowsB};rowsC={rowsC}";
});
Run("anonymous-projection", () =>
{
    var rows = context.From<IComplexEntity>().OrderBy(x => x.Id).Select(x => new { x.Id, x.String }).ToList();
    return string.Join(";", rows.Select(row => $"id={row.Id},string={row.String}"));
});
Run("nullable-scalar", () =>
{
    var values = context.From<IComplexEntity>().OrderBy(x => x.Id).Select(x => x.Int).ToList();
    return string.Join(",", values.Select(value => value?.ToString() ?? "null"));
});
Run("sqlite-json", () =>
{
    var value = context.From<SimpleEntity>().Where(x => x.Id == 1)
        .Select(x => new
        {
            Extract = SqlFunctions.Sqlite.json_extract<string>("{\"a\":\"hello\"}", "$.a"),
            Text = SqlFunctions.Sqlite.json_get_text("{\"a\":\"hello\"}", "$.a")
        }).First();
    return $"extract={value.Extract},text={value.Text}";
});
Run("aot-numeric-operator", () =>
{
    // Regression gate for the decimal-operator defect reported by the AOT probes (issue #370, 2026-11-12
    // comments): the pipeline rebuilds binary nodes from operands whose types are only known at run time,
    // and Expression.MakeBinary resolves a decimal operator through reflection. If the trimmer removed
    // the operators, this build throws — so the scenario fails and the native harness reports it.
    var left = System.Linq.Expressions.Expression.Parameter(typeof(decimal?), "a");
    var right = System.Linq.Expressions.Expression.Parameter(typeof(decimal?), "b");
    var body = System.Linq.Expressions.Expression.MakeBinary(
        System.Linq.Expressions.ExpressionType.Divide, left, right);
    var divide = System.Linq.Expressions.Expression
        .Lambda<Func<decimal?, decimal?, decimal?>>(body, left, right)
        .Compile();
    return $"decimalOperatorResolution=available;divide={divide(3m, 2m)?.ToString() ?? "null"}";
});
Run("groupby-aggregates", () =>
{
    var groups = context.From<IComplexEntity>().GroupBy(x => x.Int)
        .Having(g => SqlFunctions.Sql.count() > 1)
        .Select(g => new { g.Int, Count = SqlFunctions.Sql.count(), Sum = SqlFunctions.Sql.sum(g.Id) })
        .ToList();
    return string.Join(";", groups.Select(group => $"int={group.Int?.ToString() ?? "null"},count={group.Count},sum={group.Sum}"));
});
Run("selectgroup-keyed", () =>
{
    // Regression gate for the class-3 defect in the AOT probes (issue #370, 2026-11-12 comments): the
    // packaged SelectGroup infers its GROUP BY keys at preparation and used to wrap each key body in the
    // non-generic Expression.Lambda, which closes Expression<Func<TEntity, TKey>> at run time — a
    // generic instantiation NativeAOT never sees. The delegate type is now closed by the compile-time
    // entity type. If the run-time close comes back, this scenario throws on a native publish.
    var groups = context.From<IComplexEntity>()
        .SelectGroup(x => new { x.Int, Count = SqlFunctions.Sql.count() })
        .ToList();
    return string.Join(";", groups
        .OrderBy(group => group.Int is null ? 1 : 0)
        .ThenBy(group => group.Int)
        .Select(group => $"int={group.Int?.ToString() ?? "null"},count={group.Count}"));
});
Run("selectgroup-having", () =>
{
    // Same gate for the SelectGroupHaving path: the condition is rebound onto the source entity, and
    // both the rebind and the HAVING combination used to close Expression<Func<TEntity, bool>> at run
    // time. The delegate type is now closed by the compile-time entity type.
    var groups = context.From<IComplexEntity>()
        .SelectGroupHaving(
            x => new { x.Int, Count = SqlFunctions.Sql.count() },
            result => result.Count > 1)
        .ToList();
    return string.Join(";", groups
        .OrderBy(group => group.Int is null ? 1 : 0)
        .ThenBy(group => group.Int)
        .Select(group => $"int={group.Int?.ToString() ?? "null"},count={group.Count}"));
});
Run("extreme-min", () =>
{
    // Native/JIT comparator for the packaged extreme-row component: the globally minimal row of the
    // seeded simple_entity rows.
    var rows = context.From<SimpleEntity>()
        .SelectWhereMin(row => row.Id)
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
});
Run("extreme-max", () =>
{
    var rows = context.From<SimpleEntity>()
        .SelectWhereMax(row => row.Id)
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
});
Run("extreme-group", () =>
{
    // Per-group extreme rows: one row per parity group of the seeded ids.
    var rows = context.From<SimpleEntity>()
        .SelectWhereMin(row => row.Id, groupBy: row => row.Id % 2)
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => row.Id));
});
Run("correlated-any", () =>
{
    // Correlated subquery: the inner query references the outer row's Id. Regression gate for the
    // outer-reference marker defect (#370 S11): the marker node is non-generic, so building it never
    // resolves a constructor or property of a type closed at run time.
    var ids = context.From<SimpleEntity>()
        .Where(row => context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Any())
        .OrderBy(row => row.Id)
        .Select(row => row.Id)
        .ToList();
    return string.Join(";", ids);
});
Run("correlated-count", () =>
{
    // Correlated aggregate terminal: the inner Count is rewritten into a scalar subquery over the
    // outer-reference marker.
    var rows = context.From<SimpleEntity>()
        .Select(row => new { row.Id, N = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Count() })
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.N}"));
});
Run("correlated-scalar-first", () =>
{
    // A correlated scalar subquery built from a projection terminal (FirstOrDefault) rather than an
    // aggregate: the inner command keeps its own SELECT list and the outer row is read through the
    // marker.
    var rows = context.From<SimpleEntity>()
        .Select(row => new { row.Id, V = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Select(inner => inner.Id).FirstOrDefault() })
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.V}"));
});
Run("correlated-sum", () =>
{
    // Correlated aggregate with a selector: Sum(long) goes through the aggregate projection host with a
    // body, not the selector-free Count shape.
    var rows = context.From<SimpleEntity>()
        .Select(row => new { row.Id, S = context.From<IComplexEntity>().Where(inner => inner.Int == row.Id).Sum(inner => inner.Numeric) })
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.S?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}"));
});
Run("correlated-nested-depth2", () =>
{
    // Correlation depth 2: the innermost command reads both the middle row and the outermost row.
    var ids = context.From<SimpleEntity>()
        .Where(outer => context.From<IComplexEntity>().Where(inner => context.From<SimpleEntity>().Where(leaf => leaf.Id == outer.Id && leaf.Id == inner.Int).Any()).Any())
        .OrderBy(outer => outer.Id)
        .Select(outer => outer.Id)
        .ToList();
    return string.Join(";", ids);
});
Run("correlated-exists", () =>
{
    // The exists(...) function over a correlated command built inline as the function argument.
    var ids = context.From<SimpleEntity>()
        .Where(outer => SqlFunctions.Sql.exists(context.From<IComplexEntity>().Where(inner => inner.Int == outer.Id)))
        .OrderBy(outer => outer.Id)
        .Select(outer => outer.Id)
        .ToList();
    return string.Join(";", ids);
});
Run("correlated-outer-member", () =>
{
    // A member of a join-projection item read inside a correlated body: the outer reference is the
    // projection (`p.Item2`), so the marker's `Ref` is followed by a member access.
    var rows = context.From<AotNavOrder>()
        .Join<AotNavPerson>((order, person) => order.BuyerId == person.Id)
        .Select(projection => new { projection.Item1.Id, N = context.From<AotNavOrder>().Where(inner => inner.BuyerId == projection.Item2.Id).Count() })
        .ToList();
    return string.Join(";", rows.OrderBy(row => row.Id).Select(row => $"{row.Id}:{row.N}"));
});
Run("join-into", () =>
{
    var counter = new AotQueryCounter();
    context.AddInterceptor(counter);
    var parents = context.From<AotRelCustomer>()
        .OrderBy(customer => customer.Id)
        .JoinInto(
            context.From<AotRelOrder>(),
            (customer, order) => customer.Id == order.BuyerId,
            customer => customer.Orders)
        .ToList();
    return FormatRelCustomerGraph(parents, counter.CommandCount);
});
Run("load-with-single-query", () =>
{
    using var eagerContext = new SqliteDataContext(
        $"Data Source='{args[0]}';Default Timeout=30",
        new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
    var counter = new AotQueryCounter();
    eagerContext.AddInterceptor(counter);
    var parents = eagerContext.From<AotRelCustomer>()
        .OrderBy(customer => customer.Id)
        .LoadWith(customer => customer.Orders)
        .ToList();
    return FormatRelCustomerGraph(parents, counter.CommandCount);
});
Run("load-with-nested-single-query", () =>
{
    using var eagerContext = new SqliteDataContext(
        $"Data Source='{args[0]}';Default Timeout=30",
        new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
    var counter = new AotQueryCounter();
    eagerContext.AddInterceptor(counter);
    var parents = eagerContext.From<AotRelCustomer>()
        .OrderBy(customer => customer.Id)
        .LoadWith(
            customer => customer.Orders,
            childContext => childContext.From<AotRelOrder>().LoadWith(order => order.Approver))
        .ToList();
    return FormatNestedRelCustomerGraph(parents, counter.CommandCount);
});
Run("generated-row-materializer", () =>
{
    // The [RowMaterializer] DTO is materialized by the source-generated provider registered by its module
    // initializer, not by a compiled expression tree. Under NativeAOT the expression path is interpreted,
    // so this scenario proves the generated provider is present, registered and correct on a native build:
    // its values are compared with the JIT run of the same binary by the harness.
    var rows = context.From<IComplexEntity>()
        .OrderBy(x => x.Id)
        .Select(x => new AotComplexDto(x.Id, x.Int, x.String, x.Numeric))
        .ToList();
    return string.Join(";", rows.Select(row =>
        $"{row.Id}:{row.Int?.ToString(CultureInfo.InvariantCulture) ?? "null"}:{row.String ?? "null"}:{row.Numeric?.ToString(CultureInfo.InvariantCulture) ?? "null"}"));
});
Run("streaming-writers", () =>
{
    // WriteCsv/WriteJson do not materialize rows: a flat projection is written by the direct scalar
    // column writers, which are ordinary compiled code rather than a compiled expression tree. Comparing
    // the full text with the JIT control proves the native build emits byte-identical CSV and JSON.
    using var csvOutput = new MemoryStream();
    context.From<SimpleEntity>().Where(x => x.Id <= 3).OrderBy(x => x.Id).WriteCsv(csvOutput, new CsvStreamOptions());
    using var jsonOutput = new MemoryStream();
    context.From<SimpleEntity>().Where(x => x.Id <= 3).OrderBy(x => x.Id).WriteJson(jsonOutput, new JsonStreamOptions());
    return $"csv={Encoding.UTF8.GetString(csvOutput.ToArray())}|json={Encoding.UTF8.GetString(jsonOutput.ToArray())}";
});
{
    // Issue #551: the in-memory IR interpreter exercised named scenarios (five operations,
    // nullable/navigation, aggregate, correlated capture change, set operation). The native
    // harness compares these outputs byte-for-byte with the JIT control run.
    using var memCtx = new InMemoryDataContext();
    memCtx.From<AotMemCity>().WithData(new[]
    {
        new AotMemCity { Id = 1, Name = "Riga" },
        new AotMemCity { Id = 2, Name = "Oslo" },
    });
    memCtx.From<AotMemPerson>().WithData(new[]
    {
        new AotMemPerson { Id = 1, Name = "Ann", Age = 25, CityId = 1 },
        new AotMemPerson { Id = 2, Name = "Bob", Age = 35, CityId = 1 },
        new AotMemPerson { Id = 3, Name = "Cy", Age = 45, CityId = 2 },
        new AotMemPerson { Id = 4, Name = "Dee", Age = null, CityId = 2 },
    });
    memCtx.From<AotMemNode>(b => b.HasOne(n => n.Parent, n => n.ParentId));
    memCtx.From<AotMemNode>().WithData(new[]
    {
        new AotMemNode { Id = 1, ParentId = 0, Name = "root" },
        new AotMemNode { Id = 2, ParentId = 1, Name = "mid" },
        new AotMemNode { Id = 3, ParentId = 2, Name = "leaf" },
    });
    Run("inmemory-filter", () => string.Join(",", memCtx.From<AotMemPerson>().Where(x => x.Age > 30).Select(x => x.Id).ToList()));
    Run("inmemory-join", () => string.Join(";", memCtx.From<AotMemPerson>().Join(memCtx.From<AotMemCity>(), (a, b) => a.CityId == b.Id).Where(p => p.Item1.Age > 30).Select(p => p.Item1.Name + "@" + p.Item2.Name).ToList()));
    Run("inmemory-group-aggregate", () => string.Join(";", memCtx.From<AotMemPerson>().GroupBy(x => x.CityId).Select(x => new { x.CityId, Count = SqlFunctions.Sql.count() }).ToList().Select(r => $"{r.CityId}:{r.Count}")));
    Run("inmemory-sort-project", () => string.Join(",", memCtx.From<AotMemPerson>().OrderByDescending(x => x.Name).Select(x => x.Name).ToList()));
    Run("inmemory-nullable-navigation", () => string.Join(";", memCtx.From<AotMemNode>().OrderBy(n => n.Id).Select(n => n.Parent!.Name).ToList().Select(v => v ?? "null")));
    Run("inmemory-correlated-capture", () =>
    {
        var minAge = 30;
        string RunOnce() => string.Join(",", memCtx.From<AotMemPerson>()
            .Where(it => SqlFunctions.Sql.exists(memCtx.From<AotMemPerson>().Where(s => s.Id == it.Id && s.Age > minAge)))
            .Select(it => it.Id)
            .ToList());
        var first = RunOnce();
        minAge = 40;
        var second = RunOnce();
        return $"first={first};second={second}";
    });
    Run("inmemory-setop", () => string.Join(",", memCtx.From<AotMemPerson>().Where(x => x.Id <= 2).Select(x => x.Id).Union(memCtx.From<AotMemPerson>().Where(x => x.Id >= 3).Select(x => x.Id)).ToList()));
}
foreach (var scenario in AotScenarioCatalog.Sqlite)
    Run(scenario.Id, () => scenario.Run(context));
RunComponentSlices(args[0]);
return 0;

static void RunComponentSlices(string databasePath)
{
    using var context = new SqliteDataContext($"Data Source='{databasePath}';Default Timeout=30", new DataContextBuilder());
    try
    {
        var minRows = context.From<SimpleEntity>().SelectWhereMin(entity => entity.Id).ToList();
        Console.WriteLine($"component-slice=nextorm.extensions.SelectWhereMin\tstatus=pass\trows={minRows.Count}");
        var maxRows = context.From<SimpleEntity>().SelectWhereMax(entity => entity.Id).ToList();
        Console.WriteLine($"component-slice=nextorm.extensions.SelectWhereMax\tstatus=pass\trows={maxRows.Count}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"component-slice=nextorm.extensions\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }

    RunManyToManySingleQuerySlice(databasePath);
    RunCompositeManyToManySingleQuerySlice(databasePath);
    RunJoinIntoKeyTypeMatrix(databasePath);

    try
    {
        using var csvOutput = new MemoryStream();
        context.From<SimpleEntity>().WriteCsv(csvOutput, new CsvStreamOptions());
        Console.WriteLine($"component-slice=CsvStreamOptions\tstatus=pass\tbytes={csvOutput.Length}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"component-slice=CsvStreamOptions\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}");
    }
    try
    {
        using var jsonOutput = new MemoryStream();
        context.From<SimpleEntity>().WriteJson(jsonOutput, new JsonStreamOptions());
        Console.WriteLine($"component-slice=JsonShapePlan\tstatus=pass\tbytes={jsonOutput.Length}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"component-slice=JsonShapePlan\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}");
    }
}

static void RunManyToManySingleQuerySlice(string databasePath)
{
    const int parentId = 1_500_001_000;
    const int emptyParentId = parentId + 1;
    const int firstTagId = parentId + 300;
    const int secondTagId = parentId + 301;
    const int firstLinkId = parentId + 400;

    using var context = new SqliteDataContext(
        $"Data Source='{databasePath}';Default Timeout=30",
        new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
    context.From<AotJunctionTag>();
    context.From<AotJunctionLink>();
    context.From<AotJunctionParent>(builder => builder
        .HasManyThrough<AotJunctionTag, AotJunctionLink, int, int>(
            parent => parent.Tags, parent => parent.Id, link => link.ParentId, tag => tag.Id, link => link.ChildId));

    context.CreateDeleteBuilder<AotJunctionLink>()
        .Where(link => link.Id >= firstLinkId && link.Id <= firstLinkId + 2)
        .Delete();
    context.CreateDeleteBuilder<AotJunctionTag>()
        .Where(tag => tag.Id == firstTagId || tag.Id == secondTagId)
        .Delete();
    context.CreateDeleteBuilder<AotJunctionParent>()
        .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
        .Delete();

    context.CreateInsertBuilder<AotJunctionParent>()
        .Values([
            new AotJunctionParent { Id = parentId, Name = "native-m2m" },
            new AotJunctionParent { Id = emptyParentId, Name = "native-empty" }
        ])
        .Insert();
    context.CreateInsertBuilder<AotJunctionTag>()
        .Values([
            new AotJunctionTag { Id = firstTagId, Name = "first" },
            new AotJunctionTag { Id = secondTagId, Name = "second" }
        ])
        .Insert();
    context.CreateInsertBuilder<AotJunctionLink>()
        .Values([
            new AotJunctionLink { Id = firstLinkId, ParentId = parentId, ChildId = firstTagId },
            new AotJunctionLink { Id = firstLinkId + 1, ParentId = parentId, ChildId = firstTagId },
            new AotJunctionLink { Id = firstLinkId + 2, ParentId = parentId, ChildId = secondTagId }
        ])
        .Insert();

    var joinIntoCounter = new AotQueryCounter();
    context.AddInterceptor(joinIntoCounter);
    try
    {
        var parents = context.From<AotJunctionParent>()
            .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
            .OrderBy(parent => parent.Id)
            .JoinInto(
                context.From<AotJunctionTag>(),
                (parent, tag) => parent.Id > 0,
                parent => parent.Tags)
            .ToList();
        Console.WriteLine($"component-slice=join-into-many-to-many-join-into\tstatus=pass\tvalues={Escape(FormatJunctionGraph(parents, joinIntoCounter.CommandCount))}");
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"component-slice=join-into-many-to-many-join-into\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }

    var loadWithCounter = new AotQueryCounter();
    context.AddInterceptor(loadWithCounter);
    try
    {
        var parents = context.From<AotJunctionParent>()
            .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
            .OrderBy(parent => parent.Id)
            .LoadWith(parent => parent.Tags)
            .ToList();
        Console.WriteLine($"component-slice=join-into-many-to-many\tstatus=pass\tvalues={Escape(FormatJunctionGraph(parents, loadWithCounter.CommandCount))}");
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"component-slice=join-into-many-to-many\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }
}

static void RunCompositeManyToManySingleQuerySlice(string databasePath)
{
    const int parentId = 1_500_002_000;
    const int emptyParentId = parentId + 1;
    const int firstTagId = parentId + 300;
    const int secondTagId = parentId + 301;
    const int firstLinkId = parentId + 400;

    EnsureCompositeJunctionTables(databasePath);

    using var context = new SqliteDataContext(
        $"Data Source='{databasePath}';Default Timeout=30",
        new DataContextBuilder().UseEagerLoadMode(EagerLoadMode.SingleQuery));
    RegisterCompositeJunctionNavigation(context);

    context.CreateDeleteBuilder<AotCompositeJunctionLink>()
        .Where(link => link.Id >= firstLinkId && link.Id <= firstLinkId + 2)
        .Delete();
    context.CreateDeleteBuilder<AotCompositeJunctionTag>()
        .Where(tag => tag.Id == firstTagId || tag.Id == secondTagId)
        .Delete();
    context.CreateDeleteBuilder<AotCompositeJunctionParent>()
        .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
        .Delete();

    context.CreateInsertBuilder<AotCompositeJunctionParent>()
        .Values([
            new AotCompositeJunctionParent { Id = parentId, ParentKeyA = 5001, ParentKeyB = 5002, Name = "native-composite" },
            new AotCompositeJunctionParent { Id = emptyParentId, ParentKeyA = 5003, ParentKeyB = 5004, Name = "native-composite-empty" }
        ])
        .Insert();
    context.CreateInsertBuilder<AotCompositeJunctionTag>()
        .Values([
            new AotCompositeJunctionTag { Id = firstTagId, TagKeyA = 6001, TagKeyB = 6002, Name = "first" },
            new AotCompositeJunctionTag { Id = secondTagId, TagKeyA = 6003, TagKeyB = 6004, Name = "second" }
        ])
        .Insert();
    context.CreateInsertBuilder<AotCompositeJunctionLink>()
        .Values([
            new AotCompositeJunctionLink { Id = firstLinkId, ParentKeyA = 5001, ParentKeyB = 5002, TagKeyA = 6001, TagKeyB = 6002 },
            new AotCompositeJunctionLink { Id = firstLinkId + 1, ParentKeyA = 5001, ParentKeyB = 5002, TagKeyA = 6001, TagKeyB = 6002 },
            new AotCompositeJunctionLink { Id = firstLinkId + 2, ParentKeyA = 5001, ParentKeyB = 5002, TagKeyA = 6003, TagKeyB = 6004 }
        ])
        .Insert();

    var joinIntoCounter = new AotQueryCounter();
    context.AddInterceptor(joinIntoCounter);
    try
    {
        var parents = context.From<AotCompositeJunctionParent>()
            .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
            .OrderBy(parent => parent.Id)
            .JoinInto(
                context.From<AotCompositeJunctionTag>(),
                (parent, tag) => parent.Id > 0,
                parent => parent.Tags)
            .ToList();
        Console.WriteLine($"component-slice=join-into-many-to-many-composite-join-into\tstatus=pass\tvalues={Escape(FormatCompositeJunctionGraph(parents, joinIntoCounter.CommandCount))}");
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"component-slice=join-into-many-to-many-composite-join-into\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }

    var loadWithCounter = new AotQueryCounter();
    context.AddInterceptor(loadWithCounter);
    try
    {
        var parents = context.From<AotCompositeJunctionParent>()
            .Where(parent => parent.Id == parentId || parent.Id == emptyParentId)
            .OrderBy(parent => parent.Id)
            .LoadWith(parent => parent.Tags)
            .ToList();
        Console.WriteLine($"component-slice=join-into-many-to-many-composite\tstatus=pass\tvalues={Escape(FormatCompositeJunctionGraph(parents, loadWithCounter.CommandCount))}");
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"component-slice=join-into-many-to-many-composite\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }
}

static void RunJoinIntoKeyTypeMatrix(string databasePath)
{
    try
    {
        using var context = new SqliteDataContext(
            $"Data Source='{databasePath}';Default Timeout=30", new DataContextBuilder());
        var counter = new AotQueryCounter();
        context.AddInterceptor(counter);

        context.From<AotJunctionTag>();
        context.From<AotJunctionLink>();
        context.From<AotJunctionParent>(builder => builder
            .HasManyThrough<AotJunctionTag, AotJunctionLink, int, int>(
                parent => parent.Tags, parent => parent.Id, link => link.ParentId, tag => tag.Id, link => link.ChildId));

        context.From<AotIntLongChild>();
        context.From<AotIntLongLink>();
        context.From<AotIntLongParent>(builder => builder
            .HasManyThrough<AotIntLongChild, AotIntLongLink, int, long>(
                parent => parent.Children, parent => parent.Id, link => link.ParentId, child => child.Id, link => link.ChildId));

        context.From<AotConvertedKeyLink>();

        context.From<AotNullableKeyChild>();
        context.From<AotNullableKeyLink>();
        context.From<AotNullableKeyParent>(builder => builder
            .HasManyThrough<AotNullableKeyChild, AotNullableKeyLink>(
                parent => parent.Children,
                parent => new { TenantId = parent.TenantId, Id = parent.Id },
                link => new { TenantId = link.ParentTenant, Id = link.ParentId },
                child => child.Id,
                link => link.ChildId));

        RunKeyTypeCase("join-into-key-int-int", () =>
        {
            var parents = context.From<AotJunctionParent>()
                .Where(parent => parent.Id == 1_500_001_000 || parent.Id == 1_500_001_001)
                .OrderBy(parent => parent.Id)
                .JoinInto(context.From<AotJunctionTag>(), (parent, tag) => parent.Id > 0, parent => parent.Tags)
                .ToList();
            return FormatKeyGraph(parents, parent => parent.Id, parent => parent.Tags, tag => tag.Id, counter.CommandCount);
        });

        RunKeyTypeCase("join-into-key-int-long", () =>
        {
            var parents = context.From<AotIntLongParent>()
                .OrderBy(parent => parent.Id)
                .JoinInto(context.From<AotIntLongChild>(), (parent, child) => parent.Id > 0, parent => parent.Children)
                .ToList();
            return FormatKeyGraph(parents, parent => parent.Id, parent => parent.Children, child => child.Id, counter.CommandCount);
        });

        RunKeyTypeCase("join-into-key-converted-int", () =>
        {
            var parents = context.From<AotRelCustomer>()
                .OrderBy(parent => parent.Amount)
                .JoinInto(
                    context.From<AotRelOrder>(),
                    (parent, child) => parent.Id > 0,
                    parent => parent.Orders,
                    options => options.ManyToMany<AotRelCustomer, AotRelOrder, AotConvertedKeyLink, decimal, int>(
                        parent => parent.Amount, link => link.ParentId, child => child.Id, link => link.ChildId))
                .ToList();
            var graph = string.Join(";", parents.OrderBy(parent => parent.Amount)
                .Select(parent =>
                    $"{parent.Amount.ToString(CultureInfo.InvariantCulture)}" +
                    $"[{string.Join(",", parent.Orders.Select(child => child.Id).OrderBy(id => id))}]"));
            return $"graph={graph};commands={counter.CommandCount}";
        });

        RunKeyTypeCase("join-into-key-nullable-composite", () =>
        {
            var parents = context.From<AotNullableKeyParent>()
                .OrderBy(parent => parent.Id)
                .JoinInto(context.From<AotNullableKeyChild>(), (parent, child) => parent.Id > 0, parent => parent.Children)
                .ToList();
            var graph = string.Join(";", parents
                .OrderBy(parent => parent.TenantId is null ? 0 : 1)
                .ThenBy(parent => parent.Id)
                .Select(parent =>
                    $"{parent.TenantId?.ToString(CultureInfo.InvariantCulture) ?? "null"}/{parent.Id}" +
                    $"[{string.Join(",", parent.Children.Select(child => child.Id).OrderBy(id => id))}]"));
            return $"graph={graph};commands={counter.CommandCount}";
        });

        void RunKeyTypeCase(string name, Func<string> run)
        {
            counter.Reset();
            try
            {
                Console.WriteLine($"component-slice={name}\tstatus=pass\tvalues={Escape(run())}");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"component-slice={name}\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"component-slice=join-into-key-type-registration\tstatus=fail\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(ex.Message)}\tdetails={Escape(ex.ToString())}");
    }
}

static string FormatKeyGraph<TParent, TChild>(
    IEnumerable<TParent> parents,
    Func<TParent, long> parentId,
    Func<TParent, IEnumerable<TChild>> children,
    Func<TChild, long> childId,
    int commandCount)
{
    var graph = string.Join(";", parents.OrderBy(parentId)
        .Select(parent => $"{parentId(parent)}[{string.Join(",", children(parent).Select(childId).OrderBy(id => id))}]"));
    return $"graph={graph};commands={commandCount}";
}

static void RegisterCompositeJunctionNavigation(IDataContext context)
{
    context.From<AotCompositeJunctionTag>();
    context.From<AotCompositeJunctionLink>();
    context.From<AotCompositeJunctionParent>(builder => builder
        .HasManyThrough<AotCompositeJunctionTag, AotCompositeJunctionLink>(
            parent => parent.Tags,
            parent => new { parent.ParentKeyA, parent.ParentKeyB },
            link => new { link.ParentKeyA, link.ParentKeyB },
            tag => new { tag.TagKeyA, tag.TagKeyB },
            link => new { link.TagKeyA, link.TagKeyB }));
}

static void EnsureCompositeJunctionTables(string databasePath)
{
    using var connection = new SqliteConnection($"Data Source='{databasePath}';Default Timeout=30");
    connection.Open();
    foreach (var commandText in new[]
    {
        "CREATE TABLE IF NOT EXISTS aot_composite_parent (id INTEGER PRIMARY KEY, parent_key_a INTEGER NOT NULL, parent_key_b INTEGER NOT NULL, name TEXT NULL)",
        "CREATE TABLE IF NOT EXISTS aot_composite_tag (id INTEGER PRIMARY KEY, tag_key_a INTEGER NOT NULL, tag_key_b INTEGER NOT NULL, name TEXT NULL)",
        "CREATE TABLE IF NOT EXISTS aot_composite_link (id INTEGER PRIMARY KEY, parent_key_a INTEGER NOT NULL, parent_key_b INTEGER NOT NULL, tag_key_a INTEGER NOT NULL, tag_key_b INTEGER NOT NULL)"
    })
    {
        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }
}

static string FormatJunctionGraph(IEnumerable<AotJunctionParent> parents, int commandCount)
{
    var graph = string.Join(";", parents
        .OrderBy(parent => parent.Id)
        .Select(parent => $"{parent.Id}[{string.Join(",", parent.Tags.OrderBy(tag => tag.Id).Select(tag => $"{tag.Id}:{tag.Name}"))}]"));
    return $"graph={graph};commands={commandCount}";
}

static string FormatCompositeJunctionGraph(IEnumerable<AotCompositeJunctionParent> parents, int commandCount)
{
    var graph = string.Join(";", parents
        .OrderBy(parent => parent.Id)
        .Select(parent => $"{parent.Id}[{string.Join(",", parent.Tags.OrderBy(tag => tag.Id).Select(tag => $"{tag.Id}:{tag.Name}"))}]"));
    return $"graph={graph};commands={commandCount}";
}

static bool IsBound(object prep) => prep.GetType().Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal);

static (long, long, long) BindingCounters()
{
    var type = typeof(Parameter).Assembly.GetType("NextORM.Core.ParameterBindingCounters")!;
    long Read(string name) => (long)type.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
    return (Read("LayoutHitBinds"), Read("LookupHitBinds"), Read("BakedRuntimeBinds"));
}

static void Run(string id, Func<object?> action)
{
    try
    {
        var value = action();
        Console.WriteLine($"scenario={id}\tstatus=pass\tvalues={Escape(value?.ToString() ?? "null")}\texception=\tmessage=\tframe=");
    }
    catch (Exception ex)
    {
        var detail = ex;
        while (detail.InnerException is not null)
            detail = detail.InnerException;
        var firstFrame = new StackTrace(detail, true).GetFrames()?.FirstOrDefault();
        var stack = new StackTrace(detail, true).ToString();
        var location = firstFrame is null
            ? null
            : firstFrame.GetFileName() is { } fileName && firstFrame.GetFileLineNumber() > 0
                ? $"{fileName}:{firstFrame.GetFileLineNumber()}"
                : "line-unavailable";
        var message = ReferenceEquals(detail, ex)
            ? ex.Message
            : $"{ex.Message} InnerException={detail.GetType().FullName}: {detail.Message}";
        message = string.IsNullOrEmpty(stack) ? message : $"{message} StackTrace={stack}";
        Console.WriteLine($"scenario={id}\tstatus=fail\tvalues=\texception={Escape(ex.GetType().FullName ?? ex.GetType().Name)}\tmessage={Escape(message)}\tframe={Escape(location ?? "")}");
    }
}

static string FormatRelCustomerGraph(IEnumerable<AotRelCustomer> parents, int commandCount)
{
    var graph = string.Join(";", parents
        .OrderBy(parent => parent.Id)
        .Select(parent => $"{parent.Id}[{string.Join(",", parent.Orders.Select(order => order.Id).OrderBy(id => id))}]"));
    return $"graph={graph};commands={commandCount}";
}

static string FormatNestedRelCustomerGraph(IEnumerable<AotRelCustomer> parents, int commandCount)
{
    var graph = string.Join(";", parents.OrderBy(parent => parent.Id)
        .Select(parent =>
            $"{parent.Id}[{string.Join(",", parent.Orders.OrderBy(order => order.Id).Select(order =>
                $"{order.Id}:{order.Approver?.Id.ToString(CultureInfo.InvariantCulture) ?? "null"}"))}]"));
    return $"graph={graph};commands={commandCount}";
}

static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

/// <summary>A projection DTO covered by the compile-time row materializer generator.</summary>
[RowMaterializer]
public sealed record AotComplexDto(long Id, int? Int, string? String, decimal? Numeric);

[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [Column("id")]
    int Id { get; set; }
}

[SqlTable("simple_entity")]
public sealed class SimpleEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
}

public sealed class Raw558Pt
{
    public int A { get; set; }
    public string? B { get; set; }
}

[Table("b558rawn_char")]
public sealed class Raw558CharRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("code")]
    public char Code { get; set; }
}

[Table("b558rawn_ms")]
public sealed class Raw558MsRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[Table("b558rawn_my")]
public sealed class Raw558MyRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[Table("b558rawn_maria")]
public sealed class Raw558MariaRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[Table("b558rawn_ch")]
public sealed class Raw558ChRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[Table("b557_aot_row")]
public sealed class AotPgRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("value")]
    public int Value { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[Table("b557_aot_big")]
public sealed class AotPgBigRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("value")]
    public int Value { get; set; }
}

/// <summary>One-shot execution barrier for the #557 RC-5 started-cancel scenarios: pauses inside
/// the real operation at CommandExecuted (reader created / scalar read, nothing delivered yet).
/// The barrier never throws cancellation itself.</summary>
public sealed class PgBarrierInterceptor(
    ManualResetEventSlim entered, ManualResetEventSlim release) : IQueryInterceptor
{
    private int _fired;

    public void CommandExecuted(CommandEventData eventData, System.Data.Common.DbCommand command, TimeSpan elapsed)
    {
        if (Interlocked.Exchange(ref _fired, 1) == 0)
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(60));
        }
    }
}

public sealed class AotMemPerson
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("age")]
    public int? Age { get; set; }

    [Column("city_id")]
    public int CityId { get; set; }
}

public sealed class AotMemCity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";
}

public sealed class AotMemNode
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("parent_id")]
    public int ParentId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    public AotMemNode? Parent { get; set; }
}

[SqlTable("complex_entity")]
public interface IComplexEntity
{
    [Key]
    [Column("id")]
    long Id { get; set; }
    [Column("nullableint")]
    int? Int { get; set; }
    [Column("somestring")]
    string? String { get; set; }
    [Column("m")]
    decimal? Numeric { get; set; }
}

[SqlTable("orders")]
public sealed class AotNavOrder
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
    [Column("buyer_id")]
    public int BuyerId { get; set; }
    [Column("approver_id")]
    public int ApproverId { get; set; }
    public AotNavPerson? Buyer { get; set; }
}

[SqlTable("person")]
public sealed class AotNavPerson
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
    [Column("name")]
    public string? Name { get; set; }
}

public sealed class BindingHolder
{
    public int Value;
}

/// <summary>
/// Public preparation interceptor counting CacheProbe (Search) and Publication
/// (Set) events — the admission diagnostics the planner records around the
/// single search and the publish gate. Registered via the public builder API;
/// no InternalsVisibleTo needed.
/// </summary>
public sealed class CountingPrepInterceptor : IQueryPreparationInterceptor
{
    public int Probes;
    public int Publications;
    public QueryPreparationEvents Events => QueryPreparationEvents.CacheProbe | QueryPreparationEvents.Publication | QueryPreparationEvents.Result;
    public QueryPreparationEvents TimedEvents => QueryPreparationEvents.None;
    public void OnPreparation(in QueryPreparationObservation observation)
    {
        if (observation.Event == QueryPreparationEvents.CacheProbe)
            Probes++;
        else if (observation.Event == QueryPreparationEvents.Publication)
            Publications++;
    }
}

/// <summary>Captured-box getter that counts its reads (render/bind signal for the publish scenarios).</summary>
public sealed class CountingBox
{
    public int Reads;
    public int Value { get { Reads++; return 2; } }
}

/// <summary>Thread-safe public preparation counter for the #555 atomic-publication scenarios.</summary>
public sealed class AtomicPrepCounter555 : IQueryPreparationInterceptor
{
    public int Publications;
    public QueryPreparationEvents Events => QueryPreparationEvents.CacheProbe | QueryPreparationEvents.Publication | QueryPreparationEvents.Result;
    public QueryPreparationEvents TimedEvents => QueryPreparationEvents.None;
    public void OnPreparation(in QueryPreparationObservation observation)
    {
        if (observation.Event == QueryPreparationEvents.Publication)
            Interlocked.Increment(ref Publications);
    }
}

/// <summary>Per-call marker threshold for the #555 atomic-publication scenarios.</summary>
public sealed class AtomicBox555
{
    public int Value;
}

/// <summary>
/// #555 AOT-HOLDER: extracts the plan reference from a bound invocation so the
/// concurrent captured group can prove one holder by reference. The dependency
/// attributes root only this member (light rooting; whole-assembly rooting was
/// abandoned after the publish died silently under memory pressure).
/// </summary>
public static class AtomicPlanRef555
{
    [DynamicDependency("get_Plan", "NextORM.Core.BoundQueryInvocation`1", "nextorm.core")]
    public static object? Of(object prep)
    {
        var type = prep.GetType();
        if (!type.Name.StartsWith("BoundQueryInvocation", StringComparison.Ordinal))
            return prep;
        try
        {
#pragma warning disable IL2075
            var prop = type.GetProperty("Plan", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
#pragma warning restore IL2075
            if (prop?.GetValue(prep) is { } plan)
                return plan;
#pragma warning disable IL2075
            var field = type.GetField("<Plan>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
#pragma warning restore IL2075
            return field?.GetValue(prep) ?? prep;
        }
        catch
        {
            return prep;
        }
    }
}

public sealed class MatCtorDto
{
    public MatCtorDto(long id, string name) { Id = id; Name = name; Origin = "A(long,string)"; }
    public MatCtorDto(string name, long id) { Id = id; Name = name; Origin = "B(string,long)"; }

    public long Id { get; set; }
    public string Name { get; set; }
    public string Origin { get; set; }
}

[SqlTable("complex_entity")]
public sealed class FallbackMatDto
{
    public FallbackMatDto() { }
    public FallbackMatDto(long id, string name) { Id = id; Name = name + "-L"; }

    [Column("id")]
    public long Id { get; set; }
    [Column("somestring")]
    public string? Name { get; set; }
}

internal sealed class AotQueryCounter : IQueryInterceptor
{
    private int _commandCount;

    public int CommandCount => System.Threading.Volatile.Read(ref _commandCount);

    public void CommandExecuting(CommandEventData eventData, System.Data.Common.DbCommand command)
        => System.Threading.Interlocked.Increment(ref _commandCount);

    public void Reset()
        => System.Threading.Interlocked.Exchange(ref _commandCount, 0);
}
