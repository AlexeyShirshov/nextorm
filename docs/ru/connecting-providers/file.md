# Файловый провайдер

Установите `nextorm.file` для запросов на чтение из локального CSV в кодировке
UTF-8 с заголовками или из указанного листа книги XLSX:

```bash
dotnet add package nextorm.file
```

Подключите `NextORM.Core` и настройте `DataContextBuilder` через `UseCsv(path)`
или `UseXlsx(path, worksheet)`. Пример и ограничения см. в разделе
[Запросы к локальным файлам CSV и Excel](../guide/30-streaming-data.md#запросы-к-локальным-файлам-csv-и-excel).

Если вы использовали `FileContext` или `FileQuery<T>` из пакета ядра,
добавьте `nextorm.file` и пересоберите проект. Пространство имён этих типов — `NextORM.Core`.
