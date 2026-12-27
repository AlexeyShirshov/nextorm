# Nextorm - высокопроизводительный zero-sql ORM

Эта документация предназначена для разработчиков на .NET, которым нужно выполнять запросы к базе данных из типизированных C#-выражений. Путь ниже ведёт от установки пакетов к первому запросу SQLite, а затем показывает, как отфильтровать строки, выбрать нужные поля и соединить таблицы. Здесь рассматривается API запросов NextORM, а не проектирование баз данных и не основы SQL.

## С чего начать

1. [Установите NextORM и пакет провайдера](getting-started/01-installation.md).
2. [Выполните первый запрос](getting-started/02-quickstart.md).
3. [Отфильтруйте строки](guide/03-filtering-where.md).
4. [Выберите нужные поля](guide/02-projections.md).
5. [Соедините таблицы](guide/04-joins.md).

Если проект уже настроен, откройте нужную тему в каталоге документации ниже.

Большую выборку можно [читать построчно](engine/02-execution-and-rows.md#терминалы-и-формы-результата),
не загружая её целиком в память. При [потоковом экспорте в JSON или CSV](guide/30-streaming-data.md)
Nextorm не создаёт объект результата для каждой строки.

Если вы распределяете данные по нескольким серверам, в руководстве [«Шардирование и горизонтальное партиционирование»](guide/35-sharding-and-horizontal-partitioning.md)
показано, как направлять операции чтения и записи по ключу шардирования.

Для семантического поиска используйте `VectorSearch`: он находит ближайших соседей в PostgreSQL
с pgvector, SQL Server 2025+, MariaDB 11.7+, ClickHouse 25.8 или в
[существующем векторном индексе Valkey Search](connecting-providers/valkey.md#найдите-ближайшие-векторы).
Подробнее — в руководстве [«ИИ и векторный поиск»](guide/36-ai-and-vector-search.md).

В PostgreSQL 19 можно [вставить строку или вернуть существующую](guide/17-insert-statement.md#postgresql-19-вставка-или-возврат-существующей-строки),
[управлять обработкой NULL в оконных функциях](guide/11-window-functions.md#обработка-null-в-оконных-функциях-postgresql-19)
и [экспортировать JSON через нативный COPY](connecting-providers/postgres.md#нативный-экспорт-json-через-copy-postgresql-19).

## Русская документация

### Начало работы

- [Установка](getting-started/01-installation.md)
- [Быстрый старт](getting-started/02-quickstart.md)
- [Сущности и метаданные](getting-started/03-entities-and-metadata.md)
- [Внедрение зависимостей](getting-started/04-dependency-injection.md)
- [Генерация моделей из существующей базы данных](getting-started/05-existing-database.md)

### Руководство

- [Источники запроса](guide/01-query-sources.md)
- [Проекции](guide/02-projections.md)
- [Фильтрация (WHERE)](guide/03-filtering-where.md)
- [Соединения (JOIN)](guide/04-joins.md)
- [Группировка и агрегаты](guide/05-grouping-and-aggregates.md)
- [Сортировка и постраничный вывод](guide/06-sorting-and-paging.md)
- [Подзапросы](guide/07-subqueries.md)
- [Операции над множествами](guide/08-set-operations.md)
- [SELECT DISTINCT](guide/09-distinct.md)
- [Обобщённые табличные выражения (CTE)](guide/10-cte.md)
- [Оконные функции](guide/11-window-functions.md)
- [Пользовательские функции](guide/12-user-defined-functions.md)
- [Табличные функции](guide/13-table-valued-functions.md)
- [Сырой SQL](guide/14-raw-sql.md)
- [Хинты запросов](guide/15-query-hints.md)
- [Поддержка JSON в разных провайдерах](guide/16-json.md)
- [Изменение данных (INSERT)](guide/17-insert-statement.md)
- [Изменение данных (DELETE)](guide/18-delete-statement.md)
- [Изменение данных (UPDATE)](guide/19-update-statement.md)
- [Материализация запроса в таблицу](guide/20-create-table-as.md)
- [Слияние данных (MERGE / upsert)](guide/21-merge-statement.md)
- [Массовая вставка (bulk)](guide/22-bulk-insert.md)
- [Транзакции](guide/23-transactions.md)
- [Колонки-длительности (TimeSpan)](guide/24-duration-columns.md)
- [Выполнение утверждений одним батчем](guide/25-sql-batch.md)
- [Оптимистичная конкурентность и отслеживание изменений](guide/26-optimistic-concurrency.md)
- [Range-колонки (диапазон, хранимый парой скалярных колонок)](guide/27-range-columns.md)
- [Потоковое чтение больших объектов (BLOB/CLOB)](guide/28-large-objects.md)
- [Динамические колонки](guide/29-dynamic-columns.md)
- [Потоковое сохранение данных](guide/30-streaming-data.md)
- [Специфичные для провайдеров возможности](guide/31-provider-specific-features.md)

### Движок

- [Как работает движок](engine/index.md)
- [Построение запроса: fluent к SQL](engine/01-query-pipeline.md)
- [Исполнение и строки](engine/02-execution-and-rows.md)
- [Кэш планов и переиспользование](engine/03-plan-cache-and-reuse.md)
- [Жизненный цикл команды запроса](engine/04-query-command-lifecycle.md)

### Связи

- [Связи и однозапросная загрузка](relationships/relationships.md)
- [Неявные навигационные запросы](relationships/implicit-navigation.md)
- [Жадная загрузка дочерних коллекций](relationships/eager-loading.md)
- [Постраничная выборка на родителя при жадной загрузке](relationships/eager-loading-per-parent-paging.md)

### Инфраструктура

- [Подключения](infrastructure/01-connections.md)
- [Интерцепторы](infrastructure/02-interceptors.md)
- [Конвертеры значений и JSON-колонки](infrastructure/03-value-converters.md)
- [Логирование](infrastructure/04-logging.md)
- [Телеметрия](infrastructure/06-telemetry.md)

### Скалярные функции

- [Обзор](scalar-functions/index.md)
- [Строковые функции](scalar-functions/01-string-functions.md)
- [Математические функции](scalar-functions/02-math-functions.md)
- [Дата и время](scalar-functions/03-date-and-time.md)
- [Условные функции и приведение](scalar-functions/04-conditionals-and-conversion.md)
- [Агрегаты](scalar-functions/05-aggregates.md)
- [Массивы](scalar-functions/06-arrays.md)
- [JSON и XML](scalar-functions/07-json-and-xml.md)
- [Справочник по провайдерам](scalar-functions/08-reference.md)
- [Системные функции](scalar-functions/09-system-functions.md)
- [Последовательности и генераторы UUID](scalar-functions/10-sequences.md)

### Подключение провайдеров

- [Обзор провайдеров](connecting-providers/overview.md)
- [SQLite](connecting-providers/sqlite.md)
- [libSQL](connecting-providers/libsql.md) — выполнение SQL на удалённом сервере или работа с локальной репликой через совместимый сервер синхронизации.
- [SQL Server](connecting-providers/sqlserver.md)
- [PostgreSQL](connecting-providers/postgres.md)
- [PgInline](connecting-providers/pginline.md) — выполнение запросов на встроенном PostgreSQL в вашем процессе, без Npgsql.
- [MySQL](connecting-providers/mysql.md)
- [MariaDB](connecting-providers/mariadb.md)
- [ClickHouse](connecting-providers/clickhouse.md)
- [MongoDB](connecting-providers/mongodb.md) — чтение, вставка, обновление и удаление документов в коллекции, сопоставленной с типом C#.
- [Valkey](connecting-providers/valkey.md) — чтение через существующий индекс Valkey Search.
- [Файлы](connecting-providers/file.md) — запросы на чтение к локальным CSV-файлам и листам Excel (`.xlsx`).
- [OData](connecting-providers/odata.md) — запросы на чтение к сервисам OData v4.
- [In-memory](connecting-providers/in-memory.md)

### Сравнения

- [Сравнения](comparisons/index.md)

### Продвинутое

- [Глобальные фильтры запросов](advanced/query-filters.md)
- [Интеграция с Entity Framework Core](advanced/integration-efcore.md)
- [Ограничения и что вне области](advanced/limitations.md)
- [Расширяемость: пользовательские SQL-диалекты и рендереры](advanced/extensibility.md)
- [Краткий справочник API](advanced/api-reference.md)

### Введение

- [Обзор](overview.md)
- [Постановка задачи](motivation.md)

## Overview

Nextorm выполняет две основные функции:

- Генерация SQL-кода
- Преобразование (mapping) реляционных данных в структуры языка (фреймворка): классы, примитивные типы, массивы, списки и т.д.

Nextorm использует библиотеки уровня протокола (например, SqlClient для Microsoft SQL Server или SQLite
для SQLite) и предназначена для создания высокопроизводительного слоя доступа к данным, независимого от
SQL и конкретной СУБД.

## Документация на английском

Полное руководство: [docs/index.md](../index.md).
