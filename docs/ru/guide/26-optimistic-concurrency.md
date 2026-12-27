# Оптимистичная конкурентность и отслеживание изменений

> В nextorm намеренно нет отслеживания изменений и identity map, поэтому конкурентность задаётся явно:
> положите ожидаемый токен в `Where` и считайте `0` затронутых строк конфликтом. Ниже — этот паттерн,
> чтение нового токена обратно, upsert с проверкой токена и тонкий слой отслеживания изменений поверх,
> если хочется эргономики `SaveChanges`.

**Предварительно:** [Изменение данных (UPDATE)](19-update-statement.md) · [Изменение данных (MERGE)](21-merge-statement.md) · [Транзакции](23-transactions.md) · [Сущности и метаданные](../getting-started/03-entities-and-metadata.md)

## Почему встроенного трекера изменений нет

Трекер изменений полезен, только когда фреймворк **владеет** загруженной сущностью. Он хранит экземпляр в identity map, запоминает исходные значения, обнаруживает изменения и превращает их в `UPDATE` в `SaveChanges`. nextorm не берёт на себя эту роль, а предоставляет явную поверхность запросов и DML ([Ограничения и что вне области](../advanced/limitations.md)):

* каждый терминал (`ToList`, `Update`, `Insert`, `Merge`, `Delete`, ...) выполняет ровно одну команду и
  возвращает её результат;
* загруженная строка — обычный POCO, которым владеет вызывающий код; контекст больше её не видит;
* нет ни identity map, ни снимка исходных значений, ни понятия «изменённых свойств».

Поскольку nextorm не хранит загруженную сущность, он не может запомнить значение токена при чтении и автоматически добавить проверку конкурентности. Для этого нужны два уже имеющихся примитива: предикат `WHERE`, сравнивающий токен, и число затронутых строк. Поэтому оптимистичная конкурентность здесь — **паттерн** поверх явного API, а не поставляемая библиотекой возможность `IfUnchanged`/`WithRefresh`.

## Колонка-токен

Для оптимистичной конкурентности нужно значение, меняющееся при каждой записи. Маппится как обычное
свойство; nextorm сравнивает его как любую другую колонку.

| Токен | Провайдер | Тип в C# | Замечания |
|---|---|---|---|
| версия `long` / `int` | все | `long Version { get; set; }` | управляется приложением; инкремент в том же утверждении |
| `rowversion` / `timestamp` | SQL Server | `byte[] Version { get; }` | управляется базой; помечается computed |
| `TIMESTAMP ... ON UPDATE CURRENT_TIMESTAMP` | MySQL / MariaDB | `DateTime Version { get; set; }` | управляется базой |
| `xmin` (системная колонка) | PostgreSQL | `uint Revision { get; set; }` | родной колонки rowversion нет; системная колонка маппится через `[Column("xmin")]` и помечается computed, `uint` — CLR-тип для `xid` |

```csharp
[SqlTable("orders")]
public interface IOrder
{
    [Key] long Id { get; }
    string Status { get; set; }
    long Version { get; set; }   // токен конкурентности, управляемый приложением
}
```

Токен, управляемый базой, приложение не записывает, поэтому помечайте его computed
(`[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` или `.Computed()`) — тогда `Set(entity)`
пропустит его автоматически.

Выбирайте паттерн по нужной операции:

| Ситуация | Паттерн |
|---|---|
| Обновить существующую строку и обнаружить устаревшую запись | У провайдеров, возвращающих число затронутых строк, добавьте ключ и исходный токен в `Where`; ноль затронутых строк считайте конфликтом. |
| Вернуть новый токен тем же утверждением | Используйте `Returning` у провайдера, который его поддерживает. |
| Строка может существовать или отсутствовать | Используйте `MERGE` с проверкой токена у провайдера с поддержкой условных веток. |
| Добавить поведение в стиле `SaveChanges` | Постройте пользовательский трекер на явных API обновления и батчей. |

## Проверка при UPDATE

Чтобы защитить запись, сохраните токен, прочитанный вместе со строкой, и укажите в `Where` и ключ, и этот исходный токен. В примере версия управляется приложением и увеличивается в том же SQL-утверждении; токеном, управляемым базой, только сравнивайте в `Where` и не задавайте его в `Set`:

