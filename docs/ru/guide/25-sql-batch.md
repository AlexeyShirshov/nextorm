# Выполнение утверждений одним батчем

> Физический батч отправляет несколько SQL-операторов в базу **за одно обращение в рамках одной серверной сессии**. Обычный односессионный батч собирается через [`BatchExtensions.CreateBatchBuilder`](xref:NextORM.Core.BatchExtensions). `ExecuteVariantBatch` отправляет по одному физическому батчу на группу соединения, поэтому один вызов может охватывать несколько сессий.

**Предварительно:** [Материализация запроса в таблицу](20-create-table-as.md) · [Транзакции](23-transactions.md) · [Обзор провайдеров](../connecting-providers/overview.md)

## Зачем нужен батч

Отправка каждого SQL-оператора отдельной командой требует отдельного обращения к базе данных. При пулере уровня соединения, например PgBouncer в режиме `transaction`, следующий запрос может попасть и на другой backend. Если один SQL-оператор подготавливает данные для другого или следующий запрос должен увидеть мутацию, отдельные команды могут нарушить эту зависимость.

Открытое клиентское соединение само по себе не закрепляет серверную сессию. Это делает явная транзакция: PgBouncer закрепляет backend на весь период `BEGIN … COMMIT`, поэтому транзакция подходит, когда таблицу должны читать несколько запросов. Если нужно лишь выполнить SQL-операторы по порядку и прочитать результат, **батч** удерживает их в одной сессии за одно обращение к базе данных, не открывая транзакцию. SQL-операторы отправляются вместе, поэтому каждый видит результат предыдущего.

Выбирайте форму батча по ожидаемому результату:

| Задача | Используйте |
|---|---|
| Создать временную таблицу и прочитать её за один вызов | `CreateBatchBuilder()` с `CreateTempTable(...)` и `Query(...)` |
| Повторно читать декларативный источник временной таблицы из разных вызовов терминалов | `AsTempTable()` и чтение через `From(...)`; каждое чтение создаёт таблицу заново |
| Выполнить упорядоченные шаги материализации, DML или сырого SQL перед одним запросом | `CreateBatchBuilder()` с `Query(...)` в последнем шаге |
| Вернуть несколько наборов результатов | `AddQuery<TResult>(...)` и `Execute()` |

Материализация и немедленное чтение — частый, но не единственный случай. `ToTempTable("recent_orders")` создаёт таблицу, поэтому её можно прочитать обратно через `From("recent_orders")`:

```csharp
ctx.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTable("recent_orders");

var orders = ctx.From("recent_orders")
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

Это **две команды**, которые пулер уровня соединения как раз может развести по разным backend'ам, и чтение упадёт с `relation "…" does not exist`. Материализация и читающий запрос собираются в один батч:

```csharp
var orders = ctx.CreateBatchBuilder()
    .CreateTempTable("recent_orders", ctx.From<IOrder>()
        .Where(x => x.Total > minTotal)
        .Select(x => new { x.Id, x.Total }))
    .Query(ctx.From("recent_orders")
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
var source = ctx.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .AsTempTable();   // ничего не выполнено

var orders = ctx.From(source)   // DROP + CREATE TEMP + чтение, один батч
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

`ToBatchSql()` рендерит батч без выполнения. Каждый терминал (`ToList`, `First`, `Single`, `Count`, `Any`, `ToAsyncEnumerable`, …) выполняет его. Если ленивый источник читает другой ленивый источник, таблицы сначала материализуются в порядке зависимостей. Команда чтения рендерится при каждом выполнении, поэтому не попадает в plan cache (планы батчей не кэшируются), а захваченные переменные, как обычно, становятся параметрами.

`AsTempTable` доступен ровно там, где `CreateTempTable` — PostgreSQL, SQLite, MySQL и MariaDB; SQL Server (используйте `CreateTable` с именем с префиксом `#`), ClickHouse и in-memory-контекст отклоняют его при рендере запроса.

## Сборка батча напрямую

`ctx.CreateBatchBuilder()` возвращает `BatchBuilder` для нескольких SQL-операторов, DML- или сырого SQL-шага с побочным эффектом либо явного порядка.

На схеме показаны прямой запуск, повторное выполнение после `Prepare()` и предпросмотр SQL. При каждом запуске Nextorm отправляет весь батч за один вызов драйвера, а `ToSql()` ничего не отправляет в базу.

[![Терминальный метод формирует SQL; Prepare строит план для повторного использования. В обоих случаях при выполнении драйвер получает один DbBatch или DbCommand, после чего Nextorm читает результаты. Несколько наборов результатов буферизуются; один набор можно читать и потоком. ToSql только формирует SQL.](../assets/diagrams/nextorm-batch-execution.svg)](../assets/diagrams/nextorm-batch-execution.svg)

Материализация + чтение:

```csharp
var rows = ctx.CreateBatchBuilder()
    .CreateTempTable("recent_orders", ctx.From<IOrder>().Where(x => x.Total > minTotal).Select(x => new { x.Id, x.Total }))
    .CreateTempTable("recent_ids", ctx.From("recent_orders").Select(t => new { Id = t.GetInt32("id") }))
    .Query(ctx.From("recent_ids").Select(t => new { Id = t.GetInt32("id") }))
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
var rows = ctx.CreateBatchBuilder()
    .CreateTable("order_archive", ctx.From<IOrder>().Select(x => new { x.Id, x.Total }),
        o => o.DropExisting())
    .Query(ctx.From("order_archive").Select(t => new { Id = t.GetInt32("id") }))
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
var updated = ctx.CreateBatchBuilder()
    .Update(ctx.CreateUpdateBuilder<IOrder>().Set(x => x.Status, "shipped").Where(x => x.Id == id))
    .Query(ctx.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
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
var rows = ctx.CreateBatchBuilder()
    .Merge(ctx.CreateMergeBuilder<IOrder>()
        .Using(new Order { Id = id, Status = "shipped" })
        .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert())
    .Query(ctx.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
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
* `Insert(insert)`, `Update(update)`, `Delete(delete)`, `Truncate(truncate)` и `Merge(merge)` добавляют DML-оператор с побочным эффектом; таких шагов можно добавить сколько угодно, в нужном порядке. Они принимают те же билдеры, что и `ctx.CreateInsertBuilder<T>()`, `ctx.CreateUpdateBuilder<T>()`, `ctx.CreateDeleteBuilder<T>()`, `ctx.CreateTruncateBuilder<T>()` и `ctx.CreateMergeBuilder<T>()`; терминал билдера (`Insert()`, `Update()`, …, `Merge()`) не вызывается — оператор выполняет батч. `Merge(merge)` — это не-возвращающий шаг upsert выше: слияние, возвращающее строки (`Returning(...)`), попадает в батч по-прежнему только через форму захвата ниже.
* `OutputIntoTableVariable(mutation, "@t", definitions)` добавляет **шаг захвата**: одна инструкция, которая объявляет табличную переменную и пишет в неё возвращённые строки мутации (`DECLARE @t TABLE (...); <DML> OUTPUT ... INTO @t (...)`). В отличие от fluent `Returning(...).OutputIntoTableVariable(...)` на самой мутации, эта форма не добавляет автоматического чтения и не создаёт собственного набора результатов: захваченные строки читают запросы самого батча через `FromOutput<TResult>`/`FromOutputTable`, поэтому их можно отфильтровать, соединить или агрегировать до того, как батч их вернёт. Только SQL Server; неизвестное имя или имя, захваченное в батче дважды, отклоняется при сборке батча.
* `Raw(sql)` добавляет сырой SQL-шаг с побочным эффектом, по порядку, сколько угодно: текст отправляется как есть, параметры не привязываются. Параметризованная перегрузка `Raw(sql, parameters)` сохраняет текст дословно и привязывает переданные входные параметры по имени. Обе формы подчиняются тому же правилу порядка, что и остальные шаги с побочным эффектом, — добавляются до `Query`/`AddQuery` (см. [Сырые шаги](#сырые-шаги)).
* `Query<TResult>(query)` добавляет единственный результат-несущий запрос и возвращает терминал; он должен быть последним. Второй `Query` или любой SQL-оператор после `Query` бросают `InvalidOperationException`. Чтобы пронести несколько наборов результатов, используйте `AddQuery<TResult>` и `Execute`/`ExecuteAsync` (см. [Несколько наборов результатов](#несколько-наборов-результатов)).
* Каждый SQL-оператор должен быть построен на контексте самого батча; оператор, привязанный к другому `IDataContext`, отклоняется с `ArgumentException`.

Примеры, в которых соединение определяет изменяемые строки, см. в разделе
[Захват строк UPDATE или DELETE с JOIN](#захват-строк-update-или-delete-с-join).

Чтобы настроить вставку или итоговый запрос прямо в батче, передайте лямбду. `Insert<TEntity>`
передаёт в лямбду типизированный билдер вставки, а `Query` — контекст батча. C# выводит тип
результата запроса, даже если проекция анонимная. Лямбды вызываются при добавлении шагов:
верните настроенный билдер или запрос, не выполняя его. Используйте сопоставление и данные
клиентов из [быстрого старта на SQLite](../getting-started/02-quickstart.md) и запустите батч
на пустой таблице `customers`:

```csharp
var rows = ctx.CreateBatchBuilder()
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

var batch = ctx.CreateBatchBuilder();
batch.OutputIntoTableVariable(
    ctx.CreateUpdateBuilder<IOrder>()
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

Блоки SQL выше — рендер PostgreSQL. По умолчанию `ToSql()` печатает SQL-операторы одной строкой через `; `; чтобы получить разбивку по строкам, как в примерах, включите `DataContextBuilder.UseMultilineBatchSql()`. `UseMultilineBatchSql()` управляет только **разделением между операторами** — это не переключатель раскладки предложений: перевод строки перед `FROM`/`JOIN` внутри каждого SQL-оператора писатель SQL выдаёт безусловно (см. [Ограничения](../advanced/limitations.md)). На SQL Server та же связка выглядит иначе: `CREATE TEMPORARY TABLE ... AS SELECT` там нет, `CreateTempTable` бросает `NotSupportedException`, поэтому временная цель задаётся `CreateTable` с именем, начинающимся с `#`:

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
var batch = ctx.CreateBatchBuilder();
batch.OutputInto(ctx.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, id).Returning(x => new { x.Id }).OutputInto(target));
var rows = batch.Query(ctx.From(target)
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

В примере `ctx` — контекст SQL Server, а `dbo.MyProc` принимает входной параметр
`@p` типа `int` и возвращает одну строку с двумя столбцами `int`: `@p` и `@p + 10`
в таком порядке. Чтобы объединить результат процедуры со значениями и строками
из запроса, добавьте три вставки в один батч:

```csharp
var batch = ctx.CreateBatchBuilder();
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
var batch = ctx.CreateBatchBuilder();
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

В обычном батче на `CreateBatchBuilder()` добавляйте `Raw(sql)` и другие шаги с побочными эффектами до первого `Query` или `AddQuery`. `Raw` после любого из этих запросов вызывает `InvalidOperationException`. Батч из одних `Raw` отклоняется. `Raw` выполняется дословно в сессии батча и не переписывает плейсхолдеры. Беспараметная форма `Raw(sql)` параметры не привязывает и не проверяет похожие на плейсхолдеры токены в тексте; передавайте только доверенный SQL. О порядке и сессии `Raw` в явном режиме см. [Выполните одну цепочку для нескольких вариантов сопоставления](#выполните-одну-цепочку-для-нескольких-вариантов-сопоставления).

Параметризованная перегрузка `Raw(sql, parameters)`, доступная и на `BatchBuilder`, и на `VariantTemporaryBatch`, привязывает значения по имени, не переписывая текст. Вы сами пишете именованные плейсхолдеры в SQL (например, `@p` на SQL Server, PostgreSQL и SQLite — используйте именованную форму, которую принимает драйвер вашего провайдера) и передаёте каждое значение отдельно как `ProcedureParameter`. Именуйте каждый дескриптор в форме, которая привязывает его плейсхолдер у вашего провайдера: на SQL Server и PostgreSQL один ведущий символ префикса отбрасывается, а имена сравниваются без учёта регистра, поэтому `p`, `@p` и `@P` — одно эффективное имя; в SQLite записанный префикс и регистр — часть привязки (`@p`, `$p` и `@P` различны), поэтому используйте явное имя, совпадающее с формой плейсхолдера в тексте SQL: имя без префикса не выбирает одну префиксную форму (оно совпадает с любой из них):

```csharp
.Raw("insert into #r (id) exec dbo.my_proc @p", [new ProcedureParameter("p", 2)])
```

Привязка следует тем же правилам `ExecuteRaw`, что и у автономной сырой команды для данного провайдера: `DbType`, `Size` и `TypeName` применяются по провайдеру (универсальная поддержка `TypeName` не обещается). Позиционные плейсхолдеры (`$1`, `?`) вне этого контракта привязки, а `SqlFunctions.Parameter` не заменяет параметры в шаге `Raw`. Принимаются только входные параметры (`Input`): `Output`, `InputOutput` и `ReturnValue` отклоняются до отправки батча. Имена должны быть уникальны внутри одного физического батча: если две привязки занимают одно эффективное имя по правилам привязки провайдера (SQL Server и PostgreSQL нормализуют один ведущий символ префикса и сравнивают без учёта регистра; в SQLite записанный префикс — часть привязки, а сравнение чувствительно к регистру, поэтому явные `@p`, `$p` и `@P` — разные привязки, а имя без префикса совпадает с любой префиксной формой того же имени) и хотя бы одна — из параметризованного `Raw` (дубль в одном списке, между шагами, против сгенерированного типизированного имени `b{i}_…` или между вариантами на одном соединении), батч отклоняется до отправки SQL с конфликтующим именем в сообщении. В SQLite сгенерированное типизированное имя отображается с префиксом `$`: сырая привязка с той же формой `$b{i}_…` — или вообще без префикса — коллидирует с ней, а сырая привязка того же голого имени с другим явным префиксом (например, `@b{i}_…`) — отдельная привязка и привязывает своё значение рядом. Повторное использование одного плейсхолдера с его единственной привязкой — не коллизия, а то же имя в другом физическом батче допустимо. Поэтому в вариантном батче варианты на одном соединении используют непересекающиеся имена параметров, а каждый вызов `configure` захватывает значения своего варианта. Батч с сырым шагом — с параметрами или без — никогда не использует и не сохраняет кэшируемый исполняемый объект, а значения сырых параметров не участвуют в ключе кэша.

`Raw` участвует в `ToSql()`, а в многорезультатной форме `AddQuery`/`Execute` является одним из шагов с побочным эффектом, идущих перед запросами. Для `INSERT … EXEC` с привязкой параметров см. [Прочитать результат процедуры через типизированную временную таблицу](#прочитать-результат-процедуры-через-типизированную-временную-таблицу).

## Несколько наборов результатов

Батч может нести **больше одного** результат-несущего запроса. Добавляйте каждый через `AddQuery<TResult>` вместо терминала `Query<TResult>` для единственного результата, затем выполните весь батч один раз через `Execute()`/`ExecuteAsync(...)` и прочитайте наборы в порядке добавления:

```csharp
record OrderTotal(int Id, decimal Total);
record OrderLine(int Id, string Status);

var result = ctx.CreateBatchBuilder()
    .AddQuery(ctx.From<IOrder>().Where(x => x.Status == "open")
        .Select(x => new OrderTotal(x.Id, x.Total)))
    .AddQuery(ctx.From<IOrder>().Where(x => x.Status == "shipped")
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

Оба запроса уходят в базу **одним** батчем — за одно обращение к базе данных и в рамках одной серверной сессии:

```sql
-- PostgreSQL
select id, total
 from orders
 where (status = @b0_status);
select id, status
 from orders
 where (status = @b1_status)
```

`AddQuery` возвращает билдер, поэтому вызовы можно связывать в цепочку. Каждый результат-несущий запрос должен идти после SQL-операторов с побочным эффектом: материализация или DML-шаг, добавленный после первого `AddQuery`, бросает `InvalidOperationException`. `AddQuery` и `Query` взаимно исключают друг друга: `Query` завершает батч, поэтому последующий `AddQuery` бросает исключение, и `Query` после `AddQuery` — тоже. `Execute()`/`ExecuteAsync()` без добавленного результат-несущего запроса бросает `InvalidOperationException`.

### Чтение наборов результатов

`Execute()` возвращает [`BatchResult`](xref:NextORM.Core.BatchResult). Перечислите его через `foreach (var set in result)` или `await foreach (var set in result)`, чтобы получить курсор [`ResultSet`](xref:NextORM.Core.ResultSet) для каждого запроса, в порядке добавления. Каждый курсор предоставляет `Index`, `FieldCount` и `ColumnNames` и читает **свой** набор через `Read<T>()` или `ReadAsync<T>(ct)`.

Также наборы можно читать по позиции через `BatchResult.Read<TResult>()`:

| Член | Действие |
|---|---|
| `ResultSetCount` | Число наборов результатов, которые произвёл батч. |
| `RecordsAffected` | Итог драйвера по числу затронутых строк для всего батча, либо `-1`, когда у батча нет метаданных о затронутых строках. |
| `Read<TResult>()` | Возвращает следующий набор позиционно, в порядке добавления запросов; каждый набор читается один раз. |

`Read<TResult>()` типизирован: запрошенный тип должен совпадать с типом проекции следующего запроса. При несовпадении бросается `InvalidOperationException` **без расхода набора**; чтение после последнего набора вызывает то же исключение.

Выберите перечисление или чтение по позиции: смешивать их нельзя, иначе будет `InvalidOperationException`. `BatchResult` **нетерпеливый** (eager): он буферизует все наборы до возврата `Execute()` и не владеет ни reader'ом, ни соединением, поэтому не освобождается и не стримит. Это единственное отличие от потокового `ProcedureResult`; курсоры и правила одноразового обхода совпадают. Полный контракт курсоров см. в разделе [Несколько наборов результатов](14-raw-sql.md#несколько-наборов-результатов).

### Как интерпретировать `RecordsAffected`

`RecordsAffected` — **единый итог драйвера для всего батча**: он включает строки, затронутые всеми DML-инструкциями, независимо от того, отправил провайдер их через нативный `DbBatch` или одной командой с разделителем `;`. Это не `ResultSetCount`, не число материализованных строк и не сумма, вычисляемая nextorm; разбивки по инструкциям нет.

Батч выполняется целиком до возврата `Execute()` или `ExecuteAsync()`, поэтому значение уже зафиксировано. Чтение свойства не обращается к базе и безопасно в любой момент. Как и у [`ProcedureResult`](14-raw-sql.md#затронутые-строки-recordsaffected), `-1` означает неизвестный итог или отсутствие метаданных (например, когда все инструкции — запросы), а `0` — реальный итог DML, не изменившей строк. ClickHouse отклоняет батчи целиком (см. [Поддержка провайдерами](#поддержка-провайдерами)).

Для батча с единственным результатом терминал `Query<TResult>` по-прежнему рендерится без выполнения через `BatchQuery<TResult>.ToSql()`, а многорезультатная форма `AddQuery`/`Execute` рендерит весь батч без выполнения через `BatchBuilder.ToSql()` — оба рендерят тот же текст, что и выполнение, причём `BatchBuilder.ToSql()` требует хотя бы одного результат-несущего шага (иначе бросает `InvalidOperationException`).

## Как подготовить батч для повторного выполнения

Вызовите `Prepare()` после `AddQuery(...)` или на объекте `BatchQuery<TResult>`, который возвращает
`Query(...)`. Nextorm один раз строит SQL и мапперы строк. При подготовке SQL не отправляется в
базу. Каждый запуск выполняет все команды батча в текущей транзакции контекста.

Чтобы менять значения между запусками, используйте `SqlFunctions.Parameter<T>(index)` в запросах
результатов. Индексы начинаются с нуля и общие для всего батча:

```csharp
var prepared = ctx.CreateBatchBuilder()
    .AddQuery(ctx.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Id))
    .AddQuery(ctx.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(1))
        .Select(x => x.Total))
    .Prepare();

var results = await prepared.ExecuteAsync([firstOrderId, secondOrderId], ct);
var ids = results.Read<int>();
var totals = results.Read<decimal>();
```

Передайте по одному значению на каждую позицию до максимального индекса включительно. Запросы
с одинаковым индексом получат одно и то же значение. Nextorm вычисляет захваченные значения при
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

### Выполните одну цепочку для нескольких вариантов сопоставления

Используйте `ExecuteVariantBatch`, чтобы выполнить одну цепочку для нескольких вариантов сопоставления. Задайте цепочку один раз. NextORM
группирует варианты по соединениям и выполняет один физический батч в одной сессии на группу.
Вызов может охватывать одну или несколько групп. Группы на разных соединениях
могут выполняться параллельно, а шаги одного варианта — в заданном порядке. Общий порядок и общая
транзакция между соединениями не гарантируются. Наборы результатов возвращаются в порядке списка
вариантов. В примере на SQLite `SeedRow` отображён на источник с
целочисленной колонкой `Value`, а таблица `audit` уже существует на соединении выполнения:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var seed = batch.Variant.Key == "3" ? 303 : 505;
    batch.Create("work", batch.From<SeedRow>()
        .Where(row => row.Value == seed).Select(row => row));
    batch.Raw("INSERT INTO audit VALUES ('populated')");
    batch.Update<SeedRow, int>("work", row => row.Value, seed + 10,
        row => row.Value == seed);
    batch.Read<SeedRow, int>("work", row => row.Value);
    batch.Drop("work");
});
var first = results.Read<int>();   // вариант 3
var second = results.Read<int>();  // вариант 5
```

Логическое имя `work` обозначает отдельную управляемую временную таблицу в каждом варианте.
Вызовите `Drop` для созданной таблицы. Правило обычного `CreateBatchBuilder()` о результирующих
запросах в конце здесь не действует: в примере `Drop` следует за `Read`. `Raw` выполняется дословно в заданном месте, без подстановки управляемых имён; показанная здесь беспараметная форма параметры не привязывает (параметризованную перегрузку см. в разделе [Сырые шаги](#сырые-шаги)). Используйте его для операторов, не возвращающих набор
результатов. Изменения `audit` видны в пределах каждой сессии: NextORM их не изолирует. Если варианты
маршрутизируются на разные соединения, создайте `audit` на каждом соединении выполнения. Обычный вызов
`CreateBatchBuilder()` не включает режим вариантов.

На MySQL и MariaDB используйте ту же цепочку `Create` → `Raw` → `Update` → `Read` → `Drop`.
Например, если бакеты 3 и 5 направляются на одно соединение шарда, их управляемые временные
таблицы получают разные внутренние имена в одной сессии. Для группы отправляется одна
объединённая SQL-команда. Источники вариантов и `audit` должны быть видны на этом соединении.
`Raw` выполняется дословно, не разрешает управляемое имя `work`; записи в `audit` не изолируются.

### Прочитайте управляемое временное представление в батче вариантов

Используйте `CreateView`, `Read` и `Drop`, чтобы представление и работающие с ним шаги выполнились
в одном физическом батче. В примере `Order` отображается по варианту, оба варианта направляются
на одно соединение SQLite, а таблица `audit` уже существует в этой сессии:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    batch.CreateView("work", batch.From<Order>().Select(order => order));
    batch.Raw("INSERT INTO audit VALUES ('view ready')");
    batch.Read<Order, int>("work", order => order.Id);
    batch.Drop("work");
});
```

Каждое представление `work` получает внутреннее имя своего варианта, но все представления
выполняются в одной сессии. Запрос определения читает источник своего варианта и не принимает
связанные параметры. Последующий запрос `Read` может их использовать. `Drop` удаляет
управляемое представление, а не постоянное представление с тем же логическим именем.
`Raw` выполняется дословно в заданном месте: он не разрешает `work` как управляемое имя
и не изолирует изменения `audit`.

В PostgreSQL используйте ту же цепочку `CreateView` → `Raw` → `Read` → `Drop`, если бакеты 3 и 5
направляются на одно соединение. Источники примера и таблица `audit` должны быть видны на этом
соединении. PostgreSQL отправляет один нативный батч на группу; каждому варианту присваивается
своё имя временного представления в общей сессии. Ограничения на связанные параметры в определении
представления и побочные эффекты `Raw` те же.

### Прочитайте отложенную таблицу PostgreSQL в батче вариантов

Создайте отложенный источник внутри декларации, чтобы запрос наполнения
использовал текущий вариант. Передайте источник в `context.From(source)` без
отдельного аргумента варианта. Пример для сопоставленной сущности `Order` и двух
бакетов на одном соединении PostgreSQL:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var minimum = batch.Variant.Key == "3" ? 10 : 20;
    var source = batch.From<Order>()
        .Where(order => order.Id > minimum)
        .Select(order => new { value = order.Id })
        .AsTempTable();
    batch.AddQuery(context.From(source).Select(row => row.GetInt32("value")));
});
var bucket3 = results.Read<int>();
var bucket5 = results.Read<int>();
```

Чтобы добавить один уровень проекции, замените строку `AddQuery` на:

```csharp
var nested = context.From(source).Select(row => new
{
    Value = row.GetInt32("value")
});
batch.AddQuery(context.From(nested).Select(row => row.Value));
```

В обеих формах NextORM удаляет и заново создаёт временную таблицу варианта
перед чтением. Совместимая группа выполняет эти шаги одним батчем в одной
сессии. После чтения таблица автоматически не удаляется. Используйте одну
отложенную таблицу с параметрами создания по умолчанию: напрямую или через
одну вложенную проекцию, как в примере. Это не охватывает другие вложенные
формы, ссылки на управляемую таблицу `work` из `Create` и изменяющие CTE.

### Прочитайте обновлённые строки в батче вариантов PostgreSQL

На PostgreSQL сначала зарегистрируйте чтение строк из одного верхнеуровневого
CTE `UPDATE … FROM … RETURNING`. После него можно добавить одно обычное
чтение таблицы того же варианта.
Пример для сопоставленных сущностей `Target` и `Delta` с одной совпадающей
строкой на ключ:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var id = int.Parse(batch.Variant.Key!);
    var update = batch.From<Target>()
        .Join(batch.From<Delta>(), (target, delta) => target.Id == delta.Id)
        .CreateUpdateJoinBuilder()
        .Where(row => row.Item1.Id == id)
        .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
        .Returning(row => new { row.Item1.Id, row.Item1.Value });
    batch.AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value));
    var readId = id == 3 ? 5 : 3;
    batch.AddQuery(batch.From<Target>().Where(row => row.Id == readId)
        .Select(row => row.Value));
});
```

Оба источника обновления и последующее чтение наследуют вариант декларации.
`From("updated")` читает строки, возвращённые этим обновлением, а не таблицу
с именем `updated`. Второй результат берётся из обычной таблицы `Target`
этого варианта. Читайте наборы результатов в порядке вариантов, а внутри
варианта — в порядке шагов.
Варианты на одном совместимом соединении выполняются одним батчем в одной
сессии. Эта форма не охватывает другие изменяющие CTE. Обычный запрос с CTE
не запускает fan-out.

### Чтение управляемой таблицы work после изменяющего CTE PostgreSQL

Чтобы сохранить копию входных строк каждого варианта, объявите `Create`,
результат изменяющего CTE, `ReadNested` и `Drop` в этом порядке. Например, для
настроенных типов `Target` и `Delta` задайте список вариантов один раз:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var id = batch.Variant.Key == "3" ? 3 : 5;
    batch.Create("work", batch.From<Target>()
        .Where(row => row.Id == id).Select(row => row));
    var update = batch.From<Target>()
        .Join(batch.From<Delta>(), (target, delta) => target.Id == delta.Id)
        .CreateUpdateJoinBuilder()
        .Where(row => row.Item1.Id == id)
        .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
        .Returning(row => new { row.Item1.Id, row.Item1.Value });
    batch.AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value));
    batch.ReadNested<Target, WorkValue, int>("work",
        row => new WorkValue { SavedValue = row.Value }, row => row.SavedValue);
    batch.Drop("work");
});

