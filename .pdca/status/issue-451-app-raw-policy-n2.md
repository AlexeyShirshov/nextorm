# Cycle status: issue-451-app-raw-policy / cycle 2

## Current state

- task: `issue-451-app-raw-policy` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: вся исходная задача SQL-политики · status path: `.pdca/status/issue-451-app-raw-policy-n2.md`
- goal: одна неизменяемая стартовая политика raw SQL для всего процесса — §PLAN record и §Original task являются источниками.
- phase: `ACT` · record: `completed` · outcome: `accepted` (источник: независимый CHECK).
- source: закрытый N1, `.pdca/status/issue-451-app-raw-policy.md` · context refs: §ACT record, §DO result:46–49, ретроспектива {"path":".pdca/issue-451-app-raw-policy/rv1/report-5be20d7abb0955d8b5d5771355c8f89f7bbd2fb8b973b7d481f2f8dcd6ac479e.md","sha256":"5be20d7abb0955d8b5d5771355c8f89f7bbd2fb8b973b7d481f2f8dcd6ac479e"}
- criteria: `C1–C6` — точный текст в §PLAN record `r1` (source: {"path":".pdca/issue-451-app-raw-policy/rv1/report-58fa6acb85607d8e8db2710bdbffeaa9b96569a2a3eee8f5555c6bc93d131e67.md","sha256":"58fa6acb85607d8e8db2710bdbffeaa9b96569a2a3eee8f5555c6bc93d131e67"})
- Mechanics: manual

## Original task

Точный источник U1–U4 и последующего дословного согласия: `.pdca/status/issue-451-app-raw-policy.md` §Original task, строки 18–28. Именная граница согласия: там же §DO result, строки 46–49, и §PLAN record `r1` ниже.

## PLAN record

### r1

{"path":".pdca/issue-451-app-raw-policy/rv1/report-58fa6acb85607d8e8db2710bdbffeaa9b96569a2a3eee8f5555c6bc93d131e67.md","sha256":"58fa6acb85607d8e8db2710bdbffeaa9b96569a2a3eee8f5555c6bc93d131e67"}

Поправка только к пути статуса (не ревизия): {"path":".pdca/issue-451-app-raw-policy/rv1/report-a6a759a94c11f93d82ed7754b4ecad7d121cac0f1aafd7e5394d3e1b60a3656c.md","sha256":"a6a759a94c11f93d82ed7754b4ecad7d121cac0f1aafd7e5394d3e1b60a3656c"}

Исходный PLAN N1: {"path":".pdca/issue-451-app-raw-policy/rv1/report-5be2d22f93a9b1d61537e60a67e661c91aa26d63e9747ea74e86dbba4994a826.md","sha256":"5be2d22f93a9b1d61537e60a67e661c91aa26d63e9747ea74e86dbba4994a826"}

Режим `backward-compatible`, baseline `e6b9fc20c1600e23fa3244e85fb2a9436bbed543`, согласие только на девять именных тестов по указанным источникам.

## Approval record

`not applicable: autonomous mode`

## DO result

{"path": ".pdca/issue-451-app-raw-policy/rv1/report-332ad7f1efd5c3cf6d33ad232478bd391ebb0fd55561ade696b08181a0c89ccb.md", "sha256": "332ad7f1efd5c3cf6d33ad232478bd391ebb0fd55561ade696b08181a0c89ccb"}

## Consolidated evidence re-gather — N2/r1/n1 (1/3)

Original independent CHECK: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d.md", "sha256": "7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d"}
Independent scout, full verbatim source: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-1ad5308224166263b8856f16b64ce4c26a8ac05cd9e5959e43fedea652852480.md", "sha256": "1ad5308224166263b8856f16b64ce4c26a8ac05cd9e5959e43fedea652852480"}
Original provider diagnosis: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-dc1d6a30a1f4c4116e3158edc80e52093e353b9edd7f8627b3eb44f2c9af4975.md", "sha256": "dc1d6a30a1f4c4116e3158edc80e52093e353b9edd7f8627b3eb44f2c9af4975"} (original path `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/regather-provider-diagnosis.md`). Underlying logs: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/regather-provider-discovery.log`, `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/regather-wslc-route.log`, `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/regather-endpoint-prerequisites.log`. No authorized route was verified; server availability remains unknown.

- C1/C2/C5: static mapped construction paths and startup ownership for SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse, and unshipped libSQL in scout lines 10–21. No assumption about arbitrary external factories. No server executions prove default/opt-in, direct/builder/DI agreement or live compatibility.
- C4: scout compared the three authorized replacements and the six setup migrations, exact child selection, denial message, cache checks and BindEntity boundary (lines 23–37). Prior SQLite proof reused (61/61 native IDs); no new run. Not run on PostgreSQL, SQL Server, MySQL, MariaDB or ClickHouse: authenticated readiness/version, allow/deny in separate fresh processes, context agreement within each process, and applicable bounded raw/typed/refusal scenarios. No verified endpoint/settings or native provider roster/results; no server skip or failure claimed. Unshipped libSQL source-only; no authorized libSQL live endpoint or run.
- C6: scout lines 39–49 corroborate the two published guides and the Markdown search; C# example source absence of an unresolved old reference was not established by that observation. No DocFX.
- C3 was met in the previous CHECK; no new execution. Candidate unchanged: manifest SHA-256 `6d89b56fd0742856b927ff24937b74ef3fdc4896b6dec9f5ad4321d71a382518`, nine matching file hashes verified by DO. Scout did not independently rehash, build, or run tests. No product edit, no new attempt. Independent recheck requested, no verdict from DO.

## CHECK record

{"path":".pdca/issue-451-app-raw-policy/rv1/report-7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d.md","sha256":"7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d"}

Повторный независимый CHECK (полный исходный отчёт): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c.md", "sha256": "ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c"}

Recovery: один сбор доказательств r1 исчерпан; нового продуктового дефекта нет. C3 met; C1/C2/C4/C5/C6 unverified. Нет подтверждённого разрешённого маршрута к PostgreSQL, SQL Server, MariaDB, MySQL, ClickHouse: разрешение имени `wslc` в Linux и Windows — exit 2, все пять настроек подключения не заданы. Доступность самих серверов неизвестна. Для C6 отдельно не проверены применимые C#-примеры на неразрешённые ссылки на старый setter. Возобновить тот же CHECK только по уведомлению хоста или уполномоченному отчёту executor/scout об изменении доступности штатного маршрута и приватной конфигурации. Это не доказательство поведения и не закрытие C6. Не опрашивать среду и не начинать новый сбор или попытку.

## CHECK Recovery — changed availability, N2/r1/n1 (1/3)

Latest independent CHECK: {"path":".pdca/issue-451-app-raw-policy/rv1/report-ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c.md","sha256":"ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c"}.
User correction, verbatim: «ты пробовал wslc.exe ps?». The authorized caller reported the exact command succeeded and listed existing PostgreSQL (pgvector and 19), SQL Server, ClickHouse, MySQL and MariaDB. DO reproduced `wslc.exe ps` (exit 0), identified the executable, verified 9/9 candidate hashes and found no matching integration DLL process: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-wslc-discovery.log`. The earlier bare-name resolution probes do not establish route absence. Six caller-reported loopback bindings accepted TCP serially (including both PostgreSQL bindings); no authentication, database identity, version or fixture was confirmed: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-worker-tcp.log`.

The five private external connection overrides are still unset and no matching credentialed connection setup was supplied in the authorized signal. Fixture anchors, including the fallback container construction/start paths, are in `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-fixture-route.log`; client/override presence in `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-fixture-inputs.log`. No guessing credentials, container provisioning, runtime switch or launching fixtures without the applicable override. Required signal: securely supply the matching private fixture override for each authorized provider via the test worker environment, with the intended PostgreSQL instance/version identified. Do not put credentials in the status, packet or logs.

No provider test process or build started; no server native IDs/outcomes exist. For PostgreSQL, SQL Server, ClickHouse, MySQL and MariaDB the same gaps remain: authenticated readiness/identity/version, separate permissive/restrictive process runs including applicable typed/raw operations with semantic refusal, and same-process agreement of relevant creation paths. Prior SQLite 61/61 reused, not rerun. C6 C# example coverage remains separate and unverified. Neither the previous report nor earlier diagnostic is rewritten; this supersedes their route-discovery inference only. No change to candidate, counters, defect history or previously exhausted general re-gather. CHECK owns the next decision.

Последний независимый CHECK, полный исходный отчёт: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-09974bf386c9920383334284725bf91777e557592667779d015e292fd158d3a8.md", "sha256": "09974bf386c9920383334284725bf91777e557592667779d015e292fd158d3a8"}

Текущий сигнал Recovery заменяет прежний вывод об отсутствии маршрута: `wslc.exe ps` exit 0, шесть TCP-привязок доступны. Все пять приватных fixture settings не заданы, целевой PostgreSQL (`pgvector` или `19`) не указан. Аутентификация и серверные тесты не запускались; отказ БД и дефект продукта не установлены. C3 met; C1/C2/C4/C5/C6 unverified; проверка C#-примеров — отдельный пробел C6. Кандидат (9 файлов), история дефектов и N2/r1/n1 (1/3) неизменны. Возобновить тот же CHECK только после подтверждения по разрешённому каналу, что приватные настройки безопасно переданы тестовой среде для всех пяти существующих провайдеров и указан нужный экземпляр PostgreSQL. Не записывать значения. Без повторного сбора, опроса или перехода в DO/PLAN/ACT.

### Наблюдение по новому указанию пользователя (вне исчерпанного сбора r1)

«почему ты не провел тесты и закрыл цикл????» — по переданному указанию работа над доказательствами возобновлена. HEAD `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, совпали 9/9 хешей `candidate-final-inputs.sha256`. Точные стартовые C#-примеры EN и RU извлечены из `docs/guide/14-raw-sql.md:9` и `docs/ru/guide/14-raw-sql.md:9` и по отдельности скомпилированы против уже собранной `nextorm.core.dll` (копия из SQLite test build имеет тот же SHA-256), оба exit 0. Логи: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/post-stop-docs/en.log`, `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/post-stop-docs/ru.log`. Компиляция не подтверждает остальные C#-примеры; не запускались DocFX и сами snippets.

Все пять штатных connection settings в worker остаются unset; проверенные локальные конфигурационные файлы отсутствуют, см. `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/post-stop-fixtures.log`. Прежнее подтверждение `wslc.exe ps` и TCP сохраняется. Аутентификация и серверные тесты не запускались, отказ БД не установлен. Нужны разрешённые приватные настройки тестового worker и выбор PostgreSQL (`pgvector` или `19`). Наблюдение передаётся драйверу отдельно; это не второй сбор C6 в r1, не новый CHECK, не PASS и не ACT. Счётчики, кандидат и последний независимый отчёт без изменений.

Точные источники отдельного наблюдения и сверки дубликата (вне второго сбора r1):

{"path": ".pdca/issue-451-app-raw-policy/rv1/report-299ebd7144b4ccd1b128b404a7e06ca56dab6e1da30a731333dda99eaa074d89.md", "sha256": "299ebd7144b4ccd1b128b404a7e06ca56dab6e1da30a731333dda99eaa074d89"}

{"path": ".pdca/issue-451-app-raw-policy/rv1/report-a6b939462ba611131a2e4334088f2039e1124bc0849bad0e7e9e90cc6844fb17.md", "sha256": "a6b939462ba611131a2e4334088f2039e1124bc0849bad0e7e9e90cc6844fb17"}

Последний независимый CHECK (полный оригинал; допустимость уже выполненных компиляций C6 и актуальный маршрут Recovery): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6.md", "sha256": "9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6"}

## CHECK Recovery — direct passwordless readiness observation

New explicit user correction: «там не нужна аутентификация». A successful authorized passwordless readiness query would satisfy the connection prerequisite; a secret variable is not itself an unconditional prerequisite. Last exact CHECK: {"path":".pdca/issue-451-app-raw-policy/rv1/report-9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6.md","sha256":"9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6"}. Current status `.pdca/status/issue-451-app-raw-policy-n2.md`: - cycle: `N=2` · revision: `r=1` · attempt: `n=1`, 1/3, CHECK/Recovery open/not accepted, candidate commit `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`; `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/passwordless-readiness/provenance.log` verifies all nine manifest entries. No product edits or provider test runs. No new attempt or general r1 re-gather.

Read repository provider fixtures under `tests/nextorm.integration.tests/Providers/Containers` (external override and container fallback anchors in `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-fixture-route.log`). External overrides still unset. Existing wslc inventory and worker TCP evidence retained; no provisioning. From the Linux worker, serialized on `/tmp/opencode/integration/run.lock`, used existing ADO drivers for caller-identified loopback bindings and ordinary/default provider principals, no supplied or guessed password. Probe performs connection Open then read-only version query; it logs only sanitized phase, exception type, SQL state/code and password diagnostic marker. These are observations for those exact routes/principals, not evidence that every legitimate passwordless route fails. Disclosed no credential values. No other service secrets sought.

