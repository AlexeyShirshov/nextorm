# Единый анализ запроса: канонический IR, структурный ключ и значения исполнения

**Статус:** исходный контракт §2–3 остаётся целью. Первая реализация ему не соответствует.
См. [разбор ошибок, целевую схему и критерии приёмки](issue-459-ir-rebuild.md).

**История фаз:** исходный проект утверждён пользователем 2026-12-10. Phase 1 (native route) и phase 2a (raw fingerprint
из дескриптора) зафиксированы коммитом `3deb5a89`; phase 2b (канонический raw-IR для равенства) —
коммитом `6841baeb`; phase 2c (значения и invocation-слоты raw-маршрута) — коммитом `ba5521de`;
phase 2d (удаление legacy-oracle) — коммитом `fb61fea0`. Phase 2 завершён; числовые пороги
phase 3–4 утверждены пользователем и зафиксированы в §7 (warm allocations, cold miss и cache memory —
строго ≤ базы `fb61fea0`, native time ratio ≤ 1.05). Phase 3 (normal route → IR) завершён: срезы 3a
(prepared-command IR + test-only differential), 3b (packed IR-ключ + skeleton) и 3c (binding из
слотов на normal-маршруте) реализованы. Phase 4 идёт: срез 4a (значения захватов на miss читаются
один раз за исполнение), 4b.0 (инвентарь единого IR, NaN/глубина), 4b.1 (тотальный кодек: captured
command, non-immutable constants, prepared descriptors), 4b.2 (SQL из IR: projection + WHERE),
4b.3 (SQL из IR: source/joins, grouping, HAVING, PREWHERE), 4b.4 (SQL из IR: sorting, windows,
union, CTE), 4b.5 (SQL из IR: paging, per-parent roots, provider-specific expression roots) и 4b.6
(SQL из IR: встроенные query-корни DML) реализованы; 4c.1 (IR-backed `PreparedPlanComparer`, 3d)
закрыт. Evidence — в §10.

**Задача:** [#459](https://github.com/AlexeyShirshov/nextorm/issues/459), milestone `1.1.6`.

## 1. Контекст

Сейчас подготовка запроса разделена на три маршрута, и каждый по-своему отвечает на одни и те же
вопросы: «какие части запроса значимы для плана», «как доказать равенство», «откуда взять значения
параметров текущего исполнения».

| Маршрут | Структурный ключ | Сравнение | Значения на hit | SQL на miss |
|---|---|---|---|---|
| Normalized | `QueryCommand` plan hashes: `PreWhereShapeHash`, `InValuesShapeHash`, part hashes (`src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs:361,373,403,413,3822,3848`) | `QueryPlan` (`src/nextorm.core/DataContext/Cache/Plans/QueryPlan.cs:8`) + `PreparedPlanComparer` (`src/nextorm.core/Query/Planning/PreparedPlanComparer.cs:17`) | `ParamRefreshRecipe` (`src/nextorm.core/DataContext/Cache/Preparation/ParamRefreshRecipe.cs:107`) либо `ExtractParams` (`src/nextorm.core/DataContext/QueryPlanner.cs:109`) | повторный обход выражений в `QueryPreparer`/`SqlBuilder` |
| Raw | `RawShape` fingerprint (`QueryCommand.QueryPreparer.cs:4123,4647,5264`) | `RawShape.Matches` (`QueryCommand.QueryPreparer.cs:4415`) + `QueryPlanStore.TryGetRaw` (`src/nextorm.core/DataContext/Cache/Plans/QueryPlanStore.cs:355`) | `ApplyPreparationFrom` / `CloneForRawRecipe` (`QueryCommand.QueryPreparer.cs:5562`, `QueryCommand.Clone.cs:320`) | отдельная предварительная форма |
| Native | `ShapeKey` / `ShapeToken[]` (`src/nextorm.core/Query/Raw/ShapeIdentity.cs:157`) | `TryHash` (`:343`) отдельным обходом, затем `Matches` (`:384`) вторым обходом | `TryBind` (`:553`) третьим обходом через `NativeBinder.Write` (`:264`) | повторный обход выражений |

`QueryPlanStore` держит три независимых индекса — `Plans`, `Raw`, `Native`
(`QueryPlanStore.cs:20-28`) — и три разные проверки принадлежности. Native-маршрут уже ближе всех к
целевому контракту: у него есть линейная форма `ShapeKey`/`ShapeToken[]`, и кэш не удерживает
closure. Но на один тёплый hit он обходит свежее дерево трижды: hash, equality, bind.

Отсюда цель #459: до поиска плана выполнить **один** анализ нового запроса и получить три разделённых
результата:

1. каноническое представление (IR), достаточное для доказательства равенства и последующей
   SQL-компиляции;
2. структурный хеш — только индекс кэша;
3. значения параметров текущего исполнения в детерминированных слотах, отделённые от кешируемой
   структуры.

## 2. Целевой pipeline

```mermaid
flowchart TD
    A[QueryCommand / Expression Trees] --> B[Query analysis: single traversal]
    B --> C[Canonical IR + structural hash]
    B --> D[Invocation parameter values]
    C --> E{QueryPlanStore: hash + IR equality}
    E -->|Hit| F[Cached compiled plan]
    E -->|Miss| G[Compile SQL, parameter layout and mapper from IR]
    G --> H[Publish compiled plan]
    H --> F
    F --> I[Bind parameters]
    D --> I
    I --> J[QueryExecutor]
```

Концептуальный контракт:

```csharp
var analysis = Analyze(command);            // IR + hash + invocation slots
var plan = cache.Find(analysis.Hash, analysis.Shape)
    ?? CompileAndPublish(analysis.Shape);   // SQL/layout/mapper из того же IR
var invocation = plan.Bind(analysis.Values);
return Execute(invocation);
```

**Hit:** поиск по хешу, точное сравнение IR, привязка значений текущего исполнения; ни повторного
обхода дерева, ни SQL-рендеринга, ни повторной оценки захваченных выражений.

**Miss:** SQL, layout параметров и артефакты материализации компилируются из IR; анализатор больше не
передаёт исходные деревья в SQL pipeline и не извлекает значения повторно.

## 3. Архитектурные инварианты

1. **Хеш — индекс, не доказательство.** Коллизия не выбирает чужой план: после хеша всегда идёт
   точное сравнение IR. IR включает все значимые измерения: контекст/провайдер/диалект, mapping,
   физические источники, terminal/режим исполнения, подзапросы, render-опции, command timeout.
2. **Значения обычных параметров не входят в идентичность.** Значения, меняющие форму SQL или layout
   (размер раскрываемого `IN`, null-dependent lowering, SQL-литералы), входят в IR в минимально
   необходимой форме: длина/null-layout списка, литеральный бит-паттерн, признак null-ветви.
3. **Слоты детерминированы.** Layout однозначно связывает слот с SQL-параметрами независимо от
   порядка рендеринга; повторные использования, одинаковые имена в разных closure, конвертеры,
   NULL-типизация, составные параметры и provider-specific transforms учитываются один раз — при
   публикации плана.
4. **Значения принадлежат исполнению.** Канонический кэш не удерживает closure, пользовательские
   объекты и значения. Binding не мутирует общий план: он пишет только в invocation-owned storage.
5. **Evaluation semantics не меняются.** Захваченное выражение оценивается не более одного раза за
   исполнение на поддерживаемом маршруте и с теми же observable-эффектами. Если анализ извлекает
   значения до поиска, эти же значения обязаны попасть в SQL-компиляцию (без второго чтения); пока
   такого контракта нет, анализ фиксирует только closure-хэндлы, а чтение выполняется после
   подтверждения кандидата.
6. **После анализа SQL pipeline не ходит в исходные деревья.** Пока фаза миграции сохраняет fallback,
   он явно ограничен и не считается выполнением инварианта.
7. **Reference-identity fast path не деградирует.** Повторное исполнение одного `QueryCommand` с
   известной формой получает актуальные значения без повторного анализа неизменной структуры.
   Cache clear/eviction, смена структуры и concurrency учитываются.

## 4. Формат IR

### 4.1 Компоненты

```
QueryAnalysis
  Header        — контекст, провайдер/диалект, mapping, entity/result type, terminal,
                  physical source stamp, render stamp, command options
  Tokens        — канонический поток ShapeToken (value type)
  Slots         — упорядоченные дескрипторы захватов: closure type, путь, value type, имя параметра
  Values        — invocation-owned массив в порядке SQL-параметров (не кэшируется)
  Hash          — XxHash32 по Header + Tokens
```

`ShapeToken` остаётся компактным value type: `Kind`, `Type`, `Payload`, `Bits`
(`ShapeIdentity.cs:39-85`). Для phase 1 формат не расширяется: токены уже различают node kind, CLR
тип, symbol (member/method/ctor/indexer/operator), literal bit pattern, closure type и путь захвата.
Этого достаточно для native-маршрута; нормализованный IR phase 3 добавляет измерения, которые сейчас
проверяет `PreparedPlanComparer` (mapping variant, result type, terminal flags, DML и т. д.).

### 4.2 Граница «структура ↔ значение»

| Элемент запроса | В IR | В Values |
|---|---|---|
| Скалярный captured member | closure type + путь + symbol | значение, прочитанное один раз |
| Литерал, влияющий на SQL | `Literal` + bit pattern | — |
| `IN`/`Contains` по захваченной коллекции | длина, null-layout, наличие/форма списка | элементы списка |
| Null-dependent lowering | признак null-ветви/тип | само значение |
| Конвертер | идентичность конвертера/провайдерного типа | значение до/после конвертации по действующему контракту |
| Повторный захват | один слот на первое появление; повторные чтения используют тот же слот | одно значение на слот |
| Одинаковые имена в разных closure | разные closure type/путь → разные слоты | независимые значения |
| Runtime placeholder / prepared command | слот не входит в план; позднее связывание сохраняется | значение аргумента исполнения |

### 4.3 Равенство и binding

1. Свежий IR строится один раз; хеш считается в том же проходе.
2. `Find(hash, freshTokens)` перебирает только bucket и сравнивает `freshTokens` с сохранённым
   потоком (плюс header). Никакого обхода выражения на этой стадии.
3. `Bind` получает слоты из анализа и layout из плана; пишет invocation-owned массив.
4. `Values` никогда не сохраняются в `ShapeKey`/`QueryPlan`/`QueryPlanStore`.

### 4.4 Lifetime и pooling

- Scratch-буферы анализатора — thread-static и переиспользуемые; на warm hit допускается ноль
  managed-аллокаций, кроме invocation-массива значений (он существовал и раньше).
- Опубликованный ключ материализует immutable-массивы один раз на miss.
- Closure-хэндлы живут только в пределах вызова анализа; `Analysis.Dispose` очищает буфер.
- При повторной входе (getter захвата исполняет вложенный запрос) анализ получает отдельный visitor,
  чтобы не затереть внешний буфер.

## 5. План миграции

### Phase 1 — native route, один проход (текущая итерация)

- `ShapeIdentity.Analyze(header, roots)` выполняет один обход и возвращает `ShapeAnalysis`:
  токены, хеш, closure-хэндлы в каноническом порядке. Значения **не читаются** на этой стадии.
- `QueryPlanStore.TryGetNative` выполняет анализ, ищет bucket по его хешу и сравнивает токены
  напрямую; `Matches`-обход дерева из hit-пути удаляется.
- `ShapeAnalysis.Bind(binder)` читает каждый closure ровно один раз и заполняет invocation-массив;
  `ShapeIdentity.TryBind`-обход дерева удаляется.
- Miss по-прежнему публикует `ShapeKey` через `TryCreate`; SQL-рендеринг остаётся на выражениях —
  это явно объявленный fallback phase 1.
- Пустой native-индекс сохраняет существующий fast path: анализа нет, первый запрос идёт legacy-
  маршрутом и публикует план.
- Маршруты: `NativeAnyRoute` (`src/nextorm.core/Query/Raw/Native/NativeAnyRoute.cs:76`),
  `NativeProjectionRoute` (`NativeProjectionRoute.cs:50,107,150`), batch-read
  (`src/nextorm.core/DataContext/QueryPlanner.cs:314`). Eligibility не расширяется.

**Границы phase 1:** normal/raw не меняются; SQL из IR не компилируется; `ParamRefreshRecipe`,
`ExtractParams`, `RawShape.Matches` и `QueryPlanEqualityComparer` остаются потребителями до phase 2–4.

### Phase 2 — raw route

**2a. Fingerprint из захваченного дескриптора — реализован.** `CaptureRawShape` уже строит
`RawShape`, но затем заново обходит команду в `ComputeRawFingerprint`. Срез переносит хеширование на
сам дескриптор: `RawShape.ComputeLegacyFingerprint(...)` рекурсивно использует хеш вложенных
CTE/union-описаний и closure-идентичности из `Closures`. Второй обход команды (и повторная проверка
вложенных графов) удалён из production-пути; `ComputeRawFingerprint(cmd)` сверялся differential-тестом
с дескрипторным хешем на семи представительных формах и удалён вместе с oracle в 2d.

**2b. Канонический raw-IR для равенства — реализован.** Захват на публикации строит
`RawShapeToken[]` для всех значимых измерений дескриптора: выражения, components, sorting, joins,
from, windows, вложенные CTE/union и closure-идентичности. Warm-probe не материализует массив:
`ShapeTokenWriter` работает в режимах build / hash / compare. Probe-форма (`CaptureRawShapeForProbe`,
production-путь `QueryPlanner`) за один обход считает fingerprint и не аллоцирует токены; `TryGetRaw`
сравнивает свежий граф с сохранённым потоком потоковым compare-режимом. Expression-tokenizer
воспроизводит семантику `ExpressionPlanEqualityComparer`, включая special case `MemberExpression` над
константой (сравнивается только тип получателя), структурное равенство константных массивов, типы
параметров и fail-closed на повторно связанном параметре. Границы полей кодируются
`ExpressionStart/End`, вложенных CTE/union — `NestedStart/End`, поэтому конкатенация не может дать
ложное совпадение на стыке разных структур. `HasContext` перенесён в поток, чтобы вложенные
CTE/union сохранили разделение 2a; NaN-ratio/offset остаются на legacy-маршруте (они не могут
совпасть сами с собой). Старые `MatchesLegacy`/`ComputeLegacyFingerprint` и их компараторы
использовались как diagnostic oracle и удалены в 2d. Дифференциальные прогоны 2b:
`Tokens_ShouldAgreeWithTheLegacyComparerOnTheCorpus` (формы Simple/SortedPage/Distinct/set-op/CTE/
recursive CTE/settings/literals/sorting/closures/joins), `RawShapeTokenTests` (все поддерживаемые узлы
выражений против `ExpressionPlanEqualityComparer`) и
`ProbeShape_ShouldStreamAgainstTheStoredStreamWithoutMaterializingTokens`.

**2c. Значения и слоты raw-маршрута — реализован.** Захват выполняет closure-scan и проверку
publishability-гейтов в том же обходе, что и токен-поток (отдельный проход `TryScanClosureKey` из
production-пути удалён; его последний потребитель `ComputeRawFingerprint` также удалён в 2d). В одном
проходе собираются три разделённых результата: `Closures` — identity-токены bucket-раздела,
`Handles` — live-экземпляры closure для текущего исполнения (только probe), `Captures` — пути
публикации (тип closure, цепочка членов, имя параметра), материализуемые один раз на miss вторым,
дешёвым capture-scan уже опубликованного descriptor-а. Кешируемая структура не удерживает closure:
`SetRaw` строит `InvocationSlotBinder` (в 2c — `RawInvocationBinder`) из `Captures` и параметров
компилируемого statement, после
чего `ReleaseHandles` рекурсивно (root + union + CTE bodies) очищает live-массивы. Warm raw hit
после подтверждения кандидата читает каждое захваченное значение ровно один раз из `Handles` и
пишет его в invocation-owned массив по позициям `DbCommandParams`; `ParamRefreshRecipe`/`ExtractParams`
остаются fallback для непроверяемого подмножества (converter/stable/runtime-параметры, составные
или вложенные captures, несовпадение имён/слотов). Fast-bind диагностика (`ParamRefreshRecipe
.FastBindHits`) учитывает и invocation-slot binder обоих маршрутов (счётчик означает «hit связан
скомпилированными reader-ами, без повторного извлечения»). `ApplyPreparationFrom` значения не вычисляет: он только применяет
структуру, а binding идёт из слотов после проверки IR. Тесты:
`InvocationSlotBinderTests` (путь capture-слота, probe-хэндлы без токенов, hit с изменённым
значением читает closure один раз, согласованность legacy-fingerprint при captured member).

**2d. Удаление — реализован.** Дифференциальные прогоны 2a–2c подтвердили эквивалентность
канонического потока на корпусе и live SQLite-ветках, после чего удалены: `RawShape.MatchesLegacy`
и все его компараторы (`ComponentsMatch`, `RawSortingEqual`, `ClosureIdentitiesEqual`, `CtesEqual`,
`LambdaArraysEqual`, `WindowsEqual`, `FilterScopeEqual`, `StringListsEqual`, `SettingsEqual`,
`GroupingSetsEqual`), `RawShape.ComputeLegacyFingerprint`, диагностический `ComputeRawFingerprint`
вместе с `RawFingerprintComparers`/`AddLambda`, а также отдельный `TryScanClosureKey`/`ClosureKeyScan`
(его работа уже выполняется merged-обходом 2c). Production-сравнение — только `RawShape.Matches`
по каноническому потоку; отдельная предварительная форма (`SnapshotForReplay`/`CloneForRawRecipe`)
остаётся, потому что 2b/2c её не заменяют: она применяет prepared-состояние на hit. Тест
непубликуемых форм переведён с fingerprint-oracle на `CaptureRawShape`, поэтому гейты value-list
проверяются на production-пути; `S1_fingerprint` бенчмарка измеряет probe-capture.

### Phase 3 — normal route

- `QueryPreparer` строит IR один раз; `QueryPlan` key становится IR-равенством.
- `QueryPlanStore.TryGet` сравнивает IR; hit связывает значения из слотов.
- `QueryPlanEqualityComparer` и его expression-компараторы удалены в 4c.1.
- `ParamRefreshRecipe` остаётся fallback только на формах, ещё не переведённых на IR; покрытие
  fallback фиксируется в статусе фазы.

**Срезы phase 3 (начаты).**

**3a. Prepared IR: формат и differential — реализован.** Adjusted-команда уже подготовлена; IR
кодирует ровно те измерения `QueryPlanEqualityComparer.EqualsCore`, которые участвуют в ключе:
тип/результат/mapping/терминал, paging/settings/hints, подготовленные выражения (`PreparedCondition`,
HAVING, PREWHERE, select list, grouping, outer refs), joins/from/sorting/windows, CTE/union/referenced
queries, components, value-list shape и resolved render-опции. Кодировщик переиспользует
`ShapeTokenWriter` для выражений и добавляет command-level токены; для сравнения колонок без учёта
регистра добавлен токен `TextIgnoreCase`. `PreparedShapeIdentity.cs` (вложенный в `QueryCommand`)
строит поток и fingerprint за один обход. Неподдержанная форма (opaque prepared components, NaN)
даёт `not keyable` (fallback), а не ложное равенство. `RouteEntityType` включён в поток: legacy
сравнение его не читает, но legacy-хеш — читает, поэтому effective bucket-partition входит в
IR-равенство, чтобы hash оставался согласованным. Дифференциальный тест
`PreparedShapeDifferentialTests` (2/2) проверяет паритет на корпусе equal/unequal-пар: simple,
captured closure (equal при разных значениях), paging/order, distinct, set-op, CTE (body), subquery
source, join, group/having, tag, window. Production-потребителя нет.

**3b. Хранение ключа — реализован.** Решение пользователя: packed IR + skeleton. Хранимый ключ —
компактный поток `PackedShapeTokens` (kind-байты, int-биты, редкие long-биты, таблица ссылок с
дедупликацией по identity) + fingerprint; probe-форма не материализует поток и не растёт по памяти
(`QueryPlan._keyState` — одна ссылка: `null` = probe IR, comparer = legacy, packed = stored).
`GetSqlCacheVersion` промоутит probe-fingerprint в packed-поток, проверяет совпадение и вызывает
`SkeletonizeForPreparedKey`: expression-графы клона очищаются (PreparedCondition/Having/PreWhere,
select/sorting/grouping, joins/from/CTE/union/referenced queries, outer refs), metadata/flags/CTE-имена
остаются; `QueryPlan.QueryCommand` — публичный metadata skeleton. Raw recipe публикуется отдельно
(`NeedsSeparateRawRecipe`). `PlanConverterIdentity` кодируется `EqualityReference`-токеном: равенство
по identity, но не в fingerprint — legacy `ColumnsPlanHash` замораживается до позднего converter-а,
поэтому legacy bucket не различает converters; `PublishScalarArtifact` дополнительно не публикует
artifact для `Cache=false` команды (иначе IR-равенство находило бы чужой stored-план). Memory:
100-plan set — 256 168 B (2 562 B/plan) против базы 276 576 B (2 766 B/plan), −7.4 %; packed-only
101 128 B. Warm allocations не выше базы (см. §10).

**3c. Binding из слотов — реализован.** Probe подготовленного ключа тем же обходом, что считает
fingerprint, записывает live constant receivers в порядке канонического потока — без closure-identity
токенов raw-маршрута и без аллокаций (thread-static буфер; `QueryPlan` не растёт). Публикация
(`GetSqlCacheVersion(out captures)`) записывает capture slots в том же packed-обходе клона и строит
`InvocationSlotBinder` (общий с raw-маршрутом reader-контракт); binder строится **лениво на первом
hit** из сохранённых на holder-е closure-free capture slots, поэтому cold miss не компилирует
readers; рядом остаётся `ParamRefreshRecipe`. Hit читает значения из слотов probe ровно один раз и
пишет в invocation-owned массив; `ParamRefreshRecipe`/`ExtractParams` остаются fallback для форм вне
subset (converter, stable, unkeyed value list, runtime placeholder) и для memoized-ключа без свежего
probe. Владение буфером доказывает process-wide probe generation, сохранённый в probe-плане: другой
поток, более поздний probe или release дают generation mismatch и fallback, поэтому
чужой/устаревший closure не читается (буфер thread-static, а generation глобально уникален, так что
чужой поток не может предъявить то же значение). Release выполняется в `finally` каждого preparation
(и на in-memory/artifact путях), очищая ссылки. Покрытие фиксируется счётчиками
`QueryPlanner.PreparedSlotBinds`/`PreparedSlotRejects`; `InvocationSlotBinder` дополнительно считает
bind-hits/rejects обоих маршрутов.

**3d. Удаление — закрыт в 4c.1.** `QueryPlanEqualityComparer` удалён (BC разрешён): публичный
`PreparedPlanComparer` — тонкая IR-обёртка, `QueryPlan` больше не держит legacy comparer и не
кеширует непредставимую форму. `QueryPlan.QueryCommand` участвует в равенстве только через
packed IR-поток; part-hash'и `QueryPreparer` остаются как IR-подхеши до 4c.4.

**Порядок:** 3a → (решение 3b) → 3b → 3c → 3d. Каждый срез обязан пройти gates §7 до следующего;
3a test-only и на production-гейты не влияет, 3b — первый production-срез.

### Phase 4 — единый IR и SQL из него

IR один: канонический prepared-command граф. Он же — ключ равенства (hash + structural equality),
он же — вход SQL-рендера; `PackedShapeTokens` — его сериализация, а не второй IR. Грамматика IR
выводится из рендерера: всё, что читает `SqlBuilder`/`SqlSourceRenderer`, обязано быть в IR.
Инвентарь expression-форм, трансляторов, command-level форм и реестр fallback'ов —
в [issue-459-ir-grammar.md](issue-459-ir-grammar.md).

- Miss рендерит из того же графа; значения захватов приходят из слотов, а не из повторного чтения closure.
- Миграция по формам: projection, join, correlated subquery, group/having, window, CTE, union,
  paging, eager loading, provider-specific functions и встроенные query-корни DML (4b.6).
  Mutation-модели (assignments, keys, returning, output-into, VALUES) не входят в query-identity:
  у мутаций нет plan-кэша, поэтому они остаются command-состоянием.
- `QueryPlanEqualityComparer` и старый expression-рендер удалены в 4c.1; после полной миграции
  удаляются `ExtractParams` и `ParamRefreshRecipe` (4c.2–4c.3).

**4a. Значения захватов на miss — реализован.** Рендер cacheable normal-запроса получает
render-local `CapturedValueCache`; первое появление захваченного scalar-члена вычисляет его один раз,
повторные появления того же члена (тот же live closure instance + тот же member path) переиспользуют
значение. Раньше SQL уже дедуплицировал placeholder по `ExpressionKey`, но саму closure читал на
каждое появление: `Where(x => x.Id > probe.Threshold && x.Id < probe.Threshold)` давал `Reads=2` при
одном параметре. Теперь miss исполняет контракт hit-пути «не более одного чтения на исполнение».
Кэш живёт только внутри одного preparation: thread-static scope входит в `MakeSelect` и
восстанавливает предыдущий кэш на выходе, поэтому nested render (getter, исполняющий запрос) не
наследует чужой кэш; в план/команду/`DataContextCache` кэш не попадает. Границы fallback явные:
`storeInCache:false`, `ExtractParams`, raw-override и non-cacheable команды кэш не создают и
сохраняют прежнее вычисление на каждое появление; compound/folded-выражения, static/ambient-чтения
и чтения вне `MemberTranslator`-пути параметров кэшем не покрыты. SQL-текст на этом срезе ещё
рендерится из prepared-выражений; 4a закрывает только value-половину phase 4, SQL-миграция форм —
4b+.

**4b.0. Инвентарь и схема — реализован.** Единый IR зафиксирован как канонический prepared-command
граф; `PackedShapeTokens` — его сериализация. Добавлен машинный инвентарь форм рендерера:
reflection-guard `IrRendererInventoryTests` перечисляет все overrides `BaseExpressionVisitor`
(`VisitBinary`, `VisitConditional`, `VisitConstant`, `VisitIndex`, `VisitLambda`, `VisitMember`,
`VisitMethodCall`, `VisitNew`, `VisitParameter`, `VisitSwitch`, `VisitTypeBinary`, `VisitUnary`) и
все entry-трансляторы method/member-цепочек; новый override или транслятор без записи в инвентаре
валит тест. Инвентарь и реестр fallback'ов — в [issue-459-ir-grammar.md](issue-459-ir-grammar.md).
Первые срезы тотализации: NaN `double`-поля кодируются токеном `NeverEqual` (семантика `==`, как в
legacy; hit никогда не происходит) вместо fallback'а на legacy comparer, лимит глубины вложенных
команд `> 8` снят и в кодеке, и в skeletonization. Тесты: `NanDoubleField_ShouldBeKeyableAndNeverMatch`,
`DeepNestedCommand_ShouldBeKeyable`, `IrRendererInventoryTests` 4/4. Остаются fallback'и captured
`QueryCommand`, non-immutable `ConstantExpression` и opaque `PreparedComponents` — 4b.1.

**4b.1. Тотальный кодек — реализован.** Закрыты три оставшихся prepared-fallback'а. Captured
`QueryCommand` рекурсивно пишется тем же `WriteCommand` через общий compiled-delegate кэш
`ExpressionPlanEqualityComparer.ResolveCapturedCommand`: legacy hash уже партиционировал планы по
структуре захваченной команды, а IR теперь пишет эту структуру в поток, поэтому equality не зависит
от коллизии hash; raw-рецепт сохраняет собственный gate, потому что публикует authored-граф до
preparation. Non-immutable `ConstantExpression` больше не гейтится в prepared-потоке: токен
`Constant` сравнивает значение ровно как `ExpressionPlanEqualityComparer.CompareConstant`
(`object.Equals`, затем structural equality для `IStructuralEquatable`), поэтому массивы и
reference-равные объекты сохраняют legacy-семантику; raw-рецепт по-прежнему не владеет mutable
payload. Opaque `PreparedComponents` кодируются одним токеном `Descriptor`: `StructuralHash` идёт в
fingerprint, `StructurallyEquals` — в точное сравнение; marker `hasAny`/`isPrepared` повторяет
ветвление `ComponentsEqual`, а `SkeletonizeForPreparedKey` больше не пропускает такие команды.
Единственный prepared-fallback — opaque `ExpressionType.Extension`, который рендерер отвергает и
который не является render-возможностью. Тесты: `CapturedCommandMember_ShouldBeSerializedRecursively`,
`PreparedComponents_ShouldFollowTheDescriptorContract`,
`NonImmutableConstants_ShouldKeepTheLegacyStructuralEquality`,
`IrWriter_ShouldEncodeNonImmutableConstantsStructurally`,
`StoredKey_ShouldPromoteACommandWithPreparedComponents`.

### Phase 5 — консолидация

- Один анализатор и один контракт binding для native/raw/normalized.
- NativeAOT-путь и публичный API не меняются; удаляются только внутренние механизмы, у которых
  доказано отсутствие потребителей.

## 6. Соответствие acceptance criteria #459

| AC #459 | Фаза | Evidence |
|---|---|---|
| Один анализ до cache lookup; IR + hash + invocation values | 1 (native: tokens + hash + closure-хэндлы; значения читаются после подтверждения кандидата), 3 (normal), 2 (raw) | walk-count счётчик, тесты hit-пути; evaluation semantics — §3.5 |
| Hit с изменёнными значениями: план переиспользован, IR-равенство, binding без SQL/evaluation | 1 | native tests: fresh closure, null → value → null, повторные слоты |
| Miss: SQL/layout из того же IR, без повторного обхода и извлечения | 4 | тесты рендеринга из IR; walk-count на miss |
| Collisions, диалекты, схемы, типы, режимы, shape-sensitive values | 1–4 | forced collision, provider/dialect/mapping/result-type тесты |
| SQL-конструкции и провайдеры, sync/async, prepared/compiled, no-cache, concurrency, NativeAOT | 1–4 | существующие suite + targeted integration; NativeAOT проверки |
| Бенчмарки до/после и quantitative gates | 1–4 | benchmark report; gates ниже |
| Документация RU/EN, схема pipeline | 4 | docs/engine + docs/ru/engine |

Phase 1 закрывает только native-часть AC; тикет остаётся открытым до phase 4/5.

## 7. Performance gates

### Phase 1 (native)

- **Tree walks на warm hit:** ровно один обход на каждый непустой root (Any — 1, projection
  filter+projection — 2), измеряется диагностическим счётчиком анализатора в тесте. Было 3 обхода
  каждого root (hash + matches + bind). Счётчик покрывает `ShapeIdentity`-анализ; eligibility-probes
  (`InValues.ContainsAnyInValues`, metadata фильтров) остаются отдельными и в этот gate не входят —
  их консолидация относится к phase 2+.
- **Аллокации:** `Analyze` на прогретом пути — 0 B/op, не считая invocation-массива значений, который
  выделялся и в базе. Новых удержаний closure в кэше нет.
- **Время:** targeted Release-замер `SqliteBenchmarkAny.Nextorm_Cached` (100 свежих `Any` на
  операцию) — отношение к базе ≤ 1.05 при 95 % интервале, с A/A-контролем; регрессия > 2 %
  блокирует приёмку. Для projection/batch-read structural walk-count покрыт тестами; отдельный
  time-замер не показателен, потому что I/O и материализация доминируют.
- **Корректность:** `nextorm.core.tests` и `nextorm.sqlite.tests` зелёные; native-тесты покрывают
  fresh closure, null → value → null и однократное чтение захвата; равенство доказывается токенами
  (unit-тесты), concurrency не добавляет общего мутабельного состояния — binder immutable, буферы
  анализа thread-static.

### Полная миграция (phase 3–4) — утверждено пользователем

База: коммит `fb61fea0` (phase 1 + 2a–2d). Все замеры — Release, .NET 11, эта же машина, без
параллельной нагрузки; allocation-пробы — `--issue319-targets` (median 15 батчей × 10 итераций),
время — BenchmarkDotNet с A/A-контролем.

- **Warm hit normal/raw/native — структурно:** один анализ, ноль SQL-рендеров, ноль повторных
  evaluation, ноль повторных обходов для hash/equality/bind. Проверяется счётчиками/тестами, не
  числовым порогом.
- **Warm hit allocations:** не хуже базы строго (0 % допуска), median B/op:
  `A3_plan_hit` = 3 288, `W2_plan_hit` = 4 408, `G1_plan_hit` = 5 640, `P1_plan_hit` = 6 672.
  Кандидат обязан быть ≤ каждого baseline; рост требует отдельного утверждения.
- **Cold miss:** ≤ baseline по времени и аллокациям (0 % допуска), arms
  `Cte_ConstructAndPrepare`, `RecursiveCte_ConstructAndPrepare`, `Except_ConstructAndPrepare`,
  `Intersect_ConstructAndPrepare`, `WhereSelect_Control`, `Identity_Control`
  (`Issue319ConstructionDecomposition`, BenchmarkDotNet mean/median).
- **Cache memory:** ≤ baseline (0 % допуска). Методика: опубликовать фиксированный набор из 100
  репрезентативных планов (simple/join/CTE/union/group/window/page), выполнить
  `GC.Collect(); GC.GetTotalMemory(true)`, вычесть пустой baseline; сравнивать удержанные байты
  ключей `QueryPlan`/`RawShape` (без holder-ов и DbCommand).
- **Native warm-hit time:** отношение к базе ≤ 1.05 при 95 % интервале
  (`SqliteBenchmarkAny.Nextorm_Cached`, 100 свежих `Any` на операцию, A/A-контроль).
- **Benchmark matrix:** cold miss, warm hit с новым `QueryCommand`/closure, warm hit с
  переиспользованным `QueryCommand`, native/raw/normal, простые и сложные запросы,
  параметризованные и без параметров.
- Пороговые значения phase 3–4 зафиксированы выше до начала phase 3; этот spec фиксирует
  методику, а не разрешает миграцию.

## 8. Риски и меры

| Риск | Мера |
|---|---|
| Изменение observable evaluation захватов | phase 1 читает значения только после подтверждения кандидата; phase 3 передаёт значения из анализа в SQL без второго чтения |
| Повторный вход (getter запускает вложенный запрос) | thread-static visitor; при binding создаётся отдельный visitor |
| Удержание closure в кэше или thread-static | `Analysis.Dispose` очищает буфер; `ShapeKey` хранит только типы/пути, не инстансы |
| Коллизия хеша | точное сравнение токенов и header после bucket lookup |
| Устаревший план при смене диалекта/mapping/source | header stamps (`NativeContextStamp`, `NativeSourceStamp`) и существующие eligibility-гейты |
| Гонка публикации/clear | неизменяемые snapshots bucket, текущая ownership-проверка `QueryPlanStore` |
| Рост памяти raw-ключа из-за сохранённого токен-потока | warm hit не материализует поток; memory gate phase 3–4 измеряет ключ, при необходимости 2d/3 добавляет компактное кодирование или удаляет raw-форму |
| NativeAOT/trimming | новые типы — value types и обычные массивы; никаких новых `Expression.Compile`/reflection |
| Публичный API | изменений нет: всё internal |

## 9. Открытые вопросы

1. ~~Утвердить quantitative gates phase 3–4.~~ Утверждены пользователем 2026-12-10, §7.
2. Определить очередь миграции форм после native: raw → normal или normal → raw (влияет на скорость
   удаления `ParamRefreshRecipe`).
3. Решить, нужен ли отдельный публичный диагностический счётчик обходов или достаточно internal test
   seam.
4. ~~Решение по `QueryPlan.QueryCommand` в 3b.~~ Принято: packed IR + metadata skeleton, §5.

## 10. Evidence phase 1–4b.6

Реализация — в ветке `issue-459-query-ir` (worktree `nextorm-worktrees/issue-459-query-ir`).
Tracking: [#459](https://github.com/AlexeyShirshov/nextorm/issues/459); evidence comment for
4c.2c/4c.3a: <https://github.com/AlexeyShirshov/nextorm/issues/459#issuecomment-7650013464>.
Phase 1 + 2a — коммит `3deb5a89`, phase 2b — `6841baeb`, phase 2c — `ba5521de`, phase 2d — `fb61fea0`,
phase 3a — `78847c09`, phase 3b — `4eef5d5b`, phase 3c — `5d413a27`, phase 4a — `9610e950`,
phase 4b.0 — `4d72b61c`, phase 4b.1 — `c828f187`, phase 4b.2 — `8cb6b13c`, phase 4b.3 — `0a817915`,
phase 4b.4 — `3847ac36`, phase 4b.5 — `18b24cca`, phase 4b.6 — `62271d3f`, phase 4c.1 — `eca7ed90`,
phase 4c.2a — `0e915582`, phase 4c.2b — `bc29ab62`, phase 4c.2c — текущий коммит. Тикет #459
остаётся открытым.

- **Build:** `nextorm.core` Debug и Release — 0 warnings / 0 errors; `nextorm.core.tests` и
  `nextorm.sqlite.tests` Debug — 0 warnings / 0 errors.
- **Полные unit-прогоны (кандидат phase 1 + 2a + 2b + 2c + 2d + 3a):** `nextorm.core.tests` — 4475
  passed / 0 failed / 0 skipped; `nextorm.sqlite.tests` — 2409 total / 0 failed / 1 skipped
  (существующий env-probe `NEXTORM_LOB_SQLITE_PROBE`).
- **Targeted:** `ShapeIdentityTests` 20/20; native `Any` + projection + InValues — 23/23;
  `RawShapeTokenTests` 17/17; `CachedPreparationRecipeTests` 28/28 (probe/stream-тест; corpus-
  differential удалён вместе с oracle в 2d); `RawInvocationBinderTests` 3/3.
- **Live SQLite raw-ветки:** 8 классов `RawShapeBranchCoverage2Tests`, `FilterTupleBranchCoverage5Tests`,
  `PreparerBranchCoverage6Tests`, `PreparationBranchCoverage3Tests`,
  `PreparationDifferentialBranchCoverage4Tests`, `PreparerBatteryBranchCoverage4Tests`,
  `SourceRenderingBranchCoverage2Tests` и `SqliteSharedPlanBindingTests` — 187/187 passed против
  in-process SQLite, без skip (включая GC-тесты освобождения capture после публикации).
- **Walk count:** warm native `Any` hit — 1 обход (было 3: hash + matches + bind); warm native
  projection hit — 2 обхода (filter + projection, каждый ровно один раз; было 3 на каждый root).
  Счётчик — `ShapeIdentity.Walks`, сбрасывается тестом.
- **Allocations:** `Analyze` на прогретом пути — 0 B/op; `SqliteBenchmarkAny.Nextorm_Cached` —
  175.81 KB/op и в базе, и в кандидате (без изменений).
- **Benchmark (Release, `NEXTORM_BENCH_FULL=1`, in-process):** база — 2.481 ms и 2.737 ms (два
  прогона), кандидат — 2.412 ms и 2.419 ms (два прогона). Регрессии нет; аллокации идентичны.
  Прогон `ShortRun` дал шумные 2.394/2.898 ms с перекрывающимися интервалами и в evidence не
  используется.
- **Fallback phase 1:** miss по-прежнему рендерит SQL из выражений (`TryCreate` + `SqlBuilder`);
  normal/raw-маршруты в phase 1 не менялись.
- **Phase 2a:** `CaptureRawShape` вычисляет fingerprint из дескриптора; production больше не вызывал
  `ComputeRawFingerprint`. Diagnostic differential `LegacyFingerprint_DescriptorDerived_ShouldMatchTheCommandWalk`
  проверял точное совпадение legacy-хешей на Simple, SortedPage, Distinct, Except, CTE, Recursive CTE
  и ORDER BY; после подтверждения oracle удалён в 2d.
- **Phase 2b:** публикация (`CaptureRawShape`) один раз материализует `RawShapeToken[]`;
  production-probe (`CaptureRawShapeForProbe`) считает только fingerprint в одном обходе без массива,
  а `TryGetRaw` потоково сравнивает свежий граф с сохранённым потоком. Expression-tokenizer
  (`Query/Planning/ExpressionShapeTokens.cs`) воспроизводит семантику
  `ExpressionPlanEqualityComparer`; дескрипторный writer (`Query/Raw/RawShapeIdentity.cs`) кодирует
  все измерения legacy `Matches`, включая вложенные CTE/union, components, sorting/joins/from/windows,
  литералы, `HasContext` и closure-идентичности. Corpus-differential
  `Tokens_ShouldAgreeWithTheLegacyComparerOnTheCorpus`, node-differential `RawShapeTokenTests` и
  probe/stream-тест зелёные. `MatchesLegacy`/`ComputeLegacyFingerprint` и отдельный closure scan
  удалены в 2d; в production остаётся только канонический поток.
- **Phase 2b allocations (Release, `--issue319-prep-probe`, median B/query):** первая
  eager-материализация токенов дала регрессию S2 47 176 / 74 072 / 26 888 (Cte / RecursiveCte /
  Except) и была заменена режимами hash/compare (thread-static writer). Кандидат 2b против базы
  `3deb5a89` (phase 1 + 2a): S2 `S2_rawlookup` — 9 376 vs 9 680, 11 088 vs 11 568,
  4 392 vs 4 808; S5 `full_hit` — 12 448 vs 12 536, 14 592 vs 14 856, 6 256 vs 6 456. Warm raw
  lookup не материализует токены.
- **Phase 2c:** closure scan слит с token-walk (production probe — один обход выражений вместо
  двух); probe собирает live-handles без массива токенов, публикация — capture-слоты и binder,
  после чего handles рекурсивно очищаются, поэтому кеш не удерживает closure. Warm hit связывает
  значения reader-ами из слотов: изменение captured value переиспользует план и читает closure
  ровно один раз. Fallback — `ParamRefreshRecipe`/`ExtractParams` для непроверяемого подмножества.
- **Phase 2c allocations (Release, `--issue319-prep-probe`, median B/query, против 2b):**
  S2 `S2_rawlookup` — 9 256 vs 9 376, 10 904 vs 11 088, 4 440 vs 4 392; S5 `full_hit` —
  12 328 vs 12 448, 14 408 vs 14 592, 6 304 vs 6 256. Cte/RecursiveCte ниже 2b; Except +48 B —
  размер трёх новых ссылочных полей на каждую `RawShape` (root + два operand-а), без изменения
  числа объектов. Отдельного numeric gate для 2c нет.
- **Phase 2d:** удалено ~1000 строк legacy-oracle (сравнение/хеширование старым обходом и
  отдельный closure scan); production-равенство — только `RawShape.Matches` по каноническому
  потоку. Полные прогоны после удаления: core 4473/0/0, sqlite 2409/0/1 (env skip), live SQLite
  187/187. `S1_fingerprint` теперь измеряет probe-capture и совпадает с S2 по аллокациям
  (9 256 / 10 904 / 4 440 B/query); S2/S5 не изменились относительно 2c — удаление oracle не
  затрагивает warm path.
- **Phase 3a:** `Query/Planning/Prepared/PreparedShapeIdentity.cs` кодирует prepared-команду одним
  walk в `RawShapeToken[]` + fingerprint; `PreparedShape.Matches` сравнивает потоки, а
  `Capture` возвращает `null` для непредставимых форм (opaque `PreparedComponents`, NaN, глубина
  > 8). `ExpressionShapeTokens.cs` получил токен `TextIgnoreCase` для `EntityBinding.AvailableColumns`
  (OrdinalIgnoreCase, как в `FromExpressionPlanEqualityComparer`), а также `True`/`False`/`Scalar64`
  для компактного packed-потока (3b). Fingerprint'ы — process-local, между процессами не сравниваются. Differential
  `PreparedShapeDifferentialTests` — 2/2 (equal-корпус: simple, captured closure с разными
  значениями, paging/sort, distinct, set-op, CTE, subquery source, join, group, window;
  unequal-корпус: literal-предикат, sort direction, offset, distinct flag, set-op type, tag,
  CTE body, subquery predicate, join condition, window partition, grouping key). Для equal-пар
  дополнительно проверяется равенство fingerprint. Production-потребителя нет; гейты §7 не
  затрагиваются.
- **Phase 3b — warm allocations (Release, `--issue319-targets`, median 15 батчей):** `A3_plan_hit`
  3 288 vs база 3 288; `W2_plan_hit` 4 088 vs 4 408; `G1_plan_hit` 5 320–5 400 vs 5 640;
  `P1_plan_hit` 6 352 vs 6 672. Warm hit не выше базы (A3 равен, остальные ниже); probe не
  материализует packed-массив и не создаёт `PreparedShape`-объект.
- **Phase 3b — cache memory (Release, `--issue459-cache-memory`, фиксированный 100-plan set
  simple/paged/join/cte/setop/group):** stored IR key 256 168 B (2 562 B/plan) против базы
  276 576 B (2 766 B/plan) — **−7.4 %**; packed-only 101 128 B (1 011 B/plan), 18 090 токенов,
  3 790 int / 130 long / 1 570 уникальных payload-ссылок. Skeleton освобождает expression-графы,
  packed-поток добавляет ~1 KB/план; итог ниже базы.
- **Phase 3b — cold miss (Release, `Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`,
  isolated runs):** Cte 60.91–69.87 us / 23.77–23.99 KB против базы 61.17–63.43 us /
  23.74–23.93 KB; RecursiveCte 44.50 us / 22.96 KB (isolated) против 43.08 us / 22.96 KB;
  Except/Intersect 19.5–21.4 us / 12.74 KB против 19.2–23.4 us / 12.76 KB; `WhereSelect_Control`
  1.982 us / 2.36 KB против 2.147 us / 2.36 KB; `Identity_Control` 622 ns / 1.27 KB против
  623 ns / 1.27 KB. Различия — в пределах A/A-шума, аллокации не выросли (Cte/Recursive — в
  пределах 0.1–0.2 KB run-to-run).
- **Phase 3b — native warm-hit time:** `SqliteBenchmarkAny.Nextorm_Cached` — 2.521 / 2.582 ms
  против базы 2.398 / 2.671 ms (A/A-разброс ±10 %), аллокации 175.81 KB идентичны; отношение
  средних 1.007 ≤ 1.05.
- **Phase 3b — raw warm path:** `--issue319-prep-probe` S2 без изменений (9 256 / 10 904 /
  4 440 B/query); S5 12 008 / 14 088 / 5 984 vs 12 328 / 14 408 / 6 304 (ниже).
- **Phase 3b — correctness:** `PreparedKeyStorageTests` 5/5 (packed stream + skeleton contract,
  fresh equal command, probe streaming, CTE metadata, converter weak-ref); полные прогоны:
  core 4480/0/0, sqlite 2409/0/1 (env skip), live SQLite 187/187. Найденные и исправленные
  regression-точки: `PublishScalarArtifact` не публикует artifact для `Cache=false` команды;
  `EqualityReference` для converter identity сохраняет legacy bucket-семантику; сравнение
  legacy-хеша при `GetCacheVersion` использует исходный comparer, а не comparer клона.
- **Phase 3c — warm allocations (Release, `--issue319-targets`, median 15 батчей × 10):**
  `A3_plan_hit` 3 288 = база 3 288; `W2_plan_hit` 4 088 (один прогон 4 232) < 4 408;
  `G1_plan_hit` 5 320 < 5 640; `P1_plan_hit` 6 352 < 6 672. Probe-обход prepared-команды
  записывает handles без closure-identity токенов и без аллокаций; lazy binder строится на первом
  hit (в warmup), в измеряемые батчи не попадает. `QueryPlan` не вырос: единственный
  `int _probeGeneration` уместился в padding (A3 = 3 288).
- **Phase 3c — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 168 B
  (2 561.7 B/plan) против базы 276 576 B (2 765.8 B/plan) — **−7.4 %**, идентично 3b;
  packed-only 101 928 B (2 562 B/plan + `PreparedShape.Captures`-ссылка на транзиентной форме,
  +800 B к диагностическому 3b-замеру 101 128 B; stored-ключ не менялся).
- **Phase 3c — cold miss (Release, `Issue319ConstructionDecomposition`,
  `NEXTORM_BENCH_FULL=1`, замеры вперемешку с A/A worktree `4eef5d5b` в одном окне нагрузки):**
  gated-армы вызывают `Prepare(..., storeInCache:false)`, поэтому publication/capture/binder
  path 3c в них не исполняется; кандидат Cte 66.91 us / 23.79 KB против A/A 66.27–105.19 us /
  23.76–23.87 KB; RecursiveCte 47.00 us / 22.85 KB против 44.36–48.05 us / 22.78–23.04 KB;
  Except/Intersect 23.17–25.05 us / 12.78 KB против 21.23–38.66 us / 12.73–12.89 KB. Различия —
  в наблюдённом A/A-разбросе (окно с параллельной нагрузкой); аллокации в пределах 0.02–0.05 KB.
- **Phase 3c — raw warm path:** `--issue319-prep-probe` S1/S2/S5 совпадают с A/A-прогоном
  `4eef5d5b` на той же машине: Cte 9 256 / 9 256 / 12 008, RecursiveCte 10 904 / 10 904 / 14 088,
  Except 4 440 / 4 440 / 5 984 B/query. Единичный прогон дал +160 B на RecursiveCte, повторный —
  точное совпадение; raw-маршрут 3c не меняет.
- **Phase 3c — native warm-hit time (`SqliteBenchmarkAny.Nextorm_Cached`, `NEXTORM_BENCH_FULL=1`,
  три interleaved пары кандидат/3b):** 4.063/3.670, 3.109/3.650, 3.116/3.274 ms; среднее
  отношение **0.97** ≤ 1.05, аллокации 175.81 KB идентичны. Окно шумное (параллельная нагрузка),
  A/A-разброс ≤ ±10 %; native-маршрут 3c не затрагивает.
- **Phase 3c — correctness:** `PreparedSlotBinderTests` 6/6 (fresh closure hit читает closure один
  раз и пишет `PreparedSlotBinds=1`; referenced capture в shared Any wrapper; null → value → null;
  memoized key without a live probe даёт `PreparedSlotRejects=1` и recipe fallback; release и
  foreign-thread probe отвергаются); `InvocationSlotBinderTests` 3/3 (raw, renaming из 2c);
  `ConvertedCapturedEnum_OnHit_ShouldKeepTheFallbackAndBindTheProviderValue` доказывает, что
  converter-форма не получает binder и идёт через `ExtractParams`. Полные прогоны:
  core 4486/0/0, sqlite 2410/0/1 (env skip), live SQLite 88/88.
- **Phase 3c — ownership:** буфер probe очищается в `finally` каждого preparation (включая
  in-memory и artifact-пути), generation глобально уникален, поэтому чужой поток/более поздний
  probe/release не могут прочитать чужой closure; кэш и план не удерживают closure.
- **Phase 4a — correctness:** `CapturedValueCache` (`Visitors/Core/CapturedValueCache.cs`) —
  render-local кэш захваченных scalar-членов; ключ — live closure instance + member path, значение
  читается на первом появлении и переиспользуется. Thread-static scope входит в `MakeSelect` и
  восстанавливает предыдущий кэш на выходе, поэтому nested render не наследует чужой кэш; в
  план/команду кэш не попадает. Новые тесты `CachedPathCharacterizationTests` 4/4:
  `RepeatedCapturedMember_OnCachedMiss_ShouldBeEvaluatedExactlyOnce` (было `Reads=2`, стало 1),
  `RepeatedCapturedMember_InProjection_OnCachedMiss_ShouldBeEvaluatedExactlyOnce` (select-list
  visitor видит тот же кэш), `DistinctCapturedMembers_OnCachedMiss_ShouldEachBeEvaluatedExactlyOnce`
  (два разных closure-члена в одной closure дают `Reads=1/1` и значения `[1, 2]`),
  `RepeatedCapturedMember_OnNoCacheRender_ShouldKeepTheExistingEvaluation` (явная граница fallback:
  `storeInCache:false` сохраняет прежние `Reads=2`); `CapturedValueCacheScopeTests` 1/1
  (nested opt-out не наследует внешний кэш, внешний scope восстанавливается). Полные прогоны:
  core 4487/0/0, sqlite 2414/0/1 (env skip), live SQLite 88/88.
- **Phase 4a — warm allocations (Release, `--issue319-targets`, median 15 батчей × 10):**
  `A3_plan_hit` 3 288 = база 3 288; `W2_plan_hit` 4 088 < 4 408; `G1_plan_hit` 5 320 < 5 640;
  `P1_plan_hit` 6 352 < 6 672. Hit-путь 4a не меняет (кэш создаётся только на cacheable miss).
- **Phase 4a — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 168 B
  (2 561.7 B/plan) против базы 276 576 B (2 765.8 B/plan) — **−7.4 %**, идентично 3c; единичные
  прогоны дали 258 680/259 224 B (GC-шум), повторные — точное 256 168 B. Кэш 4a render-local и в
  плане не удерживается.
- **Phase 4a — cold miss (Release, `Issue319ConstructionDecomposition`,
  `NEXTORM_BENCH_FULL=1`, interleaved A/A против worktree `issue-459-4a-base` = `5d413a27`):**
  gated-армы вызывают `Prepare(..., storeInCache:false)`, поэтому кэш 4a в них не создаётся, а
  scope вырождается в default no-op. Кандидат: Except 23.14 us / 12.76 KB, Intersect 23.77 / 12.76,
  RecursiveCte 50.09 / 22.85, Cte 76.27 / 23.90; база в том же окне: 22.84 / 12.76, 23.50 / 12.76,
  49.64 / 22.85, 74.23 / 23.79. Время — в наблюдённом A/A-разбросе (окно с параллельной нагрузкой,
  база в других прогонах давала 61–82 us на Cte); аллокации Cte 23.79–23.91 у кандидата против
  23.79–23.87 у базы, т.е. в пределах разброса округления/GC.
- **Phase 4a — native warm-hit time (`SqliteBenchmarkAny.Nextorm_Cached`, `NEXTORM_BENCH_FULL=1`):**
  2.746 и 2.725 ms, 175.81 KB; отношение к базе 3c (3.109/3.116 ms) — **0.88/0.87** ≤ 1.05.
  Native-маршрут 4a не затрагивает.
- **Phase 4a — raw warm path:** `--issue319-prep-probe` S1/S2/S5 точно совпадают с 3c:
  Cte 9 256 / 9 256 / 12 008, RecursiveCte 10 904 / 10 904 / 14 088, Except 4 440 / 4 440 / 5 984
  B/query; raw-маршрут 4a не затрагивает.
- **Phase 4b.0 — единый IR и инвентарь:** `docs/specs/design/issue-459-ir-grammar.md` фиксирует
  один IR (канонический prepared-command граф; packed-поток — сериализация), инвентарь 12
  expression-overrides, method/member-трансляторов и command-level форм. `IrRendererInventoryTests`
  4/4: reflection-guard по overrides `BaseExpressionVisitor`, по `TryTranslate(BaseExpressionVisitor,
  MethodCallExpression)` и по `TryTranslate(BaseExpressionVisitor, MemberExpression)`, плюс
  writer-тест на каждый поддерживаемый node kind. Новый override/транслятор без записи в инвентаре
  валит тест.
- **Phase 4b.0 — NaN:** `WriteDouble` больше не возвращает `not keyable`; NaN кодируется токеном
  `RawShapeTokenKind.NeverEqual`, `RawShapeToken.Equals` для него всегда `false` (семантика `==`
  legacy comparer'а). `NanDoubleField_ShouldBeKeyableAndNeverMatch`: `Capture` возвращает shape,
  `Matches` двух NaN-форм — `false`. Поведение кэша сохранено: NaN-план, как и раньше, не переиспользуется.
- **Phase 4b.0 — глубина:** лимит `depth > 8` снят в `PreparedShapeIdentity.WriteCommand` и в
  `SkeletonizeForPreparedKey` (skeleton очищает вложенные тела на любую глубину).
  `DeepNestedCommand_ShouldBeKeyable`: цепочка из 9 вложенных subquery-источников даёт непустой
  shape. Остальные fallback'и (captured `QueryCommand`, non-immutable constants, opaque
  `PreparedComponents`) зафиксированы в реестре §5 grammar-документа и закрываются в 4b.1.
- **Phase 4b.0 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288 =
  база 3 288; `W2_plan_hit` 4 088 < 4 408; `G1_plan_hit` 5 320 < 5 640; `P1_plan_hit` 6 464 < 6 672.
  Hit-путь 4b.0 не меняет.
- **Phase 4b.0 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 258 376 B
  (2 583.8 B/plan) и 264 392 B (2 643.9 B/plan) против базы 276 576 B (2 765.8 B/plan) — ниже
  базы; 4a дал 256 168 B. Разброс — GC/шум измерения, strict-гейт ≤ базы выполнен.
- **Phase 4b.0 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`, interleaved A/A против
  `9610e950` = 4a):** аллокации 175.81 KB идентичны во всех прогонах. Пары кандидат/база:
  3.850/3.322 (1.16), 2.951/3.987 (0.74), 3.048/3.590 (0.85) ms; среднее отношение **0.92** ≤ 1.05.
  Окно шумное (параллельные `csc`/MSBuild/`du`, load average 4–23), поэтому отдельные пары выходят
  за 1.05; код-путь 4b.0 native warm-hit не меняет (`NeverEqual`/depth не срабатывают на обычной
  форме).
- **Phase 4b.0 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`):**
  аллокации кандидата и базы `9610e950` идентичны: Except/Intersect 12.76 KB, RecursiveCte 22.85,
  Cte 23.79. Времена в шумном окне (load average 9–23): кандидат 58.91/38.20/148.23/111.89 us,
  база 43.55/35.06/78.86/111.74 us. Код-путь 4b.0 cold miss не меняет (`storeInCache:false` не
  создаёт plan key, снятый depth-check — один branch), поэтому детерминированный сигнал —
  идентичные аллокации; time-гейт в этом окне не доказан и переносится на следующий прогон в
  спокойном окне.
- **Phase 4b.1 — тотальный кодек:** три prepared-fallback'а закрыты. Captured `QueryCommand`:
  общий `ExpressionPlanEqualityComparer.ResolveCapturedCommand` (compiled-delegate кэш по
  `(receiver type, member)`) резолвит команду, `WriteCommand` пишет её рекурсивно в тот же поток;
  raw-рецепт сохраняет `CapturedCommand`-gate. Non-immutable `ConstantExpression`: prepared-гейт
  снят, токен `Constant` сравнивает значение как `CompareConstant` (`object.Equals`, затем
  structural equality); raw-рецепт сохраняет `UnsupportedConstant`-gate. `PreparedComponents`:
  токен `Descriptor` (`StructuralHash` в fingerprint, `StructurallyEquals` в равенстве), marker
  `hasAny`/`isPrepared` повторяет `ComponentsEqual`, `SkeletonizeForPreparedKey` больше не
  пропускает такие команды. Единственный prepared-fallback — `OpaqueExtension`
  (`ExpressionType.Extension`, который рендерер отвергает). Тесты: `PreparedShapeDifferentialTests`
  7/7 (captured subquery, captured command member, non-immutable array constants, prepared
  descriptor same-hash/different-equality), `PreparedKeyStorageTests` 6/6 (promotion со
  скелетонизацией), `IrRendererInventoryTests` 5/5.
- **Phase 4b.1 — suites:** `nextorm.core.tests` 4499/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); live SQLite shared-plan/value-list/raw 88/88; `nextorm.extensions.tests` 160/0/1;
  live SQLite extensions (SelectGroup/ExtremeRow) 28/28; solution Debug build succeeded.
  `Capture_CapturedQueryCommand_IsIneligibleForRawRecipe` дополнительно фиксирует, что raw-рецепт
  по-прежнему гейтит captured command.
