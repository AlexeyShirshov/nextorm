# Issue #459 — единый IR: грамматика и инвентарь рендерера

**Статус:** 4b.0 (инвентарь и схема) — реализован. Следующий срез — 4b.1 (тотальный кодек).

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
| Captured `QueryCommand` | `RawScanFlags.CapturedCommand` | 4b.1: рекурсивно сериализовать команду через тот же `WriteCommand` (кэш compiled-делегата, как в `ExpressionPlanEqualityComparer`) |
| Non-immutable `ConstantExpression` | `RawScanFlags.UnsupportedConstant` | 4b.1: структурная сериализация массива/списка/объекта или слот без удержания значения |
| Opaque `PreparedComponents` | `PreparedShapeIdentity.WriteComponents` | 4b.1: контракт канонического описания дескриптора (без публичного API) |
| Binding recipe | `ParamRefreshRecipe`/`ExtractParams` | value-side, не identity: слоты покрывают converter/stable/unkeyed value list/runtime placeholder по мере 4b |

Fallback не считается выполнением требования «один IR»: пока он есть, форма идёт через legacy
comparer. Поэтому 3d (удаление `QueryPlanEqualityComparer`) остаётся заблокированным до закрытия
таблицы.

## 6. Guard'ы полноты

1. **Reflection-инвентарь** (`IrRendererInventoryTests`): новый override/транслятор без записи в
   инвентаре валит тест.
2. **Differential-корпус** (`PreparedShapeDifferentialTests`): IR-равенство против legacy comparer
   на equal/unequal-парах; новые формы добавляются в корпус вместе с реализацией.
3. **SQL differential** (4b.2+): для каждой формы SQL и параметры из IR byte-identical текущему
   рендереру; корпус — все существующие SQL-generation тесты плюс targeted.
4. **Финальное состояние:** после удаления legacy-рендера форма физически не может отрендериться
   без IR. Это архитектурная гарантия, а не договорённость.

## 7. Срезы

| Срез | Содержание | Статус |
|---|---|---|
| 4b.0 | инвентарь, схема, guard-тесты, NaN/глубина | реализован |
| 4b.1 | тотальный кодек: captured command, non-immutable constants, components; расширение differential-корпуса | следующий |
| 4b.2 | SQL из IR: projection + WHERE, byte-identical differential | — |
| 4b.3+ | join, subquery, group/having, window, CTE, union, paging, eager loading, DML, provider-specific | — |
| 4c | удаление legacy comparer/recipe/ExtractParams и старого expression-рендера; закрытие 3d | — |