| Route | Result | Evidence under `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/passwordless-readiness` |
|---|---|---|
| PostgreSQL pgvector and 19 | open failed, NpgsqlException with password-related diagnostic, both exit 2; version and chosen fixture unverified | `pgvector.log`, `postgres19.log` |
| SQL Server | initial reference-driver activation failed (PlatformNotSupported, exit 2); corrected to shipped Unix runtime driver, open rejected with SqlException 18456, exit 2 | `sqlserver.log`, `sqlserver-unix.log` |
| ClickHouse | Open returned but version request failed with ClickHouseServerException and password-related diagnostic, exit 2 | `clickhouse.log` |
| MySQL and MariaDB | open rejected with SQLSTATE 28000 / 1045, both exit 2 | `mysql.log`, `mariadb.log` |

Scratch readiness probe builds `build.log`, `build-unix.log` exit 0, memory 4431452 and 4415612 kB, one probe per process with timeout 20 and 2 GiB GC cap. No identity/version query completed successfully. Existing integration core DLL does not match previously built candidate core DLL (both hashes in provenance), so it was not run or treated as a frozen build; no xUnit server IDs/results were claimed, and no product build started. Named MariaDB raw-source class found semantically but no compatible frozen discovery because connection prerequisite failed. On a verified new route, still need matching fixture semantics and roster, allowed/denied policy lifetimes with semantic refusal, direct/builder/DI agreement and passing live evidence. No container lifecycle changes. Context7 was unavailable (quota); no external API-doc result claimed.

SQLite 61/61 and C6 startup-snippet compilations remain unchanged; other applicable C# examples still a separate proof gap. Please independently assess this genuine new connection evidence and route: a working authorized fixture route/principal (including a passwordless one), with PostgreSQL target identification, is needed. Do not report database outage, claim independent acceptance, or treat a TCP handshake as readiness.

Последний независимый CHECK (полный оригинал, оценка фактических проб и маршрут Recovery): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53.md", "sha256": "a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53"}

## CHECK Recovery — fixture-local PostgreSQL and current-build provenance

Status `.pdca/status/issue-451-app-raw-policy-n2.md`, - cycle: `N=2` · revision: `r=1` · attempt: `n=1`, attempt 1/3. Candidate `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, 9/9 frozen hashes matched; no product edits or attempt. Last independent CHECK: {"path":".pdca/issue-451-app-raw-policy/rv1/report-a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53.md","sha256":"a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53"}.

- Fixture-local identity: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/fixture-route-recovery/postgres-route-context.log` reproduced the caller-authorized `wslc.exe exec ... psql --no-password ... select version()` on pgvector, exit 0, PostgreSQL 17.12. Caller also reported local socket success and that the separate 19 fixture rejects the supplied role as unknown (not rerun). The successful command ran inside the database container, not on the worker's published-port route. The latter previously failed with a password diagnostic; nothing indicated that its authentication conditions changed, so it was not retried.
- Existing runner route: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/fixture-route-recovery/provenance.log` inventory exit 0 shows database/service containers, no visible test runner. No worker fixture overrides, PostgreSQL service/passfile selectors or ordinary worker service/pass files were found (`runner-route.log`, `postgres-route-context.log`); no file or environment secret read. The working PostgreSQL fixture did not offer a `dotnet` command in the local process (exit 127, `fixture-runner-prerequisites.log`); repository PG19-only fixture explicitly requires major 19, so do not substitute 17.12. Initial Docker-style format probes were unsupported by wslc.exe (exit 1 each in `runner-route.log`); supported table inventory succeeded. No container lifecycle or configuration touched, no attempt to relay around auth.
- Build prerequisite improved: current integration and production core DLLs match (`1392152aa41bebcf0929cd8505e75e8b8af5e2d628688d4a1aa4932aed7b0a79`); test DLL SHA-256 `8c4e5066eeff51655ebb9e23d23c7eacf69e6b6dc58271e2f7f2690e219a3818`. Caller reported rebuilt candidate 0 warnings/errors and cached raw SQLite 4/4; this packet contains separate discovery of four exact native IDs from current DLL (`.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/fixture-route-recovery/sqlite-native-roster.log`, exit 0), not their caller execution transcript and not a rerun. Previous independently recorded SQLite 61/61 stands.
- No verified worker route for pgvector or changed route for SQL Server, MySQL, MariaDB or ClickHouse. Prior per-provider connection failures remain the applicable observations for those exact routes; their xUnit policy cases did not run. C1/C2/C4/C5 remain without live server proof; C6 other applicable C# examples still outstanding. No provider outage claimed. Minimum remaining prerequisite: a legitimately configured worker endpoint/principal or already authorized runner with observed query/instance/version from its namespace; passwordless is acceptable. After that, run applicable bounded native IDs on matching binaries with lock and caps. No new general r1 re-gather, no independent verdict from DO.

Последний независимый CHECK (полный оригинал; оценка контейнерного маршрута и совпавших DLL): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544.md", "sha256": "e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544"}

Повторно переданный сигнал PostgreSQL 17.12 уже учтён этим CHECK; новый рабочий маршрут из среды тестового runner не представлен. Прежние пробы не повторялись, новый пакет не требуется.

## Separate user-supplied execution evidence — full SQLite

Current status `.pdca/status/issue-451-app-raw-policy-n2.md`: - cycle: `N=2` · revision: `r=1` · attempt: `n=1` (1/3), CHECK/Recovery open, not accepted. Candidate `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`; independently checked 9/9 manifest entries at `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/candidate-final-inputs.sha256`. Current core DLL in SQLite and integration bins both SHA-256 `1392152aa41bebcf0929cd8505e75e8b8af5e2d628688d4a1aa4932aed7b0a79`. This is current identity corroboration, not a contemporaneous run hash in the archived log.

User reported a lock-held rebuild/run including `dotnet test --project tests/nextorm.sqlite.tests -c Debug` without `--no-build`. Full original copied byte-identically from `/home/alex/.local/share/opencode/shell/f1a6e9745f36b4dc3eb2e6f9da24560512032d86/sh_2468fdb4b001W9cM6j9D6cZi6x.out`: {"path":".pdca/issue-451-app-raw-policy/rv1/n2-user-full-sqlite.out","sha256":"2ab8374fe7714c423602a7d67ccee7b72b558ef82e5bb7ffba3ca33baec49847"}. Summary: runner reports Passed, 2394 total, 2393 passed, 0 failed, 1 skipped, 4m45.509s. Exact skipped case `NextORM.Sqlite.Tests.SqliteRowIdLobProbeTests.Sqlite_RowId_Projection_Streams_Lobs_MemoryBounded`; reason: `Set NEXTORM_LOB_SQLITE_PROBE=1 to run the SQLite rowid LOB capability probe.` The original includes the selected DLL path, not the shell exit code, command transcript, memory/lock receipts or native per-ID event roster. No rerun or invented exit/per-ID data. Separate from prior 61/61 native reconciliation; do not add counts together or infer server behavior.

Latest independent CHECK retained unchanged: {"path":".pdca/issue-451-app-raw-policy/rv1/report-e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544.md","sha256":"e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544"}. Server-route coverage: `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/fixture-route-recovery/remaining-route-audit.md`. No materially different configured worker route or changed host availability in this signal. No server probe/test, duplicate run, or new general r1 gather. Fixture-local PostgreSQL 17.12 alone is not a worker route. Other applicable C# examples remain C6 proof gap; both EN/RU startup compilations retained. This packet is for disposition of existing external evidence by the independent reviewer, not a request to change verdict without required evidence.

Дубликат отправки ранее оценённой квитанции `check-0d142488592ba74be11262c9269449b966f0aadcc8723afabb4157bbb9c74d25.md`: полный ответ CHECK {"path": ".pdca/issue-451-app-raw-policy/rv1/report-edcbe5d127815340adb2c0e231faa51b5037eacbeac9472b3b65bb2fb335b36d.md", "sha256": "edcbe5d127815340adb2c0e231faa51b5037eacbeac9472b3b65bb2fb335b36d"}. Повторный CHECK не проводился; не новое доказательство, попытка, вердикт или разрешение на повторный запуск.

## CHECK Recovery — user-directed external server launches

Current `.pdca/status/issue-451-app-raw-policy-n2.md`, - cycle: `N=2` · revision: `r=1` · attempt: `n=1` (1/3), CHECK/Recovery open, not accepted. Same candidate `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, nine-file manifest `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/candidate-final-inputs.sha256`. Prior substantive CHECK `.pdca/issue-451-app-raw-policy/rv1/report-e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544.md`; duplicate response is preserved in status, not a verdict. Exact new user receipt: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-1e060668af7ee139c034bc5b6dde5628f44ba3336e61f4f4b99d7014b8601752.md", "sha256": "1e060668af7ee139c034bc5b6dde5628f44ba3336e61f4f4b99d7014b8601752"}.

