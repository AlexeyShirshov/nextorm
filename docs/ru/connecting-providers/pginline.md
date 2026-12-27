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
`Single`), вставки, обновления и удаления — с `RETURNING` и без — выполняются через контекст, а
результаты буферизуются движком вместо потоковой передачи.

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
а на общей сессии в один момент активна не более одной транзакции.

## Ограничения

Результаты буферизуются (без потоковой передачи и потоковых LOB), а поверхность — обычный API
контекста поверх буферизованных результатов движка: пути массовой загрузки `COPY` и
специфичные для драйвера возможности хранимых процедур провайдера Npgsql в неё не входят.
Привязка параметров покрывает скалярные типы значений (целые, с плавающей точкой, decimal,
boolean, string, Guid, дата/время, `byte[]` и JSON-значения); неподдерживаемые типы параметров
или результатов завершаются с явной ошибкой вместо молчаливого преобразования. Активна одна
транзакция за раз; вложенные или параллельные транзакции отклоняются.

## См. также

- [Провайдер PostgreSQL](postgres.md)
- [Обзор провайдеров](overview.md)
- [`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession)
