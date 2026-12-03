# Веб-провайдер (OData)

Установите `nextorm.web` для запросов на чтение из сервиса OData v4:

```bash
dotnet add package nextorm.web
```

Подключите `NextORM.Core` и настройте `DataContextBuilder` через `UseOData`.
Зарегистрируйте каждую модель через `Map<T>(entitySet)`, а в атрибутах
`JsonPropertyName` укажите точные имена полей сервиса. Пример и ограничения
см. в разделе [Запросы к сервису OData](../guide/30-streaming-data.md#запросы-к-сервису-odata).

Если вы использовали `WebContext` или `WebQuery<T>` из пакета ядра,
добавьте `nextorm.web` и пересоберите проект. Пространство имён этих типов — `NextORM.Core`.
