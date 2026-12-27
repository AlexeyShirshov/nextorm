# Изменение данных (INSERT)

> Используйте [`CreateInsertBuilder<TEntity>()`](xref:NextORM.Core.DataSessionExtensions.CreateInsertBuilder``1(NextORM.Core.IDataSession,System.Action{NextORM.Core.EntityMetadataBuilder{``0}})), чтобы вставить одну строку, набор строк или результат запроса. Выберите терминал по нужному результату: число затронутых строк, сгенерированный ключ или вставленные строки.

**Что нужно знать:** [Запросы и проекции](../engine/index.md) · [Сущности и метаданные](../getting-started/03-entities-and-metadata.md) · [Обзор провайдеров](../connecting-providers/overview.md)

## Выберите способ вставки

- Чтобы задать отдельные колонки одной строки, используйте `Value(...)`.
- Чтобы вставить отображённую сущность или набор сущностей, используйте `Values(...)`.
- Чтобы скопировать строки из запроса, передайте его в `Values(source, mapping)`: база вставит строки результата запроса.
- Чтобы получить сгенерированный ключ или вставленные строки, см. разделы [Получение сгенерированного ключа](#получение-сгенерированного-ключа) и [Возврат вставленных строк](#возврат-вставленных-строк).
- Для нативной массовой вставки или разбиения на части используйте [Массовая вставка](22-bulk-insert.md).

## Обзор

Используйте билдер вставки, когда хотите записать строки явной командой. Задайте целевую таблицу и
колонки, затем выполните команду. Активный диалект формирует SQL и параметризует каждое значение, как
и в запросе:

```csharp
using var session = new DataSessionBuilder().UsePostgresSession(connectionString).CreateDataSession();

var affected = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, 1)
    .Value(x => x.Name, "a")
    .Insert();
```

Каждый терминал выполняет ровно одну команду. В nextorm нет unit of work, трекера изменений или графа
сущностей. См.
[Ограничения и что вне области](../advanced/limitations.md).

## Объявление ключа, identity и computed-колонок

Билдер вставки использует отображение сущности, чтобы определить, в какие колонки можно писать.
Обозначьте генерируемые базой колонки как `Identity` или `Computed`, чтобы билдер корректно их
обрабатывал. Задайте отображение стандартными атрибутами (на интерфейсе, если сущность отображается
через интерфейс) или методами билдера метаданных:

| Понятие | Атрибут | Флюентно |
|---|---|---|
| Ключ сущности | `[Key]` | `Property(x => x.Id).Key()` |
| Identity / auto-increment | `[DatabaseGenerated(DatabaseGeneratedOption.Identity)]` | `Property(x => x.Id).Identity()` |
| Computed (никогда не пишется) | `[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` | `Property(x => x.Total).Computed()` |

```csharp
[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("id")]
    long Id { get; set; }
    [Column("name")]
    string? Name { get; set; }
}
```

Либо объявите то же отображение флюентно на обычном POCO, вовсе без атрибутов - делегат передаётся в
`CreateInsertBuilder<T>` (тот же `cfg` можно передать в `From<T>`, чтобы зарегистрировать отображение заранее):

```csharp
public class Order            // без атрибутов
{
    public long Id { get; set; }
    public decimal Total { get; set; }
    public decimal TotalWithVat { get; set; }
}

session.CreateInsertBuilder<Order>(cfg =>
{
    cfg.Table("orders");
    cfg.Property(x => x.Id).HasColumnName("id").Key().Identity();
    cfg.Property(x => x.Total).HasColumnName("total");
    cfg.Property(x => x.TotalWithVat).HasColumnName("total_with_vat").Computed();
});
```

Если ни одно свойство не объявлено через `[Key]`, метаданные выводят ключ по соглашению `Id` или
`<TypeName>Id`. `Identity` и `Computed` **не** выводятся: объявляйте их явно, иначе они считаются
обычными записываемыми колонками.

## Запись значений

Каждое значение привязывается параметром. Доступно несколько форм; внутри одного билдера они взаимоисключающи.

**По колонкам** (одна строка). Значение — CLR-значение:

```csharp
session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, 1)
    .Value(x => x.Name, "a")
    .Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (id, name) values (@p0, @p1)
```

Значением может быть и другая отображённая колонка той же сущности — тогда в SQL используется ссылка на неё,
а не параметр:

```csharp
session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, x => x.OtherName)
    .Insert();
```

```sql
-- PostgreSQL: значение — ссылка на колонку, а не параметр
insert into simple_entity (name) values (other_name)
```

Здесь принимается только обращение к отображённому свойству (или выражение без параметров); иначе бросается
`NotSupportedException`.

**Целой сущностью.** Пишутся все отображённые колонки, доступные для записи; колонки `Identity` и `Computed`
исключаются автоматически:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Values(entity).Insert();
```

```sql
-- PostgreSQL: колонки Identity/Computed исключаются
insert into simple_entity (name) values (@p0)
```

**Батчем сущностей.** То же самое, повторённое для последовательности:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Values(new[] { e1, e2, e3 }).Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (@p0), (@p1), (@p2)
```

**Батч из источника.** `Values(source, mapping)` пишет по строке на элемент, а проекция выбирает колонки.
Конкретная сущность — через инициализатор объекта, интерфейс — через анонимный тип; имя каждого члена
должно совпадать со свойством сущности:

```csharp
session.CreateInsertBuilder<Order>()
    .Values(dtos, d => new Order { Total = d.Total })
    .Insert();

session.CreateInsertBuilder<ISimpleEntity>()
    .Values(dtos, d => new { Name = d.Name })
    .Insert();
```

```sql
-- PostgreSQL: по строке на элемент, каждое значение — параметр
insert into orders (total) values (@p0), (@p1)

insert into simple_entity (name) values (@p0), (@p1)
```

**Набор строк из запроса (на сервере).** Передайте `EntityBuilder<TSource>` — или нативный
`IQueryable<TSource>` из того же контекста данных, включая сам репозиторий, — в
`Values(source, mapping)`, чтобы сформировать `INSERT ... SELECT`. Строки источника читает база, а не клиент.
Так удобно копировать или фильтровать их на сервере. Проекция выбирает колонки для записи так же, как в предыдущем
примере:

```csharp
session.CreateInsertBuilder<IOrder>()
    .Values(session.From<OrderDto>().Where(d => d.Active), d => new { d.Id, d.Amount })
    .Insert();
```

```sql
-- PostgreSQL: рендерится как INSERT ... SELECT
insert into orders (id, amount) select id, amount
 from order_dto
 where active
```

Источник может использовать обычные операторы запроса, например `Where`, `Join`, `GroupBy` и
`OrderBy`. Его параметры переносятся в `INSERT`. Поддерживается источник с CTE (`With`): nextorm
переносит предложение `WITH` перед `INSERT` (`with c as (...) insert into ... select ... from c`),
поскольку модифицирующий CTE должен находиться на верхнем уровне.

Рантайм-плейсхолдер `SqlFunctions.Parameter` и `DEFAULT` в выбираемом значении не поддерживаются; оба
случая приводят к `NotSupportedException`. Форму можно сочетать с `Returning`, `ReturningIdentity` и
`ReturningKey`, если это поддерживает провайдер. `.Single()` бросает исключение, если запрос вставляет
больше одной строки. Правила целевых колонок (имена членов и запрет на запись в `Computed`) такие же,
как для проекции на клиенте.

**Источник-CTE** — допустимый серверный источник: задайте область запроса через `With`, прочитайте CTE по имени и
передайте полученный `EntityBuilder<TableAlias>` в `Values`. Колонки CTE читаются по имени, поэтому маппинг
должен использовать выходные алиасы тела CTE:

```csharp
var source = session
    .With("recent", session.From<ISimpleEntity>()
        .Where(s => s.Id > 1)
        .Select(s => new { s.Id }))
    .From("recent");

session.CreateInsertBuilder<IOrder>()
    .Values(source, t => new { CustomerId = t.GetInt32("id") })
    .Insert();
// with recent as (select id
// from simple_entity where (id > 1))
// insert into "order" (customer_id) select id
// from recent as "t1"
```

В PostgreSQL источником может быть даже модифицирующий CTE (`session.With(имя, insert.Returning(...))`); см.
[Модифицирующий CTE (PostgreSQL)](#модифицирующий-cte-postgresql).

**Табличная функция** тоже годится как источник: фабрика источника, вызываемая во время выполнения, даёт `EntityBuilder<TSource>`,
поэтому `unnest`/`generate_series` могут питать вставку. Массив — настоящий параметр, поэтому
передавайте его захваченной переменной: рантайм-плейсхолдер `SqlFunctions.Parameter` отклоняется (см.
выше):

```csharp
var ids = new long[] { 1, 2, 3 };

session.CreateInsertBuilder<IdRow>()
    .Values(session.From(() => SqlFunctions.Postgres.unnest(ids)), r => new { r.Value })
    .Insert();
// insert into id_row (value) select unnest as "Value"
// from (select unnest
// from unnest(@ids)) as "t1"
```

`unnest` и `generate_series` есть только в PostgreSQL.

**Скалярная колонка.** Когда у сущности ровно одна записываемая колонка (остальные — `Identity`/
`Computed`), значение или значения передаются напрямую, без селектора и проекции:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Value("a").Insert();                      // одна строка
session.CreateInsertBuilder<ISimpleEntity>().Values(new[] { "a", "b", "c" }).Insert(); // три строки
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (@p0)

insert into simple_entity (name) values (@p0), (@p1), (@p2)
```

Скалярной форме нужна **ровно одна** записываемая колонка: если их несколько — используйте проекцию или
укажите колонку явно (скалярный вызов в обоих случаях бросает `InvalidOperationException`). Если
записываемых колонок нет (все `Identity`/`Computed`) — передавать нечего: строка целиком из дефолтов
вставляется через `session.CreateInsertBuilder<T>().Insert()` (см. [Дефолты](#запись-значений)).

**Батч по колонкам.** Для колоночно-ориентированных данных — по одному вызову на колонку; все колонки
обязаны дать одинаковое число значений:

```csharp
session.CreateInsertBuilder<Product>()
    .Values(x => x.Name, new[] { "a", "b" })
    .Values(x => x.Price, new[] { 1m, 2m })
    .Insert();
```

```sql
-- PostgreSQL
insert into product (name, price) values (@p0, @p1), (@p2, @p3)
```

Запись в колонку `Computed` всегда бросает `NotSupportedException`; колонку `Identity` можно указать
явно (тогда её значение берётся из ввода, а не генерируется).

**Значение, вычисляемое сервером.** Перегрузка `Value(колонка, выражение)` различает случаи
детерминированно:

- чтение члена с параметра лямбды (`x => x.Description`) копирует эту mapped-колонку;
- выражение, вызывающее `SqlFunctions.*` и не читающее параметр лямбды, — например
  `SqlFunctions.SqlServer.spid()` — рендерится инлайн как серверное выражение в том же операторе,
  с теми же конверсиями типов, что и в присваиваниях UPDATE: без клиентского фолдинга и без
  дополнительного обращения за вычислением значения. Два члена исключены из этой дискриминации
  серверного выражения и сами по себе не делают выражение серверным: `SqlFunctions.Parameter<T>` —
  это runtime-заглушка, ссылающаяся на позиционный параметр команды, а `SqlFunctions.Column<T>` —
  ссылка на колонку по имени; оба допустимы только внутри выражения запроса (`Column<T>` бросает при
  вычислении на клиенте). Выражение, построенное только из них, следует оставшимся правилам вместо
  инлайна как серверное выражение;
- любое другое выражение без параметров (`x => DateTime.Now`, `x => holder.Name`) вычисляется на
  клиенте и фолдится в связанный параметр — точно так же, как раньше.

Выражение, читающее параметр лямбды иным способом, отклоняется с `NotSupportedException`, потому что
строка `VALUES` не может ссылаться на колонки целевой таблицы. Отклонённая функция SQL Server
(см. ограничения скалярных функций) в таком значении также отклоняется с `NotSupportedException` до
рендера. Внутри батча серверное выражение вычисляется сервером в сессии батча, между его шагами:

```csharp
session.CreateInsertBuilder<AuditRow>()
    .Value(x => x.SessionId, x => SqlFunctions.SqlServer.spid())
    .Insert();
```

```sql
-- SQL Server
insert into audit_row (session_id) values (@@SPID)
```

**Дефолты.** Значением может быть `DEFAULT`-значение колонки, а сущность, у которой все колонки
сгенерированы (`Identity`/`Computed`), не требует значений вообще — вставляется одна строка целиком
из дефолтов:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Value(x => x.Name, SqlDefault.Value).Insert();

// все колонки — Identity/Computed:
session.CreateInsertBuilder<AuditRow>().Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (default)

insert into audit_row default values
```

Строка «только дефолты» использует нативную форму провайдера (`DEFAULT VALUES` у PostgreSQL,
SQL Server и SQLite; `() VALUES ()` у MySQL/MariaDB). Запись `DEFAULT` как значения не выражается
в SQLite (вместо этого опустите колонку — применится тот же дефолт), а ClickHouse не поддерживает
ни одну из форм; в обоих случаях бросается `NotSupportedException`. `SqlDefault.Value` также
работает как член проекции в `Values(source, mapping)`.

Объявление того, _какой_ дефолт у колонки, — это отдельный вопрос от его использования при вставке.
`[ColumnDefault("7")]` (или fluent-вызов `.ColumnDefault("7")`) записывает объявленное SQL-выражение
`DEFAULT` как данные отображения, доступные через
[`IPropertyMetadata.DefaultExpression`](xref:NextORM.Core.IPropertyMetadata.DefaultExpression): `null`,
когда ничего не объявлено, и заданный текст (`"7"`, `"NULL"`, `"CURRENT_TIMESTAMP"`), когда объявлено, —
так явный `DEFAULT NULL` остаётся отличимым от отсутствия объявления. nextorm не генерирует DDL и
никогда не вычисляет и не рендерит этот текст, а объявление не меняет поведение вставки выше:
дефолт базы данных по-прежнему применяется опусканием колонки либо маркером `SqlDefault.Value` там,
где провайдер его рендерит. Сгенерированный/скаффолд-код может издавать атрибут, когда каталог объявляет
дефолт, и не издавать ничего, когда дефолта нет.

## Шардированные сущности

Шардированная сущность пишется в бакет, в который хешируется её shard key: бакет читается из значений
экземпляра, поэтому statement называет таблицу этого бакета и выполняется на его шарде. Один `INSERT`
называет одну таблицу бакета, поэтому многострочный `Values(...)` обязан оставаться внутри **одного**
бакета — строки разных бакетов отклоняются до SQL. Сгруппируйте их заранее или передайте ключ явно:

```csharp
foreach (var entitiesPerBucket in session.GroupByBucket(orders))
    session.CreateInsertBuilder<Order>().Values(entitiesPerBucket.Rows).Insert();

// экземпляра нет — ключ передаётся напрямую
session.CreateInsertBuilder<Order>().WithShardKey(tenant).Value(x => x.Id, 1).Insert();
```

Чтобы вставить смешанный список одним вызовом, `ValuesAcrossBuckets(rows)` сам группирует строки по
бакетам, а `InsertAcrossBucketsAsync(parallelism, cancellationToken)` выполняет по одному `INSERT` на
бакет — последовательно внутри шарда, параллельно между шардами в пределах лимита параллелизма — и
возвращает общее число вставленных строк:

```csharp
var inserted = await session.CreateInsertBuilder<Order>()
    .ValuesAcrossBuckets(orders)
    .InsertAcrossBucketsAsync(parallelism: 4, cancellationToken);  // синхронный близнец: InsertAcrossBuckets(...)
```

Межшардовой атомарности нет: если вставка бакета отказала, оставшиеся бакеты этого шарда пропускаются,
остальные шарды всё равно выполняются, а бросается первая ошибка. См.
[«Работа по бакетам и шардам»](35-sharding-and-horizontal-partitioning.md#работа-по-бакетам-и-шардам).

У column-only вставки нет экземпляра для маршрутизации, и она падает, пока не передан ключ; то же с
`Insert()` для сущности, у которой все колонки генерируемые. Бакеты, их физические имена и правила
fan-out описаны в разделе
[«Шардирование и горизонтальное партиционирование»](35-sharding-and-horizontal-partitioning.md).

## Модифицирующий CTE (PostgreSQL)

PostgreSQL — единственный поддерживаемый провайдер, принимающий модифицирующую инструкцию как тело CTE
(`WITH <имя> AS (<INSERT|UPDATE|DELETE> ... RETURNING ...)`); гейтится
[`SupportsDataModifyingCtes`](xref:NextORM.Core.ISqlDialect.SupportsDataModifyingCtes). Начните scope с
перегрузки `With(имя, insert)`, `With(имя, update)` или `With(имя, delete)`: каждая принимает
возвращающую строки мутацию и возвращает
[`MutationCteQuery<TResult>`](xref:NextORM.Core.MutationCteQuery`1), типизированный по проекции
`RETURNING`. Возвращённые строки читаются через `From(имя)` (типизированно):

```csharp
var rows = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.Id, x.Total }))
    .From("ins")
    .Where(r => r.Total > 0)
    .Select(r => new { r.Id })
    .ToList();
```

```sql
-- PostgreSQL
with ins as (insert into orders (customer_id) values (@p0) returning id, total) select id
 from ins as "t1"
 where (t1.total > 0)
```

`From(имя)` читает `RETURNING`-колонки мутации полным набором операторов — фильтр, join, агрегат,
сортировка и пагинация — а проекция может их переименовывать (`Returning(x => new { x.Total })` читается
обратно как `r.Total`). [`FromTable`](xref:NextORM.Core.MutationCteQuery`1.FromTable(System.String)) читает
соседний read-CTE как обычный источник [`TableAlias`](xref:NextORM.Core.TableAlias):