New actual external xUnit launches, not earlier readiness probes. Per user: passwordless external override, serial bounded launch, one native case per provider, no provisioning, candidate-built DLL, shell exit 1 per launch. Observed directly in four preserved logs: display names and each summary (total 1, failed 1, skipped 0, not run 0), with fixture-setup failure. Shell exit, exact native discovery roster/IDs and per-launch binary hash are not directly captured by these stdout logs. Prior rebuilt DLL match supports provenance but is not a per-launch identity receipt. Nothing here establishes product assertion failure or success.

| Provider | Case / attributed route | Observed failure |
|---|---|---|
| PostgreSQL | `PostgresSpecificTests.ExecuteRaw_FunctionViaSelect_ShouldReturnValue`, 5433 | user report only: `EnsureSeeded` at Open, missing password for SASL-SCRAM-SHA-256; PG stdout retained by primary harness, exact log path/handle not supplied |
| SQL Server | `SqlServerSpecificTests.IifChoose_ShouldEvaluateCondition`, 41433 | `sqlserver.log`: login failed during setup |
| MySQL | `MySqlSpecificTests.ExecuteRaw_Parameter_ShouldRoundTripThroughProviderParameter`, 3307 | `mysql.log`: access denied during setup |
| MariaDB | `MariaDbSessionIdentitySpecificTests.SessionIdentity_MariaDbFunctions_ShouldExecuteAndMatchNativeValues`, 3308 | `mariadb.log`: access denied during setup |
| ClickHouse | `ClickHouseTypedCteIntegrationTests.TypedCte_Ordinary_ShouldStillReturnData`, 8123 | `clickhouse.log`: fixture initialization returned 194 REQUIRED_PASSWORD, version 25.8.33.6 |

- `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/user-server-launches/clickhouse.log` SHA-256 `359321586e15a6e312845076056e0c6c347a7faf9a36751e64f798e5ed9cb30a` (byte-identical copy of `/tmp/opencode/issue-451-clickhouse-test.log`).
- `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/user-server-launches/mariadb.log` SHA-256 `656c15369a10642fbaa8310069ead8e404ae57dd65348fca7af816b7d7f9b195` (byte-identical copy of `/tmp/opencode/issue-451-mariadb-test.log`).
- `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/user-server-launches/mysql.log` SHA-256 `b1abe2a87390adacc081334be7fb6bb66b01b1d44c373bb7bfd6b941ba48e423` (byte-identical copy of `/tmp/opencode/issue-451-mysql-test.log`).
- `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/user-server-launches/sqlserver.log` SHA-256 `ee6fab07b61ccbbef9a8014c314afbf5a55de7b35e368579c40aa5127a8daac3` (byte-identical copy of `/tmp/opencode/issue-451-sqlserver-test.log`).

No new authorized working worker route, no retry or probing in this dispatch, no new product attempt or second general r1 gather. Earlier fixture-local PG 17.12 is distinct from the worker route. Prior SQLite results (61 native IDs, full suite separately) and EN/RU compilation evidence retained. C6 other applicable C# examples still unverified. For independent CHECK: adjudicate the new external execution logs as setup evidence, not as product outcomes. A working authorized route from the runner namespace to the intended instance/version remains required; passwordless is sufficient. Do not infer server outage, rerun unchanged routes, or request values in reports.

Последний независимый CHECK (полный оригинал; оценка записей серверных запусков отдельно от проб соединения): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe.md", "sha256": "14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe"}

Четыре исходных stdout подтверждают Failed при подготовке фикстур до продуктовых утверждений, не skipped/not-run; дефект продукта не установлен. PostgreSQL — сообщение инициатора, точного stdout нет. Shell exit, native ID и идентичность сборки в момент запуска — данные инициатора, а не доказательство из stdout. Тот же CHECK остаётся в Recovery до успешного запроса из среды .NET-раннера к предназначенному тестовому экземпляру с подтверждением его идентичности и версии.

