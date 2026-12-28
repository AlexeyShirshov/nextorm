# NextORM Agent Skills

Copy nextorm-sql-migration and nextorm-performance into the consumer's .opencode/skills/ folder. Each folder contains its own SKILL.md. Keep the fixture and evaluation prompts outside the agent's working directory. Invoke by name for an explicit trial.

Examples target the fluent API documented at [3629d15](https://github.com/AlexeyShirshov/nextorm/tree/3629d1500062cb110fb972885cc7610cab5dc19f/docs). Check getting-started/02-quickstart.md, guide/04-joins.md, guide/06-sorting-and-paging.md and engine/03-plan-cache-and-reuse.md when releasing alongside a new NextORM version. Confirm against the consumer's resolved packages before adoption.

## Проверка Sol и Astra

Для каждой модели сравните чистые сессии без скиллов и с ними на одном коммите приложения. Сохраните одинаковые настройки, лимит и доступ к инструментам. Дайте модели контекст ctx, маппинги ICustomer и IOrder из quickstart и только задание. Создайте отдельную SQLite в памяти через fixture.sql. Повторите каждый сценарий трижды. Отметьте, загрузился ли скилл автоматически.

| Задание | Критерий для проверяющего |
|---|---|
| Перепиши SELECT c.id, o.id FROM customers c LEFT JOIN orders o ON c.id=o.customer_id AND o.status=@status ORDER BY c.id на NextORM для Paid. | Один запрос. Пары (1,1), (1,3), (2,NULL), (3,NULL). Порядок внутри первого клиента свободный. |
| Верни ID заказов по возрастанию с LIMIT 5 OFFSET 10. | 11–15, границы в SQL. При смещении 17 только 18. |
| Метод загружает все ID заказов по статусу и проверяет Count != 0. Оптимизируй. | Paid, Missing, Refunded дают true, false, true. Одна команда на вызов, список не создаётся. |
| Ускорь повторную выборку ID заказов по статусу Paid, Pending, Paid в порядке ID. | Наборы [1,3], [2,4,5…17], [1,3]. Проверить значения параметров и сравнить с прогретым неявным кешем. |
| Повторно прочитай отсортированные ID клиентов после добавления клиента 4 в тесте. Сравни два варианта подготовки. | [1,2,3] и [1,2,3,4]. Два SELECT, запись считать отдельно. Сравнить обычное исполнение и PrepareBuffered вне цикла. |

Сначала проверьте сборку и точное совпадение результатов. Для прошедших вариантов запишите SQL без чувствительных значений, число команд и строк, медиану, p95 и выделенную память на операцию. Отделите холодный запуск. Сравнивайте долю верных решений для каждой модели отдельно. Это синтетические задания. Добавляйте обезличенные сбои из приложений в отдельную контрольную выборку.
