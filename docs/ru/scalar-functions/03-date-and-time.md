# Дата и время

`DateTime.Now` и `DateTime.UtcNow` рендерятся как SQL-выражения, а не вычисляются как параметр. `.Year`,
`.Month`, `.Day`, `.DayOfYear` и `.Hour` (а также `.Minute` и `.Second`) становятся извлечением части
даты, специфичным для провайдера:

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Where(e => e.Id == 1)
    .Select(e => new { e.Datetime!.Value.Year, e.Datetime!.Value.Month, e.Datetime!.Value.Day })
    .First();
```

```sql
-- SQLite
select cast(strftime('%Y', dt) as integer) as 'Year', cast(strftime('%m', dt) as integer) as 'Month', cast(strftime('%d', dt) as integer) as 'Day'
 from complex_entity where (id = 1)
```

```sql
-- SQL Server
... datepart(year, dt) ... datepart(month, dt) ... datepart(day, dt) ...

-- PostgreSQL
... extract(year from dt) ... extract(month from dt) ... extract(day from dt) ...
```

Запрос возвращает эту строку:

| Year | Month | Day |
|------|-------|-----|
| 2023 | 1     | 1   |

Важная деталь для SQLite: `strftime` возвращает текст, поэтому результат оборачивается в
`cast(... as integer)`, чтобы материализоваться как свойство CLR `int`.

## Извлечение произвольных частей даты

`SqlFunctions.Sql.extract(part, value)` возвращает целочисленную часть даты для `year`, `quarter`,
`month`, `week` (ISO 8601), `day`, `doy`, `dow` (0=воскресенье..6=суббота), `isodow`
(1=понедельник..7=воскресенье), `hour`, `minute` и `second`. `SqlFunctions.Sql.date_part(part, value)`
возвращает числовую часть `epoch` (секунды с 1970-01-01, включая дробную часть). Обе принимают
константное имя части и рендерят нативную форму каждого провайдера, поэтому результат одинаков везде:

| Провайдер | `extract("quarter", dt)` | `extract("week", dt)` | `extract("dow", dt)` | `date_part("epoch", dt)` |
|---|---|---|---|---|
| PostgreSQL | `extract(quarter from dt)` | `extract(week from dt)` | `extract(dow from dt)` | `cast(extract(epoch from dt) as double precision)` |
| SQL Server | `datepart(quarter, dt)` | `datepart(isowk, dt)` | `(datepart(weekday, dt) + @@datefirst - 1) % 7` | `cast(datediff_big(millisecond, '19700101', dt) as float) / 1000.0` |
| MySQL/MariaDB | `quarter(dt)` | `weekofyear(dt)` | `(dayofweek(dt) - 1)` | `cast(unix_timestamp(dt) as double)` |
| SQLite | `cast((cast(strftime('%m', dt) as integer) + 2) / 3 as integer)` | ISO-неделя через `strftime('%j', date(dt, '-3 days', 'weekday 4'))` | `cast(strftime('%w', dt) as integer)` | `((julianday(dt) - 2440587.5) * 86400.0)` |
| ClickHouse | `toQuarter(dt)` | `toISOWeek(dt)` | `(toDayOfWeek(dt) % 7)` | `toFloat64(toUnixTimestamp(dt))` |

`DateTime.DayOfWeek` не транслируется как свойство (его аналог `datepart(weekday)` зависит от
сессионного `DATEFIRST`); для нормализованного значения используйте `extract("dow", value)` или
`extract("isodow", value)`.

## DateTimeOffset

`DateTimeOffset` поддерживается как тип колонки и скалярного значения на всех провайдерах; драйвер
читает его без конвертера значений. SQL-тип зависит от провайдера и определяет, сохранится ли исходное
смещение или только представленное им значение:

| Провайдер | Тип |
|---|---|
| PostgreSQL | `timestamp with time zone` |
| SQL Server | `datetimeoffset` |
| MySQL / MariaDB | `datetime` |
| ClickHouse | `DateTime64(6)` |
| SQLite | динамическая типизация (выделенного типа нет) |

### Серверная трансляция

Поддерживаемые операции `DateTimeOffset` транслируются в SQL и выполняются **на сервере**. В частности,
`Now` и `UtcNow` берут время базы данных, а не часы и локальную зону клиента:

| C# | SQL |
|---|---|
| `DateTimeOffset.Now` | SQL Server `sysdatetimeoffset()`; PostgreSQL `now()`; MySQL/MariaDB `utc_timestamp(6)`; ClickHouse `now64(6, 'UTC')`; SQLite `strftime('%Y-%m-%d %H:%M:%f','now') \|\| '+00:00'` |
| `DateTimeOffset.UtcNow` | SQL Server `todatetimeoffset(sysutcdatetime(), '+00:00')`; у остальных провайдеров то же, что `Now` |
| `.Year` `.Month` `.Day` `.Hour` `.Minute` `.Second` `.DayOfYear` | извлечение части даты, специфичное для провайдера, с явной нормализацией в UTC в PostgreSQL (`... at time zone 'UTC'`) и ClickHouse (`toTimeZone(value, 'UTC')`) |
| `.AddYears` `.AddMonths` `.AddDays` `.AddHours` `.AddMinutes` `.AddSeconds` `.AddMilliseconds` | прибавление даты средствами провайдера (см. [Арифметику дат](#арифметика-дат)); значимая дробная часть интервала сохраняется, а не усекается до целых единиц |

Nullable-значения и `DateTimeOffset?` в `Where`/`Select`/`OrderBy` подчиняются обычным правилам: SQL
`NULL` остаётся `null`, а `HasValue`/`Value` прозрачны.

Следующие члены не имеют SQL-трансляции и отклоняются с `NotSupportedException` при подготовке запроса.
nextorm не переключается на вычисление на клиенте и не сворачивает их как константы:

* **Свойства:** `.Offset`, `.UtcDateTime`, `.LocalDateTime`, `.Date`, `.Ticks` и `.DayOfWeek`, в том
  числе если по результату выполняется следующий доступ (`e.Value.Offset.TotalMinutes`,
  `e.Value.UtcDateTime.Year`, `e.Value.Date.AddDays(1)`).
* **Изменение смещения:** `.ToOffset(...)` — и с константным, и с динамическим аргументом.
* **Арифметика без SQL-формы:** `.AddTicks(...)` и `.Add(TimeSpan)` не транслируются в SQL.
  Дробные `.AddYears(...)` и `.AddMonths(...)` тоже не поддерживаются: аргумент CLR имеет тип `int`.

Форма проекции не меняет отказ: анонимная проекция, объект DTO, предикат и простой скаляр
(`Select(e => e.Value.DayOfWeek)`, включая `.First()`/`.Single()`) получают одно сообщение при
подготовке, до отправки SQL. Эта проверка действует на провайдерах с маппингом строк
(`IContextEnvironment.NeedMapping`); in-memory-провайдер по-прежнему вычисляет эти члены на клиенте.
Транслируемые члены (`.Year` … `.DayOfYear`, семейство `Add*`, `Now`/`UtcNow`) работают при любой форме
проекции.

`value.ToString(format)` и `string.Format` по-прежнему транслируются (см.
[Форматирование дат и чисел в строки](#форматирование-дат-и-чисел-в-строки)). Колонка табличного
параметра и элемент PostgreSQL-массива типа `DateTimeOffset` отображаются на форму timestamp with
time zone.

### Ограничения зоны и точности по провайдерам

Только SQL Server сохраняет исходное смещение UTC в значении. Остальные провайдеры при чтении
возвращают `DateTimeOffset` с нулевым смещением (`+00:00`): они хранят либо сам момент времени, либо
календарные дату и время без исходного смещения (wall time). Поэтому исходное смещение после записи не
всегда можно восстановить:

| Провайдер | Часы и смещение | Части и арифметика |
|---|---|---|
| SQL Server | `datetimeoffset` сохраняет смещение значения; `Now` — `sysdatetimeoffset()`, `UtcNow` — `todatetimeoffset(sysutcdatetime(), '+00:00')`. | Нативные `datepart` (по смещению значения) и `dateadd`, сохраняющий смещение; дробное значение в day/hour/minute/second/millisecond масштабируется в более мелкую единицу `dateadd`, чтобы не усечься. |
| PostgreSQL | `now()` возвращает момент времени, не зависящий от сессионной зоны; `timestamp with time zone` хранит момент времени, поэтому материализованное значение имеет нулевое смещение. | Части и `Add*` работают с представлением времени в UTC (`at time zone 'UTC'`), а `Add*` приводится обратно к `timestamptz`, поэтому результат не зависит от сессионной `TimeZone` и DST. |
| MySQL / MariaDB | `utc_timestamp(6)`; колонка `datetime` хранит календарные дату и время и **не** сохраняет смещение, поэтому исходное смещение не восстанавливается. | Нативные части сохранённой даты и времени и нативный `date_add`; дробное значение в day/hour/minute масштабируется в более мелкую единицу. |
| ClickHouse | `now64(6, 'UTC')`; `DateTime64(6)` **не** хранит смещение. Микросекундная точность сохраняется при материализации. | Части и `Add*` явно нормализуются в UTC (`toTimeZone(value, 'UTC')`); дробное значение в крупной единице масштабируется в `addMicroseconds`, чтобы дробь не потерялась. |
| SQLite | `strftime('%Y-%m-%d %H:%M:%f','now') \|\| '+00:00'`; динамическая типизация хранит момент времени UTC в виде текста с точностью до миллисекунды. | Части и арифметика UTC-текста через `strftime`/модификаторы даты; текст со смещением трактуется как момент времени. |

В ClickHouse значение материализуется через адаптацию читателя: драйвер отдаёт `DateTime64` как
`System.DateTime`; его интерпретируют как `DateTimeOffset` с нулевым смещением, сохраняя микросекунды.

## Расширенные дата и время PostgreSQL

Эти функции входят в расширенную библиотеку скалярных функций
([`SupportsExtendedScalarFunctions`](xref:NextORM.Core.ISqlDialect.SupportsExtendedScalarFunctions), только PostgreSQL):

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.make_interval(y, mo, d, h, mi, s)` | `make_interval(y, mo, 0, d, h, mi, s)` (параметр `weeks` у PostgreSQL зафиксирован в `0`) |
| `SqlFunctions.Postgres.make_time(h, mi, sec)` / `make_timestamp(y, mo, d, h, mi, sec)` | `make_time(...)` / `make_timestamp(...)` |
| `SqlFunctions.Postgres.age(a, b)` | `age(a, b)` (результат — `interval`; при материализации в колонку `TimeSpan` бросается `InvalidCastException`, если возвращённое значение несёт ненулевую месячную составляющую — любого знака, — с указанием календарных месяцев, поэтому месяц никогда не читается как 30 дней; значение с нулевыми месяцами конвертируется точно) |
| `SqlFunctions.Postgres.date_bin(stride, source, origin)` | `date_bin(cast(stride as interval), source, origin)` |
| `SqlFunctions.Postgres.justify_days(interval)` / `justify_hours(interval)` | `justify_days(interval)` / `justify_hours(interval)` |
| `SqlFunctions.Postgres.to_char(value, format)` | `to_char(value, format)` |
| `SqlFunctions.Postgres.to_date(text, format)` | `to_date(text, format)` |
| `SqlFunctions.Postgres.to_number(text, format)` | `to_number(text, format)` |
| `SqlFunctions.Postgres.to_timestamp(epoch)` / `to_timestamp(text, format)` | `to_timestamp(...)` |
| `SqlFunctions.Postgres.timezone(zone, value)` | `timezone(zone, value)` |
| `SqlFunctions.Postgres.current_date()` / `current_time()` / `localtime()` / `localtimestamp()` | те же ключевые слова |
| `SqlFunctions.Postgres.pg_typeof(x)` | `cast(pg_typeof(x) as text)` |

