# Runtime mapping variant (вариант сопоставления)

Используйте вариант маппинга, если один класс сущности может обращаться к нескольким физическим местам,
а приложение выбирает нужное: отдельная база для каждого арендатора, таблица `orders` для каждого
арендатора в одной базе (`orders_acme`, `orders_beta`) или схема для каждого арендатора. Таблица, схема
и даже имена колонок могут зависеть от того, кто обращается к данным.

Обычные альтернативы хуже. Сгенерированный класс на арендатора размножает модель и миграции; имя,
задаваемое в каждом вызове, размазывает одно решение по коду и ломается, как только join смешивает два
источника; глобальное переименование не обслуживает двух арендаторов из одного процесса. NextORM
оставляет один отображённый класс, а слой имён делает **поиском во время выполнения**, поэтому один и тот
же `Order` рендерит `orders_acme` для одного вызывающего и `orders_beta` для другого на том же соединении.

Этот поиск и есть *вариант сопоставления* (mapping variant): ключ, который слой маппинга превращает в имя
таблицы, схему, имена колонок и префикс параметров.

## Термины

| Термин | Значение |
| --- | --- |
| [`MappingVariant`](xref:NextORM.Core.MappingVariant) | `readonly record struct` вокруг nullable-строки-ключа. Это значение передаётся, хранится и сравнивается. |
| Ключ | То, что приложение кладёт внутрь варианта. Здесь — slug арендатора (`acme`), в [шардировании](35-sharding-and-horizontal-partitioning.md) — номер бакета. Библиотека его не интерпретирует. |
| Вариант по умолчанию | `MappingVariant.Default` — пустой ключ, то есть обычный маппинг: текст SQL и имена параметров остаются ровно такими, какими были до появления вариантов. |
| [`IEntityVariantResolver`](xref:NextORM.Core.IEntityVariantResolver) | Отвечает, *какой* вариант применяется к типу сущности, к экземпляру или к набору значений ключа. |
| [`IEntityMetadataProvider`](xref:NextORM.Core.IEntityMetadataProvider) | Отвечает, *во что* вариант отображается: метаданные сущности (таблица, схема, свойства) и имена колонок. |

## Как это работает

Движок задаёт два вопроса, по одному на каждый контракт:

1. **Какой вариант?** Билдеры обращаются к `IEntityVariantResolver` — `Resolve(Type)` для чтения,
   вставки, update/delete по предикату или truncate, `Resolve(Type, object)` для команды, чья цель —
   экземпляр сущности, `Resolve(Type, IReadOnlyList<object?>)` для явных значений ключа. Возврат
   `MappingVariant.Default` сохраняет обычный маппинг — именно так поступает
   [`DefaultEntityVariantResolver`](xref:NextORM.Core.DefaultEntityVariantResolver) для всего.
2. **Во что отображается вариант?** `IEntityMetadataProvider.GetMetadata(entityType, variant)` возвращает
   таблицу и схему для этого варианта, а `GetColumnName(property, variant, convention)` — имя колонки.
   [`DefaultEntityMetadataProvider`](xref:NextORM.Core.DefaultEntityMetadataProvider) — маппинг через
   рефлексию, он вариант игнорирует, поэтому имена меняются только когда провайдер выводит их из ключа.

Обе реализации по умолчанию уже установлены, пока их не подменили на билдере:

```csharp
var builder = new DataContextBuilder()
    .UseVariantResolver(resolver)               // IEntityVariantResolver
    .UseEntityMetadataProvider(provider);       // IEntityMetadataProvider
```

Передайте вариант при создании билдера, чтобы выбрать маппинг для одной команды, не меняя маппинг
контекста по умолчанию. Например, для запроса используйте `From<T>(variant)`, а для merge —
`CreateMergeBuilder<T>(variant)`.

Всё выведенное из варианта ключуется им, и благодаря этому два варианта сосуществуют в одном контексте:
метаданные кэшируются по `(тип сущности, вариант)`, планы — по варианту, имена параметров получают префикс
варианта (`MappingVariant.ParameterPrefix`), а DML рендерит целевую таблицу и колонки варианта.

