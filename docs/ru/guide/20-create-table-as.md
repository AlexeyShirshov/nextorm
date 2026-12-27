# Материализация запроса в таблицу (`CREATE TABLE ... AS SELECT`)

> Используйте временную таблицу, если следующему запросу нужны строки,
> полученные предыдущим. `ToTempTable(name)` создаёт таблицу сразу, а
> `AsTempTable()` создаёт свежую таблицу при чтении источника следующим запросом.
> Для постоянной таблицы используйте `ToTable(name)`; особенности временных
> таблиц у отдельных провайдеров описаны ниже. В отличие от
> [обобщённого табличного выражения (CTE)](10-cte.md), материализованная
> таблица доступна последующим запросам на том же соединении. nextorm не
> отслеживает изменения и не предоставляет `SaveChanges`: каждый терминал
> выполняет одну команду или батч.

**Предварительно:** [Обобщённые табличные выражения](10-cte.md) · [Изменение данных (INSERT)](17-insert-statement.md) · [Сырой SQL](14-raw-sql.md) · [Обзор провайдеров](../connecting-providers/overview.md)

## Создание временной таблицы

`ToTempTable(name)` строит `CREATE TEMPORARY TABLE <name> AS <select>` из запроса, к которому вызван, и выполняет его:

```csharp
session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTable("recent_orders");

await session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTableAsync("recent_orders", cancellationToken: cancellationToken);
```