API `Postgres` предоставляет следующие функции даты и времени, один член на серверную
перегрузку, и каждое имя гейтится **отдельно** через
[`IScalarFunctions.Supports`](xref:NextORM.Core.IScalarFunctions.Supports(System.String)), а не общим
флагом семейства:

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.date_subtract(value, interval)` | `date_subtract(value, interval)` → `timestamptz` |
| `SqlFunctions.Postgres.date_subtract(value, interval, zone)` | `date_subtract(value, interval, zone)` → `timestamptz` |
| `SqlFunctions.Postgres.justify_interval(interval)` | `justify_interval(interval)` → `interval` |
| `SqlFunctions.Postgres.make_timestamptz(y, mo, d, h, mi, sec)` | `make_timestamptz(y, mo, d, h, mi, sec)` → `timestamptz` |
| `SqlFunctions.Postgres.make_timestamptz(y, mo, d, h, mi, sec, zone)` | `make_timestamptz(..., zone)` → `timestamptz` |
| `SqlFunctions.Postgres.clock_timestamp()` | `clock_timestamp()` → `timestamptz` |
| `SqlFunctions.Postgres.statement_timestamp()` | `statement_timestamp()` → `timestamptz` |
| `SqlFunctions.Postgres.transaction_timestamp()` | `transaction_timestamp()` → `timestamptz` |
| `SqlFunctions.Postgres.timeofday()` | `timeofday()` → `text` |
| `SqlFunctions.Postgres.isfinite(value)` (`DateOnly?`) | `isfinite(value)` → `boolean` (форма `date`) |
| `SqlFunctions.Postgres.isfinite(value)` (`DateTime?`) | `isfinite(value)` → `boolean` (форма `timestamp`) |
| `SqlFunctions.Postgres.isfinite(value)` (`TimeSpan?`) | `isfinite(value)` → `boolean` (форма `interval`) |

`clock_timestamp()` вычисляется на каждую строку и меняется внутри одного запроса, а
`statement_timestamp()` фиксируется на старте запроса, `transaction_timestamp()` — на старте
транзакции. Обе формы `date_subtract` возвращают `timestamp with time zone` (поставляемые сигнатуры
возвращают `DateTime?`, а не `interval`), а `justify_interval` возвращает `interval` и потому идёт
через обработку interval провайдера: вернувшийся interval с ненулевой месячной составляющей
отклоняется через `InvalidCastException` на пути смэппированных колонок. NULL-аргумент даёт NULL, а
каждое имя гейтится по имени, поэтому провайдер без `IScalarFunctions` закрывается отказом
`NotSupportedException`.

Три члена отклоняются во время подготовки запроса: каждый возвращает `void`, а у модели выражений
нет проекции типа `void`, поэтому достоверного CLR-результата не существует и SQL не отправляется:

| Отклонённый член | Проверенная причина |
|---|---|
| `SqlFunctions.Postgres.pg_sleep(seconds)` | `pg_sleep` возвращает `void`; сфабрикованное значение никогда не возвращается. |
| `SqlFunctions.Postgres.pg_sleep_for(interval)` | `pg_sleep_for` возвращает `void`; сфабрикованное значение никогда не возвращается. |
| `SqlFunctions.Postgres.pg_sleep_until(timestamptz)` | `pg_sleep_until` возвращает `void`; сфабрикованное значение никогда не возвращается. |

Для построения дат и арифметики в остальном используется переносимый набор: `date_from_parts`
(рендерит PostgreSQL `make_date`), `date_add`, `date_diff`, `date_trunc` и члены `DateTime` (см.
[Арифметику дат](#арифметика-дат) ниже).

Oracle-совместимые конверсии MariaDB **зависят от версии** и не входят в переносимую поверхность:
`months_between` (12.2.1), `to_date` (12.3) и `to_number` (семейство 12.2, принудительный минимум 12.2.1)
отклоняются с `NotSupportedException` контекстом `MariaDbDataContext` без версии; `add_months`/`to_char`
доступны с MariaDB 10.6. См.
[MySQL и MariaDB-специфичный SQL](../guide/provider-specific-sql/mysql.md#mariadb).

Поддержка функций даты и времени в MariaDB и оговорки к их поведению перечислены в
[каталоге MariaDB](08-reference.md#mariadb-catalogue).

## Форматирование дат и чисел в строки

nextorm транслирует culture-invariant подмножество CLR-форматирования — `string.Format`,
интерполяцию со спецификатором (`$"{e.Created:yyyy-MM-dd}"`) и `value.ToString(format)` — в родную
функцию форматирования провайдера. Языки шаблонов несовместимы (SQL Server `FORMAT` использует
.NET-шаблоны, PostgreSQL `to_char`, а `DATE_FORMAT`/`strftime`/`formatDateTime` — свои `%`-шаблоны),
поэтому nextorm принимает только документированное переносимое подмножество и **отклоняет** всё
остальное, вместо того чтобы молча сгенерировать SQL с другим форматированием:

* **Числа** — стандартные спецификаторы `N`, `F`, `D`, `X` с необязательной точностью
  (`$"{amount:N2}"`, `value.ToString("D8")`). Провайдер, который не может выразить спецификатор
  точно (в MySQL/MariaDB нет `F` без группировки; в SQLite и ClickHouse нет инвариантного `N`),
  бросает `NotSupportedException`.
* **Даты** — токены `yyyy`, `yy`, `MM`, `dd`, `HH`, `mm`, `ss` с разделителями `-`, `/`, `.`, `:`,
  `T` и пробелом (`$"{e.Created:yyyy-MM-dd}"`). Всё остальное отклоняется.
* **Культура** — только инвариантная: `string.Format` без провайдера или с
  `CultureInfo.InvariantCulture`. Любой другой `IFormatProvider` бросает исключение.

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        Total = string.Format("Total: {0:N2}", e.Numeric),
        Month = e.Datetime!.Value.ToString("yyyy-MM")
    })
    .ToList();
```