// Определите тип проекции рядом с типами сущностей.
sealed class WorkValue
{
    public int SavedValue { get; set; }
}
```

`ReadNested` строит вложенный `FROM` над активной таблицей из `Create("work", …)`.
Не указывайте физическое имя и не создавайте второй временный источник.
NextORM изолирует две таблицы в общей сессии и удаляет каждую в объявленном
шаге. Для каждого варианта сначала прочитайте изменённое значение, затем
сохранённое входное значение.

Группа использует один физический батч, а не один SQL-оператор. Результат CTE
берёт изменённые строки из `RETURNING`. Запросы внутри этого оператора используют
общий снимок PostgreSQL; не перечитывайте целевую таблицу в том же операторе,
чтобы получить изменённое значение. Отдельный вложенный запрос в примере читает
ранее заполненную `work`, а не целевую таблицу CTE.

### Используйте управляемые целочисленные переменные в батче вариантов SQL Server

Откройте контекст SQL Server и убедитесь, что варианты 3 и 5 направляются на одно соединение.
В примере в этой сессии уже существует таблица `#audit` с одной целочисленной колонкой:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var seed = batch.Variant.Key == "3" ? 303 : 505;
    var variables = SqlServerVariantVariables.For(batch);
    variables.DeclareInt("value", seed);
    variables.DeclareIntTable("rows");
    variables.InsertInt("rows", "value");
    batch.Raw("INSERT INTO #audit VALUES (@@SPID)");
    variables.SetInt("value", seed + 10);
    variables.UpdateIntTable("rows", "value");
    variables.ReadInt("value");
    variables.ReadIntTable("rows");
});
```

Читайте скалярный и табличный наборы результатов в этом порядке для каждого варианта: `313`,
`313`, затем `515`, `515`. Оба варианта используют один физический батч и одну сессию. NextORM
даёт отдельные внутренние имена управляемой целочисленной переменной и табличной переменной
с одной целочисленной колонкой каждого варианта. Они существуют до конца физического батча.
`Raw` выполняется дословно в той же сессии: логические имена переменных в нём не разрешаются,
а записи в `#audit` не изолируются.

