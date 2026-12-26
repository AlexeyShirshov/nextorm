# N28 — процессные дефекты изолированного evidence-only запуска

Запись относится только к N28/r2/n1/3, 2026-12-18. Кандидат `666a4b23b90929639d4e2df86223510cee6caa69` и принятая база `41e8647123043626c03932ba6c491a8bc0dc9534` не меняются; это не продуктовые дефекты, не новая попытка и не вердикт. Подтверждённые CHECK находки сохранены в `.pdca/issue-461-462-pginline/rv1/N28-K-461-TX-ASYNC-SAVEPOINT-RELEASE/check-report-N28-r2-isolated-env.md`; дополненный реестр запусков — в `accounting/run-register.md` того же подкорня.

## `N28-build-location-conflict`

**Симптом.** Владелец разрешил отдельную изолированную копию только для исполнения (`isolated-env/plan-clarification-isolated-env-r2.md:1–7`), и сборка была выполнена из `/work/tree` под `.pdca/.../isolated-env`. При этом полный inline CHECK-контракт требует сохранять кандидат в его checkout, не помещать копии изменённых продуктовых файлов под `.pdca/**` и собирать оригинальный кандидат, а не копию (`check-handoff-N28-r2-isolated-env-blocker.md:48–54,405–411`). FINDING 1 CHECK: успешная сборка копии не может засчитываться как выполнение этой обязательной процедуры (`check-report-N28-r2-isolated-env.md`, Находка 1).

**Причина.** Два обязательных указания — общий CHECK/build-контракт и отдельное разрешение владельца/уточнение PLAN на изолированную среду — не были явно согласованы до запуска; исполнение пошло по уточнению PLAN, не устранив конфликт полномочий.

**Эффект.** Сборка дала evidence о кандидате, но не стала принятой процедурой R28; новые попытки/счётчики не расходованы, `R28.1–R28.3` остаются `unverified`; требуется решение PLAN/драйвера без ослабления критериев.

**Предотвращение.** До запуска явно сверять общий контракт с разрешённой владельцем/PLAN средой и фиксировать согласованное правило места сборки в самом PLAN/контракте; при конфликте останавливаться до его разрешения и не выдавать изолированный результат за выполнение несогласованной обязательной процедуры.

**Указатели.** `isolated-env/execution-report.md:5–13`; `isolated-env/plan-clarification-isolated-env-r2.md`; `check-handoff-N28-r2-isolated-env-blocker.md:48–54,405–411`; `check-report-N28-r2-isolated-env.md`, Находка 1.

## `N28-linux-wrapper-deviation`

**Симптом.** Проектный `AGENTS.md` требует для каждого build-capable `.NET`-вызова на Linux/WSL использовать `python3 tools/dotnet-capped.py`. В контейнере `python3` отсутствовал, и был выполнен самодельный `dotnet-capped-sh` (`isolated-env/scripts/dotnet-capped-sh:1–3,33`; `isolated-env/execution-report.md:13`). CHECK подтвердил это как процессное отклонение, не продуктовый дефект (`check-report-N28-r2-isolated-env.md`, Находка 2).

**Причина.** Интерпретатор и предустановленный wrapper не были проверены до старта build; при обнаружении отсутствия `python3` исполнение продолжилось с локальной заменой вместо остановки и согласования инструмента/среды.

**Эффект.** Canonical build с `dotnet-capped-sh` не соблюдает буквальное правило проекта; это влияет на зачёт процедуры, не на продукт; попытка не увеличивалась.

**Предотвращение.** Проверять наличие `python3` и требуемого wrapper в предусловиях выбора среды; при их отсутствии останавливать запуск и передавать выбор PLAN/драйверу; не подменять обязательный инструмент самодельным эквивалентом без явного согласования.

**Указатели.** `isolated-env/execution-report.md:13`; `isolated-env/scripts/dotnet-capped-sh:1–3,33`; `check-report-N28-r2-isolated-env.md`, Находка 2.

## `N28-runtime-policy-cause-unverified`

**Симптом.** Факт сбоя запуска подтверждён: первый прогон — `IOException`, errno 22; второй — `PgNativeException: ... Operation not permitted` при `PgInline.Open`. Также подтверждены наличие seccomp и отказ отдельной команды `unshare -Ur`. Однако CHECK установил, что точная причина на уровне политики ядра не подтверждена: отдельный `unshare -Ur` проверяет не те же flags, что `unshare(CLONE_FS | CLONE_FILES)` PgInline (`check-report-N28-r2-isolated-env.md`, Находка 3). В `runtime-blocker-diagnosis.log:15–19` вывод был сформулирован как подтверждённая причина (seccomp/capability boundary), что шире имеющихся данных.

**Причина.** Обобщение отдельного отказа `unshare -Ur` и списка capabilities/seccomp на конкретный вызов PgInline без эквивалентного наблюдения тех же flags.

**Эффект.** Диагностический вывод переоценивает установленную причину; `R28.1–R28.3` остаются `unverified`; новые попытки не расходуются. Нельзя повторять отказанную операцию, искать обход или расширять capabilities/права.