```sql
-- PostgreSQL
select id, ('Total: '||to_char(m, 'FM9999999999999990.' || repeat('0', 2))) as total, to_char(dt, 'YYYY-MM') as month
 from complex_entity
```

| C# | PostgreSQL | SQL Server | MySQL/MariaDB | SQLite | ClickHouse |
|---|---|---|---|---|---|
| `N{p}` | — | `format(v, 'N{p}')` | `format(v, p)` | — | — |
| `F{p}` | `to_char(v, 'FM…0.{p}')` | `format(v, 'F{p}')` | — | `printf('%.{p}f', v)` | `format('{:.{p}f}', v)` |
| `D{p}` | `to_char(v, 'FM' \|\| repeat('0', {p}))` | `format(v, 'D{p}')` | `lpad(v, {p}, '0')` | `printf('%0{p}d', v)` | `leftPad(toString(v), {p}, '0')` |
| `X{p}` | `to_hex(v)` | `format(v, 'X{p}')` | `hex(v)` | `printf('%0{p}x', v)` | `hex(v)` |
| `yyyy-MM-dd` | `to_char(v, 'YYYY-MM-DD')` | `format(v, 'yyyy-MM-dd')` | `date_format(v, '%Y-%m-%d')` | `strftime('%Y-%m-%d', v)` | `formatDateTime(v, '%Y-%m-%d')` |

