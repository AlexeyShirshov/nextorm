# Выполнение утверждений одним батчем

> Физический SQL-батч передаёт несколько операторов одним вызовом драйвера в рамках одной серверной сессии. Число сетевых обменов зависит от провайдера. Для односессионного батча используйте [`BatchExtensions.CreateBatchBuilder`](xref:NextORM.Core.BatchExtensions). С `AcrossBuckets(variants)` одна декларация выполняется как один физический батч на каждую группу соединения.

**Предварительно:** [Материализация запроса в таблицу](20-create-table-as.md) · [Транзакции](23-transactions.md) · [Обзор провайдеров](../connecting-providers/overview.md)

## Зачем нужен батч

Отправка каждого SQL-оператора отдельной командой требует отдельного обращения к базе данных. При пулере уровня соединения, например PgBouncer в режиме `transaction`, следующий запрос может попасть и на другой backend. Если один SQL-оператор подготавливает данные для другого или следующий запрос должен увидеть мутацию, отдельные команды могут нарушить эту зависимость.

В режиме транзакций PgBouncer открытое клиентское соединение не закрепляет серверную сессию. Явная транзакция закрепляет её от `BEGIN` до `COMMIT`. Если все операторы помещаются в один батч PostgreSQL, можно использовать неявную транзакцию батча: последующие операторы увидят эффекты предыдущих в той же сессии.

Выбирайте форму батча по ожидаемому результату:

| Задача | Используйте |
|---|---|
| Создать временную таблицу и прочитать её за один вызов | `CreateBatchBuilder()` с `CreateTempTable(...)` и `Query(...)` |
| Повторно читать декларативный источник временной таблицы из разных вызовов терминалов | `AsTempTable()` и чтение через `From(...)`; каждое чтение создаёт таблицу заново |
| Выполнить упорядоченные шаги материализации, DML или сырого SQL перед одним запросом | `CreateBatchBuilder()` с `Query(...)` в последнем шаге |
| Вернуть несколько наборов результатов | `AddQuery<TResult>(...)` и `Execute()` |

Материализация и немедленное чтение — частый, но не единственный случай. `ToTempTable("recent_orders")` создаёт таблицу, поэтому её можно прочитать обратно через `From("recent_orders")`:

```csharp
session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTable("recent_orders");

var orders = session.From("recent_orders")
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

Это **две команды**, которые пулер уровня соединения как раз может развести по разным backend'ам, и чтение упадёт с `relation "…" does not exist`. Материализация и читающий запрос собираются в один батч:

```csharp
var orders = session.CreateBatchBuilder()
    .CreateTempTable("recent_orders", session.From<IOrder>()
        .Where(x => x.Total > minTotal)
        .Select(x => new { x.Id, x.Total }))
    .Query(session.From("recent_orders")
        .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") }))
    .ToList();
```

Рендерится одним батчем:

```sql
-- PostgreSQL
create temporary table recent_orders as select id, total
 from orders
 where (total > @b0_minTotal);
select id, total
 from recent_orders
```

`Query<TResult>` возвращает терминал `BatchQuery<TResult>`:

| Член | Действие |
|---|---|
| `ToList()` | Выполняет батч и возвращает строки результата. |
| `ToListAsync(cancellationToken = default)` | Асинхронный двойник `ToList`. |
| `ToAsyncEnumerable(cancellationToken = default)` | Стримит строки результата; reader остаётся открытым на весь батч, поэтому батч выполняется при старте перечисления и держит соединение до его завершения. |
| `ToSql()` | Рендерит батч (SQL-операторы, соединённые через `;`) без выполнения. |

## Ленивые временные таблицы

Ленивая временная таблица из [`AsTempTable`](20-create-table-as.md#ленивые-временные-таблицы-astemptable) декларативно задаёт такой батч. Построение источника ничего не выполняет; чтение через `From(...)` объединяет материализацию и чтение в один батч. Это удобно, если одна и та же материализация читается несколько раз или разными вызовами терминалов: перед каждым чтением таблица создаётся заново, поэтому пулер не сможет направить чтение на backend, где её нет.

```csharp
var source = session.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .AsTempTable();   // ничего не выполнено

var orders = session.From(source)   // DROP + CREATE TEMP + чтение, один батч
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

Каждое чтение добавляет в начало `DROP TABLE IF EXISTS`, поэтому батч самодостаточен и повторяем:

```sql
-- PostgreSQL
drop table if exists __nextorm_temp_xxxxxxxx;
create temporary table __nextorm_temp_xxxxxxxx as select id, total
 from orders
 where (total > @b0_minTotal);
select id, total
 from __nextorm_temp_xxxxxxxx
```

`ToBatchSql()` формирует SQL батча без выполнения. Терминалы `ToList`, `First`, `Count` и `Any` выполняют батч. Если один ленивый источник читает другой, NextORM материализует таблицы в порядке зависимостей. Запрос к ленивому источнику формируется при каждом выполнении вне обычного кэша планов запросов, поэтому NextORM привязывает текущие захваченные значения.

`AsTempTable` доступен ровно там, где `CreateTempTable` — PostgreSQL, SQLite, MySQL и MariaDB; SQL Server (используйте `CreateTable` с именем с префиксом `#`), ClickHouse и in-memory-контекст отклоняют его при рендере запроса.

## Сборка батча напрямую

`session.CreateBatchBuilder()` возвращает `BatchBuilder` для нескольких SQL-операторов, DML- или сырого SQL-шага с побочным эффектом либо явного порядка.

На схеме показаны прямой запуск, повторное выполнение после `Prepare()` и предпросмотр SQL. При каждом запуске Nextorm отправляет весь батч за один вызов драйвера, а `ToSql()` ничего не отправляет в базу.

[![Терминальный метод формирует SQL; Prepare строит план для повторного использования. В обоих случаях при выполнении драйвер получает один DbBatch или DbCommand, после чего Nextorm читает результаты. Несколько наборов результатов буферизуются; один набор можно читать и потоком. ToSql только формирует SQL.](../assets/diagrams/nextorm-batch-execution.svg)](../assets/diagrams/nextorm-batch-execution.svg)

Материализация + чтение:

```csharp
var rows = session.CreateBatchBuilder()
    .CreateTempTable("recent_orders", session.From<IOrder>().Where(x => x.Total > minTotal).Select(x => new { x.Id, x.Total }))
    .CreateTempTable("recent_ids", session.From("recent_orders").Select(t => new { Id = t.GetInt32("id") }))
    .Query(session.From("recent_ids").Select(t => new { Id = t.GetInt32("id") }))
    .ToList();
```

```sql
-- PostgreSQL
create temporary table recent_orders as select id, total
 from orders
 where (total > @b0_minTotal);
create temporary table recent_ids as select id
 from recent_orders;
select id
 from recent_ids
```

Замена постоянной таблицы — `CreateTable` с `DropExisting` сначала удаляет её, поэтому шаг можно выполнять повторно, а не падать на втором прогоне:

```csharp
var rows = session.CreateBatchBuilder()
    .CreateTable("order_archive", session.From<IOrder>().Select(x => new { x.Id, x.Total }),
        o => o.DropExisting())
    .Query(session.From("order_archive").Select(t => new { Id = t.GetInt32("id") }))
    .ToList();
```

```sql
-- PostgreSQL
drop table if exists order_archive;
create table order_archive as select id, total
 from orders;
select id
 from order_archive
```

`DropExisting` допустим только для постоянного `CreateTable` (у `CreateTempTable` таблица живёт в сессии, и опция отклоняется) и несовместим с `IfNotExists`.

Мутация + чтение — запрос видит обновление на той же сессии:

```csharp
var updated = session.CreateBatchBuilder()
    .Update(session.CreateUpdateBuilder<IOrder>().Set(x => x.Status, "shipped").Where(x => x.Id == id))
    .Query(session.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
    .ToList();
```

```sql
-- PostgreSQL
update orders set status = @p0 where (id = @b0_id);
select id, status
 from orders
 where (id = @b1_id)
```

Upsert + чтение — шаг типизированного upsert записывает строки, а завершающий запрос читает их итоговое состояние на той же сессии. `Merge(merge)` принимает тот же `MergeBuilder`, что и отдельный upsert (см. [Слияние данных](21-merge-statement.md)); собственный терминал `Merge()` билдера не вызывается — оператор выполняет батч. Маппинговый вариант, с которым создан билдер, сохраняется (вариант бакета пишет в таблицу этого бакета), а значения источника привязываются параметрами и никогда не подставляются в текст SQL:

```csharp
var rows = session.CreateBatchBuilder()
    .Merge(session.CreateMergeBuilder<IOrder>()
        .Using(new Order { Id = id, Status = "shipped" })
        .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert())
    .Query(session.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
    .ToList();
```

```sql
-- PostgreSQL
insert into orders (id, status) values (@p0, @p1) on conflict (id) do update set status = excluded.status;
select id, status
 from orders
 where (id = @b0_id)
```

На PostgreSQL батч отправляется одним нативным `NpgsqlBatch` одним обменом на одной backend-сессии, поэтому поздние шаги видят записи ранних; при отсутствии открытой явной транзакции неявная транзакция батча откатывает весь физический батч при ошибке шага — транзакция, которой управляет вызывающий код, не требуется.

* `CreateTempTable(name, source, options?)` и `CreateTable(name, source, options?)` добавляют материализации, по порядку, сколько угодно. Опции можно передать как `CreateTableOptions` или как callback `CreateTableOptionsBuilder` (`o => o.DropExisting()`); постоянный `CreateTable` с `DropExisting` добавляет перед шагом `DROP TABLE IF EXISTS`, и шаг заменяет существующую таблицу.
* `Insert(insert)`, `Update(update)`, `Delete(delete)`, `Truncate(truncate)` и `Merge(merge)` добавляют DML-оператор с побочным эффектом; таких шагов можно добавить сколько угодно, в нужном порядке. Они принимают те же билдеры, что и `session.CreateInsertBuilder<T>()`, `session.CreateUpdateBuilder<T>()`, `session.CreateDeleteBuilder<T>()`, `session.CreateTruncateBuilder<T>()` и `session.CreateMergeBuilder<T>()`; терминал билдера (`Insert()`, `Update()`, …, `Merge()`) не вызывается — оператор выполняет батч. `Merge(merge)` — это не-возвращающий шаг upsert выше: слияние, возвращающее строки (`Returning(...)`), попадает в батч по-прежнему только через форму захвата ниже.
* `OutputIntoTableVariable(mutation, "@t", definitions)` добавляет **шаг захвата**: одна инструкция, которая объявляет табличную переменную и пишет в неё возвращённые строки мутации (`DECLARE @t TABLE (...); <DML> OUTPUT ... INTO @t (...)`). В отличие от fluent `Returning(...).OutputIntoTableVariable(...)` на самой мутации, эта форма не добавляет автоматического чтения и не создаёт собственного набора результатов: захваченные строки читают запросы самого батча через `FromOutput<TResult>`/`FromOutputTable`, поэтому их можно отфильтровать, соединить или агрегировать до того, как батч их вернёт. Только SQL Server; неизвестное имя или имя, захваченное в батче дважды, отклоняется при сборке батча.
* `Raw(sql)` добавляет SQL-шаг без изменения текста и привязки параметров. `Raw(sql, parameters)` привязывает входные параметры по имени. Обе формы можно вызвать после `AddQuery(...)`, но не после терминального `Query(...)`. См. [Сырые шаги](#сырые-шаги).
* `Query<TResult>(query)` добавляет единственный результат-несущий запрос и возвращает терминал; он должен быть последним. Второй `Query` или любой SQL-оператор после `Query` бросают `InvalidOperationException`. Чтобы пронести несколько наборов результатов, используйте `AddQuery<TResult>` и `Execute`/`ExecuteAsync` (см. [Несколько наборов результатов](#несколько-наборов-результатов)).
* Каждый SQL-оператор должен быть построен на контексте самого батча; оператор, привязанный к другому `IDataSession`, отклоняется с `ArgumentException`.

Примеры, в которых соединение определяет изменяемые строки, см. в разделе
[Захват строк UPDATE или DELETE с JOIN](#захват-строк-update-или-delete-с-join).

Чтобы настроить вставку или итоговый запрос прямо в батче, передайте лямбду. `Insert<TEntity>`
передаёт в лямбду типизированный билдер вставки, а `Query` — контекст батча. C# выводит тип
результата запроса, даже если проекция анонимная. Лямбды вызываются при добавлении шагов:
верните настроенный билдер или запрос, не выполняя его. Используйте сопоставление и данные
клиентов из [быстрого старта на SQLite](../getting-started/02-quickstart.md) и запустите батч
на пустой таблице `customers`:

```csharp
var rows = session.CreateBatchBuilder()
    .Insert<ICustomer>(insert => insert
        .Values(customers, customer => new { customer.Id, customer.Name }))
    .Query(db => db.From<ICustomer>()
        .OrderBy(customer => customer.Id)
        .Select(customer => new { customer.Id, customer.Name }))
    .ToList();
```

Параметры нумеруются по всему батчу, а захваченная переменная, используемая более чем одним SQL-оператором, получает отдельный префикс для каждого оператора (`b0_`, `b1_`, …), поэтому имена placeholders не конфликтуют — в том числе в форме с операторами, соединёнными через `;`. Захваченная переменная, использованная в одном операторе дважды, даёт одну запись параметра.

Шаг захвата вместе с составным запросом — батчевый способ превратить `OUTPUT` мутации в запрос за то же обращение к базе данных (только SQL Server — см. [Захват в рамках батча](17-insert-statement.md#захват-в-рамках-батча-batchbuilderoutputintotablevariable)):

```csharp
public sealed class CapturedOrder
{
    public long Id { get; set; }
    public string? Status { get; set; }
}

var batch = session.CreateBatchBuilder();
batch.OutputIntoTableVariable(
    session.CreateUpdateBuilder<IOrder>()
        .Set(x => x.Status, "shipped")
        .Where(x => x.Id == id)
        .Returning(x => new CapturedOrder { Id = x.Id, Status = x.Status }),
    "@t",
    "id bigint, status nvarchar(50)");

var shipped = batch
    .Query(batch.FromOutput<CapturedOrder>("@t")
        .OrderBy(r => r.Id)
        .Select(r => new CapturedOrder { Id = r.Id, Status = r.Status }))
    .ToList();
```

```sql
-- SQL Server
declare @t table (id bigint, status nvarchar(50)); update orders set status = @p0 output inserted.id, inserted.status into @t (id, status) where (id = @b0_id); select id, status
 from @t as [t1]
 order by t1.id
```

Захват не добавляет автоматического чтения и не создаёт набора результатов: объявление едет вместе с мутацией, а составной запрос — обычный шаг-запрос батча, поэтому вся операция по-прежнему требует одного обращения к базе данных.

По умолчанию `ToSql()` отделяет операторы через `; `. Включите `DataSessionBuilder.UseMultilineBatchSql()`, чтобы добавить перевод строки между операторами, как в примерах. Настройка не меняет форматирование внутри оператора. Чтобы создать пустую типизированную временную таблицу на SQL Server, используйте [`CreateTempTable<T>`](#прочитать-результат-процедуры-через-типизированную-временную-таблицу). Для материализации запроса используйте `CreateTable` с именем, начинающимся с `#`. NextORM сформирует `SELECT … INTO`:

```sql
-- SQL Server
select id, total into #recent_orders
 from orders
 where (total > @b0_minTotal);
select id, total
 from #recent_orders
```

## Прочитать существующую таблицу после `OUTPUT INTO`

В SQL Server передайте запись `OutputInto(tableName)` в батч через `batch.OutputInto(...)`.
Добавьте обычный запрос к той же таблице через тот же контекст:

```csharp
const string target = "capture_log";
var batch = session.CreateBatchBuilder();
batch.OutputInto(session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, id).Returning(x => new { x.Id }).OutputInto(target));
var rows = batch.Query(session.From(target)
    .Where(row => row.GetInt32("id") >= minimumId)
    .Select(row => row.GetInt32("id"))).ToList();
```

Эквивалентный SQL-батч использует параметры `@id` и `@minimumId` для двух значений.
В этом примере `ISimpleEntity` сопоставлен с таблицей `simple_entity`:

```sql
insert into simple_entity (id)
output inserted.id into capture_log (id)
values (@id);

select id
from capture_log
where id >= @minimumId;
```

Создайте целевую таблицу заранее со столбцами, соответствующими проекции, и соблюдайте ограничения
SQL Server для `OUTPUT INTO`. Запись и запрос отправляются вместе. Запрос читает все видимые строки,
подходящие под фильтр, включая уже существовавшие в таблице. Он не различает строки по захвату.
`FromOutput<TResult>` по-прежнему читает только табличную переменную, зарегистрированную в этом батче.
Проверка настроенных фильтров вставки следует общим правилам батча и может выполнять отдельную
предварительную команду.

## Используйте типизированную табличную переменную SQL Server

В обычном батче SQL Server вызовите `DeclareTableVariable<T>`, чтобы объявить
пустую табличную переменную (`DECLARE @name TABLE`). NextORM определяет её столбцы по
сопоставленным свойствам `T`. Чтобы переопределить объявление столбца без изменения
маппинга сущности, используйте `schema.Property(...)` с `HasName`, `IsNullable`,
`HasLength` или `DecimalPrecision`. Используйте возвращённый дескриптор только в
объявившем его батче. Добавляйте объявления и записи до первого `Query` или `AddQuery`.

В примере `session` — сессия SQL Server, а `dbo.MyProc` принимает входной параметр
`@p` типа `int` и возвращает одну строку с двумя столбцами `int`: `@p` и `@p + 10`
в таком порядке. Чтобы объединить результат процедуры со значениями и строками
из запроса, добавьте три вставки в один батч:

```csharp
var batch = session.CreateBatchBuilder();
var variable = batch.DeclareTableVariable<BatchRow>("r");
var insert = batch.InsertInto(variable, x => new { x.Id, x.Value });
insert.FromProcedure("dbo.MyProc",
    new ProcedureParameter("p", 42, DbType: System.Data.DbType.Int32));
insert.FromValues(new BatchRow { Id = 1, Value = 10 });
insert.FromSelect(batch.From(variable).Where(x => x.Id == 1)
    .Select(x => new { Id = x.Id + 1, x.Value }));

var query = batch.From(variable).OrderBy(x => x.Id).Select(x => x.Id);
var ids = batch.Query(query).ToList(); // 1, 2, 42

public sealed class BatchRow
{
    public int Id { get; set; }
    public int Value { get; set; }
}
```

В эквивалентном SQL-батче `@input` — связанный параметр со значением `42`.
Для наглядности остальные значения показаны как литералы:

```sql
declare @r table (id int not null, [value] int not null);

insert into @r (id, [value])
exec dbo.MyProc @p = @input;

insert into @r (id, [value])
values (1, 10);

insert into @r (id, [value])
select id + 1, [value]
from @r
where id = 1;

select id from @r order by id;
```

`FromProcedure` формирует `INSERT … EXEC` и привязывает переданные скалярные
входные параметры. Процедура должна вернуть один набор результатов со столбцами,
совместимыми с выбранными в `InsertInto` столбцами в том же порядке. SQL Server
сопоставляет их по позиции, поэтому имена могут различаться. Вложенный
`INSERT … EXEC` в SQL Server недопустим. `FromValues` вставляет одну строку,
а `FromSelect` сопоставляет проекцию запроса с целевыми столбцами по позиции.
Чтобы обновить или удалить строки по условию, передайте дескриптор в
`batch.Update(...)` или `batch.Delete(...)`.

`batch.From(variable)` также можно использовать в `Join`. Чтобы получить несколько
наборов результатов, замените строку с `batch.Query(query).ToList()` на
`AddQuery` и `Execute`:

```csharp
var other = batch.DeclareTableVariable<BatchRow>("s");
batch.InsertInto(other, x => new { x.Id, x.Value })
    .FromValues(new BatchRow { Id = 42, Value = 20 });

batch.AddQuery(query);
batch.AddQuery(batch.From(variable)
    .Join(batch.From(other), (left, right) => left.Id == right.Id)
    .Select(x => x.Item1.Value + x.Item2.Value));

var result = batch.Execute();
var ids = result.Read<int>();     // 1, 2, 42
var totals = result.Read<int>();  // 72
```

В SQL-батче замените последний `SELECT` следующими инструкциями. Первый
`SELECT` вернёт `1, 2, 42`, второй — `72`:

```sql
declare @s table (id int not null, [value] int not null);
insert into @s (id, [value]) values (42, 20);

select id from @r order by id;

select r.[value] + s.[value]
from @r as r
inner join @s as s on r.id = s.id;
```

## Прочитать результат процедуры через типизированную временную таблицу

Если запросу или процедуре SQL Server нужна локальная временная таблица (`#r`),
вызовите `CreateTempTable<T>` с именем таблицы. Эта перегрузка создаёт пустую
таблицу по сопоставленным свойствам `T`. Колбэк настройки схемы меняет
SQL-определение столбца только для этой таблицы.

Если `dbo.MyProc` принимает `@p int` и возвращает набор со столбцами,
совместимыми с `int` и `decimal` в таком порядке, вставьте строки и прочитайте
их идентификаторы в одном батче:

```csharp
var batch = session.CreateBatchBuilder();
var table = batch.CreateTempTable<ProcRow>("#r", schema =>
    schema.Property(x => x.Total).DecimalPrecision(18, 2));
batch.InsertInto(table, x => new { x.Id, x.Total })
    .FromProcedure("dbo.MyProc",
        new ProcedureParameter("p", 42, DbType: System.Data.DbType.Int32));
var rows = batch.Query(batch.From(table).Select(x => new { x.Id })).ToList();

public sealed class ProcRow
{
    public int Id { get; set; }
    public decimal Total { get; set; }
}
```

SQL-батч проверяет, что имя свободно, а затем выполняет эквивалент следующих
инструкций:

```sql
create table #r (id int not null, total decimal(18,2) not null);
insert into #r (id, total) exec dbo.MyProc @p = @input;
select id from #r;
```

`@input` обозначает связанное значение `42`. Используйте дескриптор только в
создавшем таблицу батче. SQL Server удаляет таблицу при выходе из области
видимости батча. Если в сессии уже есть локальная временная таблица с таким
именем, выполнение завершится ошибкой и не заменит её.

## Сырые шаги

Обе перегрузки `Raw` можно вызвать до, между или после вызовов `AddQuery(...)`, с `AcrossBuckets(...)` или без него. Например, в цепочке `AddQuery → Raw → AddQuery → Execute` батч выполняет шаги в порядке объявления. `Query(...)` завершает декларацию, поэтому вызов `Raw` после него приводит к `InvalidOperationException`. В батче должен быть хотя бы один запрос, возвращающий результат.

Используйте `Raw` для SQL, который не возвращает набор результатов. `Raw(sql)` отправляет текст как есть в сессии батча, не привязывает параметры и не проверяет похожие на плейсхолдеры токены. Передавайте только доверенный SQL. [Политика сырого SQL](14-raw-sql.md) распространяется и на шаги батча.

Перегрузка `Raw(sql, parameters)` привязывает входные значения по имени. С `AcrossBuckets(...)` NextORM присваивает параметрам и их плейсхолдерам отдельные имена для каждого варианта, используя одни и те же входные значения. Записывайте именованные плейсхолдеры в форме, которую принимает провайдер, и передавайте каждое значение отдельно как `ProcedureParameter`. SQL Server и PostgreSQL отбрасывают один ведущий символ префикса и сравнивают имена без учёта регистра: `p`, `@p` и `@P` эквивалентны. В SQLite `@p`, `$p` и `@P` различаются. Указывайте имя в той же форме, что и плейсхолдер в SQL: имя без префикса может совпасть с любой префиксной формой:

```csharp
.Raw("insert into #r (id) exec dbo.my_proc @p", [new ProcedureParameter("p", 2)])
```

Для `DbType`, `Size` и `TypeName` действуют правила `ExecuteRaw` конкретного провайдера. Используйте только именованные входные параметры: позиционные плейсхолдеры (`$1`, `?`), `SqlFunctions.Parameter` и другие направления параметров в `Raw` не поддерживаются.

После переименования для вариантов эффективное имя привязки `Raw` должно быть уникальным внутри физического батча. NextORM отклоняет конфликт в одном списке параметров, между шагами или со сгенерированной типизированной привязкой до отправки SQL. В SQLite типизированная привязка `$b{i}_…` конфликтует с одноимённой привязкой `Raw` с префиксом `$` или без префикса, но не с `@b{i}_…`. Один плейсхолдер можно использовать несколько раз с одной привязкой, а одно имя — в разных физических батчах. Батч с шагом `Raw` не использует и не сохраняет кэшируемый исполняемый объект; значения параметров `Raw` не входят в ключ кэша.

В батче без `AcrossBuckets(...)` метод `ToSql()` включает шаги `Raw` в порядке объявления. Для `INSERT … EXEC` с привязкой параметров см. [Прочитать результат процедуры через типизированную временную таблицу](#прочитать-результат-процедуры-через-типизированную-временную-таблицу).

## Несколько наборов результатов

Батч может нести **больше одного** результат-несущего запроса. Добавляйте каждый через `AddQuery<TResult>` вместо терминала `Query<TResult>` для единственного результата, затем выполните весь батч один раз через `Execute()`/`ExecuteAsync(...)` и прочитайте наборы в порядке добавления:

```csharp
record OrderTotal(int Id, decimal Total);
record OrderLine(int Id, string Status);

var result = session.CreateBatchBuilder()
    .AddQuery(session.From<IOrder>().Where(x => x.Status == "open")
        .Select(x => new OrderTotal(x.Id, x.Total)))
    .AddQuery(session.From<IOrder>().Where(x => x.Status == "shipped")
        .Select(x => new OrderLine(x.Id, x.Status)))
    .Execute();

foreach (var set in result)
{
    if (set.Index == 0)
    {
        IReadOnlyList<OrderTotal> open = set.Read<OrderTotal>();
    }
    else
    {
        IReadOnlyList<OrderLine> shipped = set.Read<OrderLine>();
    }
}
```

На PostgreSQL оба запроса отправляются вместе в рамках одной серверной сессии:

```sql
-- PostgreSQL
select id, total
 from orders
 where (status = @b0_status);
select id, status
 from orders
 where (status = @b1_status)
```

`AddQuery` возвращает билдер: можно связать несколько вызовов в цепочку и вставить между ними шаги `Raw`. В батче без `AcrossBuckets(...)` добавляйте шаги типизированной материализации и DML до первого `AddQuery`: если добавить их позже, возникнет `InvalidOperationException`. `AddQuery` и терминальный `Query` взаимно исключают друг друга. Для `Execute()` и `ExecuteAsync()` нужен хотя бы один запрос, возвращающий результат.

### Чтение наборов результатов

`Execute()` возвращает [`BatchResult`](xref:NextORM.Core.BatchResult). Перечислите его через `foreach (var set in result)` или `await foreach (var set in result)`, чтобы получить курсор [`ResultSet`](xref:NextORM.Core.ResultSet) для каждого запроса, в порядке добавления. Каждый курсор предоставляет `Index`, `FieldCount` и `ColumnNames` и читает **свой** набор через `Read<T>()` или `ReadAsync<T>(ct)`.

Также наборы можно читать по позиции через `BatchResult.Read<TResult>()`:

| Член | Действие |
|---|---|
| `ResultSetCount` | Число наборов результатов, которые произвёл батч. |
| `RecordsAffected` | Итог драйвера по числу затронутых строк для всего батча, либо `-1`, когда у батча нет метаданных о затронутых строках. |
| `Read<TResult>()` | Возвращает следующий набор позиционно, в порядке добавления запросов; каждый набор читается один раз. |

`Read<TResult>()` типизирован: запрошенный тип должен совпадать с типом проекции следующего запроса. При несовпадении бросается `InvalidOperationException` **без расхода набора**; чтение после последнего набора вызывает то же исключение.

Выберите перечисление или чтение по позиции: смешивание приводит к `InvalidOperationException`. `BatchResult` буферизует все наборы до возврата `Execute()`. Он не владеет объектом чтения или соединением и не требует освобождения. Курсоры наборов следуют тем же правилам одноразового обхода, что и [курсоры `ProcedureResult`](14-raw-sql.md#несколько-наборов-результатов).

### Как интерпретировать `RecordsAffected`

Для одного физического батча `RecordsAffected` — итог драйвера без разбивки по операторам. При буферизованном выполнении `AcrossBuckets(...)` на нескольких соединениях NextORM суммирует итоги групп и возвращает `-1`, если хотя бы один итог неизвестен или сумма превышает `Int32.MaxValue`. При `AsAsyncEnumerable()` результат каждого варианта содержит итог всей группы соединения, а не отдельного варианта.

Батч выполняется целиком до возврата `Execute()` или `ExecuteAsync()`, поэтому значение уже зафиксировано. Чтение свойства не обращается к базе и безопасно в любой момент. Как и у [`ProcedureResult`](14-raw-sql.md#затронутые-строки-recordsaffected), `-1` означает неизвестный итог или отсутствие метаданных (например, когда все инструкции — запросы), а `0` — реальный итог DML, не изменившей строк. ClickHouse отклоняет батчи целиком (см. [Поддержка провайдерами](#поддержка-провайдерами)).

Для батча с единственным результатом терминал `Query<TResult>` по-прежнему рендерится без выполнения через `BatchQuery<TResult>.ToSql()`, а многорезультатная форма `AddQuery`/`Execute` рендерит весь батч без выполнения через `BatchBuilder.ToSql()` — оба рендерят тот же текст, что и выполнение, причём `BatchBuilder.ToSql()` требует хотя бы одного результат-несущего шага (иначе бросает `InvalidOperationException`).

## Как подготовить батч для повторного выполнения

Вызовите `Prepare()` после `AddQuery(...)` или на объекте `BatchQuery<TResult>`, который возвращает
`Query(...)`. Для обычного батча NextORM формирует SQL и мапперы строк при подготовке. Исключение —
отложенный CTE с массовой вставкой при настроенных политиках доступа к сущностям: NextORM готовит
форму, а при каждом запуске проверяет доступ и заново формирует батч. При выполнении используется
текущая транзакция контекста, если она открыта. Для батча с `AcrossBuckets(...)` используйте
`AddQuery(...)` и соблюдайте [порядок параметров для вариантов сопоставления](#выполните-одну-декларацию-для-нескольких-вариантов-сопоставления).

Чтобы менять значения между запусками, используйте `SqlFunctions.Parameter<T>(index)` в запросах
результатов. Индексы начинаются с нуля и общие для всего батча:

```csharp
var prepared = session.CreateBatchBuilder()
    .AddQuery(session.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Id))
    .AddQuery(session.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(1))
        .Select(x => x.Total))
    .Prepare();

var results = await prepared.ExecuteAsync([firstOrderId, secondOrderId], ct);
var ids = results.Read<int>();
var totals = results.Read<decimal>();
```

Для батча без области передайте по одному значению на каждую позицию до максимального индекса
включительно. Запросы с одинаковым индексом получат одно и то же значение. Nextorm вычисляет захваченные значения при
вызове `Prepare()`; позиционные параметры доступны только в запросах результатов. Для одного
набора используйте `Query(...).Prepare()` с `ToList`, `ToListAsync` или `ToAsyncEnumerable`.

`Prepare()` переиспользует план в Nextorm без серверной подготовки SQL. Используйте подготовленный
батч в пределах срока жизни его контекста.

## Варианты сопоставления и соединения

Батч, собранный через `CreateBatchBuilder()`, выполняется на одном соединении. У всех
маршрутизируемых шагов должны совпадать топология и вариант сопоставления. Первый маршрутизируемый
шаг выбирает хост, а шаги без правила маршрутизации следуют за ним. При формировании батча NextORM
отклоняет несовпадающие топологии или варианты, даже если варианты привели бы к одному соединению.
См. [«Один батч — одна топология»](34-routing-data-to-topologies.md).

При вызове `ToList()` или `ToArray()` после `AcrossBuckets()` (в том числе в асинхронных версиях)
NextORM группирует бакеты по шарду-владельцу и отправляет подходящие запросы одним батчем, если
они идут через одно соединение с шардом. Вариант сопоставления задаёт таблицу или схему и префикс
имён параметров для каждого бакета.
У каждого бакета свой набор результатов. Если запросы группы нельзя объединить, они выполняются
отдельно. См. [«Выполнение и параллелизм»](35-sharding-and-horizontal-partitioning.md#выполнение-и-параллелизм).

### Выполните одну декларацию для нескольких вариантов сопоставления

Используйте `AcrossBuckets(variants)` на билдере батча, чтобы выполнить одну декларацию для
нескольких вариантов сопоставления. Задайте цепочку один раз обычными шагами `CreateBatchBuilder()`.
Захваченные декларацией значения общие для всех вариантов. При выполнении подготовленного батча
можно передать разные значения параметров для каждого варианта. При выполнении NextORM определяет
область каждого шага для текущего варианта, группирует варианты по соединению и выполняет один
физический батч в одной сессии на группу.
Группы на разных соединениях могут выполняться параллельно; шаги внутри каждого варианта идут в
порядке декларации. `Execute()` (и `ExecuteAsync()`) буферизует плоский `BatchResult` в порядке
вариантов, затем шагов. `AsAsyncEnumerable()` потоково отдаёт по одному `BatchResult` на вариант
в переданном порядке; ошибочная группа поднимает ошибку при перечислении после уже отданных
вариантов. Общей транзакции между соединениями нет. Пустой список вариантов, дубликаты и шаги,
которые в пределах одного варианта маршрутизируются на разные соединения, отклоняются до
выполнения любого SQL. Вариант источника шага не закрепляет шаг за исходным соединением:
`AcrossBuckets(...)` при маршрутизации батча применяет текущий вариант.

Объявляйте типизированные шаги `Insert`, `Update`, `Delete`, `Merge` и `Truncate` без передачи
`MappingVariant` каждому билдеру изменения. Батч задаёт текущий бакет до проверки цели записи.
Без `AcrossBuckets(...)` шардированная запись, для которой не удалось определить бакет, отклоняется
до отправки SQL — как при отдельном выполнении, так и в составе батча.
Без `AcrossBuckets(...)` метод `Execute()` выполняет обычный односессионный батч.

Если у сущности есть ключ шардинга и в контексте включён шардинг, обычный типизированный билдер
по-прежнему требует область при построении запроса без условия равенства по ключу шардинга.
В этом случае передайте вариант в `From<TEntity>(variant)`. Вариант, заданный при построении
запроса, не ограничивает его выполнение с `AcrossBuckets(...)`.

```csharp
var results = context.CreateBatchBuilder()
    .CreateTempTable("work", context.From<SeedRow>(new MappingVariant("3")).Select(row => row))
    .Raw("INSERT INTO audit VALUES ('populated')")
    .Raw("UPDATE work SET Value = Value + 10")
    .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
    .Raw("DROP TABLE IF EXISTS work")
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
var first = results.Read<int>();   // вариант 3
var second = results.Read<int>();  // вариант 5
```

В этом примере `SeedRow` маршрутизируется по варианту (например, в `SeedRow_3`/`SeedRow_5`),
поэтому каждый вариант читает свои исходные строки по одной декларации. Временная таблица
живёт в пределах сессии: при выполнении с областью она сбрасывается перед созданием для
следующего варианта на той же сессии, а имена параметров параметризованных шагов `Raw`
делаются уникальными для каждой копии варианта внутри одного физического батча, поэтому
одноимённые временные объекты и параметры разных вариантов не конфликтуют. `Raw` может стоять
в любом месте последовательности шагов — перед результативными запросами, между ними или
после них — в батчах с областью и без неё. `AcrossBuckets(...)` возвращает копию с областью;
исходный билдер остаётся без области. Вызовите `AcrossBuckets(variants).Prepare()`, чтобы
переиспользовать батч с той же областью. Передавайте значения в порядке индексов
`SqlFunctions.Parameter<T>(index)`, а для каждого индекса — в порядке вариантов. Например,
для вариантов `[3, 5]` и одного параметра с индексом `0` вызов `prepared.Execute(11, 22)`
привяжет `11` для бакета 3 и `22` для бакета 5. Подготовка не отправляет SQL, а каждый запуск
по-прежнему отправляет один физический батч на соединение. `ToSql()` для батча с областью
недоступен. Чтобы выполнить
`OutputIntoTableVariable(...)`, использовать типизированные табличные переменные или создать пустые
типизированные временные таблицы для нескольких вариантов, запускайте отдельный батч без
`AcrossBuckets(...)` для каждого варианта.

Потоковая форма:

```csharp
await foreach (var part in context.CreateBatchBuilder()
                   .AddQuery(context.From<SeedRow>(new MappingVariant("3")).Select(row => row.Value))
                   .AcrossBuckets([new("3"), new("5")])
                   .AsAsyncEnumerable())
{
    var rows = part.Read<int>();   // наборы результатов одного варианта, в переданном порядке
}
```

### Прочитайте отложенное временное представление в батче с областью

Задайте источник отложенного представления один раз через `AsTempView()`. При выполнении с
областью представление каждого варианта создаётся непосредственно перед чтением, которое его
использует, и сбрасывается сразу после, внутри того же физического батча:

```csharp
var view = context.From<Order>(new MappingVariant("3")).Select(order => order).AsTempView();
var results = context.CreateBatchBuilder()
    .AddQuery(context.From(view).Select(row => row.GetInt32("id")))
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
```

Определяющий запрос рендерится в определение представления; не используйте в нём связанные
параметры, а привязывайте значения в читающем запросе. Постоянное представление с тем же именем,
что и сгенерированное отложенное представление, никогда не затрагивается: отложенные
представления используют сгенерированные имена `__nextorm_view_*`.

### Прочитайте отложенную таблицу PostgreSQL в батче с областью

Задайте источник отложенной таблицы один раз, вне батча. При выполнении с областью он
материализуется для каждого варианта (drop, create, read) внутри одного физического батча
на PostgreSQL:

```csharp
var source = context.From<Order>(new MappingVariant("3"))
    .Select(order => new { value = order.Id })
    .AsTempTable();
var results = context.CreateBatchBuilder()
    .AddQuery(context.From(source).Select(row => row.GetInt32("value")))
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
var first = results.Read<int>();
var second = results.Read<int>();
```

Чтобы добавить один уровень проекции, читайте через производный select:

```csharp
var nested = context.From(source).Select(row => new
{
    Value = row.GetInt32("value")
});
var nestedResults = context.CreateBatchBuilder()
    .AddQuery(context.From(nested).Select(row => row.Value))
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
```

Таблица пересоздаётся для каждого варианта перед его чтением и не сбрасывается после.
Используйте один источник отложенной таблицы напрямую или через показанную единственную
производную проекцию.

### Прочитайте обновлённые строки в батче с областью PostgreSQL

На PostgreSQL сначала зарегистрируйте чтение одного верхнего `UPDATE … FROM … RETURNING` CTE.
За ним в том же варианте может идти одно обычное табличное чтение с областью. При
маршрутизированных таблицах `Target`/`Delta` (по одной совпадающей строке на вариант):

```csharp
var variant = new MappingVariant("3");
var update = context.From<Target>(variant)
    .Join(context.From<Delta>(variant), (target, delta) => target.Id == delta.Id)
    .CreateUpdateJoinBuilder()
    .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
    .Returning(row => new { row.Item1.Id, row.Item1.Value });
var results = context.CreateBatchBuilder()
    .AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value))
    .AddQuery(context.From<Target>(variant).Where(row => row.Value < 100)
        .Select(row => row.Value))
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
```

Оба входа наследуют вариант, который выполняется. `From("updated")` читает строки, возвращённые
этим обновлением, а не таблицу с именем `updated`. Читайте наборы результатов в порядке
вариантов, затем шагов. Соединение или другой CTE в качестве последующего чтения отклоняется
до выполнения. Обычный CTE-запрос сам по себе не рассылается по вариантам.

### Чтение рабочей таблицы после CTE обновления PostgreSQL

Чтобы сохранить копию входных строк каждого варианта, задайте в этом порядке создание временной
таблицы, результат CTE обновления, производное чтение рабочей таблицы и её сброс:

```csharp
var variant = new MappingVariant("3");
var update = context.From<Target>(variant)
    .Join(context.From<Delta>(variant), (target, delta) => target.Id == delta.Id)
    .CreateUpdateJoinBuilder()
    .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
    .Returning(row => new { row.Item1.Id, row.Item1.Value });
var results = context.CreateBatchBuilder()
    .CreateTempTable("work", context.From<Target>(variant).Select(row => row))
    .AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value))
    .AddQuery(context.From(context.From("work")
            .Select(t => new WorkValue { SavedValue = t.GetInt32("value") }))
        .Select(row => row.SavedValue))
    .Raw("DROP TABLE IF EXISTS work")
    .AcrossBuckets([new("3"), new("5")])
    .Execute();

// Определите тип производной проекции рядом с сопоставленными типами.
sealed class WorkValue
{
    public int SavedValue { get; set; }
}
```

Производное чтение выбирает из временной таблицы `work`, созданной ранее в той же декларации;
физическое имя указывать не нужно. NextORM изолирует рабочие таблицы вариантов на общей сессии
(таблица сбрасывается и пересоздаётся для каждого варианта), а объявленный сброс удаляет
последнюю копию. Для каждого варианта сначала читайте обновлённое значение, затем сохранённое
входное. Отдельное производное чтение читает ранее заполненную `work`, а не цель CTE.

### Используйте управляемые целочисленные переменные в батче с областью SQL Server

Откройте контекст на SQL Server и убедитесь, что варианты 3 и 5 маршрутизируются на одно
соединение. В этом примере `#audit` уже существует в той сессии с одним целочисленным столбцом:

```csharp
var batch = context.CreateBatchBuilder();
var variables = SqlServerVariantVariables.For(batch);
variables.DeclareInt("value", 303);
variables.DeclareIntTable("rows");
variables.InsertInt("rows", "value");
variables.ReadIntTable("rows");
batch.Raw("INSERT INTO #audit VALUES (@@SPID)");
variables.SetInt("value", 313);
variables.UpdateIntTable("rows", "value");
variables.ReadInt("value");
variables.ReadIntTable("rows");
var results = batch.AcrossBuckets([new("3"), new("5")]).Execute();
```

Для каждого варианта прочитайте исходное значение из таблицы, обновлённый скаляр и обновлённое значение из таблицы: `303`, `313`,
`313`, затем `303`, `313`, `313` — объявленные входные значения одинаковы для всех вариантов.
Оба варианта используют один физический батч и сессию. NextORM присваивает различные внутренние
имена управляемым переменным каждой копии варианта; эти переменные завершаются в конце
физического батча. `Raw` выполняется в той же сессии и не может ссылаться на переменные
по их логическим именам.

## Поддержка провайдерами

| Провайдер | Механизм |
|---|---|
| PostgreSQL | `NpgsqlBatch`; его implicit transaction закрепляет один backend — ровно то, что нужно transaction-mode пулеру. |
| MySQL / MariaDB | Обычный батч использует `MySqlBatch`, если соединение его поддерживает. С `AcrossBuckets(...)` NextORM отправляет одну команду с разделителем `;` на группу соединения. MySqlConnector не гарантирует один сетевой обмен для `MySqlBatch` на MySQL. |
| SQLite | Одна `;`-склеенная команда (нет `DbBatch`). |
| SQL Server | Одна команда с разделителем `;`. Для материализации запроса используйте `CreateTable` с префиксом `#`, для пустой типизированной временной таблицы — `CreateTempTable<T>`. |
| ClickHouse | отклоняет — `NotSupportedException`. |
| In-memory | отклоняет — `NotSupportedException`. |

Возможность — [`ISqlDialect.SupportsBatch`](xref:NextORM.Core.ISqlDialect.SupportsBatch); провайдер без неё (и in-memory-контекст) падает сразу, а не деградирует молча до отдельных команд.

### Захват строк UPDATE или DELETE с JOIN

Используйте захват в SQL Server, когда следующему запросу нужны именно те строки,
которые затронула операция. Например, можно получить идентификаторы и новый
статус обновлённых позиций заказа или составить отчёт о том, какие позиции удалили
и какой статус у них был. После `DELETE` обычный `SELECT` из исходной таблицы
уже не найдёт эти строки. Если нужно только число затронутых строк, захват не нужен.

`JOIN` и `Where` определяют, какие строки изменить. `Returning` задаёт колонки,
которые нужно сохранить. `batch.OutputIntoTableVariable(...)` формирует SQL
`OUTPUT ... INTO` и сохраняет эти значения в табличную переменную. Следующий
запрос в том же батче читает её через `FromOutputTable(...)`. Сам шаг захвата
не возвращает набор результатов. В примерах `batch.Query(...).ToList()`
выполняет батч и возвращает строки последнего запроса.

В обоих примерах `session` — сессия SQL Server с настроенным сопоставлением
для `OrderLine` (`Id` и `OrderId` — `int`, `Status` — `nvarchar(30)`) и
`Order` (`Id` — `int`, `Status` — строка). Первый источник `Join` — таблица,
которую изменяем (`Item1`); второй — присоединённая таблица (`Item2`).

#### Обновить позиции заказа и прочитать новый статус

Присвойте позициям готовых заказов статус `Packed`, пропустив те, у которых
он уже установлен. Затем прочитайте идентификаторы и новый статус изменённых
позиций:

```csharp
var linesToPack = session.From<OrderLine>()
    .Join(session.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Ready" && p.Item1.Status != "Packed");
var update = linesToPack.CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "Packed")
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = session.CreateBatchBuilder();
batch.OutputIntoTableVariable(update, "@changed", "id int, status nvarchar(30)");

var changed = batch.Query(batch.FromOutputTable("@changed")
    .Select(t => new { Id = t["id"].AsInt, Status = t["status"].AsString }))
    .ToList();
```

Если позиция `10` имела статус `Pending` и относится к готовому заказу,
в `changed` попадёт `{ Id = 10, Status = "Packed" }`. Позицию со статусом
`Packed` исключает `Where`. SQL Server берёт значения после обновления из
`inserted`.

#### Удалить позиции заказа и прочитать их прежний статус

Удалите позиции отменённых заказов и прочитайте идентификаторы и статус,
который у них был до удаления:

```csharp
var linesToDelete = session.From<OrderLine>()
    .Join(session.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Cancelled");
var delete = linesToDelete.CreateDeleteJoinBuilder()
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = session.CreateBatchBuilder();
batch.OutputIntoTableVariable(delete, "@removed", "id int, status nvarchar(30)");

var removed = batch.Query(batch.FromOutputTable("@removed")
    .Select(t => new { Id = t["id"].AsInt, Status = t["status"].AsString }))
    .ToList();
```

Если позиция `20` имела статус `Pending` и относится к отменённому заказу,
в `removed` попадёт `{ Id = 20, Status = "Pending" }`, хотя в исходной таблице
этой строки уже нет. SQL Server берёт значения до удаления из `deleted`.

#### Ограничения проекции и соединения

- Укажите SQL-типы и порядок колонок табличной переменной в соответствии с
  `Returning`. В примерах `id int` получает значение `Id`, а
  `status nvarchar(30)` — значение `Status`. При чтении используйте имена из
  объявления переменной.
- Используйте `INNER JOIN` и явно перечисляйте сопоставленные колонки `Item1`.
  `Item2` можно использовать в `Where` и в присваиваниях `UPDATE`, но NextORM
  отклоняет `Returning(p => new { p.Item1.Id, p.Item2.Status })` и
  `Returning(p => p)`. Это ограничение батчевого захвата NextORM:
  [собственный `OUTPUT INTO` SQL Server поддерживает колонки присоединённых таблиц](https://learn.microsoft.com/ru-ru/sql/t-sql/queries/output-clause-transact-sql#from_table_name).
- Если `Set` берёт значение из присоединённой таблицы, обеспечьте не более
  одного совпадения на целевую строку. Иначе SQL Server не гарантирует,
  какое значение выберет.
- Если порядок строк важен, добавьте `OrderBy` в итоговый запрос.

## Ограничения

* Используйте `Query<TResult>` как последний шаг или `AddQuery<TResult>` с `Execute` или `ExecuteAsync`, чтобы чередовать запросы и [сырые шаги](#сырые-шаги). Без `AcrossBuckets(...)` добавляйте шаги типизированной материализации и DML перед запросами с результатом. С `AcrossBuckets(...)` батч выполняет шаги в порядке объявления для каждого варианта.
* `BatchResult` буферизует наборы: каждый можно прочитать один раз и в порядке добавления. `BatchQuery<TResult>.ToAsyncEnumerable()` читает строки одного запроса потоком. Для батча с `AcrossBuckets(...)` метод `AsAsyncEnumerable()` выдаёт по одному буферизованному `BatchResult` в порядке вариантов, когда группа соединения соответствующего варианта завершилась.
* Отдельные шаги `Insert`, `Update`, `Delete` и `Merge` принимают билдеры, которые не возвращают строки. На SQL Server используйте `OutputIntoTableVariable(...)` для захвата строк поддерживаемых мутаций или `OutputInto(...)` для записи в существующую таблицу. Затем прочитайте строки отдельным запросом. Для поддерживаемой формы CTE `UPDATE … RETURNING` на PostgreSQL см. [Прочитайте обновлённые строки в батче с областью PostgreSQL](#прочитайте-обновлённые-строки-в-батче-с-областью-postgresql).
* `ToSql()` показывает текст с SQL-операторами, соединёнными через `;`, без выполнения: на терминале `BatchQuery<TResult>` для единственного результата и на `BatchBuilder` для многорезультатной формы `AddQuery`/`Execute` (`BatchBuilder.ToSql()` рендерит весь батч и требует хотя бы одного результат-несущего шага). На провайдере с `DbBatch` при выполнении SQL-операторы всё равно отправляются отдельными командами одного батча.
* Выполнение батча **не** проходит через интерцепторы запросов: их события несут `DbCommand`, тогда как команда `DbBatch` — это `DbBatchCommand`.
* Позиционные параметры `SqlFunctions.Parameter` доступны только в результативных запросах подготовленного батча `CreateBatchBuilder()`. Захваченные значения можно привязывать в шагах, которые поддерживают параметры. В отложенном временном представлении определение рендерится из его исходного запроса; связанные параметры привязывайте в читающем запросе. `Raw(sql)` параметры не привязывает; параметризованная перегрузка `Raw(sql, parameters)` привязывает свои входные параметры по имени (см. [Сырые шаги](#сырые-шаги)).
* Прямой вызов терминала каждый раз собирает план батча. Чтобы использовать план обычного батча повторно, см. [Как подготовить батч для повторного выполнения](#как-подготовить-батч-для-повторного-выполнения).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCM-004`](../features/index.md#dcm-004) | SQL-пакет читающих запросов (`Batch`) |

## См. также

- [Материализация запроса в таблицу](20-create-table-as.md)
- [Транзакции](23-transactions.md)
- [Обзор провайдеров](../connecting-providers/overview.md)