Имя цели обязательно и используется дословно (применяется только кавычение идентификатора); соглашение
об именовании **не** применяется, потому что сырое имя — не сущность. Если придумывать имя не хочется,
используйте [ленивую форму `AsTempTable`](#ленивые-временные-таблицы-astemptable): она сама генерирует
имя `__nextorm_temp_xxxxxxxx` и материализует таблицу при каждом чтении. Захваченные в запросе значения
становятся параметрами и переносятся вместе с телом запроса, как в обычном запросе.

Временная таблица живёт в пределах сессии. Создавайте и читайте её на **одном контексте** (контекст
держит одно соединение открытым), а читайте обратно через `From("name")` аксессорами
[`TableAlias`](xref:NextORM.Core.TableAlias). Пул соединений, переназначающий backend на транзакцию,
требует одной транзакции вокруг обоих шагов — см. [Привязка к сессии и пулеры соединений](#привязка-к-сессии-и-пулеры-соединений):

```csharp
var orders = session.From("recent_orders")
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

`ToTempTableSql(name)` рендерит SQL без открытия соединения; `ToTempTable` / `ToTempTableAsync` выполняют его.

## Создание пустой временной таблицы с первичным ключом

Используйте `CreateEmptyTempTable` на `DataSession` SQLite или PostgreSQL, если нужна таблица с явной схемой вместо копирования строк запроса:

```csharp
await db.CreateEmptyTempTable("keys_pick", [("id", typeof(string))], "id",
    withoutRowId: true); // Только SQLite; передайте false для PostgreSQL.

await db.CreateBulkInsertBuilder<KeyRow>(options => options
        .Table("keys_pick").TargetKind(BulkInsertTargetKind.LocalTemporary))
    .Values(keys)
    .BulkInsertAsync(cancellationToken);
```

Сопоставьте `KeyRow` с объявленными именами колонок и выполняйте обе операции в одном контексте и сеансе БД. Имя первичного ключа должно точно совпадать с именем объявленной колонки. Поддерживаются CLR-типы `string`, `int`, `long`, `double`, `decimal`, `bool`, `byte[]`, включая nullable-варианты типов значений. PostgreSQL отклоняет `withoutRowId: true`. Новый API не меняет материализацию запросов через `ToTempTableAsync` и `BatchBuilder.CreateTempTable`.

## Привязка к сессии и пулеры соединений

Временная таблица живёт в **сессии** базы (на backend-сервере), а не просто на клиентском соединении. Если PostgreSQL стоит за пулером, который переназначает backend на каждую транзакцию, — PgBouncer в режиме `transaction`, или любой балансировщик уровня соединения — две команды на одном клиентском соединении могут уйти на разные backend'ы, и читающая падает с `relation "recent_orders" does not exist`.

Одного открытого клиентского соединения поэтому недостаточно. Оберните `CREATE TEMPORARY TABLE ... AS SELECT` и **каждый** запрос, читающий эту таблицу, в одну явную транзакцию: PgBouncer закрепляет сервер на весь `BEGIN … COMMIT`, и оба шага идут на одном backend:

```csharp
var transactions = (ITransactionManager)session;
await using var tx = await transactions.BeginTransactionAsync();

session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTable("recent_orders");

var orders = session.From("recent_orders")
    .Select(t => new { Id = t.GetInt32("id") })
    .ToList();

await tx.CommitAsync();
```

* Оставляйте `OnCommit` по умолчанию — `PreserveRows`: `Drop` и `DeleteRows` очищают или удаляют таблицу на коммите.
* Таблица **не** переживает транзакцию. После `COMMIT` пулер может отдать следующую транзакцию другому backend'у, где таблицы нет; не рассчитывайте на неё между транзакциями.
* В режиме PgBouncer `session` backend закреплён на всю клиентскую сессию, и транзакция не нужна; в режиме `statement` транзакции недостаточно.
* Prepared statements — отдельная проблема режима `transaction`: подготовленный на одном backend'е запрос нельзя выполнить на другом, поэтому может понадобиться `max_prepared_statements=0` на PgBouncer или отключённые prepared statements на стороне провайдера.

## Создание и чтение за один батч

Материализацию и читающий её запрос можно отправить одним батчем — один round trip на одной серверной сессии, поэтому session-scoped таблица видна за пулером уровня соединения. Используйте общий [`BatchBuilder`](xref:NextORM.Core.BatchBuilder); он описан в [Выполнение утверждений одним батчем](25-sql-batch.md).

```csharp
var orders = session.CreateBatchBuilder()
    .CreateTempTable("recent_orders", session.From<IOrder>()
        .Where(x => x.Total > minTotal)
        .Select(x => new { x.Id, x.Total }))
    .Query(session.From("recent_orders")
        .Select(t => new { Id = t.GetInt32("id") }))
    .ToList();
```

Материализация и чтение уходят в базу одним батчем; `.ToSql()` возвращает `;`-склеенный текст, который отправляется:

```sql
create temporary table recent_orders as select id, total
 from orders
 where (total > @b0_minTotal); select id
 from recent_orders
```

Захваченный `minTotal` становится параметром, а его имя получает префикс на утверждение (`b0_minTotal`), поэтому оно не может совпасть с одноимённой переменной в другом утверждении батча.

## Ленивые временные таблицы (`AsTempTable`)

`AsTempTable()` превращает запрос в **ленивый** источник: ничего не выполняется. Таблица создаётся (и читается) только тогда, когда запрос читает источник через `From(...)`, и каждое чтение делает это одним батчем — `DROP TABLE IF EXISTS`, `CREATE TEMPORARY TABLE ... AS SELECT` и чтение — на одной серверной сессии. Поэтому таблица всегда материализуется заново, а чтение не зависит от закрепления соединения:

```csharp
var source = session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .AsTempTable();   // ничего не выполняется

var orders = session.From(source)   // материализация и чтение одним батчем
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

`source.Name` — сгенерированное имя `__nextorm_temp_xxxxxxxx`; соглашение об именовании к нему не применяется. Повторное чтение того же источника материализует его заново (drop и повторное создание), поэтому оно никогда не вернёт устаревшие строки и не упадёт с `table already exists`. Поскольку материализация идёт одним батчем с чтением, этой форме не нужен `BeginTransaction` вокруг двух шагов даже за пулером уровня транзакции.

`AsTempTable()` доступен и на построенном запросе (после `Select`), и на построителе (все колонки источника); [`CreateTableOptions`](xref:NextORM.Core.CreateTableOptions) управляет утверждением. Поддерживается на тех же провайдерах, что и `ToTempTable` (PostgreSQL, SQLite, MySQL, MariaDB); SQL Server, ClickHouse и контекст in-memory отклоняют её при построении SQL.

`ToBatchSql()` рендерит весь батч без выполнения:

```csharp
var sql = session.From(source)
    .Select(t => new { Id = t.GetInt32("id") })
    .ToBatchSql();
// drop table if exists __nextorm_temp_xxxxxxxx;
// create temporary table __nextorm_temp_xxxxxxxx as select ...;
// select id
// from __nextorm_temp_xxxxxxxx
```

Скалярные терминалы (`Count`, `Any`, …) и все терминалы материализации (`ToList`, `First`, `Single`, `ToAsyncEnumerable`, …) тоже выполняют батч.

## Создание постоянной таблицы

`ToTable(name)` использует тот же запрос, но материализует в постоянную таблицу (на SQL Server рендерит `SELECT ... INTO <name>`):

```csharp
session.From<IOrder>().Select(x => new { x.Id, x.Total }).ToTable("order_archive");
```

В отличие от временной, постоянная таблица переживает сессию (и не привязана к одному соединению).

## Опции

Передайте [`CreateTableOptions`](xref:NextORM.Core.CreateTableOptions), чтобы управлять утверждением:

```csharp
session.From<IOrder>()
    .Select(x => new { x.Id })
    .ToTempTable("recent_orders", new CreateTableOptions
    {
        IfNotExists = true,
        Columns = ["order_id"],
        OnCommit = TempTableOnCommit.Drop,
        WithData = false,
    });
```

Любой терминал также принимает callback [`CreateTableOptionsBuilder`](xref:NextORM.Core.CreateTableOptionsBuilder),
который настраивает те же опции в свободном стиле; терминал сам собирает из него `CreateTableOptions`:

```csharp
session.From<IOrder>()
    .Select(x => new { x.Id })
    .ToTempTable("recent_orders", o => o
        .IfNotExists()
        .Columns("order_id")
        .OnCommit(TempTableOnCommit.Drop)
        .WithData(false));
```

| Опция | Действие | Провайдеры |
|---|---|---|
| `IfNotExists` | Добавляет `IF NOT EXISTS`, поэтому повтор команды становится безоперационным. | PostgreSQL, SQLite, MySQL, MariaDB, ClickHouse (`SELECT ... INTO` в SQL Server это отклоняет) |
| `DropExisting` | Рендерит `DROP TABLE IF EXISTS <name>` перед созданием, поэтому повтор заменяет таблицу строками текущего запроса. Только постоянный `ToTable`; взаимоисключающе с `IfNotExists`. | Все провайдеры |
| `Columns` | Задаёт имена колонок цели вместо вывода их из запроса. | PostgreSQL, MySQL, MariaDB (SQLite выводит все колонки; SQL Server берёт имена из select-list; ClickHouse требует пары `name type`) |
| `OnCommit` | `ON COMMIT { PRESERVE ROWS \| DELETE ROWS \| DROP }` временной таблицы; допустимо только с `ToTempTable`. | PostgreSQL |
| `WithData` | `false` рендерит `WITH NO DATA` (таблица создаётся пустой). | PostgreSQL |

Опция, которую провайдер не умеет выразить, отклоняется `NotSupportedException` при построении SQL и
никогда не игнорируется молча.

Чтобы пересоздать постоянную таблицу с нуля, задайте `DropExisting` вместо ручного удаления:

```csharp
session.From<IOrder>().Select(x => new { x.Id, x.Total })
    .ToTable("order_archive", o => o.DropExisting());
```

Выполняются `DROP TABLE IF EXISTS order_archive`, а затем создание, поэтому таблица всегда отражает
текущий запрос. Допустимо только для постоянного `ToTable` (временная таблица живёт в сессии) и
несовместимо с `IfNotExists`; противоречивое или неподдерживаемое провайдером сочетание отклоняется
до удаления, поэтому цель никогда не остаётся отсутствующей.

## Размещение и маршрутизация

Имя цели — литеральное, поэтому материализация маршрутизируется по сущностям, которые читает её
**исходный запрос**, а не по типу проецируемой строки: `ToTable`/`ToTempTable` на маршрутизированной
сущности создаёт таблицу на хосте её топологии, а на запросе с областью бакета — на шарде этого
бакета, в той же области маршрутизации, что и запрос. При `DropExisting` `DROP` следует за
созданием на тот же хост, так что материализация никогда не удаляет таблицу на одном сервере и не
создаёт её на другом. Чтение ленивой `AsTempTable` — это один батч (drop, create, read) и подчиняется
тому же правилу, см. [«Один батч — одна топология»](34-routing-data-to-topologies.md).

## Поддержка провайдерами

| Провайдер | `CREATE TABLE ... AS SELECT` |
|---|---|
| PostgreSQL | да — `CREATE [TEMPORARY] TABLE ... AS SELECT` (`TEMPORARY`/`TEMP`, список колонок, `ON COMMIT`, `WITH [NO] DATA`) |
| SQLite | да — `CREATE [TEMPORARY] TABLE ... AS SELECT` (`TEMP`/`TEMPORARY`; без списка колонок, `ON COMMIT` и `WITH NO DATA`) |
| libSQL | нет |
| MySQL / MariaDB | да — `CREATE [TEMPORARY] TABLE ... AS SELECT` (`TEMPORARY`, список колонок) |
| SQL Server | `ToTable` да — `SELECT ... INTO <table>`; `ToTempTable` нет (таблица уровня сессии — это `ToTable("#name")`; без `IF NOT EXISTS`, без списка колонок) |
| ClickHouse | `ToTable` да — `CREATE TABLE ... ENGINE = MergeTree ORDER BY tuple() AS SELECT`; `ToTempTable` нет (временная таблица требует явных колонок и не допускает `AS SELECT`) |
| In-memory | нет (контекст только для чтения) |

На провайдере без запрошенной формы и на in-memory-контексте терминал бросает `NotSupportedException`. Ленивая форма `AsTempTable` следует за `ToTempTable` (временная колонка): поддерживается ровно там же, где `ToTempTable`.

## Примечания и ограничения

* Терминал возвращает `void` (не счётчик строк): `CREATE TABLE AS SELECT` не даёт осмысленного affected-rows.
* На SQL Server таблица уровня сессии создаётся именем с префиксом `#` и через `ToTable` (в T-SQL нет `CREATE TEMPORARY TABLE ... AS SELECT`); чтение — `From("#name")`:
  ```csharp
  session.From<IOrder>().Select(x => new { x.Id, x.Total }).ToTable("#recent_orders");
  var rows = session.From("#recent_orders").Select(t => t.GetInt32("id")).ToList();
  ```
* ClickHouse материализует в `MergeTree` с пустым ключом сортировки (`ENGINE = MergeTree ORDER BY tuple()`, движок обязателен); произвольный движок/сортировка в этот API не входят.
* Поддерживается только чтение через сырой `From("t")`; маппинг созданной таблицы на сущность — вне области.
* Удаление таблицы, которая не пересоздаётся (`DROP TABLE`), и индексы на ней в этот API не входят;
  используйте `ExecuteNonQuery` соединения (см. [Сырой SQL](14-raw-sql.md)). Для частого случая
  «материализовать заново» используйте `CreateTableOptions.DropExisting` выше.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DSC-001`](../features/index.md#dsc-001) | Материализация запроса в таблицу (`ToTable`) |
| [`DSC-002`](../features/index.md#dsc-002) | Материализация во временную таблицу (`ToTempTable`) |
| [`DSC-003`](../features/index.md#dsc-003) | Таблица сеанса SQL Server (`ToTable("#name")`) |
| [`DSC-004`](../features/index.md#dsc-004) | Временное представление в группе бакетов (`CreateView`) |

## См. также

- [Обобщённые табличные выражения](10-cte.md)
- [Изменение данных (INSERT)](17-insert-statement.md)
- [Выполнение утверждений одним батчем](25-sql-batch.md)
- [Транзакции](23-transactions.md)
- [Обзор провайдеров](../connecting-providers/overview.md)

## Временные представления в SQLite и PostgreSQL

Используйте `await query.ToTempView("message")`, чтобы создать именованное временное представление из запроса NextORM. В отличие от `ToTempTableAsync`, эта операция не копирует строки. Если временная таблица ключей уже существует, соедините её с постоянной таблицей, явно указав схемы, и выберите столбцы представления:

```csharp
// SQLite: "main" — схема постоянной таблицы, "temp" — таблицы ключей.
// PostgreSQL: в этом примере используйте "public" и "pg_temp" соответственно.
var source = db.From<Message>().WithSchema("main");
var keys = db.From<SelectedKey>().WithSchema("temp");
var selected = db.From(source.ToCommand())
    .Join(keys.ToCommand(), (message, key) => message.SessionId == key.Id)
    .Select(row => row.Item1);
await selected.ToTempView("message");
```

Читайте представление в той же открытой сессии. Если `Message` сопоставлен с `message` без явной схемы, `db.From<Message>()` обращается к представлению в этой сессии (в PostgreSQL — при стандартном `search_path`). Запрос с явно указанной схемой, такой как `source`, по-прежнему читает постоянную таблицу, а другим сессиям представление недоступно. После изменения ключей повторное чтение возвращает новый набор строк без пересоздания представления.

Передавайте имя представления без схемы и кавычек: NextORM экранирует его как один идентификатор. Запрос не должен содержать связанных параметров, в том числе захваченных значений, которые преобразуются в параметры. NextORM выдаёт ошибку до отправки DDL. Вместо передачи ключей параметрами используйте соединение с временной таблицей ключей.

### Создайте и прочитайте представление в одном батче

Используйте `AsTempView()`, если хотите прочитать представление в том же батче, который его создаёт. Имя задавать не нужно. Передайте источник в `From` на том же контексте и выберите спроецированные столбцы по имени:

```csharp
var view = db.From<Message>()
    .Select(row => new { id = row.Id })
    .AsTempView();

var rows = db.From(view).Select(t => t.GetInt32("id"));
var ids = rows.ToList();
```

Вызовы `AsTempView()` и `From` не выполняют SQL. При выполнении читающего запроса NextORM создаёт, читает и удаляет представление в одном батче на одной серверной сессии. Представление не копирует строки и не допускает связанных параметров в определении. Вызовите `rows.ToBatchSql()`, чтобы посмотреть SQL батча без выполнения. Если определение зависит от временной таблицы, создайте её в том же батче или убедитесь, что она уже существует в этой серверной сессии.
