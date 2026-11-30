# Переход со встроенных операторов выбора экстремальной строки

Встроенные методы `SelectWhereMinOld` и `SelectWhereMaxOld` удалены. Для SQL-запросов установите
`nextorm.extensions`, добавьте `using NextORM.Extensions;` и используйте `SelectWhereMin` и `SelectWhereMax`.
Методы расширения не поддерживают провайдер in-memory. Хук `IExtremeRowRenderer` и соответствующая возможность диалекта удалены вместе со встроенными операторами.

См. [Пакет расширений](extensions-package.md).