## CHECK Recovery — owned wslc fixtures, new verified server results

Exact authorization: «значит поднимай собственные». Status `.pdca/status/issue-451-app-raw-policy-n2.md`: - cycle: `N=2` · revision: `r=1` · attempt: `n=1`, attempt 1/3. Same candidate `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, nine input hashes reconfirmed, no product edits. Last independent CHECK exact reference: {"path":".pdca/issue-451-app-raw-policy/rv1/report-14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe.md","sha256":"14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe"}. New Recovery signal, not a second general r1 gather and not a new attempt.

Final verified loopback-only, test-owned fixtures (`.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/fresh-ports`), no Podman or image pull. Authorized test-only authentication supplied privately via ephemeral files/environment; safely redacted output, no credentials in evidence. Runs serialized with the integration lock and time/GC caps; exact commands and exit codes in per-provider logs. Same existing integration DLL SHA-256 `8c4e5066eeff51655ebb9e23d23c7eacf69e6b6dc58271e2f7f2690e219a3818` and core `1392152aa41bebcf0929cd8505e75e8b8af5e2d628688d4a1aa4932aed7b0a79`. Scratch policy harness only compiled (memory gate 4714880 kB, exit 0, `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/policy-build.log`); product not rebuilt or edited. Context7 unavailable due quota; locally shipped wslc help consulted.

| Provider | Worker query version | Exact native xUnit ID | Native result | Additional defensive direct-context result |
|---|---|---|---|---|
| clickhouse | 25.8.33.6 | `4ab3bf4c6b66a48927866909835152aa81ee18d9c0aae7fb636fbe9c3250c3ef` | 1 passed, exit 0 | default + deny; both exit 0, 2 contexts per process |
| mariadb | 11.4.13 | `b5c0f675395c2b11b47e2b7a59d7864ce3da8a048bddaf3df36bbdedfbdbdb17` | 1 passed, exit 0 | default + deny; both exit 0, 2 contexts per process |
| mysql | 8.4.11 | `b1a71381866d3eb026aa4931a48a7e54633fbc66993c2539f0a3c60bf59a003f` | 1 passed, exit 0 | default + deny; both exit 0, 2 contexts per process |
| pgvector | 17.12 | `0ffc72e083fe08693164737e45a19a10a168cf32f0afe7971342aade78b2e256` | 1 passed, exit 0 | default + deny; both exit 0, 2 contexts per process |
| sqlserver | 17.0.5065.9 | `723804f84e2f526e56ec617c2a95fe9717269ba0d1040ba57970846fa00af83b` | 1 passed, exit 0 | default + deny; both exit 0, 2 contexts per process |

`.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/reconciliation.json` maps all five discovered IDs to their terminal passed event with no skip, extra, missing or duplicate in this scope. Native tests: PG raw function, SQL Server IIF, MySQL raw parameter, MariaDB session identity, ClickHouse ordinary typed CTE. `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/Policy.cs` invokes existing raw API on two direct contexts per process, either unconfigured default (live harmless SELECT allowed) or startup restricted (exact policy-specific refusal). Ten separate processes, twenty contexts, all exit 0 in final run. This does not independently execute every provider constructor/DI variation or all restricted mapped/BindEntity/cache cases on every server; use existing SQLite execution and independent static observations as applicable, and judge exact remaining proof. C6 other applicable C# examples remains a separate gap. No exploit reproduction.

Prior failures retained: Linux-selected ephemeral ports all `WSAEADDRINUSE`, exit 1; Windows-verified 15451–15455 created successfully. Initial PostgreSQL 19.0 worker readiness passed but native seed failed `0A000` (no vector extension), corrected with existing pgvector:pg17 fixture for the applicable non-PG19 test; SQL Server/MySQL/MariaDB initially timed out readiness budget (all Open attempts failed, no native run); ClickHouse initial selected native ID passed. Reusing the first Windows range failed mapping (exit 1); fresh Windows-verified 15551–15555 and enlarged finite readiness budget supported final successful runs. All raw failure evidence retained by run directory.

**Execution deviation / cleanup:** test/ready operations were serialized, but per-provider automatic cleanup matched names against the truncated table output and missed the owned rows; prior owned fixtures remained alive during subsequent providers, so the one-live-fixture bound was not met. Do not describe this as compliant or hide it. Corrective cleanup used only the ten exact full owned IDs returned by successful create receipts, under lock; all removals exit 0, including owned anonymous volumes. `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/cleanup-id.log` and `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/inventory-final.log` verify all 13 baseline external IDs preserved and no owned IDs remain (see reconciliation for the recorded baseline count). External resources were not touched. No further execution pending. CHECK independently decides whether the scoped results are admissible despite the lifecycle deviation; not a DO verdict.

Последний независимый CHECK (полный оригинал): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c.md", "sha256": "4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c"}

Актуальный маршрут: CHECK открыт, `not accepted`. C1–C5 `met`; C6 `unverified` — необходимо привязанное к кандидату наблюдение с перечислением охваченных применимых C#-примеров и результатом проверки на устаревшую настройку. Единственный сбор r1 исчерпан; второго сбора, серверного повтора, изменения продукта или перехода в ACT нет.

## CHECK — new already-existing external C6 evidence

Status `.pdca/status/issue-451-app-raw-policy-n2.md`: - cycle: `N=2` · revision: `r=1` · attempt: `n=1`, attempt 1/3; open/not accepted, C1–C5 met; C6 unverified pending independent admission and decision. Prior exact CHECK: {"path":".pdca/issue-451-app-raw-policy/rv1/report-4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c.md","sha256":"4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c"}. Exact original user receipt: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-3e77c30f234782d042d43138f942eb085f46f9c900e40c762e28137bf8cc1d27.md", "sha256": "3e77c30f234782d042d43138f942eb085f46f9c900e40c762e28137bf8cc1d27"}.

HEAD `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, tracked worktree clean, 9/9 frozen hashes matched `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/candidate-final-inputs.sha256`. The caller attributes builds to this commit. Both complete logs were copied and matched caller-provided hashes. Checkout source/provider paths in relevant logs corroborate source builds; logs do not themselves include a contemporaneous commit hash, binary hashes, shell exit receipts, or the full command/flags. The `-p:NextormExamplesUseSource=true` argument, default AOT package mode and absence of native publish are caller assertions; local core and provider build output for all three explicit AOT events is directly observed. No rerun or secondary r1 evidence gather; admit these already-existing results only if independently sufficient.