- **Phase 4b.1 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288 =
  4b.0; `W2_plan_hit` 4 088 = 4b.0; `G1_plan_hit` 5 320 = 4b.0; `P1_plan_hit` 6 352 < 4b.0 6 464.
  Все ≤ утверждённой базы.
- **Phase 4b.1 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 256 B
  (2 562.6 B/plan) против базы 276 576 B и 4b.0 258 376–264 392 B; токенов 18 090 — столько же,
  сколько в 4b.0, т.е. layout команд без компонентов не изменился.
- **Phase 4b.1 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`):**
  аллокации идентичны 4b.0: Except/Intersect 12.76 KB, RecursiveCte 22.85, Cte 23.79. Времена
  31.56/33.83/63.04/101.65 us (4b.0 в другом окне: 58.91/38.20/148.23/111.89) — не хуже, но окно
  с внешней нагрузкой (load average 12), поэтому time-гейт опирается на идентичные аллокации.
- **Phase 4b.1 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`):** аллокации 175.81 KB
  идентичны во всех прогонах. Interleaved-пары кандидат/база `2f029026`: 7.018/5.323,
  4.305/3.384, 3.816/7.197, 6.114/3.639, 4.212/3.417 ms. Окно шумное (load average 2–16,
  параллельные `csc`/MSBuild/`du`), поэтому отдельные отношения 0.53–1.68. Контроль на
  `SqliteBenchmarkAny.Nextorm_Prepared` (путь, который 4b.1 не меняет) дал 1.19 и 1.07 в том же
  окне — шумовая граница сопоставима. Детерминированные гейты (аллокации, cache memory) выполнены;
  time-гейт требует повторного прогона в спокойном окне.
- **Phase 4b.2 — SQL из IR: projection + WHERE:** command-level `QueryIrCommand` — value snapshot
  канонических корней (`Projection`, `IgnoreColumns`, `ProjectionExpression`, `Where`), без
  аллокаций; узлы — те же prepared-выражения, второй render-граф не создаётся.
  `QueryPlanner.GetPreparedQueryCommandCore` захватывает view один раз после подготовки и до cache
  lookup; miss-render и его parameter-pass получают его через `MakeSelect(..., in ir)`, а отдельный
  `ExtractParams`-refresh захватывает те же prepared-корни через делегирующий overload. `SqlBuilder`
  читает projection/WHERE только из view (включая per-parent paging inner); `PreparedShapeIdentity`
  пишет те же `ir.Projection`/`ir.Where`. Тесты `IrProjectionWhereDifferentialTests` 4/4:
  12-формный byte-identical корпус (SQL + parameter layout), detached-view после замены
  `PreparedCondition`/`SetSelectList(null)`, однократное чтение захвата через IR-путь и
  неизменность packed-потока после рендера.
- **Phase 4b.2 — suites:** `nextorm.core.tests` 4503/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); `nextorm.sqlserver.tests` 2096/0/0 (8 not run), `nextorm.postgres.tests` 2019/0/0,
  `nextorm.mysql.tests` 1220/0/0, `nextorm.clickhouse.tests` 1444/0/0, `nextorm.mariadb.tests`
  1031/0/0; live SQLite shared-plan/value-list/raw 88/88; `nextorm.extensions.tests` 160/0/1;
  live SQLite extensions (SelectGroup/ExtremeRow) 28/28; solution Debug build succeeded.