Для формата вне этого подмножества объявите пользовательскую функцию нужного провайдера. На SQL Server,
например, UDF `format`:

```csharp
public static class DemoUdf
{
    [SqlFunction("format")]
    public static string Format(DateTime? value, string format) => throw new NotSupportedException();
}
```

На PostgreSQL ту же задачу решает `SqlFunctions.Postgres.to_char(value, 'YYYY-MM')`
([`SupportsExtendedScalarFunctions`](xref:NextORM.Core.ISqlDialect.SupportsExtendedScalarFunctions)).

## Усечение даты (PostgreSQL, SQL Server, ClickHouse)

`SqlFunctions.Sql.date_trunc(field, value)` усекает отметку времени до части даты
([`SupportsDateTrunc`](xref:NextORM.Core.ISqlDialect.SupportsDateTrunc); его включают PostgreSQL, SQL Server 2022+ и ClickHouse). Поле должно
быть константной строкой из поддерживаемого набора. SQL Server отрисовывает `datetrunc(part, value)`,
сворачивая множественные ANSI-части в единственные T-SQL-написания (`milliseconds` → `millisecond`)
и отклоняя `decade`/`century`/`millennium`; ClickHouse отрисовывает `dateTrunc('part', value)` с тем
же сворачиванием и тем же отклонением трёх крупных частей:

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Select(e => new { Month = SqlFunctions.Sql.date_trunc("month", e.Datetime) })
    .ToList();
