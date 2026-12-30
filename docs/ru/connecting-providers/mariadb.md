# Провайдер MariaDB

> Используйте `nextorm.mariadb` для MariaDB 10.4+: он наследует SQL-поведение MySQL и добавляет операции над множествами `INTERSECT ALL`/`EXCEPT ALL`.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [MySQL](mysql.md)

## Регистрация провайдера

На [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) доступны две перегрузки
(`src/nextorm.mariadb/DI/MariaDbDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MariaDb;

var builder = new DataSessionBuilder()
    .UseMariaDbSession("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

using var session = builder.CreateDataSession();   // IDataSession
```

Также можно создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.MariaDb;

using IDataSession session = new MariaDbDataSession(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataSessionBuilder());
```

## Обзор

[`MariaDbDataSession`](xref:NextORM.MariaDb.MariaDbDataSession) (`src/nextorm.mariadb/MariaDbDataSession.cs`) наследуется от [`MySqlDataSession`](xref:NextORM.MySql.MySqlDataSession), поэтому
использует тот же драйвер `MySqlConnector` и то же управление соединением и параметрами. Он
возвращает [`Instance`](xref:NextORM.MariaDb.MariaDbDialect.Instance) из свойства `Dialect`.

[`MariaDbDialect`](xref:NextORM.MariaDb.MariaDbDialect) (`src/nextorm.mariadb/MariaDbDialect.cs`)
наследуется от [`MySqlDialect`](xref:NextORM.MySql.MySqlDialect) и меняет такие возможности:

- MariaDB 10.4 и новее поддерживает `INTERSECT ALL` и `EXCEPT ALL`, поэтому
  [`SupportsIntersectExceptAll`](xref:NextORM.Core.ISqlDialect.SupportsIntersectExceptAll) равно `true`.
- MariaDB 10.3 и новее поддерживает оконные квантили `percentile_cont` и `percentile_disc` в форме
  `... within group (order by ...) over (...)`, поэтому
  [`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow) равно `true`.
  Та же аналитическая форма используется в `SqlFunctions.MySql.median(value).Over(...)`: метод
  формирует SQL `percentile_cont(0.5) within group (order by value) over (...)`, возвращает одну
  строку на входную и поддерживает окно только с `partition by`. У общего
  `SqlFunctions.MySql.percentile` нет написания в MariaDB — вызов бросает `NotSupportedException`.
- `UPDATE ... RETURNING` включается только при явно настроенной версии сервера 13.0 или новее
  ([`SupportsUpdateReturning`](xref:NextORM.Core.ISqlDialect.SupportsUpdateReturning)).
