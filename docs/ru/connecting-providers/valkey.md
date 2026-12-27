# Провайдер Valkey

Пакет `nextorm.valkey` читает документы HASH и JSON через существующий индекс
Valkey Search. `ValkeyDataContext` использует клиент GLIDE для одного узла, а не
SQL-контекст `DataContext` или диалект. Провайдер не записывает документы и не
управляет индексами.

Установите пакет провайдера:

```bash
dotnet add package nextorm.valkey
```

Целевая конфигурация: один узел с Valkey Core 9.1.0 или новее и Valkey Search
1.3.0 GA. Для индексов JSON установите совместимый модуль Valkey JSON. Пакет
предназначен для .NET 10 и .NET 11. Проверка совместимости на реальном сервере
ещё не завершена: это целевая конфигурация, а не проверенная матрица.

Создайте индекс, задайте префиксы ключей и схему, а также загрузите документы
вне Nextorm. Дайте контексту права на чтение метаданных индекса (`FT.INFO`),
версий модулей (`MODULE LIST`) и лимита результатов Search
(`CONFIG GET search.max-nonvector-search-results-fetched`), а также на
выполнение нужных поисковых команд. Контекст проверяет схему перед запросом
данных. Если метаданные отсутствуют, недоступны или не соответствуют маппингу,
исправьте индекс, права или маппинг: провайдер не сканирует ключи и не
переносит запрос на клиент.

Для проекций JSON через Search также разрешите `JSON.GET` для индексируемых
ключей. Провайдер читает только выбранные JSON-пути у найденных документов,
сохраняя порядок, лимит, оценку релевантности и расстояние Search. Отсутствующий
путь и явный JSON null различаются. Эти чтения не образуют снимок: при изменении
документа проекция читает более новые значения и завершается ошибкой, если они
не соответствуют маппингу. Если найденный документ исчез до чтения, запрос
завершается ошибкой, а не пропускает его.

Используйте доверенный сервер Valkey, ограничьте доступ индексируемыми ключами
и настройте тайм-ауты клиента GLIDE и поисковых команд на сервере. Отмена ожидания
не отменяет работу сервера. Провайдер ограничивает число незавершённых команд
GLIDE до 16 на клиент, включая команды, ожидание которых уже отменено. Лимиты
ответов применяются после получения ответа клиентом GLIDE, а не до выделения
памяти. Если сервер или его данные вне вашего контроля, ограничьте память процесса.

## Запросы к индексу Valkey

Настройте маппинг существующего индекса HASH или JSON и читайте данные
через Nextorm.

### Настройте маппинг индекса

Настройте индекс и свойства сущности в одном вызове `From<T>(cfg)`.
Укажите имя индекса и формат хранения через `HasValkeyIndex`, а для каждого
индексируемого свойства вызовите `Property(...).HasValkeyField(...)`.

В примере `client` — клиент `GlideClient`, подключённый к одному узлу Valkey,
а `books` — внешний индекс HASH. Атрибут `title` типа `TEXT` и сортируемый
атрибут `year` типа `NUMERIC` связаны с одноимёнными полями HASH:

```csharp
using NextORM.Core;
using NextORM.Valkey;

using var context = new ValkeyDataContext(client, ownsClient: false);
var books = context.From<Book>(mapping =>
{
    mapping.HasValkeyIndex("books", ValkeyStorageKind.Hash);
    mapping.Property(book => book.Title)
        .HasValkeyField("title", "title", ValkeyFieldKind.Text);
    mapping.Property(book => book.Year)
        .HasValkeyField("year", "year", ValkeyFieldKind.Numeric, sortable: true);
});

var recent = await books
    .Where(book => book.Year >= 2020)
    .OrderByDescending(book => book.Year)
    .Limit(20)
    .Select(book => book.Title)
    .ToListAsync();

public sealed class Book
{
    public string Title { get; set; } = "";
    public int Year { get; set; }
}
```

При `ownsClient: false` вы освобождаете клиент отдельно. Передайте `true`,
чтобы клиент освобождался вместе с контекстом.