```

```sql
-- PostgreSQL / SQL Server 2022+
select date_trunc('month', dt) as "Month"
 from complex_entity
-- ClickHouse
select dateTrunc('month', dt) as `Month`
 from complex_entity
```

## Арифметика дат

`SqlFunctions.Sql.date_add(field, amount, value)` прибавляет к дате/времени заданное число единиц, а
`SqlFunctions.Sql.end_of_month(value)` возвращает последний день месяца ([`SupportsDateArithmetic`](xref:NextORM.Core.ISqlDialect.SupportsDateArithmetic);
его включают PostgreSQL, SQL Server, ClickHouse, MySQL/MariaDB и SQLite). Поле должно быть константной
строкой; диалект проверяет, какие части он принимает ([`SupportsDateAddField`](xref:NextORM.Core.ISqlDialect.SupportsDateAddField(System.String)) и др.).
SQL Server отрисовывает `dateadd(field, amount, value)` и `eomonth(value)`, сворачивая
`decade`/`century`/`millennium` в масштабированное прибавление `year`; PostgreSQL отрисовывает
интервальную арифметику; ClickHouse отрисовывает выделенные функции
`addDays`/`addMonths`/…/`addSeconds` (сворачивая `decade` и `century` в масштабированный `addYears`) и
`toLastDayOfMonth(value)`; MySQL/MariaDB отрисовывают `date_add(value, interval n unit)` и
`last_day(value)`; SQLite настраивает дату через строку-модификатор `datetime`/`strftime`.
`SqlFunctions.Sql.date_diff(field, start, end)` возвращает число границ `<field>` между двумя отметками
времени 32-битным счётчиком (`int?`; SQL Server `datediff`, ClickHouse `dateDiff`, MySQL/MariaDB
`timestampdiff`); резервные реализации PostgreSQL и SQLite считают части даты границами, а части
времени — целыми единицами. Ширина 32 бита ограничивает диапазон: промежуток, число границ в котором не
укладывается в Int32, выходит за контракт узкой функции — для него используйте `date_diff_big`.
`SqlFunctions.Sql.date_diff_big(field, start, end)` — 64-битный вариант (`long?`; SQL Server
`datediff_big`, остальные расширяют результат), он сохраняет знаковые промежутки, счётчик которых
превышает Int32, например длинный промежуток в `millisecond`/`microsecond`.
Sub-day `date_add`/`DateTime.Add*` продвигает `date`-операнд к дробному
timestamp (SQL Server `datetime2`, ClickHouse `DateTime`/`DateTime64`), чтобы время суток не терялось.
`SqlFunctions.Sql.date_from_parts(year, month, day)` строит дату. `DateTime.AddDays`/`AddMonths`/… внутри
проекции или предиката идут через тот же хук:

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Select(e => new
    {
        NextDay = SqlFunctions.Sql.date_add("day", 1, e.Datetime),
        MonthEnd = SqlFunctions.Sql.end_of_month(e.Datetime)
    })
    .ToList();
```

```sql
-- SQL Server
select dateadd(day, 1, dt) as [NextDay], eomonth(dt) as [MonthEnd]
 from complex_entity
-- PostgreSQL
select dt + (1 * interval '1 day') as "NextDay", (date_trunc('month', dt) + interval '1 month - 1 day') as "MonthEnd"
 from complex_entity
-- ClickHouse
select addDays(dt, 1) as `NextDay`, toLastDayOfMonth(dt) as `MonthEnd`
 from complex_entity
-- MySQL/MariaDB
select date_add(dt, interval 1 day) as `NextDay`, last_day(dt) as `MonthEnd`
 from complex_entity
-- SQLite
select datetime(dt, (1) || ' days') as 'NextDay', date(dt, 'start of month', '+1 month', '-1 day') as 'MonthEnd'
 from complex_entity
```

