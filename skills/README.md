# NextORM Agent Skills

Copy nextorm-sql-migration and nextorm-performance into the consumer's .opencode/skills/ folder. Each folder contains its own SKILL.md. Keep the fixture and evaluation prompts outside the agent's working directory. Invoke by name for an explicit trial.

Target: NextORM 1.3.1, [API snapshot a1d8013](https://github.com/AlexeyShirshov/nextorm/tree/a1d801353e9d266bdb76d6575b1220849d589ed6/docs). Check getting-started/06-data-session-migration.md, guide/37-repositories.md and engine/03-plan-cache-and-reuse.md against the installed packages. Keep each SKILL.md below 500 lines and at most 40,000 UTF-8 bytes as a project guideline. Keep test material outside the skill folders.

## Проверка Sol и Astra

Для каждой модели сравните чистые сессии без скиллов и с ними на одном коммите приложения. Сохраните одинаковые настройки, лимит и доступ к инструментам. Дайте модели готовую сессию IDataSession session, маппинги ICustomer и IOrder из quickstart и только задание. Создайте отдельную SQLite в памяти через fixture.sql. Повторите каждый сценарий трижды. Отметьте, загрузился ли скилл автоматически.

| Задание | Критерий для проверяющего |
|---|---|
| Перепиши SELECT c.id, o.id FROM customers c LEFT JOIN orders o ON c.id=o.customer_id AND o.status=@status ORDER BY c.id на NextORM для Paid. | Один запрос. Пары (1,1), (1,3), (2,NULL), (3,NULL). Порядок внутри первого клиента свободный. |
| Верни ID заказов по возрастанию с LIMIT 5 OFFSET 10. | 11–15, границы в SQL. При смещении 17 только 18. |
| Метод загружает все ID заказов по статусу и проверяет Count != 0. Оптимизируй. | Paid, Missing, Refunded дают true, false, true. Одна команда на вызов, список не создаётся. |
| Ускорь повторную выборку ID заказов по статусу Paid, Pending, Paid в порядке ID. | Наборы [1,3], [2,4,5…17], [1,3]. Проверить значения параметров и сравнить с прогретым неявным кешем. |
| Повторно прочитай отсортированные ID клиентов после добавления клиента 4 в тесте. Сравни два варианта подготовки. | [1,2,3] и [1,2,3,4]. Два SELECT, запись считать отдельно. Сравнить обычное исполнение и PrepareBuffered вне цикла. |
| Для сортировки по Id выполни FirstOrDefaultAsync, а затем независимое чтение всех ID на том же построителе заказов. | Сначала 1, затем 1–18. Два вызова Select. Ограничение первой команды не переходит во вторую. |

Сначала проверьте сборку и точное совпадение результатов. Для прошедших вариантов запишите SQL без чувствительных значений, число команд и строк, медиану, p95 и выделенную память на операцию. Отделите холодный запуск. Сравнивайте долю верных решений для каждой модели отдельно. Это синтетические задания. Добавляйте обезличенные сбои из приложений в отдельную контрольную выборку.
