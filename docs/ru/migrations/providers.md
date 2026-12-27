# Провайдеры и шардинг

Провайдер выбирается в design-time фабрике. Для каждого провайдера и независимого набора миграций храните отдельную историю SQL и снимков: одно C#-свойство может иметь разные физические типы хранения в разных базах.

Шесть провайдеров миграций поддерживают обычный CLI и три режима шардинга. libSQL поддерживает только обычный CLI (включая `--snapshot-only`); шардированная генерация отклоняет провайдера libSQL. Настройка топологии приложения и ключа шардирования описана в разделе [Шардирование и горизонтальное партиционирование](../guide/35-sharding-and-horizontal-partitioning.md).

## Выбор сценария

| Задача | Режим |
|---|---|
| Генерировать отдельную историю для одного бакета | `--bucket 52` (или `--bucket-mode variant`) |
| Создать одну начальную миграцию для всех бакетов | `--bucket 52 --bucket-mode shared-initial` |
| Изменить глобальную и шардированную модели в одном релизе | `--bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global` |

В фабрике используйте топологию приложения. Генератор не подключается к шардам, не создаёт базы или схемы, не перемещает данные и не применяет миграции.

## Миграция одного бакета

Используйте variant, если каждому бакету нужна собственная история SQL и снимков. Например, в PostgreSQL-приложении Ledger настройте модель и фабрику следующим образом. В примере 128 бакетов: подставьте фактическую топологию вашего приложения (подключение к базе не открывается).

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Postgres;

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class LedgerEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";
}

public sealed class LedgerMigrations : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime()
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Host=west.invalid;Database=ledger");
        var options = new DataSessionBuilder().UsePostgresSession().UseSharding(topology);

        return new MigrationDesignTime(options, [typeof(LedgerEntry)],
            new MigrationToolSettings(MigrationProviderKind.Postgres,
                "migrations/bucket-52", "snapshots/bucket-52"));
    }
}
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52
```

Инструмент создаёт SQL версии 1 и снимок для схемы `bucket_52`. Для последующих изменений оставьте прежний ID бакета и каталоги истории. Для другого бакета задайте отдельные каталоги SQL и снимков: CLI не добавляет номер бакета к путям автоматически.

Если фабрика выделена для определённого бакета, можно задать выбор в её настройках вместо повторения параметров CLI:

```csharp
new MigrationToolSettings(MigrationProviderKind.Postgres,
    "migrations/bucket-52", "snapshots/bucket-52")
{
    Bucket = new MigrationBucketSettings(MigrationBucketMode.Variant, 52)
}
```

Тогда обычная команда `nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll` выбирает бакет 52.

## Общая начальная миграция для всех бакетов

Используйте shared-initial, когда начальная схема всех бакетов одинакова. Возьмите ровно одну шардированную модель (LedgerEntry) и новые пустые общие каталоги. В предыдущей фабрике замените аргумент MigrationToolSettings на:

```csharp
new MigrationToolSettings(MigrationProviderKind.Postgres,
    "migrations/ledger", "snapshots/ledger")
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52 --bucket-mode shared-initial
```

Версия 1 состоит из `00001_initial.sql` и `00001_initial.snapshot.json`. Оба файла описывают шаблон, а не имя конкретного бакета. При развёртывании одни и те же файлы используются для каждого бакета; ID, переданный генератору, нужен для вычисления маппинга, а не для выбора единственной цели развёртывания.

Режим генерирует только Initial без Down, отклоняет последующие изменения модели и снимки baseline. Неизменная модель не приводит к новой генерации. Для независимого режима variant используйте отдельные истории.

## Общая миграция глобальной и шардированной моделей

Если уже есть общая Initial и нужно добавить объекты в обеих областях, mixed-upgrade генерирует два SQL-файла и один целевой снимок. Сейчас режим требует ровно две модели в определённом порядке: глобальная, затем шардированная.

Например, после общей Initial добавьте глобальную модель (без ключа шардинга):

```csharp
[Table("ledger_categories")]
public sealed class GlobalCategory
{
    [Key]
    [Column("category_id")]
    public int Id { get; set; }
}
```

В LedgerEntry добавьте nullable-свойство `public string? Note { get; set; }`. Измените фабрику: верните обе модели в нужном порядке и оставьте прежние общие каталоги:

```csharp
return new MigrationDesignTime(options,
    [typeof(GlobalCategory), typeof(LedgerEntry)],
    new MigrationToolSettings(MigrationProviderKind.Postgres,
        "migrations/ledger", "snapshots/ledger"));
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global
```

Инструмент запишет `migrations/global/00002_mixed.sql`, `migrations/ledger/00002_mixed.sql` и `snapshots/ledger/00002_mixed.snapshot.json`. Храните глобальный и бакетный потоки SQL отдельно. Прежняя Initial и её снимок не меняются.

Для mixed-upgrade нужна существующая общая история с соответствующими парами SQL и снимков, а также аддитивные изменения обеих областей. Изменение только одной области отклоняется. Если ничего не изменилось, результат — `No schema changes`. Начальный снимок без SQL для этого режима не подходит.

Чтобы задать mixed-upgrade в фабрике, установите свойство MigrationToolSettings:

```csharp
Bucket = new MigrationBucketSettings(
    MigrationBucketMode.MixedUpgrade, 52, "migrations/global")