## Поддержка провайдерами

| Провайдер | Механизм |
|---|---|
| PostgreSQL | `NpgsqlBatch`; его implicit transaction закрепляет один backend — ровно то, что нужно transaction-mode пулеру. |
| MySQL / MariaDB | `MySqlBatch`. |
| SQLite | Одна `;`-склеенная команда (нет `DbBatch`). |
| SQL Server | Одна `;`-склеенная команда. `SqlBatch` намеренно не используется: он выполняет каждую команду в своей области видимости, поэтому созданная одной командой `#temp` не была бы видна следующей. Таблицу уровня сессии задавайте именем с префиксом `#` и `CreateTable` (на SQL Server нет `CREATE TEMPORARY TABLE ... AS SELECT`). |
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

В обоих примерах `ctx` — контекст SQL Server с настроенным сопоставлением
для `OrderLine` (`Id` и `OrderId` — `int`, `Status` — `nvarchar(30)`) и
`Order` (`Id` — `int`, `Status` — строка). Первый источник `Join` — таблица,
которую изменяем (`Item1`); второй — присоединённая таблица (`Item2`).

#### Обновить позиции заказа и прочитать новый статус

Присвойте позициям готовых заказов статус `Packed`, пропустив те, у которых
он уже установлен. Затем прочитайте идентификаторы и новый статус изменённых
позиций:

