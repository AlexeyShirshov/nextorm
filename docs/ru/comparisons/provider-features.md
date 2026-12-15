# Функции провайдеров: Nextorm против linq2db

Эта страница пригодится, если нужно понять, предоставляет ли библиотека возможность конкретной СУБД
через именованный API, подключённый к конструктору запросов. Для каждого общего SQL-движка таблица
сравнивает ширину **встроенного API**. Общий API также учитывается, если провайдер реализует
указанную операцию. Столбец linq2db опирается на [публичный API версии 6.5.1][linq2db-api]
и исходники провайдеров на том же теге.

Страница отвечает на более узкий вопрос, чем [«Возможности»](capabilities.md). «Возможности» — можно ли
выразить конструкт вообще; здесь — есть ли для него **выделенный провайдерный API**. `no` означает, что
выделенного API не найдено; конструкт при этом может быть выразим через сырой SQL (в linq2db — через
`Sql.Ext`/`Sql.Function`).

## Как читать оценки

- **yes** — выделенный провайдерный API есть.
- **partial** — встроенный API покрывает часть строки или предлагает указанный альтернативный путь.
- **no** — выделенного провайдерного API не найдено.
- **n/a** — такой возможности у движка нет.

Каждую таблицу закрывает строка **Итого**: количество yes / partial / no по каждой библиотеке (`n/a`
не учитывается).

## Провайдерное покрытие

В таблице перечислены провайдеры Nextorm и linq2db 6.5.1. Итоги считаются по строкам;
в последней строке сгруппировано несколько движков. Список для EF Core см. в строке
«Провайдеры» на странице [«Возможности»](capabilities.md).

| Источник данных | Nextorm | linq2db |
|---|---|---|
| SQLite | yes | yes |
| SQL Server | yes | yes |
| PostgreSQL | yes | yes |
| MySQL | yes (собственный провайдер) | yes |
| MariaDB | yes (собственный провайдер) | yes (общий MySQL-провайдер, `MySqlVersion.MariaDB10`) |
| ClickHouse | yes | yes |
| [libSQL](../connecting-providers/libsql.md) | yes (удалённый SQL и локальные реплики) | no |
| [MongoDB](../connecting-providers/mongodb.md) | yes (базовые операции с документами) | no |
| [Valkey Search](../connecting-providers/valkey.md) | yes (только чтение через существующий индекс) | no |
| [Локальные файлы CSV и XLSX](../connecting-providers/file.md) | yes (только чтение) | no |
| [OData v4](../connecting-providers/odata.md) | yes (только чтение) | no |
| In-memory object context | yes | no |
| Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB, Ydb | no | yes |
| **Итого** | 12 / 0 / 1 | 7 / 0 / 6 |

У linq2db нет in-memory object context. Nextorm разделяет MySQL и MariaDB на отдельные провайдеры; linq2db
моделирует MariaDB как версию MySQL.

## Ключевой вывод

**На шести общих SQL-движках Nextorm предоставляет выделенный API для большего числа перечисленных
провайдерных возможностей.** Например, это библиотека скалярных функций для каждого движка; клаузы,
агрегаты, табличные функции, кортежи и нативный JSON ClickHouse; полнотекстовый поиск, regex,
`jsonb_path_*`, range-операции и модифицирующие CTE PostgreSQL; методы XML и `PIVOT` в SQL Server;
JSON, regex и последовательности MySQL/MariaDB; JSON1, regex и потоковое чтение LOB в SQLite.
Эти API работают через конструктор запросов.

Речь о **глубине возможностей каждого движка, а не о количестве движков**. linq2db подключается к
большему числу СУБД (Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB,
Ydb). Nextorm добавляет in-memory-контекст объектов и разделяет MySQL и MariaDB на отдельные
провайдеры. У linq2db шире набор скалярных функций SQL Server и больше вариантов хинтов.

## PostgreSQL