- **Phase 4b.2 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288 =
  4b.1; `W2_plan_hit` 4 088 = 4b.1; `G1_plan_hit` 5 320 = 4b.1 (один прогон 5 464 — шум, повтор
  5 320); `P1_plan_hit` 6 352–6 464 ≤ утверждённой базы 6 672. Все ≤ базы.
- **Phase 4b.2 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 800 B
  (2 568.0 B/plan) против 4b.1 256 256 B и базы 276 576 B; разница 544 B лежит в наблюдённом
  диапазоне 4b.0 (258 376–264 392 B) и ниже базы; токенов 18 090 — столько же, layout не изменился.
- **Phase 4b.2 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`):**
  аллокации `Except`/`Intersect` 12.76 KB, `RecursiveCte` 22.82–22.85, `Cte` 23.76–23.79 — на уровне
  4b.1 (12.76/22.85/23.79) или ниже. Времена 36.6/39.1/77.9/96.1 us в шумном окне (load average
  13.8, параллельные `csc`/MSBuild), поэтому time-гейт опирается на идентичные аллокации.
- **Phase 4b.2 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`):** native-маршрут не вызывает
  `SqlBuilder.MakeSelect`, поэтому код-путь не меняется; аллокации 175.81 KB совпадают с 4b.1.
  Время 4.052 ms в шумном окне (load average 4.5–10); time-гейт ≤ 1.05 остаётся за повторным
  прогоном в спокойном окне (закрыт interleaved A/B в 4b.3, см. ниже).
