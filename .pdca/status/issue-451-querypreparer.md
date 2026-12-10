# Cycle status: issue-451-querypreparer / cycle 1

## Current state

- task: issue-451-querypreparer · form: cycle · specialized skill: pdca-dotnet (+ pdca-coder, nextorm-pdca)
- mode: autonomous
- cycle: N=1 · revision: r=1 · attempt: n=2
- scope: SQL-подготовка QueryPreparer и переиспользование планов · status path: .pdca/status/issue-451-querypreparer.md
- goal: Проверить вид SQL-операции и определимость маппированной сущности.
- phase: CHECK · record: open · outcome: `not accepted` (Recovery)
- source: пользовательский диалог · context refs: .pdca/issue-451-querypreparer/rv1/report-f100dd47789fd892bf8560b7172d144787f73d6dc914afa4dc5d8e733f6b37b6.md; .pdca/issue-451-querypreparer/rv1/report-ba8329dd1676e302de4d65049b67fb4856505f05ef89ae911a856155a9201121.md (предшествующие отчёты, SHA-256 в именах)
- criteria: QP-01..QP-04 — §PLAN record r1

- Recovery: предел разрешённой проверки QP-02/QP-03, не память; досбор r1 исчерпан. Возобновление только при уведомлении о доступности уже допустимого доказательства для этой же сборки.

- Withdrawal: Кандидат отозван пользователем; работа прекращена без приёмки; формальное закрытие заблокировано отсутствием маршрута для отзыва обычного цикла из CHECK/Recovery.

## Original task

вторая задача в querypreparer проверять тип команы и сущность

«команы» = «команды»

да, если сущность нельзя определить (нет данных в метаданных), то это считается raw sql

User now explicitly says «испраляй». Assess and proceed only with the permitted defensive source-code hardening portion in the existing QueryPreparer cycle, per `.pdca/status/issue-451-querypreparer.md`: make classification depend on affirmative entity metadata for named sources and apply the existing opt-in raw SQL prohibition when that metadata is absent; preserve normal mapped usage and flag-off compatibility. No exploit development, reproduction, payloads, construction or execution of bypass cases, offensive workflow, or bypass of any prior denied operation. Validate with source review and existing ordinary mapped-query and option behavior tests only, identify any proof gaps honestly, and use independent CHECK; commit only accepted paths under existing authorization. If host explicitly blocks defensive work as scoped, stop and report exact denial, without alternate routing around it. InMemory/Web/File remain out of scope; no push or merge; no routine notifications.

«завершай и начинай новый, я смотрю ты окончательно запутался»

## PLAN record

### r1

{"path":".pdca/issue-451-querypreparer/rv1/report-e3e152dd6b7a5c036bcc741703300effb8c914a597ff6d5b17f2a54c6697db60.md","sha256":"e3e152dd6b7a5c036bcc741703300effb8c914a597ff6d5b17f2a54c6697db60"}

## Approval record

not applicable: autonomous mode

## DO result

{"path":".pdca/issue-451-querypreparer/rv1/report-f65c5db17fa581a1f1bc06949105550706cdb14466eb7df7b7498e12ab03ea3f.md","sha256":"f65c5db17fa581a1f1bc06949105550706cdb14466eb7df7b7498e12ab03ea3f"}

Candidate: .pdca/issue-451-querypreparer/rv1/candidate.sha256. CHECK handoff: {"path":".pdca/issue-451-querypreparer/rv1/check-f1a4e0e0c54a62a43952988054499a85ec6ab4ee896f72562d015c5a540eda03.md","sha256":"f1a4e0e0c54a62a43952988054499a85ec6ab4ee896f72562d015c5a540eda03"}.

DO — единый досбор: {"path":".pdca/issue-451-querypreparer/rv1/report-343116a606a19fbbe18387f504ec5c80304ff2b389b127df0200a272718a3491.md","sha256":"343116a606a19fbbe18387f504ec5c80304ff2b389b127df0200a272718a3491"}

Независимое семантическое наблюдение QP-04: {"path":".pdca/issue-451-querypreparer/rv1/report-74fa42521a9363e3550693fc31139c8373ed9c08b62c20ace8e9ef730db48c45.md","sha256":"74fa42521a9363e3550693fc31139c8373ed9c08b62c20ace8e9ef730db48c45"}

Точный security report: {"path":".pdca/issue-451-querypreparer/rv1/report-8ff5ec911018d7bf10f8869c380e2e13e943a6fc7ed294d3bc0c773d04360ee9.md","sha256":"8ff5ec911018d7bf10f8869c380e2e13e943a6fc7ed294d3bc0c773d04360ee9"}

CHECK recheck handoff: {"path":".pdca/issue-451-querypreparer/rv1/check-739e96dd56e7164cb1477f6c449c322e05353564ee13f41d4630416c4d28ec6b.md","sha256":"739e96dd56e7164cb1477f6c449c322e05353564ee13f41d4630416c4d28ec6b"}

Независимое наблюдение о достижимости именованного источника: {"path":".pdca/issue-451-querypreparer/rv1/report-72dfbcfbdb3f901c7e3c28e873b868166fa05131b7752f8ee8cdc93376ceccbf.md","sha256":"72dfbcfbdb3f901c7e3c28e873b868166fa05131b7752f8ee8cdc93376ceccbf"}

CHECK recheck handoff (актуальный, заменяет предыдущий пакет): {"path":".pdca/issue-451-querypreparer/rv1/check-0eaca0360d103b22ad688c0863d2a1273b88e7f402b42244b15e7bb1e057bd45.md","sha256":"0eaca0360d103b22ad688c0863d2a1273b88e7f402b42244b15e7bb1e057bd45"}

DO n2 — {"path":".pdca/issue-451-querypreparer/rv1/report-14a47107b5f10f342c75a82ef47aa06078973a44ef3ccfa8070006fba8c1ad49.md","sha256":"14a47107b5f10f342c75a82ef47aa06078973a44ef3ccfa8070006fba8c1ad49"}

Актуальный CHECK handoff — {"path":".pdca/issue-451-querypreparer/rv1/attempts/2/check-8fcf92675d96314c7d55ffe5645b99c43c4ce047f519a1eaf347e54d58a3758f.md","sha256":"8fcf92675d96314c7d55ffe5645b99c43c4ce047f519a1eaf347e54d58a3758f"}

Дополнение о сообщённом полном прогоне SQLite после прежнего timeout (не вердикт). Источник: `/home/alex/.local/share/opencode/shell/f1a6e9745f36b4dc3eb2e6f9da24560512032d86/sh_2460ad513001CbN4ubwGZczJE3.out`; байты скопированы и сверены. {"path": ".pdca/issue-451-querypreparer/rv1/full-sqlite-dc5f561142f077e4b72c1a6cf37e6dcf16877be946b1206504a8683bae16438d.log", "sha256": "dc5f561142f077e4b72c1a6cf37e6dcf16877be946b1206504a8683bae16438d"}. Команда по сообщению пользователя: `flock /tmp/opencode/integration/run.lock dotnet test --project tests/nextorm.sqlite.tests --no-build -c Debug`. Stdout: 2392 всего, 2391 прошли, 0 упали, 1 пропуск, 2m40.538s. Пропуск: `NextORM.Sqlite.Tests.SqliteRowIdLobProbeTests.Sqlite_RowId_Projection_Streams_Lobs_MemoryBounded`; причина `Set NEXTORM_LOB_SQLITE_PROBE=1 to run the SQLite rowid LOB capability probe.` HEAD в момент записи `e6b9fc20c1600e23fa3244e85fb2a9436bbed543`; stdout указывает путь DLL, net11.0/x64, но не SHA бинарника или коммита, PID команды, процессный exit code или native ID roster; связь сборки с коммитом сообщена пользователем, независимо не подтверждена. Этот прогон не доказывает отказ именованного источника на раннем возврате кэша или работу серверных провайдеров. CHECK `ses_dba4d7cf6ffeaRQLkhW52N44yx` уже рассматривает предыдущий пакет; не прерывался, новый пакет не отправлен.

## CHECK record

{"path":".pdca/issue-451-querypreparer/rv1/report-bdd992aa61bb3204e5c352b42ea8db5110a4120af03a833fed11062ce2cd0ced.md","sha256":"bdd992aa61bb3204e5c352b42ea8db5110a4120af03a833fed11062ce2cd0ced"}

{"path":".pdca/issue-451-querypreparer/rv1/report-7fab7fb2f6626962c536d3c66b33c0439fbda9c9efadcdd8fe03bf2ca3d8cb62.md","sha256":"7fab7fb2f6626962c536d3c66b33c0439fbda9c9efadcdd8fe03bf2ca3d8cb62"}

Итог CHECK r1/n2: {"path":".pdca/issue-451-querypreparer/rv1/report-4996ac3b7690f3ee95547beb4fa6a81c5d988fcd08f019dec3ba045a42379bef.md","sha256":"4996ac3b7690f3ee95547beb4fa6a81c5d988fcd08f019dec3ba045a42379bef"}

Решение CHECK о маршруте Recovery r1/n2 (не новый вердикт): {"path":".pdca/issue-451-querypreparer/rv1/report-b5fb1e54ea35a62d45ca2b6bd24a76c2c504d5b7c5f12e22f362f4ee16d6c75f.md","sha256":"b5fb1e54ea35a62d45ca2b6bd24a76c2c504d5b7c5f12e22f362f4ee16d6c75f"}

«доделывай» — предложение защитной проверки на инертных данных и статического разбора кэша остаётся ожидающим; точное предложение в пакете `.pdca/issue-451-querypreparer/rv1/attempts/2/check-3286f3693c1e61ede859a5471e1a5eecbe663a7a74644c3c0b5435b5354dffa5.md`. Это метод, не доступный результат. Лимит досбора r1 исчерпан; ACT для сброса лимита не разрешён.

Решение CHECK по новому наблюдению пользователя (без нового вердикта): {"path":".pdca/issue-451-querypreparer/rv1/report-7e8fb1c2d6746328f5eaf957a505c8c4643f9e7c2400c7112044da983454becd.md","sha256":"7e8fb1c2d6746328f5eaf957a505c8c4643f9e7c2400c7112044da983454becd"}

Решение CHECK по изменённому снимку (без нового вердикта): {"path":".pdca/issue-451-querypreparer/rv1/report-f1bfc3b219c9dba8b10df0bbaa8506bbe84be33298fc22a7fb0b5eaf62896845.md","sha256":"f1bfc3b219c9dba8b10df0bbaa8506bbe84be33298fc22a7fb0b5eaf62896845"}

CHECK завершил рассмотрение маршрута по прежнему пакету. Успешный полный stdout, предоставленный позднее, закреплён отдельно в §DO result; не был рассмотрен этим отчётом и не переносится на старый n2. Старый CHECK остаётся в Recovery, без ACT/PLAN или ретроактивной попытки.

Решение CHECK о маршруте отзыва (без нового вердикта): {"path":".pdca/issue-451-querypreparer/rv1/report-abb8fec6012eebc62e23d36390b163517d0109c52c78e172329331bc84b659b0.md","sha256":"abb8fec6012eebc62e23d36390b163517d0109c52c78e172329331bc84b659b0"}

Блокер: `references/check.md` §Verdict and routing и §Recoverable CHECK blocker after a spent allowance; `references/act.md` §Closing order регулирует отзыв шага кампании, а не обычного цикла. Нужен применимый пункт базового контракта либо разъяснение его владельца. Уже данное разрешение на последующий цикл для `8610adbc` с тестовым дополнением `e6b9fc20` сохранено без разрешения на неописанный переход.

## ACT record

pending

## Lessons learned

pending: retrospective not yet conducted

- Ретроспективное наблюдение (не отчёт ACT): [QP-CHECK-ROUTING](../../docs/specs/design/issue-451-querypreparer-pdca-process-defects.md#qp-check-routing) — при новом расхождении отдельно фиксировать применимость исходного критерия и достаточность доказательств на замороженном кандидате; исчерпание досбора не решает вопрос о маршруте.

## Revision history

none

## Defect history

QP-CHECK-ROUTING | r1/n2 | 0 | [спецификация процессного дефекта](../../docs/specs/design/issue-451-querypreparer-pdca-process-defects.md#qp-check-routing) | ретроспективное наблюдение; без эскалации

QP-02-named-source-provenance | r1/n1 | 1 | .pdca/issue-451-querypreparer/rv1/report-7fab7fb2f6626962c536d3c66b33c0439fbda9c9efadcdd8fe03bf2ca3d8cb62.md | подтверждено CHECK; defensive correction r1/n2, повторение на r1/n2 не подтверждено; Recovery по .pdca/issue-451-querypreparer/rv1/report-4996ac3b7690f3ee95547beb4fa6a81c5d988fcd08f019dec3ba045a42379bef.md

## Changed files

.pdca/issue-451-querypreparer/rv1/candidate.sha256 — четыре product path и один новый test path; другие работы не включены.

Актуальная дельта r1/n2: .pdca/issue-451-querypreparer/rv1/attempts/2/candidate.sha256 (семь product paths и исходный новый тест r1/n1 без изменений в n2).

## Git state

status path: .pdca/status/issue-451-querypreparer.md — created this cycle · untracked (durable on disk, not committed)
Baseline: a9295690. Предшествующие записи #451 не входят в дельту. Четыре product path изменены без индексации; новый тест не отслеживается. Коммит ожидает независимого CHECK и принятого ACT.

Наблюдаемое внешнее состояние Git: `8610adbc834d3084436a0c0437b1540fca0aa6c1` — изменённый продукт, `e6b9fc20c1600e23fa3244e85fb2a9436bbed543` — HEAD и тестовый addendum без дельты src относительно 8610adbc, `31673530dc10adcfb4cbb4b5eae06d5c0ad6e8b8` — отдельная спецификация процесса. Не являются принятием или ACT этого цикла; прежний замороженный n2 и вердикт сохраняются.

## Progress log

2026-12-05T09:45:19Z | PLAN | revision 1 | attempt 0 | plan ready | .pdca/issue-451-querypreparer/rv1/report-e3e152dd6b7a5c036bcc741703300effb8c914a597ff6d5b17f2a54c6697db60.md
2026-12-05T09:51:35Z | DO | revision 1 | attempt 1 | DO started | .pdca/status/issue-451-querypreparer.md
2026-12-05T10:11:23Z | DO | revision 1 | attempt 1 | candidate frozen; DO → CHECK | .pdca/issue-451-querypreparer/rv1/check-f1a4e0e0c54a62a43952988054499a85ec6ab4ee896f72562d015c5a540eda03.md
2026-12-05T10:16:06Z | CHECK | revision 1 | attempt 1 | CHECK recorded; CHECK → DO, досбор доказательств без новой попытки | .pdca/issue-451-querypreparer/rv1/report-bdd992aa61bb3204e5c352b42ea8db5110a4120af03a833fed11062ce2cd0ced.md
2026-12-05T10:21:15Z | DO | revision 1 | attempt 1 | досбор записан; DO → CHECK на том же кандидате | .pdca/issue-451-querypreparer/rv1/check-739e96dd56e7164cb1477f6c449c322e05353564ee13f41d4630416c4d28ec6b.md
2026-12-05T10:21:48Z | DO | revision 1 | attempt 1 | независимое наблюдение добавлено к пакету того же досбора | .pdca/issue-451-querypreparer/rv1/check-0eaca0360d103b22ad688c0863d2a1273b88e7f402b42244b15e7bb1e057bd45.md
2026-12-05T10:23:57Z | CHECK | revision 1 | attempt 1 | not accepted; QP-02-named-source-provenance | .pdca/issue-451-querypreparer/rv1/report-7fab7fb2f6626962c536d3c66b33c0439fbda9c9efadcdd8fe03bf2ca3d8cb62.md
2026-12-05T10:23:57Z | DO | revision 1 | attempt 2 | CHECK → DO: product correction started | .pdca/issue-451-querypreparer/rv1/report-7fab7fb2f6626962c536d3c66b33c0439fbda9c9efadcdd8fe03bf2ca3d8cb62.md
2026-12-05T10:43:22Z | DO | revision 1 | attempt 2 | QP-02-named-source-provenance: fix count 1; frozen; DO → CHECK | .pdca/issue-451-querypreparer/rv1/attempts/2/check-8fcf92675d96314c7d55ffe5645b99c43c4ce047f519a1eaf347e54d58a3758f.md
2026-12-05T10:45:26Z | CHECK | revision 1 | attempt 2 | not accepted; Recovery, предел разрешённой проверки, без перехода | .pdca/issue-451-querypreparer/rv1/report-4996ac3b7690f3ee95547beb4fa6a81c5d988fcd08f019dec3ba045a42379bef.md
2026-12-05T10:48:34Z | CHECK | revision 1 | attempt 2 | «продолжай реализацию»: новых допустимых доказательств нет; QP-02 — исход политики для именованного источника на n2, QP-03 — сохранение решения политики на коротком возврате кэша; конкретный оставшийся дефект или повторение не установлены. Recovery без правок, досбора и повторной передачи CHECK | .pdca/issue-451-querypreparer/rv1/report-4996ac3b7690f3ee95547beb4fa6a81c5d988fcd08f019dec3ba045a42379bef.md
2026-12-05T10:55:36Z | CHECK | revision 1 | attempt 2 | «доделывай»: подготовлен запрос о допустимом маршруте Recovery; только предложение метода, без доказательства, досбора или перехода | .pdca/issue-451-querypreparer/rv1/attempts/2/check-3286f3693c1e61ede859a5471e1a5eecbe663a7a74644c3c0b5435b5354dffa5.md (sha256 3286f3693c1e61ede859a5471e1a5eecbe663a7a74644c3c0b5435b5354dffa5)
2026-12-05T10:57:06Z | CHECK | revision 1 | attempt 2 | решение о маршруте: Recovery без перехода, предложение метода ожидает | .pdca/issue-451-querypreparer/rv1/report-b5fb1e54ea35a62d45ca2b6bd24a76c2c504d5b7c5f12e22f362f4ee16d6c75f.md
2026-12-05T11:04:38Z | CHECK | revision 1 | attempt 2 | Новое наблюдение пользователя сохранено дословно в запросе CHECK на определение применимости; без вывода о дефекте или перехода | .pdca/issue-451-querypreparer/rv1/attempts/2/check-09e26aa994e0e7d96960353fdac2e880156dae6d893955d105b834d172f841bf.md (sha256 09e26aa994e0e7d96960353fdac2e880156dae6d893955d105b834d172f841bf)
2026-12-05T11:06:17Z | CHECK | revision 1 | attempt 2 | Наблюдение не верифицировано на замороженном кандидате; Recovery без перехода | .pdca/issue-451-querypreparer/rv1/report-7e8fb1c2d6746328f5eaf957a505c8c4643f9e7c2400c7112044da983454becd.md
2026-12-05T11:52:13Z | CHECK | revision 1 | attempt 2 | Запрос маршрута для изменённого снимка и сообщённых результатов; без перехода | .pdca/issue-451-querypreparer/rv1/attempts/2/check-3c38b982744657c2bb34887e26f45ad275bbad89c67b6fa4ef7551f318ddc0d7.md (sha256 3c38b982744657c2bb34887e26f45ad275bbad89c67b6fa4ef7551f318ddc0d7)
2026-12-05T11:56:04Z | CHECK | revision 1 | attempt 2 | закреплён существующий stdout SQLite; независимый CHECK уже в работе, без нового пакета или перехода | .pdca/issue-451-querypreparer/rv1/full-sqlite-dc5f561142f077e4b72c1a6cf37e6dcf16877be946b1206504a8683bae16438d.log
2026-12-05T11:57:44Z | CHECK | revision 1 | attempt 2 | решение о другом кандидате записано; stdout сохранён отдельно; Recovery без перехода | .pdca/issue-451-querypreparer/rv1/report-f1bfc3b219c9dba8b10df0bbaa8506bbe84be33298fc22a7fb0b5eaf62896845.md
2026-12-05T12:03:08Z | CHECK | revision 1 | attempt 2 | Явный отзыв старого кандидата записан; ACT не начат: base §Effort and time policy допускает остановку по отмене, но §Phase contracts и check.md:200–215 не определяют переход из CHECK Recovery по отзыву ordinary cycle; act.md:15–16 описывает только campaign step | .pdca/issue-451-querypreparer/rv1/report-f1bfc3b219c9dba8b10df0bbaa8506bbe84be33298fc22a7fb0b5eaf62896845.md
2026-12-05T12:10:08Z | CHECK | revision 1 | attempt 2 | Кандидат отозван пользователем; работа прекращена без приёмки; формальное закрытие заблокировано отсутствием маршрута для отзыва обычного цикла из CHECK/Recovery | .pdca/issue-451-querypreparer/rv1/report-abb8fec6012eebc62e23d36390b163517d0109c52c78e172329331bc84b659b0.md