| Возможность | Nextorm | linq2db |
|---|---|---|
| Типы pgvector и операции | yes (`PgVector`, `PgHalfVector`, `PgSparseVector` и `PgBit` только для PostgreSQL; перевод LINQ-маркеров расстояний, поэлементных операторов, функций и массивов векторов) | no |
| Унифицированный поиск ближайших соседей по векторам | yes (общий API; PostgreSQL exact гарантирует точный результат через функции расстояния pgvector, потенциально медленнее и не обслуживается ANN-индексами; approximate использует операторы расстояния, допускающие индексы) | no |
| Массивы + квантификаторы `ANY`/`ALL` | yes | partial (функции массивов и `ValueIs*ToAny`; соответствующих функций `ALL` для массивов нет) |
| Range / multirange (операторы, маппинг) | yes | partial (только маппинг типов) |
| Full-text `tsvector`/`tsquery` | yes | no |
| Regex (`~`, `~*`, `regexp_replace`) | yes | no |
| JSONB + `jsonb_path_*` | yes | partial (только маппинг типов) |
| Data-modifying CTE (`WITH x AS (INSERT ... RETURNING ...)`) | yes | no |
| DML `RETURNING` (включая update/delete join) | yes | yes |
| `MERGE` (15+) | yes | yes |
| Upsert `ON CONFLICT` | yes | yes (нативный upsert по ключу; другие формы могут использовать `MERGE` на PostgreSQL 15+) |
| Хинты запроса `/*+ ... */` | yes | partial (только подзапросные table hints и блокировки) |
| `CREATE TABLE AS SELECT` / временные таблицы / `ON COMMIT` / `WITH NO DATA` | yes | partial (`TempTable` создаёт и заполняет таблицу отдельными командами; выделенного API для CTAS и этих клауз нет) |
| Массовое копирование (`COPY BINARY`) | yes | yes |
| Последовательности + runtime-настройки (`current_setting`/`set_config`) | yes | no |
| Boolean / bit / статистические / регрессионные агрегаты, ordered-set перцентили | yes | partial ([статистические, регрессионные и ordered-set функции][linq2db-windows]; нет выделенного API для `bool_and`/`bool_or` и `bit_xor`) |
| Табличные параметры (массив / `jsonb_to_recordset`) | yes | no |
| Именованные окна / `GROUPS` / `EXCLUDE` | yes | partial (`Sql.Window` поддерживает `GROUPS`/`EXCLUDE`; нет именованных объявлений `WINDOW`) |
| `DISTINCT ON`, `TABLESAMPLE`, `WITH TIES` | yes | partial (`DistinctBy` генерирует `DISTINCT ON` для совместимых запросов; нет отдельного API `TABLESAMPLE` и `WITH TIES` для PostgreSQL) |
| Табличные функции / set-returning functions (`generate_series`, `unnest`, `regexp_matches`, `jsonb_*`, `ts_stat`, ...) | yes | partial (`GenerateSeries`, `Unnest`, `UnnestWithOrdinality`, `GenerateSubscripts`) |
| Блокировки строк (`FOR UPDATE` / `FOR SHARE`, `OF` на источник, режимы ожидания) | yes | yes |
| Session/server identity (`pg_backend_pid`, `inet_*`) | yes | no |
| **Итого** | 22 / 0 / 0 | 5 / 9 / 8 |

Обе библиотеки предоставляют функции массивов, блокировки строк и параметры рамок окон. В Nextorm
также есть `jsonb_path_*`, полнотекстовый поиск, операторы range и модифицирующие CTE.

## SQL Server

