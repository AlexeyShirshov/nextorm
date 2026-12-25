# Возможности: Nextorm против Dapper, linq2db и EF Core

Используйте матрицу, чтобы проверить, какие конструкты запросов и функции доступа к данным
предоставляет каждая библиотека. В каждой строке указан конструкт, а в столбцах — статус его
поддержки. **yes** означает полноценную поддержку через публичный API библиотеки; **partial** —
возможность поддерживается с оговорённым ограничением либо ещё не реализована, хотя её можно
реализовать; **no** — возможность не поддерживается. В ячейке Nextorm может быть указано ограничение
самой СУБД. Учитывайте его при выборе провайдера; оно не меняет оценку библиотеки в целом. Столбец
linq2db опирается на [публичный API версии 6.5.1](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/PublicAPI/PublicAPI.Shipped.txt)
и реализации провайдеров на том же теге. Сырой SQL и пользовательский маппинг SQL считаются
обходными путями, кроме строк, которые явно их сравнивают. Генерация по схеме и интеграция с EF Core
учитывают отдельные инструменты и пакеты.

Строки сгруппированы по областям — запросы, типы и маппинг, провайдерные функции, запись, модель и
инструменты. Строка **Итого** считает yes / partial / no в каждом столбце (`n/a` не учитывается,
перечень провайдеров не оценивается). Это простой подсчёт, а не оценка пригодности: выбирайте по
обязательным для приложения возможностям и ограничениям целевого провайдера. Ширина API по каждому
движку описана на странице [«Функции провайдеров»](provider-features.md). В столбце EF Core
приведены примеры провайдеров Microsoft и других разработчиков. Совместимость с основной
версией EF Core проверяйте по ссылке на каталог.

