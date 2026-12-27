# Провайдер MySQL

> Используйте `nextorm.mysql` для MySQL 8.x. Провайдер формирует SQL с параметрами `@name`, идентификаторами в обратных кавычках, конкатенацией `concat(...)`, постраничной выборкой `limit`/`offset` и именами агрегатов стандартного отклонения и дисперсии.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

На [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) доступны две перегрузки
(`src/nextorm.mysql/DI/MySqlDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MySql;

// Из строки подключения.
var builder = new DataSessionBuilder()
    .UseMySqlSession("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

// Из существующего соединения, принадлежащего вызывающему коду.
using var connection = new MySqlConnector.MySqlConnection("Server=localhost;Database=app");
var byConnection = new DataSessionBuilder().UseMySqlSession(connection);

using var session = builder.CreateDataSession();   // IDataSession
```

Также можно создать контекст напрямую (именно так поступают тесты провайдера):

```csharp
using NextORM.Core;
using NextORM.MySql;

using IDataSession session = new MySqlDataSession(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataSessionBuilder());
```

## Конкатенация строк

Диалект преобразует сложение строк в C# в вызов `concat(...)`:

```csharp
var query = session.From<ISimpleEntity>().Select(x => new { Label = "id:" + x.Id });
```

Сгенерированный SQL:

```sql
select concat('id:', id) as `Label`
 from simple_entity
```

## Разбиение на страницы

Используйте `Page`, чтобы задать число строк и смещение, или `Offset`, чтобы задать смещение без
ограничения числа строк:

```csharp
session.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // limit 18446744073709551615 offset 10
```

## Обзор

[`MySqlDataSession`](xref:NextORM.MySql.MySqlDataSession) (`src/nextorm.mysql/MySqlDataSession.cs`) оборачивает `MySqlConnector`. Он создаёт
`MySqlConnection` из строки подключения и возвращает [`Instance`](xref:NextORM.MySql.MySqlDialect.Instance) из свойства `Dialect`.
[`MySqlDialect`](xref:NextORM.MySql.MySqlDialect) (`src/nextorm.mysql/MySqlDialect.cs`) — это диалект:

### Синтаксис SQL и функции

- маркер параметра `@name`;
- идентификаторы и псевдонимы квотируются обратными кавычками;
- конкатенация строк использует функцию `concat(a, b, ...)` — инфиксный `||` в MySQL является
  логическим ИЛИ, если не включён режим `PIPES_AS_CONCAT`, поэтому диалект его не выдаёт;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) формирует `coalesce(a, b)`;
- [`MakeStringLength`](xref:NextORM.Core.ISqlDialect.MakeStringLength(System.String)) формирует `char_length(x)` (`length()` в MySQL считает байты);
- [`MakeNow`](xref:NextORM.Core.ISqlDialect.MakeNow(System.Boolean)) формирует `now()` для локального времени и `utc_timestamp()` для UTC;
- `stdev`/`stdevp`/`var`/`varp` отображаются в `stddev_samp`/`stddev_pop`/`var_samp`/`var_pop`
  (`stddev` и `variance` в MySQL — синонимы *популяционных* величин);
- преобразование CLR-типа формирует MySQL-цель `CAST` (`signed`/`unsigned` для целых,
  `double`, `decimal`, `char`, `datetime`), а не через ANSI `bigint`/`integer`;
- унарное дополнение формируется как `(-(x) - 1)`, потому что `~` в MySQL даёт беззнаковое
  64-битное значение, которое переполняет знаковый CLR-целый тип;
- символ `ESCAPE` в предикате `LIKE` записывается независимым от режимов токеном `_utf8mb4 X'5c'`,
  поэтому `NO_BACKSLASH_ESCAPES`, `ANSI_QUOTES` и настройка драйвера `NoBackslashEscapes` не могут
  изменить его смысл;
- разбиение на страницы — `limit n` / `limit n offset m`; offset без limit превращается в
  `limit 18446744073709551615 offset m`, потому что MySQL принимает `offset` только вместе с `limit`;
- функции сведений о сеансе ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions)) формируют
  `SqlFunctions.Sql.current_user`/`session_user`/`current_database`/`version` как `current_user()`/`session_user()`/
  `database()`/`version()`, а `current_schema` — как `schema()`;
- агрегат произвольного значения [`SqlFunctions.Sql.any_agg`](xref:NextORM.Core.CommonFunctions.any_agg``1(``0)) формирует
  `ANY_VALUE(x)` ([`SupportsAnyValueAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyValueAggregate), MySQL 5.7+);
- переносимый условный [`SqlFunctions.Sql.iif`](xref:NextORM.Core.CommonFunctions.iif``1(System.Boolean,``0,``0)) формирует
  `if(condition, a, b)` ([`Iif`](xref:NextORM.Core.ISqlDialect.Iif), [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))).

### Семантика агрегатов

Агрегаты вариативности следуют общему контракту кардинальности: `Stdev`/`Var` дают `null` при нуле или
одном вносящем вклад значении, `Stdevp`/`Varp` — `null` при нуле и `0.0` при одном. Одно ограничение
провайдера не связано с nullable-результатом: MySQL 8.4 отклоняет `DISTINCT` внутри
`STDDEV_SAMP`/`STDDEV_POP`/`VAR_SAMP`/`VAR_POP` (`stddev_samp(distinct x)` завершается синтаксической
ошибкой). Диалект продолжает генерировать это написание для форм `*_distinct`, поэтому гарантирован только
SQL-текст, а живой запрос distinct-дисперсии на MySQL 8.4 не заявлен как поддерживаемый.

## Строковые литералы и параметры

Каждое встроенное текстовое значение записывается в независимой от режимов форме `_utf8mb4 X'…'` —
шестнадцатеричном UTF-8-литерале в верхнем регистре. Это относится и к операндам в позициях, где
грамматика принимает только литерал. Поэтому смысл значения не зависит от `sql_mode`, `ANSI_QUOTES`,
`NO_BACKSLASH_ESCAPES` или настройки драйвера `NoBackslashEscapes`.

**Место текстового параметра**, принадлежащее nextorm в запросе на чтение, сохраняет маркер `@name`
в кэшированной команде. Во время выполнения nextorm заменяет этот маркер тем же литералом
`_utf8mb4 X'…'` и не передаёт параметр драйверу. Перед следующим выполнением команда возвращается к
каноническому тексту и привязкам. Мутации (`INSERT`/`UPDATE`/`DELETE`) не подготавливаются: nextorm
сразу подставляет их текстовые значения при генерации SQL и не сохраняет шаблон.

В `GROUP_CONCAT ... SEPARATOR` грамматика принимает только текстовый литерал. **Константный**
разделитель записывается как литерал с удвоенными апострофами; допустимы символы из диапазона
`U+0020`–`U+007E`, кроме обратной косой черты. Неконстантные, `null`, содержащие обратную косую черту,
NUL или другой непечатаемый ASCII-символ разделители отклоняются с `NotSupportedException`, в котором
указан MySQL/MariaDB. При этом не создаётся маркер параметра или некорректный SQL, а значение не выводится.

```csharp
var query = session.From<IComplexEntity>().Where(e => e.String == "O'Brien").Select(e => e.Id);
```

```sql
-- слот текстового параметра понижается до литерала для этого выполнения
select `Id` as `Id`
 from complex_entity
 where `String` = _utf8mb4 X'4F27427269656E'
```

Константный `SEPARATOR` сохраняет литеральную форму:

```csharp
var names = session.From<IComplexEntity>().Select(e => SqlFunctions.Sql.string_agg(e.String, ","));
```

```sql
select group_concat(`String` separator ',')
 from complex_entity
```

## Массовая вставка

Встроенный путь использует `MySqlBulkCopy` и команду `LOAD DATA LOCAL INFILE`; для него нужны **оба** условия:
`AllowLoadLocalInfile=true` в строке подключения (клиент) и `local_infile=1` как серверная переменная
`@@GLOBAL.local_infile`. Серверное значение читается предварительным запросом только на чтение
(`select @@global.local_infile`), и nextorm не включает ни одну настройку. Без них `Auto` выбирает
переносимый путь только если он может выполнить весь запрос, а `Native` отклоняет его по имени; ошибка `LOAD` во время
выполнения никогда не переигрывается через SQL-путь.

- Источник читается ограниченными чанками (`MaxBatchSize`, по умолчанию 10 000 строк); каждый чанк — одна
  загрузка.
- `KeepIdentity` записывает заданный identity-столбец при включённом на время операции параметре
  `NO_AUTO_VALUE_ON_ZERO`, поэтому явный `0` не
  заменяется сгенерированным значением.
- `IgnoreDuplicates` отображается в `ConflictOption.Ignore` при встроенной загрузке и в `INSERT IGNORE` в
  переносимой вставке.
- `KeepNulls=false` допускается только для формы, эквивалентной значениям по умолчанию; `CheckConstraints=false`, `TableLock` и `FireTriggers`
  отклоняются (MySQL всегда проверяет ограничения), а `Returning*` отклоняется — ключи читайте через
  `CreateInsertBuilder`.
- `DatabaseName` задаёт квалифицированное имя `db.table`; `ServerName` отклоняется (перенаправления нет). `Timeout` — один бюджет
  на весь вызов; истёкший бюджет даёт `TimeoutException`, а отмена побеждает.

См. [Массовая вставка](../guide/22-bulk-insert.md).

## Различия провайдера

В таблице собраны особенности реализации MySQL:

| Аспект | MySQL |
|---|---|
| Маркер параметра | `@name` |
| Конкатенация | `concat(a, b)` |
| Подстановка при `NULL` | `coalesce` |
| Логический литерал | `1` / `0` (синонимы `true` / `false`) |
| Квотирование идентификаторов | обратные кавычки (`` as `t1` ``) |
| Псевдоним производной таблицы | требуется |
| Псевдоним TVF | требуется |
| `FULL JOIN` | не поддерживается (right join поддерживается) |
| `*ALL` | не поддерживается (в MySQL 8.0.31 есть `INTERSECT`/`EXCEPT`, но без вариантов `ALL`) |
| Текстовый JSON | `json_value`/`json_query`/`json_modify`/`isjson` (через `JSON_EXTRACT`/`JSON_UNQUOTE`/`JSON_SET`/`JSON_VALID`) |
| Функции сведений о сеансе | `current_user()`, `session_user()`, `schema()`, `database()`, `version()` |
| Произвольное значение | `ANY_VALUE(x)` |
| Условная функция | `iif(cond, a, b)` → `if(cond, a, b)` |
| Оконные квантили | не поддерживаются: `percentile_cont`/`percentile_disc` в оконной форме бросают `NotSupportedException` (в MySQL нет ни функций, ни `WITHIN GROUP`; `PERCENTILE_CONT` только в MariaDB) |
| Медиана (аналитическая) | не поддерживается: `SqlFunctions.MySql.median(v).Over(...)` бросает `NotSupportedException("The median function is not supported by MySQL.")` |
| Общий квантиль | не поддерживается: `SqlFunctions.MySql.percentile(fraction, v)` бросает `NotSupportedException("The percentile function is not supported by MySQL.")` |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | `NotSupportedException` |

MySQL 8.0.31 и новее поддерживает `INTERSECT`/`EXCEPT`; диалект отклоняет варианты `*ALL` с
`NotSupportedException`, соответствуя движку.

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `MYSQL`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-mysql"></a>[`QCC-001-MYSQL`](#qcc-001-mysql) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-mysql"></a>[`QCC-002-MYSQL`](#qcc-002-mysql) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mysql"></a>[`QCC-003-MYSQL`](#qcc-003-mysql) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-mysql"></a>[`QCC-004-MYSQL`](#qcc-004-mysql) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mysql"></a>[`QCC-005-MYSQL`](#qcc-005-mysql) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mysql"></a>[`QCC-006-MYSQL`](#qcc-006-mysql) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-mysql"></a>[`QCC-007-MYSQL`](#qcc-007-mysql) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-mysql"></a>[`QCC-008-MYSQL`](#qcc-008-mysql) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-mysql"></a>[`QCC-010-MYSQL`](#qcc-010-mysql) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-mysql"></a>[`QCC-011-MYSQL`](#qcc-011-mysql) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-mysql"></a>[`QCC-012-MYSQL`](#qcc-012-mysql) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-013-mysql"></a>[`QCC-013-MYSQL`](#qcc-013-mysql) | [Типизированный рекурсивный CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| <a id="qcc-014-mysql"></a>[`QCC-014-MYSQL`](#qcc-014-mysql) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-016-mysql"></a>[`QCC-016-MYSQL`](#qcc-016-mysql) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-017-mysql"></a>[`QCC-017-MYSQL`](#qcc-017-mysql) | [Именованные окна (`WINDOW`)](../features/index.md#qcc-017) | [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| <a id="qcc-019-mysql"></a>[`QCC-019-MYSQL`](#qcc-019-mysql) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-mysql"></a>[`QCC-020-MYSQL`](#qcc-020-mysql) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-mysql"></a>[`QCC-021-MYSQL`](#qcc-021-mysql) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-mysql"></a>[`QCC-022-MYSQL`](#qcc-022-mysql) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-mysql"></a>[`QCC-023-MYSQL`](#qcc-023-mysql) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-mysql"></a>[`QCC-024-MYSQL`](#qcc-024-mysql) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-mysql"></a>[`QEX-001-MYSQL`](#qex-001-mysql) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-mysql"></a>[`QEX-002-MYSQL`](#qex-002-mysql) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-mysql"></a>[`QEX-003-MYSQL`](#qex-003-mysql) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-mysql"></a>[`QEX-004-MYSQL`](#qex-004-mysql) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-mysql"></a>[`QEX-005-MYSQL`](#qex-005-mysql) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-mysql"></a>[`QFN-001-MYSQL`](#qfn-001-mysql) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-mysql"></a>[`QFN-002-MYSQL`](#qfn-002-mysql) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-mysql"></a>[`QFN-003-MYSQL`](#qfn-003-mysql) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mysql"></a>[`QFN-004-MYSQL`](#qfn-004-mysql) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mysql"></a>[`QFN-006-MYSQL`](#qfn-006-mysql) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-mysql"></a>[`QLN-001-MYSQL`](#qln-001-mysql) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-mysql"></a>[`QLN-002-MYSQL`](#qln-002-mysql) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-mysql"></a>[`QLN-003-MYSQL`](#qln-003-mysql) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-mysql"></a>[`QSL-001-MYSQL`](#qsl-001-mysql) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-mysql"></a>[`QSL-002-MYSQL`](#qsl-002-mysql) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-mysql"></a>[`QSL-003-MYSQL`](#qsl-003-mysql) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-mysql"></a>[`DCX-001-MYSQL`](#dcx-001-mysql) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-mysql"></a>[`DCX-002-MYSQL`](#dcx-002-mysql) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-mysql"></a>[`DCX-003-MYSQL`](#dcx-003-mysql) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| <a id="dcx-004-mysql"></a>[`DCX-004-MYSQL`](#dcx-004-mysql) | [Переданное приложением соединение `DbConnection`](../features/index.md#dcx-004) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-mysql"></a>[`DMP-001-MYSQL`](#dmp-001-mysql) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-mysql"></a>[`DMP-002-MYSQL`](#dmp-002-mysql) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-mysql"></a>[`DMP-003-MYSQL`](#dmp-003-mysql) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-mysql"></a>[`DRT-001-MYSQL`](#drt-001-mysql) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-mysql"></a>[`DRT-002-MYSQL`](#drt-002-mysql) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-mysql"></a>[`DRT-003-MYSQL`](#drt-003-mysql) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-mysql"></a>[`DOB-001-MYSQL`](#dob-001-mysql) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-mysql"></a>[`DOB-002-MYSQL`](#dob-002-mysql) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-mysql"></a>[`DOB-003-MYSQL`](#dob-003-mysql) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-mysql"></a>[`DOB-004-MYSQL`](#dob-004-mysql) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-mysql"></a>[`DOB-005-MYSQL`](#dob-005-mysql) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-mysql"></a>[`DWR-001-MYSQL`](#dwr-001-mysql) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-mysql"></a>[`DWR-002-MYSQL`](#dwr-002-mysql) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-mysql"></a>[`DWR-003-MYSQL`](#dwr-003-mysql) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-004-mysql"></a>[`DWR-004-MYSQL`](#dwr-004-mysql) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-mysql"></a>[`DWR-006-MYSQL`](#dwr-006-mysql) | [`UPDATE` по соединению (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Обновление из join](../guide/19-update-statement.md#обновление-из-join) |
| <a id="dwr-007-mysql"></a>[`DWR-007-MYSQL`](#dwr-007-mysql) | [`Delete` по `INNER JOIN`](../features/index.md#dwr-007) | [Удаление по соединению](../guide/18-delete-statement.md#удаление-по-соединению) |
| <a id="dwr-012-mysql"></a>[`DWR-012-MYSQL`](#dwr-012-mysql) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| <a id="dwr-013-mysql"></a>[`DWR-013-MYSQL`](#dwr-013-mysql) | [Массовая вставка `Native`](../features/index.md#dwr-013) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-001-mysql"></a>[`DSC-001-MYSQL`](#dsc-001-mysql) | [Материализация запроса в таблицу (`ToTable`)](../features/index.md#dsc-001) | [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы) |
| <a id="dsc-002-mysql"></a>[`DSC-002-MYSQL`](#dsc-002-mysql) | [Материализация во временную таблицу (`ToTempTable`)](../features/index.md#dsc-002) | [Создание временной таблицы](../guide/20-create-table-as.md#создание-временной-таблицы) |
| <a id="dsc-005-mysql"></a>[`DSC-005-MYSQL`](#dsc-005-mysql) | [Очистка таблицы (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Очистка таблицы (TRUNCATE)](../guide/18-delete-statement.md#очистка-таблицы-truncate) |
| <a id="dsc-006-mysql"></a>[`DSC-006-MYSQL`](#dsc-006-mysql) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-mysql"></a>[`DCM-001-MYSQL`](#dcm-001-mysql) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| <a id="dcm-002-mysql"></a>[`DCM-002-MYSQL`](#dcm-002-mysql) | [Вызов хранимой процедуры (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Хранимые процедуры (ExecuteProcedure)](../guide/14-raw-sql.md#хранимые-процедуры-executeprocedure) |
| <a id="dcm-003-mysql"></a>[`DCM-003-MYSQL`](#dcm-003-mysql) | [Табличный параметр `ProcedureParameter.Table`](../features/index.md#dcm-003) | [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |
| <a id="dcm-004-mysql"></a>[`DCM-004-MYSQL`](#dcm-004-mysql) | [SQL-пакет читающих запросов (`Batch`)](../features/index.md#dcm-004) | [Выполнение утверждений одним батчем](../guide/25-sql-batch.md) |

### Транзакции и точки сохранения

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dss-001-mysql"></a>[`DSS-001-MYSQL`](#dss-001-mysql) | [Начало, фиксация и откат транзакции](../features/index.md#dss-001) | [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |
| <a id="dss-002-mysql"></a>[`DSS-002-MYSQL`](#dss-002-mysql) | [Присоединение транзакции из переданного `DbConnection`](../features/index.md#dss-002) | [Встраивание в существующую транзакцию](../guide/23-transactions.md#встраивание-в-существующую-транзакцию) |
| <a id="dss-003-mysql"></a>[`DSS-003-MYSQL`](#dss-003-mysql) | [Создание точки сохранения и откат к ней](../features/index.md#dss-003) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |
| <a id="dss-004-mysql"></a>[`DSS-004-MYSQL`](#dss-004-mysql) | [Освобождение точки сохранения на сервере](../features/index.md#dss-004) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-mysql"></a>[`SPE-001-MYSQL`](#spe-001-mysql) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-mysql"></a>[`SPE-002-MYSQL`](#spe-002-mysql) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-mysql"></a>[`SPE-003-MYSQL`](#spe-003-mysql) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-mysql"></a>[`PEX-001-MYSQL`](#pex-001-mysql) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-mysql"></a>[`PEX-002-MYSQL`](#pex-002-mysql) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-mysql"></a>[`PEX-003-MYSQL`](#pex-003-mysql) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-001-mysql"></a>[`PIN-001-MYSQL`](#pin-001-mysql) | [Мост EF Core `CreateNextOrmContext`](../features/index.md#pin-001) | [Интеграция с Entity Framework Core: обзор](../advanced/integration-efcore.md#обзор) |
| <a id="pin-002-mysql"></a>[`PIN-002-MYSQL`](#pin-002-mysql) | [Драйвер LINQPad: динамический режим](../features/index.md#pin-002) | [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных) |
| <a id="pin-003-mysql"></a>[`PIN-003-MYSQL`](#pin-003-mysql) | [Драйвер LINQPad: статический режим](../features/index.md#pin-003) | [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста) |
| <a id="pin-004-mysql"></a>[`PIN-004-MYSQL`](#pin-004-mysql) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-mysql"></a>[`PIN-005-MYSQL`](#pin-005-mysql) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Обзор провайдеров](overview.md)
- [Специфичный для MySQL и MariaDB SQL](../guide/provider-specific-sql/mysql.md)
- [MariaDB](mariadb.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Ограничения и что вне области](../advanced/limitations.md)

---

Source: `src/nextorm.mysql/MySqlDialect.cs`, `src/nextorm.mysql/MySqlDataSession.cs`,
`src/nextorm.mysql/DI/MySqlDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.mysql.tests/Dialect/MySqlDialectTests.cs`, `tests/nextorm.mysql.tests/SqlGeneration/SqlGenerationTests.cs`.
