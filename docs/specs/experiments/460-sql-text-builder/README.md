# T460: StringBuilderPool vs Span-based SQL text builder

Внутренняя спецификация. **Не публикуется** (каталог `docs/specs/**` исключён из DocFX).

**Задача:** [#460](https://github.com/AlexeyShirshov/nextorm/issues/460) · **Дата:** 2026-12-08 · **Статус:** решение принято, продуктовый код не менялся.

## Решение (TL;DR)

**Оставить текущий `StringBuilderPool` и `StringBuilder`-рендереры.** Замена на span-based builder не внедряется:

- SQL-текст - это ~2 % времени подготовки запроса, даже когда сам SQL render занимает 36-78 % подготовки. Текстовые append-операции не являются узким местом: доминируют обход выражений и трансляция.
- Лучший изолированный результат (переиспользуемый span-буфер) даёт 0.64-1.00× времени и 0.34-0.36× аллокаций на построении текста, но end-to-end это меньше ~1 % времени и ~5 % аллокаций холодной подготовки.
- Локальные упрощения не окупаются: устранение промежуточной строки через арендованный `char[]` - 1.00-1.10×, сборка «select + body» в одном буфере - 0.78-1.08× при +45 % аллокаций на длинном SQL.
- Увеличение retained capacity пула (4 KB → 64 KB) ускоряет длинный SQL (0.75-0.87× в двух прогонах), но удерживает до ~2 MB на процесс и тоже не меняет end-to-end результат.

Пересмотреть решение стоит, если #459 (унификация анализа запроса) сделает SQL render доминирующим, или если появится отдельная цель по аллокациям/AOT, где span-буфер оправдает широкий рефакторинг всех рендереров.

## Окружение

| Параметр | Значение |
|---|---|
| Runtime | .NET 11.0.0, SDK 11.0.100 |
| ОС | Linux (WSL2), kernel `6.18.58.1-microsoft-standard-WSL2` |
| CPU | AMD Ryzen 7 5800HS, 8 logical cores |
| BenchmarkDotNet | 0.15.8, `InProcessEmitToolchain` |
| Job | `Job.Default` (`NEXTORM_BENCH_FULL=1`); share probe - отдельный процесс |

Все прогоны - только построение SQL и подготовка плана: SQLite in-memory контекст, соединение ни разу не открывается, сетевого I/O нет.

## Что добавлено

| Файл | Назначение |
|---|---|
| `benchmarks/nextorm.benchmark/T460/T460SqlTextBuilderBenchmark.cs` | изолированное сравнение строителей текста на одном трассе операций |
| `benchmarks/nextorm.benchmark/T460/T460ExperimentalBuilders.cs` | экспериментальные `ValueStringBuilder` (stackalloc + ArrayPool) и `SpanBuffer` (переиспользуемый буфер, cap 64 KB) |
| `benchmarks/nextorm.benchmark/T460/T460SqlTextWorkload.cs` | генератор трасс Append/числа/вставка SELECT/CTE/UNION и исполнитель трасс для каждого строителя |
| `benchmarks/nextorm.benchmark/T460/T460ColdPathBenchmark.cs` | полный cold path подготовки (short/complex/long) + контроль cache hit |
| `benchmarks/nextorm.benchmark/T460/T460Queries.cs` | общие формы запросов для cold path и share probe |
| `benchmarks/nextorm.benchmark/T460/T460SqlRenderShareProbe.cs` | доля `nextorm.sql.render` в подготовке через публичный `IQueryPreparationInterceptor` |
| `benchmarks/nextorm.benchmark/T460/T460PreparationStageProbe.cs` | по-блочный профиль (время и аллокации) построения запроса и стадий подготовки |
| `benchmarks/nextorm.benchmark/Program.cs` | entry points `--t460-share`, `--t460-stages` |

Продуктовый код (`src/**`) не менялся.

## Методика

### Изолированное построение текста

Один трас операций проигрывается каждым строителем, поэтому варианты отличаются только реализацией буфера. Трас - смесь операций текущих рендереров: `Append(string)`, `Append(char)`, `Append(int)`, вставка SELECT-списка в начало (`Insert(0, ...)`), WITH-клауза, вложенные подзапросы/CTE/UNION-фрагменты, короткий и длинный SQL.

| Size | SQL, символов | WITH, символов | select ops | body ops | всего ops |
|---|---:|---:|---:|---:|---:|
| Short | 191 | 0 | 21 | 21 | 42 |
| Complex | 1 338 | 335 | 84 | 213 | 297 |
| Long | 9 259 | 999 | 280 | 2 494 | 2 774 |

Варианты:

1. `PooledStringBuilder_Insert` - **baseline**: два pooled `StringBuilder`, `select.ToString()`, `Insert(0, ...)`, финальный `ToString()`. Пул - та же конфигурация, что `StringBuilderPool.Shared`: `DefaultObjectPoolProvider` + `StringBuilderPooledObjectPolicy` (initial 100, retain ≤ 4096).
2. `PooledStringBuilder_NoIntermediateString` - контроль стоимости промежуточной строки: select копируется в арендованный `char[]` и вставляется как span.
3. `PooledStringBuilder_Assembled` - select-буфер становится финальным: WITH вставляется в него, body дописывается чанками (`GetChunks`), без промежуточной строки и без сдвига body.
4. `PooledStringBuilder_LargeRetention` - тот же baseline, но политика пула удерживает буферы до 64 KB.
5. `ValueStringBuilder_StackAlloc` - локальный `ref struct`: stackalloc 256, fallback в `ArrayPool<char>`.
6. `SpanBuffer_Reused` - буферы принадлежат вызывающему (контексту/кешу), переиспользуются между рендерами, cap 64 KB.

Каждый вариант обязан выдать идентичный SQL (проверка в `GlobalSetup`).

### Полный cold path

Реальная подготовка через публичный API `GetPreparedQueryCommand(..., storeInCache: false, ...)`: QueryPlanner при `false` пропускает и lookup, и запись в кеш (QueryPlanner.cs:1014-1026), поэтому скрытое попадание в кеш невозможно. Контроль `CacheHit_Short_ParameterRefresh` проверяет, что повторная подготовка одной формы действительно возвращает ту же закешированную команду (guard в конструкторе).

### Доля SQL render

Публичный `IQueryPreparationInterceptor` таймит штатные стадии `QueryPreparationEvents.SqlRender` и `Result`; числитель и знаменатель берутся из одного инструментированного пути. Guard проверяет по `CacheProbe`, что hit-arm всегда попадает в кеш, а cold-arm - никогда. Абсолютные времена probe выше BDN-значений (инструментация, режим JIT), поэтому для отчёта используются только доли; абсолютные стоимости - из BDN.

## Результаты

### 1. Изолированное построение текста (BDN, full job)

`ns/op`, в скобках - Ratio к baseline; Allocated - на операцию.

| Variant | Short | Complex | Long |
|---|---:|---:|---:|
| PooledStringBuilder_Insert (baseline) | 438.7 ns (1.00), 1 200 B | 2 164.8 ns (1.00), 7 544 B | 15 916.6 ns (1.00), 51 120 B |
| PooledStringBuilder_NoIntermediateString | 450.8 ns (1.03), 1 072 B | 2 169.3 ns (1.00), 7 144 B | 17 309.2 ns (1.10), 49 768 B |
| PooledStringBuilder_Assembled | 341.4 ns (0.78), 408 B | 2 077.8 ns (0.96), 6 688 B | 17 078.3 ns (1.08), 74 088 B |
| PooledStringBuilder_LargeRetention | 445.4 ns (1.02), 1 200 B | 2 390.3 ns (1.11), 7 544 B | 13 764.9 ns (0.87), 45 624 B |
| ValueStringBuilder_StackAlloc | 327.9 ns (0.75), 408 B | 1 899.3 ns (0.88), 2 704 B | 19 501.0 ns (1.23), 18 544 B |
| SpanBuffer_Reused | **279.2 ns (0.64)**, **408 B** | **1 731.1 ns (0.80)**, **2 704 B** | 15 784.6 ns (1.00), **18 544 B** |

Один прогон, у каждого кейса свой экземпляр пула (общий статический пул между кейсами давал ложные числа). Baseline Long между прогонами гуляет на ~10 %, поэтому значим только согласованный знак и порядок величины.

Наблюдения:

- **Переиспользуемый span-буфер** - единственный вариант, который не хуже baseline ни на одном размере: 0.64×/0.80×/1.00× по времени и 0.34-0.36× по аллокациям (остаётся только финальная строка SQL). Это верхняя граница выигрыша от смены строителя.
- **ValueStringBuilder c stackalloc** выигрывает на коротком и сложном SQL (0.75×/0.88×), но на длинном платит за аренду/рост буфера на каждый рендер (1.23×). Удержание буфера, а не его тип, даёт основной эффект.
- **Устранение промежуточной строки само по себе не помогает**: аренда `char[]` + span-вставка не даёт выигрыша (1.03×/1.00×/1.10×). Сборка без сдвига body выигрывает на коротком (0.78×), на сложном - в пределах шума (0.96×), а на длинном проигрывает (1.08×) и аллоцирует на 45 % больше: финальный буфер вырастает за 4 KB, и оба буфера выбрасываются пулом.
- **Увеличение retained capacity** помогает только длинному SQL (0.87×), короткий и сложный - без выигрыша (1.02×/1.11×). Цена - до 16 буферов × 64 KB × 2 B ≈ 2 MB на процесс.

### 2. Полный cold path подготовки (BDN, full job)

| Arm | Mean | Allocated |
|---|---:|---:|
| CacheHit_Short_ParameterRefresh | 5.243 µs | 4.02 KB |
| Prepare_Short_Uncached | 15.173 µs | 9.67 KB |
| Prepare_Complex_Uncached | 61.225 µs | 35.58 KB |
| Prepare_Long_Uncached | 885.345 µs | 673.1 KB |

### 3. Доля SQL render в подготовке

`DOTNET_TieredCompilation=0`, медианы сбатченных средних; реальные длины SQL:

| Arm | SQL, символов | Prepare, µs | SQL render, µs | Доля render | Allocated, B |
|---|---:|---:|---:|---:|---:|
| short | 45 | 28.58 | 10.47 | 36.6 % | 7 808 |
| complex | 254 | 81.29 | 33.77 | 41.6 % | 25 904 |
| long | 7 761 | 1 070.15 | 832.45 | 77.8 % | 371 384 |
| cache-hit | 43 | 7.42 | 0.00 | 0.0 % | 2 432 |

В прогонах без фиксации JIT-режима доли составили 26-39 % (short), 43-47 % (complex), 78-80 % (long) - качественно то же. Warm cache-hit не рендерит SQL вовсе, поэтому на горячем пути оптимизация строителя не может помочь в принципе.

### 4. Вклад самого строителя в подготовку

Изолированный Long-трас - 9 259 символов, реальный длинный запрос - 7 761 символ, то есть трас репрезентативен по объёму. Baseline тратит на него ~16 µs при полной подготовке 885 µs:

- доля времени строителя: ~2 %. Лучший для длинного SQL вариант (large retention) экономит ~2 µs, т.е. ~0.2 % подготовки; span-буфер на длинном SQL экономит ноль. Для короткого и сложного SQL span-буфер экономит 0.16-0.43 µs из 15-61 µs (~0.7-1 %);
- доля аллокаций строителя: 51 KB из 673 KB (~7.6 %); span-вариант сокращает её до 18.5 KB, экономя ~4.8 % суммарных аллокаций.

Именно поэтому даже уверенный изолированный выигрыш не оправдывает замену.

### 5. Профиль стадий подготовки (`--t460-stages`)

Две серии прогонов, `DOTNET_TieredCompilation=0`; доли времени - медианы по сэмплам, между сериями
расходятся не более чем на ~0.5 п.п.; доли аллокаций детерминированы. `QueryPreparer` измеряется
явным публичным `PrepareCommand` (точные время и аллокации), `Construct` - внешним stopwatch,
стадии `PlanKey`/`CacheProbe`/`SqlRender`/`Publication` - через `IQueryPreparationInterceptor`.
Формы: `short`/`complex`/`long` - без кэша (`storeInCache: false`), `cold-miss`/`cold-miss-long` -
настоящий промах (кэш очищается перед сэмплом), `cache-hit` - тёплое попадание.

| Arm | Construct | QueryPreparer | PlanKey | CacheProbe | SqlRender | Publication | Remainder |
|---|---:|---:|---:|---:|---:|---:|---:|
| short (45 chars) | 25.8 | 19.4 | - | - | 20.5 | - | 20.4 |
| complex (254 chars) | 33.6 | 26.7 | - | - | 27.2 | - | 11.6 |
| long (7 761 chars) | 36.9 | 10.4 | - | - | 46.7 | - | 5.3 |
| cold-miss (45 chars) | 25.0 | 24.5 | 2.4 | 0.5 | 20.2 | 7.1 | 18.7 |
| cold-miss-long (7 761) | 33.2 | 12.9 | 0.1 | 0.0 | 41.9 | 7.4 | 3.9 |
| cache-hit (43 chars) | 28.7 | 48.0 | 3.8 | 13.1 | - | - | 5.4 |

**Оговорка по аллокациям.** Точные границы есть только вокруг целого вызова и вокруг
`PrepareCommand`: `PreparationMetrics` доставляет наблюдения стадий в конце вызова, поэтому
`GC.GetAllocatedBytesForCurrentThread` внутри колбэка читает один и тот же итоговый счётчик для всех
стадий пакета и по-стадийное деление аллокаций было бы фиктивным. Точные бакеты:

| Arm | Construct | QueryPreparer | Остальная часть подготовки |
|---|---:|---:|---:|
| short | 23.6 % | 12.6 % | 63.8 % |
| complex | 29.8 % | 17.1 % | 53.1 % |
| long | 46.1 % | 4.2 % | 49.7 % |
| cold-miss | 19.0 % | 12.6 % | 69.8 % |
| cold-miss-long | 43.3 % | 4.3 % | 52.4 % |
| cache-hit | 39.6 % | 37.2 % | 23.2 % |

В публичной документации (`docs/engine/01-query-pipeline.md`) опубликованы доли времени по блокам
и эти три точных бакета аллокаций; те же числа нанесены на диаграмму
`docs/{,ru/}assets/diagrams/nextorm-command-execution.svg`. Для решения #460 это ничего не меняет.

Полный вывод с абсолютными медианами воспроизводится командой:

```bash
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/nextorm.benchmark -c Release -- --t460-stages t460-preparation-stages.md
```

## Решение и обоснование

| Критерий | Итог |
|---|---|
| Есть ли выигрыш у span-варианта в изоляции? | Да: 0.64-1.00× времени, 0.34-0.36× аллокаций |
| Переносится ли он в подготовку? | Нет: строитель - ~2 % времени, ~7.6 % аллокаций (span сокращает их до ~2.7 %) |
| Есть ли дешёвая локальная оптимизация? | Нет: no-intermediate и assembled - регрессии; large retention даёт ≤ 0.5 % end-to-end ценой ~2 MB |
| Совместимо ли с #459? | Span-рефакторинг затронул бы тот же render pipeline, который ещё будет меняться в #459 |
| Риск/сложность замены | Высокие: новый тип буфера во всех рендерерах (SqlBuilder, SqlSourceRenderer, SqlMutationBuilder, batch-шаблоны), вложенные lifetime и возврат буферов при исключениях, AOT/TFM |

Поэтому: **оставить текущую реализацию**. Benchmark-код остаётся в проекте как воспроизводимая база для повторной оценки.

## Воспроизведение

```bash
# Изолированное сравнение строителей (полный job)
NEXTORM_BENCH_FULL=1 dotnet run --project benchmarks/nextorm.benchmark -c Release -- --filter '*T460SqlTextBuilderBenchmark*'
# Один Size отдельно (фильтр BDN умеет матчить и значение параметра)
NEXTORM_BENCH_FULL=1 dotnet run --project benchmarks/nextorm.benchmark -c Release -- --filter '*LargeRetention*Long*'
# Полный cold path + контроль cache hit
NEXTORM_BENCH_FULL=1 dotnet run --project benchmarks/nextorm.benchmark -c Release -- --filter '*T460ColdPathBenchmark*'
# Доля SQL render в подготовке
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/nextorm.benchmark -c Release -- --t460-share t460-sql-render-share.md
```

Артефакты BDN: `benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.T460*` (gitignored).

## Ограничения

- BDN `Job.Default` в in-process toolchain на машине с фоновой активностью: числа по времени имеют заметный разброс, поэтому решения опираются на согласованный знак и порядок величины, а не на единицы процентов.
- Изолированный трас моделирует текстовые операции, но не полный обход выражений; вклад строителя оценивается сравнением с реальным рендером той же размерности.
- Share probe инструментирован и не является BDN-измерением; используются только доли, абсолютные времена probe не публикуются как стоимость подготовки.