```csharp
var linesToPack = ctx.From<OrderLine>()
    .Join(ctx.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Ready" && p.Item1.Status != "Packed");
var update = linesToPack.CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "Packed")
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = ctx.CreateBatchBuilder();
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
var linesToDelete = ctx.From<OrderLine>()
    .Join(ctx.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Cancelled");
var delete = linesToDelete.CreateDeleteJoinBuilder()
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = ctx.CreateBatchBuilder();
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

* В обычном батче `CreateBatchBuilder()` результативные запросы идут последними. Для одного результата используйте терминал `Query<TResult>`, для нескольких — `AddQuery<TResult>` с `Execute`/`ExecuteAsync`. Шаги с побочными эффектами идут перед ними. Это правило не запрещает `Read` с последующим `Drop` в примере управляемого представления через `ExecuteVariantBatch`.
* Многорезультатное выполнение **последовательное и нетерпеливое**: `BatchResult` выдаёт свои наборы в порядке добавления запросов (через перечисление или `Read<TResult>()`), каждый набор читается один раз, а все наборы полностью буферизуются в памяти до возврата `Execute()`/`ExecuteAsync()` — стриминга и произвольного доступа нет. Стримит только терминал `BatchQuery<TResult>` с единственным результатом, через `ToAsyncEnumerable`.
* Мутация, добавленная в батч, не может **возвращать** строки клиенту: терминалы `Returning()`/`ReturningIdentity()` дают другой тип билдера и не принимаются `Insert`/`Update`/`Delete`/`Merge`, которые берут только не-возвращающие билдеры. Возвращающий билдер принимает только батчевый захват `OutputIntoTableVariable(...)`, который пишет свои строки в табличную переменную для запросов самого батча вместо возврата клиенту. Не-возвращающий MERGE (key upsert или полная форма с ветками) попадает в батч обычным шагом через `Merge(merge)`; возвращающий MERGE по-прежнему попадает только через захват. Сырой SQL/DDL выражается вербатим-шагом `Raw(sql)` — см. [Сырые шаги](#сырые-шаги).
* `ToSql()` показывает текст с SQL-операторами, соединёнными через `;`, без выполнения: на терминале `BatchQuery<TResult>` для единственного результата и на `BatchBuilder` для многорезультатной формы `AddQuery`/`Execute` (`BatchBuilder.ToSql()` рендерит весь батч и требует хотя бы одного результат-несущего шага). На провайдере с `DbBatch` при выполнении SQL-операторы всё равно отправляются отдельными командами одного батча.
* Выполнение батча **не** проходит через интерцепторы запросов: их события несут `DbCommand`, тогда как команда `DbBatch` — это `DbBatchCommand`.
* Позиционные параметры `SqlFunctions.Parameter` доступны только в результативных запросах подготовленного батча `CreateBatchBuilder()`. Захваченные значения можно привязывать в шагах, которые поддерживают параметры. В `ExecuteVariantBatch` определение `CreateView` не принимает связанные параметры, а последующий запрос `Read` может их использовать. `Raw(sql)` параметры не привязывает; параметризованная перегрузка `Raw(sql, parameters)` привязывает свои входные параметры по имени (см. [Сырые шаги](#сырые-шаги)).
* Прямой вызов терминала каждый раз собирает план батча. `Prepare()` собирает его один раз.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCM-004`](../features/index.md#dcm-004) | SQL-пакет читающих запросов (`Batch`) |

## См. также

- [Материализация запроса в таблицу](20-create-table-as.md)
- [Транзакции](23-transactions.md)
- [Обзор провайдеров](../connecting-providers/overview.md)
