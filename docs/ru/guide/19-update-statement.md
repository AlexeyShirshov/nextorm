# Изменение данных (UPDATE)

> Используйте `UPDATE`, когда нужно выбрать, какие колонки и строки изменить.
> Форма
> [`CreateUpdateBuilder<TEntity>()`](xref:NextORM.Core.DataSessionExtensions.CreateUpdateBuilder``1(NextORM.Core.IDataSession,System.Action{NextORM.Core.EntityMetadataBuilder{``0}}))
> задаёт колонки через `Set` и при необходимости отбирает строки через `Where`;
> расширение контекста
> [`Update<TEntity>(entity)`](xref:NextORM.Core.DataSessionExtensions.Update``1(NextORM.Core.IDataSession,``0))
> обновляет строку по объявленному ключу сущности. nextorm не отслеживает
> изменения и не предоставляет `SaveChanges`: каждый терминал выполняет одну
> команду.

**Что нужно знать:** [Изменение данных (INSERT)](17-insert-statement.md) · [Изменение данных (DELETE)](18-delete-statement.md) · [Сущности и метаданные](../getting-started/03-entities-and-metadata.md) · [Обзор провайдеров](../connecting-providers/overview.md)

## Обновление строк по предикату

[`CreateUpdateBuilder<TEntity>()`](xref:NextORM.Core.DataSessionExtensions.CreateUpdateBuilder``1(NextORM.Core.IDataSession,System.Action{NextORM.Core.EntityMetadataBuilder{``0}}))
возвращает [`UpdateBuilder<TEntity>`](xref:NextORM.Core.UpdateBuilder`1). Добавьте по одному `Set` на
записываемую колонку, затем `Where`, и завершите `Update()`/`UpdateAsync()`, чтобы получить число
затронутых строк:

Добавляйте `Where`, если нужно обновить только подходящие строки. Без этого условия обновляются все строки,
которые пропускают глобальные фильтры сущности (если они объявлены); используйте такой вызов, только если
действительно нужно обновить всю таблицу.

```csharp
var updated = session.CreateUpdateBuilder<ISimpleEntity>()
    .Set(x => x.Name, "renamed")
    .Set(x => x.Age, 42)
    .Where(x => x.Id == 1)
    .Update();

await session.CreateUpdateBuilder<ISimpleEntity>()
    .Set(x => x.Name, "renamed")
    .Where(x => x.Age > 10)
    .UpdateAsync(cancellationToken);
```

* `Set(column, value)` всегда привязывает значение как параметр, никогда не подставляет его в SQL.
* `Where` принимает те же выражения-предикаты, что и запрос (`From<T>().Where(...)`); повторный вызов
  объединяет предикаты через `and`. Захваченные переменные становятся параметрами, литералы
  подставляются дословно — как в `WHERE` запроса.
* `Update()`/`UpdateAsync()` возвращают число затронутых строк (`0`, если ничего не совпало). Если
  опустить `Where`, обновляются **все** строки таблицы, попадающие под [глобальные фильтры запроса](../advanced/query-filters.md)
  цели (если они объявлены), — как при чтении.
* `ToSql()` рендерит инструкцию, не открывая соединение.

## Присваивания

Правая часть `Set` — это значение, ссылка на колонку или выражение:

```csharp
// значение (параметр)
.Set(x => x.Name, "renamed")

// другая колонка той же строки
.Set(x => x.UpdatedAt, x => x.CreatedAt)

// произвольное выражение: другие колонки и захваченные значения
.Set(x => x.Counter, x => x.Counter + 1)
.Set(x => x.Total, x => x.Price * quantity)
```

Выражение рендерится тем же транслятором, что выражение `SELECT`/`WHERE`, поэтому может использовать
только mapped-колонки, захваченные значения и поддерживаемые скалярные функции. `Set(entity)`
записывает сразу все mapped-колонки сущности, кроме ключа, identity и computed:

```csharp
session.CreateUpdateBuilder<ISimpleEntity>()
    .Set(entity)
    .Where(x => x.Id == entity.Id)
    .Update();
```

Присваивание computed-колонки бросает `NotSupportedException`. Повторный `Set` для той же колонки
заменяет предыдущее присваивание.

## Обновление всех строк

В отличие от `DELETE`, который требует явного маркера `All()`, `UPDATE` без `Where` обновляет всю
таблицу:

```csharp
session.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Archived, true).Update();   // update simple_entity set archived = @p0
```

Если у сущности объявлены [глобальные фильтры запроса](../advanced/query-filters.md), предикат всё равно
применяется, поэтому `UPDATE` без `Where` затрагивает только отфильтрованные строки; вызовите
`IgnoreFilters()` на билдере, чтобы обновить нефильтрованный набор. См.
[UPDATE и DELETE (DML)](../advanced/query-filters.md#update-и-delete-dml).

## Глобальные фильтры запросов

[Глобальный фильтр запроса](../advanced/query-filters.md), объявленный для обновляемой сущности,
подмешивается в `WHERE` инструкции через `and` — в предикатной форме, в key-форме
(`WHERE <pk> = @p and <filter>`) и когда `Where` опущен. Строка, отсечённая фильтром, не обновляется.

[`UpdateBuilder<TEntity>`](xref:NextORM.Core.UpdateBuilder`1) и
[`UpdateJoinBuilder<TProjection>`](xref:NextORM.Core.UpdateJoinBuilder`1) предоставляют четыре перегрузки
`IgnoreFilters` (все, по типу сущности, по ключу фильтра, пересечение ключа и типа). Вызов хранит
состояние, а повторные вызовы накапливаются:

```csharp
session.CreateUpdateBuilder<Document>()
    .IgnoreFilters(["soft-delete"])   // оставляем фильтр тенанта, убираем soft-delete
    .Set(d => d.Archived, true)
    .Where(d => d.IsDeleted)
    .Update();
```

В multi-table `CreateUpdateJoinBuilder` фильтруются цель (первая таблица) и все источники соединений. `INSERT` и
`MERGE` не фильтруют свою цель. Полная матрица — в разделе
[UPDATE и DELETE (DML)](../advanced/query-filters.md#update-и-delete-dml).

## Обновление по ключу

Форма по ключу обновляет ровно строку, определяемую объявленным ключом сущности (`[Key]`/`.Key()`),
записывая все колонки, кроме ключа, identity и computed, и рендеря равенство по ключу параметром:

```csharp
session.Update(new SimpleEntity { Id = 1, Name = "renamed" });   // update simple_entity set name = @p0 where id = @p1
await session.UpdateAsync(new SimpleEntity { Id = 1, Name = "renamed" });
```

Тип сущности должен объявлять ключ; иначе вызов бросает `InvalidOperationException`.

## Шардированные сущности

Шардированный update берёт область из равенства по shard key в предикате либо из экземпляра в ключевой
форме; update без того и другого падает до SQL, вместо того чтобы писать в таблицу по умолчанию:

```csharp
session.CreateUpdateBuilder<Order>().Set(x => x.Total, 10m).Where(x => x.Tenant == tenant).Update();
session.Update(new Order { Id = 1, Total = 10m });   // по экземпляру
```

Чтобы выполнить тот же типизированный update в каждом бакете (или в выбранных бакетах), не разрешая
область каждого бакета вручную, разошлите его через `AcrossBuckets()` — он возвращает по одному
числу затронутых строк на бакет и сохраняет отображение, фильтры каждого бакета и предел
параллелизма между шардами. См.
[«Обновление строк по всем бакетам»](35-sharding-and-horizontal-partitioning.md#обновление-строк-по-всем-бакетам).

Таблица бакета, её шард и правила размещения описаны в разделе
[«Шардирование и горизонтальное партиционирование»](35-sharding-and-horizontal-partitioning.md).

## Возврат обновлённых строк

`Returning()` / `Returning(projection)` материализуют обновлённые строки через `RETURNING`/`OUTPUT`
провайдера, читаются через `Single()`/`ToList()`:

```csharp
var updated = session.CreateUpdateBuilder<ISimpleEntity>()
    .Set(x => x.Archived, true)
    .Where(x => x.Age > 10)
    .Returning(x => new { x.Id, x.Name })
    .ToList();

var one = session.CreateUpdateBuilder<ISimpleEntity>()
    .Set(x => x.Archived, true)
    .Where(x => x.Id == 1)
    .Returning()
    .Single();
```

`Returning()` возвращает всю сущность: класс или
[интерфейсную сущность со сгенерированной реализацией](../getting-started/03-entities-and-metadata.md#запросите-интерфейсную-сущность).
`Returning(x => ...)` возвращает проекцию (одно поле, анонимный тип или инициализатор свойств).
`Single()` бросает исключение, если не обновлено ни одной строки или обновлено больше одной.
`Returning` доступен только в форме по предикату: форма по ключу (`Update(entity)`) его не предоставляет.

Чтобы захватить обновлённые строки для следующей инструкции того же батча вместо возврата клиенту,
зарегистрируйте захват в рамках батча — колонки `inserted.*` **и есть** захваченные строки — и постройте
поверх него запрос через `FromOutput<TResult>`/`FromOutputTable`: см.
[Захват в рамках батча](17-insert-statement.md#захват-в-рамках-батча-batchbuilderoutputintotablevariable).
Только SQL Server.

## Возврат обоих образов строки в PostgreSQL 18

В PostgreSQL 18 отправьте явный `UPDATE ... RETURNING old.column, new.column` через [raw SQL](14-raw-sql.md), если нужны оба образа каждой затронутой строки. Передавайте значения через `ProcedureParameter`; пример читает два целочисленных столбца без NULL по псевдонимам в сопоставленный тип результата. PostgreSQL возвращает оба образа в рамках одного обновления. Существующий API билдера `Returning` по-прежнему возвращает значения целевой строки после обновления. Raw SQL не добавляет глобальные фильтры NextORM: укажите необходимые условия в команде:

```csharp
using var result = context.ExecuteRaw(
    "UPDATE orders SET amount = @amount WHERE id = @id " +
    "RETURNING old.amount AS before_amount, new.amount AS after_amount",
    new ProcedureParameter("amount", 15), new ProcedureParameter("id", 1));
var images = result.Read<UpdateImages>();
```

```csharp
public sealed class UpdateImages
{
    [System.ComponentModel.DataAnnotations.Schema.Column("before_amount")]
    public int BeforeAmount { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.Column("after_amount")]
    public int AfterAmount { get; set; }
}
```

## Обновление из join

[`CreateUpdateJoinBuilder()`](xref:NextORM.Core.DataSessionExtensions.CreateUpdateJoinBuilder``2(NextORM.Core.JoinedEntityBuilder{``0,``1}))
на join-запросе строит multi-table `UPDATE`, где target — **первая** таблица join, а значения `SET` могут
читать любую присоединённую таблицу:

```csharp
var updated = session.From<IOrder>()
    .Join<ICustomer>((o, c) => o.CustomerId == c.Id)
    .CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "priority")
    .Set(p => p.Item1.Total, p => p.Item1.Total + p.Item2.Credit)
    .Where(p => p.Item2.Tier == "gold")
    .Update();
