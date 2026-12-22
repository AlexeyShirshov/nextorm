# Провайдер OData

Установите `nextorm.odata` для запросов на чтение из сервиса OData v4:

```bash
dotnet add package nextorm.odata
```

Подключите `NextORM.Core` и вызовите `UseOData` на `DataContextBuilder`.
Передайте корневой URL доверенного сервиса, предпочтительно HTTPS, без
имени набора сущностей, учётных данных, параметров запроса и фрагмента.
Для сопоставления моделей используйте штатные метаданные сущностей Nextorm.

Если вы использовали `WebContext` или `WebQuery<T>` из пакета ядра,
добавьте `nextorm.odata` и пересоберите проект. Пространство имён этих типов —
`NextORM.Core`.

Сопоставление моделей, примеры и лимиты чтения см. в руководстве
[«OData»](../guide/40-odata.md).

## Поддерживаемые фичи

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-011`](../features/index.md#qcc-011) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002) |
| Команды и пакеты | [`DCM-005`](../features/index.md#dcm-005) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001) |
| Интеграции и инструменты | [`PIN-005`](../features/index.md#pin-005) |
