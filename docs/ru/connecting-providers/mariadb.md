# Провайдер MariaDB

> Используйте `nextorm.mariadb` для MariaDB 10.4+: он наследует SQL-поведение MySQL и добавляет операции над множествами `INTERSECT ALL`/`EXCEPT ALL`.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [MySQL](mysql.md)

## Регистрация провайдера

На [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder) доступны две перегрузки
(`src/nextorm.mariadb/DI/MariaDbDataContextOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MariaDb;

var builder = new DataContextBuilder()
    .UseMariaDb("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

using var ctx = builder.CreateDataContext();   // IDataContext
```

Также можно создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.MariaDb;

using IDataContext ctx = new MariaDbDataContext(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataContextBuilder());
```

## Обзор

[`MariaDbDataContext`](xref:NextORM.MariaDb.MariaDbDataContext) (`src/nextorm.mariadb/MariaDbDataContext.cs`) наследуется от [`MySqlDataContext`](xref:NextORM.MySql.MySqlDataContext), поэтому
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
- Агрегат произвольного значения `any_agg` **отключён**, потому что в MariaDB 10.4–12.x нет
  `ANY_VALUE`.

Остальное MariaDB наследует от MySQL: параметры, квотирование, `concat`, `coalesce`, постраничность,
имена агрегатов и написание `if(...)` для переносимого `iif`.

## Версия сервера

Версию диалекта можно привязать к версии сервера, чтобы включить `UPDATE ... RETURNING` и терминалы
bulk `Returning*`. Настройка **явная** — nextorm никогда не опрашивает работающий сервер. Передайте версию через
параметр `Version` конструктора контекста. В отличие от PostgreSQL, **незаданная** версия **не** включает
возможность: без явной 13.0+ терминал `Returning()` у `UPDATE` и вызов bulk `Returning*` бросают
`NotSupportedException`. Провайдер отклоняет `RETURNING` при вставке или удалении одной строки. Bulk `Returning*` поддерживается начиная с
13.0+, а ниже отклоняется; живая сертификация идёт на `mariadb:11.4`, то есть покрывает ветку отказа.

```csharp
// Явная 13.0+: UPDATE ... RETURNING включён.
using var ctx = new MariaDbDataContext(
    "Server=localhost;Database=app;...", new DataContextBuilder(), new Version(13, 0));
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
public sealed class MariaDb130DataContext : MariaDbDataContext
{
    public MariaDb130DataContext(string connectionString, DataContextBuilder builder)
        : base(connectionString, builder, new Version(13, 0)) { }
}
```

## Операции над множествами

```csharp
ctx.From<ISimpleEntity>().Select(x => x.Id).IntersectAll(ctx.From<ISimpleEntity>().Select(x => x.Id));
ctx.From<ISimpleEntity>().Select(x => x.Id).ExceptAll(ctx.From<ISimpleEntity>().Select(x => x.Id));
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

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-015`](../features/index.md#qcc-015), [`QCC-016`](../features/index.md#qcc-016), [`QCC-017`](../features/index.md#qcc-017), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002), [`QFN-003`](../features/index.md#qfn-003), [`QFN-004`](../features/index.md#qfn-004), [`QFN-006`](../features/index.md#qfn-006) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL в запросах | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003), [`DCX-004`](../features/index.md#dcx-004) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Маршрутизация и шардирование | [`DRT-001`](../features/index.md#drt-001), [`DRT-002`](../features/index.md#drt-002), [`DRT-003`](../features/index.md#drt-003) |
| Наблюдение и политики доступа | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Изменение данных | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-006`](../features/index.md#dwr-006), [`DWR-007`](../features/index.md#dwr-007), [`DWR-009`](../features/index.md#dwr-009), [`DWR-012`](../features/index.md#dwr-012), [`DWR-013`](../features/index.md#dwr-013) |
| Схема и миграции | [`DSC-001`](../features/index.md#dsc-001), [`DSC-002`](../features/index.md#dsc-002), [`DSC-005`](../features/index.md#dsc-005), [`DSC-006`](../features/index.md#dsc-006) |
| Команды и пакеты | [`DCM-001`](../features/index.md#dcm-001), [`DCM-002`](../features/index.md#dcm-002), [`DCM-003`](../features/index.md#dcm-003), [`DCM-004`](../features/index.md#dcm-004) |
| Транзакции и точки сохранения | [`DSS-001`](../features/index.md#dss-001), [`DSS-002`](../features/index.md#dss-002), [`DSS-003`](../features/index.md#dss-003), [`DSS-004`](../features/index.md#dss-004) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Операторы пакета расширений | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Интеграции и инструменты | [`PIN-001`](../features/index.md#pin-001), [`PIN-002`](../features/index.md#pin-002), [`PIN-003`](../features/index.md#pin-003), [`PIN-004`](../features/index.md#pin-004), [`PIN-005`](../features/index.md#pin-005) |

## См. также

- [Обзор провайдеров](overview.md)
- [Специфичный для MySQL и MariaDB SQL](../guide/provider-specific-sql/mysql.md)
- [MySQL](mysql.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Ограничения и что вне области](../advanced/limitations.md)

---

Source: `src/nextorm.mariadb/MariaDbDialect.cs`, `src/nextorm.mariadb/MariaDbDataContext.cs`,
`src/nextorm.mariadb/DI/MariaDbDataContextOptionsBuilderExtensions.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.mariadb.tests/SqlGeneration/SqlGenerationTests.cs`.
