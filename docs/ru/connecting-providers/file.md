# Файловый провайдер

Установите `nextorm.file` для запросов на чтение локального CSV или книги XLSX:

```bash
dotnet add package nextorm.file
```

Подключите `NextORM.Core` и настройте `DataContextBuilder` через `UseCsv(path)`
для CSV в кодировке UTF-8 с запятыми и заголовками или через
`UseXlsx(path)` для книги XLSX. Имя таблицы в метаданных каждой сущности
задаёт лист для запроса.

Если вы использовали `FileContext` или `FileQuery<T>` из пакета ядра,
добавьте `nextorm.file` и пересоберите проект. Пространство имён этих типов —
`NextORM.Core`.

Модели строк, примеры и ограничения форматов см. в руководстве
[«Запросы к локальным файлам CSV и Excel»](../guide/39-file-queries.md).

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `FILE`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-file"></a>[`QCC-001-FILE`](#qcc-001-file) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-file"></a>[`QCC-002-FILE`](#qcc-002-file) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-file"></a>[`QCC-003-FILE`](#qcc-003-file) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-file"></a>[`QCC-004-FILE`](#qcc-004-file) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-file"></a>[`QCC-005-FILE`](#qcc-005-file) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-file"></a>[`QEX-001-FILE`](#qex-001-file) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-file"></a>[`QEX-002-FILE`](#qex-002-file) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-file"></a>[`QEX-003-FILE`](#qex-003-file) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-file"></a>[`QFN-001-FILE`](#qfn-001-file) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-file"></a>[`QFN-002-FILE`](#qfn-002-file) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-file"></a>[`QLN-001-FILE`](#qln-001-file) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/41-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-file"></a>[`QLN-002-FILE`](#qln-002-file) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/41-linq-provider.md#начните-с-сопоставленного-источника) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-file"></a>[`DCX-001-FILE`](#dcx-001-file) | [Контекст `IDataContext` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-file"></a>[`DCX-002-FILE`](#dcx-002-file) | [Регистрация `IDataContext` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-file"></a>[`DCX-003-FILE`](#dcx-003-file) | [Настройка источника через `DataContextBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-file"></a>[`DMP-001-FILE`](#dmp-001-file) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-file"></a>[`SPE-001-FILE`](#spe-001-file) | [Роли планирования и выполнения `IDataContext`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-005-file"></a>[`PIN-005-FILE`](#pin-005-file) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |
