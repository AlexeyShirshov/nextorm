# Запросы к индексу Valkey

В этом руководстве показано, как настроить маппинг существующего индекса
HASH или JSON и читать данные через Nextorm. Требования к серверу и клиенту
см. в разделе [Провайдер Valkey](../connecting-providers/valkey.md).

## Настройте маппинг индекса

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

## Выполните полнотекстовый поиск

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

## Найдите ближайшие векторы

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

## Как Nextorm переводит запрос

Fluent-билдер создаёт `QueryCommand`. Nextorm подготавливает выражения
запроса и по метаданным сущности находит индекс Valkey и псевдонимы его
полей. Например, `book.Year >= 2020` превращается в `@year:[2020 +inf]`,
где `year` — псевдоним из маппинга.

При выполнении провайдер подставляет значения параметров и проверяет схему
индекса по `FT.INFO`. Чтение и векторный поиск идут через `FT.SEARCH`,
группировка и проекции с агрегатами — через `FT.AGGREGATE`. Valkey выполняет
поиск и агрегацию, а Nextorm преобразует значения из ответа в запрошенный
результат. Неподдерживаемые выражения приводят к ошибке.

## Ограничения запросов и согласованности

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