- `.pdca/issue-451-app-raw-policy/rv1/c6-public-example-build.log` SHA-256 `8534630a4424b4fe171d3f537d83f1931bc9a432b5d24723ece75235e9e27290`, exact original bytes from `/tmp/opencode/issue-451-public-example-build.log`.
- `.pdca/issue-451-app-raw-policy/rv1/c6-aot-example-source-build.log` SHA-256 `236f892dd72b77b03c1a7469728ccaaa50d426a9e1e5fbc626c57ae9676be212`, exact original bytes from `/tmp/opencode/issue-451-aot-example-source-build.log`.

| Tracked example project | Evidence | Observed build result | Observed provenance |
|---|---|---|---|
| `examples/nextorm.aotexamples.clickhouse.analytics/nextorm.aotexamples.clickhouse.analytics.csproj` | `c6-public-example-build.log:2` | success, 0 warnings/errors | no local core output |
| `examples/nextorm.aotexamples.mssql.adventureworks/nextorm.aotexamples.mssql.adventureworks.csproj` | `c6-public-example-build.log:12` | success, 0 warnings/errors | no local core output |
| `examples/nextorm.aotexamples.postgres.aviasales/nextorm.aotexamples.postgres.aviasales.csproj` | `c6-public-example-build.log:22` | success, 0 warnings/errors | no local core output |
| `examples/nextorm.examples.clickhouse.analytics/nextorm.examples.clickhouse.analytics.csproj` | `c6-public-example-build.log:32` | success, 0 warnings/errors | local core/provider output |
| `examples/nextorm.examples.mssql.adventureworks/nextorm.examples.mssql.adventureworks.csproj` | `c6-public-example-build.log:47` | success, 0 warnings/errors | local core/provider output |
| `examples/nextorm.examples.oc-report/nextorm.examples.oc-report.csproj` | `c6-public-example-build.log:62` | success, 0 warnings/errors | no local core output |
| `examples/nextorm.examples.postgres.aviasales/nextorm.examples.postgres.aviasales.csproj` | `c6-public-example-build.log:72` | success, 0 warnings/errors | local core/provider output |
| `examples/nextorm.aotexamples.clickhouse.analytics/nextorm.aotexamples.clickhouse.analytics.csproj` | `c6-aot-example-source-build.log:2` | success, 0 warnings/errors | local core/provider output |
| `examples/nextorm.aotexamples.mssql.adventureworks/nextorm.aotexamples.mssql.adventureworks.csproj` | `c6-aot-example-source-build.log:17` | success, 0 warnings/errors | local core/provider output |
| `examples/nextorm.aotexamples.postgres.aviasales/nextorm.aotexamples.postgres.aviasales.csproj` | `c6-aot-example-source-build.log:32` | success, 0 warnings/errors | local core/provider output |

The seven default-build project headers exactly match the committed tracked example-project listing; explicit source builds cover the three AOT projects. Read-only committed Markdown observation `.pdca/issue-451-app-raw-policy/rv1/c6-markdown-observation.log` found only `docs/guide/14-raw-sql.md:9` and `docs/ru/guide/14-raw-sql.md:9`, both `DataContext.ConfigureRawSqlPolicy(disallowRawSql: true);`; the two startup snippets compiled previously. Compilation covers project inputs as built; no separate unresolved-symbol census, native publish, runtime example or unused/excluded source claim. Independent reviewer decides whether this is sufficient for the existing C6 coverage gap. No server/SQLite/example runs in this dispatch; no ACT or commit.

Process defect `owned-fixture-lifecycle-overlap` remains keyed in status; the separate internal spec `docs/specs/design/issue-451-app-raw-policy-n2-process-defects.md` is pending explicitly authorized DO outside the frozen checked candidate. Not written in CHECK/ACT; evidence and cleanup references retained.

Финальный независимый CHECK (полный оригинал, accepted): {"path": ".pdca/issue-451-app-raw-policy/rv1/report-24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a.md", "sha256": "24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a"}

## ACT record