```csharp
public sealed class ConcurrencyException(string message) : Exception(message);

var originalVersion = order.Version;

var affected = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Set(o => o.Version, o => o.Version + 1)          // переносимо: инкремент в SQL
    .Where(o => o.Id == order.Id && o.Version == originalVersion)
    .Update();

if (affected == 0)
    throw new ConcurrencyException($"Order {order.Id} was modified by someone else.");
```

```sql
-- PostgreSQL
update orders set status = @p0, version = version + 1 where (id = @p1 and version = @p2)
```

* `Where` — тот же транслятор предикатов, что и в `WHERE` запроса, поэтому `Version == originalVersion`
  связывает токен параметром, а не инлайнит в SQL.
* `Set(o => o.Version, o => o.Version + 1)` инкрементирует атомарно в базе — гонки read-modify-write в
  коде приложения нет.
* Уберите предикат по версии — и обновление станет *last write wins*.
* Для токена, управляемого базой, вообще не вызывайте `Set` (он computed); сравнивайте его только в `Where`.

`0` затронутых строк намеренно неоднозначен: строка могла быть удалена либо её токен изменился. Если
нужно различить эти случаи, сделайте один дополнительный `FirstOrDefault` по ключу.

## Чтение нового токена обратно

Успешное обновление меняет токен. Если провайдер умеет возвращать строки, запросите новое значение в том же утверждении:

```csharp
var row = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Set(o => o.Version, o => o.Version + 1)
    .Where(o => o.Id == order.Id && o.Version == order.Version)
    .Returning(o => new { o.Id, o.Version })          // UPDATE ... RETURNING / OUTPUT
    .Single();

order.Version = row.Version;                          // write-back во владении вызывающего кода
```

```sql
-- PostgreSQL / SQLite
update orders set status = @p0, version = version + 1 where (id = @p1 and version = @p2) returning id, version

-- SQL Server
update orders set status = @p0, version = version + 1 output inserted.id, inserted.version where (id = @p1 and version = @p2)
```

`Returning` доступен на PostgreSQL (`RETURNING`), SQLite (`RETURNING`, 3.35+) и SQL Server (`OUTPUT`),
только в форме с предикатом. MySQL/MariaDB и ClickHouse его отклоняют — там перечитайте строку (внутри
той же транзакции, если она есть), чтобы получить новый токен. Никакого «refresh» на стороне фреймворка
нет: nextorm не держит вашу сущность, поэтому возвращённое значение присваиваете *вы*, ровно как после
любого другого чтения.

## PostgreSQL `xmin`

В таблице PostgreSQL колонки `rowversion` нет, но у каждой строки есть системная колонка `xmin` —
транзакция, последней её записавшая. Сопоставьте её обычному свойству `uint` (`uint` — CLR-тип, в
который отображается `xid`), и отдельная колонка версии не понадобится:

```csharp
[SqlTable("orders")]
public interface IOrder
{
    [Key] long Id { get; }
    string Status { get; set; }
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    [Column("xmin")] uint Revision { get; set; }   // системная колонка, приложением не пишется
}
```

`xmin` управляется базой, поэтому свойство помечается computed
(`[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` или `.Computed()`) и никогда не вызывается `Set`;
с пометкой computed `.Set(entity)` его пропускает, и insert сущности не трогает колонку. Проверка и
write-back такие же, как для любого токена — сравните `Revision` в `Where` и прочитайте новое
значение через `Returning`:

```csharp
var affected = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Where(o => o.Id == order.Id && o.Revision == order.Revision)
    .Update();                                        // устаревший токен → 0 строк

// Ту же проверку и чтение назад можно объединить в одном утверждении:
var row = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Where(o => o.Id == order.Id && o.Revision == order.Revision)
    .Returning(o => new { o.Id, o.Revision })         // UPDATE ... RETURNING xmin
    .Single();

order.Revision = row.Revision;
```

```sql
-- PostgreSQL
update orders set status = @p0 where (id = @p1 and xmin = @p2) returning xmin
```

Обновление самоподдерживающееся: `xmin` — идентификатор транзакции, последней изменившей строку, поэтому
новое значение даёт только запись из другой транзакции (повторные записи в той же транзакции сохраняют
его), и в `SET` нечего инкрементировать.

`xmin` годится только как токен **сравнения на равенство**. Идентификаторы транзакций не монотонны,
поэтому никогда не сортируйте по `Revision` и не сравнивайте его через `<`/`>` — только
`Revision == original` в `Where`. `uint`-параметр сравнения/записи связывается как PostgreSQL `xid` —
32-битный идентификатор транзакции, подверженный переполнению (wraparound), поэтому отдельное значение
непрозрачно.

## Upsert с проверкой токена

Когда строка может существовать или нет, полный `MERGE` умеет атомарно вставить либо обновить и
отклонить устаревшее совпадение — на провайдерах, рендерящих условные ветки (SQL Server, PostgreSQL 15+):

```csharp
session.CreateMergeBuilder<IOrder>()
    .Using(order)                                     // сущность, батч или серверный запрос
    .OnKeys()
    .WhenMatched((t, s) => t.Version == s.Version)
    .ThenUpdate((t, s) => new { Status = s.Status })
    .WhenNotMatched().ThenInsert()
    .Merge();
```

Каждое присваивание при обновлении называет назначение и явную правую часть:
`.ThenUpdate((t, s) => new { Status = s.Status })`.

```sql
-- SQL Server
merge into orders as target using (values (@p0, @p1, @p2)) as source (id, status, version) on target.id = source.id when matched and target.version = source.version then update set target.status = source.status when not matched then insert (id, status, version) values (source.id, source.status, source.version);

-- PostgreSQL 15+
merge into orders as target using (values (@p0, @p1, @p2)) as source (id, status, version) on target.id = source.id when matched and target.version = source.version then update set status = source.status when not matched then insert (id, status, version) values (source.id, source.status, source.version)
```

* Ветка `WHEN MATCHED AND <токен>`, которая **не** сработала, оставляет существующую строку как есть —
  это *пропустить устаревшую*, а не *упасть на устаревшей*. Если нужна реакция, читайте число
  затронутых строк или проекцию `Returning`; для жёсткого «бросить при конфликте» используйте паттерн
  с `UPDATE` выше.
* Условная ветка (`WHEN MATCHED AND ...`) поддерживается только на SQL Server и PostgreSQL 15+;
  SQLite/MySQL/MariaDB поддерживают лишь key upsert и отклоняют общий `MERGE`. См.
  [MERGE](21-merge-statement.md).

## Свой трекер изменений

В этом примере отслеживается только `Status`. `Load` сохраняет сущность, исходный статус и версию. `SaveChanges` сравнивает текущий статус со снимком, выполняет защищённые обновления одним батчем, а затем перечитывает версии, чтобы обнаружить отсутствующую строку или устаревший токен и обновить снимок. Даже трекер для одного типа сущности может отправить записи **одним батчем**, а не отдельным round trip на каждую строку:

```csharp
public sealed class OrderVersion
{
    public long Id { get; set; }
    public long Version { get; set; }
}

public sealed class OrderTracker
{
    private readonly IDataSession _ctx;
    private readonly Dictionary<long, (IOrder Entity, long Version, string Status)> _original = new();

    public OrderTracker(IDataSession session) => _ctx = session;

    public List<IOrder> Load()
    {
        var rows = _ctx.From<IOrder>().ToList();
        foreach (var row in rows)
            _original[row.Id] = (row, row.Version, row.Status);   // снимок
        return rows;
    }

    public int SaveChanges()
    {
        var changed = _original
            .Where(x => x.Value.Entity.Status != x.Value.Status)  // обнаружение изменений
            .ToArray();
        if (changed.Length == 0)
            return 0;

        var batch = _ctx.CreateBatchBuilder();
        foreach (var (id, (entity, version, _)) in changed)
            batch.Update(_ctx.CreateUpdateBuilder<IOrder>()
                .Set(o => o.Status, entity.Status)
                .Set(o => o.Version, o => o.Version + 1)
                .Where(o => o.Id == id && o.Version == version));

        var ids = changed.Select(x => x.Key).ToArray();
        var result = batch
            .AddQuery(_ctx.From<IOrder>()
                .Where(o => ids.Contains(o.Id))
                .Select(o => new OrderVersion { Id = o.Id, Version = o.Version }))
            .Execute();

        var updated = result.Read<OrderVersion>().ToDictionary(r => r.Id);
        foreach (var (id, (entity, version, _)) in changed)
        {
            // строки нет → удалена; токен не изменился → UPDATE не нашёл совпадения
            if (!updated.TryGetValue(id, out var row) || row.Version == version)
                throw new ConcurrencyException($"Order {id} was modified or deleted.");
            _original[id] = (entity, row.Version, entity.Status);   // новый снимок
        }
        return changed.Length;
    }
}
```

