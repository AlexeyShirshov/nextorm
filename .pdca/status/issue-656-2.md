# Cycle status: issue-656 / cycle 2

## Current state

- task: `issue-656` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=2`
- scope: `issue-656 Add opt-in async terminal extensions for IQueryable<T> (возобновлённый cycle)` · status path: `.pdca/status/issue-656-2.md`
- goal: прямые асинхронные терминалы на `IQueryable<T>` в существующем `nextorm.core` при явном подключении `NextORM.Linq`, без `ToQueryCommand()` — авторитетны §Original task и §PLAN record r1
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `collection issues-653-656 resumed cycle (planner report forwarded by driver)` · context refs: `.pdca/status/collection-issues-653-656.md`; `.pdca/issue-656/rv1/github-issue.md`
- criteria: `656-API, 656-BEHAVIOR, 656-DOC` — exact text in §PLAN record `r1` (source: `.pdca/issue-656/rv2/item-plan.md`), not retyped here
- plan_state: `ready` · plan_handoff: `.pdca/issue-656/rv2/item-plan.md`
- evidence_root: `.pdca/issue-656/rv2/`
- baseline: `17aec90b986356f526211abe28b45229354d32cf` (`17aec90b9`) on `1.2.4`; baseline = тесты, уже присутствующие в этом дереве (tests-present); existing-test compatibility: `backward-compatible`; исторический якорь `e3cb873c91b54b6d993bb48b6a02ff159a5359ae` отмечен, но не является baseline этого цикла
- history: закрытый цикл `.pdca/status/issue-656-1.md` (`N=1`, `r=1`, `n=0`, ACT completed, outcome `incomplete`, PLAN-terminal `infeasible` / `authorization conflict`) referenced as history only, not rewritten
- disposition: `finalized` · attempts: `2`
- queue constraint: DO только после #655 terminal accepted+committed или честного терминального исхода #655, single lane current tree `1.2.4`; работа #655 этим циклом не затрагивается

## Original task

`pdca 653-656 автономно автокомит`

Item source verbatim (immutable): `.pdca/issue-656/rv1/github-issue.md` — https://github.com/AlexeyShirshov/nextorm/issues/656 . Этот cycle покрывает только #656; коллекция — `.pdca/status/collection-issues-653-656.md`. Работа #655 этим циклом не затрагивается.

## PLAN record

### r1

Immutable reference to the complete original item PLAN: `.pdca/issue-656/rv2/item-plan.md`. Записано дословно из PLAN ready блока, пересланного драйвером; критерии, наблюдаемость, ограничения и остановка — в том файле.

Criteria binding: `656-API, 656-BEHAVIOR, 656-DOC` сохранены дословно (observable conditions — в `.pdca/issue-656/rv2/item-plan.md` §Приёмка и наблюдаемость).

Approval/compatibility decision (user): ответ пользователя дословно: «656 дизайн апрувлю». Решение утверждает `docs/superpowers/specs/2026-12-24-iqueryable-async-terminals-design.md` в коммите `96ea92f3af2f14711a6e897f4241636c4e2e82a2`; планирование и реализация #656 теперь разрешены в пределах утверждённого дизайна и текста issue. Совместимость: `backward-compatible`, только аддитивная; `ToQueryCommand()`, API репозиториев, прежнее публичное поведение и ожидания baseline-тестов не меняются.

#### Baseline-test inventory

`none` — baseline resume `17aec90b9`, actual parent `edab42c`; изменений существующих тестов #656 нет.

Queue constraint: параллельно с #655 разрешена только подготовка PLAN. DO #656 допускается на единственной Git-полосе текущего дерева `1.2.4` только после того, как #655 достигнет `accepted+committed` либо будет зафиксирован его собственный честный терминальный исход; если #655 продвинет HEAD, фактический родитель изменений #656 фиксируется отдельно, изменения #655 не входят в кандидат #656 и не подменяют baseline возобновления.

История: закрытый `N=1` в `.pdca/status/issue-656-1.md` — `incomplete`, `infeasible` / `authorization conflict`, `attempts=0`; запись и её `rv1` evidence не переписываются, здесь только ссылка.

Constraints/Git policy/Notices (verbatim refs summary): ограничения, Git policy и Notice по GitHub-публикации дословно в `.pdca/status/collection-issues-653-656.md` §PLAN record r1 (Constraints / Git policy) и §Current state; применительно к этому циклу pinned PLAN `.pdca/issue-656/rv2/item-plan.md` §Ограничения, прогноз и условия остановки фиксирует: совместимость `backward-compatible`; автокоммит только локально принятого кандидата на 1.2.4 после PASS; worktrees/новые ветки/merges не выбраны; push не разрешён; DocFX не запускать; #656 остаётся OPEN даже после завершения возобновлений, публикация только после показа и отдельного явного одобрения. В этом dispatch коммитов/push/публикаций нет.

## Approval record

`not applicable: autonomous mode`

## DO result

`.pdca/issue-656/rv2/do-report-replacement.md` — полный DO replacement; `.pdca/issue-656/rv2/attempts/n1/replacement-final/candidate.md`; `.pdca/issue-656/rv2/check-handoff.md`. Успешны обе сборки и обе выборки. Unit: 19 native IDs; {'test-passed': 19}; discovery/execution 0/0. SQLite 21/21. Benchmark 12. Отмена во время ADO не подтверждена runtime.

Текущий кандидат n=2: `.pdca/issue-656/rv2/do-report-n2.md` (полный DO), `attempts/n2/candidate.md` (17 путей), `check-recheck-handoff.md` (для независимого CHECK, не запускался). SQLite build/discovery/execution 0/0/0, 22/22, zero ID mismatches; red 21/22, failed именно mid-SQL test; ссылки на полные журналы в DO. Unit/benchmark n=1 исторические. F4: `proof-status-n2.md` заменяет устаревший `proof-status.md`; исходный DO `do-report-pre-replacement.md`, replacement `do-report-replacement.md`.

Дополнение recovery (без изменения кандидата): `.pdca/issue-656/rv2/do-report-unit-final.md`; unit-final 19/19, exits 0/0/0; черновик `.pdca/issue-656/rv2/check-recheck2-handoff.md` заблокирован до получения полного `.pdca/issue-656/rv2/check-recheck-verbatim.md`. Новый CHECK не запускался.

## CHECK record

`.pdca/issue-656/rv2/check-r1-verbatim.md` — полный исходный CHECK для n=1, предоставлен драйвером; CHECK → DO. Judge `opencode-go/qwen4-max#high`, producers `openai/gpt-6.2-sol` (effort `not exposed`).

Предыдущий recheck: `.pdca/issue-656/rv2/check-recheck-verbatim.md`. Финальный CHECK: `.pdca/issue-656/rv2/check-recheck2-verbatim.md` — accepted; 656-API, 656-BEHAVIOR, 656-DOC met. Judge `opencode-go/qwen4-max#high` отличается от всех named producers `openai/gpt-6.2-sol` (effort `not exposed`). `656-unit-final-candidate-rerun` (раунд 1/2) завершён: `.pdca/issue-656/rv2/attempts/n2/unit-final/unit-receipt.json`, 19/19, exits 0/0/0. Кандидат `.pdca/issue-656/rv2/attempts/n2/candidate.md`: 17/17 хешей, индекс пуст.

## ACT record

`completed` — 2026-12-26T08:28:14Z; accepted/done только #656, N=2/r1/n2/3, все три критерия met по `.pdca/issue-656/rv2/check-recheck2-verbatim.md`. Кандидат: `.pdca/issue-656/rv2/attempts/n2/candidate.md`, 17/17 SHA-256, drift 0, parent `edab42c922220c773cb1eb738283c2826e5cbba3`. Дефект `656-sqlite-async-list-ignores-inflight-cancellation` подтверждён n2, red 21/22 → green 22/22, исправление проверено; doc/oracle gaps закрыты. Unit-final 19/19, exits 0/0/0: `.pdca/issue-656/rv2/attempts/n2/unit-final/unit-receipt.json`. Notice: #656 остаётся OPEN до отдельного согласования публикации; без push, merge и GitHub.

## Lessons learned

Полный дословный отчёт: `.pdca/issue-656/rv2/retrospective.md`.

```markdown
## Ретроспектива ACT — #656, N=2 / r=1 / n=2

Принятый исход не пересматривается. Анализ касается только #656; терминального/STOP-отчёта не было.

1. **Тестирование — проверять отмену в той фазе, для которой заявлено поведение.** В n=1 зелёная выборка покрывала отмену до выполнения, но не во время ADO-вызова. Тест с отменой из callback внутри реального SQLite-запроса превратил пробел доказательства в наблюдаемый дефект: `ToListAsync` не выбросил исключение (21/22). После исправления та же выборка прошла 22/22. В следующих задачах с отменой стоит закладывать управляемый сценарий внутри выполнения сразу и проверять точный исход, а не только передачу токена. Второе исправление расширило охват превентивно; подтверждённого рецидива не было. Источники: `check-r1-verbatim.md:36–41`, `do-report-n2.md:3–6`, `attempts/n2/{sqlite-receipt.json,fix2/sqlite-receipt.json}`.

2. **Доказательства — после правки сверять, какие проверки зависят от изменённого кода.** Свежий SQLite-прогон не заменял unit-прогон: прежние 19 тестов напрямую вызывали изменённые терминалы, поэтому их результаты больше не относились к итоговому кандидату. Сработал точечный повтор: те же 19 native ID, новая сборка, 19/19, без изменения кандидата и счётчиков. В следующий раз такую сверку стоит делать до передачи на CHECK: повторять затронутые выборки, а для остальных явно записывать основание переиспользования. Источники: `check-recheck-verbatim.md:17–24`, `check-recheck2-verbatim.md:15–23`.

3. **Передача между фазами — закреплять полный отчёт и явно помечать заменённые записи.** Устаревший `proof-status.md` всё ещё сообщал об отсутствии выполненных тестов, а отсутствие дословного предыдущего CHECK задержало передачу даже после успешного unit-прогона. Закрепление оригиналов и явная замена устаревшей записи восстановили цепочку. На будущее: сохранять полный отчёт по однозначному пути до передачи, а после тайм-аута сначала сверять сохранённые журналы и привязку к кандидату. Отказ запуска по памяти и Roslyn OOM не были результатами тестовых утверждений; причина транспортных тайм-аутов не установлена. Источники: `check-r1-verbatim.md:41`, `check-recheck2-verbatim.md:33–40`, `.pdca/status/issue-656-2.md:119–135`.

**Пределы:** прямое наблюдение отмены внутри SQL относится только к SQLite `ToListAsync`; для остальных десяти терминалов отчёт опирается на общий механизм. Серверные провайдеры не оценивались. Бенчмарк остался измерением n=1, а не новым замером. Новых проверок не проводилось.

**Сигнал завершения:** ретроспектива завершена; отчёт готов к дословному сохранению в `## Lessons learned`. Статус ACT не изменён.
```


## Revision history

`none`

## Defect history

- `656-unit-xunit1051` | N=2/r1/n1 | 1 | `.pdca/issue-656/rv2/attempts/n1/memory-retry/unit-build.log` | first observed; corrected in new unit test only
- `656-unit-inmemory-last-order-oracle` | N=2/r1/n1 | 1 | `.pdca/issue-656/rv2/attempts/n1/replacement/unit-execution.log` | distinct first observation; sync/async parity oracle corrected in new unit test only

- `656-sqlite-async-list-ignores-inflight-cancellation` | N=2/r1/n2 | 2 (первичная проверка ToList, затем расширение на весь opt-in scope, без подтверждённого recurrence) | `attempts/n2/sqlite-receipt.json` → `attempts/n2/fix2/sqlite-receipt.json` | 22/22 на итоговом кандидате
- `656-roslyn-oom` | N=2/r1/n2 | 0 product fixes | `attempts/n2/fix/sqlite-build.log` → `attempts/n2/fix2/sqlite-build.log` | повторная последовательная сборка с `UseSharedCompilation=false` завершилась exit 0

## Changed files

- `.pdca/issue-656/rv2/item-plan.md` → item PLAN r1 (cycle N=2) pinned verbatim (evidence_root rv2)
- `.pdca/status/issue-656-2.md` → этот item status record (cycle N=2), создан в этом dispatch

- `docs/guide/37-repositories.md` — tracked modified
- `docs/guide/38-linq-provider.md` — tracked modified
- `docs/ru/guide/37-repositories.md` — tracked modified
- `docs/ru/guide/38-linq-provider.md` — tracked modified
- `src/nextorm.core/PublicAPI.Unshipped.txt` — tracked modified
- `src/nextorm.core/Query/Linq/Async/NextormQueryableAsyncExtensions.cs` — untracked new
- `src/nextorm.core/Query/Linq/Collections/NextormQueryProvider.AsyncTerminals.cs` — untracked new
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Existence.cs` — tracked modified
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Grouping.cs` — tracked modified
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Indexing.cs` — tracked modified
- `src/nextorm.core/Query/Linq/NextormQueryProvider.RowTerminals.cs` — tracked modified
- `src/nextorm.core/Query/Linq/NextormQueryProvider.SetOperations.cs` — tracked modified
- `src/nextorm.core/Query/Linq/NextormQueryableExtensions.cs` — tracked modified
- `tests/nextorm.core.tests/Query/NativeQueryableAsyncTerminalTests.cs` — untracked new
- `tests/nextorm.integration.tests/Core/NativeQueryable/Async/NativeQueryableAsyncBindingTests.cs` — untracked new
- `tests/nextorm.integration.tests/Sqlite/Rows/NativeQueryableAsyncSqliteTests.cs` — untracked new

- `tests/nextorm.integration.tests/Sqlite/Rows/NativeQueryableAsyncCancellationSqliteTests.cs` — untracked new, mid-SQL cancellation regression

## Git state

`status path: .pdca/status/issue-656-2.md — created this cycle · untracked (durable on disk, not committed)` — в этом dispatch не было commit, add, stage, push, merge или GitHub-публикации. Executor перепроверил: ветка `1.2.4`, HEAD `17aec90b986356f526211abe28b45229354d32cf`; продукт чист, единственное рабочее изменение до этого dispatch — строка с хешем в `.pdca/status/collection-issues-653-656.md`. Baseline возобновления — `17aec90b9` (tests-present); `e3cb873c91b54b6d993bb48b6a02ff159a5359ae` — исторический якорь, не baseline. Git policy — по точной ссылке на `.pdca/status/collection-issues-653-656.md` §PLAN record r1 и pinned PLAN выше.

DO N=2: фактический parent `edab42c922220c773cb1eb738283c2826e5cbba3`, статус untracked, worktree changes не staged; #655 не затронут.

ACT: локальный коммит явно авторизован для ровно 17 путей кандидата и двух status-файлов; фактический хеш фиксируется после коммита в §Progress log.

## Progress log

2026-12-25T16:59:20Z | PLAN | revision r1 | attempt 0 | plan ready; PIN resumed item-656 cycle N=2: item-plan pinned verbatim, item status .pdca/status/issue-656-2.md created form=cycle plan_state=ready attempts=0 baseline 17aec90b9 tests-present compatibility=backward-compatible user decision verbatim recorded design docs/superpowers/specs/2026-12-24-iqueryable-async-terminals-design.md commit 96ea92f3af2f14711a6e897f4241636c4e2e82a2; closed N=1 record referenced as history not rewritten; queue constraint DO only after #655 terminal accepted+committed or honest terminal outcome single lane current tree; DO not started | .pdca/issue-656/rv2/item-plan.md
2026-12-26T04:10:19Z | DO | revision r1 | attempt 1 | DO started #656 N=2; #655 accepted+committed; baseline 17aec90b9; parent edab42c922220c773cb1eb738283c2826e5cbba3 | .pdca/issue-656/rv2/
2026-12-26T04:38:19Z | DO | revision r1 | attempt 1 | DO result #656 N=2; baseline-test inventory none; проверка отдельно от реализации, см. отчёт | .pdca/issue-656/rv2/do-report.md
2026-12-26T04:42:30Z | DO | revision r1 | attempt 1 | #656 N=2 rerun: unit build exit 1, 2 147 488 / 2 621 440 KiB, zero cases; remaining runs not started; candidate unchanged | .pdca/issue-656/rv2/attempts/n1/rerun/unit-build.log
2026-12-26T05:57:45Z | DO | revision r1 | attempt 1 | #656 N=2 reconciliation (a), затем (c): после transport timeout исходного `ses_d4f7871f8ffeS663Q3VE6MD11e` найдены завершённые журналы: unit build exit 1 (4 xUnit1051); SQLite build/discovery/execution exit 0, 21/21; benchmark exit 0, 12 cases. Активной сборки/теста #656 не наблюдается; PID 586793 — compiler server, PID 3228788 — ожидающий futex процесс другого worktree, lock свободен. MemAvailable 4 290 496 KiB; 16 путей кандидата присутствуют, ничего не staged; branch 1.2.4, HEAD edab42c922220c773cb1eb738283c2826e5cbba3. | .pdca/issue-656/rv2/attempts/n1/memory-retry/
2026-12-26T05:57:45Z | DO | revision r1 | attempt 1 | #656 N=2 продолжение того же n=1; replacement `ses_d4f18de23ffer2oXWJ2PIVhPUa`, модель `openai/gpt-6.2-sol`, effort `not exposed`; повтор только недостающего доказательства. | .pdca/issue-656/rv2/attempts/n1/memory-retry/
2026-12-26T06:04:38Z | DO | revision r1 | attempt 1 | #656 N=2 replacement result; unit build 0, 19 native IDs; {'test-passed': 19}; discovery/execution 0/0; SQLite 21/21; benchmark 12; без нового старта и без CHECK | .pdca/issue-656/rv2/do-report-replacement.md
2026-12-26T06:41:45Z | DO | revision r1 | attempt 1 | #656 N=2 сверка восстановления (c): ранее завершённый n=1 сохранён; отдельный тест отмены внутри ADO, его запуск и журналы не найдены; n=2 не записан. PID 644693 без дочерних процессов, ожидает futex; давний PID 3228788 ранее отнесён к другому worktree. Исходный CHECK r1 или ссылка на него отсутствует в записи и rv2; до получения оригинала корректирующий старт не записан. | .pdca/issue-656/rv2/do-report-replacement.md
2026-12-26T06:48:51Z | CHECK | revision r1 | attempt 1 | Оригинал CHECK получен и закреплён; not accepted → DO, F1 first observation (proof gap, не дефект продукта), F2–F4 observation/bookkeeping | .pdca/issue-656/rv2/check-r1-verbatim.md
2026-12-26T06:48:51Z | DO | revision r1 | attempt 2 | DO started: корректирующий аддитивный интеграционный тест 656-cancel-during-ado-execution; механизм SQLite CreateFunction на реальном SQL по существующему StreamingVariantOrderSqliteTests | .pdca/issue-656/rv2/check-r1-verbatim.md
2026-12-26T06:58:20Z | DO | revision r1 | attempt 2 | Первый дефект 656-sqlite-async-list-ignores-inflight-cancellation: sqlite build 0 (0W/0E), discovery/run 0/1; 22 native IDs joined, 21 passed, 1 failed: не выброшено исключение. | .pdca/issue-656/rv2/attempts/n2/sqlite-receipt.json
2026-12-26T07:00:44Z | DO | revision r1 | attempt 2 | Fix 656-sqlite-async-list-ignores-inflight-cancellation applied once; opt-in ToListAsync checks token after ADO completion; exact exception assertion; rerun started; changed integration scope selection same plus cancellation case. | .pdca/issue-656/rv2/attempts/n2/fix/sqlite-build.log
2026-12-26T07:30:31Z | DO | revision r1 | attempt 2 | Продолжение recovery executor #3 (`openai/gpt-6.2-sol`, effort `not exposed`), сверка (c): предыдущая сборка exit 1, Roslyn OOM, нет receipt и активного #656; PID 3228788 принадлежит иному worktree; без повторного DO started. | .pdca/issue-656/rv2/attempts/n2/fix/sqlite-build.log
2026-12-26T07:30:31Z | DO | revision r1 | attempt 2 | 656-sqlite-async-list-ignores-inflight-cancellation: scope расширен на 11 терминалов, fix count 2; build/discovery/run 0/0/0, 22/22 с точным native ID; F4 superseded; кандидат передан для recheck. | .pdca/issue-656/rv2/check-recheck-handoff.md
2026-12-26T08:16:23Z | DO | revision r1 | attempt 2 | Сверка после transport timeout: (c), unit-final отсутствовал, активного dotnet/core test нет, 17/17 SHA совпали, индекс пуст; N=2/r1/n2 без изменений. | .pdca/issue-656/rv2/attempts/n2/unit-final/reconciliation.json
2026-12-26T08:16:23Z | DO | revision r1 | attempt 2 | Один ограниченный повтор unit-final на замороженном кандидате; исходный recheck verbatim отсутствует. | .pdca/issue-656/rv2/attempts/n2/unit-final/unit-build.log
2026-12-26T08:17:38Z | DO | revision r1 | attempt 2 | Unit-final: exits 0/0/0, discovery 19/19, execution 19/19, outcomes {'test-passed': 19}, DLL SHA совпали: True. | .pdca/issue-656/rv2/attempts/n2/unit-final/unit-receipt.json
2026-12-26T08:18:23Z | DO | revision r1 | attempt 2 | #656 N=2, unit-final 19/19, exits 0/0/0; handoff draft заблокирован отсутствием оригинала recheck, новый CHECK не запускался. | .pdca/issue-656/rv2/attempts/n2/unit-final/unit-receipt.json
2026-12-26T08:21:31Z | CHECK | revision r1 | attempt 2 | #656 N=2: оригинал предыдущего recheck закреплён; записанный маршрут not accepted → DO, F5, доказательный раунд 1/2, счётчики без изменений. Источник: created from driver-supplied verbatim report; no prior file. | .pdca/issue-656/rv2/check-recheck-verbatim.md
2026-12-26T08:21:31Z | DO | revision r1 | attempt 2 | #656 N=2: packet-ready; unit-final 19/19, exits 0/0/0; блокер источника снят, новый CHECK не запускался. | .pdca/issue-656/rv2/check-recheck2-handoff.md
2026-12-26T08:25:54Z | CHECK | revision r1 | attempt 2 | #656 N=2 accepted: все три критерия met; evidence-only round 1/2 завершён, счётчики прежние. | .pdca/issue-656/rv2/check-recheck2-verbatim.md
2026-12-26T08:25:54Z | ACT | revision r1 | attempt 2 | #656 N=2 ACT открыт: accepted, pending retrospective/closure/commit; 17/17 SHA, drift 0. | .pdca/issue-656/rv2/act-retrospective-handoff.md
2026-12-26T08:28:14Z | ACT | revision r1 | attempt 2 | #656 N=2/r1/n2/3 ACT completed; accepted/done; 17/17 hashes, no drift; Notice: #656 OPEN, no push/merge/GitHub, publication requires separate approval. | .pdca/issue-656/rv2/retrospective.md
2026-12-26T08:28:15Z | ACT | revision r1 | attempt 2 | #656 локальный коммит 8a15d06761a3a8ec7eca10574ab613cbe54d1912 на 1.2.4: ровно 19 staged paths (17 кандидат + 2 статуса); эта строка оставлена uncommitted; #656 OPEN, no push/merge/GitHub; final collection integration CHECK pending driver. | .pdca/issue-656/rv2/attempts/n2/act-closure.log
