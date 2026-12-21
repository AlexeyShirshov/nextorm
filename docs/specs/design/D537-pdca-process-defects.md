# D537 — процессные дефекты PDCA-цикла #538 (N=1/r=2/n=1)

Внутренняя спецификация процессных дефектов цикла #538 (коллекция `ir-migrations`, оверлей `pdca-dotnet`). Публичная документация на этот файл не ссылается. Содержание — строго по ретроспективе `.pdca/538/rv1/attempts/n1/check-retrospective-r1.md` §2.1.

## PROC-C3-1

- **Ключ:** `PROC-C3-1` (minor, неблокирующий).
- **Симптом:** `.pdca/status/538.md` §Git state (до ACT-фикса — строка 89) нёс scout HEAD `5a47fc57a953c2541bf1f76814090b5ea646d058` вместо замороженного `bbfd035503bc15288ab48eeda193823233eb34fb` на ветке `issue-459-ir-fusion`.
- **Причина:** HEAD сменился между r1 и DO — новый HEAD записан в §PLAN record r2 (`.pdca/status/538.md:47`), — но §Git state при старте DO и на freeze не пересинхронизирован; отдельного шага синхронизации в evidence нет. Freeze-манифест, handoff и лог 030 едины на `bbfd0355…`, поэтому identity кандидата не пострадала.
- **Влияние на попытки/сроки:** 0 попыток, 0 дней rework — CHECK зафиксировал stale-запись одним абзацем как не-расхождение identity; гейт-разрыва между PLAN и DO цикл не создал (ожидание ALL-barrier коллекции — не дефект).
- **Доказательства:** `.pdca/538/rv1/attempts/n1/check-report-r1.md:13` (§1), `:79` (§5); `.pdca/538/rv1/attempts/n1/check-retrospective-r1.md:51` (§2.1); `.pdca/status/538.md:47,89` (до ACT-фикса); `.pdca/538/rv1/attempts/n1/freeze-manifest-r1.md:3`.
- **Мера предотвращения:** на старте DO и на freeze — обязательная сверка §Git state с манифестом (HEAD + branch) одним движением с §PLAN record; ACT при обновлении статуса приводит §Git state в соответствие и проставляет ключ в Defect history. В цикле #538 фикс применён в ACT одной строкой статуса.
