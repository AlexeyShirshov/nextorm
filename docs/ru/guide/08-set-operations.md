# Операции над множествами

> Объединяйте результаты двух запросов. Выбирайте операцию по тому, нужно ли удалить дубликаты, оставить общие строки или исключить строки правой стороны.

**Предварительные требования:** [Запросы и проекции](../engine/index.md) · [Подзапросы](07-subqueries.md) · [SELECT DISTINCT](09-distinct.md)

## Обзор

У каждого [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1) есть шесть методов, которые
сочетают его результат с другим запросом и возвращают новый запрос. Выберите операцию по нужному
результату:

* `Union` объединяет результаты и удаляет дубликаты, а `UnionAll` сохраняет их.
* `Intersect` оставляет строки, присутствующие с обеих сторон, а `Except` — только строки левой стороны.
* Варианты `IntersectAll` и `ExceptAll` сохраняют количество повторений.

| Метод | Ключевое слово SQL | Сохраняет дубликаты | Правая сторона по селектору |
|---|---|---|---|
| `Union(query)` / `Union<TEntity>(selector)` | `union` | нет | `Union<TEntity>(selector)` |
| `UnionAll(query)` / `UnionAll<TEntity>(selector)` | `union all` | да | `UnionAll<TEntity>(selector)` |
| `Intersect(query)` / `Intersect<TEntity>(selector)` | `intersect` | нет | `Intersect<TEntity>(selector)` |
| `IntersectAll(query)` / `IntersectAll<TEntity>(selector)` | `intersect all` | да | `IntersectAll<TEntity>(selector)` |
| `Except(query)` / `Except<TEntity>(selector)` | `except` | нет | `Except<TEntity>(selector)` |
| `ExceptAll(query)` / `ExceptAll<TEntity>(selector)` | `except all` | да | `ExceptAll<TEntity>(selector)` |

Правый запрос может проецировать другой тип элемента, если формы результатов совпадают. Например,
`SimpleEntity.Select(it => it.Id).Union(ComplexEntity.Select(it => (int)it.Id))` объединяет две проекции
идентификаторов.

Перегрузка с селектором (`Union<TEntity>(selector)` и аналоги) преобразует `TEntity` правой стороны в
`TResult` левой. Если справа нужен другой тип CLR, используйте явную перегрузку
`Union<T>(QueryCommand<T>)`.

Результат сам является [`QueryCommand`](xref:NextORM.Core.QueryCommand), поэтому его можно выполнить через `From(result)` или
применить к нему ещё одну операцию над множествами. **Цепочка применяется слева направо**: каждая
новая операция объединяет накопленную левую сторону со следующим запросом, и внутри цепочки
действует стандартный приоритет операторов (`(A except B) intersect C`, а не
`A except (B intersect C)`).

Те же шесть операций доступны также напрямую на
[`EntityBuilder<T>`](xref:NextORM.Core.EntityBuilder`1): `builder.Union(otherBuilder)` (или правая
сторона `QueryCommand`) возвращает билдер поверх объединённой команды, поэтому терминалы, такие как
`Count()`/`ToList()`, работают без явной обёртки `From(result)`. Это относится и к нетипизированным
источникам — `session.From("t").Union(session.From("t"))` компонует два источника по имени таблицы с рендером
`select * union select *`.

Поддержка зависит от операции и версии сервера. См. [различия между провайдерами](#различия-между-провайдерами).

## Union и UnionAll

```csharp
var distinct = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Union(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var all = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .UnionAll(dataSession.From<ISimpleEntity>().Select(it => it.Id));
```

```sql
select id
 from simple_entity
 union 
select id
 from simple_entity
```

```sql
select id
 from simple_entity
 union all 
select id
 from simple_entity
```

Сторонами также могут быть разные сущности, если типы элементов совпадают. В наборе интеграционных
тестов `SimpleEntity` (ids `1..10`) объединяется через union с `ComplexEntity` (ids `1..3`),
приведённой к `int`, поэтому объединение с устранением дубликатов даёт 10 строк, а [`UnionAll`](xref:NextORM.Core.QueryCommand`1.UnionAll``1(NextORM.Core.QueryCommand{``0})) той же
пары — 13:

```csharp
var distinctCount = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => it.Id)
        .Union<IComplexEntity>(it => (int)it.Id)).Count(); // 10

var allCount = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => it.Id)
        .UnionAll<IComplexEntity>(it => (int)it.Id)).Count(); // 13
```

## Intersect и Except

`Intersect` возвращает значения, присутствующие с обеих сторон. `Except` оставляет значения, которые
есть только слева.

```csharp
var common = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Intersect(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var onlyLeft = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Except(dataSession.From<ISimpleEntity>().Select(it => it.Id));
```

```sql
select id
 from simple_entity
 intersect 
select id
 from simple_entity
```

```sql
select id
 from simple_entity
 except 
select id
 from simple_entity
```

Между разными сущностями: поскольку `simple_entity` содержит ids `1..10`, а `complex_entity` —
`1..3`, `INTERSECT` оставляет `1, 2, 3`, а `EXCEPT` — `4..10`.

## Цепочка выполняется слева направо

```csharp
// (simple EXCEPT complex) INTERSECT simple = {4..10} INTERSECT {1..10} = {4..10}.
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Except(dataSession.From<IComplexEntity>().Select(it => (int)it.Id))
    .Intersect(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var count = dataSession.From(cmd).Count(); // 7
```

## IntersectAll и ExceptAll

Варианты `All` сохраняют количество дубликатов. PostgreSQL, MariaDB (10.4+) и ClickHouse
выполняют `INTERSECT ALL` и `EXCEPT ALL` в SQL. Провайдер In-memory вычисляет
обе операции по буферизованным источникам.

```csharp
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .IntersectAll(dataSession.From<IComplexEntity>().Select(it => (int)it.Id));

dataSession.From(cmd).Count();
```

```sql
-- PostgreSQL
select id
 from simple_entity
 intersect all 
select id
 from simple_entity
```

```csharp
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .ExceptAll(dataSession.From<IComplexEntity>().Select(it => (int)it.Id));

dataSession.From(cmd).Count();
```

Если диалект не поддерживает операцию, подготовка запроса выбрасывает `NotSupportedException`. В
сообщении указано её имя (`"The IntersectAll set operation is not supported by this SQL dialect"`).

## Ключевые операции над множествами (`UnionBy` / `IntersectBy` / `ExceptBy`)

Ключевые варианты сравнивают строки по селектору ключа, а не по всей строке. Это операции
движка в `QueryCommand` и в `EntityBuilder<T>`, и `Queryable.UnionBy` / `IntersectBy` /
`ExceptBy` отображаются на них:

```csharp
var cmd = dataSession.From<IComplexEntity>()
    .UnionBy(dataSession.From<IComplexEntity>().Where(it => it.Id >= 2), it => it.Int);
```

* `UnionBy(other, keySelector)` оставляет по одной строке на ключ; побеждает первое вхождение,
  сначала левая сторона, затем правая, поэтому полезная нагрузка берётся от первой строки с
  этим ключом.
* `IntersectBy(otherKeys, keySelector)` оставляет первые вхождения слева, чей ключ присутствует
  среди ключей правой стороны.
* `ExceptBy(otherKeys, keySelector)` оставляет первые вхождения слева, чей ключ отсутствует
  среди ключей правой стороны.

Два ключа `null` образуют один ключ: в `UnionBy` они дедуплицируются друг с другом, в
`IntersectBy` совпадают, а в `ExceptBy` отсекаются ключом `null` справа. Порядок выдачи не
гарантируется без `OrderBy` (или постраничной выдачи) после ключевой операции. Ключевая
операция должна быть последней операцией над множествами в цепочке — оберните результат в
`From(...)`, прежде чем применять следующую операцию, — и обе стороны должны проецировать
именованные столбцы. Формы, которые невозможно отрендерить (например, операнды с `*` или
дальнейшая операция над множествами непосредственно поверх ключевого результата), выбрасывают
`NotSupportedException` с указанием причины вместо перехода к семантике всей строки.
LINQ-перегрузки со компаратором (`UnionBy(..., comparer)` и аналогичные) также выбрасывают
`NotSupportedException` с указанием причины.

## Запрос результата операции над множествами

Операция над множествами возвращает запрос. Чтобы продолжить работу с результатом, передайте его в
[`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)):

```csharp
var cmd = dataSession.From<IComplexEntity>().Select(it => it.Int)
    .Distinct()
    .Union(dataSession.From<IComplexEntity>().Select(it => it.Int));

var count = dataSession.From(cmd).Count(); // 2
```

Результат, типизированный как сущность, можно проецировать таким же образом:

```csharp
var count = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => new { it.Id })
        .Union(dataSession.From<IComplexEntity>().Select(it => new { it.Id })))
    .Count();
```

### Прямое чтение одного скалярного столбца

Если обе стороны проецируют один скалярный столбец, `From(cmd)` сразу материализует строки, а не
объекты. `UnionAll` при этом сохраняет дубликаты:

```csharp
var left = dataSession.From<ISimpleEntity>().Where(it => it.Id <= 2).Select(it => it.Id);
var right = dataSession.From<ISimpleEntity>().Where(it => it.Id >= 2 && it.Id <= 3).Select(it => it.Id);

var rows = dataSession.From(left.UnionAll(right)).ToList(); // 1, 2, 2, 3
```

Результат не зависит от состояния общего кэша списка выборки для этого типа: пуст ли он или заполнен
предыдущим чтением скаляра. Производное чтение строит собственную форму из одного столбца и не
использует и не перезаписывает запись кэша. Для производного источника с несколькими столбцами
по-прежнему нужен внешний `Select` (см.
[Подзапросы](07-subqueries.md#подзапрос-как-источник-from)).

## Различия между провайдерами

В таблице собраны фичи из этого гайда. Коды ведут в каталог. **✓** — провайдер поддерживает эту форму; **—** — форма недоступна.

| Провайдер | `Union` ([`QCC-014`](../features/index.md#qcc-014))<br>`UnionAll` ([`QCC-019`](../features/index.md#qcc-019)) | `Intersect` ([`QCC-020`](../features/index.md#qcc-020))<br>`Except` ([`QCC-021`](../features/index.md#qcc-021)) | `IntersectAll` / `ExceptAll` ([`QCC-015`](../features/index.md#qcc-015)) | `UnionBy` ([`QCC-022`](../features/index.md#qcc-022))<br>`IntersectBy` ([`QCC-023`](../features/index.md#qcc-023))<br>`ExceptBy` ([`QCC-024`](../features/index.md#qcc-024)) |
| --- | :---: | :---: | :---: | :---: |
| [SQLite](../connecting-providers/sqlite.md#поддерживаемые-фичи) | ✓ | ✓ | — | ✓ |
| [libSQL](../connecting-providers/libsql.md#поддерживаемые-фичи) | ✓ | ✓ | — | ✓ |
| [PostgreSQL](../connecting-providers/postgres.md#поддерживаемые-фичи) | ✓ | ✓ | ✓ | ✓ |
| [SQL Server](../connecting-providers/sqlserver.md#поддерживаемые-фичи) | ✓ | ✓ | — | ✓ |
| [MySQL](../connecting-providers/mysql.md#поддерживаемые-фичи) | ✓ | ✓ | — | ✓ |
| [MariaDB](../connecting-providers/mariadb.md#поддерживаемые-фичи) | ✓ | ✓ | ✓ | ✓ |
| [ClickHouse](../connecting-providers/clickhouse.md#поддерживаемые-фичи) | ✓ | ✓ | ✓ | ✓ |
| [MongoDB](../connecting-providers/mongodb.md#поддерживаемые-фичи) | — | — | — | — |
| [Valkey Search](../connecting-providers/valkey.md#поддерживаемые-фичи) | — | — | — | — |
| [OData](../connecting-providers/odata.md#поддерживаемые-фичи) | — | — | — | — |
| [CSV/XLSX](../connecting-providers/file.md#поддерживаемые-фичи) | — | — | — | — |
| [In-memory](../connecting-providers/in-memory.md#поддерживаемые-фичи) | ✓ | ✓ | ✓ | ✓ |

Поддержка зависит от версии и формы запроса:

- Для `Intersect` и `Except` на MySQL нужна версия 8.0.31 или новее. NextORM отклоняет `IntersectAll` и `ExceptAll` у этого провайдера.
- Для `Intersect`, `Except` и их вариантов `All` на MariaDB нужна версия 10.4 или новее.
- In-memory выполняет операции над множествами над буферизованными источниками. Для операций, сравнивающих строки целиком, нужен одинаковый тип результата с обеих сторон.

См. [матрицу фичей](../features/feature-matrix.md#qcc-014) для сопоставления с другими операциями запросов.

## См. также

- [SELECT DISTINCT](09-distinct.md) - [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) и операции над множествами взаимодействуют.
- [Подзапросы](07-subqueries.md) - запрос операции над множествами можно использовать как источник `FROM`.
- [Запросы и проекции](../engine/index.md)

---

Source: `tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.SetOperations.cs:8`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:743,761`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:49,69,89`,
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:62,102`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:48,88`.
