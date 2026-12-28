# Матрица фичей

Используйте матрицу, чтобы выбрать провайдера или проверить, какие части запроса
можно перенести на другой источник. Она сравнивает **97 фич** из **16 категорий API**
для **13 провайдеров**. Версии и режимы работы, которые влияют на поддержку,
перечислены в разделе [Условия поддержки](#условия-поддержки).

[Каталог фичей](index.md) · [Реестр фич по провайдерам](provider-registry.md) · [English version](../../features/feature-matrix.md)

## Общий Core и ядра семейств

**Общий Core** объединяет 14 фич из семи подкатегорий для сравнения всех провайдеров.
В таблицах ядер семейств сравниваются дополнительные формы.
Одна фича может входить в несколько ядер семейств. Матрица также показывает её поддержку
у провайдеров за пределами этих семейств.

| Семейство | Провайдеры | Фич сверх общего Core | Всего фич в ядре семейства |
|---|---|---:|---:|
| Non-relational DBMS (нереляционные источники) | MongoDB, Valkey Search | 1 | 15 |
| Virtual DBMS (виртуальные источники) | OData, CSV/XLSX, In-memory | 3 | 17 |
| RDBMS (реляционные СУБД) | SQLite, libSQL, PostgreSQL, PgInline, SQL Server, MySQL, MariaDB, ClickHouse | 41 | 55 |

Virtual DBMS — группа источников, к которым NextORM применяет API запросов
без прямого обращения к СУБД.

[![Три слоя поддержки API: 13 провайдеров над тремя ядрами семейств и общий Core внизу.](assets/public-api-classification.svg)](assets/public-api-classification.svg)

[![Матрица поддержки публичного API по провайдерам: 97 фич для 13 провайдеров.](assets/public-api-provider-matrix.svg)](assets/public-api-provider-matrix.svg)

## Матрица поддержки

**✓** — провайдер поддерживает все фичи строки в описанной форме.
**—** — эти фичи недоступны в указанной форме через NextORM.
Если в одной категории несколько фич поддерживает один и тот же набор провайдеров,
они идут в одной строке.

Ищите фичу по названию или по коду: например, `QCC-001` — фильтр `Where`
по сравнению свойства со значением. Код ведёт к описанию в каталоге и сохраняется во всех ядрах, где фича
встречается. В столбце «Гайды» у каждого кода есть ссылка на описание.
Нативные API источников (`provider.native`) описаны в
[справочнике SQL конкретных провайдеров](../guide/provider-specific-sql/overview.md)
и руководствах отдельных провайдеров.

Для [PgInline](../connecting-providers/pginline.md#ограничения) **◐** означает частичное подтверждение; **?** — поддержка здесь не заявлена. Формы с частичным подтверждением уточнены в реестре.

### Core — сравнение 13 провайдеров

В колонке PgInline отмечены подтверждённые формы. В этой таблице **14 фич**.

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.core` | <a id="qcc-001"></a>[`QCC-001`](index.md#qcc-001) — Фильтр `Where` по сравнению свойства со значением<br><a id="qcc-003"></a>[`QCC-003`](index.md#qcc-003) — Проекция `Select` сопоставленных свойств<br><a id="qcc-004"></a>[`QCC-004`](index.md#qcc-004) — Сортировка `OrderBy` по сопоставленному полю<br><a id="qcc-005"></a>[`QCC-005`](index.md#qcc-005) — Пагинация `Offset` + `Limit` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QCC-001`: [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу)<br>`QCC-003`: [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля)<br>`QCC-004`, `QCC-005`: [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| `query.execute.core` | <a id="qex-001"></a>[`QEX-001`](index.md#qex-001) — Подготовленная типизированная команда запроса<br><a id="qex-002"></a>[`QEX-002`](index.md#qex-002) — Буферизованное чтение `ToListAsync`<br><a id="qex-003"></a>[`QEX-003`](index.md#qex-003) — Асинхронное перечисление `ToAsyncEnumerable` | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QEX-001`: [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка)<br>`QEX-002`, `QEX-003`: [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| `query.linq.core` | <a id="qln-001"></a>[`QLN-001`](index.md#qln-001) — `AsQueryable().Where().Select()` с простой проекцией<br><a id="qln-002"></a>[`QLN-002`](index.md#qln-002) — `IRepository<T>` как корень простого LINQ-запроса | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QLN-001`, `QLN-002`: [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| `data.context.core` | <a id="dcx-001"></a>[`DCX-001`](index.md#dcx-001) — Контекст `IDataContext` и освобождение ресурсов<br><a id="dcx-002"></a>[`DCX-002`](index.md#dcx-002) — Регистрация `IDataContext` в DI | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DCX-001`: [Соединения](../infrastructure/01-connections.md)<br>`DCX-002`: [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| `data.mapping.core` | <a id="dmp-001"></a>[`DMP-001`](index.md#dmp-001) — Привязка сопоставленных свойств CLR к данным | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DMP-001`: [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| `spi.engine.core` | <a id="spe-001"></a>[`SPE-001`](index.md#spe-001) — Роли планирования и выполнения `IDataContext` | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `SPE-001`: [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| `package.integration.core` | <a id="pin-005"></a>[`PIN-005`](index.md#pin-005) — Экспорт EDM из CLR-модели без подключения к источнику | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `PIN-005`: [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

### Non-relational DBMS Core — сверх общего Core

Эта фича общая для MongoDB и Valkey Search. В этой таблице **1 фича** сверх общего Core (**15 фич** всего, включая общий Core).

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.mapping.nonrelational.core` | <a id="dmp-002"></a>[`DMP-002`](index.md#dmp-002) — Переименование поля источника в метаданных | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | `DMP-002`: [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |

### Virtual DBMS Core — сверх общего Core

Эти фичи общие для OData, файлового провайдера и In-memory. В этой таблице **3 фичи** сверх общего Core (**17 фич** всего, включая общий Core).

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.vdbms.core` | <a id="qcc-002"></a>[`QCC-002`](index.md#qcc-002) — Фильтр с `??` над nullable-свойством | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | ✓ | ✓ | ✓ | `QCC-002`: [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| `query.functions.vdbms.core` | <a id="qfn-001"></a>[`QFN-001`](index.md#qfn-001) — `SqlFunctions.Sql.count()` без `GroupBy` и пагинации<br><a id="qfn-002"></a>[`QFN-002`](index.md#qfn-002) — `SqlFunctions.Sql.avg(x)` по числовому полю | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | ✓ | ✓ | `QFN-001`: [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт)<br>`QFN-002`: [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |

### RDBMS Core — сверх общего Core

Это строки сравнения RDBMS Core. Отметки PgInline показывают подтверждённое подмножество, а не полный паритет. В этой таблице **41 фича** сверх общего Core (**55 фич** всего, включая общий Core).

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.rdbms.core` | [`QCC-002`](index.md#qcc-002) — Фильтр с `??` над nullable-свойством | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | ✓ | ✓ | ✓ | `QCC-002`: [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| `query.compose.rdbms.core` | <a id="qcc-006"></a>[`QCC-006`](index.md#qcc-006) — Соединение `INNER JOIN`<br><a id="qcc-007"></a>[`QCC-007`](index.md#qcc-007) — Соединение `LEFT JOIN`<br><a id="qcc-008"></a>[`QCC-008`](index.md#qcc-008) — Соединение `RIGHT JOIN`<br><a id="qcc-010"></a>[`QCC-010`](index.md#qcc-010) — Соединение `CROSS JOIN`<br><a id="qcc-014"></a>[`QCC-014`](index.md#qcc-014) — `Union` двух совместимых выборок<br><a id="qcc-019"></a>[`QCC-019`](index.md#qcc-019) — `UnionAll`<br><a id="qcc-020"></a>[`QCC-020`](index.md#qcc-020) — `Intersect`<br><a id="qcc-021"></a>[`QCC-021`](index.md#qcc-021) — `Except`<br><a id="qcc-022"></a>[`QCC-022`](index.md#qcc-022) — `UnionBy`<br><a id="qcc-023"></a>[`QCC-023`](index.md#qcc-023) — `IntersectBy`<br><a id="qcc-024"></a>[`QCC-024`](index.md#qcc-024) — `ExceptBy` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QCC-006`: [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение)<br>`QCC-007`, `QCC-008`: [Внешние соединения](../guide/04-joins.md#внешние-соединения)<br>`QCC-010`: [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение)<br>`QCC-014`, `QCC-019`: [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall)<br>`QCC-020`, `QCC-021`: [Intersect и Except](../guide/08-set-operations.md#intersect-и-except)<br>`QCC-022`, `QCC-023`, `QCC-024`: [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| `query.compose.rdbms.core` | <a id="qcc-011"></a>[`QCC-011`](index.md#qcc-011) — Группировка по полю и подсчёт строк в группе | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | ✓ | `QCC-011`: [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| `query.compose.rdbms.core` | <a id="qcc-012"></a>[`QCC-012`](index.md#qcc-012) — Нерекурсивный CTE (`With`)<br><a id="qcc-016"></a>[`QCC-016`](index.md#qcc-016) — `ROW_NUMBER()` с условием окна в `OVER` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QCC-012`: [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte)<br>`QCC-016`: [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| `query.execute.rdbms.core` | <a id="qex-004"></a>[`QEX-004`](index.md#qex-004) — Экспорт JSON в поток через `WriteJson` (плоская проекция)<br><a id="qex-005"></a>[`QEX-005`](index.md#qex-005) — Экспорт CSV в поток через `WriteCsv` (плоская проекция) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QEX-004`, `QEX-005`: [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| `query.functions.rdbms.core` | [`QFN-001`](index.md#qfn-001) — `SqlFunctions.Sql.count()` без `GroupBy` и пагинации<br>[`QFN-002`](index.md#qfn-002) — `SqlFunctions.Sql.avg(x)` по числовому полю | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | ✓ | ✓ | `QFN-001`: [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт)<br>`QFN-002`: [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| `query.linq.rdbms.core` | <a id="qln-003"></a>[`QLN-003`](index.md#qln-003) — LINQ `Join` по ключам двух сопоставленных источников | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QLN-003`: [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |
| `query.sql.rdbms.core` | <a id="qsl-001"></a>[`QSL-001`](index.md#qsl-001) — Сырой табличный источник `FromSql`<br><a id="qsl-002"></a>[`QSL-002`](index.md#qsl-002) — Замена SQL типизированного запроса (`WithSql`)<br><a id="qsl-003"></a>[`QSL-003`](index.md#qsl-003) — SQL-параметры в `FromSql` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QSL-001`: [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from)<br>`QSL-002`, `QSL-003`: [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| `data.context.rdbms.core` | <a id="dcx-003"></a>[`DCX-003`](index.md#dcx-003) — Настройка источника через `DataContextBuilder` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DCX-003`: [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| `data.mapping.rdbms.core` | [`DMP-002`](index.md#dmp-002) — Переименование поля источника в метаданных | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | `DMP-002`: [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| `data.mapping.rdbms.core` | <a id="dmp-003"></a>[`DMP-003`](index.md#dmp-003) — Вариант маппинга `MappingVariant` для SQL-источника | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DMP-003`: [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |
| `data.observation.rdbms.core` | <a id="dob-001"></a>[`DOB-001`](index.md#dob-001) — Журналирование выполненной SQL-команды<br><a id="dob-002"></a>[`DOB-002`](index.md#dob-002) — Перехват команды (`IQueryInterceptor`)<br><a id="dob-003"></a>[`DOB-003`](index.md#dob-003) — Перехват открытия соединения (`IConnectionInterceptor`)<br><a id="dob-004"></a>[`DOB-004`](index.md#dob-004) — Наблюдение за подготовкой (`IQueryPreparationInterceptor`)<br><a id="dob-005"></a>[`DOB-005`](index.md#dob-005) — Политика чтения сущности (`IEntityAccessPolicy`) | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DOB-001`: [Логирование](../infrastructure/04-logging.md)<br>`DOB-002`: [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов)<br>`DOB-003`: [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения)<br>`DOB-004`: [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов)<br>`DOB-005`: [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |
| `data.write.rdbms.core` | <a id="dwr-001"></a>[`DWR-001`](index.md#dwr-001) — Вставка записи с явным ключом<br><a id="dwr-002"></a>[`DWR-002`](index.md#dwr-002) — Обновление константой по условию<br><a id="dwr-003"></a>[`DWR-003`](index.md#dwr-003) — Удаление по фильтру | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | `DWR-001`: [Запись значений](../guide/17-insert-statement.md#запись-значений)<br>`DWR-002`: [Присваивания](../guide/19-update-statement.md#присваивания)<br>`DWR-003`: [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| `data.write.rdbms.core` | <a id="dwr-012"></a>[`DWR-012`](index.md#dwr-012) — Массовая вставка `Portable` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DWR-012`: [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| `data.commands.rdbms.core` | <a id="dcm-001"></a>[`DCM-001`](index.md#dcm-001) — Параметризованная команда `ExecuteRaw` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCM-001`: [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| `spi.engine.rdbms.core` | <a id="spe-002"></a>[`SPE-002`](index.md#spe-002) — Провайдерный SQL-диалект `ISqlDialect`<br><a id="spe-003"></a>[`SPE-003`](index.md#spe-003) — Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `SPE-002`: [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков)<br>`SPE-003`: [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |
| `package.extensions.rdbms.core` | <a id="pex-001"></a>[`PEX-001`](index.md#pex-001) — `SelectGroup` по свойству с `count()`<br><a id="pex-002"></a>[`PEX-002`](index.md#pex-002) — `SelectGroupHaving` со сравнением счётчика | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | — | `PEX-001`: [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup)<br>`PEX-002`: [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| `package.extensions.rdbms.core` | <a id="pex-003"></a>[`PEX-003`](index.md#pex-003) — `SelectWhereMin` / `SelectWhereMax` для одиночного ключа | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `PEX-003`: [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Различия в Query вне ядер

Эти фичи построения, исполнения и трансляции запросов зависят от провайдера. В этой таблице **11 фич**.

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose` | <a id="qcc-009"></a>[`QCC-009`](index.md#qcc-009) — Соединение `FULL JOIN` | ✓ | ✓ | ✓ | ? | ✓ | — | — | ✓ | — | — | — | — | ✓ | `QCC-009`: [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| `query.compose` | <a id="qcc-013"></a>[`QCC-013`](index.md#qcc-013) — Типизированный рекурсивный CTE (`AsRecursiveCte`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `QCC-013`: [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| `query.compose` | <a id="qcc-015"></a>[`QCC-015`](index.md#qcc-015) — `INTERSECT ALL` / `EXCEPT ALL` | — | — | ✓ | ? | — | — | ✓ | ✓ | — | — | — | — | ✓ | `QCC-015`: [IntersectAll и ExceptAll](../guide/08-set-operations.md#intersectall-и-exceptall) |
| `query.compose` | <a id="qcc-017"></a>[`QCC-017`](index.md#qcc-017) — Именованные окна (`WINDOW`) | ✓ | — | ✓ | ✓ | — | ✓ | ✓ | ✓ | — | — | — | — | — | `QCC-017`: [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| `query.compose` | <a id="qcc-018"></a>[`QCC-018`](index.md#qcc-018) — Поиск ближайших векторов через `VectorSearch` | — | — | ✓ | ? | ✓ | — | ✓ | ✓ | — | ✓ | — | — | — | `QCC-018`: [Общий API векторов и поиска](../guide/36-ai-and-vector-search.md#общий-api-векторов-и-поиска) |
| `query.execute` | <a id="qex-006"></a>[`QEX-006`](index.md#qex-006) — Поток `ToStream` для одной бинарной колонки | ✓ | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | ✓ | `QEX-006`: [Терминалы](../guide/28-large-objects.md#терминалы) |
| `query.execute` | <a id="qex-007"></a>[`QEX-007`](index.md#qex-007) — `ToDataReader` для нескольких колонок | ✓ | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | — | `QEX-007`: [Терминалы](../guide/28-large-objects.md#терминалы) |
| `query.functions.statistics` | <a id="qfn-003"></a>[`QFN-003`](index.md#qfn-003) — Стандартное отклонение `SqlFunctions.Sql.stdev(x)`<br><a id="qfn-004"></a>[`QFN-004`](index.md#qfn-004) — Дисперсия `SqlFunctions.Sql.var(x)` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QFN-003`, `QFN-004`: [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| `query.functions` | <a id="qfn-005"></a>[`QFN-005`](index.md#qfn-005) — Календарное усечение `SqlFunctions.Sql.date_trunc` | — | — | ✓ | ? | ✓ | — | — | ✓ | — | — | — | — | — | `QFN-005`: [Усечение даты (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#усечение-даты-postgresql-sql-server-clickhouse) |
| `query.functions` | <a id="qfn-006"></a>[`QFN-006`](index.md#qfn-006) — `SqlFunctions.Sql.string_agg` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QFN-006`: [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### Различия в общих сервисах Data вне ядер

Поддержка подключения, маршрутизации и работы с бакетами зависит от провайдера. В этой таблице **4 фичи**.

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.context` | <a id="dcx-004"></a>[`DCX-004`](index.md#dcx-004) — Переданное приложением соединение `DbConnection` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCX-004`: [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| `data.routing.topologies-and-shards` | <a id="drt-001"></a>[`DRT-001`](index.md#drt-001) — Маршрутизация `UseDataRouting` по топологиям<br><a id="drt-002"></a>[`DRT-002`](index.md#drt-002) — Выбор бакета по ключу (`WithShardKey`) в SQL-контексте<br><a id="drt-003"></a>[`DRT-003`](index.md#drt-003) — Чтение по нескольким бакетам (`AcrossBuckets`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DRT-001`: [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре)<br>`DRT-002`: [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки)<br>`DRT-003`: [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Надстройка Data — вне ядер

Сравните поддержку записи, схемы, команд и транзакций. В этой таблице **23 фичи**.

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.write` | <a id="dwr-004"></a>[`DWR-004`](index.md#dwr-004) — Вставка или обновление по ключу (`Merge`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | ✓ | `DWR-004`: [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| `data.write` | <a id="dwr-005"></a>[`DWR-005`](index.md#dwr-005) — Полный `Merge` с ветками совпадения | — | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | — | `DWR-005`: [Полный MERGE](../guide/21-merge-statement.md#полный-merge) |
| `data.write` | <a id="dwr-006"></a>[`DWR-006`](index.md#dwr-006) — `UPDATE` по соединению (`CreateUpdateJoinBuilder`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DWR-006`: [Обновление из join](../guide/19-update-statement.md#обновление-из-join) |
| `data.write` | <a id="dwr-007"></a>[`DWR-007`](index.md#dwr-007) — `Delete` по `INNER JOIN` | — | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DWR-007`: [Удаление по соединению](../guide/18-delete-statement.md#удаление-по-соединению) |
| `data.write.insert-delete-returning` | <a id="dwr-008"></a>[`DWR-008`](index.md#dwr-008) — Возврат строк после вставки (`Returning`)<br><a id="dwr-010"></a>[`DWR-010`](index.md#dwr-010) — Возврат строк после удаления (`Returning`) | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | — | — | — | `DWR-008`: [Возврат вставленных строк](../guide/17-insert-statement.md#возврат-вставленных-строк)<br>`DWR-010`: [Возврат удалённых строк](../guide/18-delete-statement.md#возврат-удалённых-строк) |
| `data.write` | <a id="dwr-009"></a>[`DWR-009`](index.md#dwr-009) — Возврат строк после обновления (`Returning`) | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | — | — | — | — | — | — | `DWR-009`: [Возврат обновлённых строк](../guide/19-update-statement.md#возврат-обновлённых-строк) |
| `data.write` | <a id="dwr-011"></a>[`DWR-011`](index.md#dwr-011) — Запись результата DML в таблицу (`OutputInto`) | — | — | — | ? | ✓ | — | — | — | — | — | — | — | — | `DWR-011`: [Запись изменённых строк в таблицу (OUTPUT INTO)](../guide/17-insert-statement.md#запись-изменённых-строк-в-таблицу-output-into) |
| `data.write` | <a id="dwr-013"></a>[`DWR-013`](index.md#dwr-013) — Массовая вставка `Native` | — | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DWR-013`: [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| `data.schema.tables-and-migrations` | <a id="dsc-001"></a>[`DSC-001`](index.md#dsc-001) — Материализация запроса в таблицу (`ToTable`)<br><a id="dsc-006"></a>[`DSC-006`](index.md#dsc-006) — История модельных миграций средствами NextORM | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DSC-001`: [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы)<br>`DSC-006`: [Провайдеры и шардинг](../migrations/providers.md) |
| `data.schema` | <a id="dsc-002"></a>[`DSC-002`](index.md#dsc-002) — Материализация во временную таблицу (`ToTempTable`) | ✓ | — | ✓ | ? | — | ✓ | ✓ | — | — | — | — | — | — | `DSC-002`: [Создание временной таблицы](../guide/20-create-table-as.md#создание-временной-таблицы) |
| `data.schema` | <a id="dsc-003"></a>[`DSC-003`](index.md#dsc-003) — Таблица сеанса SQL Server (`ToTable("#name")`) | — | — | — | ? | ✓ | — | — | — | — | — | — | — | — | `DSC-003`: [Поддержка провайдерами](../guide/20-create-table-as.md#поддержка-провайдерами) |
| `data.schema` | <a id="dsc-004"></a>[`DSC-004`](index.md#dsc-004) — Временное представление в группе бакетов (`CreateView`) | ✓ | — | ✓ | ? | — | — | — | — | — | — | — | — | — | `DSC-004`: [Временные представления в SQLite и PostgreSQL](../guide/20-create-table-as.md#временные-представления-в-sqlite-и-postgresql) |
| `data.schema` | <a id="dsc-005"></a>[`DSC-005`](index.md#dsc-005) — Очистка таблицы (`CreateTruncateBuilder`) | — | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DSC-005`: [Очистка таблицы (TRUNCATE)](../guide/18-delete-statement.md#очистка-таблицы-truncate) |
| `data.commands` | <a id="dcm-002"></a>[`DCM-002`](index.md#dcm-002) — Вызов хранимой процедуры (`ExecuteProcedure`) | — | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DCM-002`: [Хранимые процедуры (ExecuteProcedure)](../guide/14-raw-sql.md#хранимые-процедуры-executeprocedure) |
| `data.commands` | <a id="dcm-003"></a>[`DCM-003`](index.md#dcm-003) — Табличный параметр `ProcedureParameter.Table` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCM-003`: [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |
| `data.commands` | <a id="dcm-004"></a>[`DCM-004`](index.md#dcm-004) — SQL-пакет читающих запросов (`Batch`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DCM-004`: [Выполнение утверждений одним батчем](../guide/25-sql-batch.md) |
| `data.commands` | <a id="dcm-005"></a>[`DCM-005`](index.md#dcm-005) — Пакет запросов OData (`$batch` только для чтения) | — | — | — | ? | — | — | — | — | — | — | ✓ | — | — | `DCM-005`: [Пакетное чтение](../connecting-providers/odata.md#пакетное-чтение) |
| `data.sessions` | <a id="dss-001"></a>[`DSS-001`](index.md#dss-001) — Начало, фиксация и откат транзакции | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DSS-001`: [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |
| `data.sessions.external-and-savepoints` | <a id="dss-002"></a>[`DSS-002`](index.md#dss-002) — Присоединение транзакции из переданного `DbConnection`<br><a id="dss-003"></a>[`DSS-003`](index.md#dss-003) — Создание точки сохранения и откат к ней | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DSS-002`: [Встраивание в существующую транзакцию](../guide/23-transactions.md#встраивание-в-существующую-транзакцию)<br>`DSS-003`: [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |
| `data.sessions` | <a id="dss-004"></a>[`DSS-004`](index.md#dss-004) — Освобождение точки сохранения на сервере | ✓ | — | ✓ | ? | — | ✓ | ✓ | — | — | — | — | — | — | `DSS-004`: [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |

### Специализированные API — вне ядер

Поддержка этих интеграций и инструментов зависит от провайдера. В этой таблице **4 фичи**.

| Категория | Фичи | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Гайды |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `package.integration` | <a id="pin-001"></a>[`PIN-001`](index.md#pin-001) — Мост EF Core `CreateNextOrmContext` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `PIN-001`: [Интеграция с Entity Framework Core: обзор](../advanced/integration-efcore.md#обзор) |
| `package.integration.linqpad-and-migrations` | <a id="pin-002"></a>[`PIN-002`](index.md#pin-002) — Драйвер LINQPad: динамический режим<br><a id="pin-003"></a>[`PIN-003`](index.md#pin-003) — Драйвер LINQPad: статический режим<br><a id="pin-004"></a>[`PIN-004`](index.md#pin-004) — CLI модельных миграций `nextorm-migrate` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `PIN-002`: [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных)<br>`PIN-003`: [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста)<br>`PIN-004`: [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |

## Условия поддержки

Галочка учитывает следующие требования к версиям, настройкам и режимам:

- Для [PgInline](../connecting-providers/pginline.md#ограничения) `WriteJson` и `WriteCsv` экспортируют плоские проекции, но движок буферизует результат. Отметка числового `AVG` не относится к `avg(timestamp)`.

- Для сортировки по полю Valkey Search нужен подходящий маппинг, а для группировки — скалярное поле `NUMERIC` или однозначное поле `TAG`. Для OData сервис должен поддерживать нужные возможности протокола, в частности `$apply`, `$expand`, `$compute` и `$batch`. Для `??` требуется OData 4.01.
- Для `date_trunc` требуется SQL Server 2022 или новее, для `string_agg` — SQL Server 2017 или новее. Для `UPDATE … RETURNING` у MariaDB укажите версию сервера 13.0 или новее. Для потокового чтения бинарного поля в SQLite нужен доступный `rowid`.
- Для `Intersect` и `Except` без `All` на MySQL нужна версия 8.0.31 или новее; для этих операций и их вариантов `All` на MariaDB — 10.4 или новее. В In-memory операции над множествами работают с буферизованными источниками. Для сравнения целых строк обе стороны должны возвращать одинаковый тип.
- Полный `Merge` требует PostgreSQL 15 или новее. Для поиска ближайших векторов нужны pgvector в PostgreSQL, векторные возможности SQL Server 2025, ClickHouse 25.8 или поддерживаемый индекс Valkey Search.
- В libSQL можно отправить `CREATE TABLE` через `ExecuteRaw`. Это отдельная операция от `ToTable` и модельных миграций. `UseLibSql(connectionString)` создаёт контекст без маршрутизации для прямых запросов или реплики. `UseLibSql()` без параметров создаёт контекст из одного только билдера для `UseDataRouting` и шардирования и берёт строки подключений хостов из топологии. Маршрутизация реплик libSQL в маршрутизируемом или шардированном контексте отклоняется по имени.
- libSQL поддерживает `BeginTransaction`, `Commit` и `Rollback` в прямом режиме и в режиме реплики. У SQL Server `ReleaseSavepoint` не освобождает точку на сервере: драйвер выполняет пустую операцию.
- Экспорт EDM работает с CLR-моделью без драйвера провайдера и поддержки протокола OData. Для подключения MariaDB через EF Core нужен Pomelo.

Почему конкретные формы недоступны или ограничены, см. в разделе
[«Поддержка фич по провайдерам»](../advanced/limitations.md#provider-feature-limitations).
Все комбинации со знаком **—** перечислены в
[реестре нереализованных фич](provider-registry.md#нереализованные-фичи).
Другие SQL-операции и подробности диалектов см. в
[детальной матрице SQL-операций](../connecting-providers/overview.md#матрица-поддержки).

## Категории API

Категория показывает назначение API. Например, `GroupBy` относится к `query.compose`,
даже если конкретный провайдер отклоняет группировку. В классификации 17 категорий,
включая нативные API источников. Числа ниже в сумме дают 97 фич каталога; у `provider.native` фич каталога нет.

| Область API | Категория | Что входит | Фичи |
|---|---|---|---|
| Query | `query.compose` — построение и композиция | Источники `From`, `EntityBuilder`, соединения, фильтры, группировка, сортировка, проекции, подзапросы, CTE, окна, множества, загрузка связей, векторные запросы | **24 фичи:** [`QCC-001`](index.md#qcc-001), [`QCC-002`](index.md#qcc-002), [`QCC-003`](index.md#qcc-003), [`QCC-004`](index.md#qcc-004), [`QCC-005`](index.md#qcc-005), [`QCC-006`](index.md#qcc-006), [`QCC-007`](index.md#qcc-007), [`QCC-008`](index.md#qcc-008), [`QCC-009`](index.md#qcc-009), [`QCC-010`](index.md#qcc-010), [`QCC-011`](index.md#qcc-011), [`QCC-012`](index.md#qcc-012), [`QCC-013`](index.md#qcc-013), [`QCC-014`](index.md#qcc-014), [`QCC-015`](index.md#qcc-015), [`QCC-016`](index.md#qcc-016), [`QCC-017`](index.md#qcc-017), [`QCC-018`](index.md#qcc-018), [`QCC-019`](index.md#qcc-019), [`QCC-020`](index.md#qcc-020), [`QCC-021`](index.md#qcc-021), [`QCC-022`](index.md#qcc-022), [`QCC-023`](index.md#qcc-023), [`QCC-024`](index.md#qcc-024) |
| Query | `query.execute` — выполнение | Пользовательские операции `QueryCommand`, подготовленные команды, готовые результаты и скаляры, асинхронное перечисление, отмена, JSON/CSV, чтение потоков | **7 фич:** [`QEX-001`](index.md#qex-001), [`QEX-002`](index.md#qex-002), [`QEX-003`](index.md#qex-003), [`QEX-004`](index.md#qex-004), [`QEX-005`](index.md#qex-005), [`QEX-006`](index.md#qex-006), [`QEX-007`](index.md#qex-007) |
| Query | `query.functions` — общие функции | Вся ветка `SqlFunctions.Sql.*` (`CommonFunctions`), а также другие общие маркеры функций, например `VectorDistance` | **6 фич:** [`QFN-001`](index.md#qfn-001), [`QFN-002`](index.md#qfn-002), [`QFN-003`](index.md#qfn-003), [`QFN-004`](index.md#qfn-004), [`QFN-005`](index.md#qfn-005), [`QFN-006`](index.md#qfn-006) |
| Query | `query.linq` — LINQ и репозитории | `IQueryable`-интеграция, `IRepository`, `RepositoryContext`, операторы репозитория | **3 фичи:** [`QLN-001`](index.md#qln-001), [`QLN-002`](index.md#qln-002), [`QLN-003`](index.md#qln-003) |
| Query | `query.sql` — SQL в запросах | `FromSql`, `WithSql`, `PrepareFromSql`, `ToSql`, параметры текстового представления запроса и встроенные SQL-формы | **3 фичи:** [`QSL-001`](index.md#qsl-001), [`QSL-002`](index.md#qsl-002), [`QSL-003`](index.md#qsl-003) |
| Общие сервисы Data | `data.context` — создание и жизнь контекста | Регистрация, DI, конфигурация `DataContextBuilder`, владение ресурсом источника и его освобождение | **4 фичи:** [`DCX-001`](index.md#dcx-001), [`DCX-002`](index.md#dcx-002), [`DCX-003`](index.md#dcx-003), [`DCX-004`](index.md#dcx-004) |
| Общие сервисы Data | `data.mapping` — сопоставление данных | Модели, атрибуты, метаданные, связи, фильтры сущностей, колонки, конвертеры и сопоставление вариантов | **3 фичи:** [`DMP-001`](index.md#dmp-001), [`DMP-002`](index.md#dmp-002), [`DMP-003`](index.md#dmp-003) |
| Общие сервисы Data | `data.routing` — маршрутизация и шардирование | Топологии, маршруты, привязка к узлу, шарды, бакеты, fan-out | **3 фичи:** [`DRT-001`](index.md#drt-001), [`DRT-002`](index.md#drt-002), [`DRT-003`](index.md#drt-003) |
| Общие сервисы Data | `data.observation` — наблюдение и политики | Перехватчики, наблюдение за подготовкой, журналирование и политики доступа | **5 фич:** [`DOB-001`](index.md#dob-001), [`DOB-002`](index.md#dob-002), [`DOB-003`](index.md#dob-003), [`DOB-004`](index.md#dob-004), [`DOB-005`](index.md#dob-005) |
| Надстройка Data | `data.write` — изменения данных | Insert, update, delete, merge, bulk, `Returning` и `OutputInto` | **13 фич:** [`DWR-001`](index.md#dwr-001), [`DWR-002`](index.md#dwr-002), [`DWR-003`](index.md#dwr-003), [`DWR-004`](index.md#dwr-004), [`DWR-005`](index.md#dwr-005), [`DWR-006`](index.md#dwr-006), [`DWR-007`](index.md#dwr-007), [`DWR-008`](index.md#dwr-008), [`DWR-009`](index.md#dwr-009), [`DWR-010`](index.md#dwr-010), [`DWR-011`](index.md#dwr-011), [`DWR-012`](index.md#dwr-012), [`DWR-013`](index.md#dwr-013) |
| Надстройка Data | `data.schema` — схема и миграции | Создание таблиц, временные таблицы и представления, truncate, история и API design-time миграций | **6 фич:** [`DSC-001`](index.md#dsc-001), [`DSC-002`](index.md#dsc-002), [`DSC-003`](index.md#dsc-003), [`DSC-004`](index.md#dsc-004), [`DSC-005`](index.md#dsc-005), [`DSC-006`](index.md#dsc-006) |
| Надстройка Data | `data.commands` — выполнение команд | Пакеты, процедуры, табличные параметры, исполнение SQL-команд вне `QueryCommand` | **5 фич:** [`DCM-001`](index.md#dcm-001), [`DCM-002`](index.md#dcm-002), [`DCM-003`](index.md#dcm-003), [`DCM-004`](index.md#dcm-004), [`DCM-005`](index.md#dcm-005) |
| Надстройка Data | `data.sessions` — управление сеансом | Транзакционный контракт контекста (`ITransactionManager`) | **4 фичи:** [`DSS-001`](index.md#dss-001), [`DSS-002`](index.md#dss-002), [`DSS-003`](index.md#dss-003), [`DSS-004`](index.md#dss-004) |
| Специализированные API | `provider.native` — API источников | Нативные функции провайдеров, типы драйверов, особенности контекстов, OData, файловые запросы и Valkey Search | **0 фич** — нативные API провайдеров не входят в каталог |
| Специализированные API | `spi.engine` — контракты расширения движка | Роли планировщика, исполнителя и материализатора, компоненты запроса, выражения, посетители и рендереры диалектов | **3 фичи:** [`SPE-001`](index.md#spe-001), [`SPE-002`](index.md#spe-002), [`SPE-003`](index.md#spe-003) |
| Специализированные API | `package.extensions` — операторы дополнительного пакета | `nextorm.extensions`, включая `SelectGroup` и операторы экстремальных строк | **3 фичи:** [`PEX-001`](index.md#pex-001), [`PEX-002`](index.md#pex-002), [`PEX-003`](index.md#pex-003) |
| Специализированные API | `package.integration` — адаптеры и инструменты | EF Core, LINQPad и генерация EDM. Командный интерфейс миграций учтён отдельно от CLR-символов | **5 фич:** [`PIN-001`](index.md#pin-001), [`PIN-002`](index.md#pin-002), [`PIN-003`](index.md#pin-003), [`PIN-004`](index.md#pin-004), [`PIN-005`](index.md#pin-005) |

**Целевой базовый контракт Query** охватывает встроенные операции `QueryCommand`,
все `SqlFunctions.Sql.*` и конструкции C#, которые NextORM транслирует в SQL.
К ним относятся арифметические и логические операции, `?:`, `??`, преобразования
типов и поддерживаемый доступ к членам. Операторы `nextorm.extensions` выделены
в отдельную категорию.

**Целевой базовый контракт Data** охватывает `DataContext` / `IDataContext` и общие
сервисы контекста, включая настройку, сопоставление, маршрутизацию и наблюдение.
Запись, работа со схемой, отдельные команды и управление сеансом зависят от
возможностей источника. Проверяйте реализацию конкретной фичи по
[матрице поддержки](#матрица-поддержки).