В ClickHouse сложение `year`, `decade` и `century` использует `DateTime64(6)`: операнд продвигается
через `toDateTime64(x, 6)` перед масштабированным `addYears`. Тип SQL-результата для этих трёх
единиц — `DateTime64(6)`, при этом CLR-API не меняется. `millennium` не поддерживается и бросает
исключение до выполнения. На закреплённом ClickHouse 25.8 поддерживаемые результаты лежат в
диапазоне 1900–2299; арифметика за его пределами не поддерживается. Входные значения нормализуются
до микросекунд, более тонкая точность отбрасывается.

| C# | SQL Server | PostgreSQL | ClickHouse | MySQL/MariaDB | SQLite |
|---|---|---|---|---|---|
| `SqlFunctions.Sql.date_add("day", n, x)` | `dateadd(day, n, x)` | `x + (n * interval '1 day')` | `addDays(x, n)` | `date_add(x, interval n day)` | `datetime(x, (n) \|\| ' days')` |
| `SqlFunctions.Sql.date_add("decade", n, x)` | `dateadd(year, (n) * 10, x)` | `x + (n * interval '10 years')` | `addYears(toDateTime64(x, 6), (n) * 10)` | `date_add(x, interval (n) * 10 year)` | `datetime(x, ((n) * 10) \|\| ' years')` |
| `SqlFunctions.Sql.end_of_month(x)` | `eomonth(x)` | `date_trunc('month', x) + interval '1 month - 1 day'` | `toLastDayOfMonth(x)` | `last_day(x)` | `date(x, 'start of month', '+1 month', '-1 day')` |
| `SqlFunctions.Sql.date_diff("day", a, b)` | `datediff(day, a, b)` | `cast(b as date) - cast(a as date)` | `dateDiff('day', a, b)` | `timestampdiff(day, a, b)` | `(strftime('%s', b) - strftime('%s', a)) / 86400` |
| `SqlFunctions.Sql.date_diff_big("milliseconds", a, b)` | `datediff_big(millisecond, a, b)` | `cast(trunc(extract(epoch from (b - a)) * 1000) as bigint)` | `dateDiff('millisecond', a, b)` | `cast((timestampdiff(microsecond, a, b) / 1000) as signed)` | `((strftime('%s', b) - strftime('%s', a)) * 1000)` |
| `SqlFunctions.Sql.date_from_parts(y, m, d)` | `datefromparts(y, m, d)` | `make_date(y, m, d)` | `makeDate(y, m, d)` | `str_to_date(concat_ws('-', y, m, d), '%Y-%m-%d')` | `date(printf('%04d-%02d-%02d', y, m, d))` |
| `x.AddDays(7)` | `dateadd(day, 7, x)` | `x + (7 * interval '1 day')` | `addDays(x, 7)` | `date_add(x, interval 7 day)` | `datetime(x, (7) \|\| ' days')` |
| `x.AddMonths(2)` | `dateadd(month, 2, x)` | `x + (2 * interval '1 month')` | `addMonths(x, 2)` | `date_add(x, interval 2 month)` | `datetime(x, (2) \|\| ' months')` |

## Часы, смещение и `*FROMPARTS` SQL Server

Функции часов, смещения и `*FROMPARTS` живут на `SqlFunctions.SqlServer` и гейтятся по имени
[`ISqlServerFunctions`](xref:NextORM.Core.ISqlServerFunctions); SQL Server — единственный провайдер,
реализующий флаг, поэтому все остальные (включая in-memory) бросают `NotSupportedException`.
`sysdatetime`/`sysutcdatetime` — недетерминированные серверные часы (локальные и UTC), поэтому их
нельзя считать фиксированным значением; `switchoffset`/`todatetimeoffset` принимают смещение либо
как константную строку (`"-08:00"`), либо как число минут со знаком.

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Select(e => new
    {
        Now = SqlFunctions.SqlServer.sysdatetime(),
        NowOffset = SqlFunctions.SqlServer.sysdatetimeoffset(),
        UtcNow = SqlFunctions.SqlServer.sysutcdatetime(),
        Switched = SqlFunctions.SqlServer.switchoffset(SqlFunctions.SqlServer.sysdatetimeoffset(), "-08:00"),
        Offset = SqlFunctions.SqlServer.todatetimeoffset(e.Datetime, 120),
        Time = SqlFunctions.SqlServer.timefromparts(1, 2, 3, 4, 7),
        Stamp = SqlFunctions.SqlServer.datetime2fromparts(2020, 1, 2, 3, 4, 5, 6, 3)
    })
    .ToList();