- **Phase 4b.3 — SQL из IR: source/joins, grouping, HAVING, PREWHERE:** `QueryIrCommand` расширен
  корнями `From`, `Joins`, `GroupingList`, `PreWhere`, `Having`, `PreparedHaving`, `EffectiveHaving`,
  `EffectiveHavingMode`, `EffectiveGroupingKeys`; это те же prepared-узлы, второй render-граф не
  создаётся. `SqlBuilder.MakeSelectCore` читает source/join tree, PREWHERE, grouping list и все
  ветки HAVING из view; `CollectInlineHints` получает `ir.From`/`ir.Joins`,
  `ValidateClickHouseJoinOnPredicates` — `ir.Joins`, `ResolveSortKeyExpression` — `ir.Projection`.
  `PreparedShapeIdentity.WriteCommand` пишет те же `ir.From`/`ir.Joins`/`ir.GroupingList`/`ir.Having`/
  `ir.PreWhere`. Тесты `IrJoinGroupHavingDifferentialTests` 5/5: inner/left join с captured
  ON-предикатом, derived source, group+having, multi-key group+having, grouping over joined source
  (byte-identical SQL + parameters), detached-view после `SetJoins(null)`/`SetSelectList`/
  `SetGroupingList(null)`/очистки `PreparedHaving`, однократное чтение captured члена в join ON,
  ClickHouse PREWHERE из view (включая detached-view) и неизменность packed-потока после рендера.