```

```sql
-- PostgreSQL
update orders as "t1" set status = @p0, total = (t1.total + t2.credit) from customers as "t2" where t1.customer_id = t2.id and t2.tier = 'gold'
```

[`Set`](xref:NextORM.Core.UpdateJoinBuilder`1.Set``1(System.Linq.Expressions.Expression{System.Func{`0,``0}},``0))
выбирает колонку первой (`Item1`) таблицы; значение — константа или выражение, ссылающееся на любую
присоединённую таблицу (`p.Item2...`). `Where` фильтрует по всей проекции, а терминал —
`Update()`/`UpdateAsync()` (число затронутых строк) или `ToSql()`.

Multi-table `Returning()`/`Returning(projection)` доступен только на PostgreSQL
(`UPDATE ... FROM ... RETURNING`), на INNER-соединениях и для арностей 2–8. `Returning()` — эквивалент
`Returning(p => p)` — возвращает всю соединённую проекцию (`Projection<T1, ...>`): каждое returnable
mapped-свойство каждого item-слота, в порядке слотов, где `Item1` — цель обновления, а повторяющийся
CLR-тип остаётся различимым по слоту, поэтому self-join одной сущности сохраняет значения
`Item1`/`Item2` раздельно. Update возвращает значения цели после обновления. `Returning(p => new { ... })`
возвращает явную проекцию; возвращённые колонки получают детерминированные per-slot алиасы, а явные
проекции не меняются. Ни один вызов `Returning()` не добавляет список `RETURNING` неявно. Возвращаемый
item, чьё mapped-свойство — многоколоночный `Range<T>`, отклоняется, а обязательный член без соответствия
в форме соединённого источника отклоняется с указанием слота и члена. Работает и как обычный терминал, и
как тело модифицирующего CTE через `With(имя, update)`:

```csharp
var updated = session.From<IOrder>()
    .Join<ICustomer>((o, c) => o.CustomerId == c.Id)
    .CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "priority")
    .Where(p => p.Item2.Tier == "gold")
    .Returning(p => new { OrderId = p.Item1.Id, CustomerName = p.Item2.Name })
    .ToList();
```

```sql
-- PostgreSQL
update orders as "t1" set status = @p0 from customers as "t2" where t1.customer_id = t2.id and t2.tier = 'gold' returning t1.id as "OrderId", t2.name as "CustomerName"
```

Форма без параметров возвращает все returnable-колонки обоих слотов под детерминированными per-slot
алиасами (`__s1_*`, `__s2_*`, …):

```csharp
var whole = session.From<IOrder>()
    .Join<ICustomer>((o, c) => o.CustomerId == c.Id)
    .CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "priority")
    .Where(p => p.Item2.Tier == "gold")
    .Returning()          // эквивалент .Returning(p => p)
    .ToList();
```

Поддерживаются только INNER `Join`: условия join складываются в фильтр (или остаются `ON` join), поэтому
внешний join молча менял бы набор обновляемых строк — `LeftJoin`/`RightJoin`/`FullJoin`/`CrossJoin`
бросают `NotSupportedException`. PostgreSQL и SQLite рендерят `UPDATE ... FROM`, SQL Server —
`UPDATE <alias> ... FROM ... JOIN`, MySQL/MariaDB — `UPDATE ... JOIN ... SET`; ClickHouse и in-memory
бросают исключение.

Присоединяемой стороной может быть CTE: его объявление поднимается перед `UPDATE`, а целью остаётся
первая (физическая) таблица.

```csharp
var recent = session.With("recent", session.From<IOrder>().Where(o => o.Id > 1000).Select(o => new { o.Id }));

var updated = session.From<IOrder>()
    .Join(recent.From("recent"), (o, r) => o.Id == r.GetInt64("id"))
    .CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "priority")
    .Update();
