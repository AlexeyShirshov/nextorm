# Интеграционные тесты провайдеров

Этот документ классифицирует тесты NextORM по проверяемому контракту и показывает, на каких провайдерах каждый контракт нужно проверять. Раздел «Как устроены тесты» описывает существующие наборы; матрица и диаграмма описывают целевые требования. Описание всех групп API и реестр членов см. в [классификации публичной поверхности](public-api-classification.md).

Для конкретного кода вида `QCC-002-SQLITE` см. [матрицу тестов реализованных фич](provider-feature-test-matrix.md).

## Семейства провайдеров

Общее название — **провайдеры данных** (*data providers*). Семейство определяется тем, к какому источнику обращается NextORM.

| Семейство | Что объединяет | Провайдеры NextORM |
|---|---|---|
| **RDBMS** (*relational database management systems*) | СУБД с табличной моделью и SQL, в том числе аналитические | SQLite, libSQL, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse |
| **Non-relational DBMS** | Нереляционные СУБД и хранилища | MongoDB (документы), Valkey (поисковый индекс) |
| **Virtual DBMS** | Источники, к которым NextORM применяет API запросов без прямого обращения к СУБД | OData (веб-API), CSV и XLSX (`nextorm.file`), встроенный In-memory |

**DBMS** (*database management systems*) включает и реляционные СУБД, поэтому для второй группы используем полное название **Non-relational DBMS**. **Virtual DBMS** — термин классификации NextORM; он не подразумевает полный набор возможностей СУБД. Транспорт не определяет группу: libSQL выполняет SQL и относится к RDBMS, даже если подключение использует HTTP.

## Как устроены тесты

В [`nextorm.integration.tests`](../../../tests/nextorm.integration.tests/nextorm.integration.tests.csproj) общие xUnit-тесты лежат в [`CommonTestSuite`](../../../tests/nextorm.integration.tests/CommonTestSuite/CommonTestSuite.cs), включая [сценарии `Join`](../../../tests/nextorm.integration.tests/CommonTestSuite/Joins/CommonTestSuite.Join.cs) и [сценарии `GroupBy` и `Having`](../../../tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.GroupBy.cs). Каждый конкретный подкласс запускает унаследованные тесты со своим [`ITestProvider`](../../../tests/nextorm.integration.tests/Providers/TestProviders/ITestProvider.cs). Провайдер готовит схему и данные, создаёт `IDataContext` и указывает поддерживаемые возможности. [`ProviderTestSuite`](../../../tests/nextorm.integration.tests/Support/Infrastructure/ProviderTestSuite.cs) создаёт контекст по требованию и освобождает его после теста. Некоторые сценарии в общем наборе условны, например `FULL JOIN`.

| Провайдеры | Как организован прогон |
|---|---|
| SQLite, PostgreSQL, SQL Server, MySQL | Наследуют `CommonTestSuite` в основном проекте. SQLite использует временный файл; серверные провайдеры используют заданный стенд или Testcontainers. |
| libSQL | [Отдельный проект](../../../tests/nextorm.libsql.integration.tests/readme.md) наследует `CommonTestSuite`, но для документированного прогона готовит данные только для выбранных сценариев записи и транзакций. Этот прогон не подтверждает общий набор `Join` и `GroupBy`. |
| ClickHouse | Свой [`ClickHouseIntegrationTests`](../../../tests/nextorm.integration.tests/ClickHouse/Integration/ClickHouseIntegrationTests.cs) и общие сценарии [`PreparedCommandCacheSuite`](../../../tests/nextorm.integration.tests/CommonTestSuite/CommonTestSuite.PreparedCommandCache.cs). Сам `CommonTestSuite` не наследует. |
| MariaDB | [Отдельные наборы внутри основного проекта](../../../tests/nextorm.integration.tests/MariaDb), включая тесты соединений таблиц. `CommonTestSuite` не наследует. |
| MongoDB | В [`nextorm.mongodb.tests`](../../../tests/nextorm.mongodb.tests/MongoCrudTests.cs) тест CRUD использует настоящий сервер, если задан `NEXTORM_MONGODB_TEST_URI`. Проверки неподдерживаемых операций могут выполняться без сервера. |
| Valkey Search | [Свой интеграционный набор](../../../tests/nextorm.valkey.integration.tests/Live/LiveSearchTests.cs) против Valkey с поисковым индексом. |
| OData | [`WebContextTests`](../../../tests/nextorm.core.tests/WebProvider/WebContextTests.cs) в `nextorm.core.tests` поднимает локальный HTTP-сервис. |
| CSV, XLSX | [`FileContextTests`](../../../tests/nextorm.core.tests/FileProvider/FileContextTests.cs) в `nextorm.core.tests` использует временные CSV и XLSX. |
| In-memory | Модульные тесты в `nextorm.core.tests`. |

