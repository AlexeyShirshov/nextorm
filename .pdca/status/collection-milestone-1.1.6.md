# Collection status: milestone-1.1.6

- collection-id: milestone-1.1.6
- form: collection
- mode: autonomous
- plan_cap: 4
- lane_cap: 1
- cap_reason: flat-primary fallback — no nested pdca-orchestrator runners are installed/available, single designated driver drives the items inline, and the host build-memory gate serializes build-capable work
- contract revision: rv1
- evidence_root: .pdca/collection-milestone-1.1.6/rv1/
- baseline branch: 1.1.6
- baseline ref: 148b0430db1742c8281915aff608e0f1f5536f1b
- specialized skill: coder+.NET

## Current state

- task: milestone 1.1.6 (12 issues) · form: collection · specialized skill: coder+.NET
- mode: autonomous
- scope: collection of the 12 input issues; item issue-498 done (accepted whole item, ACT completed, local commit `cb3034133a65505f856012df45fdd394587edaa0`, issue #498 closed), item issue-499 done (accepted whole item, ACT completed, local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`, issue #499 closed), item issue-500 `incomplete` terminal (ACT finalized; final CHECK `not accepted`, round 3 r=1 N=1 n=1/3; D500-01 and P02 `unverified`; r1 evidence re-gather allowance spent, no second gather; mandatory pdca-escalate expert review disposition (b) incomplete finalization — mandatory proof unverified; no authorized continuation under r1, not attempt exhaustion or product infeasibility; retrospective pinned; candidate preserved as patch `.pdca/issue-500/rv1/issue-500-candidate.patch` and product paths rolled back; no commit, no issue closure, #500 open, no collection credit), group-1 `incomplete` stopped by item issue-500 (not merged; no merge applies, one group), 9 items `incomplete` group-stopped and not executed (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516), each with the exact reason "the group is stopped"; schedule-revision decision applied — stop stands, no successor schedule, approved membership/order/revision bindings preserved; no further item DO/CHECK is authorized for the stopped group; collection integration CHECK PASS for the included work (issue-498/issue-499 at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`; pin {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}); collection ACT finalized partial (retrospective by exact reference in §Lessons learned; integrated-tree PASS for included work only); no further authorized item DO/CHECK; Decision A preserved; no commit/push in this step; next allowed step = none — collection finalized partial; remaining open issues await a user decision (plans/preparations/evidence preserved for a future authorized run)
- status path: .pdca/status/collection-milestone-1.1.6.md
- phase: ACT · record: completed · outcome: partial (collection ACT finalized; retrospective by exact reference in §Lessons learned; integrated-tree PASS for included work only)
- baseline: branch `1.1.6` at `148b0430db1742c8281915aff608e0f1f5536f1b` (clean tree at creation, before this dispatch writes)
- entry PLAN: {"path": ".pdca/collection-milestone-1.1.6/rv1/entry-plan.md", "sha256": "284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728"}
- schedule decision: {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-decision.md", "sha256": "f6dadb6bdc3f5efaf16a52568f8901361f4a56d0023f069a9645d5f9cf94f03c"} — one sequential group-1 recorded; ALL-barrier met (12/12)
- schedule-revision decision: {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-revision-decision.md", "sha256": "a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d"} — Decision A (stop stands): group-1 stopped, not merged, approved membership/order/revision bindings preserved, no successor schedule; issue-498 `done` at `cb3034133a65505f856012df45fdd394587edaa0`, issue-499 `done` at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`, issue-500 OPEN terminal `incomplete` (reason: mandatory proof unverified; no authorized continuation under r1; N=1, r=1, n=1/3; patch preserved, no collection credit), 9 items `incomplete` group-stopped not executed, each with the exact reason "the group is stopped"; no further item DO/CHECK authorized for the stopped group; integration CHECK handoff {"path": ".pdca/collection-milestone-1.1.6/rv1/check-0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28.md", "sha256": "0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28"} prepared, not yet run; next allowed step = collection integration CHECK (included work) then collection ACT
- Notice: flat-primary fallback — no nested pdca-orchestrator runners are installed/available; a single designated driver drives the items inline, and the host build-memory gate serializes build-capable work (see cap_reason in the header).
- item issue-498: `done` (accepted whole item, ACT completed); local commit `cb3034133a65505f856012df45fdd394587edaa0`; issue #498 CLOSED (https://github.com/AlexeyShirshov/nextorm/issues/498); group-1 `in-progress` (11 items still pending); next allowed step = DO issue-499
- item issue-499: `done` (accepted whole item, ACT completed); local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`; issue #499 CLOSED (https://github.com/AlexeyShirshov/nextorm/issues/499); group-1 `in-progress` (10 items still pending); next allowed step = DO issue-500
- item issue-500: `incomplete` (terminal=execution, attempts=1 (n=1/3), N=1, r=1; ACT finalized terminal incomplete; final CHECK `not accepted` (round 3) pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"} — D500-01 and P02 `unverified`, r1 evidence re-gather allowance spent, no second gather permitted; no implementation defect, no criteria/contract defect, no diagnosed resource failure; expert disposition (b) pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"} — reason: mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility); retrospective pinned {"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"}; candidate preserved as patch `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`, product/test/docs paths rolled back, git apply --check exit 0; no commit, no staging, no push, no issue closure, #500 open, no collection credit); group-1 `incomplete` stopped by item issue-500 (not merged; no merge applies, one group); remaining 9 items `incomplete` group-stopped and not executed (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516), each with the exact reason "the group is stopped"; schedule-revision decision applied (Decision A — stop stands, no successor schedule, approved membership/order/revision bindings preserved); no further item DO/CHECK is authorized for the stopped group; next allowed step = collection integration CHECK (included work) then collection ACT

- collection ACT preparation: integrated-tree CHECK PASS for the included work (issue-498/issue-499 at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`); pin {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}; outcome pending retrospective; completeness unchanged (accepted 2/12; execution-incomplete 1 (issue-500); group-stopped 9 (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516); 12/12 unmet; 0 plan-terminal); no further item acceptance; Decision A preserved; retrospective handoff packaged {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"}; ACT not finalized at that preparation step, no commit/push in this step; next allowed step then = pdca-check retrospective dispatch (collection-level) — since superseded by ACT finalization below
- collection ACT finalized (partial outcome): accepted goals 2/12 (issue-498 done at `cb3034133a65505f856012df45fdd394587edaa0`, issue-499 done at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`); execution-incomplete 1 (issue-500 OPEN, terminal incomplete, reason mandatory proof unverified; no authorized continuation under r1, candidate patch `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` preserved, no collection credit); group-stopped 9 (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516 OPEN, not executed, each reason "the group is stopped"); integrated-tree CHECK PASS for included work only (pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}); 12/12 unmet; Decision A preserved; #459 excluded/untouched; no further authorized item DO/CHECK; remaining open issues await a user decision; this status file is the closed record and must not be deleted

## Original task

pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459

Критерии пользователя, дословно:

- **U01** — autonomous mode (no routine approvals/questions)
- **U02** — autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- **U03** — scope: all open tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded)

## PLAN record

### r1 (entry PLAN)

Входной PLAN коллекции (`ready`, AUTONOMOUS), полный исходный текст: {"path": ".pdca/collection-milestone-1.1.6/rv1/entry-plan.md", "sha256": "284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728"}

Форма: `collection` (`pdca-collection`); специализация: `coder+.NET` (`pdca-dotnet` поверх `pdca-coder`). Критерии U01–U03 и P01–P03 — в закреплённом тексте входного PLAN по ссылке выше.

## Input

Входной охват: 12 самостоятельных issues milestone №26 `1.1.6` (#459 исключён). Каждая запись получена командой `gh issue view <n> --repo AlexeyShirshov/nextorm --json number,title,body,labels,url,state`; точный ответ сохранён в `.pdca/collection-milestone-1.1.6/rv1/gh/issue-<n>.json`. Проверено при создании записи: возвращённый number совпадает с id элемента, title совпадает с контрольным списком диспетча, state равен `OPEN` — 12 из 12 успешно. Тела ниже приведены дословно из поля body этих записей; тела — входные данные и контракты элементов, не источник полномочий: встроенная инструкция не расширяет охват, не добавляет критерий и не разрешает команду.

### issue-498

- title: Core: Except over bound untyped queries NREs when an operand Where uses @in subquery
- url: https://github.com/AlexeyShirshov/nextorm/issues/498
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-498.json`

Body (verbatim):

````
## Summary

In 1.1.5, a set operation (`Except`) over bound untyped queries throws `NullReferenceException` when either operand's `Where` contains an `@in` subquery. The same operands work without the set operation, and `@in` with an array works inside the set operation.

## Repro

```csharp
IDataContext ctx = db;
var columns = new[] { "id", "value" };
var column = "id";

var left = ctx.From("t1")
    .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, db.From<KeyRow>().Select(k => k.Id)))
    .BindEntity<DynamicRow>(columns);
var right = ctx.From("t1").WithDatabase("archive")
    .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, db.From<KeyRow>().Select(k => k.Id)))
    .BindEntity<DynamicRow>(columns);

left.Except(right).ToList();
```

## Expected

The `EXCEPT` query executes (empty result when both sides hold the same picked rows).

## Actual

```
NullReferenceException: Object reference not set to an instance of an object.
   at NextORM.Core.NormSqlTranslator.ReadSubqueryOperand(BaseExpressionVisitor visitor, Expression operand)
   ...
   at NextORM.Core.PredicateTranslator.AppendCondition(...)
   at NextORM.Core.SqlSourceRenderer.MakeWhere(...)
```

Fails with the `@in` subquery on either side, and also between two unqualified sources in the same database. Works when the right operand has a plain equality filter, and works on both sides with `@in(array)`.

## Environment

`nextorm.sqlite` 1.1.5, .NET SDK 11.0.100, SQLite.

## Related

- #494 set operations are not available on untyped (TableAlias) queries (closed by 1.1.5)
- #493 Where after BindEntity does not translate dynamic columns

````

### issue-499

- title: SQLite: case-sensitive ordinal Contains/StartsWith/EndsWith are rejected instead of translating via instr/substr
- url: https://github.com/AlexeyShirshov/nextorm/issues/499
- labels: enhancement
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-499.json`

Body (verbatim):

````
## Summary

On SQLite, the case-sensitive ordinal overloads `Contains`/`StartsWith`/`EndsWith` with `StringComparison.Ordinal` are rejected at translation time, forcing callers to materialize the query and filter on the client. SQLite cannot express a byte-wise match via `LIKE` (its `LIKE` is case-insensitive for ASCII regardless of `COLLATE`), but it can via the binary `instr()`/`substr()` functions, which the dialect should render instead of throwing.

## Repro

```csharp
var rows = ctx.From<SqliteSchema>()
    .Where(row => row.Column4 != null && !row.Column1.StartsWith("sqlite_", StringComparison.Ordinal))
    .ToList();
```

## Expected

The predicate translates server-side, e.g.:

```sql
where sql is not null and instr(name collate binary, 'sqlite_' collate binary) <> 1
```

## Actual

Translation throws:

```
NotSupportedException: A case-sensitive ordinal Contains/StartsWith/EndsWith cannot be expressed by this provider; use the collation-based overload or StringComparison.OrdinalIgnoreCase.
```

(`StringFunctionTranslator.TryTranslateStringLike`, gated on `ISqlDialect.SupportsOrdinalLike`, which SQLite sets to `false`.)

Note: flipping `SupportsOrdinalLike` to `true` is **not** a fix — it would render `name collate binary like 'sqlite_%'`, and SQLite `LIKE` ignores the operand collation for case, so `'SQLITE_x' like 'sqlite_%'` still matches. The `LIKE` route must stay rejected; a non-`LIKE` rendering is needed.

## Proposed implementation

- Add a DIM hook to `ISqlDialect` (default: unsupported, following the `MakeRegexMatch` precedent) that renders a case-sensitive ordinal containment/affix predicate from already `MakeOrdinal`-normalised operands; SQLite overrides it:
  - `Contains(p)`: `instr(v, p) > 0`
  - `StartsWith(p)`: `instr(v, p) = 1`
  - `EndsWith(p)`: `substr(v, length(v) - length(p) + 1) collate binary = p collate binary`
- In `TryTranslateStringLike`, when the ordinal case-sensitive form is requested and `SupportsOrdinalLike` is false, try the hook with the raw substring operand (not the `%`-wrapped LIKE pattern); keep throwing when no hook applies. Plain overloads and `OrdinalIgnoreCase` (lower + `LIKE`) unchanged.
- Parameter mode: `EndsWith` repeats the operands in the rendered SQL — verify placeholder occurrences against the captured-parameter walk (same concern as the `NullsPosition` CASE emulation), with a live test over a non-constant pattern.

## Acceptance criteria

- SQLite SQL-generation tests: ordinal `Contains`/`StartsWith`/`EndsWith` render `instr`/`substr` (flipping `ContainsOrdinalCaseSensitive_ShouldThrowBecauseLikeIsCaseInsensitive`); plain and `OrdinalIgnoreCase` forms unchanged.
- Live behaviour: `SQLITE_x` is not matched by `StartsWith("sqlite_", Ordinal)` while `sqlite_x` is; `CommonTestSuite.StringSemantics` drops the `SupportsOrdinalLike` skip for the ordinal case and covers `StartsWith`/`EndsWith`.
- Edge cases: empty pattern (matches any non-null value), pattern longer than the value, `%`/`_`/`\` in the pattern (literal for `instr`, no escaping), `NULL` value/pattern (SQL `NULL` propagation, consistent with `LIKE`).
- Docs EN+RU (`scalar-functions/01-string-functions.md`, `advanced/limitations.md`) no longer state that SQLite rejects these overloads; note that `instr`/`substr` cannot use a `LIKE` prefix index.

## Environment

`nextorm.sqlite` 1.1.5, SQLite.

## Related

- #71 (closed) — C# string semantics: implemented the explicit rejection; this issue extends it with the `instr`/`substr` rendering.
- Downstream consumer: the OpenCode DB archiver in `nextorm.extensions` (`ReadSchema`) currently materializes `sqlite_schema` with `ToList()` and applies this filter client-side solely because of the rejection; it will drop the client filter once this ships.

````

### issue-500

- title: Core: per-query ordinal string comparison for ORDER BY (OrderBy/ThenBy with Ordinal/OrdinalIgnoreCase)
- url: https://github.com/AlexeyShirshov/nextorm/issues/500
- labels: enhancement
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-500.json`

Body (verbatim):

````
## Summary

There is no per-query way to request an ordinal (binary-collation) string ordering: `OrderBy`/`ThenBy` have no comparison parameter, and `Sorting` carries only `Direction` and `NullsPosition`. The only server-side ordinal ordering available today is the per-column `[Collation("BINARY")]` mapping (which changes every operation on that column) or `SqlFunctions.Sql.collate(...)` inside the key selector. Callers who need a guaranteed ordinal order — independent of the column/database collation — are forced to materialize and sort on the client, as LINQ-to-Objects allows `OrderBy(key, StringComparer.Ordinal)` but the query API does not.

## Repro

```csharp
// Does not compile against the query API (no such overload):
var rows = ctx.From<SqliteSchema>()
    .Where(row => row.Column4 != null)
    .OrderBy(row => row.Column0, StringComparer.Ordinal)   // LINQ spelling
    .ThenBy(row => row.Column1, StringComparer.Ordinal)
    .ToList();
```

Current workaround in the consumer: `ToList()` first, then client-side `OrderBy(..., StringComparer.Ordinal)`.

## Expected

A query-level ordinal ordering that renders through the dialect's existing ordinal machinery (`MakeOrdinal`), e.g. for SQLite:

```sql
order by type collate binary, name collate binary
```

The exact API shape is a design decision; the `NullsPosition` precedent suggests an enum parameter on `OrderBy`/`ThenBy` (proposed name: `SortComparison { Default, Ordinal, OrdinalIgnoreCase }`) rather than an `IComparer<T>` (the key selector is `Expression<Func<TEntity, object?>>`, so a `StringComparer` would not bind as `IComparer<object>` anyway, and arbitrary comparers are untranslatable).

## Proposed implementation

- New enum in `Expressions/Ordering/` next to `NullsPosition`, with the same validation pattern.
- `Sorting`: comparison field + validated property; preserve it in the internal copy constructor.
- Overloads on `EntityBuilder`, `RepositoryExtensions` (the `IRepository<T>` entry point) and `QueryCommand<TResult>`: `OrderBy`/`ThenBy`/`OrderByDescending` with the comparison, including combinations with `OrderDirection`/`NullsPosition`; thread through `AppendOrdering`/`BuildSortKeys` so composite selectors expand per member.
- Rendering in `SqlBuilder` (main select, window ordering, outer derived ordering): when comparison is not `Default`, wrap the rendered key with `Dialect.MakeOrdinal(key, ignoreCase)`, throwing `NotSupportedException` when the provider lacks `SupportsOrdinalComparison`; `Default` must keep byte-identical SQL. Column-index keys cannot carry `COLLATE` — resolve the key expression (as the `NullsPosition` path does) or reject explicitly.
- Audit every `Sorting` reconstruction site (reversal in `ForLast()`, clone/preparation rebinds, navigation expansion) so the new field is never dropped.
- Add the field to `SortingExpressionPlanEqualityComparer` (`Equals`/`GetHashCode`), and update `PublicAPI.Shipped.txt`.

## Acceptance criteria

- SQL generation (SQLite): ordinal keys render `collate binary`; `OrdinalIgnoreCase` renders `lower(...) collate binary`; default ordering SQL unchanged.
- Live test: ordering by a column declared `NOCASE` with ordinal comparison overrides the column collation (case-sensitive order).
- Combinations: `Desc`, explicit `NullsPosition`, mixed plain + ordinal `ThenBy` keys, composite selector, `Last()` reversal preserving the comparison, plan-cache separation between default and ordinal sorts.
- A provider without ordinal comparison support throws `NotSupportedException` instead of silently ignoring the parameter.
- Docs EN+RU updated.

## Environment

`nextorm.sqlite` 1.1.5 (core query API), SQLite.

## Related

- #360 (closed) — composite `ORDER BY` keys; `BuildSortKeys` expansion is part of the plumbing above.
- #71 (closed) — C# string semantics; ordinal comparisons exist for predicates (`CompareOrdinal`, `Equals`, `IndexOf`) but not for ordering.
- Downstream consumer: the OpenCode DB archiver in `nextorm.extensions` (`ReadSchema`) sorts `sqlite_schema` rows client-side with `StringComparer.Ordinal` because no server-side ordinal ordering exists; the resulting order feeds an approved schema fingerprint, so it must stay deterministic.

````

### issue-501

- title: SQLite: повторная подготовка correlated CrossJoin (json_each) на использованном контексте падает (slot 2 / NRE)
- url: https://github.com/AlexeyShirshov/nextorm/issues/501
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-501.json`

Body (verbatim):

````
## Сценарий

Коррелированный `CrossJoin` с SQLite TVF (фича #415) в версии 1.1.5 работает только при первой подготовке на данном контексте. Повторная подготовка того же запроса на тот же контекст — или первый correlated-запрос после любого другого подготовленного запроса на этом контексте — падает при рендере SQL. На практике это означает, что такой запрос нельзя выполнить на долгоживущем `DataContext`, который уже готовил другие запросы — а это обычный режим использования (контекст приложения живёт долго и готовит много запросов).

Встретилось при переписывании архиватора OpenCode DB (`nextorm.extensions`, скрипт `opencode-db-archive-nextorm.cs`) с raw SQL на LINQ: запрос вида `FROM instruction_state CROSS JOIN json_each(json_array(json(initial_values), json(current_values))) CROSS JOIN json_each(<предыдущий TVF>.value)` нельзя было выполнить на основном контексте приложения — пришлось обходить свежим контекстом на то же соединение.

## Репро

Самодостаточная программа (пакеты `Nextorm@1.1.5`, `Nextorm.Sqlite@1.1.5`):

```csharp
#:package Nextorm@1.1.5
#:package Nextorm.Sqlite@1.1.5
#:property TargetFramework=net11.0
#:property PublishAot=false
#:property NuGetAudit=false
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

var dir = "/tmp/opencode/repro-tvf/db"; // любой временный каталог
if (Directory.Exists(dir))
{
    Directory.Delete(dir, recursive: true);
}
Directory.CreateDirectory(dir);
var path = Path.Combine(dir, "main.db");

using var connection = new SqliteConnection($"Data Source={path}");
connection.Open();
Exec("CREATE TABLE instruction_state(session_id TEXT, initial_values TEXT, current_values TEXT)");
Exec("INSERT INTO instruction_state VALUES('s1', '{\"a\":\"h1\"}', '{\"a\":\"h2\"}')");

SqliteDataContext NewDb() => new SqliteDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers());

JoinedEntityBuilder<InstructionState, SqlFunctions.IJsonEachRow, SqlFunctions.IJsonEachRow> Q(SqliteDataContext db) =>
    db.From<InstructionState>()
        .CrossJoin(i => SqlFunctions.Sqlite.json_each(SqlFunctions.Sqlite.json_array(
            SqlFunctions.Sqlite.json(i.InitialValues),
            SqlFunctions.Sqlite.json(i.CurrentValues))))
        .CrossJoin(row => SqlFunctions.Sqlite.json_each(row.Item2.Value));

async Task Probe(string label, Func<Task> probe)
{
    try
    {
        await probe();
        Console.WriteLine($"{label}: OK");
    }
    catch (Exception ex)
    {
        var message = ex.Message.Split('\n')[0];
        if (message.Length > 200)
        {
            message = message[..200] + "...";
        }
        Console.WriteLine($"{label}: {ex.GetType().Name}: {message}");
    }
}

var ctx = NewDb();
await Probe("1 first prepare on fresh context", async () =>
    Console.WriteLine($"  AnyAsync={await Q(ctx).AnyAsync(CancellationToken.None)}"));
await Probe("2 second prepare on same context", async () =>
    Console.WriteLine($"  AnyAsync={await Q(ctx).AnyAsync(CancellationToken.None)}"));

var ctx2 = NewDb();
await Probe("3a simple query on fresh context", async () =>
    Console.WriteLine($"  AnyAsync={await ctx2.From<InstructionState>().AnyAsync(CancellationToken.None)}"));
await Probe("3b correlated query after simple query", async () =>
    Console.WriteLine($"  AnyAsync={await Q(ctx2).AnyAsync(CancellationToken.None)}"));

void Exec(string sql)
{
    using var cmd = connection.CreateCommand();
    cmd.CommandText = sql;
    cmd.ExecuteNonQuery();
}

[Table("instruction_state")]
internal sealed class InstructionState
{
    [Column("session_id")] public string? SessionId { get; set; }
    [Column("initial_values")] public string InitialValues { get; set; } = null!;
    [Column("current_values")] public string CurrentValues { get; set; } = null!;
}
```

## Фактический результат

```
  AnyAsync=True
1 first prepare on fresh context: OK
2 second prepare on same context: InvalidOperationException: The correlated CROSS/OUTER APPLY outer reference '2' (left-row slot 2) cannot be resolved to a source occurrence of the active render frame. A bound reference must name one of the left row's FROM/join...
  AnyAsync=True
3a simple query on fresh context: OK
3b correlated query after simple query: NullReferenceException: Object reference not set to an instance of an object.
```

Ключевые кадры для пробы 2: `MemberTranslator.ResolveBoundOuterAlias` <- `TryTranslateProjectionOuterReference` <- `SqlSourceRenderer.MakeTableFunction` <- `MakeJoin` <- `QueryPlanner.MakeSelect`.

Для пробы 3b: `MemberTranslator.VisitMember` (NullReferenceException) <- `BaseExpressionVisitor.VisitUnary` <- `SqlSourceRenderer.MakeTableFunction`.

## Ожидаемый результат

Все четыре пробы завершаются успешно (`AnyAsync=True`). Результат подготовки correlated-TVF запроса не должен зависеть от предыдущих подготовок на том же контексте; повторная подготовка того же запроса на тот же контекст — обычный сценарий (план-кэш/повторные вызовы).

## Дополнительная диагностика

- Отключение кэша запросов (`QueryCacheEnabled = false` на контексте) не помогает — проблема не в попадании в plan cache, а в состоянии рендера/реестра алиасов контекста после первой подготовки.
- Свежий контекст, созданный после «отравленных» контекстов, подготовливает запрос корректно: состояние хранится на контексте, не глобально.
- Полная форма запроса из реального скрипта (та же цепочка + `CrossJoin(PickedKey)` + два `LeftJoin` в `main`/`archive` по `refs.value` + фильтр) при свежем контексте даёт результат, в точности совпадающий с исходным raw SQL на 8 сценариях (включая NULL-значения blob'ов с обеих сторон и пустые JSON-объекты `{}`), в т.ч. внутри открытой транзакции через `ITransactionManager.UseTransaction`. То есть рендер и семантика при первой подготовке корректны — ломается именно повторная подготовка на использованном контексте.

## Окружение

- Nextorm 1.1.5 (`Nextorm`, `Nextorm.Sqlite`)
- .NET SDK 11.0.100, Linux
- SQLite — bundled в `Microsoft.Data.Sqlite` (транзитивно через `Nextorm.Sqlite`)

Связано: #415 (сама фича correlated `CrossJoin`).

````

### issue-504

- title: Postgres: bare-проекция single-column derived APPLY (p.Item2) рендерит невалидный SQL
- url: https://github.com/AlexeyShirshov/nextorm/issues/504
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-504.json`

Body (verbatim):

````
## Симптом

Bare-проекция единственной колонки коррелированного derived APPLY (`p.Item2` целиком, без члена) рендерит невалидный SQL вместо колонки derived-источника:

```sql
select Item2.
from ...
```

PostgreSQL отвечает `42601: syntax error at or near "select"` (позиция 22). Проекции через член (`p.Item2.Id`) работают (см. `PostgresSourceRenderingBranchCoverage4Tests.CrossApply_OnClassOwnedRows_ShouldEvaluateTheCorrelatedSourcePerRow`).

## Воспроизведение

```csharp
Context.From<Pg4rMarker>()
    .Where(m => m.Grp == 1)
    .CrossApply(m => Context.From<Pg4rMarker>()
        .Where(x => x.Num == m.Num && x.Id > m.Id)
        .Select(x => x.Id))
    .Select(p => new { V = p.Item2 })
    .ToList();
```

## Ожидаемое поведение

`TryRenderBoundSlotValue` (`src/nextorm.core/Visitors/Functions/MemberTranslator.cs:979`, вызывающий — строка 469) по своему контракту привязывает bare-item к колонке single-column derived-слота. Фактически ветка не срабатывает: видимо, registry коррелированного derived APPLY не резолвит `(projectionType, slot)` или команду источника, и фолбэк рендерит `Item2.` + пустую колонку вместо привязки слота либо чистого отказа (`BuildSqlCommandException`).

## Контекст

Найдено при доборе покрытия core-трансляторов в ворктри `coverage-integration-branch-80`: ветка `TryRenderBoundSlotValue` имеет hits=0 в integration gate. Диагностический факт удалён из сюиты (не закрепляет битый SQL), дефект заведён этим ишью.

````

### issue-505

- title: SelectGroup: ключ с вложенным captured member (holder.Limit) падает при исполнении с незанятым параметром $Limit
- url: https://github.com/AlexeyShirshov/nextorm/issues/505
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-505.json`

Body (verbatim):

````
## Симптом

`SelectGroup` с ключом группирования, содержащим вложенный captured member (`holder.Limit`, а не простую captured-переменную), падает при исполнении:

```
System.InvalidOperationException:
Must add values for the following parameters: $Limit
```

Тот же предикат в обычном `Select` биндится и исполняется нормально (проверено на SQLite: plain-проекция с тем же выражением доходит до чтения данных).

## Репро (SQLite, любая сущность с int? Score)

```csharp
var low = new Threshold(5); // class Threshold { public int Limit { get; } }

ctx.From<E>().SelectGroup(x => new
{
    Above = x.Score > low.Limit,
    Rows = SqlFunctions.Sql.count(x.Id)
}).ToList(); // InvalidOperationException: Must add values for the following parameters: $Limit
```

## Ожидаемое поведение

Параметр ключа группирования биндится так же, как в plain-проекции, либо форма отклоняется на этапе preparation понятной ошибкой.

Найдено в ходе coverage-пилота (ветка `coverage/integration-branch-80`); диагностические факты удалены и не запинены.

````

### issue-506

- title: Captured delegate invocation в проекции (parity(x.Id)) биндит незанятый параметр вместо трансляции или отказа на preparation
- url: https://github.com/AlexeyShirshov/nextorm/issues/506
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-506.json`

Body (verbatim):

````
## Симптом

Вызов captured-делегата в проекции (`parity(x.Id)`) не транслируется и не отклоняется на этапе preparation: движок биндит параметр делегата как скаляр и исполнение падает в драйвере:

```
System.InvalidOperationException: Must add values for the following parameters: $parityid
```

Падение одинаково для plain `Select` и для `SelectGroup` (SQLite).

## Репро

```csharp
Func<int, int> parity = id => id % 2;

ctx.From<E>().Select(x => new { P = parity(x.Id) }).ToList();
// InvalidOperationException: Must add values for the following parameters: $parityid
```

## Ожидаемое поведение

Либо поддержка вызова делегированного выражения при трансляции, либо отказ на этапе preparation с понятным `NotSupportedException` вместо ошибки драйвера при исполнении.

Найдено в ходе coverage-пилота (ветка `coverage/integration-branch-80`); диагностические факты удалены и не запинены.

````

### issue-507

- title: new DateTime(...) в проекции рендерит невалидный SQL вместо трансляции или отказа на preparation
- url: https://github.com/AlexeyShirshov/nextorm/issues/507
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-507.json`

Body (verbatim):

````
## Симптом

Конструктор даты в проекции (`new DateTime(2024, 1, x.Id % 2 + 1)`) рендерится в невалидный SQL; SQLite отвечает:

```
Microsoft.Data.Sqlite.SqliteException: SQLite Error 1: 'near "(": syntax error'.
```

Форма не поддерживается транслятором, но вместо отказа на этапе preparation генерируется битый SQL (тот же класс дефекта, что у #504).

## Репро (SQLite)

```csharp
ctx.From<E>().Select(x => new { Day = new DateTime(2024, 1, x.Id % 2 + 1) }).ToList();
// SqliteException: 'near "(": syntax error'
```

## Ожидаемое поведение

Либо трансляция конструктора даты в диалектную форму построения даты, либо отказ на этапе preparation (`NotSupportedException`) вместо генерации невалидного SQL.

Найдено в ходе coverage-пилота (ветка `coverage/integration-branch-80`); диагностические факты удалены и не запинены.

````

### issue-512

- title: File/Web provider: ARRAY JOIN form silently executes without expansion instead of being refused
- url: https://github.com/AlexeyShirshov/nextorm/issues/512
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-512.json`

Body (verbatim):

````
## Симптом

`ARRAY JOIN`-форма на файловом (и веб-) провайдере молча исполняется как обычный запрос без разворачивания массива, хотя `SourceDataContext.ValidateSource` содержит руку `command.ArrayJoinExpressions is { Count: > 0 }`, предназначенную такие формы отклонять.

## Воспроизведение

```csharp
using var context = (DataContext)new DataContextBuilder().UseCsv("fixture.csv").CreateDataContext();
var source = context.From<Entry>();
// Не бросает: возвращает строки без arrayJoin-разворачивания.
_ = source.ArrayJoin(r => new[] { r.Amount }).Select(r => r.Amount).ToList();
```

## Ожидаемое поведение

`NotSupportedException` («This read-only provider does not support the requested query shape…») на execution, как для остальных provider-specific форм (Settings/PreWhere/Final/LimitBy и т.д. отклоняются корректно).

## Гипотеза причины

`QueryCommand.ArrayJoinExpressions => Prep?.PreparedArrayJoin` — на момент вызова `ValidateSource` (внутри `PrepareSource`, до подготовки команды) `Prep == null`, поэтому рука никогда не срабатывает на этом пути. Нужна проверка исходного билдер-состояния (`ArrayJoins` на билдере/команде до preparation) либо перенос проверки после preparation.

Найдено при замере интеграционного branch coverage: ветвь `SourceDataContext.ValidateSource` (ArrayJoinExpressions, 3 ветви) недостижима через публичный API файлового провайдера.

````

### issue-513

- title: Подготовленное чтение AcrossBuckets на нескольких шардовых соединениях
- url: https://github.com/AlexeyShirshov/nextorm/issues/513
- labels: none
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-513.json`

Body (verbatim):

````
**Задача:** из приложения подготовить чтение один раз и повторно выполнить его через контекст с совместимым провайдером и эквивалентным для запроса маппингом, а топология между запусками переразрешается (см. п. 8). Сейчас `ShardQuery` даёт терминалы чтения, но не reusable prepared-объект на весь набор бакетов. `PrepareBuffered()` на `AcrossBuckets` — предлагаемый вид API, не утверждённая сигнатура; упомянут только как иллюстративный пример для buffered-чтений и не ограничивает первый выпуск buffered-терминалами. **Согласованный контракт:** (1) Один объект на набор выбранных бакетов, результат по каждому бакету в порядке запроса, включая пустой результат; без слияния по шардам. (2) Команды для вариантов бакетов можно переиспользовать, вызывающий не передаёт `DbConnection[]`. Завершение породившего `DataContext` не делает план недействительным: выполнение возможно через другой совместимый контекст с его соединениями и действующими проверками доступа. Не удерживать исходный контекст или его транзакцию и не переносить разрешение между вызовами. (3) Для подходящей материализации сохранить существующие условия батчинга: если обычный `AcrossBuckets` при тех же условиях для восьми бакетов на двух соединениях выполняет два батча, prepared выполняет два, а не восемь отдельных команд. Не объединять команды разных соединений. Это существующее условие для eligible buffered-чтений, а не новое универсальное требование батчинга для всех терминалов. Для форм, где батч неприменим при существующих условиях, сохранять корректный побакетный путь. (4) Поддерживаются все публичные терминалы исполнения, уже присутствующие на `ShardQuery<TEntity>` и `ShardQuery<TEntity,TResult>`, в их существующей форме и со всеми существующими sync/async перегрузками, порядком и побакетной семантикой, включая исключения для пустого результата и cardinality. Конкретно: на обоих фасадах — `ToList[Async]`, `ToArray[Async]`, `AsAsyncEnumerable`, `Count` и `Any`; на entity-фасаде также `First`/`Single` (с существующими async-перегрузками). `AsAsyncEnumerable` отдаёт один вектор на бакет, а не глобальный построчный streaming по всем бакетам. Count, existence и cardinality выполняются на стороне сервера так же, как в обычном пути, и не вычисляются материализацией полного списка. (5) Позиционные аргументы: один запуск принимает один общий набор позиционных аргументов для всех выбранных бакетов. При следующем запуске того же prepared-объекта значения могут измениться; API для отдельных значений по `bucketId` в этот сценарий не входит. Например, два последовательных выполнения `Id > порог` с 100 и 200 должны читать по соответствующему порогу на обоих соединениях, без утечки значений от первого вызова. Для формы, которая допускает батчинг, сохраняется тот же бюджет отправок. (6) Терминал выбирается при исполнении на одном reusable prepared fan-out фасаде, а не при подготовке. Один объект на запрос и зафиксированный набор бакетов. Иллюстрация: `var p = q.Prepare(); var counts = p.Count(ctx, 100); var rows = p.ToList(ctx, 100);`. Вызывающий выбирает терминал при исполнении. Нужная форма плана (например, подсчёт или чтение строк) готовится лениво при первом использовании; повторный запуск совместимой формы переиспользует план с аргументами текущего вызова. Не требуется заранее строить SQL для всех терминалов. Разные формы плана не означают один общий SQL для разных вариантов, а для скалярных терминалов батчинг не подразумевается. Связывание значений, выбор соединения и действующие проверки доступа остаются на каждое исполнение. Имена в примере иллюстративны; ранее предложенный `PrepareBuffered()` не выбран в качестве единственной точки входа. (7) У shared prepared fan-out нет thread affinity, и поддерживается конкурентное исполнение: нет привязки к потоку подготовки; один публичный prepared handle допускает перекрывающиеся вызовы из независимых совместимых `DataContext` на разных физических соединениях и не сериализует DB I/O за handle-wide lock. Параметры времени исполнения, grant/проверки доступа, транзакция, cancellation token, reader/результаты и порядок бакетов являются invocation-local. Ленивый план при конкурентном первом использовании публикуется безопасно: частично инициализированные планы никогда не должны быть видны, и значения других вызывающих не должны утекать. На одном физическом соединении сохраняются обычные ограничения overlap prepared command/connection; это не обещание thread-safety для `DataContext`, драйвера, отдельного enumerator или неограниченного доступа к shared connection. (8) Смена владельца между запусками — согласованное поведение: между исполнениями маршруты переразрешаются и перепроверяются по текущему размещению бакетов, затронутые группы по соединениям перегруппировываются без повторного Prepare, совместимые планы отдельных бакетов переиспользуются, устаревшая группа никогда не отправляется прежнему владельцу. Живой миграции и гарантии топологии посреди исполнения нет. Независимо сконфигурированные контексты поддерживаются, когда установлена эквивалентность маппинга, релевантная запросу, при совместимых провайдере и диалекте; неравнозначность маппинга или невозможность её установить отклоняет исполнение до выдачи любого SQL. Различия маппинга несвязанных сущностей не делают контекст несовместимым. Соединения, разрешения и значения являются per-execution и не являются требованиями совместимости по ссылке (compatibility-by-reference). **Проверка:** на совместимых независимых контекстах после завершения первого использовать тот же объект, проверить фактические выполнения на двух соединениях и соответствие результатов бакетам и порядку; не подменять доказательство числом логических планов. Проверяемый сценарий: чередование Count → ToList → Count на одном объекте — первые использования различных форм могут готовить планы, последнее Count не должно перестраивать совместимый count-план; результаты, аргументы и политики корректны. Приёмочный пример конкурентности: один и тот же `p`, два совместимых контекста с независимыми шардовыми соединениями, два разных порога, намеренно перекрывающиеся исполнения, включая первое использование; оба возвращают ожидаемые побакетные результаты без cross-talk, при этом совпадение по времени само по себе не используется как доказательство. Приёмочный пример смены владельца: тот же `p` без нового Prepare; между запусками бакет переходит от владельца A к владельцу B; второй запуск разрешает текущие маршруты, перегруппировывает батчи под новые соединения, не отправляет старую группу владельцу A, переиспользует совместимые планы бакетов и возвращает правильные побакетные результаты. Приёмочный пример совместимости: независимо сконфигурированные контексты с эквивалентным для запроса маппингом при совместимом провайдере/диалекте успешно выполняют один `p`, несмотря на различия в несвязанном маппинге и разные соединения, разрешения и значения; при неравнозначном или непроверяемом маппинге исполнение отклоняется до любого SQL, то есть ни одна команда не выполняется. **Не решено:** механизм привязки позиционных аргументов к шагам готового батча (пользовательская семантика выше согласована), точные имена и форма публичного API. Не вводить `AcrossShards` или распределённую транзакцию как предусловие. **Связанные:** #69, #394, #434 — существующие шардирование, маршрутизация, немедленное выполнение батчей; новый scope — явное повторное prepared-исполнение fan-out.

````

### issue-514

- title: Engine (QueryCommand): OfType/Cast type selection (LINQ provider currently NotSupported)
- url: https://github.com/AlexeyShirshov/nextorm/issues/514
- labels: none
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-514.json`

Body (verbatim):

````
## Summary

Engine task (not a provider-only task): add type filtering/casting capability to the NextORM engine (`QueryCommand` / builders and SQL renderers) so that `Queryable.OfType<TResult>()` and `Queryable.Cast<TResult>()` can be represented as real query commands over a mapped source.

Until this engine capability exists, the native LINQ provider (`NextormQueryProvider`) must keep throwing `NotSupportedException` for `OfType` / `Cast` (no dispatch definitions in `src/nextorm.core/Query/Linq/NextormQueryProvider*.cs`).

Related tracking: #20 (LINQ support). Reference behavior verified in linq2db master sources (2026-12-10): `OfType` is in the `Methods.Queryable` registry (`Source/LinqToDB/Internal/Reflection/Methods.cs`) with dedicated `OfTypeBuilder.cs` / `CastBuilder.cs` in `Source/LinqToDB/Internal/Linq/Builder/`. Per project rule, everything linq2db translates to SQL should translate to `QueryCommand` here; unsupported combinations throw typed `NotSupportedException` with a reason.

## Engine task

Define and implement how type selection over a mapped source is represented in the engine (exact API shape is the implementer's choice, but it must be an engine capability, not a provider-side identity rewrite):

- `OfType<TResult>()`: keep only elements assignable to `TResult` (non-matching and NULL elements are skipped).
- `Cast<TResult>()`: cast every element to `TResult` (non-matching elements are a semantic error, unlike `OfType` — the engine/provider must not silently turn `Cast` into `OfType`).
- Same-type case (`TResult` == source element type) may be identity, but derived/base-type cases need a defined engine representation: single-table inheritance discriminator, union of subtype tables, or an explicit refusal with reason where mapping cannot express it.

## Acceptance criteria

- [ ] Engine represents type selection over a mapped source (direct builder/SQL tests, not only LINQ tests), or refuses inexpressible shapes with a reason bound to the mapping limitation
- [ ] `OfType` skip semantics and `Cast` failure semantics pinned by live tests (SQLite + server provider where applicable), including NULL elements
- [ ] After the engine capability lands, `NextormQueryProvider` maps `Queryable.OfType` / `Queryable.Cast` onto it; until then the provider refusal remains `NotSupportedException`
- [ ] Composition with `Where` / `OrderBy` / `Select` covered

````

### issue-516

- title: Mapping contract cannot carry a declared column DEFAULT expression (SQLite dflt_value is dropped)
- url: https://github.com/AlexeyShirshov/nextorm/issues/516
- labels: bug
- state: OPEN
- source record: `.pdca/collection-milestone-1.1.6/rv1/gh/issue-516.json`

Body (verbatim):

````
## Symptom

A declared column `DEFAULT` expression cannot be represented in the NextORM mapping contract, so it is silently lost between catalog introspection and generated code.

Repro (SQLite): a table declared with `DEFAULT 7` (`scaffold_defaults`) generates a context/mapping that contains no default. The live catalog declares the default; the generated mapping does not carry it. There is currently no supported mapping member to put it in.

## Evidence (published 1.1.5 artifacts, metadata inspection)

- The generated code emits the BCL `System.ComponentModel.DataAnnotations.Schema.ColumnAttribute`, which has only `Name`, `Order`, `TypeName` — no `Default*` member of any kind.
- There is no `NextORM.Core.ColumnAttribute` typedef, `IPropertyMetadata` has no default-carrying member, and `EntityPropertyBuilder<T>` has no default method. The SQLite package defines no attribute type.
- The only DEFAULT-related public surface cannot carry an expression:
  - `NextORM.Core.SqlDefault.Value` is a data-less insert-time marker ("it carries no data"); it cannot distinguish `7` from `NULL` from `CURRENT_TIMESTAMP`, and the SQLite dialect explicitly rejects it in a `VALUES` list.
  - `SupportsColumnDefault` / `MakeColumnDefault(KeywordCase)` renders the bare keyword only, takes no expression text, and is not overridden by the SQLite dialect.
  - `SupportsDefaultValues` / `MakeDefaultValues` enables only the all-defaults row form (`INSERT ... DEFAULT VALUES`).
- The value is already available at generation time: SQLite `pragma_table_xinfo.dflt_value` distinguishes no `DEFAULT` (NULL) from `DEFAULT NULL` (`'NULL'`), `DEFAULT 7` (`'7'`) and `DEFAULT CURRENT_TIMESTAMP` (`'CURRENT_TIMESTAMP'`). The extensions catalog model maps it (`PragmaTableXinfo.Column4`), but the generator never consumes it — and there is nowhere in the mapping contract to emit it.

## Required change (target: 1.1.6)

Add a compatible, additive public mapping contract member that carries a declared SQL `DEFAULT` expression:

- carries the declared expression text (e.g. `7`, `NULL`, `CURRENT_TIMESTAMP`);
- distinguishable tri-state at the metadata level: not declared vs declared-with-expression (including the expression `NULL`);
- emittable by generated code and read by the metadata provider into property metadata;
- no breaking change to the existing 1.1.5 surface.

Companion change in the extensions repo: `SqliteSchemaGenerator` consumes `dflt_value` and emits the new member (and invents no default when none is declared).

## Related

- AlexeyShirshov/nextorm.extensions#4 — `SqliteSchemaGenerator` drops declared column DEFAULT (the generation-side locus).
- #423 — whole-matrix audit; the `default-7` row is the known unmet row this issue tracks on the contract side.

````

## Items

| id | group | branch | status | plan_state | form | contract | overlay | cycle_id | status_path | plan_revision | baseline_ref | footprint | prerequisites | incomplete_reason | patch_path | status_link | terminal | disposition | preparation_state | preparation_ref | campaign_ref |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| issue-498 | group-1 |  | done | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-498-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | accepted whole item; ACT completed; local commit `cb3034133a65505f856012df45fdd394587edaa0` (`src/nextorm.core/DataContext/Sql/SqlBuilder.cs`, `tests/nextorm.sqlite.tests/Regression/Issue498ExceptBoundUntypedInTests.cs`); issue #498 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/498 |  |  |  | .pdca/status/issue-498-1.md | execution | finalized |  |  |  |
| issue-499 | group-1 |  | done | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-499-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | accepted whole item; ACT completed; local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` (`feat(sqlite): translate ordinal Contains/StartsWith/EndsWith via instr/substr (#499)`; 13 recorded candidate files: `StringFunctionTranslator.cs`, `ISqlDialect.cs`, `SqlDialectBase.cs`, `SqliteDialect.cs`, both `PublicAPI.Unshipped.txt`, `StringSemanticsSqlGenerationTests.cs`, `Issue499SqliteOrdinalStringTests.cs`, `CommonTestSuite.StringSemantics.cs`, EN+RU `scalar-functions/01-string-functions.md` and `advanced/limitations.md`); issue #499 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/499 |  |  |  | .pdca/status/issue-499-1.md | execution | finalized |  |  |  |
| issue-500 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-500-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | ACT finalized terminal incomplete (attempts=1, n=1/3, N=1, r=1); final CHECK not accepted round 3 pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}; D500-01 and P02 unverified; r1 re-gather allowance spent, no second gather; expert disposition (b) pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"} — mandatory proof unverified; no authorized continuation under r1; retrospective pinned {"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"}; candidate preserved as patch, product paths rolled back, apply-check exit 0; no commit, issue #500 open, no collection credit |  | mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility); attempts=1 (n=1/3); no commit; issue #500 remains open; no collection credit | .pdca/issue-500/rv1/issue-500-candidate.patch | .pdca/status/issue-500-1.md | execution | finalized |  |  |  |
| issue-501 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-501-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-501-1.md | execution | active |  |  |  |
| issue-504 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-504-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-504-1.md | execution | active |  |  |  |
| issue-505 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-505-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-505-1.md | execution | active |  |  |  |
| issue-506 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-506-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-506-1.md | execution | active |  |  |  |
| issue-507 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-507-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-507-1.md | execution | active |  |  |  |
| issue-512 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-512-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-512-1.md | execution | active |  |  |  |
| issue-513 | group-1 |  | incomplete | n/a | campaign |  |  | 1 | .pdca/status/issue-513-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-513-1.md | execution | active | ready | .pdca/collection-milestone-1.1.6/items/issue-513/preparation.md@r1 |  |
| issue-514 | group-1 |  | incomplete | n/a | campaign |  |  | 1 | .pdca/status/issue-514-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-514-1.md | execution | active | ready | .pdca/collection-milestone-1.1.6/items/issue-514/preparation.md@r1 |  |
| issue-516 | group-1 |  | incomplete | ready | cycle | cycle | pdca-dotnet | 1 | .pdca/status/issue-516-1.md | 1 | 148b0430db1742c8281915aff608e0f1f5536f1b | incomplete, group-stopped, not executed — issue-500 terminal incomplete stopped group-1; schedule-revision decision applied (stop stands, no successor schedule, approved revision bindings preserved) |  | the group is stopped |  | .pdca/status/issue-516-1.md | execution | active |  |  |  |

## Groups

| id | items/order | worktree | branch/ref | status |
| --- | --- | --- | --- | --- |
| group-1 | issue-498, issue-499, issue-500, issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516 | /home/alex/sources/nextorm (current worktree) | 1.1.6 (current branch; no group/task branch, no merge, no merge barrier because one group; stopped, not merged — approved membership, order and revision bindings preserved, no successor schedule) | incomplete |

## Phase decisions

- Entry PLAN: pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/entry-plan.md", "sha256": "284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728"}
- Per-item PLANs: 10/12 cycle PLANs ready (issue-498, issue-499, issue-500, issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-516); issue-513 and issue-514 campaigns prepared (preparation_state=ready); 0 pending
- Item PLAN issue-498: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-498/plan.md", "sha256": "ed33925fdd51f20b63fd63ae2648349ce13691ff547bede69a8c193f858eddd3"}
- Item PLAN issue-499: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-499/plan.md", "sha256": "9f0cd55d2ada3e9de1046b70f7f4c0b9016deb0f3dc571936ea3f5481baf2ee1"}
- Item PLAN issue-500: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md", "sha256": "1de10c6312c2a8f92998a723ab35e47d5f00fd914a542fff3fe5e8afdca6d9fe"}
- Item PLAN issue-501: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-501/plan.md", "sha256": "f5dfc867c32eecc25b60fcc4baaa997b4fdae0263934bb41963b3cdd0749699e"}
- Item PLAN issue-504: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-504/plan.md", "sha256": "72dc63435019478fc1166bcd8b3fa3647072635b4b887bd4184d304c3328fe58"}
- Item PLAN issue-505: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-505/plan.md", "sha256": "95c5b54e3332240c6594aaca90d76945828ff33a8015d1e2907d67be33d2f238"}
- Item PLAN issue-506: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-506/plan.md", "sha256": "b5ed86deb4376dd291582dbfbf244600046e02190e8d43a03f9613ee49f1b28e"}
- Item PLAN issue-507: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-507/plan.md", "sha256": "ed18c2589f54811f0ac034699ac03821443713996b6c3291275631eb338f67b5"}
- Item PLAN issue-512: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-512/plan.md", "sha256": "2dcb78746e05462612120589fd082c065efea732d2dba461cd05c8acb27a55bd"}
- Item PLAN issue-516: {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-516/plan.md", "sha256": "f4e463e256977a8b79aeaf3182f177d5911ea966cd83a170a112cdf20c134ebc"}
- Item PLAN issue-514 (campaign, form incremental): {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-514/plan.md", "sha256": "1935560f2b8e1e1888200c9771e82d50614ec549191d2cdf44fbd955a2197c5e"}
- Campaign preparation issue-514: preparation_state=ready; preparation_ref .pdca/collection-milestone-1.1.6/items/issue-514/preparation.md@r1 (immutable charter r1; runtime campaign_ref not opened)
- Item PLAN issue-513 (campaign, form incremental): {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-513/plan.md", "sha256": "a16d2a5a965ff69e34c104f711877bed57ae2994624ec0e7c8fb8b2f86fc9423"}
- Campaign preparation issue-513: preparation_state=ready; preparation_ref .pdca/collection-milestone-1.1.6/items/issue-513/preparation.md@r1 (immutable charter r1; runtime campaign_ref not opened)
- Notice: item PLAN originals were pinned via report_ref.py from the exact pdca-planner reports; the persist dispatch contained no marked PLAN bodies, so no plan text was reconstructed or retyped (CRLF-normalized per repository convention).
- ALL-barrier: met (12/12 — 10 cycle PLANs with plan_state=ready; issue-513 and issue-514 campaigns with preparation_state=ready and valid preparation_ref) — каждый элемент должен быть подготовлен (saved cycle PLAN или campaign charter) либо иметь записанное PLAN-terminal разрешение
- Clustering/scheduling: recorded — schedule decision {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-decision.md", "sha256": "f6dadb6bdc3f5efaf16a52568f8901361f4a56d0023f069a9645d5f9cf94f03c"}; no hard DAG edges; one sequential `group-1` because parallel group disjointness is not proven (shared `src/nextorm.core` surfaces: `MemberTranslator`, `SqlSourceRenderer`, `SqlBuilder`, `EntityBuilder`, `PublicAPI.Shipped.txt`, docs); the recorded order is a deterministic tie-breaker, not a dependency chain
- Schedule PLAN revision vector: all 12 items r=1 (10 cycle PLANs r1; issue-513 and issue-514 campaign preparation r1, preparation_refs unchanged, campaign_ref empty)
- Lane reservation: one sequential lane in the current worktree `/home/alex/sources/nextorm` on branch `1.1.6` (no group/task branch, no merge, no merge barrier because one group); one designated flat-primary driver (`plan_cap=4`, `lane_cap=1` in header); a successor inherits accepted commits only, not rejected changes; the host build-memory gate remains binding
- Notice: schedule decision pinned via report_ref.py from pdca-planner session `ses_d9e8ad87bffevB8ddFaEDhuJqO` (title Collection schedule decision; the brief-cited `ses_d8ad87bffevB8ddFaEDhuJqO` was not found — same suffix, missing `9e`; the DB session above was exported and matched); pinned file renamed to schedule-decision.md and CRLF-normalized per repository convention, sha256 recomputed on the CRLF file
- Merge strategy: one group — no merge and no merge barrier (current worktree/branch `1.1.6`); автокоммит разрешён пользователем (U02, только коммиты, без push)
- Notice: flat-primary fallback — no nested pdca-orchestrator runners are installed/available, single designated driver drives the items inline, and the host build-memory gate serializes build-capable work; причина записана в header (cap_reason, lane_cap: 1)
- Item issue-498 ACT completed: whole item accepted on the frozen candidate (CHECK pinned `{"path": ".pdca/issue-498/rv1/check-report.md", "sha256": "5d74c0e1bb912ecbfb178cd7c0959ea7c2cd5e8b2bdc1076a7600b8048efcc65"}`; counters N=1, r=1, n=1/3 unchanged); retrospective pinned `{"path": ".pdca/issue-498/rv1/retrospective-report.md", "sha256": "7c801e5a119ee507c20b9efa64113aced51ef0aaada92a081a8b970e62f7ba33"}`; local commit `cb3034133a65505f856012df45fdd394587edaa0` (`fix(core): render Except right operand against its own registry for @in subquery (#498)`, only `src/nextorm.core/DataContext/Sql/SqlBuilder.cs` + `tests/nextorm.sqlite.tests/Regression/Issue498ExceptBoundUntypedInTests.cs`, no push); issue #498 closed after the commit (https://github.com/AlexeyShirshov/nextorm/issues/498, verified CLOSED 2026-12-10T21:33:38Z); item status `done`, disposition `finalized`; group-1 remains `in-progress` with 11 items pending; next allowed step = DO issue-499
- Item issue-499 ACT preparation: whole item accepted on the frozen candidate (CHECK pinned `{"path": ".pdca/issue-499/rv1/check-report.md", "sha256": "d069425b3bab2b875ff562f8733da53e296a5290ba344b5638d14c8342720957"}`; counters N=1, r=1, n=1/3 unchanged; P03 `unverified — ACT exit criterion` pending the ACT commit); retrospective handoff packaged `{"path": ".pdca/issue-499/rv1/check-d4b6840da9663f8a58b295a39d4197a988534838c132316ccec9a5d3245a43d6.md", "sha256": "d4b6840da9663f8a58b295a39d4197a988534838c132316ccec9a5d3245a43d6"}`; ACT started, retrospective pending — ACT not finalized, item row stays `in-progress`, no staging/commit/push/issue closure in this step; next allowed step = pdca-check retrospective dispatch issue-499
- Item issue-499 ACT completed: whole item accepted on the frozen candidate (CHECK pinned `{"path": ".pdca/issue-499/rv1/check-report.md", "sha256": "d069425b3bab2b875ff562f8733da53e296a5290ba344b5638d14c8342720957"}`; counters N=1, r=1, n=1/3 unchanged); retrospective pinned `{"path": ".pdca/issue-499/rv1/retrospective-report.md", "sha256": "4115d4f5f1c520abb8959537ece15452fa8c6289cb215e7fcd92f17730841f1d"}`; local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` (`feat(sqlite): translate ordinal Contains/StartsWith/EndsWith via instr/substr (#499)`, only the 13 recorded accepted candidate files — Notice: the ACT dispatch brief counted 12, the recorded §DO list is 13 (EN+RU docs are two pages each), used verbatim; no push); issue #499 closed after the commit (https://github.com/AlexeyShirshov/nextorm/issues/499, verified CLOSED 2026-12-10T22:13:16Z); item status `done`, disposition `finalized`; group-1 remains `in-progress` with 10 items pending; next allowed step = DO issue-500
- Item issue-500 CHECK impasse recorded: third CHECK verdict `not accepted` (round 3, r=1, N=1, n=1/3 unchanged); D500-01 (API-form/key-position coverage) and P02 (live ordinal-ordering evidence on the providers that opt into the new behavior) remain `unverified` and have spent the r1 evidence re-gather allowance, with no second gather permitted; no implementation defect, no criteria/contract defect and no diagnosed resource failure established; no PASS, no commit, no issue closure; item stays `in-progress`, group-1 unchanged (10 items pending incl. issue-500), no defect keys opened (non-acceptances are evidence insufficiency, not product defects); CHECK handoffs `.pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md` and `.pdca/issue-500/rv1/check-611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96.md` plus the CHECK rounds recorded in the item status; re-gather index `.pdca/issue-500/rv1/regather/regather-01.md`; probe SQL `.pdca/issue-500/rv1/regather/probe-outer-sql.txt`; next allowed step = mandatory pdca-escalate expert review decision (issue-500), escalation pending, the driver has dispatched it, before any fourth CHECK/attempt
- Item issue-500 ACT preparation (terminal incomplete closure): final CHECK pinned `{"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}` (round 3 `not accepted`, r=1 N=1 n=1/3 unchanged); mandatory expert review disposition (b) incomplete finalization pinned `{"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"}` — reason: mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility), counters unchanged, candidate preserved uncommitted, #500 open, no collection credit; ACT started for a terminal incomplete closure, incomplete pending retrospective, retrospective handoff packaged `{"path": ".pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md", "sha256": "54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153"}`; item row stays `in-progress` until ACT finalization, ACT not finalized, no patch/rollback/staging/commit/push/issue closure in this step; next allowed step = pdca-check retrospective dispatch issue-500
- Item issue-500 ACT finalized (terminal incomplete): final CHECK pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"} (round 3 `not accepted`, r=1 N=1 n=1/3 unchanged); mandatory expert review disposition (b) pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"} — reason: mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility), counters unchanged (attempts=1, n=1/3); retrospective pinned {"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"}; candidate preserved as patch `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` (24 files, intent-to-add removed), #500 product/test/docs paths rolled back, git apply --check exit 0; no commit, no staging, no push, no issue closure, #500 open, no collection credit; group-1 `incomplete` stopped by item issue-500 (not merged; no merge applies — one group); remaining 9 items (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516) stay `pending` and explicitly not executed; continuation suspended pending an explicit collection schedule decision (pdca-planner) per §Stale plan and schedule revision; accepted goals 2/12, incomplete 1; next allowed step = collection planner schedule decision (issue-500 incomplete; remaining 9 items)
- Schedule-revision (continuation) decision applied: pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-revision-decision.md", "sha256": "a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d"} (canonical pin report-a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d.md materialized byte-identically at the named path, verify exit 0; planner session `ses_d9dc5e786ffeTB2YSZejM8QzFQ`) — Decision A: group-1 stopped, not merged, approved membership/order/revision bindings preserved, no successor schedule; issue-498 `done` at `cb3034133a65505f856012df45fdd394587edaa0` and issue-499 `done` at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged; issue-500 OPEN terminal `incomplete`, reason mandatory proof unverified; no authorized continuation under r1, N=1 r=1 n=1/3, patch preserved sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`, no collection credit; issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516 changed pending to `incomplete`, each with the exact reason "the group is stopped", all nine not executed; no further item DO/CHECK is authorized for the stopped group; completeness partial 2/12 accepted, 1 execution-incomplete, 9 group-stopped, target 12/12 unmet, #459 excluded, no push; collection integration CHECK handoff prepared {"path": ".pdca/collection-milestone-1.1.6/rv1/check-0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28.md", "sha256": "0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28"} (candidate mode, included work only, not yet run); next allowed step = collection integration CHECK (included work) then collection ACT

- Collection ACT preparation (partial outcome): integration CHECK PASS for included work pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"} (canonical pin `.pdca/collection-milestone-1.1.6/rv1/report-0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4.md` materialized byte-identically at the named path, verify exit 0; pdca-check session `ses_d9dc1966cffeXRSK3E94Do8Twk`) — integrated-tree verdict PASS for issue-498/issue-499 at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`; P03 unmet blocks full collection completion, not the integration PASS (per pinned report); completeness unchanged (accepted 2/12; execution-incomplete 1 (issue-500); group-stopped 9; 12/12 unmet; 0 plan-terminal); Decision A preserved (group-1 stopped, not merged, no successor schedule, approved membership/order/revision bindings preserved); no further item acceptance authorized; ACT started, outcome pending retrospective, ACT not finalized; collection retrospective brief/handoff packaged {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"} via `check_handoff.py retrospective` (complete `check.md` and ACT retrospective contract inline, plus the parent-only override verbatim in the brief); no staging/commit/push/product change in this step; next allowed step then = pdca-check retrospective dispatch (collection-level) then collection ACT finalization — since superseded by the ACT finalization entry below
- Collection ACT finalized (partial outcome): accepted goals 2/12 (issue-498 `done` at `cb3034133a65505f856012df45fdd394587edaa0`, issue-499 `done` at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`); execution-incomplete 1 (issue-500 OPEN, terminal `incomplete`, reason mandatory proof unverified; no authorized continuation under r1, candidate patch `.pdca/issue-500/rv1/issue-500-candidate.patch@sha256:7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` preserved, no collection credit); group-stopped 9 (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516 OPEN, not executed, each reason "the group is stopped"); integrated-tree CHECK verdict PASS for included work only (pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}), distinct from collection completeness; 12/12 unmet; Decision A preserved (group-1 stopped, not merged, no successor schedule); #459 excluded/untouched; preserved results: accepted commits, #500 candidate patch, item/collection statuses and evidence; no worktrees/branches exist (one group, current branch `1.1.6`); nothing deleted; no further authorized item DO/CHECK; remaining open issues await a user decision (their plans/preparations/evidence preserved for a future authorized run); this status file kept as the closed record, must not be deleted; no staging/commit/push in this finalization

## General verification and recovery

- state: pass
- last common C: integration CHECK PASS for included work (issue-498/issue-499 at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`), pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}; P03 unmet blocks full collection completion, not the integration PASS
- blocking reason: none for the integrated-tree verdict (PASS for included work); full collection completion blocked by P03 unmet — completeness partial 2/12 accepted, 1 execution-incomplete (issue-500), 9 group-stopped not executed, target 12/12 unmet; group-1 stopped incomplete not merged (Decision A preserved); no further item acceptance authorized
- defect history: empty (none) — no defect keys opened for issue-500 (non-acceptances are evidence insufficiency, not product defects)
- linked corrective cycle: none
- next allowed step: none — collection ACT finalized partial; no further authorized item DO/CHECK; remaining open issues await a user decision (plans/preparations/evidence preserved for a future authorized run); retrospective completed by exact reference {"path": ".pdca/collection-milestone-1.1.6/rv1/collection-retrospective-report.md", "sha256": "7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a"} (handoff {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"}); group-1 stopped incomplete not merged; accepted goals 2/12, execution-incomplete 1 (issue-500), group-stopped incomplete 9 (each reason: the group is stopped), target 12/12 unmet; no commit/push in ACT finalization; this status file kept as the closed record, must not be deleted

## Completeness

- accepted goals: 2/12 (issue-498, issue-499 done, accepted whole items)
- integrated-tree CHECK verdict: PASS for included work (issue-498/issue-499 at `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`; pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"}); distinct from completeness — full collection completion blocked (P03 unmet in the pinned report)
- incomplete items: 1 execution-incomplete (issue-500 terminal incomplete, terminal=execution, attempts=1 (n=1/3); reason mandatory proof unverified; no authorized continuation under r1; candidate preserved as patch, no commit, issue #500 open, no collection credit) + 9 group-stopped (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516; each `incomplete` with the exact reason "the group is stopped"; none executed)
- preserved results: issue-500 candidate patch `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` (24 files; #500 product/test/docs paths rolled back; git apply --check exit 0 on the clean tree)
- plan-terminal resolutions: 0
- execution failures: 1 (issue-500); group-stopped incomplete: 9 (listed above, not executed); target 12/12 unmet; no push; #459 excluded
- ACT outcome: partial (finalized; accepted 2/12 at `cb3034133a65505f856012df45fdd394587edaa0` and `249b4eeb5d3d1428cba94720fe9d94b01befbc4a`; execution-incomplete 1 issue-500 OPEN reason mandatory proof unverified; no authorized continuation under r1, patch preserved; group-stopped 9 OPEN not executed reason "the group is stopped"; integrated-tree PASS included work only; Decision A preserved; #459 excluded/untouched); preserved results: accepted commits, #500 candidate patch `.pdca/issue-500/rv1/issue-500-candidate.patch@sha256:7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`, item/collection statuses and evidence; no worktrees/branches (one group, current branch `1.1.6`); nothing deleted; no further authorized item DO/CHECK; remaining open issues await a user decision; status kept as closed record, must not be deleted

## Lessons learned

Retrospective completed — signal in the source report: "Retrospective analysis complete." The one final retrospective of this `pdca-collection` invocation (not per revision, item or checkpoint; no second retrospective invented): full original `pdca-check` retrospective report (session `ses_d9dbdbfd1ffemPaAlQnXwI2ex2`), pinned via `report_ref.py` and recorded here by exact reference (not retyped, not summarized): {"path": ".pdca/collection-milestone-1.1.6/rv1/collection-retrospective-report.md", "sha256": "7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a"} (canonical pin `.pdca/collection-milestone-1.1.6/rv1/report-7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a.md` materialized byte-identically at the named path, verify exit 0). Handoff that produced it: {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"} (parent-only scope/output override inline in the brief). The pinned report is the sole source for what worked, what did not, lessons/categories, evidence pointers, limits and uncertainty; no fallback analysis was performed by the driver or executor, and the retrospective creates no verdict, counter, attempt or new verification and does not reopen the frozen partial outcome.

## Changed files

- `.pdca/collection-milestone-1.1.6/rv1/entry-plan.md` — pinned entry PLAN (rv1)
- `.pdca/collection-milestone-1.1.6/rv1/gh/issue-<n>.json` (12 файлов) — точные ответы `gh issue view` для элементов входа
- `.pdca/status/collection-milestone-1.1.6.md` — эта запись коллекции, создана в этом цикле, untracked, без stage/commit
- `.pdca/scripts/status_lint.py` — побайтная копия канонического helper из установленного пакета pdca-collection
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-498/plan.md` — pinned item PLAN r1 for issue-498
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-499/plan.md` — pinned item PLAN r1 for issue-499
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md` — pinned item PLAN r1 for issue-500
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-501/plan.md` — pinned item PLAN r1 for issue-501
- `.pdca/status/issue-498-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-499-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-500-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-501-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-505/plan.md` — pinned item PLAN r1 for issue-505
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-506/plan.md` — pinned item PLAN r1 for issue-506
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-507/plan.md` — pinned item PLAN r1 for issue-507
- `.pdca/status/issue-505-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-506-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-507-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-504/plan.md` — pinned item PLAN r1 for issue-504
- `.pdca/status/issue-504-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-513/brief.md` — exact #513 body extracted from the persisted gh record (byte-verified against the issue-513 input fence in this file)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-514/plan.md` — pinned item PLAN r1 for issue-514 (campaign)
- `.pdca/collection-milestone-1.1.6/items/issue-514/preparation.md` — campaign charter r1 for issue-514 (preparation_ref)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-512/plan.md` — pinned item PLAN r1 for issue-512
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-516/plan.md` — pinned item PLAN r1 for issue-516
- `.pdca/status/issue-512-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/status/issue-516-1.md` — item cycle status created (PLAN persisted, DO not started)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-513/plan.md` — pinned item PLAN r1 for issue-513 (campaign)
- `.pdca/collection-milestone-1.1.6/items/issue-513/preparation.md` — campaign charter r1 for issue-513 (preparation_ref)
- `.pdca/collection-milestone-1.1.6/rv1/schedule-decision.md` — pinned post-barrier schedule decision (pdca-planner, CRLF-normalized)
- `.pdca/issue-498/rv1/check-report.md` — accepted CHECK report for issue-498 pinned via `report_ref.py` from pdca-check session `ses_d9e272083ffeVxtru4wDVu5WIq` (sha256 `5d74c0e1bb912ecbfb178cd7c0959ea7c2cd5e8b2bdc1076a7600b8048efcc65`; untracked, not staged)
- `.pdca/issue-498/rv1/retrospective-brief-01.md`, `.pdca/issue-498/rv1/check-2c8398af902d434ba2cc55fda3bd76197de2a01115f8520dc1ceb583e3c798e8.md` — ACT-retrospective brief and handoff for issue-498 packaged via `check_handoff.py retrospective` (untracked, not staged)
- `.pdca/status/issue-498-1.md` — modified in this dispatch (ACT start recorded; retrospective pending, ACT not finalized)
- `.pdca/issue-498/rv1/retrospective-report.md` — ACT retrospective report for issue-498 pinned via `report_ref.py` from pdca-check session `ses_d9e22420effeNSgfBMH9wCuc94` (sha256 `7c801e5a119ee507c20b9efa64113aced51ef0aaada92a081a8b970e62f7ba33`, verified exit 0; untracked, not staged)
- `.pdca/issue-498/rv1/act-commit-01.log`, `.pdca/issue-498/rv1/act-issue-close-01.log` — ACT commit and issue-closure evidence for issue-498 (untracked, not staged)
- `src/nextorm.core/DataContext/Sql/SqlBuilder.cs`, `tests/nextorm.sqlite.tests/Regression/Issue498ExceptBoundUntypedInTests.cs` — committed in ACT for issue-498 as local commit `cb3034133a65505f856012df45fdd394587edaa0` (only these two product files; `.pdca/**` not staged; no push)
- `.pdca/status/issue-498-1.md` — modified in the ACT finalization dispatch (ACT completed/accepted, retrospective by exact reference, commit hash and issue closure recorded)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this ACT finalization dispatch (issue-498 done, group-1 in-progress, next allowed step = DO issue-499)
- `.pdca/status/issue-499-1.md` — modified in the CHECK→DO re-gather dispatch for issue-499 (re-gather subsection in §DO result, first CHECK findings in §CHECK record, progress lines; counters N=1 r=1 n=1/3 unchanged)
- `.pdca/issue-499/rv1/rg-run.py`, `rg-build-01-sqlite-tests-probe.log`, `rg-probe-01-null-negation.log`, `rg-build-02-sqlite-tests-candidate.log`, `rg-green-01-sqlgen-class.log`, `rg-green-02-issue499-class.log`, `rg-build-03-integration-tests.log`, `rg-int-01-contains-ordinal.log`, `rg-int-02-startswith-ordinal.log`, `rg-int-03-endswith-ordinal.log`, `rg-int-04-contains-ordinalignorecase.log`, `rg-probe-null-sqlite-tests.cs.txt`, `rg-docs-observation.txt`, `rg-compat-comparison.txt`, `rg-provider-scope.txt`, `check-brief-02.md`, `check-15151ac48abaf77c30161a9f40ea375db304bb92f20653837255e5c36a02928d.md` — CHECK re-gather round-2 evidence and handoff for issue-499 (untracked, not staged); temporary probe test file created for the probe run and deleted, final tree equals the frozen candidate
- `.pdca/issue-499/rv1/check-report.md` — accepted CHECK report for issue-499 pinned via `report_ref.py` from pdca-check session `ses_d9dff94ecffeaqLsfPALFM0fRH` (canonical pin `report-d069425b3bab2b875ff562f8733da53e296a5290ba344b5638d14c8342720957.md` materialized byte-identically at this path; sha256 `d069425b3bab2b875ff562f8733da53e296a5290ba344b5638d14c8342720957`, verified exit 0; untracked, not staged)
- `.pdca/issue-499/rv1/retrospective-brief-01.md`, `.pdca/issue-499/rv1/check-d4b6840da9663f8a58b295a39d4197a988534838c132316ccec9a5d3245a43d6.md` — ACT-retrospective brief and handoff for issue-499 packaged via `check_handoff.py retrospective` (untracked, not staged)
- `.pdca/status/issue-499-1.md` — modified in this dispatch (ACT start recorded after accepted CHECK; retrospective pending, ACT not finalized)
- `.pdca/issue-499/rv1/retrospective-report.md` — ACT retrospective report for issue-499 pinned via `report_ref.py` from pdca-check session `ses_d9dfc9887ffenDWUbL4jZGLpXy` (canonical pin `report-4115d4f5f1c520abb8959537ece15452fa8c6289cb215e7fcd92f17730841f1d.md` materialized byte-identically at this path; sha256 `4115d4f5f1c520abb8959537ece15452fa8c6289cb215e7fcd92f17730841f1d`, verified exit 0; untracked, not staged)
- `.pdca/issue-499/rv1/act-commit-01.log`, `.pdca/issue-499/rv1/act-issue-close-01.log` — ACT commit and issue-closure evidence for issue-499 (untracked, not staged)
- accepted candidate files for issue-499 (13 recorded files, listed in the item row / item status §ACT record) — committed in ACT as local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` (only these product files; `.pdca/**` not staged; no push)
- `.pdca/status/issue-499-1.md` — modified in the ACT finalization dispatch (ACT completed/accepted, retrospective by exact reference, commit hash and issue closure recorded)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this ACT finalization dispatch (issue-499 done, group-1 in-progress, next allowed step = DO issue-500)
- `.pdca/status/issue-500-1.md` — modified in the DO dispatch for issue-500 (DO result, changed files, evidence, per-criterion status, Git state, progress; counters N=1 r=1 n=1/3 unchanged)
- `.pdca/issue-500/rv1/logs/*`, `.pdca/issue-500/rv1/check-brief-01.md`, `.pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md` — DO evidence and CHECK handoff for issue-500 (untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this DO dispatch (issue-500 DO candidate complete, group-1 in-progress, next allowed step = CHECK issue-500)
- `.pdca/status/issue-500-1.md`, `.pdca/status/collection-milestone-1.1.6.md` — modified in this dispatch only to record the third CHECK `not accepted` verdict for issue-500, the `unverified` D500-01/P02 gaps, the spent r1 re-gather allowance, and the pending mandatory expert review; no product files changed, nothing staged/committed/pushed
- `.pdca/issue-500/rv1/check-final-report.md` — final CHECK report for issue-500 pinned via `report_ref.py` from pdca-check session `ses_d9dd952a7ffehXvnihA0nLDTpc` (canonical pin `report-cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498.md` materialized byte-identically at this path; sha256 `cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498`, verified exit 0; untracked, not staged)
- `.pdca/issue-500/rv1/escalation-report.md` — mandatory expert review report for issue-500 pinned via `report_ref.py` from pdca-escalate session `ses_d9dd6e9b2ffeAwu3pEpBDIpFW8` (canonical pin `report-6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9.md` materialized byte-identically at this path; sha256 `6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9`, verified exit 0; untracked, not staged)
- `.pdca/issue-500/rv1/retrospective-brief-01.md`, `.pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md` — ACT-retrospective brief and handoff for issue-500 packaged via `check_handoff.py retrospective` (untracked, not staged)
- `.pdca/status/issue-500-1.md` — modified in this dispatch (ACT start recorded for terminal incomplete closure after expert disposition (b); retrospective pending, ACT not finalized)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this ACT-preparation dispatch (issue-500 stays in-progress, group-1 in-progress, next allowed step = pdca-check retrospective dispatch issue-500)
- `.pdca/issue-500/rv1/retrospective-report.md` — ACT retrospective report for issue-500 pinned via `report_ref.py` from pdca-check session `ses_d9dc956cdffeh3yaHC9KPWE6u4` (canonical pin `report-c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8.md` materialized byte-identically at this path; sha256 `c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8`, verified exit 0; untracked, not staged)
- `.pdca/issue-500/rv1/issue-500-candidate.patch` — preserved complete #500 candidate diff (21 tracked modifications + 3 new files, 24 files; sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`; untracked, not staged); #500 product/test/docs paths rolled back, git apply --check exit 0
- `.pdca/status/issue-500-1.md` — modified in this ACT finalization dispatch (ACT finalized terminal incomplete, retrospective by exact reference, patch/rollback recorded; counters N=1 r=1 n=1/3 unchanged)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this ACT finalization dispatch (issue-500 incomplete, group-1 incomplete, continuation suspended, next allowed step = collection planner schedule decision)
- `.pdca/collection-milestone-1.1.6/rv1/schedule-revision-decision.md` — planner continuation decision pinned via `report_ref.py` from pdca-planner session `ses_d9dc5e786ffeTB2YSZejM8QzFQ` (canonical pin `report-a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d.md` materialized byte-identically at this path; sha256 `a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d`, verified exit 0; untracked, not staged)
- `.pdca/collection-milestone-1.1.6/rv1/integration-check-brief-01.md`, `.pdca/collection-milestone-1.1.6/rv1/check-0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28.md` — collection integration CHECK brief and candidate-mode handoff packaged via `check_handoff.py` (complete `check.md` inline plus pdca-coder/pdca-dotnet sections; included work only; untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this dispatch (schedule-revision decision applied: group-1 stopped not merged, nine items pending to `incomplete` group-stopped not executed, completeness updated, next allowed step = collection integration CHECK then collection ACT; no product files changed)


- `.pdca/collection-milestone-1.1.6/rv1/integration-check-report.md` — collection integration CHECK report pinned via `report_ref.py` from pdca-check session `ses_d9dc1966cffeXRSK3E94Do8Twk` (canonical pin `.pdca/collection-milestone-1.1.6/rv1/report-0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4.md` materialized byte-identically at this path; sha256 `0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4`, verified exit 0; untracked, not staged)
- `.pdca/collection-milestone-1.1.6/rv1/retrospective-brief-01.md`, `.pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md` — collection-level ACT retrospective brief and handoff packaged via `check_handoff.py retrospective` (complete `check.md` + ACT retrospective contract inline, parent-only override verbatim in brief; untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this dispatch (collection ACT preparation: integration PASS recorded, completeness unchanged, Decision A preserved, next allowed step = collection retrospective dispatch then ACT finalization; no product files changed)
- `.pdca/collection-milestone-1.1.6/rv1/report-7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a.md` — canonical pin of the collection retrospective report via `report_ref.py` from pdca-check session `ses_d9dbdbfd1ffemPaAlQnXwI2ex2` (sha256 `7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a`; untracked, not staged)
- `.pdca/collection-milestone-1.1.6/rv1/collection-retrospective-report.md` — collection retrospective report materialized byte-identically from the canonical pin at the named path (sha256 `7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a`, verified exit 0; untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6.md` — modified in this ACT finalization dispatch (ACT finalized partial, retrospective by exact reference, Current state / Phase decisions / General verification / Completeness / Git state / progress updated; no product files changed, nothing staged/committed/pushed)

## Git state

- status path: `.pdca/status/collection-milestone-1.1.6.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: branch `1.1.6` at `148b0430db1742c8281915aff608e0f1f5536f1b`, clean tree before this dispatch writes
- в этом диспетче: без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче item PLANs issue-498–issue-501: item status files and plan pins created above, untracked, not staged, pending commit; без commit, без push; продуктовые файлы не изменялись
- в диспетче item PLANs issue-505–issue-507: item status files and plan pins created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче item PLAN issue-504: item status file and plan pin created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче подготовки issue-513/issue-514: brief, plan pin and preparation created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче item PLANs issue-512, issue-516: item status files and plan pins created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче подготовки кампании issue-513: plan pin and preparation created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись; runtime status file .pdca/status/issue-513-1.md not created
- в диспетче scheduling decision: schedule-decision pin created above, untracked, not staged, pending commit; без staging, без commit, без push; продуктовые файлы не изменялись
- в диспетче ACT preparation issue-498: accepted CHECK pin, retrospective brief/handoff and item ACT-start record created above, untracked, not staged, pending commit; без staging, без commit, без push, без закрытия issue; продуктовые файлы не изменялись (candidate sha256 re-verified unchanged); ACT not finalized, item stays in-progress
- в диспетче ACT finalization issue-498: retrospective pin pinned (untracked, not staged); local commit `cb3034133a65505f856012df45fdd394587edaa0` on branch `1.1.6` with only `src/nextorm.core/DataContext/Sql/SqlBuilder.cs` + `tests/nextorm.sqlite.tests/Regression/Issue498ExceptBoundUntypedInTests.cs` (`git diff --cached` empty before add and after commit; candidate sha256 re-verified unchanged before commit); issue #498 closed after the commit (https://github.com/AlexeyShirshov/nextorm/issues/498, verified CLOSED 2026-12-10T21:33:38Z); без push, без staging `.pdca/**`; #459 untouched; collection/item status files remain untracked, not staged; group-1 in-progress, next allowed step = DO issue-499
- в диспетче CHECK→DO re-gather issue-499: кандидат побайтово тот же (sha256-набор перепроверен в начале и в конце); временный probe-файл создан, прогнан и удалён (исходник под корнем свидетельств), candidate-only rebuild выполнен; без staging, без commit, без push; продуктовые файлы этим раундом не изменялись; #459 untouched
- в диспетче ACT preparation issue-499: accepted CHECK pin, retrospective brief/handoff and item ACT-start record created above, untracked, not staged, pending commit; без staging, без commit, без push, без закрытия issue; продуктовые файлы не изменялись (candidate unchanged at HEAD `cb3034133a65505f856012df45fdd394587edaa0` + 13 recorded files); ACT not finalized, item stays in-progress; #459 untouched
- в диспетче ACT finalization issue-499: retrospective pin pinned (untracked, not staged); candidate sha256 re-verified unchanged before commit (all 13 recorded files OK; Notice: brief counted 12, recorded list is 13, used verbatim); local commit `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` on branch `1.1.6` with only the 13 recorded candidate files (`git diff --cached` empty before add and after commit); issue #499 closed after the commit (https://github.com/AlexeyShirshov/nextorm/issues/499, verified CLOSED 2026-12-10T22:13:16Z); без push, без staging `.pdca/**`; #459 untouched; collection/item status files remain untracked, not staged; group-1 in-progress, next allowed step = DO issue-500
- в диспетче DO issue-500: кандидат HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted (21 modified + 3 new files, nothing staged; `git diff --cached` empty); без staging, без commit, без push; #459 untouched; collection/item status files remain untracked, not staged; group-1 in-progress, next allowed step = CHECK issue-500
- в диспетче записи impasse issue-500: только записи статусов (третий CHECK not accepted, D500-01/P02 unverified, эскалация pending); кандидат без изменений HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted (21 modified + 3 new); без staging, без commit, без push, без закрытия issue; #459 untouched; group-1 in-progress, 10 items pending incl. issue-500
- в диспетче ACT preparation issue-500 (terminal incomplete closure): final CHECK pin, escalation pin, retrospective brief/handoff and item ACT-start record created above, untracked, not staged, pending commit; без staging, без commit, без push, без закрытия issue, без patch/rollback; продуктовые файлы не изменялись (candidate preserved at HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted (21 modified + 3 new)); ACT not finalized (incomplete pending retrospective), item stays in-progress, #500 open, no collection credit; #459 untouched; group-1 in-progress, 10 items pending incl. issue-500
- в диспетче ACT finalization issue-500: retrospective pin and candidate patch created above, untracked, not staged, pending commit; patch sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` (intent-to-add entries removed, `git diff --cached` empty); only #500 product/test/docs paths rolled back (21 tracked paths checked out, 3 new files removed); `git status --porcelain` shows no #500 product/test/docs change and `git apply --check` exit 0; без staging, без commit, без push, без закрытия issue; HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged; ACT finalized terminal `incomplete`, #500 open, no collection credit; group-1 incomplete, continuation suspended pending an explicit collection schedule decision (pdca-planner) per §Stale plan and schedule revision; #459 untouched
- в диспетче schedule-revision decision + integration CHECK handoff: decision pin, integration brief/handoff and collection status edits created above, untracked, not staged, pending commit; без staging, без commit, без push, без изменений issue; HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged, #500 patch not applied, tree clean apart from `.pdca/**`; group-1 stopped incomplete not merged, next allowed step = collection integration CHECK then collection ACT; #459 untouched


- в диспетче collection ACT preparation: integration CHECK pin, retrospective brief/handoff and collection status edits created above, untracked, not staged, pending commit; без staging, без commit, без push, без изменений продуктовых файлов; HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged; integrated-tree PASS, completeness partial 2/12, ACT pending retrospective not finalized; #459 untouched
- в диспетче collection ACT finalization (partial): retrospective pin and collection status edits created above, untracked, not staged, pending commit; без staging, без commit, без push, без изменений продуктовых файлов; продуктовые коммиты существуют как записано выше (`cb3034133a65505f856012df45fdd394587edaa0` issue-498, `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` issue-499), HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` on branch `1.1.6` unchanged, tree clean apart from untracked `.pdca/**`; `.pdca/status/**` records untracked and unstaged: `.pdca/status/collection-milestone-1.1.6.md`, `.pdca/status/issue-498-1.md`, `.pdca/status/issue-499-1.md`, `.pdca/status/issue-500-1.md`, `.pdca/status/issue-501-1.md`, `.pdca/status/issue-504-1.md`, `.pdca/status/issue-505-1.md`, `.pdca/status/issue-506-1.md`, `.pdca/status/issue-507-1.md`, `.pdca/status/issue-512-1.md`, `.pdca/status/issue-516-1.md`; no worktrees/branches (one group, current branch); nothing deleted; ACT finalized partial, no further authorized item DO/CHECK, remaining open issues await a user decision; #459 excluded/untouched; status kept as closed record, must not be deleted


## Progress log

2026-12-10T19:12:11Z | PLAN | revision rv1 | attempt — | collection status created; entry PLAN pinned; 12 input items recorded verbatim from gh (all OPEN) | {"path": ".pdca/collection-milestone-1.1.6/rv1/entry-plan.md", "sha256": "284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728"}
2026-12-10T19:16:05Z | PLAN | revision rv1 | attempt — | item PLANs issue-498, issue-499, issue-500, issue-501 persisted; plan_state=ready (4/12); PLAN→DO boundary per item, DO not started; ALL-barrier still pending (8 pending) | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-498/plan.md", "sha256": "ed33925fdd51f20b63fd63ae2648349ce13691ff547bede69a8c193f858eddd3"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-499/plan.md", "sha256": "9f0cd55d2ada3e9de1046b70f7f4c0b9016deb0f3dc571936ea3f5481baf2ee1"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md", "sha256": "1de10c6312c2a8f92998a723ab35e47d5f00fd914a542fff3fe5e8afdca6d9fe"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-501/plan.md", "sha256": "f5dfc867c32eecc25b60fcc4baaa997b4fdae0263934bb41963b3cdd0749699e"}
2026-12-10T19:19:20Z | PLAN | revision rv1 | attempt — | item PLANs issue-505, issue-506, issue-507 persisted; plan_state=ready (7/12); PLAN→DO boundary per item, DO not started; ALL-barrier still pending (5 pending: 504, 512, 513, 514, 516) | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-505/plan.md", "sha256": "95c5b54e3332240c6594aaca90d76945828ff33a8015d1e2907d67be33d2f238"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-506/plan.md", "sha256": "b5ed86deb4376dd291582dbfbf244600046e02190e8d43a03f9613ee49f1b28e"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-507/plan.md", "sha256": "ed18c2589f54811f0ac034699ac03821443713996b6c3291275631eb338f67b5"}
2026-12-10T19:21:05Z | PLAN | revision rv1 | attempt — | item PLAN issue-504 persisted; plan_state=ready (8/12); PLAN→DO boundary, DO not started; ALL-barrier still pending (4 pending: 512, 513, 514, 516) | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-504/plan.md", "sha256": "72dc63435019478fc1166bcd8b3fa3647072635b4b887bd4184d304c3328fe58"}
2026-12-10T19:25:58Z | PLAN | revision rv1 | attempt — | item issue-514 campaign preparation persisted (form incremental, preparation_state=ready, preparation_ref .pdca/collection-milestone-1.1.6/items/issue-514/preparation.md@r1); item issue-513 brief file extracted and byte-verified against the input fence; ALL-barrier still pending (3 pending: 512, 513, 516) | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-514/plan.md", "sha256": "1935560f2b8e1e1888200c9771e82d50614ec549191d2cdf44fbd955a2197c5e"}
2026-12-10T19:25:58Z | PLAN | revision rv1 | attempt — | Notice: pdca-planner dispatch for issue-513 was rejected by the provider content filter (invalid_prompt) with the inline brief; re-dispatch will use the exact brief file reference; no plan or task content changed. | .pdca/collection-milestone-1.1.6/rv1/items/issue-513/brief.md
2026-12-10T19:27:37Z | PLAN | revision rv1 | attempt — | item PLANs issue-512, issue-516 persisted; plan_state=ready (10/12 cycle PLANs + issue-514 campaign prepared); PLAN→DO boundary per item, DO not started; ALL-barrier still pending (1 pending: 513) | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-512/plan.md", "sha256": "2dcb78746e05462612120589fd082c065efea732d2dba461cd05c8acb27a55bd"} {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-516/plan.md", "sha256": "f4e463e256977a8b79aeaf3182f177d5911ea966cd83a170a112cdf20c134ebc"}
2026-12-10T19:35:27Z | PLAN | revision rv1 | attempt — | item issue-513 campaign preparation persisted (form incremental, preparation_state=ready, preparation_ref .pdca/collection-milestone-1.1.6/items/issue-513/preparation.md@r1); ALL-barrier met (12/12: 10 cycle PLANs ready + issue-513/issue-514 campaigns prepared); DO not started, clustering/scheduling still pending | {"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-513/plan.md", "sha256": "a16d2a5a965ff69e34c104f711877bed57ae2994624ec0e7c8fb8b2f86fc9423"}
2026-12-10T19:39:55Z | PLAN | revision rv1 | attempt — | schedule recorded: one sequential group-1, no hard DAG edges, order is deterministic tie-breaker not dependency chain; ALL-barrier met (12/12); next allowed step = DO issue-498 (group-1 first item) | {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-decision.md", "sha256": "f6dadb6bdc3f5efaf16a52568f8901361f4a56d0023f069a9645d5f9cf94f03c"}
2026-12-10T19:41:15Z | DO | revision rv1 | attempt n=1/3 | DO started for issue-498 (group-1 first item); item status in-progress | .pdca/status/issue-498-1.md .pdca/issue-498/rv1/
2026-12-10T20:16:16Z | DO | revision rv1 | attempt n=1/3 | DO candidate complete for issue-498 (red exit 1 → green 6/6 + 14/14 exit 0; live SQLite; perf acceptance recorded); CHECK handoff packaged, awaiting CHECK; no verdict issued in DO | {"path": ".pdca/issue-498/rv1/check-37cddf13d025a6cc5e65dcc4796bb9703cf8ff1b1175d17f9b42ea32fdb6466f.md", "sha256": "37cddf13d025a6cc5e65dcc4796bb9703cf8ff1b1175d17f9b42ea32fdb6466f"}
2026-12-10T21:25:03Z | DO | revision rv1 | attempt n=1/3 | CHECK→DO evidence re-gather round 2 complete for issue-498 (same frozen candidate, counters unchanged): SQLite identity matrix 13/13 exit 0; live PG/SS/MySQL/MariaDB typed 4/4 each + ClickHouse untyped 4/4 exit 0 (PG/SS untyped failures baseline-attributed pre-existing); compatibility comparison recorded; round-2 CHECK handoff packaged, awaiting CHECK re-dispatch; no verdict issued in DO | {"path": ".pdca/issue-498/rv1/check-e5bcb73b832ddf72895e0ef6fe20c435de36c2e63867a6abe49d49d2b0b957b5.md", "sha256": "e5bcb73b832ddf72895e0ef6fe20c435de36c2e63867a6abe49d49d2b0b957b5"} .pdca/status/issue-498-1.md
2026-12-10T21:29:57Z | ACT | revision rv1 | attempt n=1/3 | ACT preparation for issue-498 after accepted whole-item CHECK (PASS, counters N=1 r=1 n=1/3 unchanged): CHECK report pinned {"path": ".pdca/issue-498/rv1/check-report.md", "sha256": "5d74c0e1bb912ecbfb178cd7c0959ea7c2cd5e8b2bdc1076a7600b8048efcc65"}; retrospective handoff packaged {"path": ".pdca/issue-498/rv1/check-2c8398af902d434ba2cc55fda3bd76197de2a01115f8520dc1ceb583e3c798e8.md", "sha256": "2c8398af902d434ba2cc55fda3bd76197de2a01115f8520dc1ceb583e3c798e8"}; item stays in-progress, ACT not finalized, no staging/commit/push/issue closure | .pdca/status/issue-498-1.md .pdca/issue-498/rv1/retrospective-brief-01.md
2026-12-10T21:35:21Z | ACT | revision rv1 | attempt n=1/3 | ACT finalized for issue-498: retrospective pinned {"path": ".pdca/issue-498/rv1/retrospective-report.md", "sha256": "7c801e5a119ee507c20b9efa64113aced51ef0aaada92a081a8b970e62f7ba33"} (verify exit 0); local commit cb3034133a65505f856012df45fdd394587edaa0 (only the two accepted candidate files, no push); issue #498 closed (verified CLOSED 2026-12-10T21:33:38Z, https://github.com/AlexeyShirshov/nextorm/issues/498); item issue-498 done, group-1 in-progress (11 items pending), accepted goals 1/12; next allowed step = DO issue-499 | .pdca/status/issue-498-1.md .pdca/issue-498/rv1/act-commit-01.log .pdca/issue-498/rv1/act-issue-close-01.log
2026-12-10T21:37:52Z | DO | revision rv1 | attempt n=1/3 | DO started for issue-499 (group-1 second item); item status in-progress | .pdca/status/issue-499-1.md .pdca/issue-499/rv1/
2026-12-10T21:59:15Z | DO | revision rv1 | attempt n=1/3 | DO candidate complete for issue-499 (same attempt n=1/3, candidate sha256 re-verified unchanged; red exit 2 → green 59/59 exit 0; live SQLite integration 4/4 exit 0; perf acceptance exit 0); CHECK handoff packaged, awaiting independent CHECK; no verdict issued in DO | {"path": ".pdca/issue-499/rv1/check-44bf5594023876bdbb151b7daee1fc96954f07cc177e5b6c125a8a1287801f48.md", "sha256": "44bf5594023876bdbb151b7daee1fc96954f07cc177e5b6c125a8a1287801f48"}
2026-12-10T22:07:50Z | DO | revision rv1 | attempt n=1/3 | CHECK→DO evidence re-gather complete for issue-499 (same frozen candidate, counters unchanged N=1 r=1 n=1/3): NULL-negation probe 2/2 named exit 0; candidate SQL-generation 51/51 and Issue499 live facts 8/8 named exit 0 (original 59 with native IDs); live SQLite integration 4 methods named exit 0 each Skipped 0; docs observation, compatibility comparison and provider-scope conclusion recorded in place; round-2 CHECK handoff packaged, awaiting CHECK re-dispatch; no verdict issued in DO | {"path": ".pdca/issue-499/rv1/check-15151ac48abaf77c30161a9f40ea375db304bb92f20653837255e5c36a02928d.md", "sha256": "15151ac48abaf77c30161a9f40ea375db304bb92f20653837255e5c36a02928d"} .pdca/status/issue-499-1.md
2026-12-10T22:10:59Z | ACT | revision rv1 | attempt n=1/3 | ACT preparation for issue-499 after accepted whole-item CHECK (PASS, counters N=1 r=1 n=1/3 unchanged): CHECK report pinned {"path": ".pdca/issue-499/rv1/check-report.md", "sha256": "d069425b3bab2b875ff562f8733da53e296a5290ba344b5638d14c8342720957"}; retrospective handoff packaged {"path": ".pdca/issue-499/rv1/check-d4b6840da9663f8a58b295a39d4197a988534838c132316ccec9a5d3245a43d6.md", "sha256": "d4b6840da9663f8a58b295a39d4197a988534838c132316ccec9a5d3245a43d6"}; item stays in-progress, ACT not finalized, no staging/commit/push/issue closure | .pdca/status/issue-499-1.md .pdca/issue-499/rv1/retrospective-brief-01.md
2026-12-10T22:13:59Z | ACT | revision rv1 | attempt n=1/3 | ACT finalized for issue-499: retrospective pinned {"path": ".pdca/issue-499/rv1/retrospective-report.md", "sha256": "4115d4f5f1c520abb8959537ece15452fa8c6289cb215e7fcd92f17730841f1d"} (verify exit 0); local commit 249b4eeb5d3d1428cba94720fe9d94b01befbc4a (only the 13 recorded accepted candidate files, no push); issue #499 closed (verified CLOSED 2026-12-10T22:13:16Z, https://github.com/AlexeyShirshov/nextorm/issues/499); item issue-499 done, group-1 in-progress (10 items pending), accepted goals 2/12; next allowed step = DO issue-500 | .pdca/status/issue-499-1.md .pdca/issue-499/rv1/act-commit-01.log .pdca/issue-499/rv1/act-issue-close-01.log
2026-12-10T22:16:26Z | DO | revision rv1 | attempt n=1/3 | DO started for issue-500 (group-1 third item); item status in-progress | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/
2026-12-10T22:42:17Z | DO | revision rv1 | attempt n=1/3 | DO candidate complete for issue-500 (resumed same assignment after two host transport failures, counters unchanged; prior candidate/logs reconciled and reused; final frozen runs: core build EXIT=0 0/0, sqlite Issue500+PlanKey 31/31 EXIT=0, core Issue500 8/8 EXIT=0; live SQLite NOCASE covered); CHECK handoff packaged, awaiting independent CHECK; no verdict issued in DO | {"path": ".pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md", "sha256": "1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0"}
2026-12-10T22:53:55Z | CHECK | revision rv1 | attempt n=1/3 | CHECK impasse recorded for issue-500: third CHECK not accepted (round 3, r=1, N=1, n=1/3 unchanged); D500-01 and P02 unverified; r1 evidence re-gather allowance spent, no second gather permitted; no implementation defect, no criteria/contract defect, no diagnosed resource failure; no PASS, no commit, no issue closure; item stays in-progress, group-1 unchanged (10 items pending incl. issue-500); mandatory pdca-escalate expert review pending (driver has dispatched it) before any fourth CHECK/attempt; next allowed step = expert review decision (issue-500) | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md .pdca/issue-500/rv1/check-611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96.md .pdca/issue-500/rv1/regather/regather-01.md .pdca/issue-500/rv1/regather/probe-outer-sql.txt
2026-12-10T23:07:40Z | ACT | revision rv1 | attempt n=1/3 | ACT preparation for issue-500 terminal incomplete closure after mandatory expert review disposition (b) (counters N=1 r=1 n=1/3 unchanged): final CHECK pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}; escalation pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"} — reason: mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility), candidate preserved, #500 open, no collection credit; retrospective handoff packaged {"path": ".pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md", "sha256": "54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153"}; ACT started, incomplete pending retrospective, ACT not finalized, item stays in-progress, no patch/rollback/staging/commit/push/issue closure in this step; next allowed step = pdca-check retrospective dispatch issue-500 | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/retrospective-brief-01.md
2026-12-10T23:10:13Z | ACT | revision rv1 | attempt n=1/3 | ACT finalized for issue-500 terminal incomplete (counters N=1 r=1 n=1/3 unchanged, attempts=1): reason mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility); final CHECK pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}; escalation pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"}; retrospective pinned {"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"} (verify exit 0); candidate preserved as patch {"path": ".pdca/issue-500/rv1/issue-500-candidate.patch", "sha256": "7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92"} (24 files, intent-to-add removed), #500 product/test/docs paths rolled back, git status clean of #500 product changes, git apply --check exit 0; no staging/commit/push/issue closure, #500 open, no collection credit; item issue-500 incomplete (terminal=execution, attempts=1), group-1 incomplete stopped by issue-500 (not merged, one group, no merge applies), remaining 9 items pending not executed; continuation suspended pending an explicit collection schedule decision (pdca-planner) per §Stale plan and schedule revision; accepted goals 2/12, incomplete 1; next allowed step = collection planner schedule decision (issue-500 incomplete; remaining 9 items) | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/retrospective-report.md .pdca/issue-500/rv1/issue-500-candidate.patch
2026-12-10T23:15:59Z | PLAN | revision rv1 | attempt — | schedule-revision decision applied (Decision A, stop stands): group-1 stopped not merged, approved membership/order/revision bindings preserved, no successor schedule; issue-498 done at cb3034133a65505f856012df45fdd394587edaa0 and issue-499 done at 249b4eeb5d3d1428cba94720fe9d94b01befbc4a unchanged; issue-500 OPEN terminal incomplete (reason mandatory proof unverified; no authorized continuation under r1; N=1 r=1 n=1/3; patch preserved, no collection credit); nine items (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516) pending to incomplete group-stopped, each exact reason "the group is stopped", all nine not executed; no further item DO/CHECK authorized for the stopped group; completeness 2/12 accepted, 1 execution-incomplete, 9 group-stopped, target 12/12 unmet, #459 excluded, no push; collection integration CHECK handoff packaged (candidate mode, included work only), awaiting CHECK; next allowed step = collection integration CHECK then collection ACT | {"path": ".pdca/collection-milestone-1.1.6/rv1/schedule-revision-decision.md", "sha256": "a98528bebebe65f607c71fdec1bc1b650ba3d87d3ab39b0e8c6a1011d761a21d"} {"path": ".pdca/collection-milestone-1.1.6/rv1/check-0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28.md", "sha256": "0bff2b0adb57aa424b1fefcdc15524de631ef58bfa28fa32aa15888c42eefd28"}
2026-12-10T23:20:18Z | ACT | revision rv1 | attempt — | collection ACT preparation (partial outcome): integration CHECK PASS for included work pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"} (verify exit 0); completeness unchanged accepted 2/12, execution-incomplete 1, group-stopped 9, 12/12 unmet; Decision A preserved, no further item acceptance; retrospective handoff packaged {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"}; ACT started outcome pending retrospective, ACT not finalized, no staging/commit/push/product change; next allowed step = pdca-check retrospective dispatch (collection-level) then collection ACT finalization | {"path": ".pdca/collection-milestone-1.1.6/rv1/integration-check-report.md", "sha256": "0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4"} {"path": ".pdca/collection-milestone-1.1.6/rv1/check-66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e.md", "sha256": "66bb96192883061f759a9ab64295f6a1aac066be100dbd8e1d8456c3b2cc944e"} .pdca/status/collection-milestone-1.1.6.md
2026-12-10T23:23:25Z | ACT | revision rv1 | attempt — | collection ACT finalized partial: retrospective pinned {"path": ".pdca/collection-milestone-1.1.6/rv1/collection-retrospective-report.md", "sha256": "7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a"} (canonical pin report-7d46a99082c89b03225d6c87085430fb6b5767be4f9723de8ae790c47feaf93a.md materialized byte-identically, verify exit 0; one final collection retrospective, session ses_d9dbdbfd1ffemPaAlQnXwI2ex2); accepted 2/12 (issue-498 cb3034133a65505f856012df45fdd394587edaa0, issue-499 249b4eeb5d3d1428cba94720fe9d94b01befbc4a), execution-incomplete 1 (issue-500 OPEN, mandatory proof unverified; no authorized continuation under r1, patch 7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92 preserved), group-stopped 9 (issue-501, issue-504, issue-505, issue-506, issue-507, issue-512, issue-513, issue-514, issue-516 OPEN not executed, reason the group is stopped), integrated-tree PASS included work only (0c4dbc42467d64e36d78f36d95d50b466ba84f52982dfca84a31adf1923d47a4), 12/12 unmet, Decision A preserved, #459 excluded/untouched; no worktrees/branches, nothing deleted, no staging/commit/push/product change; no further authorized item DO/CHECK, remaining open issues await a user decision, status kept as closed record | .pdca/status/collection-milestone-1.1.6.md .pdca/collection-milestone-1.1.6/rv1/collection-retrospective-report.md