Передайте настройки при первом вызове `From<T>(cfg)` для этого типа на
текущем контексте. Последующие вызовы `From<T>()` переиспользуют их.
Конвертер задаётся стандартным методом `HasConversion(...)` на билдере
свойства.

`alias` — имя атрибута индекса, используемое в запросах; `storagePath` —
поле или путь, по которому читается значение. Для индекса JSON выберите
`ValkeyStorageKind.Json` и укажите пути и псевдонимы из схемы индекса,
например `$.details.title` с псевдонимом `title`. Отсутствие поля HASH,
отсутствие пути JSON и явный JSON `null` — разные состояния. Выберите
соответствующий `ValkeyNullSemantics` для чтения; это не означает, что
предикат с `null` можно перевести на сервер. Чтобы читать идентификатор,
выберите `ValkeyKeyMode` и отметьте одно свойство методом `Key()`. Для режима
`ReturnedKey` задайте для этого свойства конвертер из `string` или `byte[]`.

### Выполните полнотекстовый поиск

Используйте общий предикат `SqlFunctions.Sql.contains` для поиска токена
в индексированном поле `TEXT`. Чтобы получить серверную оценку
релевантности, вызовите `ValkeySearch.Score()` в проекции:

```csharp
var hits = await context.From<Book>()
    .Where(book => SqlFunctions.Sql.contains(book.Title, "database"))
    .Select(book => new { book.Title, Score = ValkeySearch.Score() })
    .Limit(20)
    .ToListAsync();
```

В Valkey предикат `contains` принимает один токен: знаки пунктуации
экранируются, пробельные символы отклоняются. Используйте
`ValkeySearch.Phrase` для поиска фразы и `ValkeySearch.Prefix` для поиска
по началу токена. Разбиение на токены и сопоставление определяет индекс, а не
правила сравнения строк .NET. `string.Contains` не выполняет полнотекстовый
поиск. `Score()` возвращает серверное значение `double` из `WITHSCORES` в
Search 1.3.0 GA. BM25STD — внутренняя деталь сервера: провайдер не даёт
выбрать алгоритм и не гарантирует шкалу, стабильность или совпадение
оценок с другими реализациями. Не совмещайте проекцию оценки с группировкой
или векторным поиском.

### Найдите ближайшие векторы

Используйте общий API `VectorSearch`. Для примера нужен существующий
индекс HASH `vector-books` с полем `title` типа `TEXT` и двумерным полем
`embedding` типа `FLOAT32` с алгоритмом `FLAT` и метрикой `L2`.
Настройте индекс в `From<VectorBook>(cfg)` и выполните запрос:

```csharp
var vectorBooks = context.From<VectorBook>(mapping =>
{
    mapping.HasValkeyIndex("vector-books", ValkeyStorageKind.Hash);
    mapping.Property(book => book.Title)
        .HasValkeyField("title", "title", ValkeyFieldKind.Text);
    mapping.Property(book => book.Embedding)
        .HasValkeyField("embedding", "embedding", ValkeyFieldKind.Vector,
            loadable: false,
            vector: new ValkeyVectorOptions(2, "L2", "FLAT", "FLOAT32"));
});

var queryVector = new Vector([0.12f, -0.34f]);
var neighbors = await vectorBooks
    .VectorSearch(book => book.Embedding, queryVector,
        VectorDistanceMetric.Euclidean, 10,
        (book, distance) => new { book.Title, Distance = distance },
        VectorSearchMode.Exact)
    .ToListAsync();

public sealed class VectorBook
{
    public string Title { get; set; } = "";
    public Vector Embedding { get; set; } = new([]);
}
```

Указывайте `Cosine`, `Euclidean` или `DotProduct` для метрик индекса
`COSINE`, `L2` или `IP` соответственно. Используйте `Exact` с `FLAT`,
а `Approximate` — с `HNSW`. Valkey отклоняет запрос,
если метрика или режим не соответствуют индексу. Общий API возвращает
евклидово расстояние вместо его квадрата и отрицательное скалярное
произведение вместо `1 - dot`.

