# Cycle status: issue-310 / cycle 2

## Current state

- task: `issue-310` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=3`
- scope: `#310 целиком` · status path: `.pdca/status/issue-310-2.md`
- goal: работающий read-only .NET-провайдер Valkey с тестами и документацией EN/RU
- phase: `ACT` · record: `completed` · outcome: `accepted` (весь #310, 19/19 по независимому CHECK)
- source: `https://github.com/AlexeyShirshov/nextorm/issues/310` · context refs: `.pdca/status/issue-310-1.md`, `.pdca/status/collection-issues-50-51-310.md#original-task`
- criteria: `310-S01–310-S11, 310-I01–310-I05, 310-D01–310-D03` — точный текст в §PLAN record `r1` (первый отчёт).
- evidence_root: `.pdca/issue-310-continuation/rv1/` · Mechanics: manual

## Original task

Точный исходный запрос: `.pdca/status/issue-310-1.md#original-task`; дословные инструкции продолжения — первый оригинал §PLAN record r1, строки 11–13.

## PLAN record

### r1

Entry PLAN (`msg_23ad8ed62001huWoapyUbynch3`): `{"path": ".pdca/issue-310-continuation/rv1/report-a351caa0043f073c4916f29621e7d27726110f88b695e6a6e4b92c50265278ae.md", "sha256": "a351caa0043f073c4916f29621e7d27726110f88b695e6a6e4b92c50265278ae"}`

Compatibility appendix (`msg_23adf37a7001ZTUQrajpvvZmFg`): `{"path": ".pdca/issue-310-continuation/rv1/report-2b4f4d7b7006d28c653fc7ebf187677d900a014026f186c38bc2ce347bfa6328.md", "sha256": "2b4f4d7b7006d28c653fc7ebf187677d900a014026f186c38bc2ce347bfa6328"}`

Источник обоих отчётов: `ses_dc52a2dbdffeJZUi3FdoBAz2DX`. Режим `backward-compatible`, разрешения менять защищённые ожидания нет. Базис тестов `3d5d42bd6bfad9a9baeacc4c5ef69991a4f11584`. Полные полномочия и ограничения: entry PLAN, строки 62–68; только `127.0.0.1:16380` после preflight; прежний разовый допуск исчерпан. Без Podman, новых коммитов, изменений статуса GitHub, push/merge, правок 1.1.3, постороннего staging и offensive validation.

## Approval record

`not applicable: autonomous mode`

## DO result

Полные оригиналы передачи кандидатов: DO n1 candidate: `{"path": ".pdca/issue-310-continuation/rv1/report-6e37d3e4adeeb98787fdfc8727e96f032cc6a1a11be3d6cc1e3c1a8fdb1bce1a.md", "sha256": "6e37d3e4adeeb98787fdfc8727e96f032cc6a1a11be3d6cc1e3c1a8fdb1bce1a"}`; DO n2 candidate: `{"path": ".pdca/issue-310-continuation/rv1/report-05755ca42aacf5744f8900231a1a02a88af2e5e0f27ee64e2ad60bf4b8864a45.md", "sha256": "05755ca42aacf5744f8900231a1a02a88af2e5e0f27ee64e2ad60bf4b8864a45"}`; DO n3 candidate: `{"path": ".pdca/issue-310-continuation/rv1/report-89ac256e09daa036588ce2600fc970b542bc6de6116bdf2fc37da54d9357d471.md", "sha256": "89ac256e09daa036588ce2600fc970b542bc6de6116bdf2fc37da54d9357d471"}`.

N2/r1/n3: поставлены шесть именованных тестов отказа delete/bulk/batch с нулём вызовов транспорта; продукт не изменён. `.pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/reconciliation.json` 6/6 exit 0; frozen `.pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/candidate.sha256`; семантика `.pdca/issue-310-continuation/rv1/n3-write-boundary-observation.md`. CHECK handoff brief `.pdca/issue-310-continuation/rv1/n3-check-brief.md`.

N2/r1/n3: после обязательной консультации возобновлён DO только для недостающих тестов delete/bulk/batch. Оригинал консультации `{"path": ".pdca/issue-310-continuation/rv1/report-19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9.md", "sha256": "19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9"}`. Лимит n4 не открывается, прежние записи сохраняются.

N2/r1/n2: реализация завершена, независимый CHECK ожидается. S04 red→green, S08/S10/I02 поставленные тесты, дополнительные S03/S06/S07/S09. Кандидат `.pdca/issue-310-continuation/rv1/attempts/n2-final/candidate.sha256`, review `.pdca/issue-310-continuation/rv1/n2-scoped-review.md`, полный учёт результатов и пробелов `.pdca/issue-310-continuation/rv1/n2-check-brief.md`.

Единый добор: `.pdca/issue-310-continuation/rv1/check-regather-observation.md`. Исходный кандидат и счётчики без изменений. S04: наблюдён конкретный отказ подготовки сортировки; исправление в режиме frozen не применялось. D02: 130/130, 2 окна, 0 missing/extra; исходный process exit 1 сохранён, offline exit 0 на тех же данных.

Реализованный кандидат передаётся независимому CHECK отдельно от пробелов доказательств. HEAD `b7705aa90a816031b69de7408d429bd1441677fe` + 4 файла `.pdca/issue-310-continuation/rv1/attempts/n1-aggregate-fix/candidate.sha256`. Агрегатный decoder исправлен по подтверждённому различию RESP2/GLIDE; FT.SEARCH не менялся. Доказательства: `.pdca/issue-310-continuation/rv1/attempts/n1-aggregate-fix`, review `.pdca/issue-310-continuation/rv1/aggregate-decoder-review.md`, критерии и пробелы `.pdca/issue-310-continuation/rv1/candidate-brief.md`.

Возобновлено в прежнем n1 по ACT §Closing order: новая документальная улика и разрешённое ограниченное сопоставление RESP2 и GLIDE. Полный scout: `.pdca/issue-310-continuation/rv1/report-8de2f6f8428a5f3e747bd88e289a5e3f21c9753be29c314ae0ba276f10ddb797.md` (SHA-256 `8de2f6f8428a5f3e747bd88e289a5e3f21c9753be29c314ae0ba276f10ddb797`).

Полный оригинал итогового DO: `{"path": ".pdca/issue-310-continuation/rv1/report-04f6dc36ee64a87aea94ccbed5959126b440ba4dd9981839cd61af8c78c4ebf7.md", "sha256": "04f6dc36ee64a87aea94ccbed5959126b440ba4dd9981839cd61af8c78c4ebf7"}`.

Добавлены проверки отказов до транспорта, KNN Count/grouping и decimal equality + COUNT/SUM (HASH/JSON). Бизнес-код не изменён. Кандидат в работе: `.pdca/issue-310-continuation/rv1/attempts/n1-candidate.sha256`; совместимость `.pdca/issue-310-continuation/rv1/compatibility.log`. Unit: exit 0, 31/31; live: exit 1, 7/9, две ошибки FT.AGGREGATE, нативные ID сведены. Продолжение приостановлено перед исправлением декодера; полный пакет фактов: `.pdca/issue-310-continuation/rv1/aggregate-layout-consultation.md`.

Дальнейшая диагностика: `.pdca/issue-310-continuation/rv1/aggregate-structural-result.md`. Причина отказа локализована до типа заголовка; безопасное правило декодирования не установлено, продукт восстановлен, исправлений 0. DO не может завершить поставку в рамках разрешённого узкого наблюдения; передача DO → ACT.

## CHECK record

Финальный CHECK N2/r1/n3 — `accepted`, 19/19 met, полный исходный отчёт с матрицей и рисками `{"path": ".pdca/issue-310-continuation/rv1/report-a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d.md", "sha256": "a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d"}`. Маршрут CHECK → ACT.

Текущий CHECK N2/r1/n2: полный оригинал (все 19 строк и findings) `{"path": ".pdca/issue-310-continuation/rv1/report-99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8.md", "sha256": "99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8"}`. `not accepted`: 17 met, S09 unverified, I02 unmet. S04 red→green подтверждено, прежние S08/S10 test-delivery findings опровергнуты для текущего кандидата. Для delete/bulk/batch подтверждено отсутствие поставленных проверок самостоятельных путей отказа до транспорта; выполнение записи не установлено. Независимые защитные выводы применимы: две Medium (после материализации, отмена не доказывает остановку серверной команды) и одна Low (общая гидратация SEARCH/JSON), без смягчения/исключения. Маршрут источника CHECK → DO для дополнения тестовой поставки; DO не начат: сначала обязательная консультация по повтору I02; повторный добор не разрешён.

Повторный CHECK N2/r1/n1 (полный оригинал): `{"path":".pdca/issue-310-continuation/rv1/report-47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e.md","sha256":"47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e"}`. `not accepted`; CHECK → DO для содержательного исправления; единственный добор n1 исчерпан.

CHECK N2/r1/n1: полный оригинал `{"path":".pdca/issue-310-continuation/rv1/report-5fca69befb59a6fa309e3f2d7a2c5fcc62a29d3975d916d6a6eb74f599a5f364.md","sha256":"5fca69befb59a6fa309e3f2d7a2c5fcc62a29d3975d916d6a6eb74f599a5f364"}`. Исходный вывод: `not accepted`, CHECK → DO, единый добор (пункты 1–3), неизменный кандидат.

Независимая защитная проверка (без вердикта): начальный источник `{"path": ".pdca/issue-310-continuation/rv1/report-0f30308f355e077d42dd1f622d494c7e2888fb68bc4450eb15231a515bc28250.md", "sha256": "0f30308f355e077d42dd1f622d494c7e2888fb68bc4450eb15231a515bc28250"}` и итоговое уточнение `{"path": ".pdca/issue-310-continuation/rv1/report-592d34c0794ed19ef4697e3f0208127b44e14b0f43c23b5c36ac7aba8ad2b46b.md", "sha256": "592d34c0794ed19ef4697e3f0208127b44e14b0f43c23b5c36ac7aba8ad2b46b"}`. Уточнение имеет приоритет для времени удержания semaphore, границ aggregate-декодирования и области JSON hydration.

## ACT record

`completed: accepted, CHECK → ACT → EXIT`; оригинал `{"path": ".pdca/issue-310-continuation/rv1/report-a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d.md", "sha256": "a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d"}`. Замороженный принятый кандидат — HEAD `b7705aa90a816031b69de7408d429bd1441677fe` + десять файлов `.pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/candidate.sha256` (10/10 SHA-256 совпадают). Ledger в §Changed files и §Git state, без изменений кандидата. Оставшиеся риски без доказанного смягчения: Medium — лимиты после материализации в GLIDE; Medium — клиентская отмена не доказывает прекращение серверной работы, слот удерживается до завершения команды; Low — постраничная гидратация SEARCH/JSON не ограничивает общий объём работы. Эти риски не заменяют и не расширяют verdict CHECK. За рамками: интеграция коллекции, commit/push/merge и GitHub status. Оригинал ретроспективы подтверждён и сохранён в §Lessons learned.

Историческая, не завершённая запись ACT (`incomplete`, DO → ACT); закрытие отозвано в пользу прежнего DO; исходный результат DO: `{"path": ".pdca/issue-310-continuation/rv1/report-04f6dc36ee64a87aea94ccbed5959126b440ba4dd9981839cd61af8c78c4ebf7.md", "sha256": "04f6dc36ee64a87aea94ccbed5959126b440ba4dd9981839cd61af8c78c4ebf7"}`. Установлено наблюдение: массив из одного элемента, словарь в позиции ожидаемого целочисленного заголовка FT.AGGREGATE. Корневая причина и повторение прежнего FT.SEARCH дефекта не установлены; изменения guard не внесены. Нет доказанного контракта, является ли этот словарь строкой или оболочкой и как GLIDE представляет число результатов и границы окна. Затронуты I03/I05/S06/D01; также остаются пробелы, указанные в §PLAN record. 31/31 unit, 7/9 live до диагностики; отдельный ожидаемый отрицательный диагностический запуск не является доказательством исправления. Полный пакет `.pdca/issue-310-continuation/rv1/aggregate-structural-result.md`. Без изменения продукта или истории; закрытие ожидает оригинал ретроспективы.

Ретроспектива и закрытие приостановлены новой инструкцией; прежний подготовленный пакет `.pdca/issue-310-continuation/rv1/check-3dfcd5f0f3a528e0dc1f5a681fd38035048073b7b916e7ef6e63176248aca27e.md` (SHA-256 `3dfcd5f0f3a528e0dc1f5a681fd38035048073b7b916e7ef6e63176248aca27e`) сохранён, не отправлять. Статус пакета у вызывающей стороны не проверялся. Дословная инструкция вызывающей стороны:

> URGENT fresh user instruction: Do not finalize incomplete merely because this diagnostic did not establish dictionary/counter semantics. ACT still open; user requested continuation. User asks targeted materially different read-only diagnosis and if facts permit resume same n1 DO under ACT product-work-found-during-closure, no new attempt/scope, no weakened tests. Pause ACT finalization and retrospective dispatch/packaging; record the user instruction and current ACT/open status according to contract, return exact status counters/handle and any procedural blocker. I am dispatching pdca-scout for official Valkey FT.AGGREGATE docs, current server implementation and existing evidence; once facts are returned you may receive them plus a bounded fixture-backed raw protocol vs GLIDE observation request. No Podman or offensive validation, endpoint existing authorization/preflight and permissions unchanged. Do not decide based merely on inability of prior bounded diagnostic.

Ожидается evidence pack scout и, при необходимости, явная ограниченная передача для наблюдения; продуктовый DO не возобновлён. В ACT не запускать диагностику и не менять продукт; водитель маршрутизирует факты и решение о возобновлении DO.

## Lessons learned

Полный оригинал `pdca-check` (`retrospective`): `{"path": ".pdca/issue-310-continuation/rv1/report-b34567fc3819b9934e045e78cb35234d8e2c99cd1b48650c9f6de163d6481039.md", "sha256": "b34567fc3819b9934e045e78cb35234d8e2c99cd1b48650c9f6de163d6481039"}`. Ретроспектива завершена. Новые продуктовые или процессные правки в ACT не назначены.

## Revision history

`none`

## Defect history

Полная неизменённая история N=1 (включая evidence, дополнения и результаты эскалации): `.pdca/status/issue-310-1.md#defect-history`; итоговый перечень 10 stable keys — entry PLAN, строки 70–85. Терминальный CHECK N=1: `.pdca/issue-310/rv1/report-56ee4cc880dd6cd8d406ac4d4c8671177e340a9bc2fefb30159f95e94e8eec57.md`. I02/I03 — отсутствующие тесты, не подтверждённые ошибки продукта. Открыты три resource findings: предел ответа после материализации GLIDE (Medium), отмена ожидания без подтверждения остановки серверной работы (Medium), локальный бюджет страницы без общей границы работы гидратации (Low). Митигация не доказана.

`310-aggregate-response-layout` (предварительный ключ) | N2/r1/n1 | 0 | `.pdca/issue-310-continuation/rv1/attempts/n1-live-run/reconciliation.json`, `.pdca/issue-310-continuation/rv1/aggregate-layout-consultation.md` | FT.AGGREGATE отказ в 2 вариантах; общая причина с исправленным FT.SEARCH layout не установлена; консультация получена, ключ остаётся предварительным. Оригинал: `{"path":".pdca/issue-310-continuation/rv1/report-e897b325de48b401e7ccf7b884ad6293b493330d74da1f9c52af99f777252f12.md","sha256":"e897b325de48b401e7ccf7b884ad6293b493330d74da1f9c52af99f777252f12"}`.

Дополнение `310-aggregate-response-layout` | N2/r1/n1 | 0 | `.pdca/issue-310-continuation/rv1/aggregate-structural-result.md` | отличие от наблюдавшегося FT.SEARCH установлено, общий корень и безопасный контракт декодирования не подтверждены.

Дополнение `310-aggregate-response-layout` | N2/r1/n1 | 1 | `.pdca/issue-310-continuation/rv1/attempts/n1-aggregate-wire-corrected/run.log`, `.pdca/issue-310-continuation/rv1/attempts/n1-aggregate-fix/nextorm.valkey.integration.tests/reconciliation.json` | механизм подтверждён: GLIDE снимает заголовок FT.AGGREGATE и возвращает массив карт, в отличие от FT.SEARCH; оба прежних красных кейса зелёные, независимый CHECK ожидается.

`310-S04-sorted-projection-preparation` | N2/r1/n1, вход n2 | 0 | `.pdca/issue-310-continuation/rv1/report-47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e.md` | первичный конкретный отказ, не FT.AGGREGATE decoder recurrence.

`310-S08-vector-read-coverage`, `310-S10-capability-negative-coverage` | N2/r1/n1, вход n2 | 0 | `.pdca/issue-310-continuation/rv1/report-47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e.md` | конкретные отсутствующие тесты; I02 прежние отказы join/subquery/raw/insert стоят отдельно и уже поставлены.

Дополнение `310-S04-sorted-projection-preparation` | N2/r1/n2 | 1 | `.pdca/issue-310-continuation/rv1/attempts/n2-red/reconciliation.json`, `.pdca/issue-310-continuation/rv1/attempts/n2-green/nextorm.valkey.integration.tests/reconciliation.json` | тот же ID red→green; независимый CHECK ожидается.

Дополнение `310-S08-vector-read-coverage`, `310-S10-capability-negative-coverage` | N2/r1/n2 | по 1 добавлению тестовой поставки | `.pdca/issue-310-continuation/rv1/attempts/n2-green/` | исполнены; нового убеждения о старых I02 отказах нет.

Дополнение `310-I02` (границы отказа до транспорта) | N1/r1/n3: 0, прежняя консультация и STOP; N2/r1/n1: 1 применённое исправление исходного набора join/subquery/raw/insert; N2/r1/n2: добавлены смежные проверки update/merge, отдельно от закрытых S08/S10 | `{"path": ".pdca/issue-310-continuation/rv1/report-99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8.md", "sha256": "99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8"}`; полная прежняя история по ссылке выше | повтор семьи test-delivery omission подтверждён для самостоятельных delete/bulk/batch после исходного исправления; исправлений по этим трём путям 0, консультация обязательна и ожидается, следующий DO не начат.

Дополнение `310-S04-sorted-projection-preparation` | N2/r1/n2 | 1 | `{"path": ".pdca/issue-310-continuation/rv1/report-99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8.md", "sha256": "99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8"}` | independent CHECK подтвердил исправление, recurrence нет.

Дополнение `310-S08-vector-read-coverage`, `310-S10-capability-negative-coverage` | N2/r1/n2 | по 1 добавлению тестовой поставки | `{"path": ".pdca/issue-310-continuation/rv1/report-99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8.md", "sha256": "99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8"}` | independent CHECK опроверг отсутствие тестов на текущем кандидате, recurrence нет.

Дополнение `310-I02` | N2/r1/n2 → n3 | 0 исправлений оставшихся путей при входе | `{"path": ".pdca/issue-310-continuation/rv1/report-19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9.md", "sha256": "19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9"}` | обязательная консультация получена, допуск только к следующему исправлению; recurrence history сохранена.

Дополнение `310-I02` | N2/r1/n3 | 1 исправление оставшихся delete/bulk/batch после консультации | `.pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/reconciliation.json`, `.pdca/issue-310-continuation/rv1/n3-write-boundary-observation.md` | исполнено 6/6; независимый CHECK ожидается, правило повтора сохраняется.

Дополнение `310-I02` / S09 | N2/r1/n3 | счётчик исправлений неизменён | `{"path": ".pdca/issue-310-continuation/rv1/report-a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d.md", "sha256": "a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d"}` | independent CHECK опроверг остаточную неполноту на принятом кандидате; дальнейшее исправление не назначено.

## Changed files

- `tests/nextorm.valkey.tests/ValkeyWriteBoundaryTests.cs` — n3 test-only; все девять файлов n2 сохранены.
- `src/nextorm.valkey/Execution/AggregateProjection.cs`, `src/nextorm.valkey/Execution/ValkeyDataContext.Plan.cs` — распознавание boxed ключа сортировки.
- `src/nextorm.valkey/Protocol/GlideSchema.cs` — тестовый internal доступ к текущей проверке capabilities.
- `tests/nextorm.valkey.tests/GlideSchemaCapabilityTests.cs`, `tests/nextorm.valkey.tests/ValkeyMappingTests.cs` — unit для capabilities и mapping.
- `src/nextorm.valkey/Protocol/GlideAggregate.cs` — decoding maps после GLIDE, ограничение окна и исходный бюджет полей сохранены.
- `tests/nextorm.valkey.tests/GlideAggregateTests.cs` — проверки отсутствия потери первой строки, пустого окна и отказов layout/limit.
- `tests/nextorm.valkey.tests/ValkeyQueryTests.cs` — 5 новых проверок отказов до транспорта.
- `tests/nextorm.valkey.integration.tests/Live/LiveSearchTests.cs` — два варианта теста decimal и агрегатов, отдельная настройка fixture.
- `.pdca/status/issue-310-2.md`, `.pdca/issue-310-continuation/rv1/` — статус, источники и доказательства текущего цикла.

## Git state

status path: `.pdca/status/issue-310-2.md` — created this cycle · untracked (durable on disk, not committed). Исходный HEAD `b7705aa90a816031b69de7408d429bd1441677fe`, ветка `collection/issues-50-51-310/batch`; базис совместимости `3d5d42bd6bfad9a9baeacc4c5ef69991a4f11584`. Посторонние незакоммиченные файлы не присвоены. Десять продуктово-тестовых файлов не staged: шесть изменённых и четыре новых тестовых файла untracked; коммит не разрешён.

Финальная сверка только принадлежащих циклу путей, HEAD `b7705aa90a816031b69de7408d429bd1441677fe`: шесть tracked modified unstaged; четыре untracked теста и untracked status; staging и коммиты отсутствуют для этих путей. Снимок 10/10 совпал с `.pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/candidate.sha256`.

- `src/nextorm.valkey/Execution/AggregateProjection.cs` — tracked, modified unstaged
- `src/nextorm.valkey/Execution/ValkeyDataContext.Plan.cs` — tracked, modified unstaged
- `src/nextorm.valkey/Protocol/GlideAggregate.cs` — tracked, modified unstaged
- `src/nextorm.valkey/Protocol/GlideSchema.cs` — tracked, modified unstaged
- `tests/nextorm.valkey.integration.tests/Live/LiveSearchTests.cs` — tracked, modified unstaged
- `tests/nextorm.valkey.tests/ValkeyQueryTests.cs` — tracked, modified unstaged
- `.pdca/status/issue-310-2.md` — untracked
- `tests/nextorm.valkey.tests/GlideAggregateTests.cs` — untracked
- `tests/nextorm.valkey.tests/GlideSchemaCapabilityTests.cs` — untracked
- `tests/nextorm.valkey.tests/ValkeyMappingTests.cs` — untracked
- `tests/nextorm.valkey.tests/ValkeyWriteBoundaryTests.cs` — untracked

## Progress log

2026-12-03T07:49:14Z | PLAN | revision 1 | attempt 0 | PLAN ready, оба оригинала закреплены | §PLAN record r1
2026-12-03T07:49:32Z | DO | revision 1 | attempt 1 | DO started | §PLAN record r1
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Unit: initial build exit 1, CS0411; corrected new test only | .pdca/issue-310-continuation/rv1/attempts/n1-unit-build/full.log
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Final builds exit 0, 0 warnings/errors | .pdca/issue-310-continuation/rv1/attempts/n1-unit-build-final/full.log; .pdca/issue-310-continuation/rv1/attempts/n1-live-build-final/full.log
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Unit 31/31 exit 0 | .pdca/issue-310-continuation/rv1/attempts/n1-unit-run/reconciliation.json
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Live preflight exit 0; discovery 9 | .pdca/issue-310-continuation/rv1/attempts/n1-live-preflight/full.log; .pdca/issue-310-continuation/rv1/attempts/n1-live-discovery/roster.json
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Live exit 1, 7/9; 310-aggregate-response-layout, 0 fixes | .pdca/issue-310-continuation/rv1/attempts/n1-live-run/reconciliation.json
2026-12-03T07:58:02Z | DO | revision 1 | attempt 1 | Paused for expert routing, no further fix | .pdca/issue-310-continuation/rv1/aggregate-layout-consultation.md
2026-12-03T08:01:47Z | DO | revision 1 | attempt 1 | Консультация получена, без новой попытки | .pdca/issue-310-continuation/rv1/report-e897b325de48b401e7ccf7b884ad6293b493330d74da1f9c52af99f777252f12.md
2026-12-03T08:03:49Z | DO | revision 1 | attempt 1 | Диагностика: build/preflight/discovery exit 0; ожидаемый отказ 1/1 exit 1, исправлений 0; DO → ACT | .pdca/issue-310-continuation/rv1/aggregate-structural-result.md
2026-12-03T08:05:07Z | ACT | revision 1 | attempt 1 | DO → ACT incomplete; ретроспектива ожидается | §ACT record
2026-12-03T08:05:25Z | ACT | revision 1 | attempt 1 | Notice: закрытие и ретроспектива приостановлены по новой инструкции; ожидаются факты scout | §ACT record
2026-12-03T08:10:28Z | DO | revision 1 | attempt 1 | Возобновлён прежний DO по новым фактам и инструкции; без новой попытки | .pdca/issue-310-continuation/rv1/report-8de2f6f8428a5f3e747bd88e289a5e3f21c9753be29c314ae0ba276f10ddb797.md
2026-12-03T08:14:29Z | DO | revision 1 | attempt 1 | Парное наблюдение: parser failure exit 1, затем исправленный probe exit 0, 1 ID/4 окна | .pdca/issue-310-continuation/rv1/attempts/n1-aggregate-wire; .pdca/issue-310-continuation/rv1/attempts/n1-aggregate-wire-corrected
2026-12-03T08:14:29Z | DO | revision 1 | attempt 1 | Исправление 310-aggregate-response-layout №1; unit 33/33 и live 9/9, net10/11 exit 0 | .pdca/issue-310-continuation/rv1/attempts/n1-aggregate-fix
2026-12-03T08:14:29Z | DO | revision 1 | attempt 1 | Реализованный кандидат готов к независимому CHECK; gaps перечислены | .pdca/issue-310-continuation/rv1/candidate-brief.md
2026-12-03T08:17:33Z | CHECK | revision 1 | attempt 1 | Получен независимый CHECK; CHECK → DO (один добор, без новой попытки) | .pdca/issue-310-continuation/rv1/report-5fca69befb59a6fa309e3f2d7a2c5fcc62a29d3975d916d6a6eb74f599a5f364.md
2026-12-03T08:25:45Z | DO | revision 1 | attempt 1 | Единый добор: сохранены наблюдения, неизменный кандидат; защитные источники закреплены | .pdca/issue-310-continuation/rv1/check-regather-observation.md
2026-12-03T08:28:37Z | CHECK | revision 1 | attempt 1 | Получен второй независимый отчёт; CHECK → DO исправление | .pdca/issue-310-continuation/rv1/report-47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e.md
2026-12-03T08:28:37Z | DO | revision 1 | attempt 2 | DO started: S04 regression first; S08/S10/I02 test delivery | .pdca/issue-310-continuation/rv1/report-47483f478add71d7b036e0c2b923da881e728cce3bf4e429af2443d9ecb5673e.md
2026-12-03T08:40:51Z | DO | revision 1 | attempt 2 | S04 red: exit 1, 1/1 ожидаемый отказ | .pdca/issue-310-continuation/rv1/attempts/n2-red/reconciliation.json
2026-12-03T08:40:51Z | DO | revision 1 | attempt 2 | S04 fix #1; unit 39/39, live 12/12 exit 0 | .pdca/issue-310-continuation/rv1/attempts/n2-green/
2026-12-03T08:40:51Z | DO | revision 1 | attempt 2 | S07/S09 и S06 targeted: четыре отдельных запуска по 1/1 exit 0 | .pdca/issue-310-continuation/rv1/attempts/n2-terminal-write/; .pdca/issue-310-continuation/rv1/attempts/n2-aggregate-provenance/
2026-12-03T08:40:51Z | DO | revision 1 | attempt 2 | Реализованный кандидат n2 готов к CHECK, net10 exit 0 | .pdca/issue-310-continuation/rv1/n2-check-brief.md
2026-12-03T08:44:33Z | CHECK | revision 1 | attempt 2 | CHECK not accepted: 17 met, S09 unverified, I02 unmet | .pdca/issue-310-continuation/rv1/report-99ec9491d8053016e527a00728b8a335f3773354de7a9291ceb94e5b4d2554f8.md
2026-12-03T08:44:33Z | CHECK | revision 1 | attempt 2 | Повтор 310-I02 после исправления; пауза перед следующим DO, ожидается обязательная консультация | §Defect history
2026-12-03T09:00:42Z | CHECK | revision 1 | attempt 2 | Получена обязательная консультация 310-I02; CHECK → DO | .pdca/issue-310-continuation/rv1/report-19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9.md
2026-12-03T09:00:42Z | DO | revision 1 | attempt 3 | DO started: delete/bulk/batch negative test delivery only | .pdca/issue-310-continuation/rv1/report-19b68baeb9eb382ab802cb864587b65743909666f8a3e3a30c2b69f7bd32dff9.md
2026-12-03T09:08:41Z | DO | revision 1 | attempt 3 | Сборка не стартовала: MemAvailable 2310328 kB | .pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/build.log
2026-12-03T09:08:41Z | DO | revision 1 | attempt 3 | Сборка exit 0; 6/6 native отказов до транспорта exit 0 | .pdca/issue-310-continuation/rv1/attempts/n3-write-build/build.log; .pdca/issue-310-continuation/rv1/attempts/n3-write-boundaries/reconciliation.json
2026-12-03T09:08:41Z | DO | revision 1 | attempt 3 | 310-I02 test delivery: кандидат n3 готов к CHECK, прежний продукт неизменён | .pdca/issue-310-continuation/rv1/n3-check-brief.md
2026-12-03T09:12:34Z | CHECK | revision 1 | attempt 3 | Whole-goal CHECK accepted, 19/19 met → ACT | {"path": ".pdca/issue-310-continuation/rv1/report-a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d.md", "sha256": "a6f70ea65f50ac1d6e5fa24b8ee81aea935f4b563df622be69f220728052869d"}
2026-12-03T09:12:34Z | ACT | revision 1 | attempt 3 | ACT открыт; ожидается независимая ретроспектива | §ACT record
2026-12-03T09:14:38Z | ACT | revision 1 | attempt 3 | ACT closed: accepted 19/19, оригинал ретроспективы записан | .pdca/issue-310-continuation/rv1/report-b34567fc3819b9934e045e78cb35234d8e2c99cd1b48650c9f6de163d6481039.md