```csharp
var rows = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.Id }))
    .With("src", dataSession.From<IOrder>().Select(x => new { x.Total }))
    .FromTable("src")
    .Select(t => new { total = t["Total"].AsInt })
    .ToList();
```

```sql
-- PostgreSQL
with ins as (insert into orders (customer_id) values (@p0) returning id), src as (select total
 from orders) select Total
 from src
```

> Строки, вставленные модифицирующим CTE, **не** видны другим CTE той же инструкции: PostgreSQL
> выполняет под-инструкции параллельно на одном снимке. Читайте их через `From(имя)` или в отдельной
> инструкции.

Тело может быть `VALUES`-insert или `INSERT ... SELECT` (`Values(source, mapping)` сочетается с
`Returning`); объявленные источником CTE отбрасываются, так как уже объявлены внешним `WITH`. Объявляйте
read-CTE первыми, чтобы мутация могла на них ссылаться: `CteQuery.With(имя, insert)` добавляет
модифицирующий CTE **после** уже собранных read-CTE, поэтому его тело может их читать:

```csharp
var scope = dataSession.With("src",
    dataSession.From<ICustomer>().Where(c => c.Active).Select(c => new { c.Id }));

var rows = scope
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Values(scope.From("src"), a => new { CustomerId = a.GetInt32("Id") })
        .Returning(x => new { x.Id }))
    .From("ins")
    .Select(r => new { r.Id })
    .ToList();
```

