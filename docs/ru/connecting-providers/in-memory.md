# Провайдер In-memory

> [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) выполняет запросы по внутрипроцессным коллекциям CLR; используйте его для модульных тестов и тестов формы запросов/кэша планов, где запускать базу данных не нужно.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [Внедрение зависимостей](../getting-started/04-dependency-injection.md)

## Регистрация и использование

Регистрация через dependency injection:

```csharp
using NextORM.Core;

services.AddNextOrmSession<InMemoryDataSession>();
```

Или зарегистрируйте провайдер на `DataSessionBuilder` (`DCX-003-MEM`):

```csharp
using NextORM.Core;

var builder = new DataSessionBuilder().UseInMemoryContext();
using var session = (InMemoryDataSession)builder.CreateDataSession();
```

Прямое создание сессии через `new InMemoryDataSession()` остаётся доступно и не изменяется.

Параметры построителя для in-memory сессии:

| Параметр | Поведение |
| --- | --- |
| Фабрика логгеров (`UseLoggerFactory`), логирование чувствительных данных (`LogSensitiveData`), кэш запросов (`UseQueryCache`) | **Применяется** — снимок попадает в созданную сессию. |
| Перехватчики и политики доступа к сущностям (`AddInterceptor`, `AddPreparationInterceptor`, `AddEntityAccessPolicy`) | **Отклоняется** — создание завершается `InvalidOperationException`; in-memory сессия вычисляет деревья выражений внутри процесса и не открывает жизненный цикл команды или соединения, который можно перехватывать. |
| Тайм-аут команды (`UseCommandTimeout`) | **Отклоняется** — команды для тайм-аута нет. |
| Соглашение об именовании, кавычки идентификаторов, регистр ключевых слов SQL, многострочный батч-SQL (`UseNamingConvention`, `UseQuotedIdentifiers`, `UseKeywordCase`, `UseMultilineBatchSql`) | **Отклоняется** — SQL не рендерится; данные адресуются типом CLR-сущности. |
| Нестандартный режим eager-load, собственные провайдеры метаданных/вариантов, топологии маршрутизации, шардинг | **Отклоняется** — не поддерживается этой сессией. |

Никакой настроенный параметр не теряется молча: отклонённый параметр завершает создание сессии
и называет параметр. Параметры, оставленные по умолчанию, никогда не блокируют регистрацию.

Чтобы выполнить запрос, добавьте данные в in-memory сессию:

```csharp
using NextORM.Core;

using var session = new InMemoryDataSession();
session.From<SimpleEntity>().WithData(new[]
{
    new SimpleEntity { Id = 1 },
    new SimpleEntity { Id = 2 },
});

var ids = session.From<SimpleEntity>()
    .Where(it => it.Id == 1)
    .Select(it => new { it.Id })
    .SingleOrDefault();

// ids.Id == 1
```

## Обзор

Провайдер in-memory встроен в `nextorm` (без дополнительного пакета) и находится в
`src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs`. Публичный тип — [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession), который
напрямую реализует [`IDataSession`](xref:NextORM.Core.IDataSession) — у него нет диалекта, нет соединения и нет SQL, и он вычисляет
дерево выражений запроса по данным, которые вы к нему присоединяете.

В отличие от SQL-провайдеров, [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) не требует строки подключения. Метаданные запросов и списки
выборки являются общими для процесса с SQL-провайдерами через [`DataSessionCache`](xref:NextORM.Core.DataSessionCache), тогда как скомпилированные
делегаты привязаны к экземпляру (они захватывают сессию, для которой были скомпилированы).

Используйте его, когда вы хотите:

- модульные тесты для кода приложения, который зависит от [`IDataSession`](xref:NextORM.Core.IDataSession);
- быстрые тесты формы запросов, проекции и поведения соединений без контейнера или файла;
- тесты неявного кэша планов ([`QueryPlanEqualityComparer`](xref:NextORM.Core.QueryPlanEqualityComparer), [`GetCacheVersion`](xref:NextORM.Core.QueryPlan.GetCacheVersion)).

Это не SQL-движок: он не проверяет, что запрос выполнился бы на реальном провайдере, и несколько
возможностей намеренно не поддерживаются (см. ниже).

[`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) и [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0})) (`src/nextorm.core/Builders/InMemoryCommandBuilder.cs`) присоединяют
коллекцию к словарю `Data` сессии с ключом по типу сущности; [`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) принимает `IEnumerable<T>`,
а [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0})) — `IAsyncEnumerable<T>`. Оба являются пустыми операциями для других провайдеров.

```csharp
session.From<SimpleEntity>().WithAsyncData(GetRows());

static async IAsyncEnumerable<SimpleEntity> GetRows()
{
    yield return new SimpleEntity { Id = 1 };
    await Task.Delay(0);
    yield return new SimpleEntity { Id = 2 };
}
```

## Поддерживаемое подмножество возможностей

Покрывается `InMemoryTests` и `InMemoryJoinTests`:

| Возможность | Подтверждение |
|---|---|
| Проекция: анонимная, примитив/скаляр, `Tuple` | `InMemoryTests.SelectPrimitive_ShouldReturnData`, `TestTuples` |
| [`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})), включая `==` по nullable и захваченным значениям | `InMemoryTests.TestWhere`, `Contains_ShouldFilterData` |
| Подзапрос, используемый как источник `FROM` (`session.From(subQuery)`) | `InMemoryTests.TestWhere_Subquery` |
| Буферизованные и асинхронные источники ([`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) / [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0}))) | `InMemoryTests.TestAsync` |
| Потоковая передача с [`Pipeline`](xref:NextORM.Core.QueryCommand`1.Pipeline(System.Object[])), с соблюдением отмены | `InMemoryTests.TestFetch`, `TestFetch_PipelineStopsOnCancellation` |
| [`Limit`](xref:NextORM.Core.Paging.Limit) / [`Offset`](xref:NextORM.Core.Paging.Offset) / [`First`](xref:NextORM.Core.EntityBuilderExtensions.First``1(NextORM.Core.EntityBuilder{``0})) / [`Single`](xref:NextORM.Core.EntityBuilderExtensions.Single``1(NextORM.Core.EntityBuilder{``0})) и их формы `OrDefault` | `InMemoryTests.Top_ShouldLimitData`, `First_ShouldReturnFirst`, `Single_ShouldReturnSingle` |
| [`OrderBy`](xref:NextORM.Core.EntityBuilder`1.OrderBy(System.Int32)) / [`OrderByDescending`](xref:NextORM.Core.EntityBuilder`1.OrderByDescending(System.Int32)), включая асинхронные источники | `InMemoryTests.OrderBy_ShouldSortData`, `OrderByOverAsyncSource_ShouldSortData` |
| Материализаторы [`ToArray`](xref:NextORM.Core.EntityBuilderExtensions.ToArray``1(NextORM.Core.EntityBuilder{``0},System.ReadOnlySpan{System.Object})) / [`ToHashSet`](xref:NextORM.Core.EntityBuilderExtensions.ToHashSet``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEqualityComparer{``0},System.ReadOnlySpan{System.Object})) / [`ToDictionary`](xref:NextORM.Core.EntityBuilderExtensions.ToDictionary``2(NextORM.Core.EntityBuilder{``0},System.Func{``0,``1},System.Collections.Generic.IEqualityComparer{``1},System.ReadOnlySpan{System.Object})) (и async) | `InMemoryTests.ToArray_ShouldReturnData`, `ToHashSet_ShouldReturnData`, `ToDictionary_ShouldReturnData` |
| [`Any`](xref:NextORM.Core.EntityBuilderExtensions.Any``1(NextORM.Core.EntityBuilder{``0})) и проецируемый `exists` | `InMemoryTests.SelectAny_ShouldReturnData`, [`Any`](xref:NextORM.Core.EntityBuilderExtensions.Any``1(NextORM.Core.EntityBuilder{``0})) |
| [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) по проекциям с равенством по значению | `InMemoryTests.TestDistinct` |
| Соединения: inner, left, right, full, cross, цепочкой до 8 таблиц | `InMemoryJoinTests.TestJoin`, `TestLeftJoin`, `TestRightJoinChained`, `TestFullJoinChained`, `TestCrossJoin8Tables_ShouldCloneAndMaterializeAtEveryArity` |
| Агрегаты [`Count`](xref:NextORM.Core.EntityBuilderExtensions.Count``1(NextORM.Core.EntityBuilder{``0}))/[`Sum`](xref:NextORM.Core.EntityBuilderExtensions.Sum``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Min`](xref:NextORM.Core.EntityBuilderExtensions.Min``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Max`](xref:NextORM.Core.EntityBuilderExtensions.Max``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Avg`](xref:NextORM.Core.EntityBuilderExtensions.Avg``1(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,System.Int32}}))/[`Stdev`](xref:NextORM.Core.EntityBuilderExtensions.Stdev``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Var`](xref:NextORM.Core.EntityBuilderExtensions.Var``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})) (буферизованные источники) | `InMemoryTests.Count_ShouldReturnRowCount`, `Sum_ShouldReturnSum`, `MinMax_ShouldReturnBounds`, `Avg_ShouldReturnAverage` |
| [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) / [`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) с агрегатами по группам (буферизованные источники) | `InMemoryTests.GroupBy_ShouldAggregatePerGroup`, `GroupBy_Having_ShouldFilterGroups`, `GroupBy_Avg_ShouldAggregatePerGroup`, `GroupBy_OrderByColumn_ShouldSortGroups` |
| Set-операции `UNION` / `UNION ALL` / `INTERSECT` / `INTERSECT ALL` / `EXCEPT` / `EXCEPT ALL` | `InMemoryTests.Union_ShouldRemoveDuplicates`, `UnionAll_ShouldKeepDuplicates`, `Intersect_ShouldReturnOnlyCommonRows`, `Except_ShouldReturnOnlyLeftRows`, `SetOperations_WhenChained_ShouldApplyLeftToRight` |
| [`Last`](xref:NextORM.Core.EntityBuilderExtensions.Last``1(NextORM.Core.EntityBuilder{``0})) / [`LastOrDefault`](xref:NextORM.Core.EntityBuilderExtensions.LastOrDefault``1(NextORM.Core.EntityBuilder{``0})) по упорядоченному запросу (обратный `ORDER BY`) | `InMemoryTests.Last_ShouldReturnLastOrderedRow`, `LastOrDefault_ShouldReturnLastOrderedRow` |
| Буферизованный подзапрос-источник (`session.From(cmd)`) с синхронной материализацией и агрегатами | `InMemoryTests.SubquerySource_SyncToList_ShouldReturnRows`, `SubquerySource_Count_ShouldReturnRowCount`, `SetOperation_AsSubquery_Count_ShouldReturnRowCount` |
| [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}})) (разворот, коррелированный) и [`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})) (сгруппированные строки внутренней стороны) | `InMemorySelectManyTests.SelectMany_Correlated_ShouldFlattenPerRow`, `GroupJoin_ShouldGroupInnerRows` |

Провайдер in-memory разделяет тот же fluent-API `EntityBuilder<T>`, что и SQL-провайдеры, поэтому один и тот же объект запроса
работает с обоими — **кроме** [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}}))/[`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})): они доступны только в in-memory, а на SQL-провайдере
сразу бросают `NotSupportedException` (см. [Ограничения](../advanced/limitations.md)).

## Семантика null в агрегатах

Для четырёх семейств вариативности провайдер in-memory совпадает с SQL-провайдерами:
`Stdev` и `Var` возвращают `null` при нуле или одном вносящем вклад непустом значении, `Stdevp` и
`Varp` — `null` при нуле и `0.0` при одном, а два и более значений сохраняют установленную формулу.
Неопределённый результат — `null`, а не подставленный ноль, поэтому один и тот же запрос возвращает
одинаковую форму на обоих бэкендах.

## Потоковое чтение LOB

Скалярные LOB-терминалы работают на провайдере in-memory. [`ToStream`](xref:NextORM.Core.QueryCommandExtensions.ToStream(NextORM.Core.QueryCommand{System.Byte[]},System.ReadOnlySpan{System.Object}))/`ToStreamAsync` возвращают `MemoryStream` над единственной спроецированной колонкой `byte[]`, а [`ToTextReader`](xref:NextORM.Core.QueryCommandExtensions.ToTextReader(NextORM.Core.QueryCommand{System.String},System.ReadOnlySpan{System.Object}))/`ToTextReaderAsync` — `StringReader` над единственной спроецированной `string`. Проекция должна быть ровно одной колонкой `byte[]`/`string`. Читается только первая строка; пустой результат и `NULL` в первом значении оба возвращают `Stream.Null`/`TextReader.Null` (скалярный API in-memory их не различает). Возвращённый объект — обычный BCL `MemoryStream`/`StringReader`, принадлежащий вызывающему, — на сессии освобождать нечего. Поскольку значение уже материализовано, выигрыша O(буфера) в памяти нет. Многоколоночный [`ToDataReader`](xref:NextORM.Core.QueryCommandExtensions.ToDataReader``1(NextORM.Core.QueryCommand{``0},System.ReadOnlySpan{System.Object})) остаётся неподдерживаемым (`NotSupportedException`: нет `DbDataReader`). См. [Потоковое чтение больших объектов](../guide/28-large-objects.md).

## Не поддерживается

Провайдер выбрасывает исключения вместо возврата неверных результатов:

- **Табличные функции** бросают `NotSupportedException` с сообщением, упоминающим провайдер in-memory.
  Табличную функцию базы данных нельзя вычислить в процессе.

  ```csharp
  var act = () => session
      .From(() => Tvf.SimpleTvf())
      .Select(it => new { it.Id })
      .ToList();
  // NotSupportedException: "... not supported by the in-memory provider."
  ```

- **[`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) по ссылочному типу без равенства по значению** бросает `NotSupportedException` с упоминанием
  `DISTINCT`: SQL сравнивает по значению, что тип CLR не может воспроизвести без переопределения
  `Equals`/`GetHashCode`. Спроецируйте анонимный тип или тип-значение, либо переопределите равенство.

  ```csharp
  session.From<SimpleEntity>().Distinct().ToList();
  // NotSupportedException: "DISTINCT is not supported by the in-memory provider for projection type ..."
  ```

- **Raw SQL** ([`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))) не поддерживается (`NotSupportedException`).
- **Агрегаты или [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) по источнику `IAsyncEnumerable`** бросают `NotSupportedException`; и то, и другое
  вычисляется для буферизованных источников `IEnumerable`.
- **Агрегаты с фильтром** (`SqlFunctions.Sql.count(e => filter)` и перегрузки `(value, filter)`) и
  **упорядочивание групп по выражению** бросают `NotSupportedException`; упорядочивайте группы по индексу колонки.
  Исключение — фильтрованная форма [`string_agg`](../scalar-functions/05-aggregates.md): она вычисляется
  in process, и вклад дают только строки, прошедшие предикат.
- **Set-операции по источнику `IAsyncEnumerable`** бросают `NotSupportedException`; операнды буферизуются.
- **[`Last`](xref:NextORM.Core.EntityBuilderExtensions.Last``1(NextORM.Core.EntityBuilder{``0}))/[`LastOrDefault`](xref:NextORM.Core.EntityBuilderExtensions.LastOrDefault``1(NextORM.Core.EntityBuilder{``0})) без `ORDER BY`** бросают `InvalidOperationException`: у запроса без
  упорядочивания нет определённой последней строки.
- **Агрегаты по асинхронному подзапросу-источнику** бросают `NotSupportedException`; буферизованные
  подзапросы сворачиваются.