Record: completed; outcome: accepted. Независимый CHECK подтвердил C1–C6 на `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a.md", "sha256": "24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a"}.

Формальное закрытие N2 после записи ретроспективы. История прежней операционной остановки сохранена ниже и в журнале; она не заменяет финальный CHECK. Отдельная спецификация ключа `owned-fixture-lifecycle-overlap` (`docs/specs/design/issue-451-app-raw-policy-n2-process-defects.md`) не создана и остаётся для отдельного авторизованного DO вне принятого кандидата. Продукт, тесты и документация не менялись в ACT; без нового коммита, staging, push, merge и закрытия issue.

Историческая запись до финальной приёмки:

Операционное решение пользователя: «принимай и закрывай». Пользователь принял кандидат к поставке после сообщения, что независимый CHECK — `not accepted`, SQLite — 61/61, а серверная аутентификация и проверка C#-примеров не подтверждены. Дальнейшая работа по N2 не запланирована; не возобновлять Recovery/CHECK и не начинать новый цикл без нового указания. Более широкий GitHub issue #451 этим решением не закрыт.

Формальный ACT не завершён: независимый CHECK остался `not accepted`, обязательная ретроспектива не представлена. C3 `met`; C1/C2/C4/C5/C6 `unverified`. Поставку не считать формальной приёмкой PDCA. Сохраняются пробелы серверных доказательств (аутентифицированное подключение и проверка поведения на PostgreSQL, SQL Server, ClickHouse, MySQL и MariaDB; целевой экземпляр PostgreSQL не указан) и отдельный пробел C6 (C#-примеры: не проверено отсутствие неразрешённых ссылок на старый setter). Подробности и источники — §CHECK record и §CHECK Recovery. N2/r1/n1 (1/3) без изменений.

## Lessons learned

Полный оригинал завершённой независимой ретроспективы: {"path": ".pdca/issue-451-app-raw-policy/rv1/report-71037f75a14317242d0f5abc2603e4ef9eb03d8c3111f9de4b9e96fd083b06f9.md", "sha256": "71037f75a14317242d0f5abc2603e4ef9eb03d8c3111f9de4b9e96fd083b06f9"}

Историческое состояние до её получения:

`pending: retrospective not yet conducted` — отчёт `pdca-check` в режиме retrospective не представлен; формальный ACT остаётся открытым.

## Revision history

`none`

## Defect history

`sqlite-fixture-overload` | N2/r1/n1, DO | 1 | `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/sqlite-focused-1.log`, `build-5.log`, `sqlite-final-run.log` | не повторился на финальном снимке, CHECK ещё не проводился.

`owned-fixture-lifecycle-overlap` | N2/r1/n1 | 0 process fixes (cleanup verified, not prevention) | `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/cleanup-id.log`, `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/inventory-final.log`, {"path": ".pdca/issue-451-app-raw-policy/rv1/report-4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c.md", "sha256": "4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c"} | Отдельная внутренняя спецификация требуется по AGENTS §PDCA process defects: `docs/specs/design/issue-451-app-raw-policy-n2-process-defects.md` (запланированная ссылка; файл ещё не создан, только при следующем разрешённом DO). CHECK зафиксировал последовательные прогоны, но перекрытие 10 собственных фикстур после сопоставления усечённых имён. Позднее удалены по точным ID; все 13 исходных внешних ID сохранены. Функциональные выводы допустимы, соблюдение ресурсов/перф не доказано.

`owned-fixture-lifecycle-overlap` — [Отдельная внутренняя спецификация](../../docs/specs/design/issue-451-app-raw-policy-n2-process-defects.md#owned-fixture-lifecycle-overlap) добавлена после закрытия N2 отдельным разрешённым DO; профилактика описана, изменение launcher не выполнялось.

## Changed files

- `docs/guide/14-raw-sql.md`
- `docs/ru/guide/14-raw-sql.md`
- `src/nextorm.core/DI/DataContextBuilder.cs`
- `src/nextorm.core/DataContext/DataContext.cs`
- `src/nextorm.core/PublicAPI.Unshipped.txt`
- `tests/nextorm.sqlite.tests/Raw/AppRawPolicyTests.cs`
- `tests/nextorm.sqlite.tests/Raw/QueryPreparerRawPolicyTests.cs`
- `tests/nextorm.sqlite.tests/Raw/RawCommandTests.cs`
- `tests/nextorm.sqlite.tests/Support/RawPolicyProcess.cs`

## Git state

status path: `.pdca/status/issue-451-app-raw-policy-n2.md` — created this cycle · untracked (durable on disk, not committed). HEAD: `e6b9fc20c1600e23fa3244e85fb2a9436bbed543`; до записи изменённых отслеживаемых путей не было; четыре существующих untracked статуса не принадлежат N2.

Обновление при операционном закрытии: указанный выше HEAD — исходный baseline N2. Ведущая сессия зафиксировала ровно девять файлов кандидата коммитом `1e68e5b7` (`#451 Configure one raw SQL policy at application startup`); по её отчёту до коммита индекс был пуст, `diff --check` не выявил ошибок, совпали все 9/9 хешей из `.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/candidate-final-inputs.sha256`. Файл статуса обновлён на диске и остаётся untracked.

