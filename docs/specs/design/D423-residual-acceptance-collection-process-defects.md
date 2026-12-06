# D423 — процессные дефекты коллекции `issue-423-residual-acceptance`

## 0. Метаданные

- **Дата:** 2026-12-06.
- **GitHub issue:** #423 — https://github.com/AlexeyShirshov/nextorm/issues/423 (не закрывать; остаётся открытой).
- **Коллекция:** `.pdca/status/collection-issue-423-residual-acceptance.md` — форма `collection`, режим `autonomous`; элементы `t1` (`N=2`, `r=1`, `n=1/3`) и `t2` (`N=1`, `r=1`, `n=3/3`), оба `done`/`finalized` как аудиты.
- **Статус:** внутренняя запись процессных дефектов родительской коллекции; не approved-спецификация, не приёмка продукта и не замена item CHECK/ACT. Принятый интеграционный результат — `accepted`, 2/2 аудита (`report-bd159354…`), для снимка `fddb7b86…`; продукт не принят, P‑05.period `unverified`, #423 открыта.
- **Основание:** project `AGENTS.md` §PDCA: process defects get their own spec; collection planner disposition `report-fa915d4f…` (полный оригинал — §2).
- **Источники:** parent-only retrospective `report-b1b2fffc…` (записан дословно в коллекционном `## Lessons learned`), collection planner disposition `report-fa915d4f…`, collection status и evidence root `.pdca/issue-423-residual-acceptance/rv1/`.
- **Границы:** только процессные дефекты самой коллекции. Продуктовые находки, критерии, счётчики и принятые снимки элементов не переоткрываются и не меняются; skills, продукт, тесты и публичные docs не редактируются. Эта спека внутренняя (`docs/specs/**`); ссылки из публичных docs на неё не добавляются.

## 1. Контекст

Коллекция `issue-423-residual-acceptance` выполняла два независимых остатка приёмки NextORM #423: `t1` (исправление пяти `C-I09-{SS,SQ,MY,MA,CH}-OFF` команд и новый CHECK по T-01–T-04) и `t2` (аудит P-05.period по P05-A1–P05-A4). Оба item-аудита приняты независимыми CHECK и закрыты ACT; интеграционный CHECK `report-bd159354…` принял 2/2 интегрированных аудита для снимка `fddb7b86…`. Продукт не принят: остаток 44 `met` / 123 `unverified` / 1 `unmet`; P‑05.period `unverified`; #423 открыта.

Parent-only retrospective коллекции выявила два процессных дефекта — `C423-HANDOFF-EXACTNESS` и `C423-RECOVERY-RECORD`. Collection planner зарезервировал ровно одну collection-owned внутреннюю спеку `docs/specs/design/D423-residual-acceptance-collection-process-defects.md` и потребовал провести существующий независимый интеграционный CHECK по интегрированному дереву уже после добавления спеки, до финального ACT-коммита и закрытия. Эта спека фиксирует оба дефекта; она не переоткрывает item-результаты, не меняет цели, footprints, принятые снимки, критерии и счётчики.

## 2. Planner disposition (verbatim, pinned)

- **Pinned:** `{"path":".pdca/issue-423-residual-acceptance/rv1/report-fa915d4f8fafa38100c7cec4e253e331e60543a30c3c50a0118ede6dca3c2bb2.md","sha256":"fa915d4f8fafa38100c7cec4e253e331e60543a30c3c50a0118ede6dca3c2bb2"}`
- **Source:** exact host session `ses_db5866e10ffeqYU35EN2JVuiTq`, latest completed turn; captured unchanged with `report_ref.py opencode` and re-verified with `verify`. Это disposition, а не более раннее расписание (`report-ab52fd8b…`) и не его admission-уточнение (`report-064fc3f2…`).
- **Full original (verbatim, 2730 bytes):**

````text
## Collection ACT — parent-only closeout

**Proceed with one collection-owned internal spec:** `docs/specs/design/D423-residual-acceptance-collection-process-defects.md`. The parent collection executor owns it. This is a closeout write reservation on the existing authorized worktree and branch, not a third item or an expansion of either item’s docs footprint.

In `.pdca/status/collection-issue-423-residual-acceptance.md`, add each defect key and a link to the spec under `#### Defect history`; keep the analysis in the spec. Preserve the pinned schedule, clarification, audit snapshots, and reports. Any new parent evidence is append-only in the existing collection evidence area. The existing `#423` ACT-only commit authorization covers the new spec and eligible collection status changes, not evidence or unrelated changes.

### Defects to record

- **`C423-HANDOFF-EXACTNESS` — cause established.** The first integration handoff mislabeled an abbreviated SHA in `P05-A1` as a byte-for-byte PLAN copy. CHECK stopped without a verdict and needed a corrected handoff; the candidate, PLAN, and counters did not change. Prevention: pass the criterion ID and exact pinned PLAN reference; use abbreviated SHAs only as pointers. Evidence: `report-beb38f48…:1–5`, `report-bd159354…:3,18`.
- **`C423-RECOVERY-RECORD` — root cause unknown.** The second recovery found no journal entry for the reported lint. Lint was then recorded with its actual time and `exit 0`; the executor read back `N=1, r=1, n=3`, with no repeat item DO. The interruptions are context, not proof of why the entry was missing or of a skill defect. Prevention: distinguish completed work from persisted results when resuming; do not repeat item work just to repair a missing record. Evidence: collection status lines 103 and 113.

### Final-verification routing

**Yes: the existing independent collection final verification must cover the integrated tree after the spec is added, before final ACT commit and closure.** Preserve `report-bd159354…` as the accepted 2/2 audit evidence for the earlier snapshot; do not represent it as verification of the post-spec tree. Route only the updated parent candidate to the existing gate. CHECK decides what evidence carries forward and how to verify it within the binding prohibitions.

If the parent cannot reserve the new path without overwriting unrelated work, or cannot satisfy the independent final gate within current permissions, leave ACT open and report the exact blocker. Do not reopen either item, change goals, criteria, or counters, edit skills or public docs, or take any forbidden action. This disposition records process defects; it does not accept `P-05.period` on the user’s behalf.
````

## 3. Parent retrospective (pinned)

- **Pinned:** `{"path":".pdca/issue-423-residual-acceptance/rv1/report-b1b2fffce2cb91755e216ad5176446dd936e53d072edfb6aaec774c28cebe66a.md","sha256":"b1b2fffce2cb91755e216ad5176446dd936e53d072edfb6aaec774c28cebe66a"}`
- **Source:** exact host session `ses_db5121132ffe9IlZukm5pL9Kyn`, completed assistant message `msg_24aee192c001VD1g3G2vQ4fcc0` (`finish: stop`); terminal idle `msg_24aee5ed9001qVMhAPrbmR6lFX` (`outcome: succeeded`); `report_ref.py opencode` + `verify`; 3023 байта, 9 строк.
- **Recorded:** дословно один раз в коллекционном `## Lessons learned`; ниже — релевантные дефектам фрагменты дословно. Ретроспектива не создаёт нового вердикта, критерия, счётчика, попытки или проверки.

````text
1. **`C423-HANDOFF-EXACTNESS` — передача критериев.** В первом интеграционном пакете сокращённый SHA в `P05-A1` был назван побайтовой копией PLAN. Из-за неверной маркировки CHECK остановился без вердикта и потребовал новой квитанции. Исправления ссылки и выдержки оказалось достаточно: кандидат, PLAN и счётчики не менялись. **Урок:** передавать ID критерия и точную ссылку на строки закреплённого PLAN; сокращённый SHA использовать только как указатель, не как дословную цитату. Основание: `report-beb38f48…:1–5`, `report-bd159354…:3,18`.

2. **`C423-RECOVERY-RECORD` — учёт после прерывания.** После двух остановок исполнителя по лимиту шагов пришлось сверять запись коллекции с сохранённым состоянием `t2`. При втором восстановлении заявленной записи о lint не оказалось в журнале. Исполнитель провёл lint с фактическим временем (`exit 0`) и считал счётчики обратно: `N=1, r=1, n=3`. Повторных DO не потребовалось. **Урок:** при возобновлении отдельно устанавливать, какая работа уже завершена и какой результат действительно записан; если не хватает только записи, не повторять работу элемента. Основание: `.pdca/status/collection-issue-423-residual-acceptance.md:103,113`. Причина отсутствия строки не установлена; сам лимит шагов не доказывает дефект инструкции.
````

Пределы (дословно): «Причина отсутствия строки не установлена; сам лимит шагов не доказывает дефект инструкции.»; «Выводы относятся к передаче и учёту в этой коллекции, а не к качеству продукта или дочерним ретроспективам. Данных о системном дефекте текста навыка нет.»

## 4. Дефекты

### `C423-HANDOFF-EXACTNESS` — сокращённый SHA выдан за побайтовую копию PLAN

- **Стабильный ключ:** `C423-HANDOFF-EXACTNESS`.
- **Симптом:** в первом интеграционном пакете `check-50391dd4…md` блок t2 `P05-A1` был объявлен побайтово идентичным закреплённому PLAN, но содержал сокращённый SHA `41feda3…`. CHECK остановился без вердикта и потребовал новой квитанции; повторные аудиты, сбор доказательств, изменение счётчиков и ревизия PLAN не потребовались.
- **Корень (установлен):** квитанция воспроизвела критерий сокращённой формой и назвала её дословной копией, не сверив байты с закреплённым PLAN. В сохранённом PLAN `report-a2062772…md:24` стоит полный SHA `41feda38462087ec35020184c3c845f0edf8b0cd`; в `check-50391dd4…md:347–350` — сокращение `41feda3…`. Это ошибка передачи, не дефект PLAN или аудита.
- **Эффект на попытки/циклы:** интеграционный CHECK приостановлен до вердикта; исправлена только передача — новая квитанция `check-24d2e249…md` и бриф `integration-check-brief-2.md`. Кандидат, PLAN, критерии и счётчики не менялись; попытка не расходовалась, ревизия не вводилась. Последующий интеграционный CHECK `report-bd159354…` — `accepted` 2/2 аудита; прежняя ошибка передачи `refuted`.
- **Указатели:** `report-beb38f48…md:1–5` (полный отчёт паузы; строка 3 — `check-50391dd4…md:347–350`, `report-a2062772…md:24`, `report-7a106959…md:1–3`; строка 5 — маршрут исправления); `report-bd159354…md:3,18` (принятый CHECK: соответствие сохранённому PLAN и `refuted` прежней ошибки); `check-50391dd4…md:347–350` (дефектная квитанция); `check-24d2e249…md` (исправленная квитанция); `integration-check-brief-2.md:94–113` (точная ссылка на `report-a2062772…md:18–27` и дословная выдержка строк 22–27); коллекционный статус, строки 119, 121.
- **Мера предотвращения:** передавать ID критерия и точную ссылку на строки закреплённого PLAN; сокращённый SHA использовать только как указатель, не как дословную цитату; перед объявлением блока побайтовой копией сверять байты с закреплённым источником.

### `C423-RECOVERY-RECORD` — отсутствовавшая запись lint при восстановлении

- **Стабильный ключ:** `C423-RECOVERY-RECORD`.
- **Симптом:** после двух остановок исполнителя по лимиту шагов коллекционная запись сверялась с сохранённым состоянием `t2`. При втором восстановлении заявленной записи о lint в журнале `status-lint.log` не оказалось. Исполнитель провёл lint с фактическим временем (`exit 0`) и считал счётчики обратно: `N=1`, `r=1`, `n=3`. Повторных DO не потребовалось.
- **Корень:** **не установлен.** Причина отсутствия записи в журнале не доказана; сам лимит шагов её не объясняет и не доказывает дефект инструкции. Это ограничение сохраняется, а не заменяется предположением.
- **Эффект на попытки/циклы:** две остановки исполнителя по лимиту шагов (контекст, не доказательство причины); восстановление/сверка без нового DO и без инкремента попытки; запись lint восстановлена фактическим каноническим прогоном; счётчики считаны обратно `N=1/r=1/n=3`; кандидат и handoff не менялись; интеграционный CHECK `accepted` 2/2 не затронут.
- **Указатели:** коллекционный статус, строки 103 (сверка записи `t2` после остановки; без нового DO и инкремента), 113 (второе восстановление: заявленной записи lint нет; канонический lint для обоих статусов, collection 2 tables/3 rows, t2 2 tables/8 rows, `exit 0`; read-back `N=1/r=1/n=3`), 201 (Git-state correction: прежнее заявление о добавленной записи не подтверждено журналом; прогон повторён); `report-7add1b87…md` (закреплённый финальный отчёт исполнителя n3); `report-b1b2fffc…md:5` (ретроспектива); `.pdca/issue-423-residual-acceptance/rv1/status-lint.log:235` (запись восстановления `2026-12-06T10:08:26Z`, `exit 0`).
- **Мера предотвращения:** при возобновлении отдельно устанавливать, какая работа уже завершена и какой результат действительно записан; если не хватает только записи, не повторять работу элемента; запись восстановления делать фактическим каноническим прогоном с фактическим временем и read-back счётчиков.

## 5. Ссылки

- Collection planner disposition: `.pdca/issue-423-residual-acceptance/rv1/report-fa915d4f8fafa38100c7cec4e253e331e60543a30c3c50a0118ede6dca3c2bb2.md`.
- Parent-only retrospective: `.pdca/issue-423-residual-acceptance/rv1/report-b1b2fffce2cb91755e216ad5176446dd936e53d072edfb6aaec774c28cebe66a.md`; запись — коллекционный `## Lessons learned`.
- Принятый интеграционный CHECK (2/2, снимок `fddb7b86…`): `.pdca/issue-423-residual-acceptance/rv1/report-bd159354b793a1f6d63923922d0a700ca264e955ce5048b6a8c13622de5509b9.md`.
- Пауза CHECK по передаче: `.pdca/issue-423-residual-acceptance/rv1/report-beb38f489ea10e4c243a35fe6f18b4c5febda5eba952843af7bb46a471d1b583.md`.
- Исправленная квитанция: `.pdca/issue-423-residual-acceptance/rv1/check-24d2e249eb50de454b8beeef283879a886805439fb7e8195282c96a4cadea255.md`.
- `#423` не закрыт; ссылки из публичных docs на эту спецификацию не добавляются.