| Область | Nextorm | linq2db | EF Core |
|---|---|---|---|
| Поиск ближайших соседей по векторам и значения/операции pgvector | yes (общий API поиска ближайших соседей для PostgreSQL и SQL Server 2025+; типы pgvector и маркеры PostgreSQL сохранены) | partial (`SqlFn.VectorDistance` с сортировкой и `Take` для точного поиска на SQL Server 2025+; встроенного API `VECTOR_SEARCH` и операторов pgvector нет) | partial (поддержка провайдера Npgsql; не перевод nextorm) |
| Проекции (сущность, DTO, anonymous, record, tuple, скаляр; несопоставленные колонки через `SqlFunctions.Column`) | yes | yes | yes |
| Предикаты (`WHERE`: сравнение, `and`/`or`/`!`, арифметика, битовые операции/сдвиг) | yes | yes | yes |
| Null-safe-сравнение (`IS [NOT] DISTINCT FROM`; `SqlFunctions.Sql.is_distinct_from` / `is_not_distinct_from`) | yes (нативно на PostgreSQL, SQLite и MySQL/MariaDB; эмуляция в SQL Server и ClickHouse) | yes (`Sql.Is[Not]DistinctFrom`; покрытие зависит от провайдера) | no |
| JOIN (`INNER`/`LEFT`/`RIGHT`/`FULL`/`CROSS`, join к производным таблицам, до 8 источников) | yes (`FULL JOIN` не на MySQL/MariaDB) | yes | partial (`RIGHT`/`FULL` требуют обхода) |
| Именованные алиасы join (`Alias.<Name>`) | yes (только SQL-провайдеры) | no | no |
| `APPLY` / `LATERAL` | yes (выключено там, где у движка нет lateral-источника) | yes | partial |
| Строгость join (`ANY`/`ALL`/`ASOF`) и `GLOBAL` в ClickHouse | yes | yes | no |
| Подзапросы (`FROM`, скалярные, коррелированные `EXISTS`/`IN`/`ANY`/`ALL`) | yes (in-memory вычисляет только глубину один) | yes | yes |
| `IN` по списку/массиву | yes | yes (`Contains`; отдельного API ClickHouse `GLOBAL IN` нет) | yes |
| `GROUP BY` / `HAVING` / агрегаты (`FILTER`, ClickHouse `-If`, статистические/квантильные/ordered-семейства) | yes | partial (`Sql.Window` поддерживает статистические и ordered-set функции и фильтры агрегатов там, где они доступны; отдельного семейства ClickHouse `-If` нет) | partial (нет `FILTER`, меньше семейств агрегатов) |
| `ROLLUP` / `CUBE` / `GROUPING SETS` / `WITH TOTALS` | yes | partial (нет ClickHouse `WITH TOTALS`) | partial |
| `LIMIT n BY expr` | yes на ClickHouse | no | no |
| Модификаторы запроса ClickHouse (`FINAL`, `SAMPLE`, `PREWHERE`, `SETTINGS`) | yes | partial (только `FINAL` и `SETTINGS`) | no |
| `ORDER BY` / пагинация (`LIMIT`/`OFFSET`/`TOP`/`FETCH`) | yes | yes | yes |
| Оконные функции (`OVER`, ранжирование, рамковые агрегаты, `lag`/`lead`, перцентили) | yes (именованные окна, `GROUPS`/`EXCLUDE`) | partial ([`Sql.Window`](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md) поддерживает `GROUPS`/`EXCLUDE` на PostgreSQL и SQLite; именованных объявлений `WINDOW` нет) | partial |
| Операции над множествами (`UNION`/`UNION ALL`/`INTERSECT`/`EXCEPT`, `ALL` где он есть у движка) | yes | yes | yes |
| `DISTINCT ON` / `WITH TIES` / `TABLESAMPLE` | yes (по провайдерам) | partial ([`DistinctBy`](https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/Linq/DistinctByMethodTests.cs#L488-L521) генерирует `DISTINCT ON` на PostgreSQL для совместимых запросов; `TakeHints.WithTies` на SQL Server и ClickHouse; отдельного API `TABLESAMPLE` нет) | no |
| CTE (рекурсивные, типизированные `AsCte`/`AsRecursiveCte`; data-modifying CTE на PostgreSQL) | yes | partial (`AsCte`/`GetCte`; нет модифицирующего CTE как источника на PostgreSQL) | partial (нет data-modifying CTE) |
| Выбор экстремальной строки (`SelectWhereMax`/`SelectWhereMin`) | yes | partial (оконные функции + `OrderBy`/`Take`) | partial (`OrderBy`+`First`) |
| Per-query переопределения источника (таблица/схема/база/сервер) | yes | yes (`TableName`/`SchemaName`/`DatabaseName`/`ServerName`, если позволяет провайдер) | partial (на уровне модели) |
| Вариант сопоставления времени выполнения (имена таблицы/схемы/колонок и префикс параметров в пределах команды, по ключу) | yes (`IEntityVariantResolver` + `IEntityMetadataProvider`, явный вариант в `From` или `CreateMergeBuilder`, метаданные, планы и префиксы параметров изолированы по варианту) | partial (per-connection `MappingSchema` переименовывает таблицы и колонки; нет варианта на команду и изоляции планов по варианту) | partial (база на арендатора — только выбором строки подключения на экземпляр `DbContext`, а переключение требует времени жизни `Transient`; схема на арендатора по документации не поддерживается; переименования во время запроса нет) |
| Маршрутизация запроса на сервер по типу сущности (правила по структуре и по данным, пиннинг хоста, транзакция на маршрутизированном хосте) | yes (`[RouteTo]`, `RouteNamespace`/`RouteAssembly`, собственный `IEntityRouteResolver`, `RoundRobinTopology`, `PinHost`, `IRoutedTransactionManager`) | no (соединение фиксировано на экземпляр `DataConnection`; правил на тип нет) | partial (строка подключения на экземпляр `DbContext`; правил на тип сущности и роутинга внутри одного контекста нет) |
| Шардирование (размещение по бакетам и сбор по бакетам) | yes (кольцо консистентного хеширования бакетов по шардам, соединение на шард, `AcrossBuckets()` возвращает по вектору результата на бакет без склейки на клиенте) | no | no (балансировка по нескольким хостам на уровне провайдера, например Npgsql `Load Balance Hosts` / `Target Session Attributes`, выбирает хост при открытии соединения и роутингом не является) |
| Temporal-таблицы (`FOR SYSTEM_TIME`) | yes (SQL Server, MariaDB) | partial (хинты `TemporalTable*` на SQL Server; отдельного temporal API для MariaDB нет) | partial (только SQL Server) |
| Блокировки строк (`FOR UPDATE`/`FOR SHARE`, `NOWAIT`/`SKIP LOCKED`) | yes | yes | no (только сырой SQL) |
| Хинты запроса / таблицы / индекса | yes | partial | no (сырой SQL или интерцептор) |
| Сырой SQL (целый запрос, composable-источник, сырые команды с параметрами/выходными параметрами/несколькими наборами результатов) | yes | yes | yes |
| Батч чтения с несколькими наборами результатов за один вызов | yes ([подготовка и повторное выполнение типизированного батча](../guide/25-sql-batch.md#как-подготовить-батч-для-повторного-выполнения); PostgreSQL, SQL Server, MySQL, MariaDB, SQLite) | yes (`QueryMultipleAsync` с сырым SQL; компиляции LINQ-батча нет) | no (можно использовать драйвер напрямую) |
| Хранимые процедуры (`ExecuteProcedure`, `CommandType.StoredProcedure`) | yes (SQL Server, PostgreSQL, MySQL/MariaDB) | yes | yes |
| Потоковое чтение результата (поток LOB, `ToDataReader`) | yes (чтение LOB зависит от провайдера) | partial (`ExecuteReader` для сырых команд; нет терминала LINQ для reader или LOB) | partial (сырой reader) |
| Экспорт result-set в поток (JSON, CSV) | yes | partial (клиентская сериализация) | partial (клиентская сериализация) |
| `CASE WHEN` / тернарный оператор / `switch`, `COALESCE`, числовой `CAST` | yes | yes | yes |
| Скалярные функции строк / математики / дат, `LIKE`, конкатенация, `NULLIF` | yes | yes | yes |
| CLR `Regex` (`IsMatch`/`Replace`, константный шаблон) | yes (PostgreSQL, MySQL/MariaDB, ClickHouse, SQLite, SQL Server 2025+) | no (встроенная трансляция этих методов CLR не найдена) | no |
| `string.Format` / интерполяция в SQL | yes (culture-invariant подмножество) | partial | no |
| Арифметика дат (`date_add`/`date_diff`/`date_trunc`/`end_of_month`/`date_from_parts`, `DateTime.Add*`) | yes | yes | yes |
| Полнотекстовый поиск | yes (SQL Server, PostgreSQL, MySQL/MariaDB; SQLite FTS3/4/5 — запрос + `FROM`, билдер FTS5 maintenance/control) | yes | partial |
| Условные функции (`iif`/`choose`/`multi_if`) | yes | partial (`SqlFn.Iif`/`Choose` на SQL Server; отдельного ClickHouse `multi_if` нет) | no |
| Пользовательские скалярные функции | yes (`[SqlFunction]`) | yes (`[Sql.Function]` / `[Sql.Expression]`) | yes |
| Табличные функции | yes (runtime-фабрики `TvfEntityBuilder<T>`) | yes (`TableFunction`; TVF из БД можно скаффолдить) | yes |
| Динамическая схема результата табличных функций | yes | no | no |
| Нативный источник `PIVOT` / `UNPIVOT` | yes (SQL Server) | no | no |
| `FOR JSON` / `FOR XML` | yes (SQL Server) | no (нет отдельного API запроса) | partial |
| Методы XML-типа (`.value`/`.query`/`.exist`/`.nodes`) | yes (SQL Server) | no (нет отдельного API методов XML) | no |
| `GREATEST` / `LEAST` | yes (обработка `NULL` зависит от провайдера) | partial (трансляция двухаргументных `Math.Max`/`Math.Min` зависит от провайдера) | partial |
| `STRING_AGG` / `ARRAY_AGG` | yes (`array_agg` на PostgreSQL) | yes | partial |
| Конвертеры значений | yes | yes | yes (`HasConversion`) |
| Динамические колонки (хранилище `[DynamicColumns]`) | yes | yes | no (обход через JSON/TPH) |
| JSON-колонка ↔ объект | yes | partial | yes (JSON-колонки) |
| Колонки-длительности / interval | yes (PostgreSQL `interval` → `TimeSpan` — только для представимых значений с нулевыми месяцами) | yes | partial (маппинг interval провайдером) |
| Нативные JSON-документы | yes на PostgreSQL | partial (маппинг `json`/`jsonb`; примеры PostgreSQL [`@>`][json-contains] и [`#>>`][json-path] определяют собственный маппинг SQL) | partial (маппинг JSON-колонок + Npgsql `EF.Functions.Json*`) |
| JSON-скаляры (`json_value`/`json_query`/`json_modify`, `isjson`) | yes (SQL Server, MySQL/MariaDB) | partial (все четыре через `SqlFn` на SQL Server; для MySQL/MariaDB такого набора нет) | partial |
| Строковый JSON + нативные JSON- и dictionary-функции (ClickHouse) | yes на ClickHouse | no | no |
| Массивы и higher-order функции (`cardinality`/`array_*`/`@>`/`&&`, `Array(T)`, `ARRAY JOIN`) | yes на PostgreSQL и ClickHouse | partial (функции и операторы массивов PostgreSQL; нет отдельного API функций высшего порядка или `ARRAY JOIN` для ClickHouse) | partial |
| Row values / tuple (`ROW`/`(a, b)`, доступ к элементу, сравнение строк) | yes — PostgreSQL `ROW`/`(row).fN` и ClickHouse `tuple`/`tupleElement`; плоский `(a, b)` в MySQL/MariaDB/SQLite | yes (`Sql.Row`; эмуляция там, где у провайдера нет нативной строки) | partial |
| Range-типы и range поверх пары скалярных колонок (`Range<T>`, `Overlaps`, `range_contains`, инспекция границ) | yes — нативные range/multirange на PostgreSQL; пара скалярных колонок (`[RangeColumns]`) в остальных | partial (только провайдерный маппинг `NpgsqlRange<T>`/multirange; нет переносимого `Range<T>`/пары) | partial |
| Collation и ordinal-семантика строк | yes | partial | partial |
| Соглашения об именах (например snake_case) | yes (opt-in, встроенный `SnakeCaseNamingConvention`) | partial (нет встроенного соглашения) | partial |
| Квотирование идентификаторов | yes (opt-in) | yes (включено по умолчанию) | yes (всегда) |
| Регистр ключевых слов SQL (upper/lower) | yes (opt-in `KeywordCase.Upper`) | no (ключевые слова выводятся в каноническом регистре провайдера) | no |
| `INSERT` / `UPDATE` / `DELETE` / `MERGE` | yes | yes | partial (нет `MERGE`) |
| Возврат затронутых строк | yes | yes | partial (`ExecuteUpdate`/`ExecuteDelete` возвращают счётчик; значения строк — через `SaveChanges`) |
| Массовое копирование / вставка / временные таблицы | partial (нативный `COPY`/`SqlBulkCopy` или пакетный `VALUES`, `ToTable`/`ToTempTable` — уже, чем bulk/temp-поверхность linq2db) | yes | partial |
| Табличные параметры | yes (нативно в SQL Server; эмуляция массивом/JSON/`Array(T)`+`arrayJoin` в PostgreSQL, MySQL/MariaDB, SQLite и ClickHouse) | partial (нативно в SQL Server через `DataParameter` и `DataType.Structured`) | no |
| `CREATE TABLE AS SELECT`, временные таблицы | yes | partial (`TempTable` может заполнить таблицу из запроса отдельными командами создания и вставки) | no |
| `TRUNCATE` | yes (SQLite/in-memory отклоняют) | yes | no (только сырой SQL) |
| Оптимистичная конкурентность | partial (явный паттерн с токеном; метаданных concurrency-токена нет) | yes | yes |
| `OUTPUT ... INTO` | yes (SQL Server) | partial (`…WithOutputInto` пишет в таблицу; одновременно вернуть строки вызывающему коду нельзя) | no |
| Транзакции (собственные и переданные извне) | yes (SQLite, PostgreSQL, SQL Server, MySQL/MariaDB; ClickHouse и in-memory отклоняют) | yes | yes |
| Savepoints (создание / откат к / освобождение) | yes (через `ITransactionManager`; release в SQL Server — no-op, в ClickHouse их нет) | partial (через `DbTransaction`, если позволяет провайдер) | yes (методы savepoint у `IDbContextTransaction`; зависит от провайдера) |
| Поиск по захваченной коллекции (`dict[column]`, `list[column]`) | yes | no (поддержан только `Contains` → `IN`) | no (индексатор не транслируется; клиентская оценка заблокирована) |
| Класс сущности необязателен (запрос без маппинга типа) | yes | partial | no |
| Навигационные свойства / связи / eager loading | partial (декларативные метаданные O2M/M2O/O2O/M2M, `JoinInto`, eager loading `LoadWith` — split или single-query, вложенность уровня 2+ с единым режимом на граф и порядком/top-N на уровне — и неявная навигация по объявленным связям; вывод по конвенции FK отсутствует и в linq2db) | yes (`[Association]`, `LoadWith`) | yes |
| Конфигурация контекста, логирование и DI | yes | yes | yes |
| Кэш планов запросов | yes | yes (компилируемые запросы, кэш запросов) | yes |
| Явная переиспользуемая буферизованная команда запроса | yes (`PrepareBuffered()` / `IPreparedBufferedQueryCommand<TResult>`) | no (`CompiledQuery.Compile` возвращает делегат) | no |
| Отслеживание изменений / identity map | no (по замыслу) | no (явные команды записи и оптимистичные блокировки) | yes |
| Миграции | partial (поставляемый офлайн-цикл: [генерация DDL из C# моделей](../migrations/index.md) со снимками — начальная, инкрементная, baseline существующей БД, шардированные наборы; применение проверенного SQL через goose, без рантайма) | partial (schema API; миграции через сторонние) | yes |
| Генерация по существующей БД | partial ([поставляемый отдельный CLI](../advanced/schema-scaffolding.md): генерация по живой БД для SQLite, PostgreSQL, MySQL, MariaDB и SQL Server; для ClickHouse — только генератор по переданным метаданным) | yes ([CLI и T4](https://github.com/linq2db/docs/blob/master/source/articles/CLI.md)) | yes ([CLI и консоль диспетчера пакетов Visual Studio](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/)) |
| Интеграция с EF Core | yes (read-only MVP, `nextorm.entityframeworkcore`) | yes (`linq2db.EntityFrameworkCore`) | n/a |
| Драйвер LINQPad | yes ([отдельный драйвер](../advanced/linqpad-driver.md): динамический и статический режимы для SQLite, PostgreSQL, SQL Server, MySQL, MariaDB и ClickHouse; базис верификации по режимам см. в матрице) | yes ([LINQPad driver](https://github.com/linq2db/linq2db/tree/master/Source/LinqToDB.LINQPad)) | no |
| Провайдеры | SQL Server, PostgreSQL, MySQL, MariaDB, SQLite, ClickHouse, [libSQL (удалённый SQL и локальные реплики)](../connecting-providers/libsql.md), [MongoDB (базовые операции с документами)](../connecting-providers/mongodb.md), чтение из [Valkey Search](../connecting-providers/valkey.md), [CSV/XLSX](../connecting-providers/file.md) и [OData v4](../connecting-providers/odata.md), а также встроенные запросы в памяти | SQL Server, PostgreSQL, MySQL/MariaDB, SQLite, Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, ClickHouse, DuckDB, YDB; см. [перечень провайдеров linq2db 6.5.1](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB.CLI/SKILL.md#supported-provider-families) | SQL Server/Azure SQL, SQLite, Azure Cosmos DB for NoSQL и InMemory от Microsoft; PostgreSQL, MySQL/MariaDB, Oracle и [MongoDB](https://www.mongodb.com/docs/entity-framework/current/) от других разработчиков; см. [каталог провайдеров EF Core](https://learn.microsoft.com/en-us/ef/core/providers/) |
| `SelectMany` / `GroupJoin` | yes (формы LINQ-провайдера с условиями диалекта; см. [Проекции](../guide/02-projections.md#проекция-через-iqueryable)) | yes (трансляция в SQL) | yes |
| In-memory-провайдер (только чтение, зарегистрированные CLR-наборы) | yes | no | partial |
| Жизненный цикл соединения (`IConnectionManager`: переданное vs собственное, переиспользование, dispose) | yes | yes | yes |
| Расширяемость (диалект, `[SqlFunction]`/фабрики `TvfEntityBuilder<T>`, интерцепторы, глобальные фильтры, сырой SQL; плюс **компоненты запроса** — повторно используемые структурные операторы, добавляемые третьими сторонами без friend-доступа, с сохранением кэша планов и привязки параметров) | yes (компоненты запроса) | partial (`Sql.Ext`/`Sql.Function`/интерцепторы; нет структурного контракта компонентов) | partial (интерцепторы, глобальные фильтры; нет структурного контракта компонентов) |
| Политика доступа к сущностям (entity access policy) — авторизация операций над сущностями (сопоставленные типы сущностей и CRUD-операции, необходимые для SQL-команды) | yes ([`IEntityAccessPolicy`](../advanced/entity-access.md); непрозрачный SQL регулируется политикой raw SQL) | partial ([интерцепторы](https://linq2db.github.io/articles/general/interceptors.html) и [фильтры запросов](https://github.com/linq2db/linq2db/wiki/releases-and-roadmap); нужна собственная авторизация) | partial ([интерцепторы](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors) и [фильтры запросов](https://learn.microsoft.com/en-us/ef/core/querying/filters); нужна собственная авторизация) |
| Запрет сырого SQL на уровне процесса | yes ([`ConfigureRawSqlPolicy`](../advanced/entity-access.md); только SQL-контексты) | partial (собственная реализация через интерцепторы; нет отдельного переключателя политики) | partial (собственная реализация через интерцепторы; нет отдельного переключателя политики) |
| **Итого** | 82 / 5 / 1 | 41 / 32 / 15 | 27 / 33 / 27 |

## Где Nextorm впереди

Матрица показывает, какие конструкты поддерживают обе библиотеки и где их API различаются:

- Именованные окна, модифицирующие CTE PostgreSQL, темпоральные таблицы MariaDB и клаузы ClickHouse,
  в том числе `LIMIT BY`, `PREWHERE` и `WITH TOTALS`. Обе библиотеки поддерживают основные типы
  соединений, рекурсивные CTE, оконные функции и темпоральные запросы SQL Server с учётом
  ограничений провайдера.
- Несопоставленные колонки (`SqlFunctions.Column`), именованные алиасы join (`Alias.<Name>`) и per-query
  переопределения источника — каждое входит в ключ плана.

- **Multi-tenancy и шардирование без второй модели.** Для заданного ключа runtime-вариант
  сопоставления
  может переименовать таблицу, схему, колонки и префикс параметров. Метаданные, планы и префиксы
  параметров изолируются по варианту. Передайте вариант в `From` или `CreateMergeBuilder` либо
  настройте резолвер в контексте. Затем шардирование размещает один тип сущности на нескольких серверах.
  linq2db
  переименовывает через `MappingSchema` для соединения, а EF Core документирует шаблоны «колонка
  арендатора + `HasQueryFilter`» и «модель на арендатора». Ни у одной библиотеки нет варианта на
  команду
  или встроенного шардирования.
- `SelectWhereMax`/`SelectWhereMin` как отдельный оператор экстремальной строки с нативной стратегией на
  PostgreSQL и ClickHouse; linq2db собирает это из оконных функций и `OrderBy`/`Take`.
- `[JsonColumn]` с режимами хранения Auto/Native/Text — такого маппинга в linq2db нет.
- Полную явную поверхность записи: `INSERT`/`UPDATE`/`DELETE`/полный `MERGE`, сгенерированные ключи и
  возвращаемые строки, key upsert, массовая вставка, `CREATE TABLE AS SELECT`/временные таблицы,
  data-modifying CTE на PostgreSQL и транзакции — всё явными командами, без отслеживания изменений и
  `SaveChanges`.
- Декларативные связи и eager loading: O2M/M2O/O2O/M2M через `JoinInto`, плюс `LoadWith` (split-запрос по
  умолчанию, opt-in single-query, вложенность уровня 2+, порядок/top-N на родителя) и неявная навигация по
  объявленным связям, с глобальными фильтрами на дочерних уровнях.
- Пакет интеграции с EF Core (`nextorm.entityframeworkcore`), использующий соединение, маппинг модели и
  транзакцию EF.
- **Политики доступа к сущностям.** `IEntityAccessPolicy` разрешает или запрещает операцию по паре
  `(entityType, operation)` ещё до выполнения SQL и выдачи результатов — статически, на уровне процесса,
  либо динамически на контексте (`AddEntityAccessPolicy(...)`, в том числе через DI), рядом с процессным
  запретом сырого SQL (`ConfigureRawSqlPolicy`). В linq2db и EF Core такой точки решения нет: авторизация
  там — собственный код в интерцепторах / фильтрах запросов. См. [«Авторизацию доступа к сущностям»](../advanced/entity-access.md).
- **Zero-config миграция на NativeAOT.** Для проверенных провайдеров (SQLite, PostgreSQL, SQL Server,
  MySQL, MariaDB и ClickHouse) на .NET 11 `linux-x64` достаточно задать `PublishAot=true`.
  Не нужны compiled model,
  precompilation, opt-in анализатора или интерцепторов, регистрация сущностей и запросов, linker-
  дескрипторы или roots. EF Core требует compiled model и interceptor-based precompilation и не
  поддерживает динамически компонуемые запросы. Dapper требует `Dapper.AOT`, `[module: DapperAot]`,
  opt-in `InterceptorsNamespaces` и статически известный SQL. linq2db официально не поддерживает
  NativeAOT.

  На приложении отчётов по SQLite объёмом 13 ГБ Nextorm опубликовался нативно без изменений
  исходников
  (8.2 MB, 0.12 s, 30 MB RSS), а EF Core — 17.3 MB / 0.23 s / 42 MB после двух обходных решений для
  кодогенерации. NativeAOT поддерживает проверенные сценарии запросов, записи и сырого SQL
  для всех шести провайдеров. Мост EF Core требует JIT. Преимущество — в контракте
  миграции,
  а не в полном паритете возможностей под AOT. См. [руководство по
  NativeAOT](../infrastructure/05-nativeaot.md).
- Кросс-провайдерные row values, переносимый range поверх пары колонок (`[RangeColumns]`), index hints,
  настраиваемый регистр ключевых слов, полнотекстовый поиск вместе с SQLite-поверхностью FTS3/4/5 и
  билдером FTS5 maintenance/control, а также трансляцию CLR `Regex`.
- Два пути переиспользования (неявный кэш планов и явный `PrepareBuffered()`), параметризацию запросов и
  низкоаллокационный дизайн с бенчмарками на уровне или выше Dapper, EF Core и linq2db на поставляемых
  сценариях.

## Интерфейсные сущности без класса реализации

В Nextorm объявите плоский интерфейс и укажите его как тип сущности в `From<T>()`.
Генератор создаёт реализацию при компиляции: писать и регистрировать класс не нужно.
`Returning()` также может вернуть всю строку как объект этого интерфейса, если провайдер
поддерживает операцию. Тест SQLite NativeAOT подтверждает, что запрос к интерфейсу возвращает
те же идентификаторы, что и запрос к эквивалентному классу. Это не гарантия поддержки NativeAOT
для всех провайдеров и форм запросов. См. [пример запроса к интерфейсной сущности](../getting-started/03-entities-and-metadata.md#запросите-интерфейсную-сущность).

Разница между библиотеками не в самом использовании интерфейса, а в том, что и когда они генерируют:

| Библиотека | Как она работает с интерфейсными результатами |
|---|---|
| linq2db | [Документированный пример](https://github.com/linq2db/linq2db/wiki/Linq-To-DB-6) начинает запрос с конкретной сопоставленной сущности и обращается к её членам через интерфейс. В этом сценарии библиотека не генерирует реализацию из одного интерфейса. |
| EF Core | [Модель не принимает интерфейс как тип сущности](https://github.com/dotnet/efcore/blob/main/src/Shared/SharedTypeExtensions.cs#L42-L51). [Прекомпиляция запросов для NativeAOT](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries) генерирует код запроса и материализации, а не класс, реализующий интерфейс. |
| Dapper.Contrib | [`Get<T>()` и `GetAll<T>()`](https://github.com/DapperLib/Dapper.Contrib/blob/main/src/Dapper.Contrib/SqlMapperExtensions.cs#L185-L260) могут читать строки в интерфейс без пользовательского класса. Библиотека [создаёт прокси во время выполнения через `Reflection.Emit`](https://github.com/DapperLib/Dapper.Contrib/blob/main/src/Dapper.Contrib/SqlMapperExtensions.cs#L553-L598). |
| Dapper.AOT | Генерирует маппер строк при компиляции. [Типу результата нужен подходящий конструктор или фабрика](https://github.com/DapperLib/DapperAOT/blob/main/docs/rules/DAP050.md); маппер не генерирует реализацию из одного интерфейса. |
| NHibernate | [Интерфейсный прокси опирается на сопоставленный класс](https://nhibernate.info/doc/nhibernate-reference/persistent-classes.html#persistent-classes-poco-sealed). [Динамические модели](https://nhibernate.info/doc/nhibernate-reference/persistent-classes.html#persistent-classes-dynamicmodels) обходятся без класса, но используют словарь или `dynamic`, а не типизированный интерфейс. |

Сравнение основано на документации и исходном коде, а не на сравнительных запусках библиотек.

## Генерация по существующей базе

Если схема базы уже существует, сравните, какой код создают инструменты и как его обновлять:

- **Nextorm** создаёт классы C# с атрибутами маппинга и `RepositoryContext` с типизированными
  репозиториями поверх `IDataContext` приложения. [Отдельный CLI](../advanced/schema-scaffolding.md)
  поддерживает фильтры и JSON-конфигурацию, но не генерирует обёртки для хранимых процедур или
  табличных функций. Генератор ClickHouse принимает готовые метаданные вне CLI. Установка
  инструмента с NuGet.org и его запуск показаны в [примере с SQLite](../getting-started/05-existing-database.md).
- **linq2db** генерирует контекст данных и сопоставленные сущности. Его
  [CLI](https://github.com/linq2db/docs/blob/master/source/articles/CLI.md) поддерживает
  JSON-конфигурацию, генерацию маппинга для поддерживаемых серверных функций, в том числе
  табличных, и настройку через сборку или шаблон T4.
- **EF Core** генерирует классы сущностей и `DbContext` и может выводить связи по внешним ключам.
  [Руководство по генерации](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/)
  объясняет, как хранить свой код отдельно от перезаписываемых файлов.
  [EF Core Power Tools](https://github.com/ErikEJ/EFCorePowerTools/wiki/Reverse-Engineering) —
  отдельный проект с мастером Visual Studio и сохранением настроек для повторного запуска.
- **Dapper** [сопоставляет результаты запроса](https://github.com/DapperLib/Dapper#execute-a-query-and-map-it-to-a-list-of-typed-objects)
  с заданными типами или динамическими объектами. Основной пакет не генерирует модели из схемы БД.

## Запись и управление схемой

Эти различия влияют на то, как приложение записывает данные и с какими СУБД работает:

- **Отслеживание изменений и identity map**: каждая запись остаётся явной командой; нет `SaveChanges` и
  автоматического отслеживания. linq2db тоже выполняет запись явными командами; оптимистичная
  блокировка не подразумевает отслеживания изменений или identity map.
  В [примере своего Unit of Work](../guide/26-optimistic-concurrency.md#свой-трекер-изменений)
  приложение отслеживает статус заказа и сохраняет изменения в транзакции. Identity map в примере нет.
- **DDL / управление схемой**: у linq2db есть `CreateTable`/`DropTable` и schema API; Nextorm меняет схему
  только через `CREATE TABLE AS SELECT` — ad-hoc DDL идёт через `ExecuteRaw` (вне области).

SQL-провайдеры поддерживают коррелированные подзапросы произвольной глубины. In-memory-провайдер
один раз
на внешнюю строку вычисляет коррелированные скалярные и агрегатные формы, `EXISTS` и `IN` глубины
один.
Он отклоняет только более глубокие формы: внешнюю ссылку в проекции или `ORDER BY` внутреннего
запроса,
коррелированные `GROUP BY`/`HAVING` и асинхронный внутренний источник.

## Архитектурные различия

| Аспект | Nextorm | linq2db |
|---|---|---|
| Модель | Конструктор запросов и мапер без отслеживания изменений, с полной явной поверхностью записи (`INSERT`/`UPDATE`/`DELETE`/`MERGE`), массовой вставкой и транзакциями | Явный CRUD-ORM со связями; без автоматического отслеживания изменений |
| Требование к сущности | Класс сущности необязателен — маппинг атрибутами/fluent/конвенциями либо без него, через `From("table")` + `TableAlias` | Нужен сопоставленный класс (атрибуты, fluent или конвенции) |
| Переиспользование | Неявный кэш планов и `PrepareBuffered()` | Компилируемые запросы, кэш запросов |
| Потребление результата | Терминалы на запросе без материализации: потоковое чтение LOB одной колонки (`ToStream`/`ToTextReader`), `DbDataReader` во владении вызывающего (`ToDataReader`) и экспорт JSON/CSV (`WriteJson`/`WriteCsv`), стримящие строки без построения `TResult` | Типизированный запрос может отдавать сопоставленные результаты потоком. `ExecuteReader`/`DataReaderWrapper` даёт доступ к reader без материализации сущностей; отдельных терминалов для LOB и JSON/CSV нет |

## Итог

Если приложение читает данные, строит отчёты или явно изменяет существующую схему, сверьте
обязательные конструкты и ограничения нужного провайдера по строкам матрицы; сумма оценок сама по
себе не определяет выбор. Для своей нагрузки сравните провайдерные семейства функций, конструкты ClickHouse,
кросс-провайдерные row values и табличные функции. Также настраивается вывод SQL: квотирование
идентификаторов, соглашения об именах и регистр ключевых слов включаются явно и могут
переопределяться для команды.

Результаты бенчмарков показывают меньшие аллокации и результаты не ниже Dapper, EF
Core и linq2db на поставляемых сценариях SQLite; эти замеры не предсказывают результат для любой
нагрузки. В проверенной области NativeAOT для Nextorm достаточно `PublishAot=true`, тогда как EF
Core требует compiled model и precompilation, а Dapper — opt-in AOT-пакет. Если нужны маппинги
для существующей схемы, сравните возможности генераторов. Например, linq2db генерирует маппинг
табличных функций, а EF Core создаёт модель с поддержкой отслеживания изменений и миграций.

## См. также

- [Функции провайдеров](provider-features.md) — ширина API по каждому движку против linq2db.
- [Бенчмарки](benchmarks.md) — поставляемые сценарии.
- [Ограничения и что вне области](../advanced/limitations.md).
- [Обзор провайдеров](../connecting-providers/overview.md).
- [JOIN](../guide/04-joins.md) — `CrossApply`/`OuterApply`.
- [Range-колонки](../guide/27-range-columns.md) — `Range<T>` как пара скалярных колонок.
- [Хинты запросов](../guide/15-query-hints.md).

[json-contains]: https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/DataProvider/PostgreSQLTests.cs#L2859-L2874
[json-path]: https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/Linq/ExpressionsTests.cs#L983-L997
