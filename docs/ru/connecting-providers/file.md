# Файловый провайдер

Установите `nextorm.file` для запросов на чтение локального CSV или книги XLSX:

```bash
dotnet add package nextorm.file
```

Подключите `NextORM.Core` и настройте `DataContextBuilder` через `UseCsv(path)`
для CSV в кодировке UTF-8 с запятыми и заголовками или через
`UseXlsx(path)` для книги XLSX. Имя таблицы в метаданных каждой сущности
задаёт лист для запроса.

Если вы использовали `FileContext` или `FileQuery<T>` из пакета ядра,
добавьте `nextorm.file` и пересоберите проект. Пространство имён этих типов —
`NextORM.Core`.

Модели строк, примеры и ограничения форматов см. в руководстве
[«Запросы к локальным файлам CSV и Excel»](../guide/39-file-queries.md).

## Поддерживаемые фичи

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001) |
| Интеграции и инструменты | [`PIN-005`](../features/index.md#pin-005) |