Сервер применяет `Where` перед отбором до `topK` ближайших соседей и
возвращает их в порядке возрастания расстояния. Разбиение на страницы,
`Any`, `First` и `Single` работают в этом ограниченном наборе и не меняют K.
`Count`/`LongCount`, группировка и
несовместимая сортировка для KNN не поддерживаются. `Last` допустим, только
если сервер может обратить порядок, сохранив тот же набор. Хранимый
вектор отличается от индексированного вектора и от расстояния: исключите
его из проекции, если маппинг не задаёт читаемое представление. В примере
проекция читает только заголовок и расстояние, поэтому для `Embedding`
можно указать `loadable: false`.

### Как Nextorm переводит запрос

Fluent-билдер создаёт `QueryCommand`. Nextorm подготавливает выражения
запроса и по метаданным сущности находит индекс Valkey и псевдонимы его
полей. Например, `book.Year >= 2020` превращается в `@year:[2020 +inf]`,
где `year` — псевдоним из маппинга.

При выполнении провайдер подставляет значения параметров и проверяет схему
индекса по `FT.INFO`. Чтение и векторный поиск идут через `FT.SEARCH`,
группировка и проекции с агрегатами — через `FT.AGGREGATE`. Valkey выполняет
поиск и агрегацию, а Nextorm преобразует значения из ответа в запрошенный
результат. Неподдерживаемые выражения приводят к ошибке.

### Ограничения запросов и согласованности

Целевые серверные операции включают предикаты по NUMERIC и TAG, проекции,
сортировку по совместимой схеме, постраничную выборку, `Any` и
`Count`/`LongCount` без разбиения на страницы. Целевые операции агрегирования:
группировка по NUMERIC или TAG, `Count`, `Sum`, `Min`, `Max`, `Average` и
`Having` по результатам агрегирования. Не все сочетания переводятся на
сервер. В частности, скалярный подсчёт при разбиении на страницы или
группировке не равнозначен подсчёту элементов последовательности в LINQ.
Числовые сравнения, сортировка, вычисляемые числовые проекции и агрегаты
используют семантику `double`. Значения `decimal` и значения `long` по
модулю больше 2^53 могут терять точность, даже если хранимое значение можно
прочитать точно.
Не используйте сравнение NUMERIC на равенство для точной идентификации или
контроля доступа. Используйте точный ключ или TAG с подходящими правилами
регистра и разделителей.

Используйте `Offset`, `Limit` или `Page`. `Limit(0)` снимает ограничение
размера страницы, а не задаёт пустой результат; при KNN сохраняется предел K.
Для неизменных данных цель — прочитать все совпадения или сообщить, что
серверные лимиты мешают полному чтению, а не вернуть молча первые десять.
Снимков, транзакций чтения и блокировок нет: параллельное изменение данных
может приводить к пропускам и дублям между страницами. Не полагайтесь на
порядок строк с одинаковыми ключами сортировки.

Запрос использует один индекс. Провайдер отклоняет неподдерживаемую форму
до запроса данных и не выполняет фильтрацию, сортировку, группировку или
соединения на клиенте. Вне контракта: запись, управление индексами, сырой
SQL и процедуры, соединения, пользовательские подзапросы, `LoadWith`,
операции над множествами, оконные операции, `Distinct`, наборы группировки
и `ROLLUP`, потоковый экспорт JSON/CSV, кластеры, `FT.HYBRID`, `ADDSCORES`,
векторный поиск по радиусу, курсоры и векторы половинной точности.

## Регистрация провайдера

Зарегистрируйте провайдер на `DataContextBuilder` через `UseValkey`: передайте подключённый
клиент GLIDE для одного узла и признак владения им. Это та же пара «клиент + владение», которую
принимает прямой конструктор `ValkeyDataContext(client, ownsClient)`:

```csharp
using NextORM.Core;
using NextORM.Valkey;
using Valkey.Glide;

var builder = new DataContextBuilder().UseValkey(client, ownsClient: false);
using var ctx = builder.CreateDataContext();   // ValkeyDataContext поверх зарегистрированного клиента
```