Для операторов из пакета `nextorm.extensions` есть [отдельный интеграционный проект](../../../tests/nextorm.extensions.integration.tests/nextorm.extensions.integration.tests.csproj). Порядок локального запуска описан в [инструкции по интеграционным тестам](../../../.opencode/skills/running-integration-tests/SKILL.md).

## Обязательный базовый блок

Базовый блок **Query + Data** обязателен для каждого провайдера в семействах RDBMS, Non-relational DBMS и Virtual DBMS. Data охватывает контекст и общие сервисы работы с источником: регистрацию, сопоставление, маршрутизацию и наблюдение. Query охватывает три части:

1. **Вся встроенная поверхность запросов [`QueryCommand`](../../../src/nextorm.core/Query/Commands/QueryCommand.cs) и [`QueryCommand<TResult>`](../../../src/nextorm.core/Query/Commands/QueryCommand.TResult.cs)**, без операторов из пакета `nextorm.extensions`. Включает построение, композицию, подготовку, выполнение и получение результата. `Join`, группировка, подзапросы, CTE, операции над множествами и оконные запросы — примеры, а не предел ядра.
2. **Все функции из [`SqlFunctions.Sql.*`](../../../src/nextorm.core/Query/SqlFunctions/SqlFunctions.cs)**. Функции из веток конкретных провайдеров, таких как `SqlFunctions.Postgres.*`, относятся к нативным проверкам.
3. **Все конструкции стандартного C#, которые NextORM транслирует в SQL**, включая операторы, условные выражения, преобразования типов и поддерживаемые обращения к членам из выражения запроса.

На всех источниках проверяем один публичный запрос и одинаковый ожидаемый результат. Провайдер выполняет запрос средствами своего источника. Утверждения о конкретном тексте SQL, BSON или HTTP относятся к проверкам реализации и не заменяют проверку результата.

## Классификация тестов

![Множества тестов: базовый блок Query и Data для всех провайдеров, надстройка Data и проверки специализированных API](assets/provider-integration-coverage.svg)

[Открыть диаграмму в SVG](assets/provider-integration-coverage.svg).

Категория определяется тем, **что утверждает тест**. Например, тест, который использует `QueryCommand` для проверки результата запроса, относится к ядру. Тест, который использует тот же запрос как средство проверить `Rollback`, относится к транзакциям. Класс или папка могут содержать тесты нескольких категорий.