- Поиск по векторам включается только при явно настроенной версии сервера 11.7 или новее
  ([`SupportsVectorSearch`](xref:NextORM.Core.ISqlDialect.SupportsVectorSearch)): метрики `Euclidean` и
  `Cosine` отображаются в `vec_distance_euclidean`/`vec_distance_cosine` по нативным колонкам `VECTOR`,
  а `DotProduct` отклоняется по имени. См. [Поиск по векторам](#поиск-по-векторам).
- Агрегат произвольного значения `any_agg` **отключён**, потому что в MariaDB 10.4–12.x нет
  `ANY_VALUE`.

Остальное MariaDB наследует от MySQL: параметры, квотирование, `concat`, `coalesce`, постраничность,
имена агрегатов и написание `if(...)` для переносимого `iif`.

## Версия сервера

Версию диалекта можно привязать к версии сервера, чтобы включить `UPDATE ... RETURNING`, терминалы
bulk `Returning*` и поиск по векторам (11.7 и новее). Настройка **явная** — nextorm никогда не опрашивает работающий сервер. Передайте версию через
параметр `Version` конструктора контекста. В отличие от PostgreSQL, **незаданная** версия **не** включает
возможность: без явной 13.0+ терминал `Returning()` у `UPDATE` и вызов bulk `Returning*` бросают
`NotSupportedException`. Провайдер отклоняет `RETURNING` при вставке или удалении одной строки. Bulk `Returning*` поддерживается начиная с
13.0+, а ниже отклоняется; живая сертификация идёт на `mariadb:11.4`, то есть покрывает ветку отказа.

```csharp
// Явная 13.0+: UPDATE ... RETURNING включён.
using var session = new MariaDbDataSession(
    "Server=localhost;Database=app;...", new DataSessionBuilder(), new Version(13, 0));
```

Та же явно заданная версия определяет доступность нативных функций, появившихся в MariaDB после 11.4.
SQL для каждой такой функции генерируется только при
версии не ниже своего минимума; **контекст без версии** (конструктор с двумя аргументами) отклоняет её с
`NotSupportedException` при трансляции/подготовке, не генерируя SQL, который сервер отвергнет:

| Член | Нативная форма | Минимум |
|---|---|---|
| `SqlFunctions.MySql.months_between(a, b)` | `months_between(...)` | 12.2.1 |
| `SqlFunctions.MySql.to_date(value, format)` | `to_date(...)` | 12.3 |
| `SqlFunctions.MySql.to_number(value, format)` | `to_number(...)` | семейство 12.2, принудительно 12.2.1 |
| `SqlFunctions.Sql.gen_random_uuid()` | `uuid_v4()` | 11.7 |
| `SqlFunctions.Sql.uuidv7()` | `uuid_v7()` | 11.7 |

Это минимумы **функций**, а не поднятая нижняя граница провайдера: пакет по-прежнему поддерживает MariaDB
10.4+, а `add_months`/`to_char`/остальной каталог сохраняют собственную доступность. Имена базовой версии
MariaDB 11.4 (`add_months`, `to_char`, `nvl`, семейство JSON, последовательности) от версии не зависят.

В отличие от PostgreSQL, MariaDB **не** накладывает защиту «одна версия на конкретный тип контекста»:
каждый контекст несёт собственный экземпляр диалекта и предикат возможностей, поэтому один и тот же
конкретный тип контекста можно создавать с разными версиями. Строго типизированный подкласс всё ещё удобен,
чтобы зафиксировать одну версию:

```csharp
public sealed class MariaDb130DataSession : MariaDbDataSession
{
    public MariaDb130DataSession(string connectionString, DataSessionBuilder builder)
        : base(connectionString, builder, new Version(13, 0)) { }
}
```

## Поиск по векторам

MariaDB 11.7 и новее хранит векторы в нативных колонках `VECTOR(n)` (один упакованный float32 на
размерность) и индексирует их через `VECTOR INDEX`. nextorm передаёт значения `Vector` в этой
упакованной форме и отображает колонки `VECTOR` обратно в `Vector` с сохранением размерности и
порядковых значений; константные операнды при компиляции запроса выводятся упакованными hex-литералами
(`X'...'`), потому что MariaDB отклоняет текстовую форму `'[1,2,3]'` для операндов `VECTOR`.

Явно настройте версию MariaDB конструктором контекста (см. [Версия сервера](#версия-сервера)):
контекст без версии или с версией ниже 11.7 отклоняет векторные функции исключением
`NotSupportedException` до вывода SQL. Метрики `VectorDistanceMetric.Euclidean` и `Cosine`
выводятся как `vec_distance_euclidean`/`vec_distance_cosine`; метрика `DotProduct` отклоняется по
имени, потому что у MariaDB нет функции расстояния по скалярному произведению, и nextorm не подменяет
её другой метрикой.

Режим `VectorSearchMode.Exact` оборачивает расстояние в `cast(... as double)`, поэтому сортировка не
может использовать VECTOR-индекс, и возвращаемые `topK` строк всегда являются истинными ближайшими
соседями. Режим `VectorSearchMode.Approximate` выводит голую форму `ORDER BY vec_distance_*(...) LIMIT` для
каждого запроса на контексте, прошедшем гейт; оптимизатор может обслуживать эту форму из VECTOR-индекса
с совпадающим расстоянием (у таблицы не более одного VECTOR-индекса) — это и есть условие пути с
индексом. nextorm не гарантирует, что оптимизатор выберет индекс: без подходящего индекса MariaDB
выполняет ту же форму со сканированием и сортировкой и по-прежнему возвращает истинных ближайших
соседей (при проверке на MariaDB 12.2.2 фильтрованный запрос на пробной таблице также не использовал
индекс); участие индекса и полнота результатов для такого пути не обещаются. См.
[точный и приближённый поиск по провайдерам](../guide/36-ai-and-vector-search.md#точный-и-приближённый-поиск-по-провайдерам).

```sql
create table document (
  id int not null primary key,
  embedding vector(3) not null,
  vector index idx_embedding (embedding)
);
```

DDL таблицы, колонки и индекса выше управляется приложением; nextorm его не генерирует.

## Операции над множествами

```csharp
session.From<ISimpleEntity>().Select(x => x.Id).IntersectAll(session.From<ISimpleEntity>().Select(x => x.Id));
session.From<ISimpleEntity>().Select(x => x.Id).ExceptAll(session.From<ISimpleEntity>().Select(x => x.Id));
```

```sql
select id
 from simple_entity
 intersect all
select id
 from simple_entity
```

## Массовая вставка

MariaDB использует общую реализацию MySQL, поэтому встроенный путь — `MySqlBulkCopy` (загрузка через
`LOAD DATA LOCAL INFILE`), и ему нужны `AllowLoadLocalInfile=true` в строке подключения и серверная
переменная `@@GLOBAL.local_infile=1`, читаемая предварительным запросом только на чтение. nextorm не
включает ни одну настройку; без них `Auto` выбирает переносимый путь только если он выполняет весь запрос,
а `Native` отклоняет по
имени.

- Идентификаторы и дубликаты обрабатываются как в MySQL: `KeepIdentity` записывает заданный identity-столбец
  при включённом на время операции параметре
  `NO_AUTO_VALUE_ON_ZERO`, а `IgnoreDuplicates` — это `ConflictOption.Ignore` на нативной загрузке или
  `INSERT IGNORE` в переносимой вставке.
- `CheckConstraints=false` временно меняет настройку сеанса и восстанавливает её на
  той же сессии даже при ошибке загрузки; `TableLock` и `FireTriggers` остаются отклонёнными.
- `KeepNulls=false` допускается только для формы, эквивалентной значениям по умолчанию.
- **`Returning*` на bulk-пути зависит от версии.** MariaDB выполняет его при явно настроенной версии 13.0+, а ниже
  (незаданная или более старая версия) отклоняет именованным `NotSupportedException`; `RETURNING` у
  одно-row insert и delete отклоняется на любой версии, поэтому ключи там читаются через
  `CreateInsertBuilder`. Живая сертификация идёт на `mariadb:11.4`, то есть покрывает ветку отказа; ветка
  13.0+ проверена офлайн только по форме сгенерированного SQL `INSERT ... RETURNING`.
- `DatabaseName` формирует имя `db.table`; `ServerName` отклоняется (перенаправления нет). `Timeout` — один бюджет
  на весь вызов; истёкший бюджет даёт `TimeoutException`, а отмена побеждает.

См. [Массовая вставка](../guide/22-bulk-insert.md).

## Различия провайдера

MariaDB отличается от [MySQL](mysql.md) поддержкой операций над множествами, оконными квантилями,
ограничением версии для `UPDATE ... RETURNING` и агрегатом произвольного значения.

В таблице собраны эти и унаследованные особенности:

| Аспект | MariaDB |
|---|---|
| Маркер параметра | `@name` |
| Конкатенация | `concat(a, b)` |
| Подстановка при `NULL` | `coalesce` |
| Квотирование идентификаторов | обратные кавычки (`` as `t1` ``) |
| Псевдоним производной таблицы | требуется |
| `*ALL` | поддерживается (MariaDB 10.4+) |
| `UPDATE ... RETURNING` | включается только при явной версии сервера 13.0+ (`SupportsUpdateReturning`); иначе `NotSupportedException` |
| Версия сервера | настраивается явно через `Version` у контекста |
| Текстовый JSON | наследуется от MySQL (`JSON_EXTRACT`/`JSON_SET`) |
| Функции сведений о сеансе | наследуются от MySQL (`current_user()`, `session_user()`, `schema()`, `database()`, `version()`) |
| Произвольное значение | не поддерживается (в 10.4–12.x нет `ANY_VALUE`; ожидается MDEV-10426, ориентир — 13.2) |
| Условная функция | наследуется от MySQL (`iif(cond, a, b)` → `if(cond, a, b)`) |
| Оконные квантили | `percentile_cont`/`percentile_disc` как `... within group (order by x) over (...)` (MariaDB 10.3+); аналитическая: одна строка на входную строку |
| Медиана (аналитическая) | `SqlFunctions.MySql.median(v).Over(...)` → `percentile_cont(0.5) within group (order by v) over (...)`: одна строка на входную строку; окно только с `partition by` (оконный `ORDER BY`/рамка отклоняются) |
| Общий квантиль | не поддерживается: `SqlFunctions.MySql.percentile(fraction, v)` бросает `NotSupportedException("The percentile function is not supported by MariaDB.")` |
| Дробь квантиля | `double` в `[0, 1]` (не проценты), проверяется до генерации SQL; значение вне диапазона или не конечное число бросает `ArgumentOutOfRangeException` |
| Нативные функции | Набор `SqlFunctions.MySql`, унаследованный от MySQL, **без** `uuid_to_bin`/`bin_to_uuid` и **с** именами MariaDB (расширенный regexp, `nvl`/`nvl2`, `add_months`/`months_between`, `to_char`/`to_date`/`to_number`, `kdf`, `xxh3`/`xxh32`, `json_detailed`/`json_compact`, доступ к последовательностям). `months_between`/`to_date`/`to_number` (12.2.1 / 12.3 / 12.2.1) и `xxh3`/`xxh32` (13.1) зависят от версии: контекст без версии или сервер ниже минимума отклоняет их с `NotSupportedException` до генерации SQL |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | `NotSupportedException` |

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `MARIADB`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-mariadb"></a>[`QCC-001-MARIADB`](#qcc-001-mariadb) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-mariadb"></a>[`QCC-002-MARIADB`](#qcc-002-mariadb) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mariadb"></a>[`QCC-003-MARIADB`](#qcc-003-mariadb) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-mariadb"></a>[`QCC-004-MARIADB`](#qcc-004-mariadb) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mariadb"></a>[`QCC-005-MARIADB`](#qcc-005-mariadb) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mariadb"></a>[`QCC-006-MARIADB`](#qcc-006-mariadb) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-mariadb"></a>[`QCC-007-MARIADB`](#qcc-007-mariadb) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-mariadb"></a>[`QCC-008-MARIADB`](#qcc-008-mariadb) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-mariadb"></a>[`QCC-010-MARIADB`](#qcc-010-mariadb) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-mariadb"></a>[`QCC-011-MARIADB`](#qcc-011-mariadb) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-mariadb"></a>[`QCC-012-MARIADB`](#qcc-012-mariadb) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-013-mariadb"></a>[`QCC-013-MARIADB`](#qcc-013-mariadb) | [Типизированный рекурсивный CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| <a id="qcc-014-mariadb"></a>[`QCC-014-MARIADB`](#qcc-014-mariadb) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-015-mariadb"></a>[`QCC-015-MARIADB`](#qcc-015-mariadb) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll и ExceptAll](../guide/08-set-operations.md#intersectall-и-exceptall) |
| <a id="qcc-016-mariadb"></a>[`QCC-016-MARIADB`](#qcc-016-mariadb) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-017-mariadb"></a>[`QCC-017-MARIADB`](#qcc-017-mariadb) | [Именованные окна (`WINDOW`)](../features/index.md#qcc-017) | [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| <a id="qcc-018-mariadb"></a>[`QCC-018-MARIADB`](#qcc-018-mariadb) | [Поиск ближайших векторов через `VectorSearch`](../features/index.md#qcc-018) | [Общий API векторов и поиска](../guide/36-ai-and-vector-search.md#общий-api-векторов-и-поиска) |
| <a id="qcc-019-mariadb"></a>[`QCC-019-MARIADB`](#qcc-019-mariadb) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-mariadb"></a>[`QCC-020-MARIADB`](#qcc-020-mariadb) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-mariadb"></a>[`QCC-021-MARIADB`](#qcc-021-mariadb) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-mariadb"></a>[`QCC-022-MARIADB`](#qcc-022-mariadb) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-mariadb"></a>[`QCC-023-MARIADB`](#qcc-023-mariadb) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-mariadb"></a>[`QCC-024-MARIADB`](#qcc-024-mariadb) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-mariadb"></a>[`QEX-001-MARIADB`](#qex-001-mariadb) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-mariadb"></a>[`QEX-002-MARIADB`](#qex-002-mariadb) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-mariadb"></a>[`QEX-003-MARIADB`](#qex-003-mariadb) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-mariadb"></a>[`QEX-004-MARIADB`](#qex-004-mariadb) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-mariadb"></a>[`QEX-005-MARIADB`](#qex-005-mariadb) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-mariadb"></a>[`QFN-001-MARIADB`](#qfn-001-mariadb) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-mariadb"></a>[`QFN-002-MARIADB`](#qfn-002-mariadb) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-mariadb"></a>[`QFN-003-MARIADB`](#qfn-003-mariadb) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mariadb"></a>[`QFN-004-MARIADB`](#qfn-004-mariadb) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mariadb"></a>[`QFN-006-MARIADB`](#qfn-006-mariadb) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-mariadb"></a>[`QLN-001-MARIADB`](#qln-001-mariadb) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-mariadb"></a>[`QLN-002-MARIADB`](#qln-002-mariadb) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-mariadb"></a>[`QLN-003-MARIADB`](#qln-003-mariadb) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-mariadb"></a>[`QSL-001-MARIADB`](#qsl-001-mariadb) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-mariadb"></a>[`QSL-002-MARIADB`](#qsl-002-mariadb) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-mariadb"></a>[`QSL-003-MARIADB`](#qsl-003-mariadb) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-mariadb"></a>[`DCX-001-MARIADB`](#dcx-001-mariadb) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-mariadb"></a>[`DCX-002-MARIADB`](#dcx-002-mariadb) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-mariadb"></a>[`DCX-003-MARIADB`](#dcx-003-mariadb) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| <a id="dcx-004-mariadb"></a>[`DCX-004-MARIADB`](#dcx-004-mariadb) | [Переданное приложением соединение `DbConnection`](../features/index.md#dcx-004) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-mariadb"></a>[`DMP-001-MARIADB`](#dmp-001-mariadb) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-mariadb"></a>[`DMP-002-MARIADB`](#dmp-002-mariadb) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-mariadb"></a>[`DMP-003-MARIADB`](#dmp-003-mariadb) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-mariadb"></a>[`DRT-001-MARIADB`](#drt-001-mariadb) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-mariadb"></a>[`DRT-002-MARIADB`](#drt-002-mariadb) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-mariadb"></a>[`DRT-003-MARIADB`](#drt-003-mariadb) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-mariadb"></a>[`DOB-001-MARIADB`](#dob-001-mariadb) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-mariadb"></a>[`DOB-002-MARIADB`](#dob-002-mariadb) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-mariadb"></a>[`DOB-003-MARIADB`](#dob-003-mariadb) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-mariadb"></a>[`DOB-004-MARIADB`](#dob-004-mariadb) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-mariadb"></a>[`DOB-005-MARIADB`](#dob-005-mariadb) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-mariadb"></a>[`DWR-001-MARIADB`](#dwr-001-mariadb) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-mariadb"></a>[`DWR-002-MARIADB`](#dwr-002-mariadb) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-mariadb"></a>[`DWR-003-MARIADB`](#dwr-003-mariadb) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-004-mariadb"></a>[`DWR-004-MARIADB`](#dwr-004-mariadb) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-mariadb"></a>[`DWR-006-MARIADB`](#dwr-006-mariadb) | [`UPDATE` по соединению (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Обновление из join](../guide/19-update-statement.md#обновление-из-join) |
| <a id="dwr-007-mariadb"></a>[`DWR-007-MARIADB`](#dwr-007-mariadb) | [`Delete` по `INNER JOIN`](../features/index.md#dwr-007) | [Удаление по соединению](../guide/18-delete-statement.md#удаление-по-соединению) |
| <a id="dwr-009-mariadb"></a>[`DWR-009-MARIADB`](#dwr-009-mariadb) | [Возврат строк после обновления (`Returning`)](../features/index.md#dwr-009) | [Возврат обновлённых строк](../guide/19-update-statement.md#возврат-обновлённых-строк) |
| <a id="dwr-012-mariadb"></a>[`DWR-012-MARIADB`](#dwr-012-mariadb) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| <a id="dwr-013-mariadb"></a>[`DWR-013-MARIADB`](#dwr-013-mariadb) | [Массовая вставка `Native`](../features/index.md#dwr-013) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-001-mariadb"></a>[`DSC-001-MARIADB`](#dsc-001-mariadb) | [Материализация запроса в таблицу (`ToTable`)](../features/index.md#dsc-001) | [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы) |
| <a id="dsc-002-mariadb"></a>[`DSC-002-MARIADB`](#dsc-002-mariadb) | [Материализация во временную таблицу (`ToTempTable`)](../features/index.md#dsc-002) | [Создание временной таблицы](../guide/20-create-table-as.md#создание-временной-таблицы) |
| <a id="dsc-005-mariadb"></a>[`DSC-005-MARIADB`](#dsc-005-mariadb) | [Очистка таблицы (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Очистка таблицы (TRUNCATE)](../guide/18-delete-statement.md#очистка-таблицы-truncate) |
| <a id="dsc-006-mariadb"></a>[`DSC-006-MARIADB`](#dsc-006-mariadb) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-mariadb"></a>[`DCM-001-MARIADB`](#dcm-001-mariadb) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| <a id="dcm-002-mariadb"></a>[`DCM-002-MARIADB`](#dcm-002-mariadb) | [Вызов хранимой процедуры (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Хранимые процедуры (ExecuteProcedure)](../guide/14-raw-sql.md#хранимые-процедуры-executeprocedure) |
| <a id="dcm-003-mariadb"></a>[`DCM-003-MARIADB`](#dcm-003-mariadb) | [Табличный параметр `ProcedureParameter.Table`](../features/index.md#dcm-003) | [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |
| <a id="dcm-004-mariadb"></a>[`DCM-004-MARIADB`](#dcm-004-mariadb) | [SQL-пакет читающих запросов (`Batch`)](../features/index.md#dcm-004) | [Выполнение утверждений одним батчем](../guide/25-sql-batch.md) |

### Транзакции и точки сохранения

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dss-001-mariadb"></a>[`DSS-001-MARIADB`](#dss-001-mariadb) | [Начало, фиксация и откат транзакции](../features/index.md#dss-001) | [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |
| <a id="dss-002-mariadb"></a>[`DSS-002-MARIADB`](#dss-002-mariadb) | [Присоединение транзакции из переданного `DbConnection`](../features/index.md#dss-002) | [Встраивание в существующую транзакцию](../guide/23-transactions.md#встраивание-в-существующую-транзакцию) |
| <a id="dss-003-mariadb"></a>[`DSS-003-MARIADB`](#dss-003-mariadb) | [Создание точки сохранения и откат к ней](../features/index.md#dss-003) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |
| <a id="dss-004-mariadb"></a>[`DSS-004-MARIADB`](#dss-004-mariadb) | [Освобождение точки сохранения на сервере](../features/index.md#dss-004) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-mariadb"></a>[`SPE-001-MARIADB`](#spe-001-mariadb) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-mariadb"></a>[`SPE-002-MARIADB`](#spe-002-mariadb) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-mariadb"></a>[`SPE-003-MARIADB`](#spe-003-mariadb) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-mariadb"></a>[`PEX-001-MARIADB`](#pex-001-mariadb) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-mariadb"></a>[`PEX-002-MARIADB`](#pex-002-mariadb) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-mariadb"></a>[`PEX-003-MARIADB`](#pex-003-mariadb) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-001-mariadb"></a>[`PIN-001-MARIADB`](#pin-001-mariadb) | [Мост EF Core `CreateNextOrmContext`](../features/index.md#pin-001) | [Интеграция с Entity Framework Core: обзор](../advanced/integration-efcore.md#обзор) |
| <a id="pin-002-mariadb"></a>[`PIN-002-MARIADB`](#pin-002-mariadb) | [Драйвер LINQPad: динамический режим](../features/index.md#pin-002) | [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных) |
| <a id="pin-003-mariadb"></a>[`PIN-003-MARIADB`](#pin-003-mariadb) | [Драйвер LINQPad: статический режим](../features/index.md#pin-003) | [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста) |
| <a id="pin-004-mariadb"></a>[`PIN-004-MARIADB`](#pin-004-mariadb) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-mariadb"></a>[`PIN-005-MARIADB`](#pin-005-mariadb) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Обзор провайдеров](overview.md)
- [Специфичный для MySQL и MariaDB SQL](../guide/provider-specific-sql/mysql.md)
- [MySQL](mysql.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Ограничения и что вне области](../advanced/limitations.md)

---

Source: `src/nextorm.mariadb/MariaDbDialect.cs`, `src/nextorm.mariadb/MariaDbDataSession.cs`,
`src/nextorm.mariadb/DI/MariaDbDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.mariadb.tests/SqlGeneration/SqlGenerationTests.cs`.