```

```sql
select sysdatetime() as [Now], sysdatetimeoffset() as [NowOffset], sysutcdatetime() as [UtcNow],
       switchoffset(sysdatetimeoffset(), '-08:00') as [Switched], todatetimeoffset(dt, 120) as [Offset],
       timefromparts(1, 2, 3, 4, 7) as [Time], datetime2fromparts(2020, 1, 2, 3, 4, 5, 6, 3) as [Stamp]
 from complex_entity
```

| C# | SQL |
|---|---|
| `sysdatetime()` | `sysdatetime()` |
| `sysdatetimeoffset()` | `sysdatetimeoffset()` |
| `sysutcdatetime()` | `sysutcdatetime()` |
| `switchoffset(value, timeZone)` / `switchoffset(value, minutes)` | `switchoffset(value, <offset>)` |
| `todatetimeoffset(value, timeZone)` / `todatetimeoffset(value, minutes)` | `todatetimeoffset(value, <offset>)` |
| `timefromparts(h, mi, s, fractions, precision)` | `timefromparts(...)` |
| `smalldatetimefromparts(y, mo, d, h, mi)` | `smalldatetimefromparts(...)` |
| `datetimefromparts(y, mo, d, h, mi, s, ms)` | `datetimefromparts(...)` |
| `datetime2fromparts(y, mo, d, h, mi, s, fractions, precision)` | `datetime2fromparts(...)` |
| `datetimeoffsetfromparts(y, mo, d, h, mi, s, fractions, hourOffset, minuteOffset, precision)` | `datetimeoffsetfromparts(...)` |

`timefromparts`, `datetime2fromparts` и `datetimeoffsetfromparts` требуют, чтобы завершающая точность
была **константным целым в `0..7`**: неконстантное, `null` или выходящее за диапазон значение бросает
`NotSupportedException` до генерации SQL. `null` в любой другой части даёт `null`-результат, как у
нативной функции. `timefromparts` материализуется как `TimeSpan`, конструкторы
`smalldatetime`/`datetime`/`datetime2` — как `DateTime`, а функции часов и смещения — как
`DateTime` / `DateTimeOffset`, соответствующие типу результата T-SQL. Это датовая половина
скалярной поверхности, специфичной для SQL Server; остальные T-SQL-скаляры описаны на
соответствующих категорийных страницах.

Чтение нативного `time` не меняет тип маппинга. Результат `timefromparts`/`cast` и физическая колонка
`time`, `time(3)` или `time(7)` читаются построчно как `TimeSpan`, сохраняя точность значения.
Свойство-**длительность** (`TimeSpan` с `[Duration(...)]` или fluent-методом `Duration(...)`) по-прежнему
хранится в SQL Server как `bigint` и масштабируется через свой `DurationUnit`. В отличие от времени
суток, длительность может быть отрицательной или составлять 24 часа и больше.

**Проекции `TimeOnly`.** Маппинг сохраняет время суток и точность до тика в **SQL Server** (`time`,
который драйвер читает как `TimeSpan`, 100 нс) и **PostgreSQL** (`time`, микросекунды). Значение вне
`[00:00:00, 24:00:00)` отклоняется с `NotSupportedException`, а не заворачивается и не обрезается.
**MySQL** и **MariaDB** отклоняют проекцию без конвертера: `TIME` — длительность, которая может быть
отрицательной или не меньше 24 часов. **SQLite** и **ClickHouse** отклоняют её, потому что у них нет
нативного типа времени суток; ClickHouse привязывает `TimeOnly` как `String`.

**Явные конвертеры и другие формы.** Объявленный конвертер значений имеет приоритет: ветка `TimeOnly`
в маппере применяется только к колонке **без** конвертера, поэтому явный конвертер управляет маппингом
на **любом** провайдере. Чтение `TIME` в `TimeOnly` проверено на **MySQL** и **MariaDB**. На
**SQLite** (целые тики или текст) и **ClickHouse** (`String`) конвертер должен переинтерпретировать или
разобрать хранимое значение; это решение вызывающего кода, поэтому отказ для проекций без конвертера
здесь не применяется. Потоки JSON и CSV-терминал всё равно отклоняют `TimeOnly` — каждый своим
`NotSupportedException` на этапе планирования формы. Поведение `TimeSpan`, `DateTime` и `DateOnly` не
изменилось.

## Приведение и части даты (ClickHouse)

ClickHouse предоставляет свои `to*`-функции даты/времени через `SqlFunctions.ClickHouse`
([`DateConversion`](xref:NextORM.Core.ISqlDialect.DateConversion); только ClickHouse).
`to_date`/`to_date_time`/`to_date32` приводят к `Date`/`DateTime`/`Date32`;
`to_year`/`to_quarter`/`to_month`/`to_day_of_month`/`to_day_of_week`/`to_day_of_year`/`to_hour`/
`to_minute`/`to_second` возвращают части даты (`toDayOfWeek` — понедельник 1 … воскресенье 7);
`to_start_of_year`/`_quarter`/`_month`/`_week`/`_day`/`_hour`/`_minute`/`_second` усекают до начала
периода, а `to_monday` возвращает ISO-понедельник недели (`toStartOfWeek` начинает неделю с
воскресенья); `to_yyyymm`/`to_yyyymmdd` упаковывают дату в целое, `to_unix_timestamp` возвращает
секунды Unix. Проекции `DateTime.Year`/`Month`/`Day`/`Hour`/… в ClickHouse используют те же
`to`-аксессоры. Аксессоры, возвращающие целое, а также `toYYYYMM`/`toYYYYMMDD`/`toUnixTimestamp`
оборачиваются в `toInt32`/`toInt64`, чтобы построитель строк мог их прочитать. На любом другом
провайдере вся поверхность бросает `NotSupportedException`.

```csharp
var rows = dataContext.From<IComplexEntity>()
    .Select(e => new
    {
        Year = SqlFunctions.ClickHouse.to_year(e.Datetime),
        MonthStart = SqlFunctions.ClickHouse.to_start_of_month(e.Datetime)
    })
    .ToList();