* По одному `UPDATE ... WHERE id = @p AND version = @v` на изменённую строку плюс читающий
  `SELECT` уходят одним батчем — один round trip на одной сессии
  ([Выполнение утверждений одним батчем](25-sql-batch.md)).
* `BatchBuilder.Execute` требует хотя бы один результат-несущий запрос, поэтому чтение назад здесь
  не опционально. Оно же делает проверку построчной: `RecordsAffected` — один суммарный счётчик
  драйвера на весь батч, поэтому по нему видно лишь, что конфликт был, но не в какой строке.
* Отсутствующая в результате строка была удалена, а строка, у которой токен всё ещё равен исходному,
  не прошла свой `WHERE`. Новые токены записываются в снимок, чтобы следующий `SaveChanges` того же
  трекера начинал с актуальных значений.
* Батчевый путь требует `ISqlDialect.SupportsBatch` — PostgreSQL, SQL Server, SQLite, MySQL и MariaDB.
  ClickHouse и in-memory-контекст отклоняют батчи, поэтому там оставляйте построчный цикл (один
  `Update()` на изменённую строку).

Оберните `SaveChanges` в транзакцию, чтобы конфликт откатывал всю единицу работы целиком:

```csharp
await using var tx = await ((ITransactionManager)session).BeginTransactionAsync();
try
{
    tracker.SaveChanges();
    await tx.CommitAsync();
}
catch
{
    await tx.RollbackAsync();
    throw;
}
```

Чтобы обобщить, сравнивайте не одно поле, а все отображённые свойства — `DataSessionCache.Metadata[typeof(T)].Properties`
отдаёт маппинг ([`IPropertyMetadata`](xref:NextORM.Core.IPropertyMetadata)), — либо сгенерируйте
типизированный трекер генератором исходников. nextorm намеренно останавливается на примитивах: identity
map, ленивая загрузка, упорядочивание в `SaveChanges` и модель «изменённых свойств» — вне области
([Ограничения и что вне области](../advanced/limitations.md)).

## Поддержка провайдерами

| Провайдер | Проверка токена (`WHERE` + число строк) | `RETURNING` / `OUTPUT` у `UPDATE` | Условная ветка `MERGE` |
|---|---|---|---|
| PostgreSQL | да | `RETURNING` | да (15+) |
| SQL Server | да | `OUTPUT` | да |
| SQLite | да | `RETURNING` (3.35+) | — (только key upsert) |
| MySQL / MariaDB | да | — | — (только key upsert) |
| ClickHouse | предикат обязателен; `UPDATE` **не** возвращает число затронутых строк | — | — |
| In-memory | — (только запросы) | — | — |

ClickHouse — заметное исключение: `ALTER TABLE ... UPDATE` не возвращает число затронутых строк, поэтому
тест `0 == конфликт` там неприменим. Чтобы обнаружить конкуренцию, используйте токен в `SET`-выражении,
совпадающий только с ожидаемым значением, либо перечитывайте строку.

## См. также

- [Изменение данных (UPDATE)](19-update-statement.md)
- [Изменение данных (MERGE)](21-merge-statement.md)
- [Транзакции](23-transactions.md)
- [Выполнение утверждений одним батчем](25-sql-batch.md)
- [Изменение данных (INSERT)](17-insert-statement.md)
- [Изменение данных (DELETE)](18-delete-statement.md)
- [Ограничения и что вне области](../advanced/limitations.md)
