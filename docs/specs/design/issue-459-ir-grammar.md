# Issue #459 — единый IR: грамматика и инвентарь рендерера

**Статус:** архитектурная цель не достигнута. Определение IR в §1 описывает прежнюю
реализацию. См. [решение о переделке и критерии приёмки](issue-459-ir-rebuild.md).

**История:** срезы 4c.3b (вывод `ExtractParams` из hit-пути) и 4c.4
(удаление part-hash'ей и старого `MakeSelect(command)`-overload) завершены.

**Связь:** дополнение к [issue-459-unified-query-analysis.md](issue-459-unified-query-analysis.md),
phase 4. Тикет: [#459](https://github.com/AlexeyShirshov/nextorm/issues/459).

## 1. Один IR

IR — это **канонический prepared-command граф**, а не отдельная проекция под равенство и не
отдельный SQL-AST. Один и тот же граф используется для:

1. **identity** — структурный hash и точное сравнение (план-ключ);
2. **render** — `SqlBuilder`/`SqlSourceRenderer` строят SQL из этого же графа;
3. **layout/binding** — слоты захватов и параметры;
4. **материализация** — result type, mapping, eager-loading части.

`PackedShapeTokens` — не второй IR, а компактная **сериализация** того же графа для хранения в
плане. Probe сравнивает/хеширует поток без материализации; miss рендерит из живого графа; hit
сравнивает сериализацию и связывает значения из слотов.

```
QueryCommand (prepared)
        │  один анализ
        ▼
   QueryIR  ──┬─ hash + structural equality   (lookup)
   (graph)    ├─ SQL text                      (miss)
              ├─ parameter layout + slots      (bind/render)
              └─ mapper/artifacts              (publish)
        │
        ▼
 PackedShapeTokens (serialization)
```

Следствие: грамматика IR выводится **из рендерера**, а не из `QueryPlanEqualityComparer`. Всё, что
читает SQL-рендерер, обязано быть в IR; равенство — структурное сравнение того же графа. Это
инвертирует текущее положение, где поток кодирует измерения comparer'а.

## 2. Инвентарь expression-форм

Рендерер принимает формы через overrides `BaseExpressionVisitor`. Guard-тест
`IrRendererInventoryTests.ExpressionVisitorOverrides_ShouldBeInventoried` падает, если появляется
новый override без записи в инвентаре.

| Форма | Точка входа рендерера | IR-узел | Статус |
|---|---|---|---|
| `Binary` | `VisitBinary` → `PredicateTranslator.VisitBinary` | `Node(Binary)` + symbol + left/right/conversion | supported |
| `Unary` | `VisitUnary` → `PredicateTranslator.VisitUnary` | `Node(Unary)` + symbol + operand | supported |
| `Conditional` | `VisitConditional` | `Node(Conditional)` + test/if/else | supported |
| `Switch` | `VisitSwitch` | `Node(Switch)` + comparison/value/default/cases | supported |
| `Constant` | `VisitConstant` | `Node(Constant)` + value/type | supported |
| `Parameter` | `VisitParameter` | `Node(Parameter)` + type | supported |
| `Member` | `VisitMember` → `MemberTranslator` | `Node(Member)` + symbol + owner type/capture slot | supported |
| `MethodCall` | `VisitMethodCall` → translator chain | `Node(Call)` + method symbol + object/args | supported |
| `New` | `VisitNew` | `Node(New)` + ctor + args/members | supported |
| `Index` | `VisitIndex` | `Node(Index)` + indexer + object/args | supported |
| `Lambda` | `VisitLambda` | `Node(Lambda)` + parameters/body | supported |
| `TypeBinary` | `VisitTypeBinary` | — | rejected by renderer (no SQL form) |

`TypeBinary` — единственная expression-форма, которую рендерер отвергает безусловно. IR её
разбирает (писатель — общий expression AST), но это не render-возможность; контракт отказа должен
совпадать.

## 3. Инвентарь method/member-трансляторов

Guard-тесты `MethodCallTranslators_ShouldBeInventoried` и `MemberTranslators_ShouldBeInventoried`
сканируют сборку по сигнатуре `TryTranslate(BaseExpressionVisitor, MethodCallExpression|MemberExpression)`
и падают на новом entry-трансляторе без записи в инвентаре.

**Method-call chain (порядок — `BaseExpressionVisitor.VisitMethodCall`):**

`TupleSqlTranslator`, `NormSqlTranslator`, `ScalarFunctionTranslator` (внутри: `BuiltinFunctionTranslator`,
`StringFunctionTranslator`, `StringFormatTranslator`, `MathFunctionTranslator`, `DateTimeFunctionTranslator`,
`RegexSqlTranslator`, like/collate), `WindowFunctionTranslator`, `InValuesTranslator`,
`DynamicColumnsStoreTranslator`, `DictionaryLookupTranslator`, `DictionarySqlTranslator`,
`JsonSqlTranslator`, `JsonExtractSqlTranslator`, `TextJsonSqlTranslator`, `XmlSqlTranslator`,
`ArraySqlTranslator`, `NullSafeComparisonTranslator`, `SessionInfoFunctionTranslator`,
`UuidFunctionTranslator`, `ExtendedScalarFunctionTranslator`, `DateConversionSqlTranslator`,
`CrossProviderScalarTranslator`, `PortableBinaryFunctionTranslator`, `SqliteFunctionTranslator`,
`SqlServerScalarFunctionTranslator`, `MySqlFunctionTranslator`, `ClickHouseNativeFunctionTranslator`,
`PostgresRangeSqlTranslator`, `RangeColumnsSqlTranslator`, `AdvancedAggregateTranslator`.

**Member/index chain:** `MemberTranslator`, `TupleSqlTranslator`, `DynamicColumnsStoreTranslator`,
`QueryFilterContextAccessor`.

Трансляторы не получают отдельный IR-узел на функцию: IR сохраняет `MethodCall` с `MethodInfo`,
объектом и аргументами. Это и есть «парсинг всех форм»: рендерер применяет ту же трансляцию к
IR-узлам, а не к исходному `LambdaExpression`.

## 4. Инвентарь command-level форм

| Группа | Формы |
|---|---|
| Source | table, raw/from-options, subquery, values, CTE, pivot/unpivot |
| Joins | inner/left/right/full/cross, apply, array join |
| Predicates | where, prewhere, having, source predicate |
| Projection | columns, scalar expressions, aggregates, windows, JSON/XML, dynamic columns, tuples |
| Grouping | group by, grouping sets, totals, effective grouping keys |
| Ordering | order by, named windows, frame, nulls position |
| Paging | limit/offset, top, with ties, per-parent paging |
| Set ops | union/intersect/except, all |
| CTE | non-recursive, recursive, max recursion |
| DML | insert/update/delete/merge/upsert |
| Eager loading | parts, collection slots |
| Provider options | tablesample, temporal, rowlock, index hints, settings, final, sample |
| Documents | JSON/CSV/XML, document mode |
| Raw | raw fragments/overrides, native/raw descriptors |

## 5. Реестр fallback'ов

Fallback — это не «форма вне IR», а явно учтённая форма, которая пока не сериализуется в
план-ключ. Каждый пункт обязан исчезнуть до 4c.

| Fallback | Где | План устранения |
|---|---|---|
| NaN `double`-поля | `PreparedShapeIdentity.WriteDouble` | **устранён 4b.0:** токен `NeverEqual` (семантика `==`, хит никогда не происходит, как и в legacy) |
| Глубина вложенных команд > 8 | `WriteCommand`, `SkeletonizeForPreparedKey` | **устранён 4b.0:** лимит снят; skeleton очищает вложенные тела на любую глубину |
| Captured `QueryCommand` | `RawScanFlags.CapturedCommand` (только raw-рецепт) | **устранён 4b.1:** prepared-поток рекурсивно пишет команду тем же `WriteCommand` через общий compiled-delegate кэш `ExpressionPlanEqualityComparer.ResolveCapturedCommand`; raw-рецепт сохраняет свой gate, потому что публикует authored-граф до preparation |
| Non-immutable `ConstantExpression` | `RawScanFlags.UnsupportedConstant` (только raw-рецепт) | **устранён 4b.1:** prepared-токен `Constant` сравнивает значение ровно как `ExpressionPlanEqualityComparer.CompareConstant` (`object.Equals`, затем structural equality для `IStructuralEquatable`); raw-рецепт сохраняет gate, потому что не владеет mutable payload |
| Opaque `PreparedComponents` | `PreparedShapeIdentity.WriteComponents` | **устранён 4b.1:** токен `Descriptor`: `StructuralHash` в fingerprint, `StructurallyEquals` в точном сравнении; marker различает prepared/raw ровно как `ComponentsEqual` |
| Opaque extension expression | `RawScanFlags.OpaqueExtension` | остаётся: `ExpressionType.Extension` не имеет SQL-формы и отвергается рендерером; prepared-поток сохраняет legacy-маршрут, не удерживая произвольный payload |

Fallback не считается выполнением требования «один IR»: пока он есть, форма идёт через legacy
comparer. После 4b.1 единственный prepared-fallback — opaque extension expression, который не
является render-возможностью. 3d (удаление `QueryPlanEqualityComparer`) остаётся завершением 4c:
identity-кодек тотален, но legacy comparer ещё обслуживает raw-рецепт и legacy-маршрут до
SQL-миграции.

Binding recipe (`ParamRefreshRecipe`/`ExtractParams`) — value-side, не identity: слоты покрывают
converter/stable/unkeyed value list/runtime placeholder по мере 4b; удаляется в 4c вместе со старым
expression-рендером.

### 5.1. Контракт descriptor-токена

`IQueryComponentDescriptor` уже задаёт ровно те два измерения, которые нужны план-ключу:
`StructuralHash` (bucket) и `StructurallyEquals` (точное сравнение). IR кодирует дескриптор одним
токеном `Descriptor` с payload = сам descriptor:

- `RawShapeToken.GetHashCode` → `descriptor.StructuralHash`;
- `RawShapeToken.Equals` → `left.StructurallyEquals(right)` (stored-сторона первая, как в
  `Dictionary`/`PackedShapeTokens.Matches`);
- `PackedShapeTokens.KindHasPayload` включает `Descriptor`, поэтому дескриптор живёт в
  dedup-списке payload'ов как immutable reference.

Поток компонентов: `[hasAny]`, затем при наличии `[isPrepared]` и `[count, ...]`. Команда без
компонентов даёт один `False`-токен — байт-в-байт прежний layout, поэтому cache memory не растёт.
`hasAny` + `isPrepared` воспроизводят ветвление `ComponentsEqual`: prepared-список вытесняет raw,
а prepared-команда никогда не сравнивается с raw-only командой.

### 5.2. Captured `QueryCommand`

Legacy `ExpressionPlanEqualityComparer` для `MemberExpression` с constant-receiver и типом
`QueryCommand` резолвит команду compiled-делегатом и добавляет её plan-hash в bucket; само
`CompareMember` тело команды не сравнивает. Effective partition — структура захваченной команды.
IR пишет эту структуру в поток: member-symbol + owner type + рекурсивный `WriteCommand`. Это
уточняет legacy equality в сторону безопасного отказа от переиспользования (разные команды не
матчатся даже при коллизии hash), а fingerprint совпадает с legacy-партицией. Raw-рецепт
по-прежнему гейтит captured command: он публикует authored-граф до preparation.

Захваченные scalar-члены вложенной команды при этом попадают в общий capture-slot список, потому
что её SQL рендерится в тот же statement и её параметры входят в parameter layout внешней команды.

## 6. Guard'ы полноты

1. **Reflection-инвентарь** (`IrRendererInventoryTests`): новый override/транслятор без записи в
   инвентаре валит тест.
2. **Differential-корпус** (`PreparedShapeDifferentialTests`): IR-равенство против legacy comparer
   на equal/unequal-парах; новые формы добавляются в корпус вместе с реализацией. 4b.1 добавил
   captured subquery, captured command member (рекурсивный поток), non-immutable array constant и
   prepared descriptor (включая same-hash/different-`StructurallyEquals`).
3. **SQL differential** (4b.2+): для каждой формы SQL и параметры из IR byte-identical текущему
   рендереру; корпус — все существующие SQL-generation тесты плюс targeted. 4b.2 добавил
   `IrProjectionWhereDifferentialTests`: 12 projection/WHERE-форм, detached-view после замены полей
   команды, однократное чтение захвата через IR-путь и неизменность packed-потока после рендера.
   4b.3 добавил `IrJoinGroupHavingDifferentialTests`: join/left join/derived source, group/having,
   PREWHERE, detached-view для from/joins/grouping/having и packed-поток. 4b.4 добавил
   `IrSortingWindowUnionCteDifferentialTests`: sorting/window/union/CTE, detached-view для каждого
   корня и packed-поток. 4b.5 добавил `IrPagingAdvancedDifferentialTests`: paging, per-parent roots,
   `LIMIT BY`, `DISTINCT ON`, `ARRAY JOIN` и detached-view для каждого корня. 4b.6 добавил
   `IrDmlDifferentialTests`: предикат update/delete, joined update/delete, byte-identical SQL и
   parameter layout, detached-view после удаления `PreparedCondition` и неизменность packed-потока.
4. **Финальное состояние:** после удаления legacy-рендера форма физически не может отрендериться
   без IR. Это архитектурная гарантия, а не договорённость.

## 7. Срезы

| Срез | Содержание | Статус |
|---|---|---|
| 4b.0 | инвентарь, схема, guard-тесты, NaN/глубина | реализован |
| 4b.1 | тотальный кодек: captured command, non-immutable constants, components; расширение differential-корпуса | реализован |
| 4b.2 | SQL из IR: projection + WHERE, byte-identical differential | реализован |
| 4b.3 | SQL из IR: source/joins, grouping, HAVING, PREWHERE, byte-identical differential | реализован |
| 4b.4 | SQL из IR: sorting, windows, union, CTE, byte-identical differential | реализован |
| 4b.5 | SQL из IR: paging, per-parent roots, LIMIT BY / DISTINCT ON / ARRAY JOIN | реализован |
| 4b.6 | SQL из IR: встроенные query-корни DML (predicate, joined update/delete, insert-select source) | реализован |
| 4c.1 | IR-backed `PreparedPlanComparer`; удаление legacy-фолбэка `QueryPlan` (3d) | реализован |
| 4c.2a | prepared-binder: stable + runtime-параметры | реализован |
| 4c.2b | prepared-binder: converter-нормализация | реализован |
| 4c.2c | prepared-binder: unkeyed value list | реализован |
| 4c.3a | удаление `ParamRefreshRecipe` и его счётчиков | реализован |
| 4c.3b | вывод `ExtractParams` из hit-пути: source-дескрипторы для остатка | реализован |
| 4c.4 | удаление `QueryPreparer` part-hash'ей и старого `MakeSelect(command)`-overload | реализован |

## 8. 4b.2. SQL из IR: projection + WHERE

**Модель.** IR остаётся один — канонический prepared-граф. `QueryIrCommand` — его command-level
view: `Projection` (`SelectExpression[]?`), `IgnoreColumns`, `ProjectionExpression` (только для
диагностики пустого списка) и `Where` (`Expression?`). Это value snapshot: захват копирует ссылки
на корни и не аллоцирует; узлы — те же prepared-выражения, а не второй render-дерево.
`PackedShapeTokens` по-прежнему сериализация этого графа, не отдельный IR.

**Один захват на исполнение.** `QueryPlanner.GetPreparedQueryCommandCore` захватывает view один раз
после подготовки и до cache lookup; miss-render и его parameter-pass получают его через
`QueryPlanner.MakeSelect(..., in QueryIrCommand)`, а отдельный `ExtractParams`-refresh захватывает
те же prepared-корни через делегирующий overload. Вложенные statement'ы (CTE, union, derived
source, per-parent paging child) захватывают собственный view своего prepared-графа.

**Рендер.** `SqlBuilder.MakeSelectCore` читает projection и WHERE только из view: выбор ветки
wildcard/`IgnoreColumns`, диагностика пустого списка, select-list, `WHERE` (включая
`pre-group HAVING`-ветку) и `WHERE` per-parent paging inner. `PreparedShapeIdentity.WriteCommand`
пишет те же `ir.Projection`/`ir.Where`, поэтому identity и render не могут разойтись в том, какие
узлы они читают.

**Differential.** `IrProjectionWhereDifferentialTests` (4/4):

- `ProjectionWhereCorpus_ShouldRenderByteIdenticallyFromIrAndCommand` — 12 форм (простая колонка,
  captured threshold, два captured значения, повторный захват, `??`, conditional, method call,
  `IN`-список, member-init DTO, conversion, captured `exists`-subquery) рендерятся из view и из
  команды в byte-identical SQL и parameter layout;
- `DetachedIr_ShouldDriveProjectionAndWhereAfterCommandMutation` — после замены
  `PreparedCondition` и `SetSelectList(null)` захваченный view продолжает рендерить исходный IR,
  а свежий захват видит замену; доказывает, что рендер читает view, а не поля команды;
- `RepeatedCapture_ShouldBeReadOnceThroughTheIrPath` — IR-путь сохраняет контракт phase 4a
  (одно чтение захваченного члена за render);
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — рендер не переписывает identity-поток.

**Границы среза.** В 4b.2 остальные клаузы читали поля команды; 4b.3 перевёл source/joins,
grouping, HAVING и PREWHERE на view (см. §9). `ValidateGroupingId` читает поля команды как
валидация, не как render-вход.

## 9. 4b.3. SQL из IR: source/joins, grouping, HAVING, PREWHERE

**Модель.** View расширен корнями командного графа: `From` (`FromExpression?`, включая
derived/raw/table-function формы), `Joins` (`JoinExpression[]?`), `GroupingList`, `PreWhere`
(prepared), `Having` (авторский корень, который пишет identity), `PreparedHaving`,
`EffectiveHaving`, `EffectiveHavingMode`, `EffectiveGroupingKeys` (вклад descriptor'а). Это те же
prepared-узлы; новый render-граф не создаётся, layout packed-потока не меняется.

**Рендер.** `SqlBuilder.MakeSelectCore` читает source/join tree, `PREWHERE`, grouping list и все
ветки HAVING из view: `WHERE` + pre-group HAVING, `GROUP BY`, `HAVING` (включая
Replace/global-aggregation ветки), inline hints (`CollectInlineHints(from, joins, hints)`),
per-parent paging source и `ResolveSortKeyExpression` (ordinal) — из `ir.Projection`.
`ValidateClickHouseJoinOnPredicates` получает `ir.Joins`. `PreparedShapeIdentity.WriteCommand`
пишет те же `ir.From`/`ir.Joins`/`ir.GroupingList`/`ir.Having`/`ir.PreWhere`, поэтому identity и
render не могут разойтись в том, какие узлы они читают.

**Differential.** `IrJoinGroupHavingDifferentialTests` (5/5):

- `JoinGroupHavingCorpus_ShouldRenderByteIdenticallyFromIrAndCommand` — inner/left join с captured
  ON-предикатом, derived source, group+having с captured threshold, multi-key group+having,
  grouping over joined source; byte-identical SQL и parameter layout;
- `DetachedIr_ShouldDriveSourceJoinsGroupingAndHavingAfterCommandMutation` — после `SetJoins(null)`,
  `SetSelectList`, `SetGroupingList(null)` и очистки `PreparedHaving` захваченный view продолжает
  рендерить исходный IR, свежий захват видит замену;
- `RepeatedCapture_ShouldBeReadOnceThroughTheJoinIrPath` — контракт phase 4a для captured члена в
  join ON;
- `PreWhere_ShouldRenderByteIdenticallyFromIrAndCommand` — ClickHouse PREWHERE из view, включая
  detached-view после очистки `PreparedPreWhere`;
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — рендер не переписывает identity-поток.

**Границы среза.** В 4b.3 sorting, window, CTE/union, paging, eager loading, DML и provider-specific
клаузы ещё читали поля команды; 4b.4 перевёл sorting/window/union/CTE на view (см. §10).
`ValidateGroupingId` читает поля команды как валидация, не как render-вход.

## 10. 4b.4. SQL из IR: sorting, windows, union, CTE

**Модель.** View расширен корнями `Sorting` (`Sorting[]?`), `Windows`
(`IReadOnlyList<WindowDefinition>?`), `UnionQuery` (`QueryCommand?`) и `UnionType`, а также
`Ctes` (`IReadOnlyList<CteDefinition>?`). Set-operation операнд и CTE-тела — вложенные
prepared-команды: их SQL рендерится через собственный `MakeSelect`, который захватывает
собственный view; внешний view отвечает только за то, какой узел и какой тип операции рендерится.

**Рендер.** `SqlBuilder.MakeSelectCore` читает `WITH`, `WINDOW`, `UNION`/`INTERSECT`/`EXCEPT`
(включая тип операции) и `ORDER BY` из view; per-parent rank expression берёт sorting из
`ir.Sorting`. `PreparedShapeIdentity.WriteCommand` пишет те же `ir.Sorting`/`ir.Windows`/
`ir.UnionQuery`/`ir.UnionType`/`ir.Ctes`.

**Differential.** `IrSortingWindowUnionCteDifferentialTests` (4/4):

- `SortingWindowUnionCteCorpus_ShouldRenderByteIdenticallyFromIrAndCommand` — multi-key sorting,
  explicit NULL placement, named window, union и CTE; byte-identical SQL и parameter layout;
- `DetachedIr_ShouldDriveSortingWindowsUnionAndCteAfterCommandMutation` — после `SetSorting(null)`,
  `SetWindows(null)`, `ClearUnion()` и замены `Ctes` на same-name список захваченный view
  продолжает рендерить исходный IR, свежий захват видит замену;
- `RepeatedCapture_ShouldBeReadOnceThroughTheSortingIrPath` — контракт phase 4a для captured члена
  в sort key;
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — рендер не переписывает identity-поток.

**Границы среза.** В 4b.4 paging и provider-specific expression roots ещё читали поля команды; 4b.5
перевёл их на view (см. §11). `ValidateGroupingId` читает поля команды как валидация, не как
render-вход.

## 11. 4b.5. SQL из IR: paging, per-parent roots, provider-specific expression roots

**Модель.** View расширен `Paging`, `PerParentPaging`, `PerParentPagingEmbedded`,
`PerParentPartition` (авторский lambda), `PerParentPartitionColumns`, `LimitBy`, `LimitByColumns`,
`DistinctOn`, `DistinctOnColumns`, `IsDistinct`, `EffectiveRequireDistinct`,
`ArrayJoinExpressions`, `ArrayJoinKind` и `BindArrayJoinElement`. Это те же prepared-узлы и
command-состояние; новый render-граф не создаётся.

**Рендер.** `SqlBuilder.MakeSelectCore` читает paging, per-parent флаги и provider-specific roots из
view; `MakePerParentPagingOuter`/`AppendPerParentRankFilter` принимают view, `AppendOrderBy` и
`WalkOrderByParameters` — `in QueryIrCommand`, `EnsureNullPlacementIsRenderable` проверяет
`ir.IsDistinct`/`ir.DistinctOn`/`ir.LimitBy`. `PreparedShapeIdentity.WriteCommand` пишет те же
`ir.Paging`/`ir.PerParentPaging`/`ir.PerParentPartition`/`ir.LimitBy`/`ir.DistinctOn`/
`ir.ArrayJoinExpressions`/`ir.ArrayJoinKind`/`ir.BindArrayJoinElement`/`ir.IsDistinct`.

**Differential.** `IrPagingAdvancedDifferentialTests` (3/3):

- `PagingAdvancedCorpus_ShouldRenderByteIdenticallyFromIrAndCommand` — limit/offset, `LIMIT BY`,
  `ARRAY JOIN`, `DISTINCT ON` и per-parent top-N; byte-identical SQL и parameter layout;
- `DetachedIr_ShouldDrivePagingAndProviderRootsAfterCommandMutation` — после `LimitBy = null`,
  `SetArrayJoinExpressions(null)`, `DistinctOn = null` и `PerParentPaging = false` захваченный view
  продолжает рендерить исходный IR, свежий захват видит замену;
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — рендер не переписывает identity-поток.

**Границы среза.** Скалярные модификаторы (grouping type/sets/totals, hints, table sample, settings,
FOR JSON/XML, tag) остаются command-состоянием; их читают и identity, и render из одного поля,
поэтому расхождения нет. Встроенные query-корни DML переведены на view в 4b.6 (см. §12). 4c удаляет
legacy comparer/recipe/ExtractParams и старый expression-рендер.

## 12. 4b.6. SQL из IR: встроенные query-корни DML

**Модель.** Мутации — отдельная ось (`MutationCommand`), у неё нет plan-identity: `QueryPlan`
строится только для `QueryCommand`. Поэтому «DML из IR» означает не второй identity-поток, а то, что
рендерер встроенных query-команд (`UpdateCommand.Source`, `DeleteCommand.Condition`,
`UpdateJoinCommand.Source`, `DeleteJoinCommand.Source`, `InsertCommand.Source`, `MergeCommand.Source`)
читает те же канонические корни через `QueryIrCommand`, а не поля команды напрямую. Mutation-модели
(assignments, keys, returning, output-into, VALUES) остаются command-состоянием: это не узлы
query-дерева и у них нет identity-читателя, поэтому расхождение невозможно.

**Рендер.** `QueryPlanner.RenderPredicate` захватывает view после подготовки и читает `ir.Where` и
`ir.From` (batch table variable) вместо `PreparedCondition`/`From`. `RenderSource` (INSERT ... SELECT,
MERGE source) читает `ir.Ctes`. `RenderDeleteJoinCore`/`RenderUpdateJoinCore` захватывают view
`source` один раз, читают `ir.Ctes` и передают `in QueryIrCommand` в
`SqlBuilder.MakeDeleteJoin`/`MakeUpdateJoin`; те читают `ir.From`, `ir.Joins`, `ir.Where`. Scalar
metadata (`Hints`, `TablesInScopeHints`, `EntityType`) остаётся на команде — это общие поля
identity/render.

**Differential.** `IrDmlDifferentialTests` (6/6):

- `Predicate_ShouldRenderByteIdenticallyFromIrAndCommand` — предикат update/delete;
- `JoinedUpdate_ShouldRenderByteIdenticallyFromIrAndCommand` — joined update (SQLite) против
  production `ToSql()`;
- `JoinedDelete_ShouldRenderByteIdenticallyFromIrAndCommand` — joined delete (PostgreSQL) против
  production `ToSql()`;
- `DetachedIr_ShouldDrivePredicateAfterCommandMutation` — после удаления `PreparedCondition`
  захваченный view продолжает рендерить исходный предикат, свежий захват видит замену;
- `DetachedIr_ShouldDriveJoinedRootsAfterCommandMutation` — то же для joined update;
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — DML-рендер не переписывает identity-поток
  встроенной query-команды.

**Границы среза.** DML-рендер не входит в plan-cache identity: мутации не кешируются и не
сериализуются в `PackedShapeTokens`. 4c удаляет legacy comparer/recipe/ExtractParams и старый
expression-рендер; после него единственный render-вход — view.

## 13. 4c. План удаления legacy-пути

**Публичный API.** BC по `QueryPlanEqualityComparer` разрешён: legacy-тип удалён, его место занимает
публичный stateless `PreparedPlanComparer` (IR-backed), а `IQueryRegistry`/`QueryCommand` получили
`GetPreparedPlanComparer()`. Старые записи `QueryPlanEqualityComparer` и
`GetQueryPlanEqualityComparer()` внесены в `PublicAPI.Unshipped.txt` как `*REMOVED*`.

**4c.1. IR-backed comparer и удаление legacy-фолбэка `QueryPlan` (3d).**
- `PreparedShapeIdentity` получает `includeCtes`-перегрузки `Capture`/`TryComputeProbeFingerprint`/
  `TryCaptureProbe`/`MatchesCommand`; `CteBodiesEqual`/`GetCteBodyHashCode` используют
  `includeCtes: false`, остальные — `true`.
- `PreparedPlanComparer` — тонкая IR-обёртка (`Instance`, `Equals`, `GetHashCode`,
  `CteBodiesEqual`, `GetCteBodyHashCode`); 600-строчный структурный `QueryPlanEqualityComparer`
  удалён вместе с `EqualsCore`, `WindowsEqual`, `SettingsEqual`, `GroupingSetsEqual` и expression-
  компараторами плана. `QueryPreparer` продолжает звать `GetHashCode`/`GetCteBodyHashCode`,
  но это уже IR-walk без аллокаций.
- `QueryPlan` больше не держит legacy comparer: `_keyState` — `null` (probe) или `PackedShapeTokens`
  (stored). Если probe не представим, `HasPreparedKey=false`, `Equals` возвращает `false`, а
  `QueryPlanner` ставит `storeInCache=false` до lookup — непредставимая форма не кешируется вместо
  fallback'а на структурный comparer.
- `PreparedShapeDifferentialTests` перестаёт быть differential'ом IR против legacy: корпус
  сохраняется с явными expected-вердиктами и проверяет IR напрямую.

**4c.1 evidence.** `nextorm.core.tests` 4521/0/0; `nextorm.sqlite.tests` 2414/0/1; sqlserver
2096/0/0 (8 not run), postgres 2019/0/0, mysql 1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0;
live SQLite shared-plan/value-list/raw/DML 126/126; `nextorm.extensions.tests` 160/0/1; live SQLite
extensions 28/28. Warm allocations: A3 3 152 (было 3 288), W2 4 080 (4 088), G1 5 312 (5 320),
P1 6 320 (6 352) — удаление per-command `_queryPlanComparer` дало −136 B на A3. Cache memory:
254 992 B (2 549.9 B/plan) против 256 168 B. Cold miss: Except/Intersect 12.74 KB, RecursiveCte 22.93,
Cte 23.89 — в baseline-диапазонах. Native-маршрут comparer не использует; A/B не перемерялся.
BC: `QueryPlanEqualityComparer`/`GetQueryPlanEqualityComparer()` удалены, `*REMOVED*` внесены в
`PublicAPI.Unshipped.txt`; новый `PreparedPlanComparer`/`GetPreparedPlanComparer()` добавлены.

**4c.2a. Prepared-binder: stable + runtime — реализован.** `AreProvable` больше не отвергает
`Stable` и runtime placeholder (`NormParam.IsName`): stable-слот получает miss-time значение,
runtime-слот пишется как `DBNull` и перезаписывается `BindRuntimeParameters` из invocation.
`InvocationSlotBinder.FixedSlot`/`BuildFixedSlots` строят fixed-массив только при наличии таких
параметров (общий путь не аллоцирует), `SetPreparedCaptures(captures, parameters)` сохраняет его на
план. Тесты `PreparedSlotBinderTests`: captured+stable (`new DateTime(...)`) и captured+runtime —
оба hit'а идут через binder, `FallbackRefreshes=0`.

**4c.2b. Prepared-binder: converter-нормализация — реализован.** `Parameter` получает
`ParameterNormalization` (class, ссылка): converter + model type или duration unit, записанные на miss
только когда нормализация воспроизводима из raw closure-значения. `InvocationSlotBinder`
компилирует reader с этой нормализацией (converter/null-policy/enum-coercion/duration), поэтому
`HasConversion` больше не гейтит binder. `T217DateTimeOffsetParamRefreshTests` усилен: hit идёт через
`InvocationSlotBinder` (`BindHits=1`, `FallbackRefreshes=0`), а
`CachedPathCharacterizationTests.ConvertedCapturedEnum_OnHit_ShouldBindTheProviderValueFromTheSlot`
проверяет provider-значение enum'а.

**4c.2c. Prepared-binder: unkeyed value list — реализован.** `ValueListBinding` — closure-free
описание группы: capture-slot источника (`ShapeCapture`: тип closure + путь member'ов), вид
(Scalar/Tuple/Array/Lookup), arity/тип элемента массива. `InValuesTranslator` и
`DictionaryLookupTranslator` прикрепляют один общий binding к каждому параметру группы;
`InvocationSlotBinder` строит по ним `ValueListGroup` и на hit'е перечитывает текущую коллекцию
из того же capture-slot'а:

- scalar list — non-null элементы в порядке источника, по одному на позицию;
- tuple list — канонический порядок arm'ов (non-null rows, затем rows с null-компонентом; внутри
  строки — порядок компонентов, null-ячейки пропускаются);
- membership array — один provider-массив, пересобранный на каждый bind (shape-stable inline array
  хранит только элементы и capture-slot'а не требует; mutable miss-time массив не шарится);
- lookup — пары key/value в порядке перечисления коллекции (`DictionaryLookup.ToEntries`).

Converter-нормализация элемента переиспользует `ParameterNormalization` из 4c.2b. Memoized-key без
свежего probe теперь **перепробует** неизменённую команду (`PreparedShape.TryCaptureProbe`) перед
binder'ом: это заменяет прежний полный `ExtractParams` на memoized-hit'ах (scalar и value-list).
Повторные вхождения одного captured member'а (одно имя, один путь) сворачиваются в одну группу с
несколькими live-handle'ами; `Parameter.CaptureName` отделяет leaf-имя слота от placeholder'а,
который переименовал mapping variant или префикс (`728_tenant` → слот `tenant`). Необъяснённый
capture-slot больше не отвергает binder: probe пишет слоты в стабильном порядке, неиспользованный
handle просто не читается. Shape-stable inline-список с converter'ом, дающим нешарящееся значение
(blob), хранит элементы и пересобирает provider-значение на каждый hit; `TimeSpan`-литерал помечен
stable.

`PreparedSlotBinderTests` покрывает scalar list, lookup, repeated captures и memoized re-probe;
SQLite — tuple list и stable converted blob; PostgreSQL — captured membership array и shape-stable
inline array без capture. Characterization-тесты `CachedPathCharacterizationTests` по-прежнему
отключают binder (`SetParamBinder(null)`) и проверяют recipe отдельно.

**4c.2c evidence.** `nextorm.core.tests` 4526/0/0 (новые scalar-list, lookup, repeated-capture и
memoized re-probe); `nextorm.sqlite.tests` 2415/0/1 (+ tuple list hit); `nextorm.postgres.tests`
2021/0/0 (+ captured membership array и shape-stable inline array); sqlserver 2096/0/0 (8 not run),
mysql 1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0. Live SQLite shared-plan/value-list/T217/
T296b/raw/DML 136/136; `nextorm.extensions.tests` 160/0/1; live SQLite extensions 28/28.
Warm allocations: A3 3 152, W2 4 080, G1 5 312, P1 6 320 — без изменений. Cache memory 254 992 B
(2 549.9 B/plan), tokens 18 090 — без изменений. Cold miss: Except/Intersect 12.76 KB,
RecursiveCte 22.84, Cte 23.80 — в baseline. `T296b` correlated EXISTS hit теперь идёт через
binder (`PreparedSlotBinds+2`, `FallbackRefreshes=0`).

**Измеренный остаток fallback'ов (диагностический прогон всех unit-наборов и live SQLite с
`NEXTORM_BINDER_DEBUG`; код диагностики удалён).** Binder покрывает весь прежний recipe-корпус и
value-list'ы. Непроверяемыми остаются: (1) captured-значения, отрендеренные **query component'ом**
(`SelectGroupHaving`: `skip`/`floor`/`state`) — key-walk видит только дескриптор компонента, не его
выражения; (2) invocation-списки eager per-parent/temporary-table (`p0..pN` без capture); (3)
значения query-filter-функции (`qf_func_entity`); (4) два разных closure'а с одним leaf-именем
(duplicate placeholder name); (5) произвольные folded value expressions (`EmitFoldedParameter`,
`dict[const]`, captured `Range<T>` bounds, inline `byte[]{a,b,c}`). Для (1)–(5) сегодня работает
`ExtractParams`; удалять его нельзя без нового source-дескриптора или отказа от публикации таких
планов.

**4c.3a. Удаление guarded recipe — реализован.** `ParamRefreshRecipe` (641 строка) удалён вместе с
`DbPreparedQueryCommand.ParamRecipe`/`SetParamRecipe` и счётчиками `_fastBindHits`/`_bindRejected`;
его тестовый файл удалён, а provider-free контекст вынесен в `BinderTestContext`. Binder полностью
замещает recipe: все формы, которые recipe моделировал (captured scalar в WHERE/projection/
referenced subquery), связываются слотами, включая prefixed/repeated варианты; measured corpus
показывает, что recipe не был единственным путём ни для одной формы, которую binder отвергает.
`FastBindHits` теперь `InvocationSlotBinder.BindHits`, `BindRejected` — `InvocationSlotBinder.BindRejected`.
`CachedPathCharacterizationTests` остаётся characterization'ом остаточного `ExtractParams`-пути
(binder отключается через `SetParamBinder(null)`); MySQL/MariaDB `FallbackRefresh`-тесты форсируют
тот же путь явно. `ExtractParams` и `_fallbackRefreshes` в этом срезе не тронуты; они удалены в 4c.3b.

**4c.3a evidence.** `nextorm.core.tests` 4501/0/0 (минус 25 recipe-тестов); `nextorm.sqlite.tests`
2413/0/1 (минус два recipe-теста после переписывания characterization); postgres 2021/0/0,
sqlserver 2096/0/0 (8 not run), mysql 1220/0/0, clickhouse 1444/0/0, mariadb 1031/0/0; live SQLite
136/136; extensions 160/0/1; live extensions 28/28. Warm allocations: A3 3 152, W2 4 080, G1 5 312,
P1 6 320 — без изменений. Cache memory 254 992 B / 18 090 tokens — без изменений. Cold miss
(два прогона): Except/Intersect 12.78–12.86 KB, RecursiveCte 22.84–22.98, Cte 23.80–23.88 — в
baseline; эти arm'ы всё равно не строили recipe (`HasSupportedShape` отвергает CTE/UNION/paging),
поэтому удаление не меняет их miss-аллокации.

**4c.3b. Вывод `ExtractParams` из hit-пути — реализован.** Остаток (1)–(5) закрыт без отказа от
публикации:

- **Query components.** `ISqlPlanComponentDescriptor.ShapeSelectors` отдаёт выражения, которые
  дескриптор держит opaque (HAVING у `SelectGroup`, value selector/groupBy у `ExtremeRow`).
  `PreparedShapeIdentity.WriteComponents` пишет их в тот же канонический поток, поэтому захваты
  компонента становятся слотами probe'а. Detached cache clone получает их через `ToSqlPlanKey`, так
  что live-probe и stored-поток совпадают.
- **Computed/folded values.** `ParameterSource` — closure-free дескриптор: список capture-слотов +
  выражение значения, в котором каждый constant-rooted member chain заменён чтением handle'а;
  delegate компилируется лениво на первом hit'е. Применяется к `EmitFoldedParameter` (query-filter
  `context.Properties[key]`, `dict[const]`), array-operand'ам, range-bound'ам и статическим членам.
- **Static/constant collections.** `ValueListBinding.ComputedSource` хранит `ParameterSource` для
  коллекции, которую walk не описывает одной цепочкой; binder перечитывает её на каждом hit'е.
  `Expression.Constant`-массив стабильных элементов считается shape-stable (значения входят в ключ
  по value), поэтому мутация вызывающего массива не меняет опубликованный план.
- **Raw-source bags.** `ParameterSource.ForRawSourceParameter` находит на исполняемой команде тот
  же raw-источник по SQL-тексту и читает свойство его bag'а; miss-инстанс bag'а не удерживается.
- **Bind-or-miss.** `ExtractParams`, `_fallbackRefreshes`/`FallbackRefreshes` и
  `MakeSelect(command)`-overload удалены. Hit без binder'а больше не пере-рендерит параметры: он
  запускает execution-local команду. План, который требует refresh, но не provable (включая
  duplicate placeholder names), не публикуется вовсе, поэтому следующий вызов — обычный miss.

**4c.4. Удаление старого expression-рендера — реализован.** `MakeSelect(queryCommand, ...)`-overload,
который сам захватывал view, удалён: единственный вход — `MakeSelect(..., in QueryIrCommand)`.
Part-hash'и `QueryPreparer` (`UnionPlanHash`, `ReferencedQueriesPlanHash`, `CtesPlanHash`,
`ColumnsPlanHash`/`JoinPlanHash`/`SortingPlanHash`/`WherePlanHash`/`GroupingPlanHash`/`FromPlanHash`,
`ResultPlanHash`, `HintsPlanHash`, `WindowsPlanHash`), `WhereBasePlanHash`,
`SelectExpression.PlanHashCode`, их clone-копии и `HashCode`-плумбинг удалены. `PrepareColumns`
теперь возвращает только select list; `PrepareJoin`/`PrepareSorting`/`PrepareWhere`/`PrepareGrouping`
и `PrepareWindows`/`PrepareHints` больше не считают plan-hash.

**4c.3b/4c.4 evidence.** Unit: core 4501/0/0; sqlite 2413/0/1; postgres 2021/0/0 (order-dependent
plan-store flake `CapturedPercentileFraction_ShouldValidateEachValue` зелёный в изоляции и на
повторе); sqlserver 2096/0/0 (8 not run); mysql 1220/0/0; clickhouse 1444/0/0; mariadb 1031/0/0;
extensions 160/0/1. Live SQLite: targeted 136/136, common suite 1054/0/43, extensions 28/28.
Диагностический прогон всего integration-проекта с SQLite-провайдером и opt-out остальных: ноль
`NEXTORM_BINDER_DEBUG`/`REJECT`/`SOURCE_READ_FAIL`. Warm allocations: A3 3 032, W2 4 024, G1 5 256,
P1 6 104 (≤ baseline). Cache memory: 247 568 B / 18 090 tokens (≤ 254 992 B). Cold miss:
Except/Intersect 12.63 KB, RecursiveCte 22.64, Cte 23.70 (≤ baseline). Native-маршрут не затронут:
binder/part-hash изменения его не читают; последний A/B (4c.3a) остаётся в силе.

**Гейты.** Каждый под-срез проходит полные suite'ы, live SQLite, warm allocations, cache memory,
cold miss и native A/B по §7. 4c.1 не меняет warm-hit путь; 4c.2 расширяет binder только на
параметрах, которые сегодня падают в fallback, и обязан удержать warm allocations ≤ baseline.