| Возможность | Nextorm | linq2db |
|---|---|---|
| Поиск ближайших соседей по векторам (`VECTOR_DISTANCE` / `VECTOR_SEARCH`, 2025+) | yes (общий API; approximate требует выбранной грамматики, preview-функций и соответствующего индекса DiskANN) | partial ([`SqlFn.VectorDistance`][linq2db-distance] с сортировкой и `Take` для точного поиска; отдельного API `VECTOR_SEARCH` нет) |
| `OUTPUT` / `OUTPUT ... INTO` | yes | yes |
| `MERGE` (ветки, `BY SOURCE`) | yes | yes |
| Хинты (table / query / join / tables-in-scope / index) | yes | yes (шире) |
| Temporal `FOR SYSTEM_TIME` | yes | yes (хинты `TemporalTable*`) |
| `FOR JSON` / `FOR XML` | yes | no |
| Методы XML-типа (`.value`/`.query`/`.exist`/`.nodes`) | yes | no |
| `OPENJSON` / `STRING_SPLIT` / `CONTAINSTABLE` / `FREETEXTTABLE` | yes | partial (`OpenJson`, `ContainsTable`, `FreeTextTable`; отдельного API `STRING_SPLIT` нет) |
| Нативный `PIVOT` / `UNPIVOT` | yes | no |
| Full-text `contains` / `freetext` | yes | yes |
| Текстовый JSON (`json_value`/`json_query`/`json_modify`/`isjson`) | yes | yes (`SqlFn.JsonValue`/`JsonQuery`/`JsonModify`/`IsJson`) |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`, 2025+) | yes | no |
| Нативные табличные параметры | yes | yes |
| Массовое копирование + `SqlBulkCopyOptions` | yes | yes |
| Хранимые процедуры | yes | yes |
| Оконные перцентили (`WITHIN GROUP ... OVER`) | yes | yes ([`Sql.Window`][linq2db-windows]) |
| Широта библиотеки скалярных функций | yes | yes |
| Последовательности (`NEXT VALUE FOR`) | yes | yes |
| Блокировки строк (`ForUpdate`/`ForShare`, `LockWaitMode` → `with (updlock)`/`with (holdlock)`) | yes | yes |
| Идентификация сеанса и сервера (`@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`, `SUSER_NAME`, `ORIGINAL_LOGIN`) | yes | partial (`ServerName`, `HostID`, `HostName`, `AppName`; нет отдельного API `SUSER_NAME` и `ORIGINAL_LOGIN`) |
| **Итого** | 20 / 0 / 0 | 13 / 3 / 4 |

Nextorm поддерживает скаляры идентификации `@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`,
`SUSER_NAME` и `ORIGINAL_LOGIN`. В целом каталог скалярных функций SQL Server у linq2db шире.
Обе библиотеки предоставляют `OPENJSON` и скаляры для текстового JSON. В Nextorm также есть отдельный
API для `STRING_SPLIT`, `PIVOT`/`UNPIVOT`, `FOR JSON`/`FOR XML`, методов XML и regex-функций SQL Server 2025.

## MySQL / MariaDB

| Возможность | Nextorm | linq2db |
|---|---|---|
| Текстовый JSON (`json_value`/`json_query`/`json_modify`/`isjson`) + мутации | yes | no |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`) | yes | no |
| Full-text `MATCH ... AGAINST` | yes | yes |
| Upsert `ON DUPLICATE KEY UPDATE` + `INSERT IGNORE` | yes | yes |
| Index hints `USE`/`FORCE`/`IGNORE INDEX` | yes | yes |
| Хинты запроса `/*+ ... */` | yes | yes |
| DML `RETURNING` / `OUTPUT` | partial (MariaDB `UPDATE ... RETURNING`, 13.0+; в MySQL нет) | no |
| Полный оператор `MERGE` (ветки, `BY SOURCE`) | no (движок; key-upsert-форма `Merge()` сводится к `ON DUPLICATE KEY UPDATE`) | no (движок) |
| `CREATE TABLE AS SELECT` / временные таблицы / список колонок | yes | partial (`TempTable` создаёт и заполняет таблицу отдельными командами) |
| Табличные параметры (`JSON_TABLE`) | yes | no |
| Оконные функции (`percent_rank`/`nth_value`) | yes | yes ([MySQL 8 и MariaDB][linq2db-windows]) |
| Бинарные UUID-хелперы (`uuid_to_bin`/`bin_to_uuid`) | yes | no |
| Библиотека скалярных функций провайдера | yes | partial (тонкая; только full-text) |
| **MariaDB** temporal `FOR SYSTEM_TIME` | yes | no |
| **MariaDB** последовательности (`NEXT VALUE FOR`, `nextval`/`setval`/`lastval`) | yes | no |
| **MariaDB** `NVL`/`NVL2`/`ADD_MONTHS`/`MONTHS_BETWEEN`/`TO_CHAR`/`JSON_DETAILED`/`XXH3` | yes | no |
| **MariaDB** `INTERSECT ALL` / `EXCEPT ALL` | yes | yes (`IntersectAll`/`ExceptAll` на совместимых версиях сервера) |
| Агрегат произвольного значения (`any` → `ANY_VALUE(x)` в MySQL; MariaDB отклоняет) | yes | no |
| Блокировки строк (`FOR UPDATE`/`FOR SHARE`; `OF` на уровне источника в MariaDB не поддержан by design, fail-closed) | partial | yes |
| Session/server identity (`CONNECTION_ID()`, `USER()`) | yes | no |
| **Итого** | 17 / 2 / 1 | 7 / 2 / 11 |

Обе библиотеки предоставляют оконные функции и операции над множествами с `ALL` в MariaDB. В
Nextorm также есть API для JSON, regex, UUID, табличных параметров, темпоральных таблиц и
последовательностей MariaDB.

## SQLite

