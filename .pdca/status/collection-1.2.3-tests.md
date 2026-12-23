# Collection status: 1.2.3-tests

## Current state

- collection-id: `1.2.3-tests` · form: `collection` · specialized skill: `pdca-dotnet` (`coder+.NET`) · project overlay: `nextorm-pdca`
- mode: `autonomous`
- cycle: `N=not yet assigned` · revision: `r=1` · attempt: `n=0`
- plan_cap: `4` · lane_cap: `4`
- scope: только открытые тестовые issue #620–#627 milestone 1.2.3 (#33), всего 145 заявленных в заголовках пар; порог сбора и критерии — в §PLAN record r1 · status path: `.pdca/status/collection-1.2.3-tests.md` · evidence_root: `.pdca/1.2.3-tests/rv1/`
- goal: автономно выполнить открытые тестовые задачи milestone 1.2.3 и автокоммитить результат в отдельном ворктри — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `incomplete` (порог 145/145 не достигнут; приняты и влиты 2/8 пунктов)
- source: свежий вход primary, запись entry PLAN в этом ходу по driver.md §Entry adoption шаг 6; батч запускает существующий владелец (primary) после этой записи · context refs: `.pdca/status/collection-1.2.3-tests.md` (этот файл), evidence_root `.pdca/1.2.3-tests/rv1/`
- criteria: `C-620…C-627, C-COMPAT, C-COMMIT, C-GIT-NEG, C-ACT` — точный текст в §PLAN record `r1` (source: planner session `ses_d61954877ffevJpAiABYTMmwJ7`), здесь не перепечатывается
- compatibility: `backward-compatible` · baseline: `1.2.3 @ 79c26304`, ворктри `/home/alex/sources/nextorm-worktrees/pdca-1.2.3-tests-627`, ветка `pdca/1.2.3-tests-autonomous`, на handoff чист (подтверждено при создании этого файла: HEAD `79c26304`, рабочее дерево без изменений)
- integration mode: `Git` (8 групп с lanes) — по scheduler PLAN `ses_d618cc2fdffeIuNBqEoljPZ01F` (см. §Scheduler record ниже)
- schedule: привязано к revision vector — все cycle `r1`, N: 620=1, 621=2, 622=3, 623=8, 624=4, 625=5, 626=6, 627=7 · lane_cap=`4` · plan_cap=`4`
- waves: wave1 group-620..623, wave2 group-624..627 — очередь исполнения, не зависимость
- dependency DAG: рёбер нет (scout-гейты пунктов до DO внутри lanes)
- preparation/barrier: per-item PLAN ready 8/8 (ALL-barrier по готовности планов достигнут); scheduler PLAN persisted (см. §Scheduler record ниже)
- CHECK independence preflight: источник `~/.config/opencode/profiles/deepseek.jsonc:39-49` (primary lookup 2026-12-22): pdca-executor=`opencode-go/muse-ember-1.1#max`, pdca-check=`openai/gpt-6.2-sol#medium` → разные модели, независимость DO/CHECK удовлетворена при активном профиле deepseek; перепроверка на фактических ранах обязательна (failover). Planner=`gpt-6.2-sol#max`, scout=`gpt-6-luna`, orchestrator=`muse-spark-1.3-contributor#xhigh`, escalate=`gpt-6.3-astra#xhigh`
- GitHub native status: #620–623 In progress (started, IS_kgAE) по указанию пользователя 2026-12-22; #624–627 In progress (started, IS_kgAE) по указанию пользователя 2026-12-23 · merge-barrier: влиты #622 (merge `e1bde13a0b86824e7c01fe760a9937cae60d1c9d`) и #624 (merge `dacf87b02b4b6014273cfce85e838e027d155d07`), HEAD `dacf87b0`; integration merged: build exit 0 (0 Warning/0 Error), MariaDB 9 passed/0 failed/0 skipped, ClickHouse 18/18 (primary 14/14)
- ACT final: коллекция завершена ACT (record completed, outcome incomplete); merged HEAD `dacf87b02b4b6014273cfce85e838e027d155d07`, приняты/влиты #622/#624, incomplete 6 пунктов (#620/#621/#623/#625/#626/#627); GitHub issues OPEN (started, не закрывались в этом запуске), push не было · post-ACT: #620 принят (recheck2) и влит merge `40051019c20dc0248d97d11c0a2d3f4c343de267`, merged live 38/38, ready-to-close теперь #620/#622/#624, общий исход остаётся incomplete

### Группы

| ID | queue | worktree/ref | status | stop reason / preserved |
|---|---|---|---|---|
| group-620 | #620 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-620 / collection/1.2.3-tests/group-620 | pending | — |
| group-621 | #621 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-621 / collection/1.2.3-tests/group-621 | pending | — |
| group-622 | #622 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-622 / collection/1.2.3-tests/group-622 | pending | — |
| group-623 | #623 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-623 / collection/1.2.3-tests/group-623 | pending | — |
| group-624 | #624 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-624 / collection/1.2.3-tests/group-624 | pending | — |
| group-625 | #625 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-625 / collection/1.2.3-tests/group-625 | pending | — |
| group-626 | #626 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-626 / collection/1.2.3-tests/group-626 | pending | — |
| group-627 | #627 | /home/alex/sources/nextorm-worktrees/1.2.3-tests/group-627 / collection/1.2.3-tests/group-627 | pending | — |

### Пункты (items)

| ID | group | branch | status | plan_state | form | cycle_id | status path | plan_revision | baseline | requirements/footprint refs | disposition | reason / patch path |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| #620 | group-620 | collection/1.2.3-tests/group-620 | pending | ready | cycle | 1 | .pdca/status/1.2.3-tests-620-1.md | r1 | 1.2.3 @ 79c26304 | C-620 | active | per-item PLAN ready; pre-DO scout gate |
| #621 | group-621 | collection/1.2.3-tests/group-621 | pending | ready | cycle | 2 | .pdca/status/1.2.3-tests-621-1.md | r1 | 1.2.3 @ 79c26304 | C-621 | active | per-item PLAN ready; pre-DO scout gate |
| #622 | group-622 | collection/1.2.3-tests/group-622 | pending | ready | cycle | 3 | .pdca/status/1.2.3-tests-622-1.md | r1 | 1.2.3 @ 79c26304 | C-622 | active | per-item PLAN ready; pre-DO scout gate (S1-S6 до DO) |
| #623 | group-623 | collection/1.2.3-tests/group-623 | pending | ready | cycle | 8 | .pdca/status/1.2.3-tests-623-1.md | r1 | 1.2.3 @ 79c26304 | C-623 | active | per-item PLAN ready; pre-DO scout gate |
| #624 | group-624 | collection/1.2.3-tests/group-624 | pending | ready | cycle | 4 | .pdca/status/1.2.3-tests-624-1.md | r1 | 1.2.3 @ 79c26304 | C-624 | active | per-item PLAN ready; pre-DO scout gate |
| #625 | group-625 | collection/1.2.3-tests/group-625 | pending | ready | cycle | 5 | .pdca/status/1.2.3-tests-625-1.md | r1 | 1.2.3 @ 79c26304 | C-625 | active | per-item PLAN ready; pre-DO scout gate |
| #626 | group-626 | collection/1.2.3-tests/group-626 | pending | ready | cycle | 6 | .pdca/status/1.2.3-tests-626-1.md | r1 | 1.2.3 @ 79c26304 | C-626 | active | per-item PLAN ready; pre-DO scout gate |
| #627 | group-627 | collection/1.2.3-tests/group-627 | pending | ready | cycle | 7 | .pdca/status/1.2.3-tests-627-1.md | r1 | 1.2.3 @ 79c26304 | C-627 | active | per-item PLAN ready; pre-DO scout gate |

Примечание к таблице пунктов: все 8 пунктов — form=cycle, cycle_id присвоены (1–8); #623 получил cycle_id=8 из-за порядка уточнения формы (позже остальных), перенумерация не делается.

### Scheduler record

- handle: `ses_d618cc2fdffeIuNBqEoljPZ01F` · полный отчёт scheduler-плана у драйвера; здесь — только дайджест ключевых решений, дословно не переписывается
- integration mode: `Git` · 8 одноэлементных групп (group-620…group-627), по одному пункту в группе · item-branch = group-branch (`collection/1.2.3-tests/group-<n>`)
- schedule bound to revision vector: все cycle `r1`, N: 620=1, 621=2, 622=3, 623=8, 624=4, 625=5, 626=6, 627=7
- waves: wave1 group-620..623, wave2 group-624..627 (очередь исполнения, не зависимость) · dependency DAG: рёбер нет (scout-гейты пунктов до DO внутри lanes) · lane_cap=`4`, plan_cap=`4`
- merge barrier: последовательно group-620 → … → group-627, только done-групп, после терминальности всех lanes · `merge --no-ff` только group → `pdca/1.2.3-tests-autonomous` · push запрещён

### Merge-barrier record

- preflight: ветка `pdca/1.2.3-tests-autonomous`, HEAD до merge `79c26304f2d10ed120301eca62cdf5bf2cbc8665`; dirty tracked нет (только untracked `.pdca/status/*.md`), merge локально изменённых tracked файлов не затрагивал
- влито: #622 — group-622 @`cb6d287836ec67ba55d0c52653bd32ce0d9c7206` (1 коммит) → merge --no-ff `e1bde13a0b86824e7c01fe760a9937cae60d1c9d`, без конфликтов
- влито: #624 — group-624 @`e220362f9081e10bb0769b9d0dddefb546a21793` (4 коммита) → merge --no-ff `dacf87b02b4b6014273cfce85e838e027d155d07`; текстовых конфликтов не было (auto-merge матрицы), сводка матрицы исправлена внутри merge-коммита: ClickHouse прямая проверка 57→71 / не сопоставлено 14→0, Всего 510→533 / 145→122 (база +9 MariaDB #622 +14 ClickHouse #624); MariaDB-раздел #622 и ClickHouse-раздел #624 сохранены оба
- не влито: #620 — live sqld отсутствует
- не влито: #621 — live sqld отсутствует
- не влито: #623 — PIN-001 Pomelo9/EF10 несовместимость (15/16)
- не влито: #625 — QLN-003 JOIN-дефект (23/26)
- не влито: #626 — Mongo live+PEX дефект+Valkey DI (9/16 done по DO)
- не влито: #627 — QCC-002-ODATA дефект (17/18)
- HEAD после merge: `dacf87b02b4b6014273cfce85e838e027d155d07` · diff `79c26304..HEAD`: 15 файлов (тесты #622 — 6 файлов, #624 — 8 файлов, матрица), `src/**` — 0 · push не выполнялся; статус/evidence-файлы не закоммичены (остаются в worktree untracked)
- integration check (объединённый кандидат, evidence `items/collection-merge/`): build `tests/nextorm.integration.tests` один раз capped exit 0, 0 Warning(s)/0 Error(s) (`build.log`); merged run --no-build под flock (`run_merged.py`, без литеральных кред, соединение только env в подпроцесс из wslc inspect): MariaDB #622 exit 0, executed 9, passed 9, failed 0, skipped 0, native distinct TestUniqueID=9/TestCaseUniqueID=9; ClickHouse #624 exit 0, executed 18, passed 18, failed 0, skipped 0 (primary 14/14, secondary 4/4), native distinct TestUniqueID=18/TestCaseUniqueID=18, fail names нет; DLL sha256 до/после неизменна (`fb22764b…`); secret-scan raw: MariaDB password-value=26 → `***` (Password==0), ClickHouse 0/0; в сохранённых логах `Password=` — 0
- ACT retrospective handoff published: .pdca/1.2.3-tests/rv1/act-retrospective-handoff.md (sha256 eeeb1a9a364c73d50fb835072d83a7a8f9aaebbc78d872283611172b3b6cfd60; read back through маркер)

### Post-ACT addendum: #620

- preflight: ветка `pdca/1.2.3-tests-autonomous` @`dacf87b02b4b6014273cfce85e838e027d155d07`; tracked dirty нет (только untracked `.pdca/status/*.md` + spec), stash не применялся
- влито post-ACT: #620 принят CHECK recheck2 (C-620), тесты `7e3a37d2` + матрица `95ad38ae` (29 строк libSQL) → merge --no-ff `40051019c20dc0248d97d11c0a2d3f4c343de267` (parents `dacf87b0…` + `95ad38ae…`); текстовых конфликтов не было, сводка матрицы исправлена amend'ом внутри merge-коммита (первоначальный авто-merge `cb9cf325…` заменён): libSQL прямая 14→43 / не сопоставлено 46→17, Всего 533→562 / 122→93 (MariaDB +9 и ClickHouse +14 сохранены, libSQL +29); diff vs базы: 18 файлов (тесты + матрица), `src/**` — 0
- integration merged #620 (evidence `.pdca/1.2.3-tests/rv1/items/collection-merge620/`): build `tests/nextorm.libsql.integration.tests` один раз capped exit 0, 0 Warning(s)/0 Error(s); live на свежем sqld драйвера `http://127.0.0.1:18082` (env только в подпроцесс), --no-build, exact-список readme (36 фильтров: shared 7 + inherited 24 + прямые 5), под run.lock, `-reporter json`: exit 0, started 38, passed 38, failed 0, skipped 0 (кейсов по группам: shared 7, inherited 24, direct 7 incl. теория QLN-001×3); DLL sha неизменна
- ready-to-close теперь: #620, #622, #624; общий исход коллекции остаётся **incomplete** (остальные блокеры прежние: #621 live sqld, #623 PIN-001 Pomelo9/EF10, #625 QLN-003 Join, #626 Mongo/PEX/DI, #627 QCC-002-ODATA); GitHub issues в этом запуске не закрывались, push не было, статус-файлы не закоммичены

## Original task

> pdca открытые задачи в 1.2.3 tests автономно автокомит в отдельном ворктри

Дословно поставленных пользователем критериев приёмки нет (см. §PLAN record r1); критерии C-620…C-627 и общие критерии выведены в PLAN из неизменённой задачи и supplied facts primary.

## PLAN record

### r1

Immutable reference: полный исходный отчёт pdca-planner записан ниже дословно, без изменений; planner session: `ses_d61954877ffevJpAiABYTMmwJ7`. Отчёт записан как получен, включая опечатку «LINd» в строке C-626 и последующее собственное исправление planner с символом ¶, — молча не исправлено.

# Результат PLAN

## Форма, специализация и область

- **Форма:** `collection`
- **Специализация:** `pdca-dotnet` (`coder+.NET`, наследуется от `pdca-coder`).
- **Проектный оверлей:** `nextorm-pdca`, применимый в части, не противоречащей замороженной ниже Git-политике этого запуска.
- Пользователь специально форму или оверлей не называл; решение принято по фактам брифа.
- **Обоснование формы:** это не один bounded цикл и не одна реализация, а явный список независимых пользовательских целей: открытые issue #620–#627 milestone 1.2.3 (#33), всего 145 заявленных в заголовках пар. Области целей непересекающиеся по провайдерам/подсистемам (libSQL, MariaDB, ClickHouse, PostgreSQL/SQL Server/MySQL, MongoDB/Valkey, OData/file/in-memory), каждая цель может быть принята и закоммичена отдельно. Известный выход (добавленные тесты) не устанавливает известный метод по каждому провайдеру, поэтому один `cycle` не обоснован; при этом именно список независимых целей соответствует `collection`, а не декомпозиции одной реализации.
- **Область сбора:** только цели #620, #621, #622, #623, #624, #625, #626, #627. План не содержит декомпозиции на шаги реализации; внутреннее устройство пунктов определяется контрактом формы и-bullet DO на уровне пункта.

## Запрошенный и поставляемый результат

- **Исходная задача дословно:**

  > pdca открытые задачи в 1.2.3 tests автономно автокомит в отдельном ворктри

- **Дословно поставленных пользователем критериев приёмки нет.** Все критерии ниже помечены как выведенные из неизменённой задачи и фактов/ограничений брифа либо как непосредственно отражённые требования брифа.
- **Запрошенный результат:** автономно выполнить открытые тестовые задачи milestone 1.2.3 и автокоммитить результат в отдельном ворктри.
- **Поставляемый результат:** в ворктри `/home/alex/sources/nextorm-worktrees/pdca-1.2.3-tests-627`, ветка `pdca/1.2.3-tests-autonomous`, локальные коммиты с тестами, закрывающими gap-пары по #620–#627, записи приёмки по пунктам и, в ACT, записи ready-to-close по завершённым issue без фактического закрытия issue.

## Приёмка

### Единица, популяция и порог

- Единица измерения — **пара**, определённая в теле соответствующего issue; PLAN определение пар не выдумывает и не перечисляет пары по телам, которых ему не передавали.
- Популяция заморожена по supplied facts primary от 2026-12-22: #620 — 29, #621 — 17, #622 — 9, #623 — 16, #624 — 14, #625 — 26, #626 — 16, #627 — 18; итого 145 пар.
- Целевое условие сбора: покрыты все пары каждого issue (145/145 по спискам тел при совпадении счётчиков заголовков и тел). Исключений PLAN не добавляет. Расхождение счётчика заголовка и списка тела — не молчаливый переподсчёт, а стоп-условие соответствующего пункта.
- Частичное покрытие пункта не засчитывает ни критерий пункта, ни сбор целиком.

### Критерии по пунктам

Общее для C-620…C-627 feasibility-основание: тело issue доступно как внешний источник по ID; коммиты ветки и сохраняемые записи приёмки/evidence достижимы в ворктри; перечень пар в записи/артефактах пункта позволяет различить «пара покрыта и тест проходит в относящихся к ней условиях» от «пара отсутствует или тест не проходит».

| ID и источник | Наблюдаемый результат | Артефакт доказательства |
|---|---|---|
| **C-620** — выведено из задачи и supplied fact #620 | Для каждой из 29 пар libSQL QueryCommand из тела #620 в кандидатной ветке есть соответствующие добавленные тесты, успешно проходящие в относящихся к ним условиях; прежние тесты не ослаблены. | Коммиты пункта в ветке; запись приёмки и evidence пункта в `.pdca/status/**`, `.pdca/<task>/rv<k>/**`. |
| **C-621** — выведено; #621 | Для каждой из 17 пар libSQL DML/context/diagnostics/extensions из тела #621 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-622** — выведено; #622 | Для каждой из 9 пар MariaDB query/read из тела #622 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-623** — выведено; #623 | Для каждой из 16 пар MariaDB context/routing/diagnostics/command из тела #623 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-624** — выведено; #624 | Для каждой из 14 пар ClickHouse implemented-feature из тела #624 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-625** — выведено; #625 | Для каждой из 26 пар PostgreSQL/SQL Server/MySQL LINQ/infrastructure из тела #625 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-626** — выведено; #626 | Для каждой из 16 пар MongoDB/Valkey context/streaming/LINd/extensions из тела #626 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |
| **C-627** — выведено; #627 | Для каждой из 18 пар OData/file/in-memory implemented-feature из тела #627 — то же наблюдаемое состояние. | Коммиты пункта; запись приёмки/evidence пункта. |

Во всех строках выше под потоком стоит ¶ «LINQ» для #626: MongoDB/Valkey context/streaming/LINQ/extensions.

| ID и источник | Наблюдаемый результат | Артефакт доказательства и feasibility |
|---|---|---|
| **C-COMPAT** — выведено из backward-compatible ограничения брифа | Ни один существовавший на старте тест не изменён, не удалён и не ослаблен; изменения относительно базы старта только добавляют тесты. База старта: `1.2.3 @ 79c26304`, ворктри на handoff чист. | История коммитов ветки относительно базы и запись приёмки; достижимо локально, отсутствие/наличие изменений прежних тестов различимо по содержимому коммитов. |
| **C-COMMIT** — выведено из «автокомит в отдельном ворктри» | Каждый принятый пункт к моменту завершения сбора зафиксирован локальным коммитом в ветке `pdca/1.2.3-tests-autonomous` в заданном ворктри (либо в collection group/item worktree только если это прямо требует загруженный контракт формы). | Локальная история ветки и статус-записи; незакоммиченное принятое изменение различимо от закоммиченного. |
| **C-GIT-NEG** — непосредственно отражённое ограничение брифа | В этом запуске нет push, нет merge в `main`/`1.2.3`, нет закрытия issue на GitHub, а основной checkout `/home/alex/sources/nextorm` не затронут. | Финальные статус/ACT-записи и доступное наблюдаемое состояние ветки, репозитория и issue; каждое запрещённое действие было бы отдельным наблюдаемым событием, отсутствующим при успехе. |
| **C-ACT** — непосредственно отражённое ограничение брифа | Для каждого завершённого issue в ACT/статусе записано ready-to-close; для пропущенного/незавершённого — Notice; ложного утверждения «issue закрыт» нет. | Итоговые статус/ACT-записи; их содержимое прямо различает ready-to-close, Notice и отсутствие записи. |

## Ограничения

### Git-политика заморожена раздельно

- **Commit разрешён** только локально в этом ворктри/ветке `pdca/1.2.3-tests-autonomous` и, только если контракт формы `collection` прямо потребует, в её group/item worktrees. Источник разрешения: явный запрос пользователя «автокомит в отдельном ворктри».
- **Push запрещён.** Merge в `main` и в `1.2.3` в этом запуске запрещён. Единственное допустимое исключение — прямо разрешённый контрактом формы merge group → текущая ветка сбора; merge в `main`/`1.2.3` исключением не является.
- **Закрытие GitHub issue в этом запуске не выполняется**, несмотря на текст оверлея `nextorm-pdca` об автономном закрытии: более строгое ограничение primary по онлайн-публикации для этого запуска его переопределяет. Вместо закрытия — C-ACT выше.
- Все записи только в заданном ворктри: `.pdca/status/**`, `.pdca/<task>/rv<k>/**` и продуктовая область этого ворктри. Основной checkout не трогать.
- Для каждого действия выше источник, назначение и срок следуют из настоящего замороженного раздела; пользователь результат увидит локально и сам решает push/закрытие вне этого запуска.

### Совместимость и сохранность тестов

- Режим: `backward-compatible` по умолчанию.
- Существующие тесты на старте не менять, не удалять и не ослаблять; добавление новых тестов — предмет задачи.
- Согласия на `non-backward-compatible` не дано; его может дать только пользователь.
- Если пункт недостижим без изменения существующего теста вне явного согласия — стоп-маршрут DO→ACT с точным требуемым решением, а не молчаливая правка теста.

### Проект и хост

- Сборка/тесты только через `python3 tools/dotnet-capped.py` от корня репозитория для build-capable `dotnet`-команд; `TreatWarningsAsErrors=true`, итог — 0 Warning(s), 0 Error(s) от изменений.
- Только FluentAssertions; `Xunit.Assert` — только Skip-примитивы `Assert.Skip/SkipUnless/SkipWhen`.
- После каждой правки сохранять CRLF (`perl -pi -e 's/\r?\n/\r\n/g' <file>`); версии пакетов только через `Directory.Packages.props`; папки не более 10 файлов.
- Размещение unit/integration — по `AGENTS.md` и `.opencode/skills/running-integration-tests/SKILL.md`: интеграционному тесту нужен живой провайдер; недоступный обязательный провайдер не является доказательством успеха.
- DocFX не запускать.
- Секции хостовых dotnet-test-скиллов из pack `~/.config/opencode/skills-deepseek/{dotnet-xunit,dotnet-testing-strategy,dotnet-test-quality,dotnet-integration-testing,testcontainers,snapshot-testing}/SKILL.md` передаются DO/CHECK только применимыми частями, не целыми файлами по умолчанию. Это ограничение доставки в DO/CHECK, а не выбранный PLAN метод проверки.
- До старта DO драйвер должен по base §Preflight подтвердить независимость CHECK (разные модели либо та же модель с заведомо различным усилием) по фактическим привязкам хоста; каталог имён ролей таким подтверждением не является. PLAN эту независимость не сертифицирует.

### Допущения, риски и незакрытые пробелы

- Допущение: тела #620–#627 содержат списки пар, подразумеваемые счётчиками в заголовках из supplied facts. PLAN их не читал и не воспроизводит; расхождение или отсутствие определимого списка — стоп пункта.
- Риск: пары по провайдерам могут оказаться связанными через общий код ядра; тогда затронутый пункт останавливается на перепланирование/решение, а не молча меняет область другого пункта.
- Риск: для интеграционных пунктов могут быть недоступны/перегружены нужные `wslc`-провайдеры; недоступность фиксируется как незавершённость соответствующего пункта, а не как успех.
- Риск: отдельная пара может потребовать продуктового исправления или изменения публичного поведения сверх того, что прямо следует из тела issue и настоящего контракта; такое разрешение PLAN не предполагает.
- Незакрытый пробел именно на входе PLAN: точные списки пар и любые исключения внутри тел issue. Это не меняет форму, область сбора (#620–#627) и порог, но любой пункт без определимой области останавливается до своей приёмки.

## Стоп-условия

- **Успех сбора:** C-620…C-627, C-COMPAT, C-COMMIT, C-GIT-NEG и C-ACT выполнены; результат не заявляется `done` без приёмки сбора целиком.
- **Стоп пункта:** тело issue не даёт определимого списка пар или счётчики заголовка/тела расходятся; для пары нужно изменить/ослабить существующий тест или публичное поведение без согласия; нужен обязательный провайдер, которого нет; требуется действие вне Git-политики выше. Пункт не засчитывается, а причина и точное недостающее решение/факт фиксируются для ACT/перепланирования.
- **Стоп сбора:** любой пункт имеет терминальный стоп, либо действие для продолжения противоречит замороженной Git-политике. Частично принятые пункты не превращают сбор в завершённый.

## Контекст

- Вход: supplied facts primary по `gh` от 2026-12-22 — milestone 1.2.3 #33, открытые #620–#627 и счётчики пар в их заголовках; ворктри уже в `/home/alex/sources/nextorm-worktrees/pdca-1.2.3-tests-627`, ветка `pdca/1.2.3-tests-autonomous`, база `79c26304`, на handoff чисто.
- Это первый PLAN по задаче; содержательной ревизии предыдущего контракта нет.
- Режим автономный; оценка срока в этом контракте не устанавливается.

### r2

**`C-COMPAT` — genuine revision `r=2`, исключение только для #626.** Относительно baseline `79c26304` допустимы только добавления тестов и правки `src` в пределах двух подтверждённых дефектов `nextorm.valkey`, исправление которых явно разрешил владелец: `AggregateProjection` Convert-ключ и storage-path lookup/декодирование. Иные продуктовые правки не допускаются. Для `met` независимый CHECK фиксирует по diff идентифицированного кандидата относительно `79c26304`, что прежние тесты не изменены, не удалены, не отключены и не ослаблены, а все `src`-правки относятся к указанным фиксам. Зелёные прогоны это наблюдение не заменяют.

Для остальных пунктов действует `C-COMPAT` из PLAN `r=1`. Порог `C-626` и состав пар неизменны: **16/16 (7 Mongo + 9 Valkey)**. Вердикт `C-COMPAT — unmet` для `r=1, n=2` сохраняется без зачёта этой попытки.

## Approval record

`not applicable: autonomous mode`

## DO result

`not reached: no DO yet` — в этом ходу только durable-запись entry PLAN; DO не запускался, per-item PLAN не создавались, кандидат отсутствует.

## CHECK record

`not run: entry PLAN only; батч collection ещё не стартовал, per-item CHECK не выполнялся`

## ACT record

- Исход коллекции: **incomplete** — порог 145/145 пар НЕ достигнут. Приняты и влиты только #622 (merge `e1bde13a0b86824e7c01fe760a9937cae60d1c9d`) и #624 (merge `dacf87b02b4b6014273cfce85e838e027d155d07`), HEAD коллекции `dacf87b02b4b6014273cfce85e838e027d155d07`; integration объединённого кандидата: build exit 0 (0 Warning/0 Error), MariaDB 9/9, ClickHouse 18/18 (primary 14/14) — §Merge-barrier record, `.pdca/1.2.3-tests/rv1/items/collection-merge/receipt.md`
- ready-to-close: только #622 и #624 (GitHub issues в этом запуске не закрывались и статусы не менялись — recorded ready-to-close)
- Notice/incomplete #620: анблок — рабочие `sqld` endpoints direct/sync, native live всех 29 пар incl. inherited, baseline и ссылки матрицы
- Notice/incomplete #621: анблок — выделенный пустой сетевой `sqld`, оба live-набора libSQL+PEX с native ID incl. DI и оракул DMP-003, unit-квитанция/baseline/exact-method list/матрица
- Notice/incomplete #623: анблок — EF10-совместимый Pomelo и прямой PIN-001 на живой MariaDB по документированному пути со ссылкой матрицы; иной путь только по принятому PLAN, Oracle-тест не заменяет Pomelo
- Notice/incomplete #625: анблок — разрешённое исправление native Join, снять skip, три live-регрессии PostgreSQL/SQL Server/MySQL с привязкой в матрице
- Notice/incomplete #626: анблок — живой MongoDB (4 пары), позитивный `SPE-001-MONGO` execute и Mongo-привязки, исправление PEX-001/002 Valkey, доказанный DI-путь с живым `GlideClient` для DCX-002; recheck не проводился
- Notice/incomplete #627: анблок — разрешённое исправление OData `case()` red/green + ссылка QCC-002; финальные execution IDs (обе строки теории), XLSX-оракулы QCC/QLN, доказательство освобождения `HttpClient`; recheck2 отложен
- Анблоки выше — по таблице ретроспективы: `.pdca/1.2.3-tests/rv1/act-retrospective-report.md` (§Продуктовые дефекты и Notice для incomplete)
- Продуктовые дефекты (отдельные баги milestone 1.2.3, публикация pending user approval): `QLN-003-NATIVE-REPOSITORY-JOIN-SERVER`, `PEX-VALKEY-SELECTGROUP-CONVERT-KEY`, `QCC-002-ODATA-case-filter-400`; `620-live-evidence-gap`/`621-live-evidence-gap` — пробелы доказательств, `VALKEY-DI-PATH` unverified; `PIN-001-MARIADB-SRC-BRANCH` — исторический ключ уточнён: отсутствие отдельного `MariaDbDataContext` не дефект, блокер — Pomelo 9/EF10 несовместимость и пробел теста до вызова моста
- Процессные дефекты коллекции: `COLL-123-CHECK-HANDOFF-READINESS`, `COLL-123-LANE-RESOURCE-READINESS`, `COLL-123-FROZEN-PROOF-BINDING` — см. §Defect history и `docs/specs/design/1.2.3-tests-pdca-process-defects.md`

## Lessons learned

Ретроспектива pdca-check (ACT, parent-only scope, completion signal в отчёте): `.pdca/1.2.3-tests/rv1/act-retrospective-report.md`

- `COLL-123-CHECK-HANDOFF-READINESS` — диспетчеризовать CHECK только после подтверждённого handoff-пакета (путь, замороженный кандидат, контракт, конечный маркер); отсутствующий пакет — блокер передачи, не исход CHECK.
- `COLL-123-LANE-RESOURCE-READINESS` — логические lanes, тяжёлые сборки и доступ к живым провайдерам планировать раздельно; endpoint и совместимость зависимости фиксировать до дорогой части работы, при блокере сохранять готовую часть без повторов на тех же входах.
- `COLL-123-FROZEN-PROOF-BINDING` — однозначный образец сравнения последовательностей; с кандидатом сохранять связку «пара → актуальный якорь → native execution ID и результат» и сверять сводку матрицы после merge, не перенося результаты по одному лишь имени метода.

## Revision history

2026-12-23T15:06:14Z | r1 → r2 (только #626) | genuine revision C-COMPAT по ruling planner после CHECK recheck r1/n2 (`C-COMPAT — unmet` для r1/n=2 сохранён без зачёта); outgoing attempt identity: item #626 r1/n=2 (candidate e6fdda7c), далее DO VALKEY-DI-PATH round 1 продолжен как r2/n=1; остальные пункты остаются на C-COMPAT r1

## Defect history

- `COLL-123-CHECK-HANDOFF-READINESS` | r1 | spec: `docs/specs/design/1.2.3-tests-pdca-process-defects.md`; ретроспектива: `.pdca/1.2.3-tests/rv1/act-retrospective-report.md`
- `COLL-123-LANE-RESOURCE-READINESS` | r1 | spec: `docs/specs/design/1.2.3-tests-pdca-process-defects.md`; ретроспектива: `.pdca/1.2.3-tests/rv1/act-retrospective-report.md`
- `COLL-123-FROZEN-PROOF-BINDING` | r1 | spec: `docs/specs/design/1.2.3-tests-pdca-process-defects.md`; ретроспектива: `.pdca/1.2.3-tests/rv1/act-retrospective-report.md`
- `PDCA-626-C-COMPAT-SCOPE` | r1/n=2 (CHECK recheck), r2 (ruling) | spec: `docs/specs/design/626-pdca-process-defects.md`; item-статус #626 §PLAN record r2 / §Revision history

Анализ не дублируется (см. spec); продуктовые дефекты здесь не перечисляются — см. §ACT record и item-статусы.

## Changed files

`none` — продуктовые файлы в этом ходу не трогались. Создан только этот статус-файл сбора.

## Git state

- status path: `.pdca/status/collection-1.2.3-tests.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: `1.2.3 @ 79c26304` · branch: `pdca/1.2.3-tests-autonomous` · worktree: `/home/alex/sources/nextorm-worktrees/pdca-1.2.3-tests-627`
- Замороженная Git-политика этого запуска (из §PLAN record r1, по существу дословно): commit разрешён только локально в этом ворктри/ветке `pdca/1.2.3-tests-autonomous` и, только если контракт формы `collection` прямо потребует, в её group/item worktrees; источник разрешения — явный запрос пользователя «автокомит в отдельном ворктри». Push запрещён. Merge в `main` и в `1.2.3` запрещён; единственное допустимое исключение — прямо разрешённый контрактом формы merge group → текущая ветка сбора. Закрытие GitHub issue в этом запуске не выполняется; вместо закрытия — записи ready-to-close в ACT по C-ACT. Основной checkout `/home/alex/sources/nextorm` не трогать; все записи только в заданном ворктри.
- В этом ходу коммитов, push, merge и действий с issue не было.

### Touched-file ledger

`none` — в этом ходу затронут только этот статус-файл сбора; продуктовых файлов не трогали.

## Post-ACT addendum (#621/#625 финалы)

- **#621 финал:** 16/17 `met`; единственный блокер — PEX-002 (sqld 0.24.32 bare HAVING server limitation; skip+unmapped корректны). Кандидат group-621 @c2cc7ef8 в merge-barrier не влит; отдельный баг `621-PEX-GLOBAL-HAVING-LIBSQL` pending одобрения пользователя.
- **#625 финал:** техническое C-625 `met` 26/26 на 96f2f1b0 (включая src product-fix Join eb0a05b1), НО процессуальный STOP/incomplete по ESC-625-R1-N3-COUNTER — матричный коммит являлся фактическим четвёртым DO вне лимита r=1; planner подтвердил отсутствие основания для r=2; group-625 исключена из merge-barrier и НЕ влита в коллекцию, кандидат сохранён; дефект `COLL-123-POSTCHECK-ATTEMPT-DRIFT` — см. `docs/specs/design/1.2.3-tests-pdca-process-defects.md` и `items/625/escalate-counter-review.md`.
- **Owner decision #621 (2026-12-23):** PEX-002 waived владельцем как подтверждённое ограничение sqld 0.24.32 для bare HAVING (прямой контроль: manual verbatim SQL отклонён, GROUP BY+HAVING проходит); отдельный баг `621-PEX-GLOBAL-HAVING-LIBSQL` НЕ подаётся (pending отменён владельцем); кандидат group-621 @c2cc7ef8 не влит, формальный исход пункта остаётся incomplete 16/17, включение в merge-barrier — только отдельным решением владельца.
- **Owner confirmation #625 (2026-12-23):** владелец подтвердил овербаджет по ESC-625-R1-N3-COUNTER; STOP/incomplete стоит, group-625 не влита, кандидат @96f2f1b0 сохранён.
- **Owner decision #623 (2026-12-23):** PIN-001 разблокирован решением владельца — Oracle MySql EF provider путь бриджа поверх MariaDB допустим («ок, это допустимо»; сломан только Pomelo+EF10 upstream: Pomelo 9.0.0 под EF9 несовместим с EF 10.0.12, EF10-релиза Pomelo нет); пара принята по существующему live-доказательству `MariaDbEfBridge623Tests`; кандидат group-623 @5b191a9f сохранён и не влит (merge-barrier — отдельным решением).
- **#627 финал (post-ACT addendum):** status=incomplete, disposition=finalized; group-627 incomplete и НЕ влита в merge-barrier, кандидат @f7ca04b7 сохранён. Причина: матричные якоря/сводка (13/18 корректных якорей; сводка 690/511/35/144 против 690/528/35/127 по строкам), corrective запрещён как четвёртая попытка r=1, ESC-627-R1-N3-COUNTER (дефекта критерия нет, CHECK → ACT incomplete/STOP). При этом поведение 18 сценариев подтверждено (native execution binding), QCC-002-ODATA met (recheck2/recheck3), C-COMPAT met в проверенном scope.
- **Ready-to-close без изменений:** #620/#622/#624.


## Final merge addendum (owner-directed closeout, 2026-12-23)

По прямому указанию владельца («оставшиеся задачи вливай в коллекцию и начиная закрытие коллекции») локально в ветку сбора `pdca/1.2.3-tests-autonomous` влиты только #621, #623, #626 (merge --no-ff, в порядке 621 → 623 → 626, после каждой — матричная сверка и интеграционная проверка на объединённом HEAD; без push, без merge в main, GitHub-issues не закрывались):

- #621: merge `fdaec1a6ba51af7b49eb6e0fb654c468d9ede0ec` (group-621 @c2cc7ef8, PEX-002 waived владельцем как подтверждённое ограничение sqld). Конфликт только в libsql readme — разрешён union списков #620+#621 (dedupe PreparedCommand); матрица автослилась union-ом строк (libSQL direct 43→59, unmapped 17→1), summary пересчитана скриптом. Интеграция на объединённом HEAD: capped builds exit 0 0W/0E; LibSqlDirectLive+Query exit 0 **10/10**; extensions PEX exit 0 **11 passed + 2 skipped** (`621-PEX-GLOBAL-HAVING-LIBSQL`); sqld (порт 18086, свежая data-dir, env только в подпроцессе) остановлен. Первая попытка с форматом env `http://…` упала exit 2 по формату connection string; исправлено на форму `Data Source=…`, перепрогон зелёный (запись в merge-логе).
- #623: merge `92791589dfee872a54375856f34cedd20484209d` (group-623 @5b191a9f, PIN-001 принят владельцем по Oracle-пути). Автослияние; summary MariaDB в ветке группы отставала от строк (direct 63 при фактических 79) — пересчитана скриптом внутри merge-коммита. Интеграция: capped builds exit 0 0W/0E; PIN-001 `MariaDbEfBridge623Tests` live exit 0 **1/1** на персистентной MariaDB (conn собран в памяти из контейнера, секрет в evidence не писал).
- #626: merge `db39754329b9a923ee9514d15a558616a15a57f9` (group-626 @7c271a2a, accepted recheck3). Конфликт только в матрице — union из 16 строк #626 (7 Mongo + 9 Valkey, прежние mapped-строки сохранены), summary пересчитана скриптом. Интеграция: capped builds exit 0 0W/0E (3 проекта); MongoFeaturePairTests exit 0 **7/7**, ValkeyFeaturePairTests exit 0 **8/8**, Valkey live (SelectGroup×2 + DCX-002 + AggregateHaving) exit 0 **4/4**; контейнеры `nextorm-mongo-merge`/`nextorm-valkey-merge` удалены.

Ранее влитые merge-хэши коллекции: #622 `e1bde13a0b86824e7c01fe760a9937cae60d1c9d`, #624 `dacf87b02b4b6014273cfce85e838e027d155d07`, #620 `40051019c20dc0248d97d11c0a2d3f4c343de267`.

**ready-to-close: #620, #621, #622, #623, #624, #626.** НЕ влиты: #625 (STOP по эскалации overbudget ESC-625; кандидат group-625 @96f2f1b0 сохранён в своём worktree, не тронут) и #627 (STOP по матричным якорям ESC-627; кандидат @f7ca04b7 сохранён, не тронут). Исход коллекции остаётся **incomplete**.

Финальная сводка матрицы объединённого дерева (скрипт `items/collection-merge-final/check_matrix.py` по фактическим строкам, инвариант 690): **всего 690, direct 610, partial 35, unmapped 45**; по секциям пишущих групп: MongoDB 19/19/0/0, Valkey 21/20/1/0, MariaDB 85/79/6/0, libSQL 62/59/2/1 (единственный unmapped — waived PEX-002-LIBSQL). Финальный HEAD коллекции: `db39754329b9a923ee9514d15a558616a15a57f9`. Evidence: `.pdca/1.2.3-tests/rv1/items/collection-merge-final/` (merge-логи, matrix-check per step, integration logs, cleanup, receipt.md).


## Final merge addendum #625 (owner budget, 2026-12-23)

#625 влита в коллекцию `pdca/1.2.3-tests-autonomous` merge-коммитом `ba4b0679543b568f023c05b6e3059821f78ff636` по явному бюджету владельца: владелец 2026-12-23 заявил «я же дал бюджет на 625!» (ранее: разрешение на product-fix «#625 - исправляй ошибку» и «по 625 подтверждаю овербаджет»). Экспертная эскалация ESC-625-R1-N3-COUNTER не могла разрешить попытку сама; бюджет владельца — полномочие владельца, снимающее процедурный STOP для фактического четвёртого DO (96f2f1b09ac5a367c9df972dbded2ba79b2a7de1). Процессный дефект COLL-123-POSTCHECK-ATTEMPT-DRIFT в истории сохраняется; технический met 26/26.

Конфликт только в матрице: union всех mapped-строк group-625 (26 строк PG/MSSQL/MySQL — не только QLN-003×3: в собственной сводке группы PG 90/0, MSSQL 88/0, MySQL 79/0, и объединённое дерево совпало с ней точно), summary пересчитана скриптом по фактическим строкам. Финальная сводка объединённого дерева: **всего 690, direct 636, partial 35, unmapped 19** (инвариант 690 соблюдён; PG 94=90+4+0, MSSQL 91=88+3+0, MySQL 83=79+4+0).

Интеграция на объединённом HEAD: capped build nextorm.integration.tests exit 0 0W/0E; live полные I625 классы --no-build под run.lock (соединения приватно из wslc inspect, значения не в evidence): Postgres625LiveTests exit 0 **8/8**, SqlServer625LiveTests exit 0 **10/10**, MySql625LiveTests exit 0 **9/9**, SQLite `JoinBetweenRepositoriesMatchesControl` exit 0 **1/1**. Evidence: `.pdca/1.2.3-tests/rv1/items/collection-merge-final/merge-625/`.

**ready-to-close теперь: #620, #621, #622, #623, #624, #625, #626.** Не влита только #627 (STOP по эскалации ESC-627, кандидат group-627 @f7ca04b7 сохранён в своём worktree, не тронут). Исход коллекции остаётся **incomplete** только из-за #627. Без push, без merge в main, GitHub-issues не закрывались.


## Final closeout addendum (2026-12-23)

#627 влита в коллекцию merge-коммитом `198af6efc2b99a4077e057495bb144aa8acb860c` (group-627 @87e8fa0a1b72845ad44f4c9019a861b30a59f33a, accepted recheck4: якоря met 18/18, сводка группы met 690/528/35/127, C-627 met; finding C-627-MATRIX-ANCHORS-SUMMARY закрыт). STOP на f7ca04b7 и история n=1..3 сохранены; процедурный барьер снят разрешением владельца только на матричный corrective (фактический четвёртый DO в N=1/r1). Конфликт только в матрице: union 18 строк #627 (OData 6, FILE 4, MEM 8) без потери строк других групп, summary пересчитана скриптом по фактическим строкам объединённого дерева. Интеграция на объединённом HEAD: capped build nextorm.core.tests exit 0 0W/0E; WebProviderFeature627Tests exit 0 **7/7** (локальный OData-сервис), FileProviderFeature627Tests exit 0 **6/6** (обе XLSX-строки исполнены). Evidence: `.pdca/1.2.3-tests/rv1/items/collection-merge-final/merge-627/`.

**Влиты все восемь групп:** #620 merge `40051019c20dc0248d97d11c0a2d3f4c343de267`, #621 `fdaec1a6ba51af7b49eb6e0fb654c468d9ede0ec`, #622 `e1bde13a0b86824e7c01fe760a9937cae60d1c9d`, #623 `92791589dfee872a54375856f34cedd20484209d`, #624 `dacf87b02b4b6014273cfce85e838e027d155d07`, #625 `ba4b0679543b568f023c05b6e3059821f78ff636`, #626 `db39754329b9a923ee9514d15a558616a15a57f9`, #627 `198af6efc2b99a4077e057495bb144aa8acb860c`.

**ready-to-close = #620–#627 (все восемь).** Единственная unmapped пара объединённой матрицы — PEX-002-LIBSQL, waived владельцем как ограничение sqld bare HAVING (отдельного теста/ссылки нет, дефект-ключ 621-PEX-GLOBAL-HAVING-LIBSQL сохранён в истории #621). Финальная сводка матрицы объединённого дерева (скрипт по фактическим строкам, инвариант 690): **всего 690, direct 654, partial 35, unmapped 1**; финальные HEAD коллекции: `198af6efc2b99a4077e057495bb144aa8acb860c`.

Исход коллекции: **`complete`** (все пункты влиты и приняты либо waived решением владельца; процедурные STOP #625/#627 сняты бюджетами владельца с сохранением историй). Без push, без merge в main/1.2.3, GitHub-issues не закрывались.

## Progress log

2026-12-22T15:43:47Z | PLAN | revision r1 | attempt n=0 | plan ready — entry collection PLAN записан дословно (form=collection, planner session ses_d61954877ffevJpAiABYTMmwJ7, пункты #620–#627 pending/plan_state=pending/form=TBD); per-item PLAN и DO не запускались | .pdca/status/collection-1.2.3-tests.md
2026-12-22T15:45:21Z | PLAN | revision r1 | attempt n=0 | preparation fact persistence — сырой gh JSON #620–#627 и pairs.txt сохранены в rv1/issues/; счётчики тел совпали с заголовками (29/17/9/16/14/26/16/18, итого 145); per-item PLAN/DO не запускались | .pdca/1.2.3-tests/rv1/issues/
2026-12-22T15:49:50Z | PLAN | revision r1 | attempt n=0 | per-item PLAN ready — статус-файлы созданы для #620, #621, #622, #624, #625, #626, #627 (plan_state=ready, r1, form=cycle, cycle_id 1-7 соотв.); #623 form clarification pending, scheduler не запущен | .pdca/status/1.2.3-tests-620-1.md
2026-12-22T15:50:44Z | PLAN | revision r1 | attempt n=0 | per-item PLAN ready — статус-файл создан для #623 (plan_state=ready, r1, form=cycle, cycle_id=8); per-item PLAN ready 8/8 (ALL-barrier по готовности планов достигнут), scheduler PLAN не запущен | .pdca/status/1.2.3-tests-623-1.md
2026-12-22T15:55:01Z | PLAN | revision r1 | attempt n=0 | schedule persisted — scheduler PLAN ses_d618cc2fdffeIuNBqEoljPZ01F (Git mode, 8 одноэлементных групп, revision vector r1, waves group-620..623/group-624..627, DAG без рёбер) записан в §Current state и §Scheduler record; полный отчёт у драйвера | .pdca/status/collection-1.2.3-tests.md
2026-12-22T15:55:01Z | DO | revision r1 | attempt n=0 | groups allocated — созданы 8 group worktrees group-620..group-627 от 79c26304 (HEAD=79c26304f2d10ed120301eca62cdf5bf2cbc8665, ветки collection/1.2.3-tests/group-<n>, каждое дерево чисто); продуктовых правок и коммитов нет | .pdca/1.2.3-tests/rv1/groups_create.log
2026-12-22T17:08:47Z | DO | revision r1 | attempt n=0 | GitHub native status started — по указанию пользователя «для взятых в работу задач поставь через graphql category.key=started» для активных лейнов волны 1 (#620, #621, #622, #623) применена мутация GraphQL setIssueStatus(statusId:"IS_kgAE") (нативный PlanningStatus «In progress», category.key=started; before все Backlog IS_kgAC; after read-back все OPEN/In progress/started/IS_kgAE); волна 2 (#624, #625, #626, #627) не переводилась (лейны не стартовали) | .pdca/status/collection-1.2.3-tests.md
2026-12-23T04:43:25Z | DO | revision r1 | attempt n=0 | GitHub native status started wave2 — по указанию пользователя «для взятых в работу задач поставь через graphql category.key=started» для волны 2 (#624, #625, #626, #627) применена мутация GraphQL setIssueStatus(IS_kgAE) (before все Backlog IS_kgAC; after read-back все OPEN/In progress/started/IS_kgAE); промежуточный итог волны 1: #622 accepted/complete для merge-barrier (recheck записан в item-статус), #620/#621 incomplete (live без sqld), #623 recheck2 pending | .pdca/status/collection-1.2.3-tests.md
2026-12-23T07:17:12Z | DO | revision r1 | attempt n=0 | merge-barrier — preflight: HEAD 79c26304, dirty tracked нет (только untracked .pdca/status/*.md); влиты только принятые: #622 group-622 @cb6d2878 → merge --no-ff e1bde13a0b86824e7c01fe760a9937cae60d1c9d (без конфликтов), #624 group-624 @e220362f → merge --no-ff dacf87b02b4b6014273cfce85e838e027d155d07 (auto-merge матрицы без текстовых конфликтов; сводка исправлена внутри merge-коммита: ClickHouse 71/0, Всего 533/122); не влиты #620/#621/#623/#625/#626/#627; HEAD dacf87b0, diff 79c26304..HEAD 15 файлов (6+8 тестов и матрица), src/** 0; push нет, статус/evidence не закоммичены | .pdca/1.2.3-tests/rv1/items/collection-merge/receipt.md
2026-12-23T07:17:12Z | DO | revision r1 | attempt n=0 | integration merged — build tests/nextorm.integration.tests capped exit 0 (0 Warning(s)/0 Error(s)); merged run --no-build под flock: MariaDB #622 exit 0, 9 passed/0 failed/0 skipped, native 9/9; ClickHouse #624 exit 0, 18 passed/0 failed/0 skipped (primary 14/14, secondary 4/4, fail names нет), native 18/18; DLL sha неизменна; secret-scan: Maria raw password-value=26→***, Password= в сохранённых логах 0, ClickHouse 0/0 | .pdca/1.2.3-tests/rv1/items/collection-merge/receipt.md
2026-12-23T07:18:14Z | ACT | revision r1 | attempt n=0 | ACT preparation — retrospective handoff published (transport only): полный §Retrospective из act.md дословно + ## Cycle brief (mode: retrospective, фактические входы по пунктам/defect keys/counters); read-back подтверждён (маркер последней строкой, секция подстрокой содержится); sha256 eeeb1a9a364c73d50fb835072d83a7a8f9aaebbc78d872283611172b3b6cfd60; ACT остаётся открытым до принятого retrospective-отчёта pdca-check | .pdca/1.2.3-tests/rv1/act-retrospective-handoff.md
2026-12-23T07:20:32Z | ACT | revision r1 | attempt n=0 | ACT closed (retrospective completed по сигналу pdca-check, отчёт сохранён дословно перед completed) — outcome incomplete: порог 145/145 не достигнут; приняты/влиты #622+#624 (HEAD dacf87b02b4b6014273cfce85e838e027d155d07), ready-to-close только #622/#624, Notice/incomplete #620/#621/#623/#625/#626/#627; процессные ключи COLL-123-* в spec; GitHub issues OPEN/started не закрывались, push не было | .pdca/1.2.3-tests/rv1/act-retrospective-report.md
2026-12-23T08:47:08Z | ACT | revision r1 | attempt n=0 | post-ACT merge #620 — preflight tracked dirty пуст; принят recheck2 C-620, merge --no-ff group-620 @95ad38ae (тесты 7e3a37d2 + матрица 29 строк) → 40051019c20dc0248d97d11c0a2d3f4c343de267 (без текстовых конфликтов; сводка amend'ом внутри merge: libSQL 43/17, Всего 562/93); diff vs базы 18 файлов, src/** 0; HEAD 40051019; push/GitHub нет, статус не закоммичен | .pdca/1.2.3-tests/rv1/items/collection-merge620/run.json
2026-12-23T08:47:08Z | ACT | revision r1 | attempt n=0 | post-ACT integration merged #620 — build tests/nextorm.libsql.integration.tests capped exit 0 (0 Warning(s)/0 Error(s)); live на свежем sqld драйвера http://127.0.0.1:18082 --no-build exact 36 фильтров под run.lock: exit 0, started 38 passed 38 failed 0 skipped 0 (shared 7 + inherited 24 + direct 5 фильтров, кейсов 7+24+7 с теорией QLN-001×3); DLL sha неизменна; ready-to-close теперь #620/#622/#624, исход коллекции остаётся incomplete | .pdca/1.2.3-tests/rv1/items/collection-merge620/run.json
2026-12-23T13:37:51Z | ACT | revision r1 | attempt n=0 | post-ACT addendum #621 final — 16/17 met, единственный блокер PEX-002 (sqld 0.24.32 bare HAVING server limitation, skip+unmapped корректны); кандидат group-621 @c2cc7ef8 не влит в merge-barrier; отдельный баг 621-PEX-GLOBAL-HAVING-LIBSQL pending одобрения пользователя | .pdca/status/collection-1.2.3-tests.md §Post-ACT addendum
2026-12-23T13:37:51Z | ACT | revision r1 | attempt n=0 | post-ACT addendum #625 final — техническое C-625 met 26/26 на 96f2f1b0 (включая src product-fix Join eb0a05b1), но процессуальный STOP incomplete по ESC-625-R1-N3-COUNTER (фактический четвёртый DO вне лимита r=1; planner подтвердил отсутствие основания для r=2); group-625 исключена из merge-barrier и не влита в коллекцию, кандидат сохранён; ready-to-close без изменений #620/#622/#624 | .pdca/1.2.3-tests/rv1/items/625/escalate-counter-review.md
2026-12-23T13:47:03Z | ACT | revision r1 | attempt n=0 | owner decision #621 recorded (2026-12-23): PEX-002 waived владельцем как sqld 0.24.32 server limitation (прямой контроль), отдельный баг не подаётся (pending отменён); кандидат group-621 @c2cc7ef8 не влит, формальный incomplete 16/17 стоит | .pdca/status/collection-1.2.3-tests.md §Post-ACT addendum (#621/#625 финалы)
2026-12-23T13:47:03Z | ACT | revision r1 | attempt n=0 | owner confirmation #625 recorded (2026-12-23): владелец подтвердил овербаджет по ESC-625-R1-N3-COUNTER; STOP/incomplete стоит, group-625 не влита, кандидат @96f2f1b0 сохранён | .pdca/status/1.2.3-tests-625-1.md §ACT record
2026-12-23T13:56:35Z | ACT | revision r1 | attempt n=0 | owner decision #623 recorded (2026-12-23): PIN-001 разблокирован решением владельца (Oracle MySql EF provider путь бриджа поверх MariaDB допустим; Pomelo+EF10 upstream сломан); кандидат group-623 @5b191a9f сохранён и не влит | .pdca/status/collection-1.2.3-tests.md §Post-ACT addendum (#621/#625 финалы)
2026-12-23T15:01:56Z | ACT | revision r1 | attempt n=0 | post-ACT addendum #627 final — status=incomplete, disposition=finalized; group-627 incomplete и не влита (матричные якоря/сводка: 13/18, 690/511/35/144 vs 690/528/35/127; corrective запрещён как четвёртая попытка r=1 по ESC-627-R1-N3-COUNTER); кандидат @f7ca04b7 сохранён; поведение 18 сценариев, QCC-002-ODATA и C-COMPAT met | .pdca/1.2.3-tests/rv1/items/627/escalate-counter-review.md; .pdca/status/1.2.3-tests-627-1.md §ACT record
2026-12-23T15:06:14Z | PLAN | revision r2 (#626 only) | attempt n=0 (collection) | genuine revision C-COMPAT r2 for #626 only per planner ruling after CHECK recheck r1/n=2 (C-COMPAT unmet under r1 preserved without credit); item #626 continues as r2/n=1, other items stay on C-COMPAT r1; threshold 16/16 unchanged | .pdca/status/collection-1.2.3-tests.md §PLAN record r2, docs/specs/design/626-pdca-process-defects.md
2026-12-23T15:50:55Z | ACT | revision r1 | attempt n=0 | final owner-directed merges into collection: #621 fdaec1a6ba51af7b49eb6e0fb654c468d9ede0ec, #623 92791589dfee872a54375856f34cedd20484209d, #626 db39754329b9a923ee9514d15a558616a15a57f9 (in order, integration green each step); ready-to-close #620,#621,#622,#623,#624,#626; #625/#627 NOT merged (STOP escalations, candidates preserved untouched); collection outcome remains incomplete; final HEAD db39754329b9a923ee9514d15a558616a15a57f9; no push, issues not closed | .pdca/1.2.3-tests/rv1/items/collection-merge-final/receipt.md
2026-12-23T16:35:35Z | ACT | revision r1 | attempt n=3 (#625) | #625 merged into collection ba4b0679543b568f023c05b6e3059821f78ff636 under explicit owner budget (2026-12-23); ready-to-close now #620,#621,#622,#623,#624,#625,#626; only #627 not merged (STOP ESC-627, candidate preserved untouched); collection outcome remains incomplete only due to #627; final matrix 690/636/35/19; integration PG8/MSSQL10/MySQL9/SQLite1 green; no push, issues not closed | .pdca/1.2.3-tests/rv1/items/collection-merge-final/merge-625/receipt-625.md
2026-12-23T16:47:01Z | ACT | revision r1 | attempt n=0 (коллекция) | #627 merged 198af6efc2b99a4077e057495bb144aa8acb860c (accepted recheck4); all eight groups now merged (#620 40051019, #621 fdaec1a6, #622 e1bde13a, #623 92791589, #624 dacf87b0, #625 ba4b0679, #626 db397543, #627 198af6efc2b99a4077e057495bb144aa8acb860c); ready-to-close #620-#627 all eight; sole unmapped pair PEX-002-LIBSQL waived by owner (sqld bare-HAVING limitation); final matrix 690/654/35/1; collection outcome complete; no push, issues not closed | .pdca/1.2.3-tests/rv1/items/collection-merge-final/merge-627/receipt-627.md