```sql
-- PostgreSQL
with src as (select id
 from customers
 where active), ins as (insert into orders (customer_id) select Id
 from src returning id) select id
 from ins as "t1"
```

Модифицирующий CTE может также питать главный `INSERT ... SELECT`: `WITH` поднимается перед `INSERT`
(PostgreSQL требует модифицирующую инструкцию на верхнем уровне):

```csharp
var source = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.CustomerId }))
    .From("ins");

dataSession.CreateInsertBuilder<IOrder>()
    .Values(source, r => new { r.CustomerId })
    .Insert();
```

```sql
-- PostgreSQL: WITH поднимается перед главным INSERT
with ins as (insert into orders (customer_id) values (@p0) returning customer_id) insert into orders (customer_id) select "CustomerId"
 from ins as "t1"
```

Телом CTE может быть и `UPDATE` или `DELETE` (`With(имя, update)` / `With(имя, delete)`); у этих тел свои
инструкции, поэтому они показаны вместе с ними — [Изменение данных (UPDATE)](19-update-statement.md) и
[Изменение данных (DELETE)](18-delete-statement.md).

Инструкция, в `WITH` которой есть модифицирующий CTE, никогда не попадает в кэш планов (она имеет
побочный эффект). Остальные провайдеры отклоняют модифицирующее тело CTE с `NotSupportedException`, так
как их тело CTE обязано быть `SELECT`. Общие (read) CTE — в [Общих табличных выражениях](10-cte.md).