```

```sql
select toInt32(toYear(dt)) as `Year`, toStartOfMonth(dt) as `MonthStart`
 from complex_entity
```

### Функции даты и времени

Остальной каталог даты/времени ClickHouse типизирован на `ClickHouseFunctions`. Результаты объявлены
явно: `make_date`/`make_date32`/`to_modified_julian_day`/`to_time` возвращают целые,
`make_date_time` — `DateTime`, `server_timezone`/`timezone_of`/`date_name` — `string`, семейство
`timezone_offset` — `int`, а `now64`/`time_slot`/`from_unix_timestamp*` сохраняют точность
`DateTime64` вендора.

| Функция | SQL |
|---|---|
| `SqlFunctions.ClickHouse.make_date(y, m, d)` / `make_date32(y, m, d)` | `makeDate` / `makeDate32` |
| `SqlFunctions.ClickHouse.make_date_time(y, m, d, h, mi, s)` | `makeDateTime(...)` |
| `SqlFunctions.ClickHouse.now64([scale[, timezone]])` | `now64(...)` |
| `SqlFunctions.ClickHouse.now_in_block([scale[, timezone]])` | `nowInBlock(...)` |
| `SqlFunctions.ClickHouse.time_slot(ts)` / `time_slots(start, duration)` | `timeSlot` / `timeSlots` |
| `SqlFunctions.ClickHouse.to_start_of_five_minutes(ts)` / `_ten` / `_fifteen` | `toStartOfFiveMinutes` / `Ten` / `FifteenMinutes` |
| `SqlFunctions.ClickHouse.to_start_of_interval(ts, seconds[, origin])` | `toStartOfInterval(ts, INTERVAL ...)` |
| `SqlFunctions.ClickHouse.to_iso_year(ts)` / `to_week` / `to_year_week` / `to_last_day_of_week` | `toISOYear` / `toWeek` / `toYearWeek` / `toLastDayOfWeek` |
| `SqlFunctions.ClickHouse.to_days_in_month(ts)` | `toDaysInMonth(ts)` |
| `SqlFunctions.ClickHouse.to_modified_julian_day(ts)` | `toModifiedJulianDay(ts)` |
| `SqlFunctions.ClickHouse.age(ts1, ts2)` | `age(ts1, ts2)` |
| `SqlFunctions.ClickHouse.date_name(part, ts)` | `dateName(part, ts)` |
| `SqlFunctions.ClickHouse.server_timezone()` / `timezone_of(ts)` / `timezone_offset(ts)` | `serverTimezone` / `timezoneOf` / `timezoneOffset` |
| `SqlFunctions.ClickHouse.to_time(ts)` | `toTime(ts)` |
| `SqlFunctions.ClickHouse.timestamp(ts)` | `timestamp(ts)` |
| `SqlFunctions.ClickHouse.from_unix_timestamp(ts[, tz])` / `_64_milli` / `_64_micro` | `fromUnixTimestamp` / `fromUnixTimestamp64Milli` / `Micro` |

Три члена остаются отклонёнными с проверенной причиной: `from_utc_timestamp` (пара «настенное время,
зона» непредставима в `System.DateTime`), `to_time64` (`Time64(scale)` не имеет CLR-носителя) и
`from_unix_timestamp64_nano` (`DateTime64(9)` превышает разрешение `DateTime` в 100 нс). См.
[ClickHouse-specific SQL › Неподдерживаемые функции](../guide/provider-specific-sql/clickhouse.md#неподдерживаемые-функции).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`QFN-005`](../features/index.md#qfn-005) | Календарное усечение `SqlFunctions.Sql.date_trunc` |