| Возможность | Nextorm | linq2db |
|---|---|---|
| Потоковое чтение LOB по локатору `rowid` | yes | no |
| DML `RETURNING` | yes | yes |
| Upsert `ON CONFLICT DO UPDATE` / `DO NOTHING` + `INSERT OR IGNORE` | yes | yes (`Upsert` для `ON CONFLICT`; `BulkCopyOptions.ConflictAction` для массового `INSERT OR IGNORE`) |
| Index hints `INDEXED BY` / `NOT INDEXED` | yes | yes |
| JSON1 (`json()`/`jsonb()`/`json_extract`, `->`/`->>`, `json_each`/`json_tree`) | yes | no |
| Regex (`regexp`/`regexp_replace`) | yes | no |
| Пользовательские агрегаты (`stdev`/`stdevp`/`var`/`varp`) | yes | no |
| Именованные окна / `GROUPS` / `EXCLUDE`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial ([рамки и перечисленные функции есть][linq2db-windows]; нет именованных объявлений `WINDOW`) |
| Табличные параметры (`json_each`) | yes | no |
| `CREATE TABLE AS SELECT` / временные таблицы | yes | partial (`TempTable` создаёт и заполняет таблицу отдельными командами) |
| Full-text запрос + `FROM` (FTS3 / FTS4 / FTS5) | yes | yes (обширно) |
| FTS5 maintenance/control (`automerge`/`crisismerge`/`merge`/`optimize`/`rebuild`/`integrity-check`) | yes | yes (а также FTS3/FTS4) |
| Библиотека скалярных функций провайдера | yes | no (только full-text) |
| Session/server identity | no (fail-closed; рендерится только `version()`) | no |
| **Итого** | 13 / 0 / 1 | 5 / 2 / 7 |

Обе библиотеки предоставляют полнотекстовые запросы, обслуживание FTS5 и рамки `GROUPS`/`EXCLUDE`.
В Nextorm также есть JSON1, пользовательские агрегаты и потоковое чтение LOB по `rowid`. В linq2db
также есть обслуживание FTS3/FTS4 и команды FTS5 `delete`/`delete-all`/`pgsz`/`usermerge`.

## ClickHouse

| Возможность | Nextorm | linq2db |
|---|---|---|
| Строковый JSON (`JSONExtract*`/`visitParamExtract*`, `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS`) + `JSONAllPaths`/`toJSONString` | yes | no |
| Массивы + higher-order (lambda) функции | yes | partial |
| Клауза `ARRAY JOIN` | yes | no |
| Regex (`match`/`replaceRegexpAll`, RE2) | yes | no (`replaceRegexpAll` используется внутри для работы с пробелами; отдельного API regex нет) |
| Строгость join `ANY`/`ALL`/`ASOF`, `GLOBAL`, `SEMI`/`ANTI`/`PASTE` | yes | partial (`ClickHouseHints` покрывает перечисленные варианты, кроме `PASTE`) |
| `FINAL` / `SAMPLE` / `PREWHERE` / `SETTINGS` | yes | partial (`FinalHint`, `SettingsHint`) |
| `LIMIT n BY expr` | yes | no |
| `GROUP BY ... WITH TOTALS` | yes | no |
| Распределённый `GLOBAL IN` | yes | no |
| Словари (`dictGet`/`dictHas`/...) | yes | no |
| Агрегаты `uniq`/quantile/top-K/sequence, `argMin`/`argMax`, комбинатор `-If`, bitmap/`sumMap` | yes | partial |
| Оконные функции `lagInFrame`/`leadInFrame` | yes | no |
| Именованные окна / рамка `GROUPS`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial |
| Табличные функции (`numbers`/`zeros`/`generateRandom`/`values`/`url`/`s3`/`file`/`remote*`/`cluster*`) | yes (объявлены) | no |
| Поверхность конвертации дат (`toDate`/`toStartOf*`/`toYYYYMM`/...) | yes | partial |
| Скаляры Map / hash / `generateULID` | yes | no |
| CTAS `ENGINE = MergeTree ... AS SELECT` | yes | no (создание и вставка из запроса — отдельные команды) |
| DML-мутации (`ALTER TABLE ... UPDATE`/`DELETE`) | yes | yes (`Update`/`Delete` [по одной таблице][linq2db-mutations]) |
| Табличные параметры (`Array(T)`/`Array(Tuple)` + `arrayJoin`) | yes | no |
| Нативная массовая вставка | yes (`ClickHouse.Driver`) | yes ([`BulkCopy`][linq2db-clickhouse-bulk] на поддерживаемых драйверах) |
| Хранимые процедуры / транзакции / отдельный API потокового чтения LOB | no | no |
| Поверхность tuple (`tuple(...)`, `tupleElement`, арность 1-7) | yes | no |
| Нативный тип колонки JSON (`[JsonColumn]`, `JsonObject`/`JsonDocument`/`JsonElement`) | yes | no |
| Перегрузки `any`/`anyLast` + `multi_if` (многоветвесный условный оператор) | yes | no |
| Session/server identity (`connectionId()`, `hostName()`, `tcpPort()`) | yes | no |
| **Итого** | 24 / 0 / 1 | 2 / 6 / 17 |

Обе библиотеки предоставляют массовую вставку, мутации по одной таблице и хинты или параметры
соединений `JOIN`. В Nextorm также есть `PREWHERE`, `LIMIT BY`, `GLOBAL IN`, словари и маппинг
нативных колонок JSON.

## Общая оценка

На шести общих движках Nextorm выставляет выделенный провайдерный API на большем числе поверхностей.
Сильнейшие зоны, где эквивалента в linq2db не найдено:

- Библиотека скалярных функций для **всех** провайдеров: `SqlFunctions.Postgres`, `SqlFunctions.SqlServer`,
  `SqlFunctions.MySql`, `SqlFunctions.Sqlite` и `SqlFunctions.ClickHouse`, плюс общий гейт session-info,
  который несёт identity-скаляры по четырём
  провайдерам.
- PostgreSQL: full-text, regex, `jsonb_path_*`, операторы range, data-modifying CTE, табличные функции
  вроде `jsonb_*` и `ts_stat`, последовательности/настройки и табличные параметры.
- MySQL/MariaDB: JSON, regex, бинарные UUID, агрегат произвольного значения (`any` → `ANY_VALUE`), и всё
  API MariaDB для темпоральных таблиц, последовательностей и функций
  `NVL`/`ADD_MONTHS`/`TO_CHAR`/`JSON_DETAILED`/`XXH3`.
- SQLite: JSON1, regex, пользовательские агрегаты, табличные параметры и потоковое чтение LOB по `rowid`.
- ClickHouse: клаузы `SAMPLE`/`PREWHERE`/`LIMIT BY`/`ARRAY JOIN`/`WITH TOTALS`/`GLOBAL IN`,
  семейства агрегатов с комбинаторами `-If` и `any`/`anyLast`, словари, табличные функции,
  поверхность tuple, нативные `JSON`-колонки, `multi_if`, библиотека скаляров.
- SQL Server: fluent-билдеры `PIVOT`/`UNPIVOT`, `FOR JSON`/`FOR XML` и совмещённый `OUTPUT INTO`
  с возвратом строк вызывающему коду.

Где linq2db впереди или на равных:

- Широта скалярных функций SQL Server и разнообразие хинтов.
- **FTS3/FTS4 maintenance** в SQLite и команды FTS5 `delete`/`delete-all`/`pgsz`/`usermerge`; Nextorm
  поставляет поверхность **запроса + FROM** и билдер команд **FTS5 maintenance/control**.
- Более широкий список движков (Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB,
  Ydb).

Общие возможности: основные операции записи с возвратом строк там, где он поддерживается, массовое
копирование, хранимые процедуры, последовательности SQL Server, блокировки строк, временные таблицы и хинты.

## Оговорки

- `no` — это находка по результатам поиска в наборе расширений библиотеки для конкретного
  провайдера, а не
  доказательство невозможности: конструкт остаётся выразимым через сырой SQL (в linq2db — через
  `Sql.Ext`/`Sql.Function`). Утверждение — о ширине **выделенного** провайдерного API.
- Часть записей Nextorm (распределённые табличные функции ClickHouse) объявлены и закрыты гейтом, но
  намеренно не покрыты end-to-end — см. [провайдер ClickHouse](../connecting-providers/clickhouse.md).
- MySQL и MariaDB — отдельные провайдеры Nextorm, но один провайдер linq2db, поэтому таблица
  MySQL/MariaDB сводит формы обеих библиотек в один список.

## См. также

- [«Возможности»](capabilities.md) — матрица на уровне конструктов для Dapper, linq2db и EF Core.
- [Бенчмарки](benchmarks.md) и [Feature-бенчмарки](feature-benchmarks.md).
- [Обзор провайдеров](../connecting-providers/overview.md).
- [Провайдер-специфичный SQL](../guide/provider-specific-sql/overview.md).
- [Скалярные функции](../scalar-functions/index.md).
- [Ограничения и что вне области](../advanced/limitations.md).

[linq2db-api]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/PublicAPI/PublicAPI.Shipped.txt
[linq2db-clickhouse-bulk]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseBulkCopy.cs#L45-L65
[linq2db-distance]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/DataProvider/SqlServer/SqlFn.cs#L3823-L3850
[linq2db-mutations]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseSqlBuilder.cs#L293-L365
[linq2db-windows]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md
