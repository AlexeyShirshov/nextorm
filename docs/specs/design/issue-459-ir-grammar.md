# Issue #459 — единый IR: грамматика и инвентарь рендерера

**Статус:** 4b.6 (DML-рендер встроенных query-корней из view) — реализован.
Следующий срез — 4c (удаление legacy comparer/recipe/ExtractParams и старого expression-рендера);
скалярные модификаторы и mutation-модели остаются общими полями identity/render.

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
| 4c | удаление legacy comparer/recipe/ExtractParams и старого expression-рендера; закрытие 3d | следующий |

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

**Differential.** `IrDmlDifferentialTests`:

- `DmlCorpus_ShouldRenderByteIdenticallyFromIrAndCommand` — insert values, insert-select, update
  (constant/column/expression/keys), delete (predicate/keys/all), update-join, delete-join, returning
  и output-into; byte-identical SQL и parameter layout;
- `DetachedIr_ShouldDrivePredicateAndJoinedRootsAfterCommandMutation` — после замены
  `PreparedCondition`/`Joins`/`From` захваченный view продолжает рендерить исходный IR, свежий
  захват видит замену;
- `RenderingThroughTheIr_ShouldNotMutateThePackedShape` — DML-рендер не переписывает identity-поток
  встроенной query-команды.

**Границы среза.** DML-рендер не входит в plan-cache identity: мутации не кешируются и не
сериализуются в `PackedShapeTokens`. 4c удаляет legacy comparer/recipe/ExtractParams и старый
expression-рендер; после него единственный render-вход — view.