При внедрении зависимостей зарегистрируйте `services.AddNextOrmContext(builder => builder.UseValkey(client, ownsClient: false))`
и получайте `IDataContext` из области видимости. Прямое создание контекста остаётся доступно и не изменяется.

Параметры построителя для контекста Valkey:

| Параметр | Поведение |
| --- | --- |
| Фабрика логгеров (`UseLoggerFactory`), логирование чувствительных данных (`LogSensitiveData`), кэш запросов (`UseQueryCache`) | **Применяется** — снимок попадает в созданный контекст. |
| Перехватчики и политики доступа к сущностям (`AddInterceptor`, `AddPreparationInterceptor`, `AddEntityAccessPolicy`) | **Отклоняется** — создание завершается `InvalidOperationException`; у read-only провайдера Search нет SQL-конвейера и жизненного цикла соединения, которые можно перехватывать. |
| Тайм-аут команды (`UseCommandTimeout`) | **Отклоняется** — задайте тайм-ауты запросов и на стороне сервера в клиенте GLIDE. |
| Соглашение об именовании, кавычки идентификаторов, регистр ключевых слов SQL, многострочный батч-SQL (`UseNamingConvention`, `UseQuotedIdentifiers`, `UseKeywordCase`, `UseMultilineBatchSql`) | **Отклоняется** — маппинги Valkey явно называют поля индекса; SQL не рендерится. |
| Нестандартный режим eager-load, собственные провайдеры метаданных/вариантов, топологии маршрутизации, шардинг | **Отклоняется** — не поддерживается этим контекстом. |

Никакой настроенный параметр не теряется молча: отклонённый параметр завершает создание контекста
и называет параметр. Параметры, оставленные по умолчанию, никогда не блокируют регистрацию.

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `VALKEY`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-valkey"></a>[`QCC-001-VALKEY`](#qcc-001-valkey) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-003-valkey"></a>[`QCC-003-VALKEY`](#qcc-003-valkey) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-valkey"></a>[`QCC-004-VALKEY`](#qcc-004-valkey) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-valkey"></a>[`QCC-005-VALKEY`](#qcc-005-valkey) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-011-valkey"></a>[`QCC-011-VALKEY`](#qcc-011-valkey) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-018-valkey"></a>[`QCC-018-VALKEY`](#qcc-018-valkey) | [Поиск ближайших векторов через `VectorSearch`](../features/index.md#qcc-018) | [Общий API векторов и поиска](../guide/36-ai-and-vector-search.md#общий-api-векторов-и-поиска) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-valkey"></a>[`QEX-001-VALKEY`](#qex-001-valkey) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-valkey"></a>[`QEX-002-VALKEY`](#qex-002-valkey) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-valkey"></a>[`QEX-003-VALKEY`](#qex-003-valkey) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-valkey"></a>[`QFN-001-VALKEY`](#qfn-001-valkey) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-valkey"></a>[`QFN-002-VALKEY`](#qfn-002-valkey) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-valkey"></a>[`QLN-001-VALKEY`](#qln-001-valkey) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-valkey"></a>[`QLN-002-VALKEY`](#qln-002-valkey) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-valkey"></a>[`DCX-001-VALKEY`](#dcx-001-valkey) | [Контекст `IDataContext` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-valkey"></a>[`DCX-002-VALKEY`](#dcx-002-valkey) | [Регистрация `IDataContext` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-valkey"></a>[`DCX-003-VALKEY`](#dcx-003-valkey) | [Настройка источника через `DataContextBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-valkey"></a>[`DMP-001-VALKEY`](#dmp-001-valkey) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-valkey"></a>[`DMP-002-VALKEY`](#dmp-002-valkey) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-valkey"></a>[`SPE-001-VALKEY`](#spe-001-valkey) | [Роли планирования и выполнения `IDataContext`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-valkey"></a>[`PEX-001-VALKEY`](#pex-001-valkey) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-valkey"></a>[`PEX-002-VALKEY`](#pex-002-valkey) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-005-valkey"></a>[`PIN-005-VALKEY`](#pin-005-valkey) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |
