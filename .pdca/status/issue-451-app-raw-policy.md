# Cycle status: issue-451-app-raw-policy / cycle 1

## Current state

- task: `issue-451-app-raw-policy` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: SQL-контексты процесса, настройка raw SQL и публичная документация · status path: `.pdca/status/issue-451-app-raw-policy.md`
- goal: единая неизменяемая после старта настройка запрета raw SQL на весь процесс — §PLAN record и §Original task являются источниками.
- phase: `ACT` · record: `completed` · outcome: `incomplete`
- Уточнение после передачи: пользователь дал ограниченное согласие на будущие изменения тестов (см. §Original task и §DO result). Исходный результат DO не меняется.
- source: исходные сообщения U1–U4 · context refs: факты scout и предыдущий ответ PLAN по ссылкам в r1
- criteria: `C1–C6` — точный текст в §PLAN record `r1`, источник ниже.
- Mechanics: manual

## Original task

я думаю что этот флаг должен задаваться один раз при старте приложения и больше не менятся

один на всё приложение

общий на все приложение, на все хосты

да, если сущность нельзя определить (нет данных в метаданных), то это считается raw sql

Последующее явное указание пользователя (дословно):

«The user explicitly replaced the per-context semantics with «общий на все приложение, на все хосты» and startup-only immutability. Tests demanding opposite per-context values inside the same process necessarily assert behavior the user has expressly superseded. This is not a reason to stop unless the recorded PLAN has an actual contradictory mandatory criterion; if it does, route that precise contract conflict to PLAN through independent CHECK as required, preserving all unchanged coverage and user requirements. Updating these now-obsolete assertions/setups is in scope: retain permitted and forbidden behavior checks in isolated process lifetimes, and verify one common policy across contexts in the same process. Do not delete coverage for convenience or equate unchanged released API with no test changes. Continue autonomously, no routine update.»

## PLAN record

### r1

{"path":".pdca/issue-451-app-raw-policy/rv1/report-5be2d22f93a9b1d61537e60a67e661c91aa26d63e9747ea74e86dbba4994a826.md","sha256":"5be2d22f93a9b1d61537e60a67e661c91aa26d63e9747ea74e86dbba4994a826"}

Режим совместимости: `backward-compatible`; baseline тестов: дерево `tests/` в `e6b9fc20c1600e23fa3244e85fb2a9436bbed543`. U3 явно меняет область действия настройки; согласия на изменения существующих тестов нет.

## Approval record

`not applicable: autonomous mode`

## DO result

{"path":".pdca/issue-451-app-raw-policy/rv1/report-56621bf5950eea9ba5cf53f395374f7b7fcd2ccb3cc8c035ed9bb22a9ee2181f.md","sha256":"56621bf5950eea9ba5cf53f395374f7b7fcd2ccb3cc8c035ed9bb22a9ee2181f"}

После отчёта пользователь устранил прежний барьер согласия. Режим остаётся `backward-compatible`; разрешение распространяется только на указанные ниже проверки и настройки, без снижения остального покрытия.

- Замена проверок противоположных политик в одном процессе: `QueryPreparerRawPolicyTests.UnmappedTableFunctionPlan_UsesTheExistingRawPolicyOnExecution` (23–38), `QueryPreparerRawPolicyTests.ReusedTableFunctionPlan_EnforcesThePolicyOfTheExecutingContext` (72–89), `RawCommandTests.DisallowRawSql_RejectsRawPlanPreparedOnAnUnrestrictedContext` (57–69). Разрешающее и запрещающее поведение проверять в изолированных процессах; общность политики проверять на контекстах одного процесса.
- Только перенос настройки с билдера на старт процесса с сохранением проверок: `QueryPreparerRawPolicyTests.MappedProjectionAndCte_RemainOrdinaryUnderTheRawPolicy` (41–54), `QueryPreparerRawPolicyTests.ReusedMappedPlan_RemainsNonRawInARestrictedContext` (56–70), `RawCommandTests.DisallowRawSql_RejectsDirectCommandsBeforeOpeningConnection` (23–35), `RawCommandTests.DisallowRawSql_RejectsBoundSourceNamedTableAndCsvBeforeEffects` (37–55), `RawCommandTests.DisallowRawSql_AllowsMappedQueriesWhenEnabled` (72–85), `RawCommandTests.DisallowRawSql_RejectsAnEntireBatchBeforeOpeningConnection` (87–105). Пути и строки в отчёте выше относятся к исходному снимку `tests/nextorm.sqlite.tests/Raw/`.

## CHECK record

`not run: DO → ACT, кандидат не создан`

## ACT record

Record: completed; outcome: incomplete. Передача DO → ACT записана в журнале; формальная ретроспектива по этой передаче завершена, источник закреплён в §Lessons learned. До этой записи поле фазы оставалось `DO`.

DO выявил конфликт с исходными тестами до получения согласия на их изменения. Кандидата нет; C1–C3 и C6 не выполнены, сохранение C4/C5 в новой реализации не проверено. Код, тесты и публичная документация не изменены; продуктовый CHECK не запускался, принятия и коммита нет.

Контрольная точка для драйвера: передать на отдельный PLAN неизменные U1–U4 и исходные требования из §PLAN record r1 вместе с последующим дословным разрешением из §Original task, ограничениями из §DO result и ретроспективой из §Lessons learned. Новый цикл не начат; этот цикл не переоткрывается.

## Lessons learned

{"path":".pdca/issue-451-app-raw-policy/rv1/report-5be20d7abb0955d8b5d5771355c8f89f7bbd2fb8b973b7d481f2f8dcd6ac479e.md","sha256":"5be20d7abb0955d8b5d5771355c8f89f7bbd2fb8b973b7d481f2f8dcd6ac479e"}

## Revision history

`none`

## Defect history

`none`

## Changed files

`.pdca/status/issue-451-app-raw-policy.md` — создана запись цикла.

## Git state

status path: `.pdca/status/issue-451-app-raw-policy.md` — created this cycle · untracked (durable on disk, not committed). Baseline `e6b9fc20c1600e23fa3244e85fb2a9436bbed543`; tracked-изменений до записи не было, три посторонние незаписанные в Git записи сохранены без изменений.

## Progress log

2026-12-05T12:34:56Z | PLAN | revision 1 | attempt 1 | PLAN ready, точный отчёт закреплён | §PLAN record r1
2026-12-05T12:35:28Z | DO | revision 1 | attempt 1 | DO started: проверка совместимости до правок продукта | §PLAN record r1
2026-12-05T12:35:28Z | DO | revision 1 | attempt 1 | DO → ACT: необходимы изменения существующих тестов без согласия | §DO result
2026-12-05T12:37:44Z | DO | revision 1 | attempt 1 | Записано последующее ограниченное согласие; без перехода фазы или закрытия ACT, ретроспектива ожидается | §Original task; §DO result
2026-12-05T12:38:44Z | ACT | revision 1 | attempt 1 | ACT closed: incomplete; кандидата и продуктового CHECK нет, C1–C3/C6 не выполнены, C4/C5 не проверены на новой реализации | §ACT record; §Lessons learned