## Получение сгенерированного ключа

Чтобы получить сгенерированный ключ, выберите терминал в зависимости от источника значения. Каждый
возвращает [`InsertReturningBuilder<TEntity,TResult>`](xref:NextORM.Core.InsertReturningBuilder`2);
результат читается через `Single()` или `ToList()` (см. [Возврат вставленных строк](#возврат-вставленных-строк)):

| Терминал | Что выбирает | Требует |
|---|---|---|
| `ReturningIdentity(x => x.Id)` | колонку, указанную селектором | колонка объявлена `Identity`; у провайдера есть `RETURNING`/`OUTPUT` |
| `ReturningIdentity<long>()` | скалярную identity-функцию провайдера | `ISqlDialect.SupportsIdentityFunction` |
| `ReturningKey<long>()` | ключевую колонку из метаданных | у сущности есть ключ; `RETURNING`/`OUTPUT` или фолбэк на identity-функцию |

Используется нативная форма провайдера:

| Провайдер | Селектор колонки / ключ | Identity-функция |
|---|---|---|
| SQLite | `INSERT ... RETURNING id` | `SELECT last_insert_rowid()` |
| libSQL | `INSERT ... RETURNING id` | `SELECT last_insert_rowid()` |
| PostgreSQL | `INSERT ... RETURNING id` | `SELECT lastval()` |
| SQL Server | `OUTPUT inserted.id` | `SELECT SCOPE_IDENTITY()` (тот же батч, что и вставка) |
| MySQL / MariaDB | фолбэк `SELECT LAST_INSERT_ID()` | `SELECT LAST_INSERT_ID()` |
| ClickHouse | невыразимо | невыразимо |
| In-memory | невыразимо | невыразимо (только чтение) |

```csharp
long fromColumn = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningIdentity(x => x.Id)
    .Single();

long fromFunction = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningIdentity<long>()
    .Single();

long fromMetadata = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningKey<long>()
    .Single();
```

```sql
-- PostgreSQL
-- ReturningIdentity(x => x.Id) и ReturningKey<long>() называют колонку:
insert into simple_entity (name) values (@p0) returning id
-- ReturningIdentity<long>() дописывает identity-функцию провайдера в том же батче:
insert into simple_entity (name) values (@p0); select lastval()
```

* `ReturningIdentity(selector)` требует, чтобы выбранная колонка была объявлена `Identity`; `ReturningKey<TKey>()`
  резолвит ключ из метаданных (`[Key]`, `.Key()` или конвенция `Id`/`<Type>Id`) и отклоняет сущность без ключа
  или с несколькими ключами.
* Там, где у провайдера нет `RETURNING`/`OUTPUT` (MySQL/MariaDB), identity-колонка откатывается на
  `LAST_INSERT_ID()`; не-identity ключ отклоняется `NotSupportedException`, а не возвращает неверное значение.
* `ReturningIdentity<TKey>()` не называет колонку: она дописывает identity-функцию провайдера к вставке в том же
  батче, поэтому на SQL Server `SCOPE_IDENTITY()` остаётся корректным при триггерах. Там предпочитайте селекторную
  форму.
* ClickHouse и in-memory провайдер бросают `NotSupportedException`.

## Возврат вставленных строк

Помимо одного сгенерированного ключа `Returning()` материализует строки, которые реально записала БД -
включая identity- и computed-колонки - через нативную форму `RETURNING`/`OUTPUT` провайдера, без
второго `SELECT`:

```csharp
var row = session.CreateInsertBuilder<Order>()
    .Value(x => x.Name, "a")
    .Returning()
    .Single();                        // Order с сгенерированным Id

var projected = session.CreateInsertBuilder<Order>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .Single();                        // анонимный { Id, Name }

var rows = session.CreateInsertBuilder<Order>()
    .Values([o1, o2])
    .Returning()
    .ToList();                        // IReadOnlyList<Order>, по элементу на строку
```

* `Returning()` возвращает всю mapped-сущность; `Returning(projection)` - спроецированную форму.
  Проекция может быть identity, одним mapped-свойством, анонимным типом, позиционным конструктором
  или member-init и может ссылаться только на mapped-свойства.
* Терминалы: `Single()`/`SingleAsync()` рассчитаны на одну строку и бросают
  `InvalidOperationException` на батче; `ToList()`/`ToListAsync()` работают
  и для одной, и для батча и возвращают `IReadOnlyList<TResult>`.
* Строки материализуются тем же конвейером проекций, что и запрос: форма сущности возвращает сущность,
  форма проекции - её форму.
* `ToSql()` рендерит statement - включая список `RETURNING`/`OUTPUT` - без выполнения.

| Провайдер | Форма | Поддержка |
|---|---|---|
| SQLite | `INSERT ... RETURNING <cols>` (3.35.0+) | да |
| libSQL | `INSERT ... RETURNING <cols>` | да |
| PostgreSQL | `INSERT ... RETURNING <cols>` | да |
| SQL Server | `INSERT ... OUTPUT inserted.<cols>` (между списком колонок и `VALUES`) | да |
| MySQL | — | `NotSupportedException` |
| MariaDB | — (диалект на базе MySQL) | `NotSupportedException` |
| ClickHouse | — | `NotSupportedException` |
| In-memory | — (только чтение) | `NotSupportedException` |

**Порядок.** Строки приходят в порядке result-set, но ни один провайдер не гарантирует, что этот
порядок совпадает с порядком входных строк при мульти-вставке (SQLite документирует порядок как
произвольный). Считайте `ToList()` неупорядоченным множеством и не полагайтесь на
соответствие `rows[i]` входу `i`.

**Интерфейсные сущности.** Если провайдер поддерживает возврат вставленных строк, `Returning()`
может вернуть всю строку как [интерфейсную сущность со сгенерированной реализацией](../getting-started/03-entities-and-metadata.md#запросите-интерфейсную-сущность).
Если нужны только отдельные столбцы, используйте проекцию, например `Returning(x => new { x.Id, x.Name })`.

### Пропуск конфликтующих строк в PostgreSQL

Вызовите `OnConflictDoNothing()` на билдере вставки, чтобы PostgreSQL пропускал конфликтующие
строки, в том числе при конкурентной вставке. Метод работает с многострочным `VALUES` и с
источником `INSERT ... SELECT`:

```csharp
var inserted = session.CreateInsertBuilder<Order>()
    .Values([o1, o2])
    .OnConflictDoNothing()
    .Returning(x => new { x.Id, x.Name })
    .ToList();
```

`Returning()` и `Returning(projection)` включают только строки, вставленные этим оператором.
Используйте `ToList()` или `ToListAsync()`, чтобы получить пустой результат, если конфликтуют
все строки. Чтобы передать вставленные строки следующему оператору на сервере, используйте
вставку с `Returning()` как модифицирующий CTE.

## Явный возврат образов строки в PostgreSQL 18

При обычной вставке новой строки в PostgreSQL 18 используйте [raw SQL](14-raw-sql.md) с `INSERT ... RETURNING old.column, new.column`. Прежней строки нет, поэтому `old.column` возвращает SQL NULL. Образ `new` содержит вставленные значения. Сопоставьте прежнее значение со свойством, допускающим `null`. Обычный `Returning` билдера по-прежнему возвращает вставленные значения. Raw SQL не применяет глобальные фильтры NextORM: задайте необходимые ограничения в команде и передайте значения через `ProcedureParameter`:

```csharp
using var result = context.ExecuteRaw(
    "INSERT INTO orders (id, amount) VALUES (@id, @amount) " +
    "RETURNING old.amount AS before_amount, new.amount AS after_amount",
    new ProcedureParameter("id", 1), new ProcedureParameter("amount", 15));
var images = result.Read<InsertImages>();
```

```csharp
public sealed class InsertImages
{
    [System.ComponentModel.DataAnnotations.Schema.Column("before_amount")]
    public int? BeforeAmount { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.Column("after_amount")]
    public int AfterAmount { get; set; }
}
```

## Запись изменённых строк в таблицу (`OUTPUT INTO`)

SQL Server умеет записывать изменённые строки в существующую таблицу вместо (или в дополнение к)
возврату клиенту, через форму `OUTPUT ... INTO <target>(columns)`. Начните с returning-билдера и
вызовите `OutputInto(targetTable)`:

```csharp
// записать вставленные строки в audit_log; клиенту ничего не возвращается
var written = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputInto("audit_log")
    .Execute();                       // int: число затронутых строк

// записать в audit_log и вернуть те же строки клиенту (второй OUTPUT)
var rows = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputIntoThenOutput("audit_log")
    .ToList();                        // IReadOnlyList<{ Id, Name }>
```

```sql
-- SQL Server
insert into simple_entity (name) output inserted.id, inserted.name into audit_log (id, name) values (@p0)

insert into simple_entity (name) output inserted.id, inserted.name into audit_log (id, name) output inserted.id, inserted.name values (@p0)
```

* `OutputInto(...)` возвращает [`OutputIntoBuilder`](xref:NextORM.Core.OutputIntoBuilder),
  у которого единственные терминалы — `Execute()`/`ExecuteAsync()` (число затронутых строк) и `ToSql()`.
  Строковых терминалов нет, так как клиенту ничего не приходит.
* `OutputIntoThenOutput(...)` возвращает обычный returning-билдер, поэтому `Single()`/`ToList()` работают:
  инструкция несёт и клаузу `INTO`, и клиентский `OUTPUT`.
* Целевая таблица должна уже существовать, а её колонки — иметь те же имена, что и выбранные
  выходные колонки (список выбранных колонок переиспользуется как список колонок цели); имя цели и
  колонки квотируются как любые другие идентификаторы.
* Те же два метода доступны на returning-билдерах `UPDATE` и `DELETE` (для `DELETE` удалённая строка
  читается через алиас `deleted`). Пустое имя цели или форма identity-функции (`ReturningIdentity<TKey>()`,
  не выбирающая колонку) бросают исключение.

### Запись в табличную переменную (`OutputIntoTableVariable`)

Целью может быть и **табличная переменная**, объявленная в том же батче. Вызовите
`OutputIntoTableVariable(variableName, columnDefinitions)` вместо `OutputInto`: nextorm отправит
объявление, DML и чтение одним батчем, поэтому переменная ещё в области видимости, когда строки
читаются:

```csharp
var sql = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
    .ToSql();
```

```sql
-- SQL Server (один батч)
declare @t table (id bigint, name nvarchar(100)); insert into simple_entity (name) output inserted.id, inserted.name into @t (id, name) values (@p0); select id, name
 from @t
```

Тот же метод доступен на returning-билдерах `UPDATE` и `DELETE` (для `DELETE` удалённая строка
читается через алиас `deleted`) и привязан к мутации так же, как `OutputInto`.

* `variableName` должно быть «голым» именем табличной переменной: `@`, затем буква или подчёркивание,
  затем буквы, цифры и подчёркивания (`@[A-Za-z_]\w*`). Идентификатор в скобках или кавычках (`[@t]`,
  `"@t"`) — это существующая таблица, а не переменная, и отклоняется с `ArgumentException`; так же
  отклоняются имя без ведущего `@` и пустое/`null` объявление.
* `columnDefinitions` — **предоставляемый вызывающим доверенный** текст тела `DECLARE @t TABLE (...)`.
  Он подставляется в SQL дословно и **не** является параметром, **не** проверяется и **не**
  экранируется — никогда не передавайте туда пользовательский ввод. Объявленные колонки — обычные
  колонки хранения: nextorm не копирует из источника маркеры `IDENTITY`, `COMPUTED` или `DEFAULT`,
  поэтому сгенерированное значение identity просто сохраняется в обычную объявленную колонку.
* Выбранные выходные колонки переиспользуются как список колонок цели и чтения, поэтому объявленные
  колонки должны иметь те же имена и совместимые типы. Чтение выбирает ровно эти mapped-колонки —
  никогда не `SELECT *`.
* Порядок строк не гарантируется: строки приходят в том порядке, в каком их записал движок, поэтому
  считайте результат чтения неупорядоченным множеством.
* `OutputIntoTableVariable(...)` возвращает тот же [`OutputIntoBuilder`](xref:NextORM.Core.OutputIntoBuilder),
  что и `OutputInto`, с теми же терминалами `Execute()`/`ExecuteAsync()` (число затронутых строк DML)
  и `ToSql()` — строковых терминалов нет. Финальный `SELECT` батча — это то, что читает «сырое»
  исполнение; `Execute()` отбрасывает этот набор строк, а само чтение не даёт хендла
  `@@ROWCOUNT`/числа затронутых строк.
* Только SQL Server реализует `ISqlDialect.SupportsOutputInto`; остальные провайдеры бросают
  `NotSupportedException` при рендере инструкции.

Три формы различаются тем, куда попадают изменённые строки и что доходит до клиента:

| Форма | Цель | Что возвращается клиенту | Терминалы |
|---|---|---|---|
| `OutputInto(targetTable)` | Существующая таблица, которая уже должна быть | Ничего | `Execute()`/`ExecuteAsync()` (число затронутых строк), `ToSql()` |
| `OutputIntoThenOutput(targetTable)` | Существующая таблица | Изменённые строки (второй `OUTPUT`) | `Single()`/`ToList()`/… плюс `ToSql()` |
| `OutputIntoTableVariable("@t", definitions)` | Табличная переменная, объявленная в том же батче | Строки чтения финального `SELECT`, видимые «сырому» исполнению (`Execute()` их отбрасывает) | `Execute()`/`ExecuteAsync()` (число затронутых строк), `ToSql()` |

### Захват в рамках батча (`BatchBuilder.OutputIntoTableVariable`)

Fluent-форма выше принадлежит самой мутации: она объявляет переменную, пишет в неё изменённые строки
и добавляет автоматическое чтение `SELECT`, которое её терминалы затем отбрасывают. Когда захваченные
строки нужны **следующей инструкции того же батча** — чтобы отфильтровать, соединить, агрегировать или
вернуть их — зарегистрируйте захват на батче и постройте поверх него обычный запрос:

```csharp
public sealed class CapturedRow
{
    public long Id { get; set; }
    public string? Name { get; set; }
}

var batch = session.CreateBatchBuilder();

batch.OutputIntoTableVariable(
    session.CreateInsertBuilder<ISimpleEntity>()
        .Value(x => x.Name, name)
        .Returning(x => new CapturedRow { Id = x.Id, Name = x.Name }),
    "@t",
    "id bigint, name nvarchar(100)");

var rows = batch
    .Query(batch.FromOutput<CapturedRow>("@t")
        .Where(r => r.Id > minId)
        .OrderBy(r => r.Name)
        .Select(r => new CapturedRow { Id = r.Id, Name = r.Name }))
    .ToList();
```

```sql
-- SQL Server (один батч, один round trip)
declare @t table (id bigint, name nvarchar(100)); insert into simple_entity (name) output inserted.id, inserted.name into @t (id, name) values (@p0); select id, name
 from @t as [t1]
 where (t1.id > @b1_minId)
 order by t1.name
```

* **Одна перегрузка захвата на вид мутации.** `BatchBuilder.OutputIntoTableVariable(...)` принимает
  `InsertReturningBuilder<TEntity, TResult>`, `UpdateReturningBuilder<TEntity, TResult>`,
  `DeleteReturningBuilder<TEntity, TResult>` или `MergeReturningBuilder<TEntity, TResult>`; форма
  захваченной строки — это проекция `Returning(...)` мутации (`Returning()` захватывает всю
  mapped-сущность). `DELETE` читает удалённые строки через алиас `deleted`.
* **Видимость только внутри батча.** Табличная переменная существует только внутри объявившего её
  батча. `FromOutput<TResult>(name)` и `FromOutputTable(name)` принимаются только
  `Query`/`AddQuery` этого батча и только для захвата, зарегистрированного **раньше** на том же
  билдере. Чтение источника вне его батча отклоняется с `NotSupportedException`
  (`batch output source`) ещё до выделения команды; имя, не захваченное в этом батче, повторное имя
  захвата или мутация, привязанная к другому контексту, отклоняются с
  `InvalidOperationException`/`ArgumentException` при сборке батча.
* **Две формы источника.** `FromOutput<TResult>("@t")` — типизированный источник: `TResult` должен
  быть ровно типом проекции захвата (используйте именованный класс или record, а не анонимный тип), и
  работают обычные операторы — `Where`, `OrderBy`, `Join`, `GroupBy`, `Limit`. `FromOutputTable("@t")` —
  источник на [`TableAlias`](xref:NextORM.Core.TableAlias) (`t["id"].AsInt`), практичный выбор для
  анонимной проекции, соединения или агрегата.
* **Нет автоматического чтения и лишнего набора результатов.** Шаг захвата рендерит только
  `DECLARE @t TABLE (...); <мутация> OUTPUT ... INTO @t (...)`; чтением **является** сам составной
  запрос. Весь батч — захват плюс все составные запросы — один round trip к серверу (наивная форма,
  захват в реальную таблицу и затем `SELECT` из неё, требует двух).
* **Изоляция параметров по шагам.** Захваченные переменные каждого шага несут префикс `b{i}_`
  (`@b0_min`, `@b1_min`, …), поэтому одно и то же имя замкнутой переменной в двух шагах никогда не
  сливается в один placeholder; собственные связанные значения мутации продолжают единую
  последовательность `@p0…` на весь батч.
* **Порядок задаётся явно.** У табличной переменной нет собственного порядка: составной запрос
  возвращает строки в том порядке, в каком их выдаёт движок, если не добавить `OrderBy(...)`.
* **Определения колонок — доверенный SQL.** `columnDefinitions` подставляется в текст
  `DECLARE @t TABLE (...)` дословно и никогда не параметризуется и не проверяется; имена из объявления
  вызывающего переиспользуются как список колонок `INTO`, позиционно по порядку проекции мутации.
  Поэтому объявление должно совпадать с returning-проекцией **по позиции и количеству** (имя и
  совместимый тип на каждую колонку) — несовпадение это ошибка базы, а не клиентская диагностика.
  Никогда не передавайте туда пользовательский ввод.
* **Ограничения провайдеров и форм.** Только SQL Server реализует `ISqlDialect.SupportsOutputInto`;
  остальные провайдеры отклоняют захват с `NotSupportedException`, и мутация, проекция которой не даёт
  ни одной выходной колонки (беспараметрическая `ReturningIdentity<TKey>()`), отклоняется так же.
  PostgreSQL сохраняет свой маршрут
  [модифицирующий CTE](#модифицирующий-cte-postgresql) для чтения изменённых строк, и этот API его
  отклоняет. Для `MERGE` см. [захват в табличную переменную батча](21-merge-statement.md#захват-слитых-строк-только-в-батче)
  или [захват в существующую таблицу вне батча](21-merge-statement.md#захватить-слитые-строки-в-существующую-таблицу).

## Массовая вставка (bulk)

Запись целого набора — нативные bulk-пути, чанкинг, `Returning`, `IgnoreDuplicates` и `KeepIdentity` —
описана в отдельном гайде: [Массовая вставка](22-bulk-insert.md).

## Upsert и MERGE

Тот же билдер пишет строки и через `MERGE`: переносимый **key upsert** (`OnKeys()` + `WhenMatchedUpdate()` + `WhenNotMatchedInsert()`, рендерится как `INSERT ... ON CONFLICT` / `ON DUPLICATE KEY` / `MERGE`) и общий **полный `MERGE`** с ветками `WHEN MATCHED`/`WHEN NOT MATCHED`, произвольными условиями, `THEN DELETE`/`THEN DO NOTHING` и `RETURNING`/`OUTPUT`. Оба стартуют с `session.CreateMergeBuilder<TEntity>()` и описаны в отдельном гайде:

- [Слияние данных (MERGE / upsert)](21-merge-statement.md)

При активном [глобальном фильтре запросов](../advanced/query-filters.md) переносимый **key upsert** через `ON CONFLICT` (PostgreSQL, SQLite) и `ON DUPLICATE KEY` (MySQL, MariaDB) **отказывает** с `NotSupportedException`, так как эти формы не могут нести предикат цели; `IgnoreFilters()` восстанавливает нативный upsert. Форма полного `MERGE` вместо этого фильтрует свою цель (см. [Изоляция цели записи](../advanced/query-filters.md#изоляция-цели-записи)).

## Просмотр SQL

[`ToSql()`](xref:NextORM.Core.InsertBuilder`1.ToSql) рендерит параметризованный SQL, который выполнил
бы обычный `Insert()`, не открывая соединение. Полезно для диагностики и SQL-generation тестов.