```

```sql
-- PostgreSQL
with recent as (select id
 from orders where (id > 1000)) update orders as "t1" set status = @p0 from recent as "t2" where t1.id = t2.id
```

Это работает на каждом провайдере с `UPDATE ... FROM`/`JOIN`, в том числе когда CTE стоит на втором или
последующем join, и для рекурсивных CTE (SQL Server дописывает `OPTION (MAXRECURSION n)`). Два разных
объявления CTE с одинаковым именем по сторонам join отклоняются с `InvalidOperationException`: один
`WITH` не может связать одно имя с двумя определениями. См. [Common table expressions](10-cte.md).

## UPDATE как тело модифицирующего CTE (PostgreSQL)

На PostgreSQL возвращающий строки `UPDATE` может быть телом модифицирующего CTE: передайте его в
`With(имя, update)` и читайте обновлённые строки типизированно через `From(имя)`:

```csharp
var updated = dataSession
    .With("upd", dataSession.CreateUpdateBuilder<IOrder>()
        .Set(x => x.Total, 0)
        .Where(x => x.CustomerId == 7)
        .Returning(x => new { x.Id, x.Total }))
    .From("upd")
    .Select(r => new { r.Id, r.Total })
    .ToList();
```

```sql
-- PostgreSQL
with upd as (update orders set total = @p0 where customer_id = 7 returning id, total) select id, total
 from upd as "t1"