Финальный Git readback: HEAD `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, девять путей кандидата уже tracked в существующем коммите, staged delta пуст и нет tracked modifications; N2 status остаётся untracked, не staged.

## Progress log

2026-12-05T12:49:52Z | PLAN | revision 1 | attempt 0 | PLAN ready; записана поправка пути | .pdca/issue-451-app-raw-policy/rv1/report-58fa6acb85607d8e8db2710bdbffeaa9b96569a2a3eee8f5555c6bc93d131e67.md; .pdca/issue-451-app-raw-policy/rv1/report-a6a759a94c11f93d82ed7754b4ecad7d121cac0f1aafd7e5394d3e1b60a3656c.md
2026-12-05T12:52:03Z | DO | revision 1 | attempt 1 | DO started | §PLAN record r1
2026-12-05T13:22:04Z | DO | revision 1 | attempt 1 | Recovered after interrupted dispatch; final build reused, SQLite native 61/61, candidate ready for independent CHECK | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/sqlite-native-reconciliation.json
2026-12-05T13:24:59Z | CHECK | revision 1 | attempt 1 | not accepted; продуктовый дефект не установлен | {"path":".pdca/issue-451-app-raw-policy/rv1/report-7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d.md","sha256":"7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d"}
2026-12-05T13:24:59Z | DO | revision 1 | attempt 1 | CHECK → DO: один сбор доказательств C1/C2/C4/C5/C6 без правок кандидата | {"path":".pdca/issue-451-app-raw-policy/rv1/report-7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d.md","sha256":"7ccc0ae35c030513ecf1918f38d3a21ed4dc26529943527509783c7dfb25f22d"}
2026-12-05T13:32:16Z | DO | revision 1 | attempt 1 | Consolidated evidence ready for recheck; server execution evidence unavailable on verified route | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-1ad5308224166263b8856f16b64ce4c26a8ac05cd9e5959e43fedea652852480.md", "sha256": "1ad5308224166263b8856f16b64ce4c26a8ac05cd9e5959e43fedea652852480"}; {"path": ".pdca/issue-451-app-raw-policy/rv1/report-dc1d6a30a1f4c4116e3158edc80e52093e353b9edd7f8627b3eb44f2c9af4975.md", "sha256": "dc1d6a30a1f4c4116e3158edc80e52093e353b9edd7f8627b3eb44f2c9af4975"}
2026-12-05T13:34:37Z | CHECK | revision 1 | attempt 1 | not accepted; CHECK остаётся открыт в Recovery, ожидается разрешённый сигнал | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c.md", "sha256": "ef4f1342410d965a21c9729c475683e79f9b3e9e605e8f12fe7f813e21ca1f3c"}
2026-12-05T13:43:09Z | CHECK | revision 1 | attempt 1 | Recovery signal: wslc.exe inventory and worker TCP confirmed; private fixture overrides still missing, no live test launched | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-wslc-discovery.log; .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-worker-tcp.log; .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/recovery-fixture-inputs.log
2026-12-05T13:45:03Z | CHECK | revision 1 | attempt 1 | not accepted; Recovery уточнён: TCP доступен, нужны приватные настройки и выбор PostgreSQL | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-09974bf386c9920383334284725bf91777e557592667779d015e292fd158d3a8.md", "sha256": "09974bf386c9920383334284725bf91777e557592667779d015e292fd158d3a8"}
2026-12-05T13:49:55Z | CHECK | revision 1 | attempt 1 | Пользователь принял поставку и распорядился прекратить работу; CHECK not accepted, формальный ACT не завершён | §ACT record; §Git state; 1e68e5b7
2026-12-05T13:54:22Z | CHECK | revision 1 | attempt 1 | Операционная остановка отменена; отдельное наблюдение: EN/RU compile exit 0, штатные настройки fixture отсутствуют | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/post-stop-docs/; .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/post-stop-fixtures.log
2026-12-05T13:56:28Z | CHECK | revision 1 | attempt 1 | Записаны два точных источника; запрошено решение CHECK о допустимости уже имеющегося наблюдения, без нового сбора | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-299ebd7144b4ccd1b128b404a7e06ca56dab6e1da30a731333dda99eaa074d89.md", "sha256": "299ebd7144b4ccd1b128b404a7e06ca56dab6e1da30a731333dda99eaa074d89"}; {"path": ".pdca/issue-451-app-raw-policy/rv1/report-a6b939462ba611131a2e4334088f2039e1124bc0849bad0e7e9e90cc6844fb17.md", "sha256": "a6b939462ba611131a2e4334088f2039e1124bc0849bad0e7e9e90cc6844fb17"}
2026-12-05T13:58:23Z | CHECK | revision 1 | attempt 1 | not accepted; готовые компиляции EN/RU учтены без повторного сбора; Recovery открыт, ожидается сигнал | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6.md", "sha256": "9b8c568d83c7a3d725ec647675f7a2bf1a1d6f776e24608660d03a8906d2c1c6"}
2026-12-05T14:06:51Z | CHECK | revision 1 | attempt 1 | Passwordless readiness correction investigated; no version query passed, same candidate for independent CHECK | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/passwordless-readiness/
2026-12-05T14:08:43Z | CHECK | revision 1 | attempt 1 | not accepted; проверенные маршруты не подтвердили готовность, Recovery ждёт рабочий маршрут и экземпляр/версию; сборка интеграции отдельно не совпадает | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53.md", "sha256": "a521d842285814512e2412f0b40955460051f4295cab04fe0d83772652e4be53"}
2026-12-05T14:17:54Z | CHECK | revision 1 | attempt 1 | PG 17.12 fixture-local exit 0; worker route unverified, rebuilt core DLLs match, same candidate | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/fixture-route-recovery/
2026-12-05T14:20:06Z | CHECK | revision 1 | attempt 1 | not accepted; локальный ответ PG и совпавшая сборка учтены; Recovery ждёт рабочий маршрут из среды runner | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544.md", "sha256": "e8b693b2a162d20233b22ecf3e853156918cd0dfa204420f9737b03c614c5544"}
2026-12-05T14:22:45Z | CHECK | revision 1 | attempt 1 | Сохранён переданный полный SQLite log: 2393 passed, 0 failed, 1 opt-in skip; серверный маршрут без изменений | .pdca/issue-451-app-raw-policy/rv1/n2-user-full-sqlite.out
2026-12-05T14:25:27Z | CHECK | revision 1 | attempt 1 | Notice: дублирующая отправка прежней квитанции; новый CHECK не запускался, Recovery без изменений | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-edcbe5d127815340adb2c0e231faa51b5037eacbeac9472b3b65bb2fb335b36d.md", "sha256": "edcbe5d127815340adb2c0e231faa51b5037eacbeac9472b3b65bb2fb335b36d"}
2026-12-05T14:39:31Z | CHECK | revision 1 | attempt 1 | Записаны внешние запуски с отказом настройки: четыре исходных лога, PostgreSQL только по сообщению | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-1e060668af7ee139c034bc5b6dde5628f44ba3336e61f4f4b99d7014b8601752.md", "sha256": "1e060668af7ee139c034bc5b6dde5628f44ba3336e61f4f4b99d7014b8601752"}; .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/user-server-launches/
2026-12-05T14:41:43Z | CHECK | revision 1 | attempt 1 | not accepted; серверные записи подтверждают отказ подготовки, Recovery без повторов | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe.md", "sha256": "14cae082a8043f83d3b99d1ef0a4bffddc8e3b31c82c60ef8b490d92256d58fe"}
2026-12-05T14:56:18Z | CHECK | revision 1 | attempt 1 | Новые собственные фикстуры: 5/5 native, 10/10 policy processes; cleanup по точным ID подтверждён после lifecycle deviation | .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/reconciliation.json; .pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/cleanup-id.log
2026-12-05T14:58:51Z | CHECK | revision 1 | attempt 1 | not accepted; серверный блокер снят, C6 открыт; process defect owned-fixture-lifecycle-overlap | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c.md", "sha256": "4ab4b3654298e1c74ac7e4d6e7ee4523e8fbe1e099d77de01154e9ed0f7c5b5c"}
2026-12-05T15:03:39Z | CHECK | revision 1 | attempt 1 | Сохранены новые готовые пользовательские логи C6: 7 обычных сборок, 3 AOT от исходников, без повторного запуска; независимое решение ожидается | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-3e77c30f234782d042d43138f942eb085f46f9c900e40c762e28137bf8cc1d27.md", "sha256": "3e77c30f234782d042d43138f942eb085f46f9c900e40c762e28137bf8cc1d27"}; .pdca/issue-451-app-raw-policy/rv1/c6-public-example-build.log; .pdca/issue-451-app-raw-policy/rv1/c6-aot-example-source-build.log
2026-12-05T15:06:11Z | CHECK | revision 1 | attempt 1 | accepted C1–C6 на 1e68e5b7 | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a.md", "sha256": "24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a"}
2026-12-05T15:06:11Z | ACT | revision 1 | attempt 1 | CHECK → ACT; ретроспектива ожидается, формального закрытия нет | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a.md", "sha256": "24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a"}
2026-12-05T15:08:35Z | ACT | revision 1 | attempt 1 | ACT closed: accepted C1–C6, ретроспектива записана, прежний коммит сохранён | {"path": ".pdca/issue-451-app-raw-policy/rv1/report-71037f75a14317242d0f5abc2603e4ef9eb03d8c3111f9de4b9e96fd083b06f9.md", "sha256": "71037f75a14317242d0f5abc2603e4ef9eb03d8c3111f9de4b9e96fd083b06f9"}
2026-12-05T15:10:26Z | ACT | revision 1 | attempt 1 | Постзакрытийная метка: отдельный DO записал спецификацию; N2 не переоткрывался | docs/specs/design/issue-451-app-raw-policy-n2-process-defects.md#owned-fixture-lifecycle-overlap
