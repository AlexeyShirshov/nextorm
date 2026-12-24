# Провайдер OData

Установите `nextorm.odata` для запросов на чтение из сервиса OData v4:

```bash
dotnet add package nextorm.odata
```

Подключите `NextORM.Core` и вызовите `UseOData` на `DataContextBuilder`.
Передайте корневой URL доверенного сервиса, предпочтительно HTTPS, без
имени набора сущностей, учётных данных, параметров запроса и фрагмента.
Для сопоставления моделей используйте штатные метаданные сущностей Nextorm.

Если вы использовали `WebContext` или `WebQuery<T>` из пакета ядра,
добавьте `nextorm.odata` и пересоберите проект. Пространство имён этих типов —
`NextORM.Core`.

Сопоставление моделей, примеры и лимиты чтения см. в руководстве
[«OData»](../guide/40-odata.md).

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `ODATA`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-odata"></a>[`QCC-001-ODATA`](#qcc-001-odata) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-odata"></a>[`QCC-002-ODATA`](#qcc-002-odata) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-odata"></a>[`QCC-003-ODATA`](#qcc-003-odata) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-odata"></a>[`QCC-004-ODATA`](#qcc-004-odata) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-odata"></a>[`QCC-005-ODATA`](#qcc-005-odata) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-011-odata"></a>[`QCC-011-ODATA`](#qcc-011-odata) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-odata"></a>[`QEX-001-ODATA`](#qex-001-odata) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-odata"></a>[`QEX-002-ODATA`](#qex-002-odata) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-odata"></a>[`QEX-003-ODATA`](#qex-003-odata) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-odata"></a>[`QFN-001-ODATA`](#qfn-001-odata) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-odata"></a>[`QFN-002-ODATA`](#qfn-002-odata) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-odata"></a>[`QLN-001-ODATA`](#qln-001-odata) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/41-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-odata"></a>[`QLN-002-ODATA`](#qln-002-odata) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/41-linq-provider.md#начните-с-сопоставленного-источника) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-odata"></a>[`DCX-001-ODATA`](#dcx-001-odata) | [Контекст `IDataContext` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-odata"></a>[`DCX-002-ODATA`](#dcx-002-odata) | [Регистрация `IDataContext` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-odata"></a>[`DCX-003-ODATA`](#dcx-003-odata) | [Настройка источника через `DataContextBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-odata"></a>[`DMP-001-ODATA`](#dmp-001-odata) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-odata"></a>[`DMP-002-ODATA`](#dmp-002-odata) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-005-odata"></a>[`DCM-005-ODATA`](#dcm-005-odata) | [Пакет запросов OData (`$batch` только для чтения)](../features/index.md#dcm-005) | [Пакетное чтение](../guide/40-odata.md#пакетное-чтение) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-odata"></a>[`SPE-001-ODATA`](#spe-001-odata) | [Роли планирования и выполнения `IDataContext`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-odata"></a>[`PEX-001-ODATA`](#pex-001-odata) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-odata"></a>[`PEX-002-ODATA`](#pex-002-odata) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-005-odata"></a>[`PIN-005-ODATA`](#pin-005-odata) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |
