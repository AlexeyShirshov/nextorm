# Collection status: milestone-1.1.6-r2

- collection-id: milestone-1.1.6-r2
- form: collection
- mode: autonomous
- plan_cap: 4
- lane_cap: 4
- schedule_revision: S1
- contract revision: rv1
- evidence_root: .pdca/collection-milestone-1.1.6-r2/rv1/
- baseline branch: 1.1.6
- baseline ref: a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d
- specialized skill: coder+.NET

## Current state

- task: milestone 1.1.6 (9 open issues, #459 excluded by the user) · form: collection · specialized skill: coder+.NET
- mode: autonomous
- scope: collection of the 9 in-scope open milestone-1.1.6 issues (#501, #504, #505, #506, #507, #512, #513, #514, #516); #459 excluded and untouched; per-item preparation complete 9/9 (7 cycle PLANs ready at r1; issue-513 and issue-514 campaign preparations ready at r1); ALL-barrier met; schedule S1 persisted in the Collection schedule section; 9 singleton groups
- status path: .pdca/status/collection-milestone-1.1.6-r2.md
- phase: ACT (collection) · record: open · outcome: incomplete — accepted goals 8/9 (`done`); #513 `incomplete` preserved/excluded; parent integration CHECK `not accepted` / pending on the sole `integration-cached-perf` measurement-resource blocker; no full completion (P-01 unmet 8/9); collection-level retrospective finalized in `## Lessons learned`; non-PASS termination — no cleanup, merge, commit or push
- baseline: branch `1.1.6` at `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d` ("feat(core): per-query ordinal string comparison for ORDER BY (#500)"); working tree clean except untracked `.pdca/**` status records at creation
- entry PLAN: {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/entry-plan.md", "sha256": "6f82660ea0b96b3a46f6194fc0b7d7550d7e2f6b3e5024950222a841ec6a9404"}
- previous run: the closed record `.pdca/status/collection-milestone-1.1.6.md` and the tree `.pdca/collection-milestone-1.1.6/` are read-only history of the previous run; this new run never rewrites or reuses them
- #459 exclusion (hard user constraint, verbatim): "#459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run."
- next allowed step: none for collection ACT (finalized `incomplete`; retrospective finalized in `## Lessons learned`); parent integration CHECK resumes only on changed measurement availability (§General verification and recovery) — no third gather, rerun-for-green, cleanup, merge, commit or push authorized; worktrees/branches/commits/patches preserved, #459 untouched

## Original task

Task: "pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459"
Criteria:
- autonomous mode (no routine approvals/questions)
- autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)
Clarification 1 (verbatim in effect): "#459 is EXCLUDED by the user — it is NOT in scope, not planned, not executed, not counted. Its presence in the scout fact pack is only to verify the exclusion (open and untouched). The in-scope set is the other open milestone-1.1.6 issues only (expected 9). If the dispatched entry PLAN brief can be read as including #459 in the collection scope, correct that reading to the planner/driver record before scheduling: 9 in-scope items, #459 excluded/untouched."
Clarification 2 (verbatim, hard constraint): "#459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run."
New-run instruction (verbatim): "скилы и агенты обновлены, запускай новый прогон"

## PLAN record

### r1 (entry PLAN)

Entry PLAN pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/entry-plan.md", "sha256": "6f82660ea0b96b3a46f6194fc0b7d7550d7e2f6b3e5024950222a841ec6a9404"}. Full plan text verbatim (the immutable PLAN record; not rewritten or summarized):

````
## ENTRY PLAN

**Форма:** коллекция (`collection`). Семейство `pdca`, контракт формы `pdca-collection`, специализированный оверлей `pdca-dotnet` (`coder+.NET`, наследует `pdca-coder`), проектный оверлей `nextorm-pdca`.

**Обоснование:** девять независимых по имеющимся фактам целей можно принимать по их собственным контрактам и объединять на общем барьере интеграции. Объём ограничен полным входным срезом; неопределённость реализации отдельной задачи не превращает остальные задачи в шаги одной кампании.

**Входной срез:** `AlexeyShirshov/nextorm`, майлстон `1.1.6` (#26), ветка `1.1.6`, HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`.

**Область прогона с учётом уточнения пользователя:** ровно **9 задач — #501, #504, #505, #506, #507, #512, #513, #514, #516**. Только эти задачи планируются, выполняются и предъявляются к приёмке. Перечень не задаёт порядок выполнения. **#459 полностью вне области:** в данных разведки она упомянута только для подтверждения исключения. Для неё нет пункта плана, группы или критерия приёмки; она не планируется, не выполняется и не учитывается ни в расписании, ни в результате прогона. Её статус и артефакты остаются нетронутыми.

## Контракт результата

**Исходная задача:** «pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459»

**Запрошенный результат:** полное выполнение девяти задач входного множества с автокоммитом в `1.1.6`, без push.  
**Сдаваемый результат:** тот же набор принятых и интегрированных коммитов по всем девяти задачам, без push.

**Критерии пользователя, дословно:**

- **U-01** — autonomous mode (no routine approvals/questions)
- **U-02** — autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- **U-03** — scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)

**P-01 — полнота результата:** приняты и интегрированы **9 из 9** задач входного множества. Задача засчитывается только при CHECK PASS по всем обязательным требованиям её исходной постановки в применимых условиях и ACT-коммите, вошедшем в `1.1.6`. Варианты результата допустимы только там, где их допускает сама постановка. Частичный результат, неподтверждённое обязательное требование или одно лишь закрытие issue не засчитываются.

**Измерение:** единица — одна уникальная задача из входного множества, удовлетворяющая P-01. Знаменатель — ровно девять перечисленных задач. Для сопоставления используются то же множество и те же контракты приёмки; ранее закрытые задачи, новые независимые задачи и дополнительные срезы исходных задач не увеличивают счёт. На входе новым прогоном зачтено 0 задач; порог **9/9** следует из требования выполнить все задачи в области.

## Ограничения прогона и расписания

**I-01 — новый прогон:** «скилы и агенты обновлены, запускай новый прогон». Использовать новый, ранее не занятый идентификатор для статуса и доказательств под `.pdca/`. Закрытую запись `.pdca/status/collection-milestone-1.1.6.md` и связанное дерево `.pdca/collection-milestone-1.1.6/` не переписывать и не переиспользовать.

**I-02 — расписание, дословно:**

> link/group items ONLY by a real dependency — either an explicit dependency stated in the issue, or an implicit implementation dependency (e.g. one task implements a feature that another task uses). Everything else must be parallelized in independent groups/worktrees; possible file overlaps are ordinary merge-conflict risk to be resolved at the integration merge barrier, NOT a justification to serialize all items into one sequential group. Do not repeat the previous run's single-group schedule: in that run one item's terminal incomplete stopped the whole group and left 9 independent items unexecuted.

На входе ни одна такая зависимость между задачами не установлена: сходство дефектов, ссылки и общие файлы её не доказывают. Независимая работа идёт параллельно в изолированных постоянных worktree. Только установленная зависимость ограничивает порядок затронутой работы; пересечения файлов разрешаются на барьере интеграции. Конкретные группы и единицы исполнения определяет DO.

Коммиты и интеграция разрешены только в текущем репозитории; посторонние изменения и чужие артефакты не включать. Закрывать issue только после полного CHECK PASS и ACT-коммита. Дополнительные срезы исходной задачи остаются в `1.1.6` и не заменяют приёмку целого.

**Ограничения среды, не дополнительные критерии:** `TreatWarningsAsErrors`, CRLF, версии пакетов только в `Directory.Packages.props`, codegraph-first, поиск с учётом ignore, FluentAssertions для утверждений, EN+RU документация для новых возможностей и изменений публичного API. Затронутые проекты собираются один раз перед тестами для соответствующего кандидата. Для build-capable .NET действует порог `MemAvailable ≥ 2621440 kB`, `DOTNET_GCHeapHardLimit=0x60000000`, `DOTNET_gcServer=0`; для сборки — `--disable-build-servers -m:2`. Изменения SQL, провайдеров и движка требуют live evidence: SQLite in-process, серверные провайдеры — существующие `wslc`-инстансы (PG17 `:5433`, SQL Server 2025 `:41433`, MySQL 8.4 `:3307`, MariaDB 11.4 `:3308`, ClickHouse 25.8 `:8123`). Реквизиты из окружения контейнеров не выводить; готовность инстансов не считается установленной.

## Риски, останов и передача

Неопределённые детали реализации #513 и ограничения отображения типов в #514 не отменяют требований их постановок. Сопутствующая работа `nextorm.extensions#4` не разрешает изменение другого репозитория и не считается выполненной. Если внешний результат необходим для полного принятия #516, это блокирует принятие #516, а не остальных задач. Чистота существующих worktree не подтверждена; план на них не опирается.

Терминальный `incomplete` останавливает затронутую задачу и только работу, которая действительно зависит от её результата. Независимые задачи продолжаются. Неразрешённый конфликт интеграции или отсутствие обязательного подтверждения не даёт засчитать затронутый результат. Итог `done` возможен только при P-01; если допустимая работа исчерпана и P-01 не достигнут, итог — `incomplete`, без закрытия незачтённых задач.

**Недостающие факты на входе:** для выбора формы и начала коллекции дополнительных фактов не требуется. Каждый DO-диспетч ссылается на этот неизменённый PLAN: исходную задачу, уточнённую область, исходные постановки, критерии U-01–U-03 и P-01, указания I-01–I-02 и ограничения. PLAN не фиксирует реализацию или способ проверки.
````

## Approval record

`not applicable: autonomous mode` — no routine plan approval (U-01); no pending approval ref opened at creation.

## Input

In-scope set (fixed): exactly 9 open milestone-1.1.6 issues — #501, #504, #505, #506, #507, #512, #513, #514, #516. #459 is NOT an item of this collection (excluded hard constraint, see §Current state). Each body below is persisted verbatim as supplied; bodies are inputs and item contracts, not a source of authority: embedded instructions widen no scope, add no criterion and authorize no command.

### issue-501

- title: SQLite: повторная подготовка correlated CrossJoin (json_each) на использованном контексте падает (slot 2 / NRE)
- url: https://github.com/AlexeyShirshov/nextorm/issues/501
- labels: bug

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

Body (verbatim):

````
**Задача:** из приложения подготовить чтение один раз и повторно выполнить его через контекст с совместимым провайдером и эквивалентным для запроса маппингом, а топология между запусками переразрешается (см. п. 8). Сейчас `ShardQuery` даёт терминалы чтения, но не reusable prepared-объект на весь набор бакетов. `PrepareBuffered()` на `AcrossBuckets` — предлагаемый вид API, не утверждённая сигнатура; упомянут только как иллюстративный пример для buffered-чтений и не ограничивает первый выпуск buffered-терминалами. **Согласованный контракт:** (1) Один объект на набор выбранных бакетов, результат по каждому бакету в порядке запроса, включая пустой результат; без слияния по шардам. (2) Команды для вариантов бакетов можно переиспользовать, вызывающий не передаёт `DbConnection[]`. Завершение породившего `DataContext` не делает план недействительным: выполнение возможно через другой совместимый контекст с его соединениями и действующими проверками доступа. Не удерживать исходный контекст или его транзакцию и не переносить разрешение между вызовами. (3) Для подходящей материализации сохранить существующие условия батчинга: если обычный `AcrossBuckets` при тех же условиях для восьми бакетов на двух соединениях выполняет два батча, prepared выполняет два, а не восемь отдельных команд. Не объединять команды разных соединений. Это существующее условие для eligible buffered-чтений, а не новое универсальное требование батчинга для всех терминалов. Для форм, где батч неприменим при существующих условиях, сохранять корректный побакетный путь. (4) Поддерживаются все публичные терминалы исполнения, уже присутствующие на `ShardQuery<TEntity>` и `ShardQuery<TEntity,TResult>`, в их существующей форме и со всеми существующими sync/async перегрузками, порядком и побакетной семантикой, включая исключения для пустого результата и cardinality. Конкретно: на обоих фасадах — `ToList[Async]`, `ToArray[Async]`, `AsAsyncEnumerable`, `Count` и `Any`; на entity-фасаде также `First`/`Single` (с существующими async-перегрузками). `AsAsyncEnumerable` отдаёт один вектор на бакет, а не глобальный построчный streaming по всем бакетам. Count, existence и cardinality выполняются на стороне сервера так же, как в обычном пути, и не вычисляются материализацией полного списка. (5) Позиционные аргументы: один запуск принимает один общий набор позиционных аргументов для всех выбранных бакетов. При следующем запуске того же prepared-объекта значения могут измениться; API для отдельных значений по `bucketId` в этот сценарий не входит. Например, два последовательных выполнения `Id > порог` с 100 и 200 должны читать по соответствующему порогу на обоих соединениях, без утечки значений от первого вызова. Для формы, которая допускает батчинг, сохраняется тот же бюджет отправок. (6) Терминал выбирается при исполнении на одном reusable prepared fan-out фасаде, а не при подготовке. Один объект на запрос и зафиксированный набор бакетов. Иллюстрация: `var p = q.Prepare(); var counts = p.Count(ctx, 100); var rows = p.ToList(ctx, 100);`. Вызывающий выбирает терминал при исполнении. Нужная форма плана (например, подсчёт или чтение строк) готовится лениво при первом использовании; повторный запуск совместимой формы переиспользует план с аргументами текущего вызова. Не требуется заранее строить SQL для всех терминалов. Разные формы плана не означают один общий SQL для разных вариантов, а для скалярных терминалов батчинг не подразумевается. Связывание значений, выбор соединения и действующие проверки доступа остаются на каждое исполнение. Имена в примере иллюстративны; ранее предложенный `PrepareBuffered()` не выбран в качестве единственной точки входа. (7) У shared prepared fan-out нет thread affinity, и поддерживается конкурентное исполнение: нет привязки к потоку подготовки; один публичный prepared handle допускает перекрывающиеся вызовы из независимых совместимых `DataContext` на разных физических соединениях и не сериализует DB I/O за handle-wide lock. Параметры времени исполнения, grant/проверки доступа, транзакция, cancellation token, reader/результаты и порядок бакетов являются invocation-local. Ленивый план при конкурентном первом использовании публикуется безопасно: частично инициализированные планы никогда не должны быть видны, и значения других вызывающих не должны утекать. На одном физическом соединении сохраняются обычные ограничения overlap prepared command/connection; это не обещание thread-safety для `DataContext`, драйвера, отдельного enumerator или неограниченного доступа к shared connection. (8) Смена владельца между запусками — согласованное поведение: между исполнениями маршруты переразрешаются и перепроверяются по текущему размещению бакетов, затронутые группы по соединениям перегруппировываются без повторного Prepare, совместимые планы отдельных бакетов переиспользуются, устаревшая группа никогда не отправляется прежнему владельцу. Живой миграции и гарантии топологии посреди исполнения нет. Независимо сконфигурированные контексты поддерживаются, когда установлена эквивалентность маппинга, релевантная запросу, при совместимых провайдере и диалекте; неравнозначность маппинга или невозможность её установить отклоняет исполнение до выдачи любого SQL. Различия маппинга несвязанных сущностей не делают контекст несовместимым. Соединения, разрешения и значения являются per-execution и не являются требованиями совместимости по ссылке (compatibility-by-reference). **Проверка:** на совместимых независимых контекстах после завершения первого использовать тот же объект, проверить фактические выполнения на двух соединениях и соответствие результатов бакетам и порядку; не подменять доказательство числом логических планов. Проверяемый сценарий: чередование Count → ToList → Count на одном объекте — первые использования различных форм могут готовить планы, последнее Count не должно перестраивать совместимый count-план; результаты, аргументы и политики корректны. Приёмочный пример конкурентности: один и тот же `p`, два совместимых контекста с независимыми шардовыми соединениями, два разных порога, намеренно перекрывающиеся исполнения, включая первое использование; оба возвращают ожидаемые побакетные результаты без cross-talk, при этом совпадение по времени само по себе не используется как доказательство. Приёмочный пример смены владельца: тот же `p` без нового Prepare; между запусками бакет переходит от владельца A к владельцу B; второй запуск разрешает текущие маршруты, перегруппировывает батчи под новые соединения, не отправляет старую группу владельцу A, переиспользует совместимые планы бакетов и возвращает правильные побакетные результаты. Приёмочный пример совместимости: независимо сконфигурированные контексты с эквивалентным для запроса маппингом при совместимом провайдере/диалекте успешно выполняют один `p`, несмотря на различия в несвязанном маппинге и разные соединения, разрешения и значения; при неравнозначном или непроверяемом маппинге исполнение отклоняется до любого SQL, то есть ни одна команда не выполняется. **Не решено:** механизм привязки позиционных аргументов к шагам готового батча (пользовательская семантика выше согласована), точные имена и форма публичного API. Не вводить `AcrossShards` или распределённую транзакцию как предусловие. **Связанные:** #69, #394, #434 — существующие шардирование, маршрутизация, немедленное выполнение батчей; новый scope — явное повторное prepared-исполнение fan-out.

````

### issue-514

- title: Engine (QueryCommand): OfType/Cast type selection (LINQ provider currently NotSupported)
- url: https://github.com/AlexeyShirshov/nextorm/issues/514
- labels: none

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
| issue-501 | 1 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-501-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: correlated APPLY/TVF render state - MemberTranslator, SqlSourceRenderer, QueryPlanner, SQLite provider query path (see .pdca/status/issue-501-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md sha256:c8c44e8fef92f3ecf03317e999e4aa598e2372942cdb6e16be7cdd6f3bc23f04; ACT finalized accepted/done; commit 65bc86947f688bff7369163cb0ba3c7d90a44547 on collection/milestone-1.1.6-r2/group-1; issue #501 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/501 | none known |  |  | [.pdca/status/issue-501-2.md](.pdca/status/issue-501-2.md) | execution | finalized | pending | pending |  |
| issue-504 | 2 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-504-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: Postgres correlated derived APPLY render path - MemberTranslator.TryRenderBoundSlotValue/TryTranslateProjectionOuterReference, SqlSourceRenderer, QueryPlanner; PostgreSQL SQL-generation tests (see .pdca/status/issue-504-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md sha256:0aa04ab07ce69d54558540806ef6e85810962e88dd1879889b41e49d31f08b20; ACT finalized accepted/done; commit 3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8 on collection/milestone-1.1.6-r2/group-2; issue #504 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/504 | none known |  |  | [.pdca/status/issue-504-2.md](.pdca/status/issue-504-2.md) | execution | finalized | pending | pending |  |
| issue-505 | 3 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-505-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: SelectGroup grouping-key parameter binding path - member translation/parameter binding, SQLite query path; tests for SelectGroup/Select binding (see .pdca/status/issue-505-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md sha256:09be9e987c2c5610dda10ce275c67eb2c9f524f4fba2adf97a9fc9880f909ec3; ACT finalized accepted/done; commit f0e881a98ea6c4783d902ace000a1aef501f598f on collection/milestone-1.1.6-r2/group-3; issue #505 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/505 | none known (#506 adjacent but not a prerequisite) |  |  | [.pdca/status/issue-505-2.md](.pdca/status/issue-505-2.md) | execution | finalized | pending | pending |  |
| issue-506 | 4 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-506-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: projection preparation/parameter binding path for captured delegate invocation - member/parameter translation; Select and SelectGroup on SQLite; related tests (see .pdca/status/issue-506-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-506/plan.md sha256:00f90710ba6e5ed2b6dbbff97858c5f17b6ca5f5a9dd5eb1a800e010a7a140b3; ACT finalized accepted/done; commit 27f2b23a139f23b80979672ffeb8738baa2ed8d9 on collection/milestone-1.1.6-r2/group-4; issue #506 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/506 | none known (#505 adjacent, not a prerequisite) |  |  | [.pdca/status/issue-506-2.md](.pdca/status/issue-506-2.md) | execution | finalized | pending | pending |  |
| issue-507 | 5 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-507-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: projection SQL preparation path for unsupported constructor forms (expression translation/refusal at preparation; SQLite projection path; projection tests) (see .pdca/status/issue-507-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md sha256:bc6d839ce7811053ddfb32434b2c976953d094a43924d333719b075d3c6481d5; ACT finalized accepted/done; commit 640451c06f481310a614b1df9cf927e15e635cd4 on collection/milestone-1.1.6-r2/group-5; issue #507 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/507 | none known (#504 analogous defect class only, not a prerequisite) |  |  | [.pdca/status/issue-507-2.md](.pdca/status/issue-507-2.md) | execution | finalized | pending | pending |  |
| issue-512 | 6 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-512-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: SourceDataContext.ValidateSource / QueryCommand.ArrayJoinExpressions builder-state validation on the File/Web read-only providers (core + file/web provider tests) (see .pdca/status/issue-512-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-512/plan.md sha256:28e2b6bfd323fd6ee32a8bbed2e0c6e2c6064c4205e373d92b6d099c968eb144; ACT finalized accepted/done; commit c3957a345cefe9c5d622a193c4bd90c13f0630a7 on collection/milestone-1.1.6-r2/group-6; issue #512 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/512 | none known |  |  | [.pdca/status/issue-512-2.md](.pdca/status/issue-512-2.md) | execution | finalized | pending | pending |  |
| issue-513 | 7 | pending | incomplete | n/a | campaign |  |  | pending | pending | pending | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: ShardQuery<TEntity>/ShardQuery<TEntity,TResult> prepared fan-out implementation within #513 scope; batch-form portability with late arguments not established (see preparation charter); charter: .pdca/collection-milestone-1.1.6-r2/items/issue-513/preparation.md@r1 sha256:8fe097650c3cb4a26d7b2fafbeef9ae40a50e0f03206bffc1b1ee49bffc4e114; plan: .pdca/collection-milestone-1.1.6-r2/items/issue-513/plan.md sha256:aeaa084f39b1c8ee82ca517ccf9b71249eee674e50e2d7dbbd39a77f6afef121; campaign step 2 accepted+committed cc6c0b68dcc1478cf915a9bd8a331da5d284baa8 on collection/milestone-1.1.6-r2/group-7 (prepared fan-out slice; campaign running); campaign step 3 accepted+committed 5195d1591501a149836e932ce2dafbae49341d2a on collection/milestone-1.1.6-r2/group-7 (prepared Count/mixed-terminal slice + origin-retention fix; campaign running, #513 not closed); campaign step 4 accepted+committed 0304e1963e9b7ed9932dd472aa367ed0b7831018 on collection/milestone-1.1.6-r2/group-7 (prepared ToArray/Any families with server batch budgets; campaign running, #513 not closed); campaign step 5 accepted+committed 19500070a766ceb718a96631974662dc29fd6388 on collection/milestone-1.1.6-r2/group-7 (prepared AsAsyncEnumerable streaming both facades; campaign running, #513 not closed); campaign step 6 DO complete (prepared sync entity First/Single; 34/34 prepared live, core 137/137, sharding 11/11, probe 32/32; ordinary failure parity and 0-send guards; server-dialect cardinality unverified pending wslc availability), candidate handed to independent CHECK; counters N=6 r=1 n=1/3; campaign blocked finalized (step 6 incomplete, 513-C7/513-C8 unverified after the evidence budget; steps 1-5 accepted+committed preserved on lane branch; step-6 candidate patch preserved uncommitted; campaign-level retrospective finalized; #513 not closed) | none known | campaign blocked — C7 post-dispatch DB I/O overlap and C8 executable plan reuse on first moved call remain unverified after the evidence budget; steps 1-5 accepted/committed preserved on lane branch; step-6 candidate patch preserved | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/candidate-step6.patch | [.pdca/collection-milestone-1.1.6-r2/items/issue-513/preparation.md](.pdca/collection-milestone-1.1.6-r2/items/issue-513/preparation.md) | execution | finalized | ready | .pdca/collection-milestone-1.1.6-r2/items/issue-513/preparation.md@r1 | .pdca/status/issue-513-campaign.md |
| issue-514 | 8 | pending | done | n/a | campaign |  |  | pending | pending | pending | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: engine type-selection representation (QueryCommand/builders/SQL renderers), NextormQueryProvider mapping once the capability lands, direct builder/SQL and live tests, EN+RU docs for the public API change; mapping expressibility for same/base/derived targets, incompatible and NULL inputs not established (see preparation charter); charter: .pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md@r1 sha256:091ca0373d199498df8ec929e04f839a12b915cfe13a6ccc1e663bccde9284f6; plan: .pdca/collection-milestone-1.1.6-r2/items/issue-514/plan.md sha256:96ac339c7e1b93eea03e91c82bc468ff2d0174e0e31d6be308a75563b0af83e0; campaign step 2 accepted+committed 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8 (engine-backed OfType/Cast slice, all eight criteria met at CHECK round 3; campaign running, #514 not closed); step 3 accepted+committed (refusal eligibility parity + downstream NULL-cast semantics + PG pass-through fix; R2 widening-cast refusal defect fixed red->green, R1 object-conditional refusal re-justified by demonstrated translation limitation; CHECK round 3 accepted, 514-S1/D1/D2/D4 met; sqlgen 17/17, live SQLite 37/37, PG18 2/2; commit 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8, no push/merge/closure); campaign met (whole-goal CHECK PASS, all eight criteria met; campaign-level retrospective finalized); ACT finalized accepted/done; completion commit 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8 (lane clean at accepted tip, no new commit); issue #514 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/514; group 8 done (not merged, no push); counters N=3 r=1 n=2 | none known |  |  | [.pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md](.pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md) | execution | finalized | ready | .pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md@r1 | .pdca/status/issue-514-campaign.md |
| issue-516 | 9 | pending | done | ready | cycle | pdca | pdca-dotnet | 2 | .pdca/status/issue-516-2.md | 1 | a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | candidate/uncertain: public mapping contract (attribute/entity-property builder/IPropertyMetadata/metadata provider readback; core + SQLite metadata tests; EN+RU docs for the public API change) (see .pdca/status/issue-516-2.md §Current state); plan: .pdca/collection-milestone-1.1.6-r2/items/issue-516/plan.md sha256:2063e1b66a3f63d755fc2f3c719baab3df6ef7073c591b28cd112a09c579ac3a; ACT finalized accepted/done; commit 607cd394ce29f33c8449994f5a09ca558eddb655 on collection/milestone-1.1.6-r2/group-9; issue #516 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/516 | none known; companion nextorm.extensions#4 out of this repository's authorized scope and not assumed done |  |  | [.pdca/status/issue-516-2.md](.pdca/status/issue-516-2.md) | execution | finalized | pending | pending |  |

## Collection schedule

- schedule_revision: S1
- form: collection
- plan_cap: 4
- lane_cap: 4 (no cap_reason)
- ALL-barrier: met — 9/9 items barrier-ready (7 cycle PLANs with plan_state=ready at r1; issue-513 and issue-514 campaigns with preparation_state=ready at preparation r1 and valid preparation_refs)
- Dependency DAG: no dependency edges — each item needs no other item's result; file/surface overlap is merge risk only
- Groups (singleton, topologically trivial): group 1 -> issue-501; group 2 -> issue-504; group 3 -> issue-505; group 4 -> issue-506; group 5 -> issue-507; group 6 -> issue-512; group 7 -> issue-513; group 8 -> issue-514; group 9 -> issue-516
- Allocation: groups 1-4 start concurrently; groups 5-9 queued in that order (queue order is a tie-breaker, not a dependency)
- PLAN revision vector: issue-501 r1 plan_state=ready; issue-504 r1 plan_state=ready; issue-505 r1 plan_state=ready; issue-506 r1 plan_state=ready; issue-507 r1 plan_state=ready; issue-512 r1 plan_state=ready; issue-513 preparation r1 preparation_state=ready; issue-514 preparation r1 preparation_state=ready; issue-516 r1 plan_state=ready; item plan paths as recorded in the Items table footprint column
- Merge strategy: >=2 groups, after all lanes are terminal sequentially git merge --no-ff done groups only into the current branch; incomplete never merged; then full parent integration CHECK
- Notice: separate group runners not used (no nested orchestrator per dispatch; pdca-orchestrator not available as a subagent here); the collection driver runs the lanes directly, dispatching pdca-executor/pdca-check per item, up to lane_cap.
- #459: excluded by the hard user constraint; no item, group, edge or criterion for #459 in schedule S1; its files and existing foreign worktrees are untouched

## Groups

| group | items/order | worktree | branch/ref | status |
| --- | --- | --- | --- | --- |
| 1 | issue-501 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1 | collection/milestone-1.1.6-r2/group-1 | merged 12e0492f97c19d0ca6b6ac0db8f2b808a8fa2bc8 |
| 2 | issue-504 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/2 | collection/milestone-1.1.6-r2/group-2 | merged 3df47e45e1bd93f83c9e39c8d5ab8b37df5f11c2 |
| 3 | issue-505 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3 | collection/milestone-1.1.6-r2/group-3 | merged 079b6eabf1381bbd32422fdcc5cd78c975cc3afd |
| 4 | issue-506 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/4 | collection/milestone-1.1.6-r2/group-4 | merged 97bb345bef1d777758f427b1f93a34d3f546d1e3 |
| 5 | issue-507 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/5 | collection/milestone-1.1.6-r2/group-5 | merged 4138ad0fddbfa02af14862bbabb4afd7a3482060 |
| 6 | issue-512 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/6 | collection/milestone-1.1.6-r2/group-6 | merged 0a7afb53795987fdbacc11e894fc6daea31210fe |
| 7 | issue-513 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/7 (preserved) | collection/milestone-1.1.6-r2/group-7 tip 19500070a766ceb718a96631974662dc29fd6388; preserved commits cc6c0b68dcc1478cf915a9bd8a331da5d284baa8, 5195d1591501a149836e932ce2dafbae49341d2a, 0304e1963e9b7ed9932dd472aa367ed0b7831018, 19500070a766ceb718a96631974662dc29fd6388; step-6 candidate patch .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/candidate-step6.patch preserved uncommitted | incomplete (not merged; stop reason campaign blocked — C7 post-dispatch DB I/O overlap and C8 executable plan reuse on first moved call unverified after the evidence budget; remainder 513-C7/513-C8 unverified, step 6 incomplete, #513 open; worktree preserved) |
| 8 | issue-514 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8 | collection/milestone-1.1.6-r2/group-8 | merged d57f33c7a92552613dcc09b1c1750a33242bb2b6 (escalation disposition applied; manual manifest-only union in src/nextorm.core/PublicAPI.Unshipped.txt base 129 / ours 130 / theirs 133 / resolved 134, all #514 OfType/Cast entries present exactly once, no duplicates; integrated-tree acceptance of #514 still requires parent integration CHECK) |
| 9 | issue-516 | /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/9 | collection/milestone-1.1.6-r2/group-9 | merged 4e6ab9de992cea9d3239e0149ca165691c84c020 (group-9 escalation disposition applied; sole conflict src/nextorm.core/PublicAPI.Unshipped.txt resolved by manual union base 129 / HEAD 134 / #516 136 / resolved 141; integrated-tree acceptance of #516 and #514 still requires parent integration CHECK) |

## Phase decisions

- Entry PLAN: pinned {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/entry-plan.md", "sha256": "6f82660ea0b96b3a46f6194fc0b7d7550d7e2f6b3e5024950222a841ec6a9404"} (form collection; specialized skill pdca-dotnet / coder+.NET; project overlay nextorm-pdca)
- Per-item PLANs: 9/9 barrier-ready — issue-501, issue-504, issue-505, issue-506, issue-507, issue-512 and issue-516 are cycles with plan_state=ready at r1 (contract pdca, overlay pdca-dotnet); issue-513 and issue-514 are campaigns with preparation_state=ready at preparation r1; item plan paths and hashes as recorded in the Items table footprint column
- ALL-barrier: met (9/9 items prepared; no PLAN-terminal resolutions in this run)
- Clustering/scheduling: schedule_revision S1 persisted before allocation — Dependency DAG has no dependency edges (each item needs no other item's result; file/surface overlap is merge risk only); 9 singleton groups (1->issue-501, 2->issue-504, 3->issue-505, 4->issue-506, 5->issue-507, 6->issue-512, 7->issue-513, 8->issue-514, 9->issue-516); groups 1-4 start concurrently and groups 5-9 are queued in that order (queue order is a tie-breaker, not a dependency); plan_cap 4 and lane_cap 4 with no cap_reason
- Merge strategy: >=2 groups — after all lanes are terminal, sequentially git merge --no-ff done groups only into the current branch; incomplete never merged; then full parent integration CHECK; autocommit explicitly authorized by the user for this work (U-02, commits only, NO push); push never
- Schedule PLAN revision vector: issue-501 r1, issue-504 r1, issue-505 r1, issue-506 r1, issue-507 r1, issue-512 r1 and issue-516 r1 with plan_state=ready; issue-513 preparation r1 and issue-514 preparation r1 with preparation_state=ready; item plan paths as recorded in the Items table
- Lane allocation (S1): groups 1-4 allocated and in-progress — group 1 worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1 branch collection/milestone-1.1.6-r2/group-1; group 2 worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/2 branch collection/milestone-1.1.6-r2/group-2; group 3 worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3 branch collection/milestone-1.1.6-r2/group-3; group 4 worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/4 branch collection/milestone-1.1.6-r2/group-4; each HEAD a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d and git status --porcelain clean at allocation; groups 5-9 pending and queued
- Notice: separate group runners not used (no nested orchestrator per dispatch; pdca-orchestrator not available as a subagent here); the collection driver runs the lanes directly, dispatching pdca-executor/pdca-check per item, up to lane_cap.
- #459: excluded by the hard user constraint in §Current state; no item row, group or criterion for #459 in this run
- Integration (merge barrier complete): sequential git merge --no-ff of done groups only into 1.1.6 — group 1 merged 12e0492f97c19d0ca6b6ac0db8f2b808a8fa2bc8; group 2 merged 3df47e45e1bd93f83c9e39c8d5ab8b37df5f11c2; group 3 merged 079b6eabf1381bbd32422fdcc5cd78c975cc3afd; group 4 merged 97bb345bef1d777758f427b1f93a34d3f546d1e3; group 5 merged 4138ad0fddbfa02af14862bbabb4afd7a3482060; group 6 merged 0a7afb53795987fdbacc11e894fc6daea31210fe; group 8 merged d57f33c7a92552613dcc09b1c1750a33242bb2b6 under escalation disposition (manual manifest-only union in src/nextorm.core/PublicAPI.Unshipped.txt); group 9 merged 4e6ab9de992cea9d3239e0149ca165691c84c020 under escalation disposition (sole conflict in the same manifest, manual union only); group 7 #513 incomplete and never merged, worktree/branch/commits/patch preserved; integrated candidate identity is branch 1.1.6 at 4e6ab9de992cea9d3239e0149ca165691c84c020 over baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d; item statuses at integration are 8 done and 1 incomplete (#513)
- Integration evidence packaged (no verdict): evidence note .pdca/collection-milestone-1.1.6-r2/rv1/integration/integration-evidence.md sha256 6e98d83536d69f18f78b0de3919d733e1732cdfcc2c5020cc4fb28c57d1d795d; parent integration CHECK handoff {"path": ".pdca/collection-milestone-1.1.6-r2/items/integration/check-a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f.md", "sha256": "a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f"} for a fresh pdca-check; no product file copies or diffs staged under .pdca for CHECK

## DO result

Integration merge barrier complete and packaged: the eight done groups were sequentially merged into 1.1.6 (merge hashes in §Groups and the integration evidence note), group 7 #513 was excluded incomplete with its worktree, branch, commits and patch preserved, and the integrated candidate is 1.1.6 at 4e6ab9de992cea9d3239e0149ca165691c84c020. This packaging dispatch recorded integration evidence and the parent CHECK handoff only — no product edits, builds, tests, commits or push in this dispatch; the product stays in place in the main checkout and no product copies or diffs were staged under .pdca.

## CHECK record

Parent integration CHECK round 3: `not accepted` / pending — sole remaining `integration-cached-perf` (measurement-resource blocker; no integrated-tree product defect confirmed; the 12/12 acceptance run and the rest of the integration matrix are met/recorded in the report). Report pinned verbatim {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-3.md", "sha256": "f97990da24724f827c1793de81bb3bd73eaa4a86cefe7f836fc5873a6b026c3c"}; blocking numbers and resume condition in §General verification and recovery. Per-item CHECK/ACT outcomes in §Items remain lane conclusions, not an integrated-tree verdict; this `not accepted`/pending state verifies no included work as PASS and completes no goal.

## ACT record

Collection ACT outcome: `incomplete` — no full completion. Recorded in this ACT-preparation dispatch from the frozen results already determined by the item cycles, the merge barrier and parent integration CHECK round 3; this dispatch issues no new verdict, merges/commits/pushes/cleans nothing and changes no issue. The collection-level retrospective report has been returned and is persisted verbatim in `## Lessons learned` (finalized; closure blocker removed), completing ACT bookkeeping for this frozen `incomplete` outcome.

- Accepted goals (`done`, 8/9): #501 group 1, #504 group 2, #505 group 3, #506 group 4, #507 group 5, #512 group 6, #514 group 8, #516 group 9 — each with accepted whole-goal CHECK/ACT, sequentially merged into `1.1.6` (merge hashes in §Groups), issue closed (#501, #504, #505, #506, #507, #512, #514, #516). Integrated candidate frozen at `4e6ab9de992cea9d3239e0149ca165691c84c020` over baseline `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; no push.
- Incomplete item (execution failure, separated from accepted goals): #513 group 7 `incomplete` (campaign blocked/finalized, `terminal=execution`), preserved and excluded — never merged; worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/7`, branch `collection/milestone-1.1.6-r2/group-7` tip `19500070a766ceb718a96631974662dc29fd6388`, steps 1–5 commits and step-6 patch `.pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/candidate-step6.patch` preserved (paths/hashes in §Groups and the retrospective handoff); issue #513 stays open. Plan-terminal resolutions: 0.
- Pending integration state (separated from completeness): parent integration CHECK `not accepted` / pending on the sole `integration-cached-perf` measurement-resource blocker (uncontrolled shared-host load 14.73 / 11.60 on 8 logical CPUs; cached spread Error 23.28 / 71.45 ms > mean difference 2.67 ms; timing ratio inconclusive; no third gather or rerun-for-green). CHECK report 3 pinned in §CHECK record and §General verification and recovery; resume only on changed measurement availability. An accepted integration verdict, if later returned, would verify included work only and would not complete #513 or the 9/9 measure.
- Completeness: P-01 unmet at 8/9; full completion still requires #513 accepted and integrated plus an accepted parent integration CHECK. #459 excluded by hard user constraint, untouched, in no denominator.
- Preservation (non-PASS termination: no cleanup): all worktrees, branches, commits and patches remain in place as recorded in §Groups and §Git state; disposable-worktree/branch cleanup of `done`/`merged` groups and any further merge are forbidden for this termination and none was performed; #459 and foreign worktrees untouched.
- Handoff: collection-level retrospective dispatch packaged for a fresh `pdca-check` retrospective-mode session {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/collection-retrospective/check-a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078.md", "sha256": "a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078"} (parent-only scope override; analysis only). Retrospective returned and finalized: raw report persisted verbatim in `## Lessons learned` (collection-level, parent-only scope); no next retrospective or ACT action remains for this collection invocation.
- Final summary: accepted goals 8/9 `done` (#501, #504, #505, #506, #507, #512, #514, #516 accepted+merged+closed); incomplete item #513 preserved/excluded (worktree/branch/commits/step-6 patch preserved, never merged, issue open); pending integration state parent integration CHECK `not accepted` / pending on the sole `integration-cached-perf` measurement-resource blocker (resume only on changed measurement availability). Collection ACT finalized `incomplete`: P-01 unmet 8/9, no full completion, non-PASS termination — no cleanup/merge/commit/push, all worktrees/branches/commits/patches preserved, #459 untouched.

## General verification and recovery

- state: unverified — parent integration CHECK round 3 `not accepted` / **pending**; sole remaining `integration-cached-perf`
- last common C: integration CHECK round 3 `not accepted` (no integrated-tree product defect confirmed); integrated candidate branch 1.1.6 at 4e6ab9de992cea9d3239e0149ca165691c84c020 over baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d preserved, `rv1`, `S1`; CHECK report 3 pinned verbatim {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-3.md", "sha256": "f97990da24724f827c1793de81bb3bd73eaa4a86cefe7f836fc5873a6b026c3c"}; the 12/12 acceptance run (168.4 s ≤ 240 s) and the rest of the integration matrix are met/recorded; merge hashes and item statuses (8 done, 1 incomplete) in §Groups, §Items and the evidence note
- blocking reason: measurement-resource blocker — uncontrolled shared-host load (loadavg 14.73 / 11.60 on 8 logical CPUs) and spread (cached Error 23.28/71.45 ms > mean difference 2.67 ms) made the timing ratio inconclusive; sole remaining `integration-cached-perf`; all lanes terminal, the eight done groups merged, group 7 #513 incomplete and excluded preserved, no merge in progress; no third gather or rerun-for-green authorized
- defect id/history: preserved unchanged (none recorded in §Defect history); blocking finding `integration-cached-perf` is recorded in CHECK report 3
- linked corrective cycle: none
- next allowed step: resume only on changed measurement availability (host notification or authorized report establishing changed measurement availability, with candidate-bound evidence sufficient to resolve the affected timing pair); no third gather, rerun-for-green, CHECK → PLAN, corrective DO, ACT, remerge, reset, revert or push authorized; collection ACT outcome `incomplete` is now recorded in §ACT record with the collection-level retrospective finalized in `## Lessons learned` — that recording accepts no integration verdict and authorizes no corrective DO, remerge or cleanup; a future accepted integration verdict, if returned, verifies included work only and does not complete #513 or the 9/9 measure

## Completeness

- accepted goals: 8/9 (eight items with accepted whole-goal CHECK/ACT integrated into 1.1.6; #513 incomplete does not count; full completion still requires #513 and an accepted parent integration CHECK)
- collection ACT outcome: `incomplete` (no full completion; P-01 unmet 8/9) — see §ACT record; retrospective finalized in `## Lessons learned`
- integrated-tree CHECK verdict: `not accepted` / pending (parent integration CHECK round 3, sole remaining `integration-cached-perf` measurement-resource blocker); distinct from completeness and verifies no included work as PASS; report and resume condition in §CHECK record and §General verification and recovery
- incomplete items: 1 (#513, campaign blocked/finalized, excluded from integration)
- preserved results: group 7 lane preserved (worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/7; branch collection/milestone-1.1.6-r2/group-7; steps 1-5 commits and the step-6 patch at the path in §Groups)
- plan-terminal resolutions: 0
- execution failures: 1 (#513, terminal=execution)
- completeness rule: 9/9 in-scope items accepted and integrated (entry PLAN P-01); #459 excluded from every denominator

## Lessons learned

Finalized: collection-level retrospective completed once for this collection invocation (fresh `pdca-check`, retrospective mode, parent-only scope per pdca-collection §Collection status record; dispatch {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/collection-retrospective/check-a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078.md", "sha256": "a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078"}); closure blocker removed; raw report persisted verbatim below. Frozen collection outcome `incomplete` unchanged.

## ACT retrospective — `milestone-1.1.6-r2` (collection only)

The frozen `incomplete` outcome is unchanged. This analysis concerns the collection's orchestration, not the item results or the pending integration CHECK.

### Collection process defects

| Category | Evidence and effect | Proposed change to collection instructions | Limits |
|---|---|---|---|
| **Verification resources — timing comparison ran without the requested load control** | `check-report-2.md:70` requested controlled host load. `integration-evidence.md:154–159` records a matched pair run under uncontrolled load. The action reached 2/2 without resolving the timing question; the separate 12-case run remained usable (`check-report-3.md:63–68`). | When CHECK specifies a resource condition, have the driver carry it into the executor dispatch as a preflight for that proving action. If it cannot be met, record the precise availability gap and keep unrelated evidence work separate. | The record does not show that a controlled window or another authorized host was available, or that it would have made the comparison conclusive. |
| **Verification handoff — the first re-gather did not preserve the exact lane oracles** | `check-report-1.md:38–44,63` called for the strengthened #504 fixture and #506 preparation-boundary checks. The first re-gather returned passing selections that did not exercise those exact controls (`check-report-2.md:39–45,69`). A second dispatch had to run the saved probes on the integrated tree (`integration-evidence.md:146–150`). | For each CHECK-selected proving action, carry the exact saved probe or selector, required control and expected observation into the dispatch. Report that action as run, unavailable, or covered by demonstrated equivalence; do not substitute a related passing suite. | The records establish a mismatch between the requested and returned evidence, not whether it originated in dispatch wording or executor selection. |
| **Status bookkeeping — current and historical allocation data are mixed** | `.pdca/status/collection-milestone-1.1.6-r2.md:515–525` leaves every item's `branch` as `pending`, although the Groups table names all nine refs (lines 544–554). The Git state also says groups 5–9 are unallocated (line 643), while later allocation events and final dispositions are recorded elsewhere (lines 655–671, 690–693). Readers must reconcile multiple sections to determine which refs exist and which were merged or preserved. | Make the Groups table authoritative for allocated refs and link to it from Items, or update both together. Keep initial allocation snapshots explicitly historical and reconcile current fields at merge and ACT recording. | The inconsistency is visible in the record; no incorrect merge, cleanup, or recovery action is attributed to it. |

### Transferable lessons

1. **Scheduling:** Keep implementation dependencies separate from merge risk. The nine singleton groups let independent work finish while group 7 remained isolated; the shared manifest conflicts were handled at the merge barrier, not by serializing the lanes.
2. **Recovery:** Preserve evidence that survives an interrupted session. The fresh executor adopted completed runs from candidate-bound logs without rerunning them. Apply the same precision to dispatches: record the exact oracle and its resource prerequisites before execution.

**Evidence limits:** Used the frozen parent status, entry PLAN, allocation log, integration evidence and three persisted parent CHECK reports. Child retrospectives were excluded. No resource reservation or controlled-host availability record was supplied. No new verification or edits were made.

**Retrospective complete.** Raw report returned for executor persistence; the collection outcome and pending integration CHECK are unchanged.

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/collection-milestone-1.1.6-r2/rv1/entry-plan.md` — pinned entry PLAN r1 (CRLF-normalized; sha256 on the persisted CRLF file)
- `.pdca/status/collection-milestone-1.1.6-r2.md` — this collection record, created in this dispatch, untracked, not staged; schedule S1 and group allocation recorded in the schedule/allocation dispatch
- `.pdca/scripts/status_lint.py` — byte-identical copy of the canonical pdca-collection helper
- `.pdca/collection-milestone-1.1.6-r2/rv1/schedule-allocation-log.md` — schedule persistence (lint rc before allocation) and group allocation evidence log
- `.pdca/collection-milestone-1.1.6-r2/rv1/integration/integration-evidence.md` — integration evidence note for the parent CHECK (candidate identity, merge table, known limitations; sha256 6e98d83536d69f18f78b0de3919d733e1732cdfcc2c5020cc4fb28c57d1d795d)
- `.pdca/collection-milestone-1.1.6-r2/items/integration/brief.md` — cycle-owned brief feeding the parent integration CHECK handoff materialization
- `.pdca/collection-milestone-1.1.6-r2/items/integration/check-a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f.md` — parent integration CHECK handoff {path, sha256 a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f} (complete check.md inline, coder/dotnet sections materialized, no verdict)
- `.pdca/collection-milestone-1.1.6-r2/rv1/collection-retrospective/check-a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078.md` — collection-level retrospective CHECK handoff {path, sha256 a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078} (complete check.md and complete ACT retrospective contract inline verbatim, parent-only scope override, frozen collection outcome/evidence refs, analysis-only instruction; no overlay proving sections); this status file modified in the same ACT-preparation dispatch (untracked, not staged)

## Git state

- status path: `.pdca/status/collection-milestone-1.1.6-r2.md` — created this cycle · untracked (durable on disk, not committed)
- repo: `/home/alex/sources/nextorm`
- branch: `1.1.6`
- HEAD: `4e6ab9de992cea9d3239e0149ca165691c84c020` ("#516: preserve declared column DEFAULT expressions (collection milestone-1.1.6-r2 group 9)"); baseline remains `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- baseline: branch `1.1.6` at `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; working tree clean except untracked `.pdca/**` status records at creation
- in the integration-evidence packaging dispatch: no staging, no commit, no push; no product files changed; only the integration evidence note, the integration brief/handoff and this record written; the integrated merges recorded above predate this packaging dispatch
- in this collection ACT-preparation dispatch: no staging, no commit, no merge, no push, no cleanup; no product files changed and HEAD unchanged at `4e6ab9de992cea9d3239e0149ca165691c84c020`; only this record and the retrospective handoff under `rv1/collection-retrospective/` written; all group worktrees/branches/commits/patches preserved in place (non-PASS termination); #459 and foreign worktrees untouched; no issue changed
- existing foreign worktrees left untouched (admin dirs observed): coverage-integration-branch-80, issue-423-softfactory, issue-459-4a-base, issue-459-query-ir, issue-516-sql-default-expression, nextorm-issue-446, sf-run_00mx6boimr_c40bba8b3d76
- #459 foreign ownership: its touched paths are never staged, reverted or modified for this run; worktrees `issue-459-4a-base` and `issue-459-query-ir` not touched
- schedule/allocation dispatch: worktrees for groups 1-4 created under /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1..4 on branches collection/milestone-1.1.6-r2/group-1..4 from baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d; each HEAD equals baseline and git status --porcelain clean; groups 5-9 not allocated; no checkout into the main tree, no staging or commit in the main tree, no push; foreign worktrees untouched

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-11T04:15:01Z | PLAN | revision r1 | attempt pending | collection record created; entry PLAN pinned; 9 items pending, ALL-barrier not met | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T04:36:22Z | PLAN | revision r1 | attempt pending | schedule S1 persisted before allocation (9 singleton groups, no DAG edges, lane_cap 4); status_lint rc=0 (2 tables, 18 rows); no milestone-1.1.6-r2 worktree existed at lint time | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T04:37:30Z | DO | revision r1 | attempt pending | groups 1-4 allocated (in-progress) in persistent worktrees on collection/milestone-1.1.6-r2/group-1..4 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean each; groups 5-9 pending queued; no item DO, builds, tests or commits in this dispatch | .pdca/collection-milestone-1.1.6-r2/rv1/schedule-allocation-log.md
2026-12-11T05:16:49Z | DO | revision r1 | attempt 1 | item #501 DO completed and candidate handed to independent CHECK; identity N=2 step — r=1 n=1; item status .pdca/status/issue-501-2.md; red→green 4/4 declared by DO, CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-501/check-handoff.md sha256 8183fd3b4316f0321ed0e478edaf108204c709b2a18f53e3f2ee36d57f6315ff
2026-12-11T06:04:51Z | DO | revision r1 | attempt 1 | item #504 DO complete, candidate handed to independent CHECK; N=2 r=1 n=1; item status .pdca/status/issue-504-2.md; declared red→green refusal 2→0, SQL-gen 9/9, live PG class 3/3, CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-ae9412d964abcd47a3a08b250af131901441f0e8a1451a4140ad387bf9f01910.md sha256 ae9412d964abcd47a3a08b250af131901441f0e8a1451a4140ad387bf9f01910
2026-12-11T06:06:15Z | ACT | revision r1 | attempt 1 | item #501 done (ACT finalized accepted; N=2 r=1 n=1); commit 65bc86947f688bff7369163cb0ba3c7d90a44547 on collection/milestone-1.1.6-r2/group-1; issue #501 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/501; group 1 done (not merged, no push) | .pdca/status/issue-501-2.md
2026-12-11T06:07:31Z | DO | revision r1 | attempt pending | group 5 allocated for #507 under lane_cap 4 after group 1 completed; worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/5 on collection/milestone-1.1.6-r2/group-5 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean; group 5 in-progress | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T06:10:58Z | DO | revision r1 | attempt 1 | item #506 DO complete, candidate handed to independent CHECK; N=2 r=1 n=1; declared refusal outcome, red→green 2/2, sweep 25/25, CHECK pending | .pdca/status/issue-506-2.md; .pdca/collection-milestone-1.1.6-r2/items/issue-506/rv1/check-c920ae2c16d77601366e52c29b329fabef3741100eecf2c101c65c557940fbfe.md sha256 c920ae2c16d77601366e52c29b329fabef3741100eecf2c101c65c557940fbfe
2026-12-11T06:23:12Z | ACT | revision r1 | attempt 1 | item #504 done (ACT finalized accepted; N=2 r=1 n=1); commit 3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8 on collection/milestone-1.1.6-r2/group-2; issue #504 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/504; group 2 done (not merged, no push) | .pdca/status/issue-504-2.md
2026-12-11T06:25:26Z | DO | revision r1 | attempt pending | group 6 allocated for #512 under lane_cap 4 after group 2 completed; worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/6 on collection/milestone-1.1.6-r2/group-6 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean; group 6 in-progress | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T06:26:14Z | DO | revision r1 | attempt 1 | item #505 DO complete (refusal branch at preparation, docs EN/RU updated), candidate handed to independent CHECK; N=2 r=1 n=1; evidence: item status .pdca/status/issue-505-2.md, check handoff .pdca/collection-milestone-1.1.6-r2/items/issue-505/check-5379b3a41dc10ebcbd7c2667829ba6f38e9eacf0734ddbc5564e1100c49baea2.md sha256 5379b3a41dc10ebcbd7c2667829ba6f38e9eacf0734ddbc5564e1100c49baea2; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-505/check-5379b3a41dc10ebcbd7c2667829ba6f38e9eacf0734ddbc5564e1100c49baea2.md
2026-12-11T06:33:26Z | ACT | revision r1 | attempt 1 | item #506 done (ACT finalized accepted; N=2 r=1 n=1); commit 27f2b23a139f23b80979672ffeb8738baa2ed8d9 on collection/milestone-1.1.6-r2/group-4; issue #506 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/506; group 4 done (not merged, no push) | .pdca/status/issue-506-2.md
2026-12-11T06:35:16Z | DO | revision r1 | attempt pending | group 7 allocated for #513 under lane_cap 4 after group 4 completed; worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/7 on collection/milestone-1.1.6-r2/group-7 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean; group 7 in-progress | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T06:37:50Z | DO | revision r1 | attempt 1 | issue-513 campaign runtime opened (.pdca/status/issue-513-campaign.md, campaign_ref set, item in-progress); step 1 current-state DO started (N=1 r1 n=1); no product change | .pdca/status/issue-513-campaign.md
2026-12-11T06:42:30Z | DO | revision r1 | attempt 1 | item #512 DO complete (raw-ArrayJoins refusal in ValidateSource, 2 new File/Web regressions), candidate handed to independent CHECK; N=2 r=1 n=1; evidence: item status .pdca/status/issue-512-2.md, check handoff .pdca/collection-milestone-1.1.6-r2/items/issue-512/rv1/check-f02ed0aa0d1e4955edec9435c33f705c6d6a3b7bf73389bb355ba954cf1e11e4.md sha256 f02ed0aa0d1e4955edec9435c33f705c6d6a3b7bf73389bb355ba954cf1e11e4; declared red→green 2/2, classes 72/72, disclosed memory-gate dip, CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-512/rv1/check-f02ed0aa0d1e4955edec9435c33f705c6d6a3b7bf73389bb355ba954cf1e11e4.md
2026-12-11T07:46:05Z | DO | revision r1 | attempt 1 | item #507 DO complete (row-dependent DateTime translation via MakeDateFromParts; other row-dependent shapes refused at preparation), candidate handed to independent CHECK; N=2 r=1 n=1; evidence: item status .pdca/status/issue-507-2.md, check handoff .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-933500436f8538ce8d7a8a0d09af70595b502bb8d3c4795ae69e092a90a72b93.md sha256 933500436f8538ce8d7a8a0d09af70595b502bb8d3c4795ae69e092a90a72b93; declared red→green, adjacent tests 14/14 + 4/4, CHECK pending; BaseExpressionVisitor.cs touched (merge risk vs #506) | .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-933500436f8538ce8d7a8a0d09af70595b502bb8d3c4795ae69e092a90a72b93.md
2026-12-11T07:52:43Z | ACT | revision r1 | attempt 1 | item #513 campaign step 1 accepted, baseline recorded (ordinary path 2 sends per terminal call, 8 buckets/2 connections; no reusable prepared fan-out); campaign running, disposition open; next step awaiting planner decision; no product change, no commit | .pdca/status/issue-513-campaign.md
2026-12-11T08:03:21Z | ACT | revision r1 | attempt 1 | item #512 done (ACT finalized accepted; N=2 r=1 n=1); commit c3957a345cefe9c5d622a193c4bd90c13f0630a7 on collection/milestone-1.1.6-r2/group-6; issue #512 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/512; group 6 done (not merged, no push) | .pdca/status/issue-512-2.md
2026-12-11T08:04:35Z | DO | revision r1 | attempt pending | group 8 allocated for #514 after group 6 completed; worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8 on collection/milestone-1.1.6-r2/group-8 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean; group 8 in-progress | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T08:08:55Z | DO | revision r1 | attempt 1 | item #514 campaign step 1 DO complete (current-state probes, no product change); campaign_ref set, item in-progress; next: step 1 CHECK | .pdca/status/issue-514-campaign.md
2026-12-11T08:19:27Z | ACT | revision r1 | attempt 1 | item #514 campaign step 1 accepted, baseline recorded (current-state determination; no product change, no commit); campaign running, next step awaiting planner decision | .pdca/status/issue-514-campaign.md
2026-12-11T08:20:58Z | ACT | revision r1 | attempt 1 | item #507 done (ACT finalized accepted; N=2 r=1 n=1); commit 640451c06f481310a614b1df9cf927e15e635cd4 on collection/milestone-1.1.6-r2/group-5; issue #507 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/507; group 5 done (not merged, no push) | .pdca/status/issue-507-2.md
2026-12-11T08:21:59Z | DO | revision r1 | attempt pending | group 9 allocated for #516 after group 5 completed; worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/9 on collection/milestone-1.1.6-r2/group-9 at baseline a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, git status --porcelain clean; group 9 in-progress | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T08:40:57Z | DO | revision r1 | attempt 1 | campaign #513 step 2 DO complete (PreparedShardQuery prepared fan-out slice; declared S2-1/S2-2/S2-3, 1 send/shard, 2 total; core 136/136, sharding 13/13; EN/RU docs), step-2 candidate handed to independent CHECK; counters N=2 r=1 n=1; evidence: campaign status .pdca/status/issue-513-campaign.md, handoff .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-2/check-fe517b5cd27a129cf371a8b08fa6eacc9ceade2f3138a36b05b0b070976ec523.md sha256 fe517b5cd27a129cf371a8b08fa6eacc9ceade2f3138a36b05b0b070976ec523; note one below-gate compile attempt discarded, final runs above gate; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-2/check-fe517b5cd27a129cf371a8b08fa6eacc9ceade2f3138a36b05b0b070976ec523.md
2026-12-11T08:42:42Z | DO | revision r1 | attempt 1 | item #516 DO complete (additive ColumnDefault mapping contract + fluent builder + metadata readback + PublicAPI + EN/RU docs; targeted 58/58; full core 4483/4484 with one isolated bulk-timeout failure disclosed), candidate handed to independent CHECK; N=2 r=1 n=1; evidence: item status .pdca/status/issue-516-2.md, check handoff .pdca/collection-milestone-1.1.6-r2/items/issue-516/check-34320e81ca34dc715b5f4fbab9f0134c3fde707920a7edcd961c5d280f3877e3.md sha256 34320e81ca34dc715b5f4fbab9f0134c3fde707920a7edcd961c5d280f3877e3; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-516/check-34320e81ca34dc715b5f4fbab9f0134c3fde707920a7edcd961c5d280f3877e3.md
2026-12-11T09:00:57Z | ACT | revision r1 | attempt 1 | item #516 done (ACT finalized accepted; N=2 r=1 n=1); commit 607cd394ce29f33c8449994f5a09ca558eddb655 on collection/milestone-1.1.6-r2/group-9; issue #516 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/516; group 9 done (not merged, no push) | .pdca/status/issue-516-2.md
2026-12-11T09:14:40Z | ACT | revision r1 | attempt 2 | item #513 campaign step 2 accepted+committed (prepared buffered fan-out slice; commit cc6c0b68dcc1478cf915a9bd8a331da5d284baa8 on collection/milestone-1.1.6-r2/group-7, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-513-campaign.md
2026-12-11T09:48:06Z | DO | revision r1 | attempt 1 | campaign #514 step 2 DO complete (recovered after host error, same attempt n=1/3; engine-backed OfType/Cast + LINQ composition + typed Person→Employee refusal + PublicAPI/docs; SQLite live 25/25, PG18 live 1/1, sqlgen 11/11; core-full 4476/4477 with one TTL flake passing isolated; pre-existing base failures noted), step-2 candidate handed to independent CHECK; counters N=2 r=1 n=1; evidence: campaign status `.pdca/status/issue-514-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-127d48df28659ff3e653bd1dcefb8f2b0e8e132243636c8d95cbce8182cf211e.md` sha256 `127d48df28659ff3e653bd1dcefb8f2b0e8e132243636c8d95cbce8182cf211e`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-127d48df28659ff3e653bd1dcefb8f2b0e8e132243636c8d95cbce8182cf211e.md
2026-12-11T10:12:34Z | DO | revision r1 | attempt 1 | campaign #513 step 3 DO complete (recovered after host error, same attempt; execution-time Count/CountAsync on both facades, lazy shape reuse, concurrency overlap, owner-change rerouting, policy/refusal guards, budgets declared; prepared live 10/10 ×2, core 137/137, integration 13/13), candidate handed to independent CHECK; counters N=3 r=1 n=1; evidence: campaign status `.pdca/status/issue-513-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-3/check-30107afa35bee18462af213f0fc4325cd8efd61a8254f5fcf83b0d6cc271038b.md` sha256 `30107afa35bee18462af213f0fc4325cd8efd61a8254f5fcf83b0d6cc271038b`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-3/check-30107afa35bee18462af213f0fc4325cd8efd61a8254f5fcf83b0d6cc271038b.md
2026-12-11T10:26:14Z | ACT | revision r1 | attempt 1 | item #514 campaign step 2 accepted+committed (engine-backed OfType/Cast slice; commit 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-514-campaign.md
2026-12-11T10:49:21Z | ACT | revision r1 | attempt 2 | item #513 campaign step 3 accepted+committed (prepared Count/mixed-terminal slice + origin-retention fix; commit 5195d1591501a149836e932ce2dafbae49341d2a on collection/milestone-1.1.6-r2/group-7, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-513-campaign.md
2026-12-11T11:03:23Z | DO | revision r1 | attempt 1 | item #514 step 3 blocked: host resource failure (2 executor sessions, invalid_request_error tool_choice, no work confirmed); item stays in-progress with disposition paused (lane pause); resume from step-2 committed basis 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; no step-3 retry, no commit | .pdca/status/issue-514-campaign.md
2026-12-11T11:18:29Z | DO | revision r1 | attempt 1 | campaign #513 step 4 DO complete (prepared ToArray/ToArrayAsync + Any/AnyAsync on both facades; arrays 1+1, existence 6+2 = ordinary; guards/retention clean; prepared live 18/18, core 137/137, integration 13/13, probe 31/31), candidate handed to independent CHECK; counters N=4 r=1 n=1; evidence: campaign status `.pdca/status/issue-513-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-4/check-c6f6341ecb2afffd5047382f6dff4b5387e1753f0e14f7581d4d646efccb9f18.md` sha256 `c6f6341ecb2afffd5047382f6dff4b5387e1753f0e14f7581d4d646efccb9f18`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-4/check-c6f6341ecb2afffd5047382f6dff4b5387e1753f0e14f7581d4d646efccb9f18.md
2026-12-11T12:21:26Z | ACT | revision r1 | attempt 1 | item #513 campaign step 4 accepted+committed (prepared ToArray/Any families with server batch budgets; commit 0304e1963e9b7ed9932dd472aa367ed0b7831018 on collection/milestone-1.1.6-r2/group-7, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-513-campaign.md
2026-12-11T12:37:29Z | ACT | revision r1 | attempt 2 | item #505 done (ACT finalized accepted; N=2 r=1 n=2); commit f0e881a98ea6c4783d902ace000a1aef501f598f on collection/milestone-1.1.6-r2/group-3; issue #505 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/505; group 3 done (not merged, no push) | .pdca/status/issue-505-2.md
2026-12-11T12:50:11Z | DO | revision r1 | attempt 1 | campaign #514 step 3 DO complete (post-blocker retry; adopted coherent prior work; object-over-string OfType retypes/executes, identity Cast folds, refusals name concrete limitations, NULL-cast native semantics; sqlgen 13/13, live SQLite 33/33, PG18 1/1), candidate handed to independent CHECK; counters N=3 r=1 n=1; evidence: campaign status `.pdca/status/issue-514-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-6cfabe7f811e40044dd60905b71d0b807ddfe43e24f39264b47687fa41767f83.md` sha256 `6cfabe7f811e40044dd60905b71d0b807ddfe43e24f39264b47687fa41767f83`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-6cfabe7f811e40044dd60905b71d0b807ddfe43e24f39264b47687fa41767f83.md
2026-12-11T13:30:17Z | DO | revision r1 | attempt 1 | campaign #513 step 5 DO complete (prepared AsAsyncEnumerable on both facades; 27/27 prepared live; server streaming 7/7 each with send-boundary budgets; docs), candidate handed to independent CHECK; counters N=5 r=1 n=1; evidence: campaign status `.pdca/status/issue-513-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-5/check-9ca8fe379bdb7feb6afa05a634e7e80b5dd27ea8620d10921d79285903588795.md` sha256 `9ca8fe379bdb7feb6afa05a634e7e80b5dd27ea8620d10921d79285903588795`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-5/check-9ca8fe379bdb7feb6afa05a634e7e80b5dd27ea8620d10921d79285903588795.md
2026-12-11T14:09:45Z | ACT | revision r1 | attempt 1 | item #513 campaign step 5 accepted+committed (prepared AsAsyncEnumerable streaming both facades; commit 19500070a766ceb718a96631974662dc29fd6388 on collection/milestone-1.1.6-r2/group-7, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-513-campaign.md
2026-12-11T14:08:14Z | ACT | revision r1 | attempt 2 | item #514 campaign step 3 accepted+committed (refusal eligibility parity + downstream NULL-cast semantics + PG pass-through fix; commit 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8, no push/merge/closure); campaign running, next step awaiting planner decision | .pdca/status/issue-514-campaign.md
2026-12-11T14:18:07Z | ACT | revision r1 | attempt 2 | item #514 campaign met finalized (whole-goal CHECK PASS, all eight criteria met, campaign-level retrospective finalized; counters N=3 r=1 n=2/3); completion commit 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8 (lane clean at accepted tip, no new commit); issue #514 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/514; group 8 done (not merged, no push) | .pdca/status/issue-514-campaign.md
2026-12-11T15:25:22Z | DO | revision r1 | attempt 1 | campaign #513 step 6 DO complete (prepared sync entity First/Single; 34/34 prepared live, core 137/137, sharding 11/11, probe 32/32; ordinary failure parity and 0-send guards; server-dialect cardinality unverified pending wslc availability), candidate handed to independent CHECK; counters N=6 r=1 n=1; evidence: campaign status `.pdca/status/issue-513-campaign.md`, handoff `.pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/check-ee31eb83d0cba9b16e95ec1e24d7db56e264d5c32f99f3e673ffa0d3d02df0c3.md` sha256 `ee31eb83d0cba9b16e95ec1e24d7db56e264d5c32f99f3e673ffa0d3d02df0c3`; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/check-ee31eb83d0cba9b16e95ec1e24d7db56e264d5c32f99f3e673ffa0d3d02df0c3.md
2026-12-11T16:16:11Z | ACT | revision r1 | attempt 1 | item #513 campaign blocked finalized (step 6 incomplete; C7 post-dispatch DB I/O overlap and C8 executable plan reuse on first moved call unverified after the evidence budget; steps 1-5 accepted+committed preserved on lane branch collection/milestone-1.1.6-r2/group-7 tip 19500070a766ceb718a96631974662dc29fd6388; step-6 candidate patch .pdca/collection-milestone-1.1.6-r2/items/issue-513/rv1/steps/step-6/candidate-step6.patch preserved uncommitted; campaign-level retrospective finalized; counters N=6 r=1 n=1/3); item #513 incomplete/finalized, group 7 incomplete (not merged, worktree/branch preserved); #513 not closed, no merge/push | .pdca/status/issue-513-campaign.md ## Campaign outcome
2026-12-11T16:18:52Z | DO | revision r1 | attempt pending | merge barrier sequential git merge --no-ff into 1.1.6: groups 1-6 merged with hashes recorded in Groups table; group 8 #514 tip 0890a2d14dd30de694b522fabf69812688427a07 conflicted in src/nextorm.core/PublicAPI.Unshipped.txt, git merge --abort run, sequence stopped, group 9 not attempted, group 7 excluded incomplete; integrated tip at stop 0a7afb53795987fdbacc11e894fc6daea31210fe on branch 1.1.6, main tree clean except untracked .pdca, no merge in progress, no push | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T16:21:45Z | DO | revision r1 | attempt pending | merge barrier resumed under escalation disposition (manual manifest-only resolution): group 8 #514 merged d57f33c7a92552613dcc09b1c1750a33242bb2b6 (parents 0a7afb53795987fdbacc11e894fc6daea31210fe and 0890a2d14dd30de694b522fabf69812688427a07; PublicAPI.Unshipped.txt union base 129 / ours 130 / theirs 133 / resolved 134, no duplicates, signatures unchanged; integrated-tree acceptance of #514 still requires parent integration CHECK); group 9 #516 then conflicted in same manifest at tip 607cd394ce29f33c8449994f5a09ca558eddb655, git merge --abort run, g9 not merged; integrated tip at stop d57f33c7a92552613dcc09b1c1750a33242bb2b6 on 1.1.6, tree clean except untracked .pdca, no merge in progress, no push | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T16:23:23Z | DO | revision r1 | attempt pending | merge barrier group-9 escalation disposition applied: retry confirmed sole conflict in src/nextorm.core/PublicAPI.Unshipped.txt, manual union only (base 129 / HEAD 134 / #516 136 / resolved 141; vs HEAD adds exactly #516 seven, vs #516 adds exactly integrated five, nothing removed or modified, each once); group 9 #516 merged 4e6ab9de992cea9d3239e0149ca165691c84c020 parents d57f33c7a92552613dcc09b1c1750a33242bb2b6 and 607cd394ce29f33c8449994f5a09ca558eddb655; integrated-tree acceptance of #516 and #514 still requires parent integration CHECK; final integrated HEAD 4e6ab9de992cea9d3239e0149ca165691c84c020 on 1.1.6, tree clean except untracked .pdca, no merge in progress, no push | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T16:26:37Z | DO | revision r1 | attempt pending | integration evidence packaged for parent CHECK: integrated candidate 1.1.6 at 4e6ab9de992cea9d3239e0149ca165691c84c020; 8 groups merged (hashes in Groups table), group 7 #513 incomplete and not merged with worktree/branch/commits/patch preserved; evidence note .pdca/collection-milestone-1.1.6-r2/rv1/integration/integration-evidence.md sha256 6e98d83536d69f18f78b0de3919d733e1732cdfcc2c5020cc4fb28c57d1d795d; integration CHECK handoff .pdca/collection-milestone-1.1.6-r2/items/integration/check-a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f.md sha256 a810a0ccf6dcd460105afe98f96de71dab1ec79f2c06c9476d71e94ad5ce3f3f; no verdict, no build, commit or push in this packaging dispatch | .pdca/status/collection-milestone-1.1.6-r2.md
2026-12-11T17:16:15Z | DO | revision r1 | attempt pending | integration regather round 1 adopted by fresh executor session after prior session host-level failure (evidence-only, no product change/commit/push): frozen candidate 1.1.6 @ 4e6ab9de992cea9d3239e0149ca165691c84c020 verified, runs/*.log log-by-log verified and adopted; previous CHECK pinned verbatim {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-1.md", "sha256": "13ed70e7096ef82d6bc9c16f661429b41d578d8e4a32d8e324f6121c742a6445"}; bench-regenerated tracked artifacts restored to HEAD (diff preserved runs/bench-artifacts-restore.patch); fresh integration CHECK handoff .pdca/collection-milestone-1.1.6-r2/rv1/integration/check-a760b78e277b8ad1fa0bdb605added819076c3d3fdd4413b5ffc4748898af9ca.md sha256 a760b78e277b8ad1fa0bdb605added819076c3d3fdd4413b5ffc4748898af9ca; no verdict | .pdca/collection-milestone-1.1.6-r2/rv1/integration/integration-evidence.md
2026-12-11T17:28:42Z | DO | revision r1 | attempt pending | integration regather round 2 evidence appended by executor (evidence-only, no counters, no product change/commit/push): previous CHECK pinned verbatim {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-2.md", "sha256": "50d9f1181f679710a4954e4ac1bed017db6b0b7f33e1480be43bc4f2bbeed7f3"}; integration-git ownership + scratch-clone resolution replay (git-obs2.log, resolution-scope.log), integration-compat baseline subsequence proof (compat-obs.log), 504 strengthened PG probe PASS/PASS, 506 boundary probe zero-executions + controls, 516 explicit-DEFAULT controls 3/3, cached-perf matched pair baseline-vs-HEAD recorded with load/spread (bench-pair-*-r2.log); fresh integration CHECK handoff .pdca/collection-milestone-1.1.6-r2/rv1/integration/check-c3077f5f3fa37f04cb621581a24a6cbaf5fd8ff160e0c3f43ef455f1d59bca0c.md sha256 c3077f5f3fa37f04cb621581a24a6cbaf5fd8ff160e0c3f43ef455f1d59bca0c; no verdict | .pdca/collection-milestone-1.1.6-r2/rv1/integration/integration-evidence.md
2026-12-11T17:32:41Z | DO | revision r1 | attempt pending | integration CHECK round 3 recorded by executor (status/evidence only, no product change/commit/push): parent integration CHECK `not accepted` / pending, sole remaining integration-cached-perf; CHECK report 3 pinned verbatim {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-3.md", "sha256": "f97990da24724f827c1793de81bb3bd73eaa4a86cefe7f836fc5873a6b026c3c"}; measurement-resource blocker recorded (uncontrolled shared-host load loadavg 14.73/11.60 on 8 logical CPUs, cached Error 23.28/71.45 ms > mean difference 2.67 ms, timing ratio inconclusive; 12/12 acceptance 168.4 s ≤ 240 s and rest of integration matrix met/recorded); no third gather/rerun-for-green authorized, resume only on changed measurement availability; candidate 4e6ab9de, rv1, S1, item counters and defect history preserved | .pdca/collection-milestone-1.1.6-r2/rv1/integration/check-report-3.md
2026-12-11T17:36:04Z | ACT | revision r1 | attempt pending | collection ACT outcome recorded `incomplete` (ACT preparation only): accepted goals 8/9 `done` (#501, #504, #505, #506, #507, #512, #514, #516 merged, issues closed), #513 `incomplete` preserved/excluded never merged (worktree/branch/commits/step-6 patch preserved, issue open), parent integration CHECK `not accepted`/pending on sole `integration-cached-perf` measurement-resource blocker, P-01 unmet 8/9, no full completion; non-PASS termination — no cleanup/merge/commit/push, no issue change; collection-level retrospective handoff packaged {"path": ".pdca/collection-milestone-1.1.6-r2/rv1/collection-retrospective/check-a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078.md", "sha256": "a62fae2b45b0492be35d76b51d79b71b721a6be443041cce4db9ca910d2b2078"} (complete check.md + ACT retrospective contract inline, parent-only scope, frozen refs, analysis-only); Lessons learned pending that raw report | .pdca/status/collection-milestone-1.1.6-r2.md §ACT record
2026-12-11T17:38:51Z | ACT | revision r1 | attempt pending | collection ACT finalized `incomplete` (no full completion): accepted goals 8/9 `done` (#501, #504, #505, #506, #507, #512, #514, #516 merged+closed), incomplete item #513 preserved/excluded (worktree/branch/commits/step-6 patch preserved, issue open), pending integration state parent integration CHECK `not accepted`/pending on sole `integration-cached-perf` measurement-resource blocker, P-01 unmet 8/9; collection-level retrospective returned and persisted verbatim in `## Lessons learned` (finalized, closure blocker removed, parent-only scope); non-PASS termination — no cleanup/merge/commit/push, worktrees/branches preserved, #459 untouched | .pdca/status/collection-milestone-1.1.6-r2.md §Lessons learned