**Предотвращение.** В отчётах разделять наблюдаемый факт (ошибка, errno, наличие seccomp) и неустановленную причину; не переносить вывод с других flags/операций; фиксировать отсутствие точного механизма как `unknown` до разрешённого эквивалентного наблюдения.

**Указатели.** `isolated-env/evidence/live-pginline-integration.log:12`; `isolated-env/evidence/live-pginline-integration-attempt2.log:12,1065–1067`; `isolated-env/evidence/runtime-blocker-diagnosis.log:15–19`; `check-report-N28-r2-isolated-env.md`, Находка 3.

## `N28-run-ledger-gap`

**Симптом.** Существующие журналы сохранили отдельные запуски, но не для каждого старта содержали полные argv и фактический exit status. CHECK зафиксировал пробел учёта (Находка 4 `check-report-N28-r2-isolated-env.md`). Часть сведений об exit/elapsed оказалась в существующих host shell-output файлах, которые не были перенесены в evidence-лог при запуске; полный host argv не сохранился.

**Причина.** Запуск перенаправлял только stdout/stderr инструмента в лог; метаданные запуска (точный argv, время старта, exit status) не записывались атомарно в evidence-файл в начале/конце запуска.

**Эффект.** Потребовалось дополнить реестр по существующим host-записям (`accounting/run-register.md`, `accounting/host-shell-out/`, `accounting/evidence-logs.sha256`); часть фактов (точный внешний argv, время старта) осталась неизвестной; перезапуск не требовался и не выполнялся.

**Предотвращение.** При каждом запуске заранее создавать в evidence-корне структурированную запись с точным argv, рабочим каталогом, хэшем кандидата и временем старта, а по завершении атомарно дописывать exit status и время окончания; не смешивать копии и оригиналы логов и не восстанавливать отсутствующие поля по памяти.

**Указатели.** `check-report-N28-r2-isolated-env.md`, Находка 4; `accounting/run-register.md`; `accounting/host-shell-out.sha256`; `accounting/evidence-logs.sha256`.

**Повторение (N28/r2/n1/3, CHECK accounting6, 2026-12-18).** CHECK подтвердил повтор доказательного пробела уже для run3 unit executions: `2054/7/4491` исполненных native `TestUniqueID` подтверждены, но полного host-captured argv для этих запусков нет; шаблон DO не является host receipt (`check-report-N28-r2-accounting6.md`, Находка 3, SHA-256 `A1F44FA98B004A3688C35AB29D42BA4665A9135C2FB13E37C9FB8492A70D7CB2`; `followup-accounting4/discovery-reconciliation.md`). Причина отсутствия записи остаётся неустановленной; точный argv run3 — `unknown`, не реконструировался. В новом discovery-ране `N28-regressions-discovery` round 1 (`regressions-discovery-run1/run-ledger.json`/`run-ledger.txt`) фактические host argv, timestamps и exit зафиксированы; отсутствующий внешний host shell receipt явно помечен `unknown`. Продуктовых/тестовых исправлений 0; прежние записи и указатели сохранены.

## `N28-privilege-boundary-repeat`

**Симптом.** Предыдущий CHECK для isolated-env прямо указал: не повторять отказанную операцию, не искать обход и не расширять capabilities или права (`check-report-N28-r2-isolated-env.md:23`, Находка 3). В clean-checkout прогоне новый контейнер получил дополнительную capability `SYS_ADMIN` (`clean-checkout-run/attempt2-container-start.log:1–2`; `clean-checkout-run/attempt2-isolation-and-caps.log`: `CapEff=CapBnd=00000000a82425fb`, `--cap-add SYS_ADMIN`, не `--privileged`), после чего были повторно выполнены preflight (`renameat2`/`unshare`) и PgInline-тесты (`clean-checkout-run/execution-report.md:17–22,36–39`; `clean-checkout-run/attempt2-preflight-syscalls.log`; `clean-checkout-run/attempt2-live.log`). Отсутствие полного privileged-режима не отменяет факта расширения capability. Новое PLAN disposition/разрешение владельца на настройку конфигурации (`clean-checkout-run/plan-disposition-clean-checkout-r2.md`) появилось после прежнего CHECK и не отменяет вышестоящую границу. Новый CHECK подтвердил находку как высокую и маршрутизировал `not accepted → PLAN`; определение допустимости/детерминация не сделаны, продуктовый дефект не установлен (`check-report-N28-r2-clean-checkout.md`, Находка 1).

**Причина (наблюдаемая).** Конфигурация контейнера с `--cap-add SYS_ADMIN` была выбрана как необходимая для прохождения preflight; при этом не было предварительного решения PLAN о снятии или изменении ранее записанной границы «не расширять capabilities/права». Требуется PLAN-разбирательство конфликта; вывод о виновности или обходе здесь не делается.

