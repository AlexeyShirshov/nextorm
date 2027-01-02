# Потоковое чтение больших объектов (BLOB/CLOB)

> Читайте одно большое бинарное или текстовое значение как `Stream`/`TextReader`, не загружая его целиком в managed-память.

**Предварительные требования:** [Запросы и проекции](../engine/index.md) · [Проекции](../guide/02-projections.md) · [PostgreSQL](provider-specific-sql/postgresql.md) · [SQL Server](provider-specific-sql/sqlserver.md) · [Ограничения](../advanced/limitations.md)

## Обзор

Обычная проекция `byte[]`/`string` загружает всё значение в managed-память: row reader вызывает `GetValue`/`GetString` и создаёт массив или строку целиком. Для файла, изображения или документа размером в несколько мегабайт такая аллокация может оказаться дорогой и исчерпать память. У провайдеров с поддержкой потокового чтения терминалы LOB вместо этого открывают потоковый аксессор (`DbDataReader.GetStream`/`GetTextReader`) и возвращают объект для чтения по частям.

Эти LOB-терминалы стримят одну колонку одной строки. Чтобы стримить весь набор результатов, используйте JSON-терминал: [`WriteJson`](30-streaming-data.md#json) / `WriteJsonAsync` записывает проекцию `Select` в принадлежащий вызывающему `Stream`, удерживая живую память на уровне O(buffer), и оставляет приёмник открытым. См. [Потоковое сохранение данных](30-streaming-data.md).

## Терминалы

Sync-перегрузки принимают параметры как `params ReadOnlySpan<object?>`:

```csharp
public static Stream ToStream(this QueryCommand<byte[]> command, params ReadOnlySpan<object?> parameters);
public static Stream ToStream(this QueryCommand<byte[]> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);

public static TextReader ToTextReader(this QueryCommand<string> command, params ReadOnlySpan<object?> parameters);
public static TextReader ToTextReader(this QueryCommand<string> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);
```

Async-перегрузки принимают параметры как `params object?[]` (открытие асинхронно; перегрузка с `CancellationToken` отменяет и само открытие):

```csharp
public static Task<Stream> ToStreamAsync(this QueryCommand<byte[]> command, params object?[] parameters);
public static Task<Stream> ToStreamAsync(this QueryCommand<byte[]> command, CancellationToken cancellationToken, params object?[] parameters);

public static Task<TextReader> ToTextReaderAsync(this QueryCommand<string> command, params object?[] parameters);
public static Task<TextReader> ToTextReaderAsync(this QueryCommand<string> command, CancellationToken cancellationToken, params object?[] parameters);
```

Терминалы — extension-методы на [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1), типе, который возвращает [`Select`](xref:NextORM.Core.EntityBuilder`1.Select``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})). Перед вызовом спроецируйте ровно одну колонку `byte[]` или `string`. Каждый вызов создаёт свежую команду с `storeInCache: false`, поэтому LOB-терминал не переиспользует общую буферизованную команду той же формы запроса.

Выбирайте терминал по типу значения, которое нужно читать:

| Задача | Проекция | Терминал |
|---|---|---|
| Постепенно читать одну бинарную колонку | Ровно одна колонка `byte[]` | `ToStream` / `ToStreamAsync` |
| Постепенно читать одну текстовую колонку | Ровно одна колонка `string` | `ToTextReader` / `ToTextReaderAsync` |
| Читать многоколоночный или многострочный результат через reader провайдера | Проекция запроса | `ToDataReader` / `ToDataReaderAsync` |

Поддержка зависит от провайдера: потоковое чтение из базы доступно не везде, а in-memory оборачивает уже материализованное значение. Перед выбором терминала проверьте раздел [Провайдеры](#провайдеры).

## Использование

```csharp
using var session = new DataSessionBuilder().UsePostgresSession(connectionString).CreateDataSession();

// BLOB
await using var stream = session.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();                         // reader открыт с CommandBehavior.SequentialAccess

var buffer = new byte[81920];
int read;
while ((read = await stream.ReadAsync(buffer)) > 0)
    await destination.WriteAsync(buffer.AsMemory(0, read));

// CLOB
using var reader = session.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();

var chars = new char[8192];
int n;
while ((n = await reader.ReadAsync(chars, 0, chars.Length)) > 0)
    _ = chars[n];
```

Асинхронная форма открывает команду на базе; свои параметры передавайте в завершающем списке `params`:

```csharp
Stream stream = await session.From<BinaryEntity>()
    .Where(x => x.Id == id)
    .Select(x => x.Payload)
    .ToStreamAsync(cancellationToken, id);
```

## Именованные колонки и построчный стриминг

Потоковые аксессоры доступны и для именованных колонок (`From("table")`), в том числе в построчной проекции `IAsyncEnumerable`. Для именованных колонок используйте [`TableAlias.GetStream`](xref:NextORM.Core.TableAlias.GetStream(System.String)) / [`TableAlias.GetTextReader`](xref:NextORM.Core.TableAlias.GetTextReader(System.String)) или члены индексатора [`TableColumn.AsStream`](xref:NextORM.Core.TableColumn.AsStream) / [`TableColumn.AsTextReader`](xref:NextORM.Core.TableColumn.AsTextReader).

Для каждой строки соблюдайте следующие правила:

1. Поместите член `Stream` или `TextReader` **последним** в проекции, после всех скалярных колонок. Он открывается лениво из sequential-access reader'а.
2. Полностью прочитайте значение и освободите поток или reader внутри цикла до перехода дальше. Перечислитель владеет reader'ом и per-call-командой; SQLite также требует освободить per-row handle, потому что его локатор `rowid` удерживает statement.
3. Считайте handle недействительным сразу после перехода `MoveNext`. Не полагайтесь на поведение при его последующем использовании: PostgreSQL может вернуть байты **следующей** строки, SQL Server бросает `ObjectDisposedException`, а SQLite возвращает конец потока в конце blob'а. Единственная гарантия — устаревший handle не вернёт данные прочитанной строки.

```csharp
await foreach (var row in session.From("documents")
    .Where(t => t.GetInt32("id") == id)
    .Select(t => new { Id = t.GetInt32("id"), Data = t.GetStream("data") })
    .ToAsyncEnumerable(cancellationToken))
{
    // Поток валиден только до следующего MoveNext: прочитайте и освободите его до следующей итерации.
    await using var data = row.Data;
    await data.CopyToAsync(destination, cancellationToken);
}
```

Строковая проекция, содержащая потоковый член, готовится заново с
`CommandBehavior.SequentialAccess` и никогда не пишется в кэш планов, поэтому обычная буферизованная
проекция той же формы сохраняет свой план. В SQLite к таким строкам тоже добавляется локатор
`rowid`, поэтому источник обязан быть rowid-таблицей. MySQL/MariaDB и ClickHouse **не** дают
потокового чтения LOB с ограниченной памятью: их драйверы буферизуют всё значение даже под
`CommandBehavior.SequentialAccess`, поэтому диалекты осознанно оставляют
[`ISqlDialect.SupportsSequentialAccess`](xref:NextORM.Core.ISqlDialect.SupportsSequentialAccess)
в значении `false` по умолчанию, и терминал бросает `NotSupportedException` при выполнении запроса
(`GetStream`/`GetTextReader` у `MySqlConnector` аллоцируют вместе со значением — измеренное
отношение ≈ 4–8, а `GetStream` у `ClickHouse.Driver` вообще не реализован). Потокового выигрыша
здесь нет — используйте буферизованную проекцию `byte[]`/`string`.

## Провайдеры

| Провайдер | `ToStream` / `ToTextReader` |
|---|---|
| PostgreSQL | поддерживается (`bytea` / `text`) |
| SQL Server | поддерживается (`varbinary(max)` / `nvarchar(max)`; потоковый режим — `CommandBehavior.SequentialAccess`) |
| SQLite | поддерживается (`blob` / `text`; источник должен раскрывать `rowid`) |
| MySQL / MariaDB | `NotSupportedException` (драйвер буферизует; не memory-bounded) |
| ClickHouse | `NotSupportedException` (`GetStream` не реализован; `GetTextReader` буферизует) |
| In-memory | поддерживается (`MemoryStream`/`StringReader` над единственным материализованным значением; см. [In-memory](#in-memory)) |

Стриминг реализован для **PostgreSQL, SQL Server и SQLite** в этом выпуске. Терминал стриминга — opt-in: обычная буферизованная проекция `byte[]`/`string` продолжает работать у каждого провайдера, а запись LOB — вне области охвата. MySQL/MariaDB и ClickHouse отклоняют терминал через `NotSupportedException`, в сообщении которого назван провайдер, потому что их драйверы не дают потокового чтения LOB с ограниченной памятью (они буферизуют всё значение; `SequentialAccess` не меняет аллокации, а `GetStream` в ClickHouse не реализован), поэтому [`SupportsSequentialAccess`](xref:NextORM.Core.ISqlDialect.SupportsSequentialAccess) у них осознанно `false` — поддерживаемый путь там — буферизованная проекция. Провайдер in-memory тоже поддерживает скалярные терминалы, но стримить не из чего — `DbDataReader` нет, поэтому он возвращает обычный BCL-объект над материализованным значением; см. [In-memory](#in-memory).

Многоколоночный терминал [`ToDataReader`](#многоколоночность-todatareader) доступен на PostgreSQL, SQL Server и SQLite. PostgreSQL и SQL Server возвращают команду с sequential access. SQLite вместо этого возвращает **буферизованный reader без локатора**: запрос не открывается с `SequentialAccess` и `rowid` не добавляется, поэтому `FieldCount` совпадает с проекцией, а ordinals — с `Select`. MySQL/MariaDB и ClickHouse отклоняют этот терминал из-за отсутствия sequential access; провайдер in-memory — потому что `DbDataReader` там отсутствует:

| Провайдер | `ToDataReader` / `ToDataReaderAsync` |
|---|---|
| PostgreSQL | поддерживается (sequential-access) |
| SQL Server | поддерживается (sequential-access) |
| SQLite | поддерживается (буферизованный, без локатора; LOB не чанками) |
| MySQL / MariaDB | `NotSupportedException` |
| ClickHouse | `NotSupportedException` |
| In-memory | `NotSupportedException` |

На **одноколоночных потоковых** терминалах и построчном стриминге именованных колонок у SQLite нет собственного локатора строк, поэтому `Microsoft.Data.Sqlite` возвращает настоящий потоковый `SqliteBlob` только когда запрос выбирает ещё и `rowid`. Диалект добавляет собственный завершающий столбец-локатор — [`ISqlDialect.LobLocatorColumn`](xref:NextORM.Core.ISqlDialect.LobLocatorColumn), `"rowid"` в SQLite и `null` в PostgreSQL/SQL Server, — так что payload остаётся на позиции `0` и не является частью пользовательской проекции. Поэтому источник запроса обязан быть обычной rowid-таблицей: на `view` или таблице `WITHOUT ROWID` одноколоночная потоковая команда падает fail-closed с сырым `Microsoft.Data.Sqlite.SqliteException: no such column: rowid` — буферизованного фолбэка на этом пути нет. Многоколоночный `ToDataReader` его **не** использует: он готовит locator-free буферизованную команду (без `SequentialAccess`, без `rowid`), поэтому не привязан к rowid-источнику.

### In-memory

У [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) нет `DbDataReader`, поэтому скалярные LOB-терминалы не открывают провайдерский reader. Они выполняют запрос к in-memory источнику как обычно и оборачивают единственное спроецированное значение в обычный BCL-объект, принадлежащий вызывающему: `ToStream`/`ToStreamAsync` возвращают `MemoryStream` над `byte[]`, а `ToTextReader`/`ToTextReaderAsync` — `StringReader` над `string`. Проекция по-прежнему обязана быть ровно одной колонкой `byte[]`/`string`.

Читается только первая строка. Пустой результат и `NULL` в первом значении оба возвращают `Stream.Null`/`TextReader.Null` — скалярный API in-memory не различает «нет строки» и «строка с `NULL` LOB». На контексте нечего освобождать, и контексту не нужно оставаться живым, пока читается возвращённый объект: это обычный `MemoryStream`/`StringReader`, который не владеет ни reader'ом, ни командой. Поскольку значение уже материализовано, выигрыша O(буфера) в памяти нет — всё значение и так находится в managed-памяти.

`ToDataReader`/`ToDataReaderAsync` на провайдере in-memory по-прежнему не поддерживаются (`NotSupportedException`): отдавать нечего — `DbDataReader` отсутствует.

### Формы запросов в SQLite

SQLite может добавить локатор только к **проекции из одного источника с доступным `rowid`**. Запросы с соединениями, `DISTINCT`/`DISTINCT ON`, `UNION`, `GROUP BY` или агрегатами **не поддерживаются**; вместо ранней проверки может возникнуть ошибка драйвера SQLite.

Для одноколоночной проекции переопределение сырым [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) отклоняется с `NotSupportedException`: nextorm не может безопасно добавить `rowid`-локатор к SQL, предоставленному вызывающим кодом. Сырая проекция из двух и более колонок отклоняется с обычным `InvalidOperationException`.

## Ровно одна колонка

Терминал читает колонку с порядковым номером `0` и требует **ровно одну** колонку: ноль или несколько колонок бросают `InvalidOperationException`. Единственная колонка должна быть корректным `byte[]`/`string`; при одном столбце неподходящего типа ошибку вернёт провайдерский `GetStream`/`GetTextReader` (конкретный тип исключения зависит от драйвера). Чтобы прочитать несколько колонок — или несколько строк — через `DbDataReader`, используйте escape hatch [`ToDataReader`](#многоколоночность-todatareader) ниже.

## Многоколоночность: `ToDataReader`

Когда в проекции больше одной колонки или нужны все строки без материализации результата, используйте терминалы `ToDataReader`/`ToDataReaderAsync`. Они возвращают принадлежащий вызывающему [`DbDataReader`](https://learn.microsoft.com/dotnet/api/system.data.common.dbdatareader) поверх команды провайдера — sequential-access на PostgreSQL/SQL Server, буферизованной без локатора на SQLite:

```csharp
public static DbDataReader ToDataReader<TResult>(this QueryCommand<TResult> command, params ReadOnlySpan<object?> parameters);
public static DbDataReader ToDataReader<TResult>(this QueryCommand<TResult> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);

public static Task<DbDataReader> ToDataReaderAsync<TResult>(this QueryCommand<TResult> command, params object?[] parameters);
public static Task<DbDataReader> ToDataReaderAsync<TResult>(this QueryCommand<TResult> command, CancellationToken cancellationToken, params object?[] parameters);
```

```csharp
using var reader = session.From<Document>()
    .Where(x => x.Id == id)
    .Select(x => new { x.Id, x.Body })
    .ToDataReader(id);

while (reader.Read())
{
    var id2 = reader.GetInt64(0);
    var body = reader.IsDBNull(1) ? null : reader.GetString(1);
}
```

Терминал **не** применяет проверку «ровно одна колонка»: он отдаёт provider-reader как есть, поэтому контракт [потоковой проекции](#владение-и-освобождение) по-прежнему действует:

* **Только вперёд, последовательный доступ (PostgreSQL, SQL Server).** Читайте колонки в порядке возрастания порядкового номера и не читайте колонку дважды; LOB-колонку нужно прочитать до любой последующей колонки. В SQLite reader, наоборот, **буферизованный**: он не открывается с `SequentialAccess`, ordinals можно читать в любом порядке, а `FieldCount` равен числу колонок проекции (без добавленного локатора `rowid`). Reader остаётся forward-only у каждого провайдера.
* **SQLite буферизует, а не читает чанками.** Колонка `byte[]`/`string` в многоколоночной проекции SQLite читается целиком в managed-память (`Select(x => new { x.Id, x.Body })` возвращает `Body` через `GetString`/`GetValue`); чанкования `SqliteBlob` нет, и выигрыша O(буфера) для этой колонки тоже. Для одной большой колонки в SQLite используйте `ToStream`/`ToTextReader` — они действительно стримят.
* **Владение.** Возвращённый reader владеет нижележащим `DbDataReader` и per-call `DbCommand`; освободите его (`await using` на асинхронном пути), чтобы освободить и то и другое. Контекст остаётся живым и пригодным.
* **Отмена.** Токен отменяет открытие reader'а; он также связывается внутри `Read`/`ReadAsync` и `NextResult`/`NextResultAsync`.

`ToDataReader` поддерживается в SQLite для не-LOB проекций и — с оговоркой о буферизации выше — для LOB-колонки внутри многоколоночной проекции. MySQL/MariaDB и ClickHouse отклоняют терминал, потому что у них нет поддержки sequential access, а провайдер in-memory — потому что у него нет `DbDataReader`.

## `SequentialAccess` и кэш планов

Команда открывается с [`CommandBehavior.SequentialAccess`](https://learn.microsoft.com/dotnet/api/system.data.commandbehavior): провайдер отдаёт байты LOB по мере чтения, а не буферизует значение. Терминал стриминга готовит **свежую per-call команду** с `storeInCache: false`, поэтому он **вообще не трогает кэш планов** — ни читает, ни пишет запись. Буферизованный запрос той же SQL-формы сохраняет свой обычный план (без `SequentialAccess`) и не переиспользует LOB-команду. Наблюдаемая гарантия та же — буферизованная и потоковая формы никогда не разделяют план, — но механизм — это per-call подготовка, а не дискриминатор в ключе кэша планов.

## Владение и освобождение

Возвращённый `Stream`/`TextReader` **владеет** нижележащим `DbDataReader` и per-call `DbCommand`. Освобождение потока (предпочтительно через `await using` на асинхронном пути) освобождает и то и другое и возвращает соединение в пул; сам [`DataSession`](xref:NextORM.Core.DataSession) при этом **не** закрывается и может обслуживать дальнейшие запросы. Контекст должен оставаться живым, пока поток читается: открытие терминала на уже освобождённом контексте бросает `ObjectDisposedException`.

Для одноколоночных терминалов `ToStream`/`ToTextReader` у провайдеров баз данных освобождение также происходит при обычном исчерпании: когда чтение сообщает конец потока (или текстовое чтение сообщает его через `-1`/`0`/`null`, или завершается `ReadToEnd`), ресурсы потока и принадлежащие чтению команда и lease освобождаются автоматически, без ожидания `Dispose`, а дальнейшие чтения по-прежнему сообщают конец потока. Освобождение до исчерпания — в том числе после отмены — отпускает точно тот же набор, поэтому при досрочном прекращении всё равно освобождайте поток или reader. Запрос без строк освобождает ресурсы чтения при открытии и возвращает `Stream.Null`/`TextReader.Null`. Ни один из этих исходов не закрывает заимствованную сессию и не завершает транзакцию вызывающего кода; это остаётся явным действием вызывающего. Многоколоночный терминал `ToDataReader` выше не меняется: чтобы освободить его reader, освобождайте его явно.

На провайдере in-memory ничего из этого не действует: возвращённый `MemoryStream`/`StringReader` не владеет ни reader'ом, ни командой, поэтому его освобождение ничего не освобождает на контексте, и контексту не нужно оставаться живым, пока объект читается (открытие самого терминала на уже освобождённом контексте по-прежнему бросает `ObjectDisposedException`).

## Память и асинхронность

Память — O(буфера): материализуется только запрошенный вами фрагмент, а не всё значение. `ToStreamAsync`/`ToTextReaderAsync` асинхронно открывают reader и команду, но сам геттер провайдера (`GetStream`/`GetTextReader`) синхронен — поэтому асинхронной является та часть чтения, которой вы управляете через `Stream.ReadAsync`/`TextReader.ReadAsync` на возвращённом объекте. Отмена учитывается при открытии и проявляется исключением, не оставляя утечек reader'а или команды.

На провайдере in-memory значение материализуется до того, как терминал обернёт его, поэтому память — O(значения), а не O(буфера), а `ReadAsync` на возвращённом `MemoryStream`/`StringReader` — это обычная асинхронная поверхность BCL без обращения к провайдеру.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`QEX-006`](../features/index.md#qex-006) | Поток `ToStream` для одной бинарной колонки |
| [`QEX-007`](../features/index.md#qex-007) | `ToDataReader` для нескольких колонок |

## См. также

* [Проекции](../guide/02-projections.md)
* [Потоковое сохранение данных](30-streaming-data.md)
* [Сырой SQL](14-raw-sql.md)
* [Провайдер PostgreSQL](../connecting-providers/postgres.md) · [Провайдер SQL Server](../connecting-providers/sqlserver.md)
* [Ограничения и возможности вне области охвата](../advanced/limitations.md)

---

Источник: `src/nextorm.core/Query/Commands/QueryCommandExtensions.cs`, `src/nextorm.core/DataSession/Results/CommandReaderOwner.cs`,
`src/nextorm.core/DataSession/Lob/LobDataReader.cs`,
`tests/nextorm.integration.tests/CommonTestSuite/Lob/CommonTestSuite.Lob.cs` и тесты SQL-генерации/диалектов для `SupportsSequentialAccess`.
