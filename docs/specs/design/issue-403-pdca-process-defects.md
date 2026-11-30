# Ошибка выбора формы PDCA для #403

Ключ: `PDCA-403-FORM-CRITERIA-AS-GOALS`.

- **Симптом:** одну задачу направили в collection; возник блокер передачи владельцу collection, не авторизованному для этой постановки.
- **Причина:** входной PLAN принял 13 критериев одной цели за самостоятельные цели. Это видно в сообщении `msg_20e91d055001ZlAE9JaElR1nbe` с формой collection в сессии `ses_df179b365ffeD4vbvAo4wIAsbT`; исправленный PLAN прямо отделяет одну цель от её критериев.
- **Эффект:** задержка маршрутизации. Ошибочное решение не было принято или записано как действующее. Не было статуса, перехода PLAN → DO, попыток или счётчиков.
- **Улики:** исправленный PLAN {"path": ".pdca/issue-403-pg18-pg19/rv1/report-9237e494d6b2142618f58b7765a4d3bbd5caccc7b34dfd3e979783732bbdba03.md", "sha256": "9237e494d6b2142618f58b7765a4d3bbd5caccc7b34dfd3e979783732bbdba03"}; подготовка `.pdca/issue-403-pg18-pg19/rv1/preparation-r1.md`; назначенный, ещё не созданный статус `.pdca/status/issue-403-pg18-pg19.md`. Исторические статусы не изменялись.
- **Предотвращение:** перед выбором collection явно сопоставлять каждую предполагаемую единицу с самостоятельным запрошенным результатом; строки приёмки одной цели не считать единицами. Перед делегированием проверить соответствие подтверждённой формы разрешённому владельцу.

Этот внутренний документ не является критерием или результатом #403 и исключён из его автокоммита.

## PDCA-403-CYCLE37-DISPATCH-MARKER-U200C

- **Симптом:** по данным пользователя, завершённое сообщение старого исполнителя `ses_df13b288bffedOopnMnQdtbmtB` (`finish=stop`, затем idle, пустой inbox) не закрыло `issue403-casefold-equivalence-do`; следующий ACT-диспетч на эту сессию получил `child already has an unresolved dispatch`.
- **Вероятная причина:** по наблюдению пользователя, после точного маркера осталось 44 символа U+200C. Указанная проверка `pdca-handoff/dispatch.js:65–79` через `trimEnd().endsWith(...)` не удаляет U+200C. Байты сообщения, реализация и отказ старого адаптера независимо не проверялись; старый ключ сохранён без вмешательства.
- **Эффект и улики:** задержалась запись CHECK в Step 36 / N=37 / r1 / n1; продуктовый результат, счётчики и база не изменились. В первом новом ходе не было точного ID сообщения CHECK, поэтому запись не выполнялась; повторный авторизованный транспорт разрешил токен `7939d75f45968147` в `ses_de863dbf9ffe5inE6Xg5AVjbCi` / `msg_21cf718fa0012C0D7oHIbsypMk`. Точный источник закреплён в разделе CHECK канонического статуса `.pdca/status/issue-403-pg18-pg19.md`. Это подтверждает получение CHECK, а не технические детали сбоя старого маркера.
- **Предотвращение:** испытать транспорт на `finish=stop` с хвостовыми невидимыми символами; предпочтительно связывать завершение со структурированной квитанцией, а не с суффиксом свободного текста. До изменения транспорта проверять точный хвост конечного сообщения и отличать незакрытую квитанцию от живого исполнителя; не повторять исходную работу и не чинить состояние вручную.

**Рецидив — Step 43 / Cycle 45 (N=45/r=1/n=1/3).** Квитанция `.pdca/issue-403-pg18-pg19/rv1/cycle-45-writer-quiescence.json` (SHA-256 `0e0b0929ea08c83f9283c1050391aac3d4f91eb8c06cdeddf4b6c48fa5159259`, снята `2026-11-27T15:31:28.089648+00:00`) указывает на `finish=stop` сообщения `msg_21d973baf001R2z7wKf7oG5rEl`, затем idle `msg_21d97729300192SC0SQhS5MMme`. По данным квитанции точный маркер сопровождают восемь непробельных символов: `U+3011 U+3010 U+FF1A U+3011 U+3010 U+201C U+3011 U+3010`, не прежние 44×U+200C. Симптом относится к строгой привязке конечного маркера; реализация и точная причина в плагине независимо не подтверждались. Ключ `issue403-cycle45-window-reuse-check-regather`, билет `395dce0452a87ba6086eb74093c193f17461a105d53bb2fd1d28c29916880846`, вход `msg_81555e632d3f54a9c65822a9cdded0dbac227814bd7470c53b0912048f19149d` сохранены без вмешательства. Отказ `child already has an unresolved dispatch` для `issue403-cycle45-window-observation-recheck` до admission: `msg_21d9d0eac0010vXG8NfdlpN8if`.

Независимые read-only GET подтвердили отсутствие прежнего автора `ses_de30611d8ffeV162Rg4vxPj9Wb` в active map, пустой inbox и пустые списки jobs/shell; он выведен из роли автора статуса, `ses_de260c3aaffenqOQ7wrxL2RAuk` назначен для отдельного действия (см. §Checkpoint и §Defect history Step 43 канонического статуса). Как и в Cycle 37, незакрытая транспортная запись не является живой работой. Прежнее восстановление получения точного CHECK сохранено; новый сбой задерживает передачу наблюдения, но не меняет кандидат, принятую базу, критерии или попытку. Экспертная консультация обязательна **до любой коррекции**, ожидается; транспорт и продукт не изменены.

## Ссылка на незакреплённый бриф на границе Step 1

Ключ: `PDCA-403-BOUNDARY-UNRECORDED-BRIEF`.

- **Симптом:** промежуточный ответ сослался на ранее выданный бриф Step 2 вместо передачи полного авторитетного брифа; на тот момент статус содержал только Step 1, без закреплённого Step 2.
- **Причина:** смешаны ранний текст в сессии и доступный зафиксированный контракт. Почему прежний текст сочли достаточным для передачи, не установлено.
- **Эффект:** понадобилось уточнение и полная выдача в том же решении границы; счётчики и DO тогда не изменились.
- **Улики:** сессия `ses_df179b365ffeD4vbvAo4wIAsbT`, промежуточный ответ `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-00393dbb44504e0823b2ca8a70c2635fe2d7c231ece4f47b8691d826d2708ae6.md", "sha256": "00393dbb44504e0823b2ca8a70c2635fe2d7c231ece4f47b8691d826d2708ae6"}`, исправленный `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-c79cf58a617b1b501ee0b0789ff7b3d6ccdbf0e1bfd4673e50897bedbc140505.md", "sha256": "c79cf58a617b1b501ee0b0789ff7b3d6ccdbf0e1bfd4673e50897bedbc140505"}`; `.pdca/status/issue-403-pg18-pg19.md` — Step 1/Step 2 и общий журнал.
- **Предотвращение:** если нет доступного закреплённого брифа, выдавать полный бриф в самом ответе границы; не открывать следующий DO по ссылке на предположительно существующий текст.

## Step 2: процессные дефекты

Источник: точная ретроспектива `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-574345394800a333c230d5bbe9b43bc6e97fab973ec071adb39e89be52042dbf.md", "sha256": "574345394800a333c230d5bbe9b43bc6e97fab973ec071adb39e89be52042dbf"}`.

### PDCA-403-DIRTY-WORKTREE-BUILD-INTERFERENCE

- **Причина и симптом:** Step 2 DO начался в основной рабочей копии с защищённым компилируемым WIP (реестр `preparation-r1.md:39–55`). Сборки столкнулись с `RS0016` в чужом `SqlFunctions.Postgres.ArrayElement.cs` (`.pdca/issue-403-pg18-pg19/rv1/step-2-postgres-tests-build-04.log`); причина позднего запроса worktree не установлена.
- **Эффект:** до завершения разрешённой изоляции не было скомпилированной тестовой сборки, потребовались re-gather и пауза CHECK; собственный дефект компиляции теста обнаружен только в изолированном прогоне (`.pdca/issue-403-pg18-pg19/rv1/step-2-isolated-build.log`, `F-STEP2-03`).
- **Предотвращение:** при защищённом компилируемом WIP до первого кодового DO выяснять разрешённый чистый маршрут сборки; при необходимости заранее получать разрешение на изоляцию на закреплённом HEAD.

### PDCA-403-LIVE-TEST-CANDIDATE-OMISSION

- **Причина и симптом:** определений обязательных живых C01 тестов не было в замороженном кандидате; готовность PG19 и подготовка теста не отслеживались как отдельные условия (`.pdca/issue-403-pg18-pg19/rv1/step-2-candidate-identities-n3.json`, `.pdca/issue-403-pg18-pg19/rv1/step-2-n3-live-selection.log`).
- **Эффект:** после готовности PG19 выборка осталась 0/0; зелёные unit-тесты не доказали C01. `F-STEP2-05` сохранился на исчерпанном n3; CHECK направил в ACT (`.pdca/issue-403-pg18-pg19/rv1/report-79c20f63728824c221464c9cd22f3a24359af6e102bef92dd1f9783a1b756da4.md`).
- **Предотвращение:** включать обязательные live-тесты в манифест вместе с продуктом до заморозки; отдельно отмечать наличие тестов и готовность среды.

### PDCA-403-ESCALATION-CONTRACT-HANDOFF

- **Причина и симптом:** эксперт сообщил о недоступности базового текста и явно оговорил допущение о маршруте при n3 (`.pdca/issue-403-pg18-pg19/rv1/report-59e03c1459e66496231a98ab01a93f0b6120e7e210a459247355beacc3725994.md`). Полный исходный handoff отдельно не проверялся.
- **Эффект:** итоговый CHECK уточнил маршрут до `CHECK → ACT`; ревизия и новый DO не открывались (`.pdca/issue-403-pg18-pg19/rv1/report-79c20f63728824c221464c9cd22f3a24359af6e102bef92dd1f9783a1b756da4.md`).
- **Предотвращение:** передавать эксперту дословные применимые правила переходов и счётчиков в доступном брифе; рекомендацию отделять от финального маршрута CHECK.

## Дополнение уровня кампании

Точный источник: `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-15b58f855d7bd470bd98916d40d5ccc223476a760752a841d7ace71858a261b5.md", "sha256": "15b58f855d7bd470bd98916d40d5ccc223476a760752a841d7ace71858a261b5"}`. Для существующего `PDCA-403-BOUNDARY-UNRECORDED-BRIEF` эта ретроспектива также указывает рассинхронизацию шапки (`Target`/`Allowed surface`) и Step 2 в `.pdca/status/issue-403-pg18-pg19.md`; предложено атомарно обновлять квитанцию брифа и применимые поля границы до DO. Ключ не дублируется.

### PDCA-403-BOUNDARY-EXHAUSTION-DEAD-END

- **Симптом и причина:** в данном случае терминальный CHECK при исчерпанном n3 и неизменных критериях закрыл Step 2, а граница не разрешила новый шаг без принятого инкремента. См. точные отчёты `.pdca/issue-403-pg18-pg19/rv1/report-79c20f63728824c221464c9cd22f3a24359af6e102bef92dd1f9783a1b756da4.md` и `.pdca/issue-403-pg18-pg19/rv1/report-48ca59357e0e1b6324a13f68c98cc89ac3a6601e73293d270b8110b4c037c6c1.md`.
- **Эффект:** STOP без зачёта Step 2 или Step 3; не доказательство технической недостижимости. Счётчики не сбрасывались.
- **Предотвращение:** отдельно согласовать правила терминального дочернего цикла и границы кампании, включая допустимый маршрут при новых условиях, с сохранением истории и без обхода лимита попыток.
- **Ограничение:** наблюдается маршрут этой кампании; предложение — не действующее правило и не разрешение переоткрыть шаг.

### PDCA-403-SHARED-WORKTREE-MIGRATION

- **Симптом и причина:** общий чекаут использовался до миграции на паузе CHECK; параллельная работа изменила HEAD и затронула два пути n1. Это отдельный дефект передачи канонического состояния, не повтор ошибки сборки. Улики: `.pdca/issue-403-pg18-pg19/rv1/step-2-checkpoint-preservation-preflight.log` и `.pdca/issue-403-pg18-pg19/rv1/step-2-worktree-handoff-proof.json`.
- **Эффект:** потребовались архив, частичный откат и перенос статуса/улик; два исходных пути оставлены, журнал PG19 остался открыт на исходном пути. Побайтовая неизменность исходного индекса не подтверждена; staged paths были пусты.
- **Предотвращение:** проверять эксклюзивность при подготовке и заранее запрашивать разрешение на выделенное персистентное рабочее дерево, если чекаут разделяется; хранить живые журналы сервисов вне перемещаемого дерева.
- **Ограничение:** квитанция не устанавливает источник изменения байтов индекса; вывод не переносится на неизолированные причины помимо представленных фактов.

## PDCA-403-STEP9-LEDGER-WRONG-STEP

- **Симптом:** список трёх путей Step 9 оказался в `### Step 8 → #### Changed files`, а Step 9 сохранил стартовый текст. Ошибочный текст оставлен с явной пометкой.
- **Причина:** при записи DO выполнена замена первого совпадения текста стартового реестра во всём статусе вместо ограничения разделом `### Step 9`.
- **Эффект:** неверная атрибуция файлов в статусе; фактический кандидат, CHECK и счётчики не менялись.
- **Улики:** `.pdca/status/issue-403-pg18-pg19.md` → Step 8/9 `#### Changed files`; точная ретроспектива `.pdca/issue-403-pg18-pg19/rv1/report-7718360032f1ff967cc7481c4bca1ccf2ba6701f043e312e8476f1f2ea709755.md`; `.pdca/issue-403-pg18-pg19/rv1/step-9-candidate.json`; `.pdca/issue-403-pg18-pg19/rv1/step-9-accepted-commit.json`.
- **Предотвращение:** ограничивать изменение якорем нужного шага и требовать единственного ожидаемого совпадения внутри него; сверять реестр с манифестом перед CHECK/ACT.

## PDCA-403-STEP21-STALE-BOUNDARY-TIP

- **Симптом:** в контексте задания scout на границе Step 21 указан принятый tip `c7f21f9c5deaf8b795aa146a3879a4dada80ef45`, хотя квитанция Step 20 и канонический статус фиксируют `52996a09faa98f54ccd4c076edea73ec5e389958`.
- **Причина:** передан устаревший tip: указан непосредственный родитель принятого коммита Step 20. Почему в бриф попал родитель, не установлено.
- **Эффект:** scout зафиксировал расхождение и не проверял Git. Последующая проверка исполнителя подтвердила, что `HEAD` и принятый tip совпадают (`52996a09faa98f54ccd4c076edea73ec5e389958`), а `HEAD^` — `c7f21f9c5deaf8b795aa146a3879a4dada80ef45`. Расхождение ограничено переданным контекстом; изменений зачёта, критериев, счётчиков или маршрута не наблюдалось.
- **Улики:** точный scout `.pdca/issue-403-pg18-pg19/rv1/report-1b71fac2eb8f5c993e41ca4c488df353169e9ce740bb8f901478f9f18b20f082.md:36`; `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json:2–8`; `.pdca/status/issue-403-pg18-pg19.md:1692,1712,1730,1779` до добавления ссылки (Step 20 ACT/Git state и Step 21 source/Git state); read-only `git rev-parse HEAD HEAD^` и `git --no-optional-locks status --short` при сверке границы.
- **Историческое первое правило эксперта (заменено вторым исправлением ниже; не применять):** Immediately before any boundary/planner dispatch, the executor or scout runs read-only `git rev-parse HEAD`; compare its full 40-hex output with the step-specific accepted receipt `commit` and canonical status final tip. Pass the exact un-retyped output together with the command. If any source differs or the output is not 40 hex, halt that planner dispatch for diagnosis.

### Повтор на границе Step 21 (N=21/r=1/n=1/3)

- **Улики:** scout `.pdca/issue-403-pg18-pg19/rv1/report-1b71fac2eb8f5c993e41ca4c488df353169e9ce740bb8f901478f9f18b20f082.md` (SHA-256 `1b71fac2eb8f5c993e41ca4c488df353169e9ce740bb8f901478f9f18b20f082`); эксперт `.pdca/issue-403-pg18-pg19/rv1/report-02ea914e7ac9c8b9b7e305a7edb65e31d75ad6add7c1ad7b4e28b440e57b1775.md` (SHA-256 `02ea914e7ac9c8b9b7e305a7edb65e31d75ad6add7c1ad7b4e28b440e57b1775`); `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json` и канонический статус. `git rev-parse HEAD`, `commit` квитанции и `Final tip` совпали: `52996a09faa98f54ccd4c076edea73ec5e389958`. `git rev-parse HEAD^` и `parent` квитанции: `c7f21f9c5deaf8b795aa146a3879a4dada80ef45`. Строка `c7f21f9c5deaf8b795aa146a49490521c35f68f6` из брифа не совпадает с родителем.
- **Гипотеза эксперта:** ручное переписывание или сокращение идентификаторов; в брифах отмечены два ошибочных варианта родителя: усечённый `…a3879a4dada80ef3` и несовпадающий `…a49490521c35f68f6`. Точная точка появления ошибки неизвестна.
- **Эффект и исправление:** прежняя профилактика была только заметкой и не изменила источник tip. Она заменена действующим правилом выше; прежний текст сохранён здесь как история: - **Предотвращение:** перед передачей границы брать tip из последней принятой квитанции, сверять с каноническим статусом и рабочим `HEAD`, а при расхождении явно помечать старое значение как неактуальное вместо переиспользования. Старую карту сохранять только как улику; до вызова планировщика собрать новую карту с проверенным tip. Зачёт, критерии и счётчики не менялись.

### Второе исправление на границе Step 21

- Повтор после первого исправления: `.pdca/issue-403-pg18-pg19/rv1/report-519781b802e56cbd38f92710861632014d12ad33888d32d4d6a04d936bdddaba.md`. Точная консультация: `.pdca/issue-403-pg18-pg19/rv1/report-9e458b2f57cf543c91549c03497eb06d80df01e0bb39128349f61dfb5e530860.md` (SHA-256 `9e458b2f57cf543c91549c03497eb06d80df01e0bb39128349f61dfb5e530860`). Предыдущее правило сохранено как история, больше не действует.
- **Действующее правило:** Boundary handoffs identify the accepted base only by the step-specific receipt path and SHA-256 plus the canonical status path, not by typed commit IDs. As its first action, the receiver verifies the receipt SHA-256, reads `commit` and `parent` from the receipt, runs read-only `git rev-parse HEAD`, and reads the canonical final tip. Halt before any further work if HEAD differs from the receipt commit or canonical final tip, or if HEAD, commit, parent, or canonical final tip is not full 40-hex. Sender-supplied tip text is informational only and never authoritative.
- Квитанция `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json` (SHA-256 `d7ce6bb3521d7b67bc743ad665dd4d5ecd03239fdc37b5a4f4cd9d63dc862442`), статус `.pdca/status/issue-403-pg18-pg19.md`. Карты `.pdca/issue-403-pg18-pg19/rv1/report-1b71fac2eb8f5c993e41ca4c488df353169e9ce740bb8f901478f9f18b20f082.md` и `.pdca/issue-403-pg18-pg19/rv1/report-519781b802e56cbd38f92710861632014d12ad33888d32d4d6a04d936bdddaba.md` заменены для целей передачи границы, сохранены без изменений как улики. Значение `parent` читается из квитанции, а не из консультации. Второе исправление метаданных; продуктовых попыток 0.

### Третий повтор на границе Step 21

- **Симптом:** бриф планировщика содержал некорректный SHA-256 квитанции.
- **Причина процесса:** проверка предусловий не была принудительно применена при приёме ответа. Не установлено, пропустил ли получатель проверку или проигнорировал её результат.
- **Эффект:** 0 продуктовых попыток, отчёт планировщика исключён из использования; `.pdca/issue-403-pg18-pg19/rv1/report-d7e9efdaed32f3222bd5ab64c8026fc93f0d8ec37f5660833244d3d920840995.md` and `.pdca/issue-403-pg18-pg19/rv1/report-32a90dbd65d0b82e1a351be91cc81b508b9ca1e817665f472fa03853bed3e3e9.md` — `superseded: precondition gate failed; not consumable`. Retain both unchanged as evidence only; never reuse the response as a seed or route it to DO.
- **Улики:** точная консультация `.pdca/issue-403-pg18-pg19/rv1/report-3ae5a2db0ba08873018e558351499542207b8fd7eb3cfe3f09c1f1c5bc01703c.md` (SHA-256 `3ae5a2db0ba08873018e558351499542207b8fd7eb3cfe3f09c1f1c5bc01703c`), два артефакта выше, `.pdca/status/issue-403-pg18-pg19.md` (события ожидания эскалации и удержания ответа).
- **Действующее правило (дополняет проверку по ссылкам и заменяет допуск ответа без проверки):** Before every planner or DO dispatch, the driver records a fresh read-only verification log: actual and expected receipt SHA-256, receipt commit and parent, exact `git rev-parse HEAD` output, canonical final tip, and status file SHA-256. Halt on invalid length, hash mismatch, or HEAD/receipt/status tip disagreement. The identity handoff carries only the verification log path and receipt/status paths, never typed commit IDs or digest literals. Preserve required original-task, plan, and evidence references by path. Before sending an outgoing planner brief, reject any unapproved hex-like value of length ≥7; allowlist only exact required hash-named evidence paths as indivisible path tokens, never standalone or truncated hashes. The receiver must return a `Precondition verification` block matching the logged receipt SHA-256 (64 hex), receipt commit and HEAD (40 hex), and status SHA-256 (64 hex). Reject or hold any report missing that matching block before consuming or routing it.

- **Уточнение проверки приёма ответа:** PDCA-403-STEP21-STALE-BOUNDARY-TIP, third occurrence clarification (not a new occurrence): the pinned malformed dispatch contains a 38-hex receipt SHA literal, not a valid 64-hex SHA-256. Before consuming or routing any planner reply, require its `Precondition verification` block to reference the receiver-run verification log and match the driver’s pinned verification log field by field: receipt SHA-256 and canonical status SHA-256 (64 hex each), receipt commit and parent, Git HEAD, and canonical status final tip (40 hex each). Missing, malformed, or mismatched data holds the entire reply; no partial use. Receipt/status-by-reference and outgoing-brief checks remain in force. Previously superseded dispatch and reply remain unconsumable; the next planner boundary waits for a fresh map.

## PDCA-403-STEP21-PLANNER-GATE-PERMISSION-CONFLICT

- **Симптом:** The receiver-run precondition gate is unsatisfiable by pdca-planner within its permissions: it may read the supplied brief and named plan_reference_path, but cannot inspect the receipt/status artifacts, run git rev-parse HEAD, or return the required receiver-run Precondition verification block. The planner returned a blocker only; no Step 22 decision, PLAN, or product attempt.
- **Причина:** правило назначает проверку роли получателя, но необходимые чтение и команда не входят в разрешённые действия planner. Подготовленный исполнителем inline-блок сам по себе не удовлетворяет действующему правилу.
- **Эффект:** граница Step 21 приостановлена, N=21/r=1/n=1/3 и принятый результат знания сохранены. Ноль продуктовых попыток; Step 22 не разрешён.
- **Улики:** `docs/specs/design/issue-403-pdca-process-defects.md:88,97,99`; точный scout `.pdca/issue-403-pg18-pg19/rv1/report-a06cf3ba586b3be0a20cb34a4dcd6bc7b25fd849ea446db52be443a6c9f44b75.md` (SHA-256 `a06cf3ba586b3be0a20cb34a4dcd6bc7b25fd849ea446db52be443a6c9f44b75`); точный ответ planner `.pdca/issue-403-pg18-pg19/rv1/report-5588a4582423e0987eed3b22f500f4a1fc9740325f5279aff26db72d508c56d5.md` (SHA-256 `5588a4582423e0987eed3b22f500f4a1fc9740325f5279aff26db72d508c56d5`); `.pdca/status/issue-403-pg18-pg19.md` → Campaign state / Checkpoint.
- **Предотвращение и маршрут:** Resume: fix and validate a role-compatible precondition gate through the normal skills workflow, without widening planner permissions, substituting executor judgment, or bypassing verification; then resume the same campaign boundary. Навыки в этом цикле не изменяются.

### Campaign-local role-boundary resolution

Exact role-boundary user instruction:

> do not widen planner permissions; the existing executor/scout verification is an established fact supplied by reference in the brief; planner does not run git/read forbidden files; executor revalidates the referenced verification record before any plan is consumed. The planner reply must identify the hashes/refs it relied on; missing/mismatched references are held, not partially used.

Exact expert disposition `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-fe936a741499642213fe50c2bbfcd378ed5b627429cb9f0c9cd1b07f084936cf.md", "sha256": "fe936a741499642213fe50c2bbfcd378ed5b627429cb9f0c9cd1b07f084936cf"}`. Campaign-local disposition: replaces planner receiver-run clauses only. Use established executor/scout verification by path; preserve the outgoing hex filter and original-task/criteria/evidence references. Planner identifies relied-on hashes/refs without forbidden reads or commands. Executor revalidates the verification record against current HEAD, receipt and canonical status before consumption; hold a reply in full if references are missing or mismatched. No skill/config change or permission widening. Earlier invalid planner artifacts remain unusable. No dispatch in this write.

Existing artifacts: `.pdca/issue-403-pg18-pg19/rv1/boundary-21-receipt-tip-verification.log` SHA-256 `70504185f7d6fecaa044afa6a8e574793d0225f243ab36533abdd86c93bc6f75`; `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json` SHA-256 `d7ce6bb3521d7b67bc743ad665dd4d5ecd03239fdc37b5a4f4cd9d63dc862442`; `.pdca/issue-403-pg18-pg19/rv1/boundary-21-source-bound-precondition.json` SHA-256 `e689acbc17e2ad4fd0fa47b96ea0118a65bd97af291016293272a37d22f1c487`. The inline package is historical evidence only, not a substitute for the path-only gate.

### Current campaign-local gate — user clarification

For this campaign only, executor/scout owns source verification. Supply established verification as a source-bound fact by pinned, allowlisted path in the planner brief; preserve the path-only identity handoff and outgoing brief filter. The planner does not run Git, read forbidden receipt/status artifacts, or produce a receiver-run verification block or hash echo. Before any plan is consumed or DO starts, the executor revalidates the pinned verification record, receipt and canonical status and checks that the plan is bound to the verified dispatch; if any required source binding is missing, mismatched or invalid, hold the entire reply without partial use. No role permissions, criteria or installed skills/config change.

Expert role-boundary disposition: `.pdca/issue-403-pg18-pg19/rv1/report-fe936a741499642213fe50c2bbfcd378ed5b627429cb9f0c9cd1b07f084936cf.md`. The explicit user clarification removes the planner hash-echo requirement prospectively; prior receiver-run/hash-echo clauses are historical for this campaign. The receiver-check-before-consumption remains with executor. Existing verification log `.pdca/issue-403-pg18-pg19/rv1/boundary-21-receipt-tip-verification.log`, accepted receipt `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json`, canonical status `.pdca/status/issue-403-pg18-pg19.md`; historical source-bound evidence package `.pdca/issue-403-pg18-pg19/rv1/boundary-21-source-bound-precondition.json` is not a substitute for pre-consumption verification.

Pinned planner response `.pdca/issue-403-pg18-pg19/rv1/report-5bf87d7b8b98ab012d38eee605b5e7df00e4bfad7e8fab8411962dc55b64ae75.md`: `held; superseded; not consumable`. It lacked source hashes under the gate in force for that dispatch and is not retroactively admitted. Preserve raw bytes and all earlier reports.

Status: running. Step 21 ACT completed; disposition: open for the same planner boundary decision. No Step 22 or dispatch in this write.

## PDCA-403-STEP22-C13-BRIEF-MISSING-VERIFICATION-REFS

- **Symptom:** The outgoing C13 brief and planner reply referenced status, accepted receipt, PG18 worker logs and target map, but omitted the two required verification paths.
- **Root cause:** The outgoing brief did not carry the full source-bound reference set. The reason for that omission is not established; this is not a planner permission or hash-echo problem.
- **Effect:** One planner reply held in full; zero product attempts or counter changes. Step 22 ACT remains complete and C13 open.
- **Evidence:** Planner dispatch `msg_216db6045002OWbyL65D5wLwon` in `ses_df179b365ffeD4vbvAo4wIAsbT`; exact raw reply `.pdca/issue-403-pg18-pg19/rv1/report-c7fbcc68ebe4428aaf5bbb1e9f7c45c86de6436f4bb299f137e6306162ab82c7.md` (SHA-256 `c7fbcc68ebe4428aaf5bbb1e9f7c45c86de6436f4bb299f137e6306162ab82c7`); canonical checkpoint `.pdca/status/issue-403-pg18-pg19.md`.
- **Prevention:** Before corrected reissue of the same boundary, require these exact path-only references in the outgoing brief: `.pdca/issue-403-pg18-pg19/rv1/boundary-21-receipt-tip-verification.log`, `.pdca/issue-403-pg18-pg19/rv1/boundary-21-source-bound-precondition.json`, `.pdca/issue-403-pg18-pg19/rv1/step-20-accepted-commit.json`, and `.pdca/status/issue-403-pg18-pg19.md`. Executor verifies the pinned artifacts and dispatch binding before consumption. Do not require planner Git, artifact reads, or digest echo.

## PDCA-403-STEP23-STATUS-MIRROR-DRIFT

- **Symptom:** recovery scout reported stale campaign-level PLAN/DO summary, CHECK-pending blocker and Step 22 checkpoint despite the Step 23 ACT record and progress events. Re-read confirmed stale summary, next-step seed and checkpoint; top blocker already showed retrospective pending at write time.
- **Root cause:** campaign mirrors were not all advanced with the Step 23 CHECK → ACT write. The source of the scout/read-back difference for the blocker is not established.
- **Effect:** contradictory resume cues; no evidence of counter reset, product impact or acceptance change. Reconciled active mirrors and retained superseded text in checkpoint history.
- **Evidence:** exact scout `.pdca/issue-403-pg18-pg19/rv1/report-6733f5247c10985ad724faee8900146242f8bb1dc562f863582845d1ce832ae8.md` (SHA-256 `6733f5247c10985ad724faee8900146242f8bb1dc562f863582845d1ce832ae8`), pinned CHECK `.pdca/issue-403-pg18-pg19/rv1/report-e6ce65445a5cd2fca9445d58aea60e39bc7854ff0acdb38d5a6c273c32910ebf.md`, existing retrospective packet `.pdca/issue-403-pg18-pg19/rv1/check-d809964aa85ce9ebc02d249bf1c0400f90a13af8a0907e8775995e32011deaf3.md`, `.pdca/status/issue-403-pg18-pg19.md` Step 23 and Progress log.
- **Prevention:** in the same phase write, reconcile campaign summary, current coordinates, blocker, seed and checkpoint against the step record and appended event; read back before reporting or dispatching.

### Further occurrence at the completed Step 23 boundary

- PDCA-403-STEP23-STATUS-MIRROR-DRIFT: new observed occurrence; exact scout `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-511f0139a3f0580972ef76028894814138bd5beffdac5bf6c9ffd035798108ac.md", "sha256": "511f0139a3f0580972ef76028894814138bd5beffdac5bf6c9ffd035798108ac"}`. Canonical ## Checkpoint still says ACT open/retrospective pending (pre-write lines 106–108), conflicting with completed Step 23 in the step record, latest progress and top checkpoint. Hold contradictory checkpoint unchanged; escalation pending before any fix or planner dispatch.
- Evidence: `.pdca/status/issue-403-pg18-pg19.md:106–108` before this append, top checkpoint, Step 23 ACT record and progress log. No product attempt, counter change or acceptance change; cause of the remaining stale checkpoint text is for expert assessment. No prevention change applied in this write.

- **Завершение исправления:** PDCA-403-STEP23-STATUS-MIRROR-DRIFT: incomplete recovery fix completed; second checkpoint mirror was missed. All live mirrors reconciled in one atomic status write; read back before dispatch. Exact expert `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-9df6e50a38856084868c4a8d19ddab554be5b1a815416dd15b9449e9d3d81db5.md", "sha256": "9df6e50a38856084868c4a8d19ddab554be5b1a815416dd15b9449e9d3d81db5"}`; 0 product attempts. Прежняя строка перенесена дословно в блок superseded. Предотвращение: атомарно обновлять и перечитывать все зеркала checkpoint вместе со сводкой, seed/blocker, записью шага и последним событием до диспетчеризации.

**Рецидив Step 43 / Cycle 45, r1/n2.** В статусе с SHA-256 `24f82c2700a4e1e0d0cf45e4c2b63881d39916fc5cb326420805f73979c95b04` строки 83/93 и встроенный Checkpoint показывали DO/n1 либо маршрут n1, тогда как строка Step 43, Blockers и событие `2026-11-27T16:18:10.527203+00:00` уже показывали CHECK pending/n2, согласно `.pdca/issue-403-pg18-pg19/rv1/report-03ac18ed120231ef77512a12887d5fab1d6ee62d11309252609e18323253273b.md`. Запись CHECK обновила строку шага, Blockers, основной checkpoint и журнал, но оставила прежние зеркала; это искажало отображаемый маршрут восстановления, не меняя действительного состояния или результата проверки. Эксперт `{"path":".pdca/issue-403-pg18-pg19/rv1/report-0a7d0b0d6257df2a3a29d1a6f82226e4a8698ff61fef987460587a373b6be33e.md","sha256":"0a7d0b0d6257df2a3a29d1a6f82226e4a8698ff61fef987460587a373b6be33e"}`. Исправлены все живые зеркала, вытесненный текст сохранён дословно в §Checkpoint. Предотвращение: в одной операции сопоставлять каждое живое зеркало, включая встроенное, с авторитетным событием. Без продуктового исправления или попытки.

## PDCA-403-CYCLE27-HANDOFF-WRONG-RUN-LOG

- **Symptom:** The controller-to-scout handoff named nonexistent `cycle-27-final-run.log`; frozen manifest `.pdca/issue-403-pg18-pg19/rv1/cycle-27-candidate.json:62–64` names `cycle-27-run.log`.
- **Root cause:** Stale/incorrect filename in the handoff rather than the manifest path. Individual author not established. No `pdca-incremental` instruction defect.
- **Effect:** Scout found the correct receipt during the sole static re-gather; no rerun, extra attempt or candidate change.
- **Evidence:** `.pdca/issue-403-pg18-pg19/rv1/report-ad2c070e4b88249a069d1b2b785dce473f36097a585d25aa4dc5a75dcdf73084.md:17–18`; `.pdca/issue-403-pg18-pg19/rv1/report-34ca70420d9b9c6e019877293b73f2326c0b56ab843ebbbc83817786a43ca96c.md`; `.pdca/issue-403-pg18-pg19/rv1/cycle-27-candidate.json`; `.pdca/status/issue-403-pg18-pg19.md` Step 26.
- **Prevention:** Derive and verify the log path from the frozen candidate manifest before dispatch.

## PDCA-403-STEP27-BOUNDARY-MISSING-PLAN-REFERENCE

- **Symptom:** Planner returned a blocker instead of a boundary decision: `plan_reference_path` was missing.
- **Root cause:** The driver omitted the mandatory exact absolute reference from the brief. No skill or permission defect is established.
- **Effect:** The reply is held and non-consumable as a PLAN; no Step 28 selected, no product attempt, no counter or acceptance change. Same pending boundary needs a corrected clarification.
- **Evidence:** Exact planner reply `.pdca/issue-403-pg18-pg19/rv1/report-6ca58095bbe504442f32d433158709bc0a01f9d44378e2cf9a3bad973432db7e.md` (SHA-256 `6ca58095bbe504442f32d433158709bc0a01f9d44378e2cf9a3bad973432db7e`), session `ses_df179b365ffeD4vbvAo4wIAsbT`, message `msg_21911c867001z2ErD8C6ruCFEA`; `.pdca/status/issue-403-pg18-pg19.md` checkpoint and progress log.
- **Prevention:** Check the required absolute reference before dispatch. For this clarification add only `plan_reference_path: /home/alex/.config/opencode/skills/pdca/references/plan.md` to the same brief, preserving all other inputs and the executor-owned verification gate.

### Recurrence at the completed Cycle 29 boundary

- Occurrence 1 (Cycle 28 boundary): omission blocker `.pdca/issue-403-pg18-pg19/rv1/report-6ca58095bbe504442f32d433158709bc0a01f9d44378e2cf9a3bad973432db7e.md`; one corrected follow-up supplied the exact absolute path and produced the C12 PLAN `.pdca/issue-403-pg18-pg19/rv1/report-ab6c4ed6ebd567d632eb59ee280ce968ffdad4a3bf986f227d070414f646fb21.md`. Occurrence 2 (Cycle 29 boundary): same omission recurred; exact blocker `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-b223a74b5adaf178f8664ccf5e4b0ae8328956f8bcb9e8ecb46fa7fad6fd90e5.md", "sha256": "b223a74b5adaf178f8664ccf5e4b0ae8328956f8bcb9e8ecb46fa7fad6fd90e5"}` held and non-consumable. No boundary decision or product attempt; expert consultation pending, no second fix or reissue.
- Symptom/root cause: the driver brief again omitted mandatory `plan_reference_path: /home/alex/.config/opencode/skills/pdca/references/plan.md`. Why the previous correction was not carried into this brief is not established.
- Evidence: exact report `.pdca/issue-403-pg18-pg19/rv1/report-b223a74b5adaf178f8664ccf5e4b0ae8328956f8bcb9e8ecb46fa7fad6fd90e5.md`, session `ses_df179b365ffeD4vbvAo4wIAsbT`, message `msg_219400eaa001gS2iNL8gBXahxp`; `.pdca/status/issue-403-pg18-pg19.md` checkpoint and progress log. No skill/config edit or prevention change before expert advice.

## PDCA-403-STEP34-PLAN-WRONG-C11-LEDGER

- **Symptom / cause:** PLAN named a nonexistent Cycle 26 C11 ledger. Incorrect reference in §2; individual cause beyond the path error not established.
- **Effect:** First handoff held with no DO or product attempt. Planner corrected only the reference to the existing Cycle 34 ledger; no criteria or counters changed by the correction.
- **Evidence:** `.pdca/issue-403-pg18-pg19/rv1/report-d279b05d827f4102de1c08841e1ef4fde8492c96638519136b633d06eafb8627.md`; `.pdca/issue-403-pg18-pg19/rv1/report-1fd77bc1856250a257554a5bad73e573e02959f4c0431b8f9bfea6ca9f751c32.md`; `.pdca/issue-403-pg18-pg19/rv1/cycle-34-c11-evidence-ledger.json`; exact Cycle 34 CHECK `.pdca/issue-403-pg18-pg19/rv1/report-6f976376771ba38d8a3151e15f0f0bf1e916a2756dfe0535937abb8ac57a3edb.md` and `.pdca/status/issue-403-pg18-pg19.md`.
- **Prevention:** Verify cited file paths against pinned records before dispatch.

## PDCA-403-CYCLE35-GIT-STATE-OPENING-TEXT

- **Symptom:** Step 34 Git state showed the accepted Cycle 35 commit followed by an unmarked Cycle 32 basis/no-Git sentence.
- **Cause:** The opening Git-state sentence was retained without a historical label when the accepted commit was recorded.
- **Effect:** Ambiguous read-back only; the accepted receipt, tip, scope and counters were not changed. Opening text now appears verbatim as superseded history.
- **Evidence:** Exact scout `.pdca/issue-403-pg18-pg19/rv1/report-416da3e37d07a187a73fcfe4c48b0cd968f1393c0049b1fa40abd0a743edcc2c.md`; `.pdca/status/issue-403-pg18-pg19.md` → Step 34 Git state and checkpoint; `.pdca/issue-403-pg18-pg19/rv1/cycle-35-accepted-commit.json`.
- **Prevention:** Label retained opening Git-state text as historical in the same write that records the accepted commit, and read both back.


## PDCA-403-CYCLE44-LEDGER-READ-TRUNCATION

- **Симптом:** первоначальный CHECK мог прочитать лишь первые 2000 символов замороженной ведомости. Матрица осталась `unverified` без вывода о сравнении или продукте.
- **Причина:** `.pdca/issue-403-pg18-pg19/rv1/cycle-44-c07-cast-transfer-ledger.json` (SHA-256 `138ec03b0a64046089175642de2b521434faf22f5ca8f4366349b3fa310adf3f`) был записан одной длинной строкой JSON; допустимое чтение CHECK обрезало строку, а ключевые поля сравнения оказались за границей доступной части. Это ограничение представления, а не отсутствие фактов или поведение продукта.
- **Эффект:** одно статическое механическое представление с тем же декодированным содержимым и ссылкой на хеш оригинала; исходник, кандидат и `N=44/r=1/n=1/3` не менялись, повторных запусков, продуктовых исправлений и эскалации не было.
- **Улики:** первоначальный CHECK `.pdca/issue-403-pg18-pg19/rv1/report-32aa5e1885449cc498acd50b47764be35eb32b37269ac65bbeb0185aaa226a0f.md`, читаемая ведомость `.pdca/issue-403-pg18-pg19/rv1/cycle-44-c07-cast-transfer-ledger-readable.json`, повторный CHECK `.pdca/issue-403-pg18-pg19/rv1/report-9303109e6c5c3694fdf0e0732a4b9c63e35abc72bd898b7ce5e807e1587bed97.md`, точная ретроспектива `{"path": ".pdca/issue-403-pg18-pg19/rv1/report-d38b7d9b04345c676b7855ce87a566374ddfcb989aba287b315d695bb50a2481.md", "sha256": "d38b7d9b04345c676b7855ce87a566374ddfcb989aba287b315d695bb50a2481"}`.
- **Предотвращение:** сохранять длинные первичные улики в многострочном виде, доступном построчному чтению CHECK; если нужен производный вид, закреплять оба digest и проверять равенство декодированных данных и доступность нужных полей перед передачей.

## PDCA-403-CYCLE76-ANSI-NATIVE-ACCOUNTING

- **Symptom:** The Step 67 verification wrapper exited `1` and recorded zero selected and executed cases. The native xUnit process exited `0` and recorded one expected case passed, with no skips.
- **Cause:** The wrapper selected lines that started with `{` before handling ANSI color prefixes. Those prefixes prevented it from recognizing the JSON events. This finding does not attribute the color output to any particular plugin.
- **Impact:** The wrapper assertion failed in Cycle 76, revision 1, attempt 1. Offline reconciliation removed only color codes and recovered the exact native IDs and outcome from the original log. The wrapper exit remains recorded separately. There was no rerun, attempt increment, or product regression established.
- **Evidence:** Under `.pdca/issue-403-pg18-pg19/rv1/attempts/cycle-76-n1/uncapped-build-run/`, see `native-run.log`, `live-result.json`, and `native-reconciliation-offline.json`. The independent CHECK is `report-72cd56bb53a13b4046fdf3e685cdb71b22bba262fe6e63eecee3e28e343d3715.md` in the cycle evidence root.
- **Prevention:** Before live execution, check the event reader against plain and ANSI-prefixed JSON samples. Preserve raw output, normalize only color codes in a derived stream, and reconcile exact expected, selected, executed, and terminal IDs. Report wrapper and native exits separately; treat a zero-event parse as an accounting failure, not a test verdict.
