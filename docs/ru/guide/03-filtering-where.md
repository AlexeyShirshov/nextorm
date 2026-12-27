# Фильтрация (WHERE)

Используйте `Where`, чтобы оставить только строки, соответствующие условию C#. Первый пример
использует таблицу `orders` из [быстрого старта](../getting-started/02-quickstart.md) и созданные там
`dataSession` с сущностью `IOrder`. В справочных примерах ниже используются тестовые сущности и данные,
указанные рядом с результатами.

**Перед началом:** пройдите [быстрый старт](../getting-started/02-quickstart.md).

## Обзор

[`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) оставляет строки, для которых условие истинно.
Добавляйте его после
[`From`](xref:NextORM.Core.DataSessionExtensions.From``1(NextORM.Core.IDataSession,System.Action{NextORM.Core.EntityMetadataBuilder{``0}}))
и до терминального метода запроса. Запрос выполняется при вызове терминального метода, например
[`ToListAsync`](xref:NextORM.Core.EntityBuilderExtensions.ToListAsync``1(NextORM.Core.EntityBuilder{``0},System.Object[])).
Каждый вызов `Where` возвращает новый построитель запроса, не меняя исходный. Несколько вызовов
`Where` объединяют условия через `and`; в одном вызове объединяйте условия с помощью `&&` или `||`.

То же условие можно выполнить для базы данных или провайдера in-memory. Провайдер in-memory
компилирует выражение и вычисляет его по своим данным.

## Найдите заказы по статусу

Если статус может меняться между вызовами, сохраните его в локальной переменной. Следующий запрос
возвращает идентификаторы и суммы оплаченных заказов:

```csharp
var status = "Paid";
var rows = await dataSession.From<IOrder>()
    .Where(order => order.Status == status)
    .OrderBy(order => order.Id)
    .Select(order => new { order.Id, order.TotalCents })
    .ToListAsync();
```

Запрос возвращает:

| Id | TotalCents |
|---:|-----------:|
| 1 | 2550 |
| 3 | 4250 |

Пример использует строки, созданные в [быстром старте](../getting-started/02-quickstart.md).
О том, как NextORM передаёт значение `status` в базу, см. раздел
[Захваченные параметры и `Parameter`](#захваченные-параметры-и-parameter).

В следующих справочных примерах используется отдельная тестовая модель `SimpleEntity` и
`ComplexEntity`, а не сущность `IOrder` из быстрого старта. Таблицы результатов используют тестовые
данные интеграционных тестов. О сопоставлении собственных сущностей см. раздел
[Сущности и метаданные](../getting-started/03-entities-and-metadata.md).

## Операторы сравнения

| C# | SQL | Примечания |
|---|---|---|
| `x.Id == 1` | `id = 1` | `=`; с учётом null (см. ниже) |
| `x.Id != 1` | `id != 1` | `!=` |
| `x.Id > 1` | `(id > 1)` | `>`; операнды сравнения заключаются в скобки |
| `x.Id >= 1` | `(id >= 1)` | `>=` |
| `x.Id < 1` | `(id < 1)` | `<` |
| `x.Id <= 1` | `(id <= 1)` | `<=` |

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Where(x => x.Id >= 9)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from simple_entity where (id >= 9)
```

## Обработка null

### Литералы null

Сравнение колонки, допускающей null, с литералом `null` — обычным `null` или приведением к nullable,
например `(int?)null`, — генерирует `is null` / `is not null` вместо `=` / `!=`:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Where(x => x.String == null)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from complex_entity where somestring is null
```

`!= null` генерирует `is not null`. Перезапись срабатывает, когда операндом сравнения является сам
литерал `null`, включая приведение к nullable `(int?)null` (и порождаемый компилятором nullable
`default`): оба оператора дают `is null` / `is not null` в `WHERE`, в агрегатных предикатах вроде
`Count` и в проецируемом сравнении.

### Захваченные nullable-значения

`==` и `!=` между колонкой nullable-типа значения или строкой и **захваченной** переменной
nullable/string-типа подчиняются семантике равенства с null из C# в обоих порядках операндов: null
равен null, null никогда не равен не-null значению, а два не-null значения сравниваются обычным
оператором провайдера. Операторы отношения `<`, `>`, `<=` и `>=` сохраняют обычное сравнение SQL и
**не** перезаписываются.

```csharp
int? captured = 42;

var rows = await dataSession.From<ComplexEntity>()
    .Where(x => x.Int == captured)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from complex_entity
 where ((nullableint is null and $captured is null)
     or (nullableint is not null and $captured is not null and nullableint = $captured))
```

`null == null` даёт true, а `null != null` — false; если null ровно с одной стороны, `==` даёт false,
а `!=` — true. Сравнение не-null значений сохраняет семантику `=`/`!=` провайдера — для строк это
коллация колонки, и nextorm не обещает коллацию CLR `string`. Перезапись определяется формой
выражения, а не значением во время выполнения: одно и то же выражение рендерит один и тот же SQL
независимо от того, содержит захваченная переменная `null` или значение.

### Явное null-safe-сравнение (`IS [NOT] DISTINCT FROM`)

Перезаписи выше автоматические и ограничены формой выражения. Когда сравнение должно быть двузначным
для **любых** операндов — в том числе для двух колонок — включите его явно через
[`SqlFunctions.Sql.is_not_distinct_from`](xref:NextORM.Core.CommonFunctions.is_not_distinct_from``1(``0,``0))
и [`SqlFunctions.Sql.is_distinct_from`](xref:NextORM.Core.CommonFunctions.is_distinct_from``1(``0,``0)):
оба возвращают non-nullable `bool`:

```csharp
int? captured = 42;

var rows = await dataSession.From<ComplexEntity>()
    .Where(x => SqlFunctions.Sql.is_not_distinct_from(x.Int, captured))
    .Select(x => new { x.Id })
    .ToListAsync();
```

Оба `NULL` равны, ровно один `NULL` не равен, а два не-null операнда сравниваются обычным сравнением
провайдера; `is_distinct_from` — дополнение. Обычные `==` / `!=` остаются ровно такими, как описано
выше, — помощник включается явно и никогда не меняет их SQL. Таблица истинности, рендеринг по
провайдерам и правила типизации — в разделе
[Null-safe-сравнение](../scalar-functions/04-conditionals-and-conversion.md#null-safe-сравнение-is-not-distinct-from).

### Проверка наличия (`HasValue`)

`HasValue` / `!HasValue` у смэппленной колонки `Nullable<T>` транслируются в `is not null` / `is null`
— отдельно или как часть `&&`/`||`:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Where(x => x.Int.HasValue)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from complex_entity where nullableint is not null
```

`!HasValue` генерирует `is null`. `Nullable<T>.Value` так не транслируется и остаётся вне перезаписи.

### Где применяется null-safe-перезапись

Итоговые формы поддерживаются в трёх позициях:

* предикаты в `WHERE`, включая тело коррелированного `Exists`;
* логические проекции `SELECT`;
* выражение `ON` в `JOIN`.

Остальная часть инструкции не меняется. Логическая проекция материализуется в non-nullable `bool`:
SQL Server отрисовывает `cast(case when ... then 1 else 0 end as bit)` своим обычным механизмом
легализации проекции, а остальные провайдеры выводят предикат напрямую. В `JOIN ON` меняется только
выражение `ON` — тип соединения, кардинальность и сохранение внешних строк не затрагиваются. В
ClickHouse формы `ON`, которые рендерили бы простой `IS NULL`, вместо этого отклоняются при подготовке
запроса — см. [Ограничения](../advanced/limitations.md#clickhouse-join-on-bare-is-null).

### Параметры и переиспользование плана

Захваченная переменная остаётся одним параметром команды и никогда не подставляется в текст. Для
одного запроса и одной захваченной переменной переходы `null → значение → null` сохраняют
побайтово тот же SQL и тот же кэшированный план, а каждое выполнение видит текущее значение и
возвращает свежие результаты. Тип параметра берётся из смэппленной колонки (или её конвертера), а не
из null во время выполнения, поэтому параметр SQL Server остаётся `Int`/`String`, а не
нетипизированным `DBNull`.

### Что не покрыто

Перезапись намеренно ограничена сравнением колонки с захваченной переменной nullable/string-типа.
Следующие случаи **не** становятся null-safe автоматически:

* сравнение nullable-колонки с другой nullable-колонкой — в `WHERE`, проекции `SELECT` или
  `JOIN ON`;
* `ORDER BY`, `GROUP BY`, `PARTITION BY`/`ORDER BY` оконных функций и `LIMIT BY` в ClickHouse;
* `Nullable<T>.Value`;
* вручную построенный `DefaultExpression`.

Обычные `==` / `!=` для этих операндов сохраняют трёхзначную логику SQL; если нужен двузначный
результат, используйте явный помощник
[null-safe-сравнения](#явное-null-safe-сравнение-is-not-distinct-from).

## Объединение предикатов

`&&` и `||` отображаются на `and` и `or` и заключаются в скобки как группа:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Where(x => x.Boolean == true && x.Id > 1)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from complex_entity where (b = 1 and (id > 1))
```

В PostgreSQL логический литерал - это `true` (`b = true`); в SQLite и SQL Server - `1`
(`b = 1`).

## Отрицание

`!` отображается на `not (...)` и инвертирует весь операнд:

```csharp
var ids = await dataSession.From<ComplexEntity>()
    .Where(x => !x.Boolean!.Value)
    .Select(x => x.Id)
    .ToListAsync();
```

```sql
select id
 from complex_entity where not (b)
```

Таблицы `Вывод:` ниже показывают строки, которые возвращает каждый пример на сид-данных интеграционных тестов (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Вывод:

| Id |
|----|
| 2 |
| 3 |

```csharp
.Where(x => !(x.Boolean!.Value && x.Id > 1L))
```

```sql
select id
 from complex_entity where not ((b and (id > 1)))
```

Когда отрицание проецируется, а не используется в фильтре, SQL Server вынужден материализовать его как
значение `bit` (`cast(case when not (b) then 1 else 0 end as bit)`); SQLite и PostgreSQL сохраняют
логический скаляр (`not (b)`).

## Арифметические и побитовые операторы

Арифметические операторы генерируются дословно и заключаются в скобки: `+`, `-`, `*`, `/` и `%`.

```csharp
var rows = await dataSession.From("simple_entity")
    .Where(tbl => tbl.GetInt64("id") + 2 == 1)
    .Select(tbl => new { Id = tbl.GetInt64("id") })
    .ToListAsync();
```

```sql
select id
 from simple_entity where (id + 2) = 1
```

Унарный минус - это `-(x)`, а дополнение до единицы - `~(x)`. Целочисленные побитовые операторы
отображаются следующим образом:

| C# | SQL | Примечания |
|---|---|---|
| `x.Id & 1` | `(id & 1)` | побитовое И |
| `x.Id \| 1` | `(id \| 1)` | побитовое ИЛИ |
| `x.Id << 1` | `(id << 1)` | сдвиг влево; недопустимо в T-SQL |
| `x.Id >> 1` | `(id >> 1)` | сдвиг вправо; недопустимо в T-SQL |
| `x.Id ^ 1` | - | XOR **не поддерживается** и выбрасывает `NotSupportedException` |

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Where(x => (x.Id & 1) == 1)
    .Select(x => new { x.Id })
    .ToListAsync();
```

```sql
select id
 from simple_entity where (id & 1) = 1
```

> Операторы сдвига генерируются буквально. SQLite и PostgreSQL принимают `<<` / `>>`; T-SQL -
> нет, поэтому запрос, использующий их, завершается ошибкой в SQL Server.

## COALESCE (`??`)

`??` превращается в функцию coalesce провайдера:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Select(x => new { x.Id, V = x.String ?? "" })
    .ToListAsync();
```

| Провайдер | SQL |
|---|---|
| SQLite | `select id, ifnull(somestring, '') as 'V' from complex_entity` |
| libSQL | `select id, coalesce(somestring, '') as 'V' from complex_entity` |
| SQL Server | `select id, isnull(somestring,'') as [V] from complex_entity` |
| PostgreSQL | `select id, coalesce(somestring, '') as "V" from complex_entity` |

## Условный оператор (`?:`) и switch

Тернарный оператор превращается в ANSI `CASE WHEN`:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Select(x => new { x.Id, Size = x.Id > 1 ? "big" : "small" })
    .ToListAsync();
```

```sql
select id, case when (id > 1) then 'big' else 'small' end as 'Size'
 from complex_entity
```

Условное выражение может появляться внутри предиката:

```csharp
var count = await dataSession.From<ComplexEntity>()
    .Where(x => (x.Int == null ? 0 : x.Int) == 1)
    .CountAsync();
```

```sql
select count(*)
 from complex_entity where case when nullableint is null then 0 else nullableint end = 1
```

Выражение C# `switch` по константным шаблонам превращается в поисковый `CASE`:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Select(e => new { e.Id, Label = e.Id switch { 1 => "one", 2 => "two", _ => "other" } })
    .ToListAsync();
```

```sql
select id, case when id = 1 then 'one' when id = 2 then 'two' else 'other' end as 'Label'
 from complex_entity
```

switch, в котором сравнение является вызовом метода (например, перегрузка сравнения строк, которую
компилятор C# использует для некоторых строковых шаблонов), не поддерживается и выбрасывает
`NotSupportedException`.

## Захваченные параметры и [`Parameter`](xref:NextORM.Core.SqlFunctions.Parameter``1(System.Int32))

Захваченная локальная переменная извлекается как именованный параметр команды. Константа, записанная
непосредственно в лямбде, остаётся в тексте SQL. Захваченные значения и
[`Parameter`](xref:NextORM.Core.SqlFunctions.Parameter``1(System.Int32)) позволяют базе повторно использовать план запроса с разными значениями:

```csharp
var threshold = 5L;
var rows = await dataSession.From<ComplexEntity>()
    .Where(x => x.Id > threshold)
    .Select(x => new { x.Id })
    .ToListAsync();
```

| Провайдер | SQL |
|---|---|
| SQLite | `select id from complex_entity where (id > $threshold)` |
| libSQL | `select id from complex_entity where (id > $threshold)` |
| SQL Server | `select id from complex_entity where (id > @threshold)` |
| PostgreSQL | `select id from complex_entity where (id > @threshold)` |

[`Parameter`](xref:NextORM.Core.SqlFunctions.Parameter``1(System.Int32)) объявляет параметр времени выполнения, значение которого передаётся терминальному
методу; это полезно, когда одна и та же форма запроса подготавливается или кэшируется и выполняется
многократно:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
    .Select(x => new { x.Id })
    .ToListAsync(42);
```

```sql
-- SQLite
select id
 from simple_entity where id = $norm_p0
```

Параметры времени выполнения именуются `norm_p{index}`; значение `42` привязывается к `norm_p0`
терминальным методом. См. [Кэш планов и переиспользование](../engine/03-plan-cache-and-reuse.md)
для правил времени жизни.

Захваченная локальная переменная регистрируется **один раз на утверждение**, сколько бы раз она ни
встречалась и в каком бы источнике ни находилась. Переменная, использованная дважды в `WHERE` поверх
join-проекции, получает один placeholder, а переменная, живущая только внутри присоединённого
derived-подзапроса, привязывается на окружающей команде:

```csharp
var v = 5;
var derived = dataSession.From<ComplexEntity>()
    .Where(c => c.Int == v)
    .Select(c => new { c.Id });

var rows = await dataSession.From<SimpleEntity>()
    .Join(derived, (s, d) => s.Id == d.Id)
    .Where(p => p.Item1.Id != v || p.Item2.Id != v)   // один параметр `@v`, переиспользуется
    .Select(p => new { p.Item1.Id })
    .ToListAsync();
```

```sql
-- SQLite
select t1.id
 from simple_entity as 't1'
 join (select id
 from complex_entity where nullableint = $v) as 't2' on cast(t1.id as bigint) = t2.id where (t1.id != $v or t2.id != cast($v as bigint))
```

Три обращения к `v` — в подзапросе и дважды в `WHERE` — дают один параметр `$v`, связанный один раз.

Не нужно заводить отдельную локальную переменную на каждое обращение, чтобы каждая ссылка получила
собственный параметр.

## `IN` и `Contains`

`SqlFunctions.Sql.@in` принимает колонку плюс `QueryCommand<T>`, нативный `IQueryable<T>`
(включая репозиторий), `IEnumerable<T>` или `params T[]`: статический тип источника
определяет маршрут — queryable становится SQL-подзапросом без лишнего отдельного `SELECT`
для источника, а коллекция — клиентским списком значений. Тот же объект, типизированный
как `IEnumerable<T>` (например, через `AsEnumerable()`, который сам по себе строки не
читает), остаётся на клиентском маршруте; рантайм-продвижения между ними нет:

```csharp
var values = new long[] { 1, 3, 10 };
var ids = await dataSession.From<ComplexEntity>()
    .Where(e => SqlFunctions.Sql.@in(e.Id, values))
    .Select(e => e.Id)
    .ToListAsync();
```

```sql
-- SQLite
select id
 from complex_entity where id in ($p0, $p1, $p2)
```

Вывод:

| Id |
|----|
| 1 |
| 3 |

`Contains` по захваченному `List<T>` или `T[]` порождает тот же предикат `IN`:

```csharp
var values = new List<long> { 1, 3 };
var ids = await dataSession.From<ComplexEntity>()
    .Where(e => values.Contains(e.Id))
    .Select(e => e.Id)
    .ToListAsync();
```

```sql
select id
 from complex_entity where id in ($p0, $p1)
```

Вывод:

| Id |
|----|
| 1 |
| 3 |

Особые случаи:

| Случай | SQL |
|---|---|
| Пустая коллекция | `where 1 = 0` (без параметров) |
| Один элемент | `where id in ($p0)` |
| Коллекция с `null` для колонки, допускающей null | `where (nullableint in ($p0) or nullableint is null)` |
| Коллекция, содержащая только `null` | `where nullableint is null` |

Захваченный список или массив захватывается деревом выражений по ссылке, но его значения встраиваются
в подготовленную команду. Когда коллекция изменяется или переприсваивается между выполнениями, nextorm
обнаруживает изменившуюся форму и перестраивает команду, поэтому второй [`ToList`](xref:NextORM.Core.EntityBuilderExtensions.ToList``1(NextORM.Core.EntityBuilder{``0},System.ReadOnlySpan{System.Object})) видит новые значения,
а не устаревшие результаты.

### `NOT IN`

Чтобы исключить значения, используй `SqlFunctions.Sql.not_in`. Как и `@in`, он принимает
подзапрос, `IEnumerable<T>` или отдельные значения:

```csharp
var ids = await dataSession.From<ComplexEntity>()
    .Where(e => SqlFunctions.Sql.not_in(e.Id, 1L, 3L))
    .Select(e => e.Id)
    .ToListAsync();
```

```sql
-- SQLite
select id
 from complex_entity where id not in ($p0, $p1)
```

Для поддерживаемых типов элементов PostgreSQL передаёт ненулевые значения списка одним
параметром-массивом и генерирует `id <> all(@p0)`.

Пустая коллекция не исключает ни одной строки. Если коллекция содержит `null` и колонка
допускает `NULL`, NextORM добавляет проверку `IS NOT NULL` вместо передачи `NULL` в списке.
Для подзапроса действуют правила обработки `NULL` в `NOT IN` выбранной СУБД.

### Коррелированные подзапросы с `IN` и `NOT IN`

И `SqlFunctions.Sql.@in`, и `SqlFunctions.Sql.not_in` принимают подзапрос с одной
колонкой, который может ссылаться на строку внешнего запроса. В этом примере
корреляцию задаёт условие `s.Id == c.Id`: `s` — строка подзапроса, `c` — строка
внешнего запроса.

Используй `@in`, чтобы оставить идентификаторы, для которых есть совпадение
в `ISimpleEntity`, и `not_in`, чтобы оставить идентификаторы без совпадения:

```csharp
var outer = dataSession.From<IComplexEntity>();
var inner = dataSession.From<ISimpleEntity>();

var matchingIds = await outer
    .Where(c => SqlFunctions.Sql.@in(
        (int)c.Id, inner.Where(s => s.Id == c.Id).Select(s => s.Id)))
    .Select(c => c.Id)
    .ToListAsync();

var missingIds = await outer
    .Where(c => SqlFunctions.Sql.not_in(
        (int)c.Id, inner.Where(s => s.Id == c.Id).Select(s => s.Id)))
    .Select(c => c.Id)
    .ToListAsync();
```

NextORM генерирует `IN (SELECT ...)` или `NOT IN (SELECT ...)` и подставляет
псевдоним внешней таблицы в подзапросе для ссылки на `c.Id`.

#### Использование репозитория как источника подзапроса

Если `app.SimpleEntity` — это `IRepository<ISimpleEntity>` из того же контекста
данных, используй `app.SimpleEntity.Select(s => s.Id)` для подзапроса без
фильтра. Чтобы связать его с внешним запросом, добавь условие перед `Select`:

```csharp
var missingIds = await outer
    .Where(c => SqlFunctions.Sql.not_in((int)c.Id, app.SimpleEntity
        .Where(s => s.Id == c.Id)
        .Select(s => s.Id)))
    .Select(c => c.Id)
    .ToListAsync();
```

### `GLOBAL IN` (ClickHouse)

Распределённый предикат ClickHouse `column GLOBAL IN (subquery | values)` доступен через
[`SqlFunctions.ClickHouse.global_in`](xref:NextORM.Core.ClickHouseFunctions.global_in``1(``0,NextORM.Core.QueryCommand{``0})), принимающий ту же
левую колонку и правую часть, что и [`SqlFunctions.Sql.@in`](xref:NextORM.Core.CommonFunctions.in``1(``0,NextORM.Core.QueryCommand{``0})):

```csharp
var values = new int[] { 1, 3 };
var ids = dataSession.From<ComplexEntity>()
    .Where(e => SqlFunctions.ClickHouse.global_in(e.Id, values))
    .Select(e => e.Id)
    .ToList();
```

```sql
select id
 from complex_entity where global in (@p0, @p1)
```

Отрицание через `!` в C# даёт `GLOBAL NOT IN`. Предикат требует
[`SupportsGlobalPredicates`](xref:NextORM.Core.ISqlDialect.SupportsGlobalPredicates) и доступен только
в ClickHouse; остальные провайдеры и контекст in-memory выбрасывают `NotSupportedException`.
Полный каталог — в разделе [Специфичный для провайдеров SQL](provider-specific-sql/overview.md).

## Lookup по захваченной коллекции (`dict[column]`)

Захваченные `Dictionary`, `List` или массив, индексируемые выражением запроса
(`dict[s.TenantRegistryId]`), транслируются в переносимый `CASE` по записям коллекции, поэтому все
реляционные провайдеры дают один и тот же предикат. Коллекция, объявленная интерфейсом
(`IReadOnlyList<T>`, `IReadOnlyDictionary<TKey,TValue>`, `IList<T>`, `IDictionary<TKey,TValue>` и
immutable-коллекции), распознаётся так же. Контексту in-memory трансляция не нужна: индексер
вычисляется как обычный C#.

```csharp
var synchronised = new Dictionary<int, DateTime> { [1] = firstSync, [2] = secondSync };
var due = await dataSession.From<Schedule>()
    .Where(s => synchronised[s.TenantRegistryId] > s.ScheduleDate)
    .Select(s => s.Id)
    .ToListAsync();
```

```sql
-- SQLite
select id
 from schedule
 where (case when tenant_registry_id = $p0 then $p1 when tenant_registry_id = $p2 then $p3 end > schedule_date)
```

Коллекция читается на клиенте, поэтому каждый ключ и значение передаются параметрами (число
параметров зависит от числа записей, и эта форма входит в ключ плана, так что выросшая или
переназначенная коллекция перестраивает команду, а не переиспользует устаревший план).

| Случай | Поведение |
|---|---|
| Ключ — выражение запроса | `case when key = @k then @v … end` |
| Ключ — константа (`dict[5]`) | вычисляется на клиенте и передаётся одним параметром |
| Ключа нет во время выполнения | в `CASE` нет подходящей ветки, результат `NULL` (в C# был бы `KeyNotFoundException`) |
| Пустая коллекция | `NotSupportedException` |
| Lookup вне `Where`/pre-where | `NotSupportedException` |
| Коллекция, объявленная интерфейсом (`IReadOnlyList<T>`, `IReadOnlyDictionary<TKey,TValue>`, …) | распознаётся так же, как конкретные типы |
| Поэлементный доступ к серверному массиву/JSON, кастомный индексер | `NotSupportedException` (нет переносимой SQL-формы) |

Lookup, ключ которого ссылается на колонку запроса, требует, чтобы **форма** коллекции входила в ключ
плана: число ветвей `CASE` — и связанных с ними параметров — равно числу записей, а дерево выражения
это число не несёт. Движок сворачивает форму при подготовке условия (клоз `Where`/`Having` и pre-where),
поэтому индексируемый lookup поддерживается именно там. В любом другом месте (проекция, `OrderBy`,
`GroupBy`, ...) на **кэшируемой** команде форма не попадёт в ключ плана, и команда отклоняется с
`NotSupportedException` — вместо риска получить устаревший план с неверным числом параметров. Два
случая остаются допустимыми везде:

- **ключ-константа** (`dict[5]`) сворачивается в один параметр, поэтому формы не требует;
- команда, подготовленная **без кэша** (`GetPreparedQueryCommand(..., storeInCache: false)`), не имеет
  плана, который надо защищать, поэтому lookup просто вычисляется.

Если значение lookup нужно в проекции — перенесите условие в `Where`, подготовьте команду без кэша или
вычислите lookup на клиенте после запроса.

## Предикаты шаблонов и подзапросов

`SqlFunctions.Sql.like`, `SqlFunctions.Sql.exists`, `SqlFunctions.Sql.any` и `SqlFunctions.Sql.all` - оставшиеся вспомогательные
предикаты:

| Выражение | SQL |
|---|---|
| `x.String.Contains("df")` | `somestring like '%df%'` |
| `x.String.StartsWith("xx")` | `somestring like 'xx%'` |
| `x.String.EndsWith("sd")` | `somestring like '%sd'` |
| `x.String.Contains("a%b_c")` | `somestring like '%a\%b\_c%' escape '\'` |
| `SqlFunctions.Sql.like(x.String, "%a%")` | `somestring like '%a%'` |
| `SqlFunctions.Sql.like(x.String, "%a!%", "!")` | `somestring like '%a!%' escape '!'` |
| `SqlFunctions.Sql.exists(query)` | `exists(<query>)` |
| `x.Id == SqlFunctions.Sql.any(query)` | `id = any(<query>)` |
| `x.Id == SqlFunctions.Sql.all(query)` | `id = all(<query>)` |
| `SqlFunctions.Postgres.any(x, array)` | `x = any(@array)` (PostgreSQL) |
| `x == SqlFunctions.Postgres.any(array)` | `x = any(@array)` (PostgreSQL) |
| `SqlFunctions.Sql.contains(x.String, "foo")` | `contains(somestring, 'foo')` (SQL Server) |
| `SqlFunctions.Sql.freetext(x.String, "foo")` | `freetext(somestring, 'foo')` (SQL Server) |

`SqlFunctions.Sql.contains`/`SqlFunctions.Sql.freetext` — предикаты полнотекстового поиска
([`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText), отрисовываются через [`MakeFullText`](xref:NextORM.Core.ISqlDialect.MakeFullText(System.String,System.String,System.String))); колонка должна быть
полнотекстово проиндексирована. SQL Server отрисовывает `contains`/`freetext` (при проецировании
материализуются в `bit`), PostgreSQL — `to_tsvector(col) @@ plainto_tsquery(search)` (или
`websearch_to_tsquery` для `freetext`), MySQL/MariaDB — `match(col) against(search in boolean mode) > 0`
(режим natural language для `freetext`).

Скалярный подзапрос также допустим в `WHERE`: одно-строчный терминал в правой части (`First`,
`Single`, их формы `*OrDefault` или агрегат, например `Count`) отрисовывается как `select` в
скобках и может ссылаться на внешнюю строку (коррелированный). Агрегатный терминал (`Count()`,
`Sum(x)`, `Min`/`Max`/`Avg`) может также стоять слева от сравнения, например
`Where(p => children.Where(c => c.ParentId == p.Id).Sum(c => c.Amount) > 6)`. Эти формы, а также все
позиции подзапросов и ограничения in-memory провайдера описаны в
[Подзапросы](07-subqueries.md#коррелированный-скалярный-подзапрос).

Для захваченного шаблона подстановочные знаки конкатенируются вокруг параметра во время построения,
например `somestring like '%' || $needle || '%'` в SQLite. `any` и `all` не поддерживаются движком
SQLite и завершаются ошибкой при выполнении оператора. Для **массива** они требуют PostgreSQL, где
массив целиком привязывается как один параметр; см.
[Массивы](../scalar-functions/06-arrays.md#массивы-postgresql).

## Отображение функций и операторов

| Конструкция C# | SQL |
|---|---|
| `==` / `!=` | `=` / `!=`; `is` / `is not` для литерала `null` (включая `(int?)null`); захваченные nullable/string-значения подчиняются семантике равенства с null из C# (см. [Обработка null](#обработка-null)) |
| `SqlFunctions.Sql.is_not_distinct_from` / `is_distinct_from` | двузначное null-safe-сравнение — нативные `IS [NOT] DISTINCT FROM` / `IS` / `<=>`, эмуляция в SQL Server и ClickHouse (см. [Null-safe-сравнение](../scalar-functions/04-conditionals-and-conversion.md#null-safe-сравнение-is-not-distinct-from)) |
| `>`, `>=`, `<`, `<=` | `>`, `>=`, `<`, `<=` (в скобках); не null-safe |
| `&&` / `\|\|` | `and` / `or` |
| `!` | `not (...)`; в логической проекции `SELECT` SQL Server приводит предикат к `bit` |
| `+ - * / %` | `+ - * / %`; строковый `+` - это `\|\|` в SQLite/PostgreSQL и `+` в SQL Server |
| `&` / `\|` | `&` / `\|` |
| `<<` / `>>` | `<<` / `>>` |
| `^` | не поддерживается (`NotSupportedException`) |
| `~x` | `~(x)` |
| `-x` | `-(x)` |
| `??` | `ifnull` (SQLite), `isnull` (SQL Server), `coalesce` (PostgreSQL) |
| `?:` | `case when ... then ... else ... end` |
| `switch` | поисковый `case when ... then ... end` |
| `SqlFunctions.Sql.@in` / `Contains` | `in (...)` |
| `SqlFunctions.Sql.like` / `Contains` / `StartsWith` / `EndsWith` | `like` |
| `SqlFunctions.Sql.contains` / `SqlFunctions.Sql.freetext` | `contains` / `freetext` (SQL Server); сопоставление `@@` (PostgreSQL); `match ... against` (MySQL/MariaDB) |

## Различия провайдеров

| Провайдер | Поведение |
|---|---|
| SQLite | Параметры используют `$` (`$norm_p0`); `??` - это `ifnull`; логические литералы - `1` / `0`; `any` / `all` недоступны. |
| libSQL | Параметры используют `$` (`$norm_p0`); `??` - это `coalesce`; логические литералы - `1` / `0`; `any` / `all` недоступны. |
| SQL Server | Параметры используют `@`; `??` - это `isnull`; логические литералы - `1` / `0`; проецируемый логический предикат оборачивается в `cast(case ... as bit)`; сдвиги недопустимы в T-SQL. |
| PostgreSQL | Параметры используют `@`; `??` - это `coalesce`; логические литералы - `true` / `false`; логические скаляры не требуют приведения. |
| MySQL | Параметры используют `@`; `??` - это `coalesce`; логические литералы - `1` / `0`; `any` / `all` недоступны; побитовое дополнение целого отрисовывается как `(-(x) - 1)`. |
| MariaDB | То же, что MySQL: параметры `@`, `coalesce`, логические `1` / `0`, `any` / `all` недоступны. |
| ClickHouse | Параметры используют `@` (драйвер переписывает их в `{name:Type}`); `??` - это `coalesce`; логические литералы - `true` / `false`; `any` / `all` недоступны; `global_in` добавляет распределённый предикат `GLOBAL IN`. |
| In-memory | Предикаты компилируются как делегаты .NET; префикса параметров и генерации SQL нет. |

## Что дальше

Продолжите с раздела [Проекции](02-projections.md), чтобы выбрать возвращаемые поля, или перейдите к
[соединениям](04-joins.md), чтобы объединить строки связанных таблиц.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`QCC-001`](../features/index.md#qcc-001) | Фильтр `Where` по сравнению свойства со значением |

## См. также

* [Запросы и проекции](../engine/index.md)
* [Сортировка и постраничная выборка](06-sorting-and-paging.md)
* [Скалярные функции](../scalar-functions/index.md)
* [Подзапросы](07-subqueries.md)
* [Специфичный для провайдеров SQL](provider-specific-sql/overview.md)
* [Ограничения и возможности вне области охвата](../advanced/limitations.md)

---

Source: `tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:187`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:202`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:216`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:230`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:244`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:254`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:276`,
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.Conditional.cs:9`,
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.Unary.cs:8`,
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.In.cs:9`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:602`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:664`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:775`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:821`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:997`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:1051`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:1107`,
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:422`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:367`,
`src/nextorm.core/Query/SqlFunctions/SqlFunctions.cs:185`;
`src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs:2032`.