```csharp
var sql = session.CreateInsertBuilder<ISimpleEntity>().Value(x => x.Name, "a").ToSql();
// insert into simple_entity (name) values (@p0)
```

## Сводка по провайдерам

| Провайдер | `INSERT ... VALUES` | Сгенерированный ключ | Возврат строк | Примечание |
|---|---|---|---|---|
| SQLite | да | `RETURNING` (а также `last_insert_rowid()`) | да | |
| libSQL | да | `RETURNING` (а также `last_insert_rowid()`) | да | |
| PostgreSQL | да | `RETURNING` | да | |
| SQL Server | да | `OUTPUT inserted.<col>` | да | |
| MySQL | да | `LAST_INSERT_ID()` | — | общего `RETURNING` нет |
| MariaDB | да | `LAST_INSERT_ID()` | — | `RETURNING` (10.5+) не используется |
| ClickHouse | да (малые батчи) | — | — | массовая вставка — портируемый `INSERT ... VALUES`; ограничивайте `MaxBatchSize` |
| In-memory | — | — | — | контекст только для чтения; `NotSupportedException` |

Сам `INSERT ... VALUES` кросс-провайдерный и не гейтится: одно и то же API `CreateInsertBuilder<T>()` работает
на всех SQL-провайдерах. Отличается лишь форма возврата ключа, и провайдер, который её не выражает,
отклоняет `ReturningIdentity`/`ReturningKey` через `NotSupportedException`, а не генерирует некорректный SQL.
SQL Server дополнительно записывает изменённые строки в существующую таблицу через `OUTPUT INTO`, а
также в табличную переменную того же батча для следующей инструкции этого батча; см.
[Запись изменённых строк в таблицу](#запись-изменённых-строк-в-таблицу-output-into) и
[Захват в рамках батча](#захват-в-рамках-батча-batchbuilderoutputintotablevariable).

## Примечания и ограничения

* **Значения — параметры.** Константа, переданная в `Value(...)`, никогда не встраивается в SQL; она
  становится именованным параметром (`@p0`, `$p0`, ...), привязываемым при выполнении.
* **Перегрузки с `null`.** `Value(x => x.Name, null)` неоднозначен между перегрузкой значения и
  перегрузкой выражения-колонки; приведите литерал: `Value(x => x.Name, (string?)null)`.
* **Key upsert и полный `MERGE`** — key upsert через `ON CONFLICT`/`ON DUPLICATE KEY`/`MERGE`
  **реализован** (см. [Upsert (key merge)](21-merge-statement.md#upsert-key-merge)), а полный `MERGE` с ветками
  `WHEN MATCHED`/`WHEN NOT MATCHED`/`WHEN NOT MATCHED BY SOURCE` доступен на SQL Server и
  PostgreSQL 15+ (см. [Полный `MERGE`](21-merge-statement.md#полный-merge)). `INSERT ... SELECT` **реализован**
  (см. «Батч из запроса» выше). (Строка «только дефолты» **поддерживается**: см. [Запись значений](#запись-значений).)
* **Мутации не готовятся и не кладутся в кэш планов.** Оптимизация в nextorm нацелена только на
  read-only запросы (`PrepareBuffered`, неявный кэш планов, бенчмарки); мутация всегда рендерит и выполняет
  одну команду за вызов.
* **Число затронутых строк.** `Insert()`/`InsertAsync()` возвращают число строк, которое сообщает
  провайдер. ClickHouse для `INSERT ... VALUES` его не сообщает и возвращает `0`, хотя строка
  записана — не используйте счётчик для подтверждения вставки в ClickHouse.
* **Дробление большого батча.** `CreateInsertBuilder<T>()` пишет одно утверждение; для всего набора используйте
  [Массовая вставка](22-bulk-insert.md), включая необязательное дробление
  (`MaxBatchSize`/`MaxParameters`/`MaxSqlLength`) и нативные bulk-пути.
* **Глобальные фильтры запросов не добавляются в цель.** Фильтр, объявленный для типа сущности, никогда
  не добавляется в `INSERT`; вместо этого записываемые значения проверяются на соответствие активным
  фильтрам цели до выполнения, и нарушение бросает `QueryFilterException`. `IgnoreFilters` на билдере
  отключает их и от проверки. На key-upsert-провайдерах, которые не могут выразить предикат цели
  (`ON CONFLICT` / `ON DUPLICATE KEY`), активный фильтр заставляет upsert **отказать** с
  `NotSupportedException`; `IgnoreFilters()` восстанавливает его, а форма полного `MERGE` вместо этого
  фильтрует цель. См.
  [INSERT и MERGE (проверка)](../advanced/query-filters.md#insert-и-merge-проверка) и
  [Изоляция цели записи](../advanced/query-filters.md#изоляция-цели-записи).
* In-memory-провайдер только для чтения: `INSERT`/`UPDATE`/`DELETE` и полный `MERGE` бросают `NotSupportedException`; только key-upsert merge применяется к зарегистрированной последовательности в контексте.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DWR-001`](../features/index.md#dwr-001) | Вставка записи с явным ключом |
| [`DWR-008`](../features/index.md#dwr-008) | Возврат строк после вставки (`Returning`) |
| [`DWR-011`](../features/index.md#dwr-011) | Запись результата DML в таблицу (`OutputInto`) |

## См. также

- [Слияние данных (MERGE / upsert)](21-merge-statement.md)
- [Массовая вставка (bulk)](22-bulk-insert.md)
- [Глобальные фильтры запросов](../advanced/query-filters.md)
- [Ограничения и что вне области](../advanced/limitations.md)
- [Обзор провайдеров](../connecting-providers/overview.md)
- [Краткий справочник API](../advanced/api-reference.md)

## PostgreSQL 19: вставка или возврат существующей строки

Используйте `OnConflictDoSelect`, чтобы получить `Id` и `Email` аккаунта
одной командой: если такого `email` ещё нет, PostgreSQL вставит строку;
если аккаунт уже существует, вернёт его без обновления. Настройте диалект
PostgreSQL на версию 19 или новее и создайте уникальный индекс на `email`.

```csharp
var result = db.CreateInsertBuilder<Account>()
    .Value(a => a.Email, email)
    .Value(a => a.Enabled, true)
    .Returning(a => new { a.Id, a.Email })
    .OnConflictDoSelect(a => a.Email)
    .ToList();
```

Если `Account` сопоставлен с таблицей `account` и столбцами `id`, `email` и `enabled`, запрос выглядит так (`@p0` — `email`, `@p1` — `true`):

```sql
insert into account as t1 (email, enabled) values (@p0, @p1)
on conflict (email) do select
returning id, email;
```

В этом примере `Enabled` задаёт значение для новой строки. Если нужно
возвращать только активные существующие аккаунты, передайте вторым аргументом
`a => a.Enabled`: Nextorm добавит `WHERE t1.enabled`
к `DO SELECT`. Если у существующей строки `enabled` равен `false` или `NULL`,
`ToList()` вернёт пустой список. На вставку новой строки условие не влияет.

Режимы блокировки: `None`, `Update`, `NoKeyUpdate`, `Share` и `KeyShare`.
PostgreSQL может заблокировать существующую строку, даже если условие не
позволяет её вернуть. Nextorm отклоняет операцию для сущностей с глобальными
фильтрами, чтобы не раскрыть скрытую строку.

### PostgreSQL 9.5–18: `ON CONFLICT DO UPDATE`

Используйте [key upsert](21-merge-statement.md#upsert-key-merge): Nextorm
генерирует `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`. Для этого примера
объявите `Account.Email` ключом в метаданных Nextorm для `OnKeys()`, создайте
уникальный индекс на `email` в PostgreSQL и отметьте `Id` как `Identity`,
если его генерирует база:

```csharp
var result = db.CreateMergeBuilder<Account>()
    .Using(new Account { Email = email, Enabled = true })
    .OnKeys()
    .WhenMatchedUpdate((target, _) => new { Enabled = target.Enabled })
    .WhenNotMatchedInsert()
    .Returning(a => new { a.Id, a.Email })
    .ToList();
```

Для того же отображения таблицы SQL выглядит так:

```sql
insert into account (email, enabled) values (@p0, @p1)
on conflict (email) do update
set enabled = account.enabled
returning id, email;
```

При конфликте присваивание сохраняет текущее значение `enabled`, а `Returning`
возвращает строку. PostgreSQL выполняет `UPDATE` даже при присваивании того же
значения, поэтому могут сработать триггеры обновления.

Key upsert выполняет обновление при любом конфликте по `email`. Если нужно
пропустить обновление и не вернуть существующую строку при `enabled = false`
или `NULL`, выполните через [`ExecuteRaw`](14-raw-sql.md) вариант с условием `WHERE`:

```sql
insert into account as t1 (email, enabled) values (@p0, @p1)
on conflict (email) do update
set enabled = t1.enabled
where t1.enabled
returning id, email;
```

Передайте `email` в `@p0` и `true` в `@p1`. `ExecuteRaw` не применяет глобальные
фильтры Nextorm; если они нужны, явно задайте ограничения в SQL.
