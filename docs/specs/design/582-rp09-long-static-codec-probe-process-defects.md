# #582 RP09: процессные дефекты пробы статического `long[]` кодека

Область: самостоятельный цикл `582-rp09-long-static-codec-probe`, `N1/r1/n1`. Статус: `.pdca/status/582-rp09-long-static-codec-probe-1.md`. Указанные ниже свидетельства находятся в `.pdca/582-rp09-long-static-codec-probe/rv1/`.

## `RP09-CODEC-EVALUATION-TRAILER` — вывод анализатора

- **Симптом и причина:** MSBuild evaluation завершился с exit `0`, но анализатор DO прочитал строку launcher `run=effective exit=0` после JSON как часть документа.
- **Влияние:** первый launcher завершился с exit `1` до build/discovery/live. Один локальный фикс анализатора, без изменения кандидата или счётчиков; live-допуск не был потрачен в первой попытке.
- **Свидетельства:** `attempts/pre-live-01/full.log:629–659`, `evaluation-replay.log`, `full.log:628–634`.
- **Предотвращение:** отделять машинный вывод от журналирования; заранее проверять разбор на сохранённом выводе в точном формате launcher.

## `RP09-CODEC-PROBE-SEMANTICS` — связь доказательств в первом handoff

- **Симптом и причина:** первые receipts фиксировали OID, payload и `test-passed`, но первый handoff не связал явно осмотренный terminal с исполненным, а две строки и проверку всей последовательности — с фактически собранным и запущенным кейсом.
- **Влияние:** `RP09-CODEC-01/02` были `unverified`; потребовался один evidence-only раунд, без нового live, SDK, попытки или ревизии. Дефект продукта не установлен.
- **Свидетельства:** `check-original-round0.md:7–13`, `do-round1-original.md:3–4`, `guard-round1.log:8–19`, `check-original-round1.md:7–11`.
- **Предотвращение:** в первый handoff включать наблюдаемую цепочку от snapshot параметров до исполнения того же terminal и первичную связь «исходник → compile receipt → загруженная сборка → native terminal JSON» для фикстуры и assertion.
