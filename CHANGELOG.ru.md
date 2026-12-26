# Журнал релизов

## Unreleased

## 1.3.0

Nextorm 1.3.0 объединяет API SQL-батчей, добавляет Session API провайдеров
и асинхронные терминалы LINQ, а также расширяет поддержку libSQL, OData
и векторного поиска. Пакеты предназначены для .NET 10 и .NET 11.

### Несовместимые изменения

- **Вариантные батчи используют `BatchBuilder`.** Тип
  `VariantTemporaryBatch` и метод `DataContext.ExecuteVariantBatch(...)`
  удалены. Опишите шаги один раз через `CreateBatchBuilder()`, затем
  вызовите `AcrossBuckets(variants).Execute()` для плоского результата
  или `AcrossBuckets(variants).AsAsyncEnumerable()` для одного
  результата на вариант. Если вы используете переменные батча SQL
  Server, передайте `BatchBuilder` в `SqlServerVariantVariables.For(...)`.
  См. [выполнение одной декларации для нескольких вариантов](docs/ru/guide/25-sql-batch.md#выполните-одну-декларацию-для-нескольких-вариантов-сопоставления)
  ([#655](https://github.com/AlexeyShirshov/nextorm/issues/655)).

### Добавлено

- **Session API провайдеров.** Типы и регистрация сессий дополняют сохранённый
  API контекстов. Контекст приложения и репозитории предоставляют заимствованную
  сессию, не принимая владение ей. См.
  [переход на Session API](docs/ru/getting-started/06-data-session-migration.md):
  регистрация, совместимость и работа с MongoDB и Valkey
  ([#658](https://github.com/AlexeyShirshov/nextorm/issues/658)).
- **Асинхронные терминалы LINQ.** Подключите `NextORM.Linq`, чтобы
  асинхронно получать строки и коллекции из запросов Nextorm
  `IQueryable<T>`. Методы отклоняют запросы сторонних провайдеров.
  См. [асинхронные терминалы](docs/ru/guide/38-linq-provider.md#асинхронные-терминалы)
  ([#656](https://github.com/AlexeyShirshov/nextorm/issues/656)).
- **Вычисление вставляемых значений на сервере.** В
  `Value(column, expression)` используйте поддерживаемый вызов
  `SqlFunctions`, который не читает параметр лямбды, чтобы вычислить
  значение внутри `INSERT`, в том числе в батче. Например,
  `SqlFunctions.SqlServer.spid()` преобразуется в `@@SPID`.
  См. [оператор INSERT](docs/ru/guide/17-insert-statement.md)
  ([#653](https://github.com/AlexeyShirshov/nextorm/issues/653),
  [#654](https://github.com/AlexeyShirshov/nextorm/issues/654)).
- **Новые шаги SQL-батча.** Передавайте параметры в `BatchBuilder.Raw(...)`
  в обычных и вариантных батчах. На PostgreSQL добавляйте
  типизированный upsert через `BatchBuilder.Merge(...)`, чтобы выполнить
  его в одном батче с последующим чтением.
  См. [сырые шаги](docs/ru/guide/25-sql-batch.md#сырые-шаги) и
  [оператор MERGE](docs/ru/guide/21-merge-statement.md)
  ([#649](https://github.com/AlexeyShirshov/nextorm/issues/649),
  [#652](https://github.com/AlexeyShirshov/nextorm/issues/652)).
- **Миграции, маршрутизация и шардинг libSQL.** Генерируйте миграции
  моделей и снимки в обычном режиме CLI. Используйте прямые подключения
  для маршрутизации по топологии и fan-out по шардам. Ограничения режима
  реплики и генерации шардированных миграций описаны в
  [руководстве по libSQL](docs/ru/connecting-providers/libsql.md)
  и [руководстве по провайдерам миграций](docs/ru/migrations/providers.md)
  ([#628](https://github.com/AlexeyShirshov/nextorm/issues/628),
  [#629](https://github.com/AlexeyShirshov/nextorm/issues/629)).
- **Регистрация Valkey и in-memory.** Зарегистрируйте существующий
  клиент Valkey через `UseValkey(client, ownsClient)` или выберите
  in-memory-провайдер вызовом `UseInMemoryContext()` на `DataContextBuilder`
  ([#630](https://github.com/AlexeyShirshov/nextorm/issues/630)).
- **Векторный поиск на ClickHouse и MariaDB.** Используйте `VectorSearch`
  для точного и приближённого поиска с учётом версий, метрик и форм
  запроса, поддерживаемых каждым провайдером. См.
  [руководство по векторному поиску](docs/ru/guide/36-ai-and-vector-search.md)
  ([#631](https://github.com/AlexeyShirshov/nextorm/issues/631),
  [#632](https://github.com/AlexeyShirshov/nextorm/issues/632)).
- **Группировка OData и агрегация строк in-memory.** Используйте
  `SelectGroup` и `SelectGroupHaving` для поддерживаемых запросов
  группировки в OData или `string_agg` для объединения значений
  in-memory-группы. См. [группировку и агрегаты](docs/ru/guide/05-grouping-and-aggregates.md)
  ([#633](https://github.com/AlexeyShirshov/nextorm/issues/633),
  [#634](https://github.com/AlexeyShirshov/nextorm/issues/634)).

## 1.2.3

Nextorm 1.2.3 добавляет типизированный fan-out записи по бакетам
шардов: типизированный `UPDATE` и вставка смешанных по бакетам строк
теперь выполняются по всем или выбранным бакетам одним вызовом с
одним результатом на бакет. Также добавлены идемпотентные миграции
(opt-in) и вложенные подзапросы в EF-мосте, исправлены материализация
`SelectGroup` в Valkey и генерация фильтров OData для строковых и
числовых сравнений и расширено живое покрытие тестами провайдеров
(#620–#627). Пакеты предназначены для .NET 10 и .NET 11.

### Добавлено

- **Типизированный fan-out UPDATE по бакетам.** `UpdateBuilder<TEntity>.AcrossBuckets()`
  и `ShardQuery<TEntity>.CreateUpdateBuilder()` возвращают
  `ShardUpdateBuilder<TEntity>`, который выполняет заданное обновление
  один раз на бакет и возвращает числа затронутых строк в порядке
  бакетов (`Buckets` перечисляет покрытые бакеты; `ToSql()` рендерит
  операторы по бакетам без выполнения). Бакеты одного физического
  шарда выполняются последовательно на соединении этого шарда,
  разные шарды — параллельно с заданным пределом. Атомарности между
  шардами нет. См. [Обновление строк по всем бакетам](docs/ru/guide/35-sharding-and-horizontal-partitioning.md#обновление-строк-по-всем-бакетам)
  ([#637](https://github.com/AlexeyShirshov/nextorm/issues/637)).
- **Вставка смешанных по бакетам строк одним вызовом.** `InsertBuilder<TEntity>.ValuesAcrossBuckets(rows)`
  сам группирует строки по бакетам, а `InsertAcrossBuckets(...)` /
  `InsertAcrossBucketsAsync(...)` выполняют по одному `INSERT` на
  бакет и возвращают суммарное число вставленных строк. См.
  [Оператор INSERT](docs/ru/guide/17-insert-statement.md)
  ([#638](https://github.com/AlexeyShirshov/nextorm/issues/638)).

- **Идемпотентные миграции (opt-in).** Генерация для PostgreSQL теперь
  может создавать повторно-безопасный SQL: `GenerateIdempotent`
  защищает добавление nullable-колонок проверкой каталога,
  `GenerateIdempotentWithIndex` (с новым `PostgresMigrationIndex`) —
  один простой индекс, включая защищённую секцию Down для миграции
  только с индексом; в MariaDB `Idempotent = true` поддерживает одну
  ограниченную начальную форму (одна таблица без схемы и один
  первичный ключ типа `int`). Всё за пределами этих срезов
  отклоняется на этапе генерации вместо тихого создания
  незащищённого SQL. См.
  [Повторно-безопасное добавление nullable-колонок в PostgreSQL (opt-in)](docs/ru/migrations/model-migrations.md#повторно-безопасное-добавление-nullable-колонок-в-postgresql-opt-in)
  ([#530](https://github.com/AlexeyShirshov/nextorm/issues/530)).
- **Вложенные подзапросы в EF-мосте.** `ToNextOrm` теперь транслирует
  вложенные `DbSet`-запросы внутри предикатов `Where` и ключей
  сортировки — подзапросы `EXISTS`/`IN`, коррелированные скалярные и
  агрегатные терминалы и `Contains` по захваченной коллекции
  (включая nullable- и отрицательные формы) — вместо отказа; формы
  вне поддерживаемого набора по-прежнему завершаются обоснованным
  `NotSupportedException`. См.
  [Вложенные запросы `DbSet` в предикатах и сортировке](docs/ru/advanced/integration-efcore.md#вложенные-запросы-dbset-в-предикатах-и-сортировке)
  ([#572](https://github.com/AlexeyShirshov/nextorm/issues/572)).

### Исправлено

- **Valkey `SelectGroup` с ключом группировки через Convert.** Ключи
  группировки, обёрнутые в объектный `Convert`, разворачиваются перед
  агрегацией, а plain-field выходы `FT.AGGREGATE` разрешаются по
  пути хранения, поэтому материализация ключа группы больше не
  завершается ошибкой
  ([#645](https://github.com/AlexeyShirshov/nextorm/issues/645),
  [#646](https://github.com/AlexeyShirshov/nextorm/issues/646)).
- **Генерация фильтров OData для строковых и числовых сравнений.**
  Генерация `$filter` теперь рендерит правильные сравнения для
  строковых и числовых столбцов
  ([#627](https://github.com/AlexeyShirshov/nextorm/issues/627)).

## 1.2.2

Nextorm 1.2.2 — поддерживающий релиз. Исправлены вставки выражений
MERGE при активных фильтрах запросов на цели в PostgreSQL:
проекцию `WhenNotMatched().ThenInsert(...)`, которую можно
принудительно обеспечить, теперь разрешено выполнять вместо
отклонения, а неподдерживаемые проекции по-прежнему отклоняются
fail-closed. Пакеты предназначены для .NET 10 и .NET 11.

### Исправлено

- **MERGE `ThenInsert` при активных фильтрах на цели.** Когда
  каждый столбец, читаемый активным предикатным фильтром,
  назначается каждой веткой INSERT прямым чтением одноимённого
  исходного значения, записываемое значение равно исходному
  значению, которое предвыполнительная проверка фильтра уже
  проверила, поэтому вставка выполняется с сохранившимся на
  сопоставлении фильтром. Все остальные формы вставки выражений
  при активном фильтре по-прежнему отклоняются без записи строк;
  явный отказ от фильтров — через `IgnoreFilters()`. См.
  [Фильтры запросов](docs/ru/advanced/query-filters.md)
  ([#589](https://github.com/AlexeyShirshov/nextorm/issues/589)).

## 1.2.1

Nextorm 1.2.1 — поддерживающий релиз. Исправлена обработка схем в
отображениях таблиц PostgreSQL, добавлены явные подсказки переименования
для сохраняющих данные миграций схемы и продолжена работа по Native AOT
над коррелированными запросами и парными командами `JoinInto`. Пакеты
предназначены для .NET 10 и .NET 11.

### Исправлено

- **PostgreSQL учитывает `TableAttribute.Schema`.** Схема, объявленная
  через `[Table("documents", Schema = "reporting")]`, теперь выводится в
  генерируемых запросах PostgreSQL как на reflection-пути, так и на пути
  метаданных, сгенерированных на этапе компиляции
  ([#576](https://github.com/AlexeyShirshov/nextorm/issues/576)).
- **`DELETE` в PostgreSQL сохраняет сопоставленную схему.** Явно
  настроенная или сопоставленная схема сохраняется в цели удаления, а не
  отбрасывается, поэтому удаление не может молча адресовать
  неквалифицированную теневую таблицу
  ([#578](https://github.com/AlexeyShirshov/nextorm/issues/578)).

### Добавлено

- **Явные переименования в миграциях схемы.** `RenameFromAttribute`
  отмечает предыдущее физическое имя сопоставленного свойства или
  сущности, поэтому обычная миграция генерирует нативное переименование
  столбца или таблицы и сохраняет существующие данные вместо пары
  drop/add. Поддерживается генераторами миграций PostgreSQL, SQLite,
  SQL Server, MySQL/MariaDB и ClickHouse; см.
  [Переименование объектов](docs/ru/migrations/model-migrations.md)
  ([#531](https://github.com/AlexeyShirshov/nextorm/issues/531)).

### Улучшено

- **Покрытие Native AOT для коррелированных запросов и `JoinInto`.**
  Сайты предупреждений о динамическом коде на путях коррелированных
  запросов и навигации сокращены с 20 до 10 на профиль, а на путях
  парных команд `JoinInto` и «многие ко многим» — с 24 до 4; небольшое
  число сайтов на этих путях сохраняется
  ([#560](https://github.com/AlexeyShirshov/nextorm/issues/560),
  [#561](https://github.com/AlexeyShirshov/nextorm/issues/561)).

## 1.2.0

В Nextorm 1.2.0 добавлены офлайн-миграции схемы из C#-моделей (пакет
`nextorm.migrations.design` и инструмент `nextorm-migrate`), драйвер
LINQPad для всех шести реляционных провайдеров, нативные `MaxBy`/`MinBy`,
ключевые теоретико-множественные операции, позиционная нумерация через
`ROW_NUMBER`, репозитории как нативные источники `IQueryable<T>` и
настройка метаданных сущностей при старте приложения. Также пакет
`nextorm.web` переименован в `nextorm.odata`, а устаревший API экстремальных
строк удалён. Пакеты предназначены для .NET 10 и .NET 11; драйвер LINQPad
предназначен для `net10.0-windows` и `net11.0-windows`.

### Изменено

- **Пакет `nextorm.web` переименован в `nextorm.odata` (breaking).**
  Замените PackageReference `nextorm.web` на `nextorm.odata`; API
  `UseOData` не изменился. Генератор метаданных OData `$metadata` теперь
  поставляется отдельным пакетом `nextorm.edm` (`EdmModelBuilder`,
  `EdmMetadataGenerator`)
  ([#470](https://github.com/AlexeyShirshov/nextorm/issues/470)).
- **Репозитории — нативные источники `IQueryable<T>` (breaking).**
  `IRepository<TEntity>` теперь расширяет `IQueryable<TEntity>`, поэтому
  LINQ-операторы выполняются напрямую над репозиторием. Синхронные
  стартовые расширения на репозиториях удалены; выполняйте запросы
  напрямую над репозиторием через LINQ-операторы, а DML-билдеры
  создавайте из него через `MakeInsert()` / `MakeUpdate()` /
  `MakeDelete()`. См. [Репозитории](docs/ru/guide/37-repositories.md)
  ([#521](https://github.com/AlexeyShirshov/nextorm/issues/521)).
- **Устаревший API экстремальных строк удалён (breaking).**
  `SelectWhereMaxOld` и `SelectWhereMinOld`, записи
  `ExtremeRowDescription`, `ExtremeRowRenderColumn` и
  `ExtremeRowRenderRequest`, `IExtremeRowRenderer`, а также члены
  `ISqlDialect.ExtremeRowRenderer` / `SupportsSelectWhereMinMax` (включая
  переопределения у провайдеров) удалены. Используйте нативные операторы
  `MaxBy`/`MinBy`, добавленные ниже
  ([#509](https://github.com/AlexeyShirshov/nextorm/issues/509)).
- **Удалены стартовые методы подготовки (breaking).**
  `PrepareOptions.Streaming` и перегрузки `Prepare(PrepareOptions)`
  удалены; вызывайте `PrepareBuffered()` или `PrepareStreaming()`.
- **`PostgresFunctions.crc32` и `crc32c` удалены (breaking).** У
  PostgreSQL нет функций `crc32`/`crc32c`, поэтому эти хелперы были
  ошибочны и удалены.
- **`nextorm-migrate --check` переименован в `--dry-run` (breaking).**
  Инструмент миграций теперь оценивает ожидающие изменения через
  `--dry-run`
  ([#527](https://github.com/AlexeyShirshov/nextorm/issues/527)).

### Добавлено

- **Офлайн-миграции схемы из C#-моделей.** Новый пакет
  `nextorm.migrations.design` обнаруживает аннотированные модели
  (`MigrationModels.Discover`, `MigrationModels.InitializeFromMetadata`)
  и design-time фабрики (`IMigrationDesignTimeFactory`), а новый пакет
  `nextorm.migrations.tool` предоставляет CLI `nextorm-migrate` с
  `--dry-run`, `--snapshot-only` для ручных миграций и базовых снимков
  существующей базы, а также с генерацией для шардированных бакетов. См.
  [Миграции схемы из C#-моделей](docs/ru/migrations/index.md)
  ([#423](https://github.com/AlexeyShirshov/nextorm/issues/423),
  [#526](https://github.com/AlexeyShirshov/nextorm/issues/526),
  [#528](https://github.com/AlexeyShirshov/nextorm/issues/528),
  [#529](https://github.com/AlexeyShirshov/nextorm/issues/529),
  [#532](https://github.com/AlexeyShirshov/nextorm/issues/532)).
- **Драйвер LINQPad для всех реляционных провайдеров.** `Nextorm.LINQPad`
  предлагает динамический и статический режимы для SQLite, PostgreSQL,
  SQL Server, MySQL, MariaDB и ClickHouse. См.
  [Работа с Nextorm в LINQPad](docs/ru/advanced/linqpad-driver.md)
  ([#463](https://github.com/AlexeyShirshov/nextorm/issues/463),
  [#570](https://github.com/AlexeyShirshov/nextorm/issues/570)).
- **Нативные экстремумы по ключу `MaxBy`/`MinBy`.** `MaxBy`/`MinBy` на
  `EntityBuilder<T>` и `QueryCommand<TResult>`, отображаемые нативным
  LINQ-провайдером (`MaxByOrDefault`/`MinByOrDefault`)
  ([#509](https://github.com/AlexeyShirshov/nextorm/issues/509)).
- **Ключевые теоретико-множественные операции.** `ExceptBy`, `UnionBy` и
  `IntersectBy` на билдерах и командах запросов с соответствующими
  операторами LINQ-провайдера
  ([#510](https://github.com/AlexeyShirshov/nextorm/issues/510)).
- **Позиционная нумерация в запросах.** `Index()` возвращает строки
  `IndexedRow<T>`, пронумерованные через `ROW_NUMBER`;
  `SelectIndexed` и `WhereIndexed` дают ту же нумерацию в проекциях и
  предикатах
  ([#511](https://github.com/AlexeyShirshov/nextorm/issues/511)).
- **Настройка метаданных сущностей при старте.**
  `EntityMetadataStartup.Register(...)` и
  `EntityMetadataStartup.Register<TEntity>(...)` настраивают метаданные
  (через `EntityMetadataCandidateBuilder`) на весь процесс до того, как
  первый контекст закэширует их; `EntityMetadataModels.Discover`/
  `Initialize` инициализируют метаданные из сборок или явных типов
  моделей
  ([#520](https://github.com/AlexeyShirshov/nextorm/issues/520),
  [#528](https://github.com/AlexeyShirshov/nextorm/issues/528)).
- **Insert/merge из источников `IQueryable`.** `InsertBuilder.Values`
  принимает источник `IQueryable<TSource>`, а `MergeBuilder.Using` —
  источник `IQueryable<TEntity>`
  ([#521](https://github.com/AlexeyShirshov/nextorm/issues/521)).

### Исправлено

- **Устранены остаточные предупреждения Native AOT.** Пакеты больше не
  выдают остаточные предупреждения trim/dynamic-code на покрытых путях:
  материализация single- и multi-range в PostgreSQL, акцессоры диапазонов,
  метаданные связей junction, конвертация выбора в маппере и агрегатные
  терминалы
  ([#454](https://github.com/AlexeyShirshov/nextorm/issues/454)).

[Изменения с 1.1.6](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.6...v1.2.0)

## 1.1.6

В Nextorm 1.1.6 добавлены нативный LINQ-провайдер, подготовленный fan-out
запросов `AcrossBuckets()`, движковое приведение типов `OfType`/`Cast`,
явное порядковое сравнение строк при сортировке для каждого запроса,
трансляция порядкового поиска для SQLite и объявленные выражения `DEFAULT`
столбцов в контракте отображения. Пакеты предназначены для .NET 10 и .NET 11.

### Изменено

- **`SqlServerFunctions.current_timezone_id()` теперь возвращает `string?`
  (breaking).** T-SQL `CURRENT_TIMEZONE_ID()` возвращает имя часового пояса,
  поэтому хелпер больше не объявляется как `int?`; обновите код, читающий его
  как целое число
  ([#503](https://github.com/AlexeyShirshov/nextorm/issues/503)).

### Добавлено

- **Нативный LINQ-провайдер.** Вызовите `AsQueryable()` на замапленном
  билдере и выполняйте запросы через стандартные операторы `Queryable`:
  `Where`, `Select`, `Distinct`, `OrderBy`/`ThenBy` (в обе стороны),
  `Skip`/`Take` (включая `Range`), `Count`/`LongCount`, семейства
  `First`/`Single` и упорядоченные `Last`/`ElementAt`, соединения и
  группировку (`GroupJoin`, `SelectMany`, `DefaultIfEmpty`), а также
  `CountBy`/`DistinctBy`. Перечисление выполняет команду запроса NextORM;
  неподдерживаемые формы отклоняются, а не откатываются к LINQ to Objects.
  Отношения `LoadWith` и прямые слоты коллекций учитываются через провайдер.
  См. [Проекции через `IQueryable`](docs/ru/guide/02-projections.md)
  ([#20](https://github.com/AlexeyShirshov/nextorm/issues/20),
  [#515](https://github.com/AlexeyShirshov/nextorm/issues/515)).
- **Подготовленный fan-out `AcrossBuckets`.** `PrepareBuffered()` фиксирует
  форму запроса и упорядоченный набор бакетов; выполняйте дескриптор через
  любой контекст с совместимым провайдером и эквивалентным отображением.
  `ToArray`, `Any`, `Count`, `First`/`Single` и `AsAsyncEnumerable` работают
  по каждому бакету в синхронной и асинхронной формах. См.
  [Подготовьте fan-out один раз](docs/ru/guide/35-sharding-and-horizontal-partitioning.md)
  ([#513](https://github.com/AlexeyShirshov/nextorm/issues/513)).
- **Приведение типов `OfType`/`Cast` на движке.** `OfType<TResult>()` и
  `Cast<TResult>()` на билдерах и `QueryCommand<TResult>` (нативные LINQ
  `Queryable.OfType`/`Queryable.Cast` отображаются на них) переинтерпретируют
  статически объявленный тип элемента: выбор того же типа и расширяющие
  приведения выполняются через исходный запрос, `OfType` сохраняет ровно
  non-NULL элементы, приводимые к целевому типу, а `Cast` сохраняет `NULL`
  для целевых типов, которые его допускают. Сужение к производному типу
  отклоняется, поскольку отображение не несёт метаданных дискриминатора. См.
  [Выбор через `OfType`/`Cast`](docs/ru/guide/32-inheritance-and-derived-entities.md)
  ([#514](https://github.com/AlexeyShirshov/nextorm/issues/514)).
- **Порядковое сравнение строк при сортировке для каждого запроса.**
  `OrderBy`/`ThenBy` (и формы с направлением, по индексу и оконные) принимают
  `SortComparison.Ordinal` или `SortComparison.OrdinalIgnoreCase` для каждого
  ключа независимо от collation столбца; провайдеры без поддержки порядкового
  сравнения отклоняют явное сравнение, а не игнорируют его. См.
  [Сравнение строк для ключей сортировки](docs/ru/guide/06-sorting-and-paging.md)
  ([#500](https://github.com/AlexeyShirshov/nextorm/issues/500)).
- **Трансляция порядкового поиска для SQLite.** Регистрозависимые
  `Contains`/`StartsWith`/`EndsWith` с `StringComparison.Ordinal` теперь
  транслируются через `instr`/`substr` вместо отклонения и остаются
  чувствительными к регистру, а `%`, `_` и `\` трактуются буквально. См.
  [Строковые функции](docs/ru/scalar-functions/01-string-functions.md)
  ([#499](https://github.com/AlexeyShirshov/nextorm/issues/499)).
- **Объявленные выражения `DEFAULT` столбцов в метаданных отображения.**
  `[ColumnDefault("...")]` или fluent `.ColumnDefault("...")` записывает
  объявленное SQL-значение по умолчанию как
  `IPropertyMetadata.DefaultExpression` (`null`, если не объявлено, поэтому
  явный `DEFAULT NULL` остаётся различимым). Nextorm не генерирует DDL, а
  поведение вставки не изменяется. См.
  [Оператор insert](docs/ru/guide/17-insert-statement.md)
  ([#516](https://github.com/AlexeyShirshov/nextorm/issues/516)).

### Исправлено

- **`Except` поверх привязанных нетипизированных запросов с `@in` в операнде.**
  Правый операнд теперь рендерится в собственном реестре, поэтому `Where` с
  подзапросом `@in` больше не падает с null reference
  ([#498](https://github.com/AlexeyShirshov/nextorm/issues/498)).
- **Повторная подготовка correlated `CrossJoin` на использованном контексте
  (SQLite).** Повторная подготовка correlated `CrossJoin` поверх `json_each`
  на уже использованном контексте больше не падает
  ([#501](https://github.com/AlexeyShirshov/nextorm/issues/501)).
- **Проекции single-column APPLY в PostgreSQL отклоняются при сборке
  SQL** вместо рендера невалидного SQL для непривязываемой проекции
  ([#504](https://github.com/AlexeyShirshov/nextorm/issues/504)).
- **Вложенные захваченные члены в ключах `SelectGroup` отклоняются при
  подготовке** в пакете extensions вместо падения при исполнении с
  непривязанным параметром
  ([#505](https://github.com/AlexeyShirshov/nextorm/issues/505)).
- **Вызов захваченного делегата в проекциях отклоняется при подготовке**
  вместо привязки непривязанного параметра
  ([#506](https://github.com/AlexeyShirshov/nextorm/issues/506)).
- **Зависящие от строки конструкторы `DateTime` в проекциях теперь
  транслируются** вместо рендера невалидного SQL
  ([#507](https://github.com/AlexeyShirshov/nextorm/issues/507)).
- **Форма ARRAY JOIN на провайдерах File/Web отклоняется при исполнении**
  вместо тихого исполнения без развёртки
  ([#512](https://github.com/AlexeyShirshov/nextorm/issues/512)).

[Изменения с 1.1.5](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.5...v1.1.6)

## 1.1.5

В Nextorm 1.1.5 авторизация доступа к сущностям на основе перехватчиков заменена
политиками доступа, зарегистрированными на билдере, добавлены операции над
множествами на билдерах запросов (включая нетипизированные источники) и исправлены
вложенный `@in`, композиция `BindEntity` и предикаты по динамическим столбцам.
Пакеты предназначены для .NET 10 и .NET 11.

### Изменено

- **Политики доступа к сущностям вместо перехватчиков (breaking).** `IEntityAccessInterceptor`
  удалён. Реализуйте `IEntityAccessPolicy` и зарегистрируйте его через
  `DataContextBuilder.AddEntityAccessPolicy(...)` (включая политики из DI);
  политики только для чтения на время жизни контекста. Происхождение
  непрозрачного/raw SQL регулируется общепроцессной политикой raw SQL. См.
  [Авторизация доступа к сущностям](docs/ru/advanced/entity-access.md)
  ([#469](https://github.com/AlexeyShirshov/nextorm/issues/469)).

### Добавлено

- **Операции над множествами на билдерах.** `Union`, `UnionAll`, `Intersect`,
  `IntersectAll`, `Except` и `ExceptAll` доступны напрямую на `EntityBuilder<T>`
  с правой стороной билдером или командой, включая нетипизированные источники
  `From("t")`. См. [Операции над множествами](docs/ru/guide/08-set-operations.md)
  ([#494](https://github.com/AlexeyShirshov/nextorm/issues/494)).

### Исправлено

- **Вложенные подзапросы `@in` больше не переполняют стек.** `@in` внутри `WHERE`
  другого подзапроса `@in` теперь регистрируется в корневом реестре запросов и
  рендерится как вложенный `IN (SELECT ... WHERE x IN (SELECT ...))`
  ([#491](https://github.com/AlexeyShirshov/nextorm/issues/491)).
- **`BindEntity` после композиции.** Предикаты, сортировка, группировка,
  постраничный вывод, область фильтров и модификаторы источника, записанные поверх
  нетипизированного источника, переносятся на привязанный билдер вместо отказа;
  захваченные имена столбцов `TableAlias` вычисляются. См. [Raw SQL](docs/ru/guide/14-raw-sql.md)
  ([#492](https://github.com/AlexeyShirshov/nextorm/issues/492)).
- **Хранилище динамических столбцов в `Where`.** Индексатор хранилища рендерится
  как именованный столбец; `Count` и `ContainsKey` для привязанных источников
  вычисляются из объявленных доступных столбцов. См.
  [Динамические столбцы](docs/ru/guide/29-dynamic-columns.md)
  ([#493](https://github.com/AlexeyShirshov/nextorm/issues/493)).
- Усилен fallback обновления параметров и обработка сырых имён таблиц, а также
  сохранены пустые части квалификатора при кавычении многосоставных имён таблиц.

## 1.1.4

В Nextorm 1.1.4 добавлен провайдер Valkey, отдельные пакеты для провайдеров
File и Web, поддержка пространственных типов SQL Server, а также глобальный
запрет raw SQL и авторизация доступа к сущностям. Пакеты предназначены для
.NET 10 и .NET 11.

### Добавлено

- **Провайдер Valkey.** Используйте `nextorm.valkey` для запросов по
  индексированным документам, полнотекстовых предикатов и векторного поиска
  ([#310](https://github.com/AlexeyShirshov/nextorm/issues/310)).
- **Пакеты провайдеров File и OData.** Подключайте CSV/XLSX через `UseCsv` или
  `UseXlsx` в `nextorm.file` ([#50](https://github.com/AlexeyShirshov/nextorm/issues/50)),
  а OData v4 — через `UseOData` в `nextorm.web`
  ([#51](https://github.com/AlexeyShirshov/nextorm/issues/51)), включая пакеты
  чтения OData и POST-запросы для отдельных запросов. Оба провайдера используют
  стандартные `DataContext`, `From<T>()` и `QueryCommand<T>`.
- **Авторизация доступа к сущностям и запрет raw SQL.** Вызовите
  `DataContext.ConfigureRawSqlPolicy(disallowRawSql: true)` при старте
  приложения для запрета raw SQL на весь процесс и реализуйте
  `IEntityAccessInterceptor` для проверки пар `(entityType, operation)` перед
  выполнением SQL. См. [Авторизация доступа к сущностям](docs/ru/advanced/entity-access.md)
  и [Запрет выполнения raw SQL](docs/ru/guide/14-raw-sql.md#запрет-выполнения-raw-sql)
  ([#451](https://github.com/AlexeyShirshov/nextorm/issues/451)).
- **Пространственные типы SQL Server.** Добавлена поддержка пространственных
  типов SQL Server и сохранена семантика скалярного `NULL`
  ([#446](https://github.com/AlexeyShirshov/nextorm/issues/446)).
- **Заполнение значений при вставке из глобальных фильтров.** Операции вставки
  теперь заполняют значения сущности из глобальных фильтров запросов.

### Исправлено

- Восстановлен быстрый путь кэша подготовки по сырой форме запроса для
  именованных источников и проверка запрета проекции `TimeOnly` в скалярных
  путях `First`/`Single`.

## 1.1.3

В Nextorm 1.1.3 появились провайдеры libSQL и MongoDB, запросы на чтение
локальных файлов и сервисов OData, а также новые способы использовать строки,
вставленные в PostgreSQL. Пакеты предназначены для .NET 10 и .NET 11.

### Добавлено

- **libSQL.** Используйте `nextorm.libsql` и `UseLibSql` для выполнения SQL
  на удалённом сервере или работы с локальной репликой. `Sync` загружает
  изменения с сервера, а `Push` отправляет зафиксированные изменения.
  См. [подключение к libSQL](docs/ru/connecting-providers/libsql.md)
  ([#429](https://github.com/AlexeyShirshov/nextorm/issues/429)).
- **MongoDB.** Используйте `nextorm.mongodb` и `UseMongoDB` с `IMongoDatabase`,
  чтобы читать, добавлять, обновлять и удалять документы в сопоставленной
  коллекции. См. [операции и ограничения MongoDB](docs/ru/connecting-providers/mongodb.md)
  ([#411](https://github.com/AlexeyShirshov/nextorm/issues/411)).
- **Запросы к локальным CSV и Excel.** `FileContext` фильтрует, сортирует
  и читает потоком типизированные строки из CSV в UTF-8 или именованного
  листа `.xlsx`. См. [руководство по работе с файлами](docs/ru/connecting-providers/file.md)
  ([#50](https://github.com/AlexeyShirshov/nextorm/issues/50)).
- **Запросы к OData v4.** С помощью `WebContext` читайте сопоставленные
  наборы сущностей, передавая сервису фильтры, проекции, параметры постраничного
  чтения, раскрытие навигаций и поисковое выражение.
  См. [руководство по OData](docs/ru/connecting-providers/odata.md)
  ([#51](https://github.com/AlexeyShirshov/nextorm/issues/51)).
- **Пропуск конфликтов при вставке в PostgreSQL.** Вызовите `OnConflictDoNothing()`
  в `InsertBuilder` с источником `VALUES` или `SELECT`. `Returning()` возвращает
  только вставленные строки: их можно передать зависимым операциям через
  модифицирующий CTE. См. [пропуск конфликтующих строк](docs/ru/guide/17-insert-statement.md#пропуск-конфликтующих-строк-в-postgresql)
  ([#445](https://github.com/AlexeyShirshov/nextorm/issues/445)).
- **Результат массовой вставки в PostgreSQL.** Используйте массовую вставку с
  `Returning()` в модифицирующем CTE как источник зависимой вставки в том же
  SQL-операторе. См. [массовую вставку](docs/ru/guide/22-bulk-insert.md).

[Изменения с версии 1.1.2](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.2...v1.1.3)

## 1.1.2

В Nextorm 1.1.2 появились SQL-батчи для нескольких вариантов маппинга,
типизированные объекты в батчах SQL Server и телеметрия подготовки запросов
и SQL-батчей. Пакеты предназначены для .NET 10 и .NET 11.

### Добавлено

- **SQL-батчи для нескольких вариантов маппинга.** Используйте
  `ExecuteVariantBatch`, чтобы объявить батч для нескольких значений
  `MappingVariant`. Варианты на одном соединении выполняются в одном физическом
  батче. Группы на разных соединениях могут выполняться параллельно. Nextorm
  сохраняет порядок операторов внутри варианта и возвращает наборы результатов
  в порядке переданных вариантов. На поддерживаемых провайдерах каждый вариант
  получает собственные управляемые временные объекты. См. [варианты маппинга в SQL-батчах](docs/ru/guide/25-sql-batch.md#варианты-сопоставления-и-соединения)
  ([#434](https://github.com/AlexeyShirshov/nextorm/issues/434)).
- **Выбор бакетов при шардировании.** Передайте список идентификаторов бакетов
  в `AcrossBuckets`, чтобы запросить только эти бакеты и получить результаты
  в переданном порядке. См. [руководство по шардированию](docs/ru/guide/35-sharding-and-horizontal-partitioning.md).
- **Типизированные объекты батча SQL Server.** `DeclareTableVariable<T>`
  объявляет табличную переменную, а `CreateTempTable<T>` создаёт пустую
  локальную временную таблицу. Оба метода берут столбцы из маппинга сущности
  и позволяют переопределить их для текущего батча. С помощью
  `InsertInto(...).FromProcedure(...)` можно записать результат хранимой
  процедуры со связанными входными параметрами и прочитать его через
  `batch.From(...)` в том же батче. См. [табличные переменные](docs/ru/guide/25-sql-batch.md#используйте-типизированную-табличную-переменную-sql-server)
  и [временные таблицы](docs/ru/guide/25-sql-batch.md#прочитать-результат-процедуры-через-типизированную-временную-таблицу)
  ([#425](https://github.com/AlexeyShirshov/nextorm/issues/425), [#442](https://github.com/AlexeyShirshov/nextorm/issues/442)).
- **Телеметрия запросов и батчей.** Зарегистрируйте
  `IQueryPreparationInterceptor`, чтобы собирать метрики подготовки запросов
  и кэша планов. Подпишитесь на источник активностей `NextORM` для трассировки
  подготовки запросов, генерации SQL, подготовки и выполнения батчей. Интервал
  выполнения батча измеряет вызов драйвера до получения объекта чтения;
  перечисление результатов и материализация строк в него не входят.
  См. [телеметрию](docs/ru/infrastructure/06-telemetry.md)
  ([#432](https://github.com/AlexeyShirshov/nextorm/issues/432)).
- **Соединения с репозиториями.** В типизированных соединениях `JoinAlias`
  в качестве источника можно передать `IRepository<T>`.

### Исправлено

- В PostgreSQL-батчах по вариантам работают прямое и вложенное чтение
  отложенных источников `AsTempTable()`, а также описанные в руководстве
  последовательности чтения после `UPDATE … FROM … RETURNING` в CTE.
  См. [примеры батчей PostgreSQL](docs/ru/guide/25-sql-batch.md#прочитайте-отложенную-таблицу-postgresql-в-батче-вариантов)
  ([#437](https://github.com/AlexeyShirshov/nextorm/issues/437), [#438](https://github.com/AlexeyShirshov/nextorm/issues/438), [#439](https://github.com/AlexeyShirshov/nextorm/issues/439), [#440](https://github.com/AlexeyShirshov/nextorm/issues/440), [#441](https://github.com/AlexeyShirshov/nextorm/issues/441)).
- Коррелированные условные проекции в PostgreSQL-батчах по вариантам
  больше не вызывают `ArgumentException` при генерации SQL
  ([#436](https://github.com/AlexeyShirshov/nextorm/issues/436)).

[Изменения с версии 1.1.1](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.1...v1.1.2)

## 1.1.0

В этом релизе появилось кэширование явных SQL-батчей, расширилась поддержка PostgreSQL и SQLite,
добавились новые способы захвата изменённых строк в SQL Server. Пакеты предназначены для .NET 10 и .NET 11.

### Несовместимые изменения

- Замените `Prepare()` на `PrepareBuffered()` для списков и скалярных результатов или на
  `PrepareStreaming()` для потокового чтения. Уберите `PrepareOptions.Streaming` и используйте
  соответствующий интерфейс подготовленной команды. См. [кэширование и повторное использование планов](docs/ru/engine/03-plan-cache-and-reuse.md).
- Замените `From<T>().WithVariant(variant)` на `From<T>(variant)`. Для `MERGE` передайте вариант
  в `CreateMergeBuilder<T>(variant)` вместо вызова `WithVariant` на билдере.
  См. [варианты маппинга](docs/ru/guide/33-runtime-mapping-variant.md).
- Для SQL-запросов с `SelectWhereMinOld` или `SelectWhereMaxOld` установите `nextorm.extensions`
  и перейдите на `SelectWhereMin` или `SelectWhereMax`. Эти методы не поддерживают провайдер
  в памяти. Прежние точки расширения диалекта также удалены. См.
  [переход со встроенных операторов](docs/ru/advanced/extensions-package.md#переход-со-встроенных-операторов).
- PostgreSQL-функции `crc32` и `crc32c` возвращают `long?` вместо `int?`, чтобы сохранить
  полный диапазон контрольной суммы. Пересоберите вызывающий код и обновите типы проекций.
  Для этих функций явно укажите PostgreSQL 18 или выше. См.
  [контрольные суммы PostgreSQL](docs/ru/scalar-functions/01-string-functions.md#контрольные-суммы-postgresql).

### Добавлено

- Для PostgreSQL 18 и 19 доступны возможности с проверкой версии сервера, например образы
  строк в `RETURNING` на 18 и нативный экспорт JSON через `COPY` на 19. Для табличных функций
  появились методы вроде `FromUnnest` и модификатор `WithOrdinality`. Элементы массивов можно
  читать по одному–шести индексам. См. [руководство по PostgreSQL](docs/ru/connecting-providers/postgres.md)
  и [табличные функции](docs/ru/guide/13-table-valued-functions.md).
- SQLite и PostgreSQL поддерживают создание пустых временных таблиц с первичным ключом и
  временных представлений из запросов. `AsTempView()` создаёт и читает представление в одном
  батче. В SQLite также поддерживаются коррелированные табличные функции в `CROSS JOIN`.
  См. [временные таблицы и представления](docs/ru/guide/20-create-table-as.md).
- В SQL Server `OUTPUT INTO` поддерживается для `UPDATE` и `DELETE` с соединением и для
  отдельного `MERGE`. В одном батче можно записать изменённые строки в существующую таблицу и
  выполнить запрос к ней. См. [SQL-батчи](docs/ru/guide/25-sql-batch.md#прочитать-существующую-таблицу-после-output-into).
- `BatchBuilder.Insert` и `Query` принимают лямбды. `ExecuteSql` выполняет SQL без параметров,
  когда результат не нужен. `IRepository<T>` предоставляет больше способов начать запрос
  и выполнять агрегатные операции. См. [SQL-батчи](docs/ru/guide/25-sql-batch.md),
  [сырой SQL](docs/ru/guide/14-raw-sql.md) и [репозитории](docs/ru/guide/37-repositories.md).

### Изменено

- Независимые контексты могут использовать общие совместимые планы запросов. Повторные явные
  батчи переиспользуют подходящие шаблоны SQL и совместимые команды на том же соединении.
  При каждом запуске подставляются текущие значения и выполняются все шаги.
- **Шардирование.** Планы запросов, метаданные маппинга и материализаторы кэшируются отдельно
  для варианта маппинга каждого бакета. В этом релизе `AcrossBuckets()` также группирует подходящие
  запросы списков и массивов в батчи по шардам на поддерживаемых провайдерах. Результат каждого
  бакета остаётся отдельным. См. [руководство по шардированию](docs/ru/guide/35-sharding-and-horizontal-partitioning.md#выполнение-и-параллелизм).
- Интеграционные тесты ClickHouse проверяют чтение через `remote`, `cluster`, `file` и `s3`.
  См. [проверенные сценарии для табличных функций](docs/ru/guide/provider-specific-sql/clickhouse.md#табличные-функции).

### Исправлено

- Если вычисляемое имя в `TableAlias.GetColumn` изменилось, запрос больше не использует
  кэшированный план для прежнего столбца ([#424](https://github.com/AlexeyShirshov/nextorm/issues/424)).

[Изменения с версии 1.0.11](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.11...v1.1)

## 1.0.11 — 2026-11-22

В этом релизе появились провайдерно-нейтральный API репозиториев, генерация сущностей по
интерфейсам и проекции изменяемых структур. Пакеты по-прежнему предназначены для .NET 10 и .NET 11.

- **API репозиториев.** `RepositoryContext` (переименован из `DbContext`) предоставляет
  типизированные репозитории (`Repository<T>()`) с `From`/`Join`, `Where`/`OrderBy`/`Limit`,
  `ToList`/`Count` и асинхронными вариантами, а также ограниченный `DELETE` запросами.
  См. [руководство по репозиториям](docs/ru/guide/37-repositories.md).
- **Сущности по интерфейсам.** Результаты запросов в виде интерфейсов можно материализовать
  через source generation вместо ручных POCO-классов.
- **Проекции структур.** В SQL-запросах поддерживаются проекции изменяемых структур и
  readonly-структур/record-структур с материализацией без аллокаций.
- **Документация.** Добавлено [руководство по репозиториям](docs/ru/guide/37-repositories.md)
  и расширено покрытие интеграционными тестами с реальной БД.

[Изменения с версии 1.0.10.2](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.10.2...v1.0.11)

## 1.0.10.2 — 2026-11-19

### Исправлено

- Под NativeAOT подготовка запроса с неявной проекцией всей сущности больше не падает, если
  для свойства не хватает метаданных выражения во время выполнения. Менять существующие
  запросы не нужно. Регрессионные тесты покрывают скалярные и объектные варианты
  `FirstOrDefault` и `SingleOrDefault`, а также `Any`.

[Изменения с версии 1.0.10.1](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.10.1...v1.0.10.2)

## 1.0.10

В этом релизе появились векторный поиск, варианты маппинга и маршрутизация данных. Расширилась
проверенная область поддержки NativeAOT. Пакеты по-прежнему предназначены для .NET 10 и .NET 11.

- **Несовместимое изменение для низкоуровневых расширений.** `OuterRefMarker<T>` и
  `ReplaceConstantsExpressionVisitor.GetOuterRefMarkerCI(Type)` удалены. Если вы строили внешние
  ссылки вручную, перейдите на `OuterReference.Create` и пересоберите расширение. Запросы через
  fluent API менять не нужно. См. [ссылки на значения из внешнего запроса](docs/ru/advanced/extensibility.md#ссылка-на-значение-из-внешнего-запроса).
- **Векторный поиск.** `VectorSearch` выполняет точный или приближённый поиск ближайших соседей
  в PostgreSQL и SQL Server 2025+. PostgreSQL также поддерживает типы pgvector `vector`, `halfvec`,
  `sparsevec`, `bit` и их массивы. `Vector` сравнивает координаты по значению, а не ссылки на
  объекты. Требования к серверу и индексам описаны в [руководстве по векторному поиску](docs/ru/guide/36-ai-and-vector-search.md).
- **Маппинг и маршрутизация.** [Вариант маппинга](docs/ru/guide/33-runtime-mapping-variant.md) выбирает
  физическое отображение сущности, а [маршрутизация](docs/ru/guide/34-routing-data-to-topologies.md) —
  хост. [Шардирование с консистентным хешированием](docs/ru/guide/35-sharding-and-horizontal-partitioning.md)
  поддерживает размещение бакетов и запросы по нескольким бакетам. `GroupByBucket` группирует
  строки перед массовой записью. Попытка удалить все строки шардированной сущности завершается
  ошибкой, а не удаляет данные из таблицы по умолчанию.
- **NativeAOT.** На .NET 11 `linux-x64` проверены сценарии для всех шести провайдеров, включая
  запросы, запись, сырой SQL, потоковую выдачу и предзагрузку связей. Мост EF Core по-прежнему
  требует JIT. Подробности и ограничения описаны в [руководстве по NativeAOT](docs/ru/infrastructure/05-nativeaot.md).
- **Коррелированные запросы.** Подзапросы, ссылающиеся на внешнюю строку через навигационное
  свойство, корректно находят псевдоним соединения ([#304](https://github.com/AlexeyShirshov/nextorm/issues/304)).

[Изменения с версии 1.0.9](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.9...1.0.10)