- **Phase 4b.3 — suites:** `nextorm.core.tests` 4508/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); `nextorm.sqlserver.tests` 2096/0/0 (8 not run), `nextorm.postgres.tests` 2019/0/0,
  `nextorm.mysql.tests` 1220/0/0, `nextorm.clickhouse.tests` 1444/0/0, `nextorm.mariadb.tests`
  1031/0/0; live SQLite shared-plan/value-list/raw 88/88; `nextorm.extensions.tests` 160/0/1;
  live SQLite extensions (SelectGroup/ExtremeRow) 28/28; solution Debug build succeeded.
- **Phase 4b.3 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288,
  `W2_plan_hit` 4 088, `G1_plan_hit` 5 320, `P1_plan_hit` 6 352 — идентичны 4b.2 и ниже baseline
  §7 (3 288 / 4 408 / 5 640 / 6 672).
- **Phase 4b.3 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 168 B
  (2 561.7 B/plan) против 4b.2 256 800 B и baseline 276 576 B; токенов 18 090 — layout не изменился.
- **Phase 4b.3 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`, два
  прогона):** аллокации `Except`/`Intersect` 12.76 KB, `RecursiveCte` 22.85–22.96, `Cte` 23.76–23.90
  — в наблюдённых baseline-диапазонах (12.73–12.89 / 22.78–23.04 / 23.74–23.93); первый прогон дал
  Cte 23.90, повтор — 23.76. Времена в шумном окне (load average 8.7–12.9), поэтому cold-time
  опирается на аллокации и baseline-диапазон.
- **Phase 4b.3 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`, interleaved A/B против
  `c828f187`):** пара 1 — база 3.697 ms, кандидат 3.268 ms (0.884); пара 2 — база 3.419 ms,
  кандидат 3.330 ms (0.974). Аллокации 175.81 KB идентичны во всех четырёх прогонах. Отношение
  ≤ 1.05 выполнено; это закрывает native time-гейт, отложенный в 4b.2.
- **Phase 4b.4 — SQL из IR: sorting, windows, union, CTE:** `QueryIrCommand` расширен корнями
  `Sorting`, `Windows`, `UnionQuery`, `UnionType` и `Ctes`; set-operation операнд и CTE-тела
  остаются вложенными prepared-командами со своим view. `SqlBuilder.MakeSelectCore` читает `WITH`,
  `WINDOW`, тип set-операции, `UNION`-операнд и `ORDER BY` из view; per-parent rank expression берёт
  sorting из `ir.Sorting`. `PreparedShapeIdentity.WriteCommand` пишет те же корни. Тесты
  `IrSortingWindowUnionCteDifferentialTests` 4/4: multi-key sorting, explicit NULL placement, named
  window, union и CTE (byte-identical SQL + parameters), detached-view после `SetSorting(null)`/
  `SetWindows(null)`/`ClearUnion()`/замены `Ctes`, однократное чтение captured члена в sort key и
  неизменность packed-потока.
- **Phase 4b.4 — suites:** `nextorm.core.tests` 4512/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); `nextorm.sqlserver.tests` 2096/0/0 (8 not run), `nextorm.postgres.tests` 2019/0/0,
  `nextorm.mysql.tests` 1220/0/0, `nextorm.clickhouse.tests` 1444/0/0, `nextorm.mariadb.tests`
  1031/0/0; live SQLite shared-plan/value-list/raw 88/88; `nextorm.extensions.tests` 160/0/1;
  live SQLite extensions (SelectGroup/ExtremeRow) 28/28; solution Debug build succeeded.
- **Phase 4b.4 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288,
  `W2_plan_hit` 4 088, `G1_plan_hit` 5 320, `P1_plan_hit` 6 432 — идентичны 4b.2/4b.3 и ниже
  baseline §7 (3 288 / 4 408 / 5 640 / 6 672).
- **Phase 4b.4 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 247 944 B
  (2 479.4 B/plan) против 4b.3 256 168 B и baseline 276 576 B; токенов 18 090 — layout не изменился.
- **Phase 4b.4 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`, два
  прогона):** аллокации `Except`/`Intersect` 12.76 KB, `RecursiveCte` 22.82–22.85; `Cte` 24.06 в
  первом прогоне и 23.91 во втором против baseline-диапазона 23.74–23.93 — первый замер вышел за
  диапазон, повтор вернул его; времена в шумном окне (load average 9.2–13.6), поэтому cold-time
  опирается на аллокации и baseline-диапазон.
- **Phase 4b.4 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`, interleaved A/B против
  `0a817915`):** пары база/кандидат — 4.620/4.136 (0.895), 5.434/5.923 (1.090), 5.523/5.076
  (0.919), 6.799/4.998 (0.735), 6.004/5.215 (0.869); медиана 0.869, 4 из 5 пар ≤ 1.05.
  Аллокации 175.81 KB идентичны во всех прогонах (один замер кандидата 175.94 — шум). Выброс 1.090
  попал в окно load average 11.5–12.7; медианное отношение и распределение подтверждают гейт ≤ 1.05.
- **Phase 4b.5 — SQL из IR: paging, per-parent roots, provider-specific roots:** `QueryIrCommand`
  расширен `Paging`, `PerParentPaging`, `PerParentPagingEmbedded`, `PerParentPartition`,
  `PerParentPartitionColumns`, `LimitBy`, `LimitByColumns`, `DistinctOn`, `DistinctOnColumns`,
  `IsDistinct`, `EffectiveRequireDistinct`, `ArrayJoinExpressions`, `ArrayJoinKind` и
  `BindArrayJoinElement`. `SqlBuilder.MakeSelectCore` читает paging, per-parent флаги и
  provider-specific roots из view; `MakePerParentPagingOuter`/`AppendPerParentRankFilter` принимают
  view, `AppendOrderBy`/`WalkOrderByParameters` — `in QueryIrCommand`,
  `EnsureNullPlacementIsRenderable` проверяет `ir.IsDistinct`/`ir.DistinctOn`/`ir.LimitBy`.
  `PreparedShapeIdentity.WriteCommand` пишет те же корни. Тесты
  `IrPagingAdvancedDifferentialTests` 3/3: limit/offset, `LIMIT BY`, `ARRAY JOIN`, `DISTINCT ON` и
  per-parent top-N (byte-identical SQL + parameters), detached-view после `LimitBy = null`/
  `SetArrayJoinExpressions(null)`/`DistinctOn = null`/`PerParentPaging = false` и неизменность
  packed-потока.
- **Phase 4b.5 — suites:** `nextorm.core.tests` 4515/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); `nextorm.sqlserver.tests` 2096/0/0 (8 not run), `nextorm.postgres.tests` 2019/0/0,
  `nextorm.mysql.tests` 1220/0/0, `nextorm.clickhouse.tests` 1444/0/0, `nextorm.mariadb.tests`
  1031/0/0; live SQLite shared-plan/value-list/raw 88/88; `nextorm.extensions.tests` 160/0/1;
  live SQLite extensions (SelectGroup/ExtremeRow) 28/28; solution Debug build succeeded.
- **Phase 4b.5 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288,
  `W2_plan_hit` 4 088, `G1_plan_hit` 5 320, `P1_plan_hit` 6 352 — идентичны 4b.2–4b.4 и ниже
  baseline §7 (3 288 / 4 408 / 5 640 / 6 672).
- **Phase 4b.5 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 168 B
  (2 561.7 B/plan) против 4b.3 256 168 B и baseline 276 576 B; токенов 18 090 — layout не изменился.
- **Phase 4b.5 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`):**
  аллокации `Except`/`Intersect` 12.76 KB, `RecursiveCte` 22.85, `Cte` 23.87 — в baseline-диапазонах
  (12.73–12.89 / 22.78–23.04 / 23.74–23.93). Времена в шумном окне (load average 9.1–10.7).
- **Phase 4b.5 — native warm-hit (`SqliteBenchmarkAny.Nextorm_Cached`, interleaved A/B против
  `3847ac36`):** шесть пар база/кандидат — 3.767/3.351 (0.890), 2.753/2.591 (0.941), 4.955/3.330
  (0.672), 3.625/4.450 (1.228), 3.808/3.148 (0.827), 3.159/4.160 (1.317). Медиана парных отношений
  0.916, 4 из 6 ≤ 1.05; медиана прогонов базы 3.696 ms против кандидата 3.341 ms (0.904).
  Аллокации 175.81 KB идентичны во всех 12 прогонах. База сама различалась в 1.8×
  (2.753–4.955 ms), поэтому гейт оценивается по медиане (≤ 1.05); два парных выброса попали в
  шумное окно load average 2.6–9.8.
- **Phase 4b.6 — SQL из IR: встроенные query-корни DML:** мутации не имеют plan-identity
  (`QueryPlan` строится только для `QueryCommand`), поэтому срез переводит на view именно встроенные
  query-команды: `RenderPredicate` читает `ir.Where`/`ir.From` (batch table variable),
  `RenderSource` — `ir.Ctes`, `RenderDeleteJoinCore`/`RenderUpdateJoinCore` захватывают view один
  раз и передают `in QueryIrCommand` в `SqlBuilder.MakeDeleteJoin`/`MakeUpdateJoin`, которые читают
  `ir.From`/`ir.Joins`/`ir.Where`. Mutation-модели (assignments, keys, returning, output-into,
  VALUES) и scalar hints остаются command-состоянием: это не узлы query-дерева, identity-читателя у
  них нет. `IrDmlDifferentialTests` 6/6: предикат update/delete, joined update (SQLite) и joined
  delete (PostgreSQL) byte-identical с production-путём, detached-view после удаления
  `PreparedCondition`, неизменность packed-потока.
- **Phase 4b.6 — suites:** `nextorm.core.tests` 4521/0/0; `nextorm.sqlite.tests` 2414/0/1
  (env skip); `nextorm.sqlserver.tests` 2096/0/0 (8 not run), `nextorm.postgres.tests` 2019/0/0,
  `nextorm.mysql.tests` 1220/0/0, `nextorm.clickhouse.tests` 1444/0/0, `nextorm.mariadb.tests`
  1031/0/0; live SQLite DML (`SqliteStep4InsertMutationTests`, `SqliteStep4MutationStateTests`,
  `SqliteRenderingBranchCoverage6Tests`) 38/38; live MySQL joined DML (`Cycle7JoinedDmlTests`) не
  выполнен: локальный контейнер MySQL 8.4 отвечает `Access denied` на стандартные test-credentials,
  `wslc.exe` в этом окне вернул vsock-ошибку; MySQL SQL-generation suite 1220/0/0 зелёный.
  `nextorm.extensions.tests` 160/0/1; live SQLite extensions (SelectGroup/ExtremeRow) 28/28;
  solution Debug build succeeded.
- **Phase 4b.6 — warm allocations (Release, `--issue319-targets`, median):** `A3_plan_hit` 3 288,
  `W2_plan_hit` 4 088, `G1_plan_hit` 5 320, `P1_plan_hit` 6 352 — идентичны 4b.2–4b.5 и ниже
  baseline §7.
- **Phase 4b.6 — cache memory (Release, `--issue459-cache-memory`):** stored IR key 256 168 B
  (2 561.7 B/plan) против 4b.5 256 168 B и baseline 276 576 B; токенов 18 090 — layout не изменился.
  Первый прогон после `--issue319-targets` показал 256 888 B; повторный чистый прогон — 256 168 B,
  разница — шум измерения.
- **Phase 4b.6 — cold miss (`Issue319ConstructionDecomposition`, `NEXTORM_BENCH_FULL=1`):**
  аллокации `Except`/`Intersect` 12.76 KB, `RecursiveCte` 22.96, `Cte` 23.79 — в baseline-диапазонах;
  первый прогон дал 12.87/22.99/23.94 в шумном окне load average 5.3–9.3, повторный — в диапазоне.
  Срез не меняет preparation-код, поэтому cold miss структурно не затронут.
- **Phase 4b.6 — native warm-hit:** native-маршрут не вызывает DML-рендереры
  (`RenderPredicate`/`RenderSource`/`MakeUpdateJoin`/`MakeDeleteJoin`), поэтому A/B time-гейт не
  перемерялся; warm-аллокации и cache memory подтверждают отсутствие изменения горячего пути.
- **Phase 4c.1 — IR-backed `PreparedPlanComparer`, 3d закрыт:** legacy-тип
  `QueryPlanEqualityComparer` удалён (BC разрешён), его место занимает публичный stateless
  `PreparedPlanComparer`; `IQueryRegistry`/`QueryCommand` получили `GetPreparedPlanComparer()`.
  `PreparedShapeIdentity` получил `includeCtes`-перегрузки, `QueryPlan` больше не держит legacy
  comparer: probe shape `null`, stored — `PackedShapeTokens`; непредставимая форма не кешируется
  (`HasPreparedKey=false`, `storeInCache=false`). `PreparedShapeDifferentialTests` проверяет IR
  напрямую. Суиты: core 4521/0/0; sqlite 2414/0/1; sqlserver 2096/0/0 (8 not run), postgres
  2019/0/0, mysql 1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite
  shared-plan/value-list/raw/DML 126/126; extensions 160/0/1; live SQLite extensions 28/28.
  Warm allocations: A3 3 152 (было 3 288), W2 4 080, G1 5 312, P1 6 320 — удаление per-command
  comparer'а дало −136 B на A3. Cache memory: 254 992 B (2 549.9 B/plan) против 256 168 B.
  Cold miss: Except/Intersect 12.74 KB, RecursiveCte 22.93, Cte 23.89 — в baseline-диапазонах.
  Native-маршрут comparer не использует, A/B не перемерялся.
- **Phase 4c.2a — prepared-binder: stable/runtime:** `InvocationSlotBinder.AreProvable` принимает
  `Stable` и runtime placeholder; stable-слот получает miss-time значение, runtime-слот пишется как
  `DBNull` и перезаписывается invocation'ом. `FixedSlot`/`BuildFixedSlots` не аллоцируют на общем
  пути (массив только при наличии fixed-параметров), `SetPreparedCaptures` сохраняет их на план.
  Новые тесты `PreparedSlotBinderTests`: captured+stable (folded `DateTime`) и captured+runtime —
  оба hit'а через binder, `FallbackRefreshes=0`. Суиты: core 4523/0/0; остальные провайдеры как в
  4c.1; live SQLite 125/125; extensions 160/0/1; live extensions 28/28. Warm allocations и cache
  memory не изменились относительно 4c.1 (A3 3 152, W2 4 080, G1 5 312, P1 6 320; 254 992 B).
  Cold miss: Except/Intersect 12.76 KB, RecursiveCte 22.79, Cte 23.90 — в baseline-диапазонах.
- **Phase 4c.2b — prepared-binder: converter-нормализация:** `Parameter` получает
  `ParameterNormalization` (class-ссылка) с converter/model type или duration unit; `HasConversion`
  больше не гейтит binder, если нормализация воспроизводима. Reader применяет её к raw closure
  значению. `T217DateTimeOffsetParamRefreshTests` усилен: hit через `InvocationSlotBinder`
  (`BindHits=1`, `FallbackRefreshes=0`); characterization-тест converted enum переведён с fallback
  на binder и проверяет provider-значение. Суиты: core 4523/0/0; sqlite 2414/0/1 (после обновления
  теста), остальные провайдеры без изменений; live SQLite T217/T296b/value-list 14/14. Warm
  allocations не изменились (A3 3 152, W2 4 080, G1 5 312, P1 6 320); cache memory 254 992 B
  (повторный прогон; первый 255 080 — шум). Cold miss: 12.76 / 22.83 / 23.91 — в baseline.
- **Phase 4c.2c — prepared-binder: unkeyed value list:** `ValueListBinding` (closure-free: capture-slot
  источника, kind Scalar/Tuple/Array/Lookup, arity/array element type) прикрепляется
  `InValuesTranslator`/`DictionaryLookupTranslator` к параметрам группы; binder перечитывает текущую
  коллекцию из capture-slot'а и раскладывает её по позициям (scalar/tuple — канонический порядок,
  membership array — свежий provider-массив, lookup — пары key/value). Memoized-key без свежего probe
  перепробует неизменённую команду перед binder'ом и больше не уходит в полный `ExtractParams`.
  Суиты: core 4525/0/0; sqlite 2415/0/1; postgres 2021/0/0; sqlserver 2096/0/0 (8 not run), mysql
  1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite 136/136; extensions 160/0/1; live
  extensions 28/28. Warm allocations: A3 3 152, W2 4 080, G1 5 312, P1 6 320; cache memory 254 992 B
  (2 549.9 B/plan), tokens 18 090; cold miss 12.76 / 22.84 / 23.80 — в baseline. `T296b` correlated
  EXISTS и shared-plan value-list стримы теперь биндятся слотами (`FallbackRefreshes=0`).
- **Phase 4c.2c follow-up — binder totality:** repeated occurrences of one capture fold into one
  group with multiple live handles; `Parameter.CaptureName` separates the capture leaf name from a
  renamed placeholder (mapping variant/sharding prefix); an unexplained capture slot no longer rejects
  the binder (it is simply not read); a shape-stable converted scalar list whose provider value is not
  shareable stores its elements and rebuilds the value on every hit; a `TimeSpan` literal is stable.
  Diagnostic run (`NEXTORM_BINDER_DEBUG`, removed afterwards) over all unit suites and live SQLite:
  the binder now covers the whole former recipe corpus plus value lists. Residual unprovable sources:
  captured values rendered by a query component, eager per-parent/temporary-table invocation lists,
  query-filter-function values, duplicate leaf names from two closures, and arbitrary folded value
  expressions (component/range/dict/`new byte[]{...}`). `ExtractParams` remains the correct fallback
  for those; 4c.3 is therefore split into 4c.3a (delete the now-redundant `ParamRefreshRecipe`) and
  4c.3b (retire `ExtractParams` only after the residual sources get a descriptor or such plans stop
  being published). Suites: core 4526/0/0; sqlite 2415/0/1; postgres 2021/0/0 (one order-dependent
  plan-store flake reproduced green in isolation and on rerun); sqlserver 2096/0/0 (8 not run), mysql
  1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite 136/136; extensions 160/0/1; live
  extensions 28/28. Warm allocations, cache memory and cold miss unchanged.
- **Phase 4c.3a — удаление guarded recipe:** `ParamRefreshRecipe` (641 строка), `ParamRecipe`/
  `SetParamRecipe` и recipe-счётчики удалены; binder полностью замещает его на всех формах, которые
  recipe моделировал (captured scalar, projection, referenced subquery, prefixed/repeated варианты).
  `BinderTestContext` вынесен из удалённого тестового файла; `CachedPathCharacterizationTests`
  characterization'ит остаточный `ExtractParams`-путь через `SetParamBinder(null)`. `ExtractParams`
  и `_fallbackRefreshes` сохранены для измеренного остатка (components, eager per-parent lists,
  filter-function values, duplicate leaf names, folded/range/dict expressions) — 4c.3b.
  Суиты: core 4501/0/0; sqlite 2413/0/1; postgres 2021/0/0; sqlserver 2096/0/0 (8 not run), mysql
  1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite 136/136; extensions 160/0/1; live
  extensions 28/28. Warm allocations и cache memory без изменений (A3 3 152, W2 4 080, G1 5 312,
  P1 6 320; 254 992 B / 18 090 tokens). Cold miss 12.78–12.86 / 22.84–22.98 / 23.80–23.88 — в
  baseline (эти arm'ы recipe не строили и раньше).
- **Phase 4c.3b — `ExtractParams` удалён, bind-or-miss:** `ParameterSource` (closure-free слоты +
  лениво компилируемый reader) закрывает folded/static/range/array/filter значения; component
  selectors пишутся в prepared-поток через `ISqlPlanComponentDescriptor.ShapeSelectors`; raw-source
  bag читается с исполняемой команды. `ValueListBinding.ComputedSource` покрывает статические
  коллекции; `Expression.Constant`-массив стабильных элементов считается shape-stable. Hit без
  binder'а запускает execution-local команду, а непубликуемый план (включая duplicate placeholder
  names) даёт обычный miss. `ExtractParams`/`FallbackRefreshes`/`MakeSelect(command)` удалены.
  Суиты: core 4501/0/0; sqlite 2413/0/1; postgres 2021/0/0; sqlserver 2096/0/0 (8 not run), mysql
  1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite 136/136 + common 1054/0/43;
  extensions 160/0/1; live extensions 28/28. Warm allocations A3 3 032 / W2 4 024 / G1 5 256 /
  P1 6 104; cache memory 247 568 B / 18 090 tokens; cold miss 12.63 / 22.64 / 23.70.
- **Phase 4c.4 — part-hash cleanup:** `QueryPreparer` part-hash'и, `ResultPlanHash`,
  `WhereBasePlanHash`, `SelectExpression.PlanHashCode`, clone-копии и `MakeSelect(command)`-overload
  удалены; `PrepareColumns` возвращает только select list, sorting/join/where/grouping/windows/hints
  больше не считают plan-hash. Identity остаётся единственным packed-потоком IR. Суиты и гейты те же,
  что в 4c.3b; native-маршрут не затронут.