- **Коррелированные подзапросы** (подзапрос, ссылающийся на внешнюю строку, например
  `SqlFunctions.Sql.exists(inner.Where(i => i.Id == outer.Id))`) вычисляются один раз на внешнюю
  строку для корреляции глубины один: скалярные подзапросы, агрегатные терминалы, `EXISTS` и `IN`
  работают в `SELECT`, `WHERE` и `ORDER BY` (см. [Подзапросы](../guide/07-subqueries.md#коррелированный-скалярный-подзапрос)).
  Глубина корреляции больше одной, ссылка на внешнюю строку во внутренней проекции или `ORDER BY`,
  коррелированный `GROUP BY`/`HAVING` и асинхронный внутренний источник бросают `NotSupportedException`.

## Различия провайдеров

В таблице показаны отличия этого провайдера от SQL-провайдеров:

| Аспект | In-memory |
|---|---|
| Пакет | ядро `nextorm` |
| Соединение | нет |
| SQL-текст | нет (дерево выражений вычисляется в процессе) |
| Маркеры параметров | не применимо |
| Источники TVF | `NotSupportedException` |
| Raw SQL | `NotSupportedException` |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | поддерживается (`MemoryStream`/`StringReader` над единственным материализованным значением; `ToDataReader` остаётся `NotSupportedException`) |
| [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) по типам без равенства по значению | `NotSupportedException` |
| Коррелированные подзапросы | `NotSupportedException` |
| [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}})) / [`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})) | поддерживаются (эти операторы доступны только в in-memory) |

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `MEM`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-mem"></a>[`QCC-001-MEM`](#qcc-001-mem) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-mem"></a>[`QCC-002-MEM`](#qcc-002-mem) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mem"></a>[`QCC-003-MEM`](#qcc-003-mem) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-mem"></a>[`QCC-004-MEM`](#qcc-004-mem) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mem"></a>[`QCC-005-MEM`](#qcc-005-mem) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mem"></a>[`QCC-006-MEM`](#qcc-006-mem) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-mem"></a>[`QCC-007-MEM`](#qcc-007-mem) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-mem"></a>[`QCC-008-MEM`](#qcc-008-mem) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-009-mem"></a>[`QCC-009-MEM`](#qcc-009-mem) | [Соединение `FULL JOIN`](../features/index.md#qcc-009) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-mem"></a>[`QCC-010-MEM`](#qcc-010-mem) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-mem"></a>[`QCC-011-MEM`](#qcc-011-mem) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-014-mem"></a>[`QCC-014-MEM`](#qcc-014-mem) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-015-mem"></a>[`QCC-015-MEM`](#qcc-015-mem) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll и ExceptAll](../guide/08-set-operations.md#intersectall-и-exceptall) |
| <a id="qcc-019-mem"></a>[`QCC-019-MEM`](#qcc-019-mem) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-mem"></a>[`QCC-020-MEM`](#qcc-020-mem) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-mem"></a>[`QCC-021-MEM`](#qcc-021-mem) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-mem"></a>[`QCC-022-MEM`](#qcc-022-mem) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-mem"></a>[`QCC-023-MEM`](#qcc-023-mem) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-mem"></a>[`QCC-024-MEM`](#qcc-024-mem) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-mem"></a>[`QEX-001-MEM`](#qex-001-mem) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-mem"></a>[`QEX-002-MEM`](#qex-002-mem) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-mem"></a>[`QEX-003-MEM`](#qex-003-mem) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-006-mem"></a>[`QEX-006-MEM`](#qex-006-mem) | [Поток `ToStream` для одной бинарной колонки](../features/index.md#qex-006) | [Терминалы](../guide/28-large-objects.md#терминалы) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-mem"></a>[`QFN-001-MEM`](#qfn-001-mem) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-mem"></a>[`QFN-002-MEM`](#qfn-002-mem) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-mem"></a>[`QFN-003-MEM`](#qfn-003-mem) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mem"></a>[`QFN-004-MEM`](#qfn-004-mem) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mem"></a>[`QFN-006-MEM`](#qfn-006-mem) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-mem"></a>[`QLN-001-MEM`](#qln-001-mem) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-mem"></a>[`QLN-002-MEM`](#qln-002-mem) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-mem"></a>[`QLN-003-MEM`](#qln-003-mem) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-mem"></a>[`DCX-001-MEM`](#dcx-001-mem) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-mem"></a>[`DCX-002-MEM`](#dcx-002-mem) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-mem"></a>[`DCX-003-MEM`](#dcx-003-mem) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация и использование](#регистрация-и-использование) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-mem"></a>[`DMP-001-MEM`](#dmp-001-mem) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-004-mem"></a>[`DWR-004-MEM`](#dwr-004-mem) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-mem"></a>[`SPE-001-MEM`](#spe-001-mem) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-005-mem"></a>[`PIN-005-MEM`](#pin-005-mem) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Обзор провайдеров](overview.md)
- [SQLite](sqlite.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [Переиспользование запросов: кэш или `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
- [Ограничения и функции вне области поддержки](../advanced/limitations.md)

---

Source: `tests/nextorm.core.tests/InMemory/Queries/InMemoryTests.cs:28,46,55,212,226,244,349,374`,
`tests/nextorm.core.tests/InMemory/Queries/InMemoryJoinTests.cs:14,47,64,107,145,162`,
`src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs`,
`src/nextorm.core/Builders/InMemoryCommandBuilder.cs`.