## Что изолирует вариант

- **Метаданные** кэшируются по `(тип сущности, вариант)`, поэтому два варианта никогда не делят таблицу,
  схему или список колонок. Этим кэшем владеет провайдер по умолчанию; собственный провайдер держит своё
  состояние и обязан изолировать его так же.
- **Планы** тоже ключуются вариантом: один и тот же текст запроса переиспользуется для того же варианта и
  никогда — между разными вариантами, в том числе через быстрые пути переиспользования планов без значений.
- **Имена параметров** получают префикс варианта (`MappingVariant.ParameterPrefix`, например `acme_`):
  `... where total > $acme_minimum`.
- **DML** рендерит целевую таблицу и колонки с учётом варианта: insert, update, delete и truncate
  определяют его до построения команды.
- **Соединение не является частью варианта сопоставления.** Вариант меняет только имена на соединении
  самого контекста; выход на другой сервер — отдельный слой.

`AcrossBuckets()` может отправить запросы с разными вариантами бакетов одним батчем по общему
соединению с шардом. Каждый запрос сохраняет своё сопоставление и префикс имён параметров.
В батче, собранном через `CreateBatchBuilder()`, у маршрутизируемых шагов должен совпадать вариант
сопоставления, даже если два варианта привели бы к одному соединению. См.
[«Варианты сопоставления и соединения»](25-sql-batch.md#варианты-сопоставления-и-соединения).

## Вариант арендатора

Дальше на странице — один пример: сущность `Order` отображена на таблицу `orders` без схемы, а ключ —
slug арендатора, поэтому `acme` даёт `orders_acme` / `total_acme`, `beta` — `orders_beta` / `total_beta`,
а вариант по умолчанию — `orders` / `total`.

**1. Получить ключ.**

```csharp
public sealed class TenantVariantResolver : IEntityVariantResolver
{
    // Ключ — slug арендатора, здесь "acme"; текущий арендатор определяет его для каждого вызова.
    public MappingVariant Resolve(Type entityType)
        => new(AmbientTenant.Current
            ?? throw new InvalidOperationException("A tenant must be set before querying tenant-mapped entities."));

    public MappingVariant Resolve(Type entityType, object entity) => Resolve(entityType);

    public MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => Resolve(entityType);
}
```

**2. Отобразить ключ на физические имена.**

```csharp
public sealed class TenantMetadataProvider : IEntityMetadataProvider
{
    private readonly DefaultEntityMetadataProvider _inner = new();

    public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
    {
        var metadata = _inner.GetMetadata(entityType, MappingVariant.Default);
        if (variant == MappingVariant.Default)
            return metadata;

        var tenant = variant.Key ?? throw new InvalidOperationException("A tenant variant needs a key.");
        return new TenantMetadata(metadata, tenant);
    }

    public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
        => variant == MappingVariant.Default
            ? _inner.GetColumnName(property, variant, convention)
            : $"{variant.Key}_{_inner.GetColumnName(property, MappingVariant.Default, convention)}";
}

// IEntityMetadata с суффиксом арендатора: таблица "orders" -> "orders_acme"; свойства переиспользуются как есть.
internal sealed class TenantMetadata(IEntityMetadata inner, string tenant) : IEntityMetadata
{
    public IReadOnlyList<IPropertyMetadata> Properties => inner.Properties;
    public string? TableName => $"{inner.TableName}_{tenant}";
    public string? Schema => inner.Schema;
    public bool IsTableNameAuto => inner.IsTableNameAuto;
}
```

**3. Связать оба с контекстом.**

```csharp
var builder = new DataContextBuilder()
    .UseVariantResolver(new TenantVariantResolver())
    .UseEntityMetadataProvider(new TenantMetadataProvider());

using var context = new PostgresDataContext(connectionString, builder);   // строка подключения провайдера
```

Дальше `context.From<Order>()` читает `orders_acme`, пока `AmbientTenant.Current` равен `"acme"`, и
`orders_beta`, пока он `"beta"`.

Что важно не потерять:

- **Всегда делегируйте вариант по умолчанию.** Провайдер, который переписывает `MappingVariant.Default`,
  меняет поведение всех существующих запросов.
- **Переиспользуйте внутренние `Properties`**, если вариант меняет только таблицу или схему. Новый
  `IPropertyMetadata` только с `PropertyInfo` и `ColumnName` теряет `IsKey`, `IsIdentity`, конвертер
  значений, range-колонки, точность `duration` и `decimal` — после этого ломаются DML и материализация.
- **`GetColumnName` — точка подмены имён колонок.** Для варианта, отличного от варианта по умолчанию,
  рендерер спрашивает имя каждой колонки у провайдера (проекция запроса, `WHERE`, список колонок
  `INSERT`, `UPDATE`/`DELETE`, `RETURNING`), а результат материализуется позиционно, поэтому
  переименованный список колонок остаётся согласованным между SQL и строками.
- **Провайдер — доверенный код.** Ключ не экранируется, кавычки не делают произвольный ключ безопасным.
  Валидируйте ключ (например `^[a-z0-9_]{1,32}$`) или отображайте его в разрешённое физическое имя.

## Явный вариант для одной команды

Чтобы выбрать известный вариант для одной команды, передайте его при создании билдера:

```csharp
var variant = new MappingVariant("acme");      // slug арендатора — тот же ключ, что выше

var orders = context.From<Order>(variant)      // читает orders_acme
    .Where(order => order.Total > 100m)
    .ToList();

var incoming = new Order { Id = 1, Tenant = "acme", Total = 250m };

context.CreateMergeBuilder<Order>(variant)
    .Using(incoming)                           // пишет в orders_acme
    .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert()
    .Merge();
```

### Выберите источник варианта

Используйте резолвер для обычного маппинга контекста. Чтобы выбрать вариант для одной команды,
передайте его так:

| Операция | Куда передать вариант |
|---|---|
| Запрос | `From<T>(variant)` или `From<T>(options: o => o.UseVariant(variant))` для использования с другими опциями источника. |
| Insert, update, delete, merge или truncate | Передайте `variant` в фабрику, например `CreateDeleteBuilder<T>(variant)`. |
| Bulk insert | Задайте `BulkInsertOptions.MappingVariant` или используйте `CreateBulkInsertBuilder<T>(o => o.UseVariant(variant))`. |

Вариант действует только на эту команду и не меняет маппинг контекста по умолчанию. У источника
`JOIN`, подзапроса или CTE может быть свой вариант. Например, внешний запрос может читать
`orders_acme`, а подзапрос — `orders_beta`, если обе таблицы доступны через одно подключение.

Для запросов и обычных операций записи не передавайте вариант, если резолвер уже выбирает нужную
таблицу. `incoming.Tenant` не определяет целевую таблицу: без явного варианта
`CreateMergeBuilder` определяет вариант по **типу** сущности. Для шардированного merge передавайте
вариант бакета явно.

## Выполните батч для явных вариантов

Для этого синхронного примера используйте контекст SQLite. Передайте список вариантов батчу, а не
каждому шагу:

```csharp
var rows = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
    batch.AddQuery(batch.From<Order>().Select(order => order.Id)));
```

Варианты на одном соединении используют один батч. Группы на разных соединениях могут выполняться
параллельно. Порядок шагов внутри варианта сохраняется. Наборы результатов следуют порядку входных
вариантов, а не порядку завершения. Общий порядок выполнения и общая транзакция между соединениями
не гарантируются. `Create` создаёт отдельную управляемую временную таблицу на вариант.
`AddQuery` регистрирует запрос результата без выполнения SQL. Запрос в этом примере SQLite
читает существующую таблицу. Если зарегистрированный запрос в PostgreSQL напрямую читает
отложенный источник `AsTempTable()`, как в примере по ссылке, при исполнении батч удаляет
и заново создаёт временную таблицу этого варианта перед чтением. SQL в `Raw` не переписывается,
а его эффекты не изолированы от других операторов на этом соединении. Полный пример с временной
таблицей и очисткой: [Выполните одну цепочку для нескольких вариантов сопоставления](25-sql-batch.md#выполните-одну-цепочку-для-нескольких-вариантов-сопоставления).

На MySQL и MariaDB используйте тот же `ExecuteVariantBatch` с `Create` для управляемых временных
таблиц. У каждого варианта своё внутреннее имя и связанные значения в общей сессии группы.
SQL в `Raw` не разрешает управляемое имя и не изолирует свои эффекты. См. [пример с управляемой
временной таблицей](25-sql-batch.md#выполните-одну-цепочку-для-нескольких-вариантов-сопоставления).

На SQLite и PostgreSQL `CreateView` даёт каждому варианту отдельное внутреннее имя представления в общей
сессии группы. Используйте то же логическое имя в `Read` и `Drop`. Связанные параметры допустимы
в чтении, но не в определении представления. `Raw` не разрешает управляемое имя и не изолирует
свои эффекты. См. [пример с представлением и примечания о PostgreSQL](25-sql-batch.md#прочитайте-управляемое-временное-представление-в-батче-вариантов).

На PostgreSQL создайте `AsTempTable()` из запроса `batch.From<T>()` внутри
декларации и вызовите `context.From(source)` без повторного указания варианта.
Читайте источник напрямую или оберните чтение в одну вложенную проекцию
через `context.From(nested)`. В обеих формах материализуется тот же источник
текущего варианта.
См. [Прочитайте отложенную таблицу PostgreSQL в батче вариантов](25-sql-batch.md#прочитайте-отложенную-таблицу-postgresql-в-батче-вариантов).

Для PostgreSQL CTE `UPDATE … FROM … RETURNING` составьте обновление из двух
источников `batch.From<T>()` и первым шагом зарегистрируйте запрос возвращённых
строк. Следующим шагом можно добавить одно обычное чтение через `batch.From<T>()`.
См. [Прочитайте обновлённые строки в батче вариантов PostgreSQL](25-sql-batch.md#прочитайте-обновлённые-строки-в-батче-вариантов-postgresql).

Чтобы вместо обычной таблицы прочитать управляемую `work` текущего варианта,
вызовите `ReadNested` между результатом CTE и `Drop`. Метод использует таблицу
из `Create` этого варианта без повторного указания варианта или физического
имени. См. [Чтение управляемой таблицы work после изменяющего CTE PostgreSQL](25-sql-batch.md#чтение-управляемой-таблицы-work-после-изменяющего-cte-postgresql).

На SQL Server используйте `SqlServerVariantVariables.For(batch)` в цепочке `ExecuteVariantBatch`
для управляемых целочисленных переменных. Скалярную и табличную переменные каждого варианта
изолируют отдельные внутренние имена, а не отдельные сессии. `Raw` по-прежнему выполняется
в общей сессии группы и сохраняет собственные эффекты. См. [Используйте управляемые целочисленные переменные в батче вариантов SQL Server](25-sql-batch.md#используйте-управляемые-целочисленные-переменные-в-батче-вариантов-sql-server).

## Ограничения

- Провайдер по умолчанию строит одинаковый маппинг для любого варианта: имена меняются только тогда, когда
  провайдер выводит их из ключа.
- Один вариант — один закэшированный план на форму запроса: много арендаторов, умноженное на много форм,
  растит план-кэш, и каждая запись держит собственную подготовленную команду.
- Вариант переименовывает объекты, но не добавляет предикаты. Таблица, общая для нескольких арендаторов,
  по-прежнему требует колонку арендатора в запросе или в
  [глобальном фильтре запросов](../advanced/query-filters.md).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DMP-003`](../features/index.md#dmp-003) | Вариант маппинга `MappingVariant` для SQL-источника |