```

Для общей Initial соответствующая настройка — `Bucket = new MigrationBucketSettings(MigrationBucketMode.SharedInitial, 52)`. Параметры CLI и фабрики можно использовать отдельно или повторять совпадающие значения. Противоречащие настройки, отсутствие ID, неправильное количество моделей и неподдерживаемое размещение приводят к ошибке, а не к выбору другого режима.

## Размещение и параметры

| Провайдер | Размещение бакета | Глобальная область mixed |
|---|---|---|
| PostgreSQL | `SchemaPerBucket`: схема bucket_52 | Схема подключения (обычно public) |
| SQL Server | `SchemaPerBucket`: схема bucket_52 | dbo |
| MySQL / MariaDB | `SchemaPerBucket`: база bucket_52 | База подключения |
| ClickHouse | `SchemaPerBucket`: база bucket_52 | База подключения |
| SQLite | `TableSuffix`: ledger_entries_52 в main | main |
| libSQL | Не поддерживается (только обычный режим) | — |

libSQL не поддерживает шардированную генерацию миграций: выбирайте `MigrationProviderKind.LibSql` только для обычного режима (включая `--snapshot-only`), и CLI отклоняет генерацию `--bucket` для libSQL. SQLite не поддерживает генерацию миграций schema-per-bucket. Шардированный CLI не генерирует внешние ключи. Для shared-initial и mixed-upgrade требуется выключить `RemoveObjects`. Смена владельца бакета, режима размещения или числа бакетов не является автоматической миграцией данных.

- `--dry-run` работает во всех трёх режимах без создания выходных каталогов и файлов: 0 — изменений нет, 2 — генерация нужна, 1 — ошибка.
- `--snapshot-only` доступен только в режиме variant: для начального снимка пустой истории или единственной SQL-миграции без снимка в конце истории. Совместно с `--dry-run` проверяет возможность генерации снимка без записи (2 — снимок будет создан, 1 — ошибка, в том числе если снимок уже существует).
- `--version` не поддерживается ни в одном шардированном режиме.

## Применение сгенерированных файлов

Выберите подключение к шарду по маппингу бакет → шард вашего приложения. Предварительно создайте нужную базу или схему. SQL применяет Goose: для бакетов, разделяющих одну базу, нужен отдельный журнал на каждый бакет и отдельный глобальный журнал. Ниже примеры для PostgreSQL; перед каждой командой задайте GOOSE_DBSTRING для нужного подключения:

```shell
# Только variant
goose -dir migrations/bucket-52 -table goose_bucket_52 postgres "$GOOSE_DBSTRING" up

# Только mixed-upgrade: сначала глобальный поток
goose -dir migrations/global -table goose_global postgres "$GOOSE_DBSTRING" up

# Shared Initial или mixed-upgrade: для каждого бакета (пример: 52)
BUCKET=52 goose -dir migrations/ledger -table goose_bucket_52 postgres "$GOOSE_DBSTRING" up
```

Для mixed-upgrade применяйте глобальный поток один раз на целевую базу до применения бакетного потока к каждому бакету. Это разные сценарии, не применяйте историю variant и общую историю к одному бакету.

В общем SQL значение переменной окружения `BUCKET` подставляется как текст. Перед запуском Goose проверяйте, что ID — каноническое неотрицательное 32-битное целое число; не передавайте непроверенный пользовательский ввод. При одинаковом размещении одни и те же шаблоны и снимки можно использовать в разных окружениях. Подключение и журнал выбираются на этапе развёртывания.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DSC-006`](../features/index.md#dsc-006) | История модельных миграций средствами NextORM |

---

[← Назад: Командная работа и CI/CD](deployment.md) · [Далее: Устранение ошибок →](reference.md)