```

Соединённая форма работает так же — `With(имя, update)` над multi-table
`CreateUpdateJoinBuilder().Returning(...)`. Проекция `RETURNING` обязательна (мутация только с побочным эффектом вне
области охвата), и такая инструкция никогда не кэшируется. См. [Common table expressions](10-cte.md).

## Поддержка провайдерами

| Провайдер | `UPDATE ... SET ... WHERE` | `RETURNING` / `OUTPUT` | `UPDATE ... FROM` |
|---|---|---|---|
| PostgreSQL | да | `UPDATE ... RETURNING <cols>` | `UPDATE <target> AS t1 SET ... FROM ... WHERE ...` |
| SQL Server | да | `UPDATE ... OUTPUT inserted.<col> ...` (между `SET` и `WHERE`) | `UPDATE <alias> SET ... FROM <target> JOIN ...` |
| SQLite | да | `UPDATE ... RETURNING <cols>` | `UPDATE <target> AS t1 SET ... FROM ... WHERE ...` (3.33+) |
| libSQL | да | `UPDATE ... RETURNING <cols>` | `NotSupportedException` |
| MySQL | да | `NotSupportedException` | `UPDATE <target> JOIN ... SET <alias>.<col> = ...` |
| MariaDB | да | `UPDATE ... RETURNING <cols>` при явно настроенной версии сервера 13.0 или новее; иначе `NotSupportedException` | `UPDATE <target> JOIN ... SET <alias>.<col> = ...` |
| ClickHouse | `ALTER TABLE ... UPDATE ... SETTINGS mutations_sync = 1` (число затронутых строк не возвращает) | `NotSupportedException` | `NotSupportedException` |
| In-memory | `NotSupportedException` (только запросы) | `NotSupportedException` | `NotSupportedException` |

## Примечания и вне области

* `UPDATE` пишет только колонки, названные в `Set` — отслеживания изменений нет, поэтому «изменённые
  свойства» вывести нельзя.
* ClickHouse обновляет через `ALTER TABLE ... UPDATE`; мутация применяется синхронно
  (`SETTINGS mutations_sync = 1`), но число затронутых строк не возвращает, поэтому
  `Update()`/`UpdateAsync()` возвращают `0`. Движок требует предикат, поэтому `UPDATE` без `Where`
  рендерит `WHERE 1`.
* Оптимистичная конкурентность (`rowversion`) — это паттерн поверх этой поверхности, а не встроенный API:
  положите ожидаемый токен в `Where` и считайте `0` затронутых строк конфликтом. См.
  [Оптимистичная конкурентность и отслеживание изменений](26-optimistic-concurrency.md). Глобальные
  фильтры запросов учитываются (см. [Глобальные фильтры запросов](#глобальные-фильтры-запросов)).
* Контекст in-memory — только запросы: `Update`/`UpdateAsync` (как и любая другая запись) бросают
  `NotSupportedException`; запрашивайте собственные коллекции.
* `UPDATE` не подготавливается и не кэшируется планом — оптимизация nextorm нацелена только на
  read-only запросы (`PrepareBuffered`, неявный кэш планов, бенчмарки); мутация всегда рендерит и исполняет
  одну команду за вызов.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DWR-002`](../features/index.md#dwr-002) | Обновление константой по условию |
| [`DWR-006`](../features/index.md#dwr-006) | `UPDATE` по соединению (`CreateUpdateJoinBuilder`) |
| [`DWR-009`](../features/index.md#dwr-009) | Возврат строк после обновления (`Returning`) |

## См. также

- [Изменение данных (INSERT)](17-insert-statement.md)
- [Изменение данных (DELETE)](18-delete-statement.md)
- [Слияние данных (MERGE / upsert)](21-merge-statement.md)
- [Оптимистичная конкурентность и отслеживание изменений](26-optimistic-concurrency.md)
- [Фильтрация (WHERE)](03-filtering-where.md)
- [Ограничения и вне области](../advanced/limitations.md)
- [Обзор провайдеров](../connecting-providers/overview.md)
- [Справочник API](../advanced/api-reference.md)
