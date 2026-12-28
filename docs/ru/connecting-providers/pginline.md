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

`UsePgInline(dataDirectory)` работает точно так же, как `UseSqlite(filepath)` для SQLite: передайте
каталог данных встроенного движка (создаётся при отсутствии) в билдер — созданный
[`PgInlineDataContext`](xref:NextORM.Postgres.PgInlineDataContext) выполняет обычный fluent API
на встроенном движке в вашем процессе. Отдельный объект-executor и planning-контекст
`PostgresSqlDataContext` не нужны. Схема базы данных должна существовать до выполнения
сопоставленного запроса.

```csharp
using var ctx = new DataContextBuilder()
    .UsePgInline(dataDirectory)
    .CreateDataContext();

var rows = ctx.From<Item>().Where(x => x.Id == 42).ToList();
```

Текст оператора и значения параметров проходят через тот же планировщик PostgreSQL, что и путь
Npgsql, но исполнение обращается только к API движка PgInline — соединение Npgsql не участвует, а у
`nextorm.core` нет зависимости от PgInline. Запросы, терминалы (`Any`, `Count`, `First`,
`Single`), вставки, обновления и удаления — с `RETURNING` и без — выполняются через контекст, а
результаты буферизуются движком вместо потоковой передачи.

## Вставка, обновление и удаление с RETURNING

```csharp
var names = ctx.CreateInsertBuilder<Item>()
    .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
    .Returning(x => x.Name)
    .ToList();

var updatedNames = ctx.CreateUpdateBuilder<Item>()
    .Set(x => x.Name, newName)
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();

var deletedNames = ctx.CreateDeleteBuilder<Item>()
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();
```

## Транзакции

Транзакции — обычные транзакции контекста на сессии движка, которой владеет контекст:

```csharp
var transactions = (ITransactionManager)ctx;
using (var transaction = transactions.BeginTransaction())
{
    ctx.CreateInsertBuilder<Item>()
        .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
        .Insert();

    var seen = ctx.From<Item>().Where(x => x.Id == 44).ToList(); // видит незакоммиченную строку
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

Движок PgInline `0.1.13` буферизует результаты до их чтения контекстом. `WriteJson` и `WriteCsv` экспортируют плоские проекции в выходной поток, но не читают строки из движка без буферизации. Потоковое чтение LOB и массовая загрузка PostgreSQL через `COPY` не поддерживаются. Для массовой вставки используйте режим `Portable`.

Для проверенных форм `FromSql` и `WithSql` передавайте именованные параметры `@name`. Прямые позиционные параметры `$n` не входят в контракт. Числовой `AVG` поддерживается; в закреплённом PostgreSQL 17.5 нет нативной перегрузки `avg(timestamp)`.

Возможности драйвера Npgsql для хранимых процедур не входят в контракт. Неподдерживаемые типы параметров отклоняются. Не предполагайте, что произвольный тип результата PostgreSQL сопоставляется с нужным типом CLR. На одном сеансе движка может быть активна только одна транзакция.

Подтверждённые формы см. в [матрице фич](../features/feature-matrix.md). Отметки PgInline не означают полного паритета с провайдером PostgreSQL на Npgsql.

## См. также

- [Провайдер PostgreSQL](postgres.md)
- [Обзор провайдеров](overview.md)
- [`PgInlineDataContext`](xref:NextORM.Postgres.PgInlineDataContext)
