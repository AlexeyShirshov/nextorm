# Провайдер PgInline

> Используйте `nextorm.pginline`, чтобы выполнять запросы и мутации Nextorm на встроенном PostgreSQL в вашем процессе, без Npgsql и внешнего сервера.

**Перед началом:** [Обзор провайдеров](overview.md) · [Провайдер PostgreSQL](postgres.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Установите провайдер

Установите `nextorm.pginline` вместо `nextorm.postgres`, если нужен встроенный движок
PostgreSQL без Npgsql:

```sh
dotnet add package nextorm.pginline
```

## Настройте контекст

`UsePgInline(dataDirectory)` работает точно так же, как `UseSqliteSession(filepath)` для SQLite: передайте
каталог данных встроенного движка (создаётся при отсутствии) в билдер — созданный
[`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession) выполняет обычный fluent API
на встроенном движке в вашем процессе. Отдельный объект-executor и planning-контекст
`PostgresSqlDataSession` не нужны. Схема базы данных должна существовать до выполнения
сопоставленного запроса.

```csharp
using var session = new DataSessionBuilder()
    .UsePgInline(dataDirectory)
    .CreateDataSession();

var rows = session.From<Item>().Where(x => x.Id == 42).ToList();
```

Текст оператора и значения параметров проходят через тот же планировщик PostgreSQL, что и путь
Npgsql, но исполнение обращается только к API движка PgInline — соединение Npgsql не участвует, а у
`nextorm.core` нет зависимости от PgInline. Запросы, терминалы (`Any`, `Count`, `First`,
`Single`), вставки, обновления и удаления — с `RETURNING` и без — выполняются через контекст.
Обычные запросы, в том числе `ToList()`, буферизуют результат.

## Чтение большого поля по частям

В контексте `UsePgInline` выберите один столбец типа `bytea` или текстового
типа. Для бинарных данных используйте `ToStream()` или
`ToStreamAsync(cancellationToken)`, для текста — `ToTextReader()` или
`ToTextReaderAsync(cancellationToken)`. Прочитайте поле до запуска другой
команды на той же сессии движка. Освобождайте поток или текстовый reader,
даже если прерываете чтение.

Например, скопируйте бинарное поле одной строки в принадлежащий вызывающему
коду поток:

```csharp
using var field = await ctx.From("attachments")
    .Where(row => row.GetInt32("id") == attachmentId)
    .Select(row => row.GetBytes("content"))
    .ToStreamAsync(cancellationToken);
await field.CopyToAsync(destination, cancellationToken);
```

Поток допускает чтение только вперёд. SQL `NULL` не равен пустому потоку:
fluent-терминал отклоняет `NULL`, а пустое ненулевое значение не содержит
байтов или символов. При последовательном чтении через data reader
проверяйте `IsDBNull` перед открытием поля. После отмены освободите reader,
прежде чем обращаться к сессии. Освобождение reader не подтверждает, не
откатывает и не освобождает транзакцию вызывающего кода.

В коде приложения используйте fluent-терминалы из примера с `UsePgInline`
выше. Методы `Stream` и `StreamAsync` нативного исполнителя — детали
реализации, а не публичные точки входа. Если в проекции есть скалярные
столбцы, исполнитель требует, чтобы единственное потоковое поле было
последним. Если форма проекции не поддерживается, исполнитель не повторяет
запрос с буферизацией. Потоковое перечисление строк без проекции LOB
работает как обычно.

## Вставка, обновление и удаление с RETURNING

```csharp
var names = session.CreateInsertBuilder<Item>()
    .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
    .Returning(x => x.Name)
    .ToList();

var updatedNames = session.CreateUpdateBuilder<Item>()
    .Set(x => x.Name, newName)
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();

var deletedNames = session.CreateDeleteBuilder<Item>()
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();
```

## Транзакции

Транзакции — обычные транзакции контекста на сессии движка, которой владеет контекст:

```csharp
var transactions = (ITransactionManager)session;
using (var transaction = transactions.BeginTransaction())
{
    session.CreateInsertBuilder<Item>()
        .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
        .Insert();

    var seen = session.From<Item>().Where(x => x.Id == 44).ToList(); // видит незакоммиченную строку
    transaction.Commit(); // или transaction.Rollback()
}
```

Сейвпоинты используют тот же менеджер транзакций (`CreateSavepoint(name)`,
`RollbackToSavepoint(name)`, `ReleaseSavepoint(name)`). Асинхронные формы зеркалят их:
`await transactions.BeginTransactionAsync()`, `await ... .ToListAsync(cancellationToken)` и
`await transaction.CommitAsync(cancellationToken)` / `RollbackAsync(cancellationToken)`. В один
момент на контексте активна одна транзакция; начало второй при активной первой отклоняется.

## Владение и время жизни движка

Контексты одного каталога данных в процессе разделяют один встроенный движок: создание второго
контекста переиспользует живой движок, а освобождение контекста отпускает его долю — движок
освобождается при освобождении последнего разделяющего контекста, после чего более поздний
контекст может заново открыть тот же каталог в том же процессе. Все разделяющие контексты
исполняются на одной сессии движка, поэтому команды диспетчеризуются движком последовательно,
а на общей сессии в один момент активна не более одной транзакции. Создание первого контекста
каталога данных — захват (acquire), открывающий встроенный движок, — сообщает об этом открытии
перехватчикам соединения билдера и записывает `Opening connection` на уровне debug; пара
сообщений связана с фасадным соединением над новым движком. Более поздний контекст, переиспользующий
живой движок, не сообщает об открытии движка при создании, а операции над уже открытым движком
соединение не открывают. Собственное фасадное соединение каждого контекста по-прежнему открывается
при первом использовании — со своими перехватчиками и журналом, как раньше.

## Ограничения

Движок PgInline `0.1.13` буферизует результаты обычных запросов.
`WriteJson` и `WriteCsv` экспортируют плоские проекции в выходной поток,
но не включают последовательное чтение поля. Контекст не поддерживает
массовую загрузку PostgreSQL через `COPY`; для массовой вставки
используйте режим `Portable`.

Для проверенных форм `FromSql` и `WithSql` передавайте именованные параметры `@name`. Прямые позиционные плейсхолдеры `$n`, написанные вызывающим, отклоняются с `NotSupportedException` до того, как оператор достигнет движка, — на маршрутах `FromSql`, `WithSql`, `PrepareFromSql`, сырого исполнения, пакетов и `COPY`, — равно как незавершённые dollar-теги вида `$target`. Позвольте провайдеру переписать ваши именованные параметры `@name` в его собственные позиционные плейсхолдеры. Последовательность `$n` внутри строкового литерала, кавычечного идентификатора, комментария или корректно завершённого dollar-quoted тела — буквальный текст, а не плейсхолдер, и передаётся без изменений. Числовой `AVG` поддерживается; в закреплённом PostgreSQL 17.5 нет нативной перегрузки `avg(timestamp)`.

Возможности драйвера Npgsql для хранимых процедур не входят в контракт. Неподдерживаемые типы параметров отклоняются. Не предполагайте, что произвольный тип результата PostgreSQL сопоставляется с нужным типом CLR. На одном сеансе движка может быть активна только одна транзакция.

Подтверждённые формы см. в [матрице фич](../features/feature-matrix.md). Отметки PgInline не означают полного паритета с провайдером PostgreSQL на Npgsql.

## См. также

- [Провайдер PostgreSQL](postgres.md)
- [Обзор провайдеров](overview.md)
- [`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession)