**Эффект.** Новый прогон дал 118/118 passed, exit 0, но его допустимость не подтверждена; `R28.1–R28.3` остаются `unverified`; счётчики `N28/r2/n1/3` не увеличены; прежние неуспешные логи и новый зелёный лог сохранены как наблюдения. До решения PLAN нельзя повторять отклонённую операцию, менять security-политику среды или запускать новые проверки (`check-report-N28-r2-clean-checkout.md`, маршрут).

**Предотвращение.** До любого изменения capability/security-политики сверять его с последним CHECK-ограничением и при конфликте останавливаться до решения PLAN; не считать разрешение на конфигурацию среды согласием на обход вышестоящей границы; фиксировать точный факт расширения и его основание до запуска.

**Указатели.** `check-report-N28-r2-clean-checkout.md`, Находки 1–3 и маршрут; `check-report-N28-r2-isolated-env.md:23`; `clean-checkout-run/attempt2-container-start.log:1–2`; `clean-checkout-run/attempt2-isolation-and-caps.log`; `clean-checkout-run/plan-disposition-clean-checkout-r2.md`; `clean-checkout-run/execution-report.md:17–22,36–39`; `clean-checkout-run/attempt2-preflight-syscalls.log`; `clean-checkout-run/attempt2-live.log`.

**Связь с прежним реестром N28.** `N28-build-location-conflict` и `N28-linux-wrapper-deviation` не повторены в новом прогоне в прежней форме: сборка и запуск выполнены в чистом Git checkout вне `.pdca` с обязательным `python3 tools/dotnet-capped.py`, commit/tree и 4958 tracked inputs проверены до и после; старые исторические находки и логи не стёрты (`check-report-N28-r2-clean-checkout.md`, Находка 2). `N28-runtime-policy-cause-unverified` остаётся в силе: новый прогон изменил одновременно файловую систему и capability, поэтому не изолирует причину прежнего отказа и не доказывает конкретную политику ядра (Находка 3). `N28-run-ledger-gap` в новом прогоне не повторён: точные argv, exit, timestamps и логи зафиксированы в `clean-checkout-run/execution-report.md` и `clean-checkout-run/evidence-sha256.txt`. Новый ключ `N28-privilege-boundary-repeat` связан с `N28-runtime-policy-cause-unverified` как последующее действие после ранее записанной границы; он не отменяет и не заменяет старые ключи. Проверка/зачёт не выполнены; новых попыток/исправлений 0.

**Переоценка CHECK run2.** В `check-report-N28-r2-run2.md` (SHA-256 `B5C65F84B336E66DD5CB7C363ECB116A3CFA1E3C9364AFF024440F6BBF4E69AF`) CHECK отозвал вывод о подтверждённом повторном нарушении границы именно для run2: он был шире предъявленного основания; run2 допустим к оценке в пределах зафиксированного профиля. Это не ретроактивное разрешение для run1 и не PASS кандидата. Факт дополнительной capability подтверждён; прежняя запись о run1 и его неакцептованном результате остаётся исторической. `N28-release-released-point` остаётся `unverified`; R28.1–R28.3 остаются `unverified` (точные остаточные пробелы — в CHECK report); CHECK остаётся pending до подтверждения изменившейся доступности хоста. Счётчики `N28/r2/n1/3` и попытка не меняются; новых запусков/исправлений 0.

## `N28-win-aot-guard-oracle`

**Симптом.** В проверочном коде Windows x64 Native AOT run (`win-aot-run1/probe/Program.cs:103–112`) `catch (InvalidOperationException)` охватывает и собственный sentinel: если `RollbackToSavepointAsync` не бросит исключение, брошенный внутри `try` sentinel типа `InvalidOperationException` может быть перехвачен тем же catch и вывести `RELEASE_GUARD_OK`. В фактическом запуске сырой лог содержит конкретное API-сообщение `...already released...`, а не сообщение sentinel (`win-aot-run1/probe-run.log:19–20`), поэтому результат этого запуска не подменён; ранее закрытый R28.2 не переоткрывается (`check-report-N28-r2-accounting8.md`, Находка 3).

**Причина.** Негативный oracle строился внутри того же `try/catch`, который ожидал `InvalidOperationException`, без отдельного sentinel-типа/флага или проверки точного API-сообщения; это слабость harness, не продукта.

**Эффект.** Для данного запуска вывод подтверждён сырым сообщением API; при отсутствии сырого вывода такой guard-oracle мог бы дать ложноположительный результат. Продуктовый дефект не установлен; попытки/счётчики не менялись; CHECK accounting8 зафиксировал находку как process weakness.

**Предотвращение.** В негативных guard-пробах использовать отдельный sentinel-тип/флаг либо проверять точное сообщение/условие API; не перехватывать собственный sentinel тем же catch; сохранять сырой вывод и отличать отсутствие исключения от ожидаемого API-отказа.

**Указатели.** `check-report-N28-r2-accounting8.md`, Находка 3; `win-aot-run1/probe/Program.cs:103–112`; `win-aot-run1/probe-run.log:19–20`. Предыдущие записи и указатели сохранены; процессных исправлений 0 (bookkeeping only).
