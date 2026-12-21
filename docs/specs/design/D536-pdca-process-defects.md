# D536 — процессные дефекты PDCA-цикла #537 (N=1/r=1/n=1)

Внутренняя спецификация процессных дефектов цикла #537 (коллекция `ir-migrations`, оверлей `pdca-dotnet`). Публичная документация на этот файл не ссылается. Содержание — строго по ретроспективе `.pdca/537/rv1/attempts/n1/check-retrospective-r1.md` §2.

## 537-ACCEPTANCE-CRITERIA-DISPOSITION-INFLATION

- **Ключ:** `537-ACCEPTANCE-CRITERIA-DISPOSITION-INFLATION`.
- **Симптом:** критерии r1 были дословными пересказами тела тикета без границы fallback (`.pdca/537/rv1/plan-r1.md:17-24`). DO с самого начала вёл C1–C6 и B3 как «документированные dispositions» (`.pdca/537/rv1/attempts/n1/remaining-inventory.md:87-94`), что по тексту r1 не могло дать `met`: CHECK r1 зафиксировал «„Задокументировано" ≠ „устранено"» по 537-05 (`.pdca/537/rv1/attempts/n1/check-report-r1.md:19`) и оставил 537-02/03/04/05/06 `unmet`.
- **Первопричина:** PLAN не классифицировал поддержанные формы на три класса до DO: (а) direct в scope этого тикета; (б) явно исключённое с follow-up; (в) baseline-disposition (C7/C8, refusals), который `met` не блокирует. Граница появилась только в r2 — после FAIL и пользовательского решения (`.pdca/537/rv2/plan-r2.md:7-11`).
- **Влияние на попытки/сроки:** попытка не сгорела (`N=1/r=1/n=1` уцелели), но цикл заплатил одним полным CHECK-раундом `FAIL → rework → refreeze → re-CHECK`, хотя бо́льшая часть блокеров была не «код не написан», а «критерий не различает disposition и нарушение».
- **Доказательства:** `.pdca/537/rv1/plan-r1.md:17-24`; `.pdca/537/rv1/attempts/n1/remaining-inventory.md:87-94`; `.pdca/537/rv1/attempts/n1/check-report-r1.md:19`; `.pdca/537/rv2/plan-r2.md:7-11`.
- **Мера предотвращения:** в PLAN каждого collection-item до DO — таблица классов форм (in-scope direct / excluded+FU / baseline-disposition) и формулировка «документированный fallback по классу (б)/(в) критерий не нарушает; недокументированный fallback по поддержанной форме класса (а) — unmet».

## 537-EXECUTOR-TEXTLESS-RESULTS

- **Ключ:** `537-EXECUTOR-TEXTLESS-RESULTS`.
- **Симптом:** полный текст planner-отчёта не был передан в child-dispatch: остался голый session ID, а файл плана закреплял лишь переданные драйвером факты (`.pdca/537/rv1/plan-r1.md:9`; `.pdca/status/537.md:40`). Тот же паттерн: «full report is not present and is not reconstructed» (`.pdca/537/rv1/attempts/n1/criteria-after-log-137.md:3`), ACT-закрытие остановилось на «mandatory raw pdca-check retrospective report (not supplied)» до получения этого текста. В evidence-каталоге десятки скриптов `update_durable_*.py`/`write_*.py` — durable-обновления закодированы как исполняемые скрипты вместо текстовых артефактов.
- **Первопричина:** handoff-контракт допускал locator-в-отсутствие текста: session ID считался ссылкой на результат, хотя sibling-сессии из executor не читаются. У CHECK/ACT ролей нет write-инструмента, поэтому полнота текста целиком зависела от дисциплины драйвера.
- **Влияние на попытки/сроки:** счётчики не пострадали, но provenance-оговорки сопровождали план на всём цикле; ACT-фаза не смогла закрыться (`record: open`, `Lessons learned: pending`) до сырого текста ретроспективы; восстановление контекста опиралось на скрипты и логи.
- **Доказательства:** `.pdca/537/rv1/plan-r1.md:9`; `.pdca/status/537.md:40` (историческая provenance-оговорка); `.pdca/537/rv1/attempts/n1/criteria-after-log-137.md:3`; `.pdca/537/rv1/attempts/n1/check-retrospective-r1.md` §2 PD-2.
- **Мера предотвращения:** handoff любого executor-вывода (planner/DO/CHECK/ACT) — полный текст в файле или inline + sha256-пин; session ID — только дополнение. Драйвер сохраняет сырой текст судьи дословно до любых статус-правок. Сначала текст-артефакт, потом механические правки статуса.

## 537-LIVE-ENV-GAP-ROUTING-BY-PROVIDER

- **Ключ:** `537-LIVE-ENV-GAP-ROUTING-BY-PROVIDER`.
- **Симптом:** в E-proof r1 продуктовые live-фейлы (SQL Server/ClickHouse/MySQL с `:49`) и env-gaps (PostgreSQL vector extension/timeout, MariaDB auth) лежали в одном списке GAP/FAIL (`.pdca/537/rv1/attempts/n1/e-proof-r1.md:21-26`), и CHECK r1 вынужден был вручную разделять «дефект кандидата» и «env-gap, не proof». В rework: PG — контейнер без published port, host→bridge timeout (логи 2713/2714); MariaDB — fixture-auth denied при рабочем root (лог 2715, 2/2). Слабость evidence: в логе 2713 нет timestamp-строки и запроса extension, measured env-gap закрыт только совокупностью 2713+2714; broad PG suite 2708 — 16 падений без baseline-сравнения.
- **Первопричина:** до r2 не было контракта, что такое measured env-gap и чем он отличается от skip; маршрут «green либо измеренный gap по провайдеру» сформулирован только в RC-1 (`.pdca/537/rv2/plan-r2.md:129-135`) как следствие FAIL.
- **Влияние на попытки/сроки:** риск двойной ошибки — кандидат мог быть забракован из-за чужой среды или пропущен по «env-gap» без измерения. Фактически: +3 пробы (2713–2715) в rework, PG live так и не доказан после PASS, MariaDB fixture-auth и 2708-baseline уехали хвостами к primary.
- **Доказательства:** `.pdca/537/rv1/attempts/n1/e-proof-r1.md:21-26`; `.pdca/537/rv1/attempts/n1/logs/production-seam-2713-rework-live-env-probe.log`, `production-seam-2714-rework-live-postgres-vector-functions-green.log`, `production-seam-2715-rework-live-mariadb-root-typed-cte-green.log`; `.pdca/537/rv2/plan-r2.md:129-135`.
- **Мера предотвращения:** pre-freeze матрица по провайдерам: для каждого — green на frozen SHA либо measured env-gap одним пакетом (endpoint/container/image, версия, precondition/extension, команда, timestamp начала/конца, точная ошибка); env-gap одного провайдера не переносится на другие. Для broad-suite падений вне touched-символов — baseline-прогон до атрибуции, иначе честная пометка «noise без baseline».