| Категория | Что проверяет | Где обязательна | Примеры существующих тестов |
|---|---|---|---|
| Ядро: `QueryCommand` | Семантику встроенных операций запроса, в том числе подготовку, отмену, перечисление и материализацию | Каждый провайдер всех трёх семейств | [Запросы](../../../tests/nextorm.integration.tests/CommonTestSuite/Queries), [соединения](../../../tests/nextorm.integration.tests/CommonTestSuite/Joins), [CTE](../../../tests/nextorm.integration.tests/CommonTestSuite/Cte) |
| Ядро: `SqlFunctions.Sql.*` | Результат каждой общей функции и семантику её перегрузок | Каждый провайдер всех трёх семейств | [Агрегаты](../../../tests/nextorm.integration.tests/CommonTestSuite/Functions/CommonTestSuite.Aggregates.cs), [общие скалярные функции](../../../tests/nextorm.integration.tests/CommonTestSuite/Functions/CommonTestSuite.CrossProviderScalarFunctions.cs) |
| Ядро: трансляция C# | Поведение выражений C#, переводимых NextORM в SQL | Каждый провайдер всех трёх семейств | [Бинарные операции](../../../tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.Binary.cs), [унарные операции](../../../tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.Unary.cs), [условные выражения](../../../tests/nextorm.integration.tests/CommonTestSuite/Queries/Predicates/CommonTestSuite.Conditional.cs) |
| Ядро: общие сервисы Data | Контекст и его жизненный цикл, метаданные, маршрутизацию, наблюдение | Каждый провайдер всех трёх семейств | [Метаданные](../../../tests/nextorm.integration.tests/CommonTestSuite/Metadata), [перехватчики и DI](../../../tests/nextorm.integration.tests/CommonTestSuite/Infrastructure/CommonTestSuite.InterceptorDiTests.cs) |
| Надстройка Data | Запись вне `QueryCommand`, изменение схемы, команды и управление сеансом | Провайдеры с конкретной заявленной возможностью | [DML](../../../tests/nextorm.integration.tests/CommonTestSuite/Dml), [транзакции](../../../tests/nextorm.integration.tests/CommonTestSuite/Infrastructure/CommonTestSuite.Transactions.cs) |
| Специализированные API провайдера | Нативные функции, SQL конкретного диалекта и протокол источника | Провайдер соответствующей реализации | [Диалект ClickHouse](../../../tests/nextorm.clickhouse.tests), [HTTP OData](../../../tests/nextorm.core.tests/WebProvider/WebContextTests.cs) |
| Пакеты, адаптеры и инфраструктура тестирования | `nextorm.extensions`, EF Core, инструменты миграций, AOT, внутренние инварианты и соглашения проекта | В отдельном наборе для соответствующего пакета, адаптера или инструмента | [Extensions](../../../tests/nextorm.extensions.integration.tests), [EF Core](../../../tests/nextorm.integration.tests/EfCore), [миграции](../../../tests/nextorm.migrations.tool.tests), [AOT](../../../tests/nextorm.integration.tests/Aot), [соглашения](../../../tests/nextorm.core.tests/Conventions) |

Уровень теста указываем отдельно от категории. Проверка ядра может быть модульной, если она проверяет перевод выражения без базы, или интеграционной, если проверяет результат на источнике. Для RDBMS и Non-relational DBMS результат проверяется на настоящем движке; для Virtual DBMS — через соответствующий веб-сервис, файл или встроенный контекст. Тесты In-memory остаются в модульном проекте.

## Как учитывать разрывы

Для каждой пары «провайдер × сценарий» отдельно фиксируем обязательность, текущую поддержку и результат теста:

- **Обязательно, но не реализовано** — разрыв с целевым контрактом. Например, [файловый провайдер сейчас отклоняет `Join`, `GroupBy` и CTE](../../../tests/nextorm.core.tests/FileProvider/FileContextTests.cs#L174-L207). Тест на ожидаемый отказ документирует текущее поведение. Он не закрывает обязательную проверку ядра.
- **Реализовано, но нет теста** — пробел в покрытии. Недоступный стенд или пропуск — отсутствие результата прогона, даже если тест уже существует.
- **Неприменимо** — контракт не предусмотрен для этого источника. Например, транзакции NextORM не входят в контракт Non-relational DBMS и Virtual DBMS. Среди RDBMS есть ограничения реализации: [ClickHouse не поддерживает `ITransactionManager`, а libSQL не поддерживает savepoints](../../ru/connecting-providers/overview.md#матрица-поддержки).
