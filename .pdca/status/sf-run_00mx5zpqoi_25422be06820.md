# Кампания #423 — возобновление

## Campaign state

Status: blocked
Mode: autonomous
Form: incremental   Overlay: pdca-dotnet
Goal: #423 по исходной хартии, §Goal and measurement; активный шаг — I-08 — ручной переход PostgreSQL `text NULL` → `text NOT NULL` после backfill.
Global acceptance: I-01–I-09 и P-01–P-05 по исходной хартии, §Acceptance and completion; BASE-01 по PLAN r1.
Recipe: исходная хартия, строки 13–20; применение к S16 — PLAN r1, строки 14–25.
Allowed surface: только NextORM в текущем постоянном worktree, по исходной хартии §Constraints и исходному PLAN, строки 43–50; Scaffold вне поверхности. Принятый срез шага 15 не ограничивает кампанию: I-08 — адресный отказ MySQL/InnoDB для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути. Принятый срез шага 14 не ограничивает кампанию: I-08 — адресный отказ SQLite для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути. Принятый срез шага 13 не ограничивает кампанию: I-08 — диагностика PostgreSQL для `text NULL → text NOT NULL` без гарантии или правила заполнения. Срез ClickHouse шага 12 принят и не ограничивает кампанию. Срез SQL Server шага 11 принят и не ограничивает кампанию. Срез MariaDB шага 10 принят и не ограничивает кампанию. Срез MySQL шага 9 принят и не ограничивает кампанию. Срез SQLite шага 8 принят и не ограничивает кампанию. Срез PostgreSQL шага 7 принят и не ограничивает кампанию. Срез ClickHouse шага 6 принят и не ограничивает кампанию. Срез SQLite шага 5 принят и не ограничивает кампанию. Срез MariaDB шага 4 принят и не ограничивает кампанию. Срез MySQL шага 3 принят и не ограничивает кампанию. Срезы SQL Server шага 2, PostgreSQL шага 1 и четырёхпровайдерный срез исторического шага 12 не ограничивают кампанию. Принятый срез шага 16 не ограничивает кампанию: I-08 — адресный отказ MariaDB/InnoDB для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути. Принятый срез шага 17 не ограничивает кампанию: I-08 — адресный отказ SQL Server для `nvarchar(max) NULL → nvarchar(max) NOT NULL` и сохранение аддитивного пути. Принятый срез шага 18 не ограничивает кампанию — I-08 — адресный отказ ClickHouse для `Nullable(String) → String` и сохранение аддитивного пути. Принятый локальный срез шага 19 — I-08 — ручной backfill одной неключевой колонки PostgreSQL `text NULL` через штатный goose без изменения схемы. Активный локальный срез шага 20 — I-08 — ручной переход PostgreSQL `text NULL` → `text NOT NULL` после backfill.
Increment unit: принятый ограниченный сценарий по закреплённому PLAN текущего шага.
Floor: —   Target: следующее решение по оставшимся требованиям хартии после приёмки шага 2.
Preparation ref: `.pdca/sf-run_00mx5zpqoi_25422be06820/preparation.md@r1` (SHA-256 `e1685f8b593777f1348b4b69ad68f4ecd64e2477637676b99b08a009340a0f4a`)
Commit policy: auto (явный запрос; только после независимой приёмки, без push и merge).
Constraints: исходная хартия `.pdca/sf-run_00mx4srknc_2774d23448ca/preparation.md@r1`, §Constraints; PLAN r1, строки 23–32.
Effort accounting: оценка не задана; не предел.
Baseline evidence: см. §Baseline record.
Evidence root: шаг 14: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1`; шаг 13: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1`; шаг 8: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1`; шаг 7: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1`; шаг 6: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1`; `.pdca/sf-run_00mx5zpqoi_25422be06820/rv1`; шаг 1: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1`; шаг 2: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1`. Шаг 3: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1`. Шаг 4: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1`. Шаг 5: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1`. Шаг 9: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1`. Шаг 10: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1`. Шаг 11: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1`. Шаг 12: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1`. Шаг 15: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1`. Шаг 16: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1`. Шаг 17: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1`. Шаг 18: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1`. Шаг 19: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1`. Шаг 20: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1`. Шаг 23: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1`.
Steps: исторические 1–16 — `.pdca/status/sf-run_00mx4srknc_2774d23448ca.md:20–51` без изменений.
Steps: 1 → принятый исторический шаг 15, `1134b822a3584be83f60731c9c633f45894bd4bd` → без кредита → pending → §Step 1 / PLAN record.
Steps: 1 → принятый исторический шаг 15 → кредит: S16 → accepted → `7b868a0afea780799317b76b0d33250d2c8e5f16`, {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa.md", "sha256": "d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa"}
Steps: 2 → принятый S16, `7b868a0afea780799317b76b0d33250d2c8e5f16` → без кредита → pending → §Step 2 / PLAN record.
Steps: 2 → принятый S16 → кредит: управление простым FK SQL Server → accepted → `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`, {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3.md","sha256":"1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3"}
Steps: 3 → принятый шаг 2, `be0a6d59061cdbe19ec1d63c5c9c7617187bd564` → без кредита → pending → §Step 3 / PLAN record.
Steps: 3 → принятый шаг 2 → кредит: управление простым FK MySQL/InnoDB → accepted → `c6f79338fe136d94f5ff3486215f935141b8e4ef`, {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8.md","sha256":"9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8"}
Steps: 4 → принятый шаг 3, `c6f79338fe136d94f5ff3486215f935141b8e4ef` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-e19f3507b1d563b2d1973b9549c338cc550c0e22b9518b513c057a73bd5e3c2a.md","sha256":"e19f3507b1d563b2d1973b9549c338cc550c0e22b9518b513c057a73bd5e3c2a"}
Steps: 4 → принятый шаг 3 → кредит: простой FK MariaDB/InnoDB → accepted → `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10`; §Step 4 / CHECK record
Steps: 5 → принятый шаг 4, `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10` → без кредита → pending → §Step 5 / PLAN record.
Steps: 5 → принятый шаг 4 → кредит: явный FK SQLite Initial → accepted → `231ffc9db8fb8d11ab342377bf01abfbc73dc270`; §Step 5 / CHECK record
Steps: 6 → принятый шаг 5, `231ffc9db8fb8d11ab342377bf01abfbc73dc270` → без кредита → pending → §Step 6 / PLAN record.
Steps: 6 → принятый шаг 5 → кредит: адресный отказ ClickHouse для физического FK и сохранение обычного пути миграций → accepted → `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`; §Step 6 / CHECK record
Steps: 7 → принятый шаг 6, `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759` → без кредита → pending → §Step 7 / PLAN record.
Steps: 7 → принятый шаг 6 → кредит: адресная диагностика PostgreSQL для text → integer без правила преобразования; аддитивный путь сохранён → accepted → `d68ef57891d8e583982562ce5bf22c9cdab62959`; §Step 7 / CHECK record
Steps: 8 → принятый шаг 7, `d68ef57891d8e583982562ce5bf22c9cdab62959` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-7aee4f572ad90265972c80383dba309490e4a965b4117abb4d21f61a93823b4f.md","sha256":"7aee4f572ad90265972c80383dba309490e4a965b4117abb4d21f61a93823b4f"}
Steps: 8 → принятый шаг 7 → кредит: адресная диагностика SQLite TEXT → INTEGER; аддитивный путь сохранён → accepted → `29b9ac140264d016e4655d587f03021fbde6d10e`; §Step 8 / CHECK record
Steps: 9 → принятый шаг 8, `29b9ac140264d016e4655d587f03021fbde6d10e` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2.md","sha256":"3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2"}
Steps: 9 → принятый шаг 8 → кредит: адресный отказ MySQL TEXT → INT и сохранение аддитивного пути → accepted → `ff6296045b43029897d45fc1581a5b7de3aac9d0`; §Step 9 / CHECK record
Steps: 10 → принятый шаг 9, `ff6296045b43029897d45fc1581a5b7de3aac9d0` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163.md","sha256":"ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163"}
Steps: 10 → принятый шаг 9 → кредит: адресный отказ MariaDB TEXT → INT и сохранение аддитивного пути → accepted → `49d5fcffa59160d7c3dc4b69c425036428081a4d`; §Step 10 / CHECK record
Steps: 11 → принятый шаг 10, `49d5fcffa59160d7c3dc4b69c425036428081a4d` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe.md","sha256":"84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe"}
Steps: 11 → принятый шаг 10 → кредит: адресный отказ SQL Server nvarchar(max) → int и сохранение аддитивного пути → accepted → `084e6899ea10b812911f7fb69e3ff2c72c5dbe7b`; §Step 11 / CHECK record
Steps: 12 → принятый шаг 11, `084e6899ea10b812911f7fb69e3ff2c72c5dbe7b` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1.md","sha256":"4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1"}
Steps: 12 → принятый шаг 11 → кредит: адресный отказ ClickHouse String → Int32 и сохранение аддитивного пути → accepted → `009681bda7806cd16c91d44c0ac3d9d80b629578`; {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f.md", "sha256": "4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f"}
Steps: 13 → принятый шаг 12, `009681bda7806cd16c91d44c0ac3d9d80b629578` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51.md","sha256":"2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51"}
Steps: 13 → принятый шаг 12 → кредит: адресный отказ PostgreSQL для nullable text → NOT NULL и сохранение аддитивного пути → accepted → `e9251f26711963508721d330b2299d38a4886198`; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242.md","sha256":"ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242"}
Steps: 14 → принятый шаг 13, `e9251f26711963508721d330b2299d38a4886198` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b.md","sha256":"25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b"}
Steps: 14 → принятый шаг 13 → кредит: адресная диагностика SQLite для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути → accepted → `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27.md","sha256":"c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27"}
Steps: 15 → принятый шаг 14, `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e.md","sha256":"a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e"}
Steps: 15 → принятый шаг 14 → кредит: адресный отказ MySQL для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MySQL/InnoDB → accepted → `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb.md","sha256":"79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb"}
Steps: 16 → принятый шаг 15, `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7.md","sha256":"7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7"}
Steps: 16 → принятый шаг 15 → кредит: адресный отказ MariaDB для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MariaDB/InnoDB → accepted → `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2.md","sha256":"1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2"}
Steps: 17 → принятый шаг 16, `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114.md","sha256":"3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114"}
Steps: 17 → принятый шаг 16 → кредит: адресный отказ SQL Server для nvarchar(max) NULL → NOT NULL и сохранение аддитивного пути → accepted → `0ca653ac49ec5a22a3075668237df3f72b699d42`; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345.md","sha256":"278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345"}
Steps: 18 → принятый шаг 17, `0ca653ac49ec5a22a3075668237df3f72b699d42` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077.md","sha256":"e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077"}
Steps: 18 → принятый шаг 17 → кредит: адресный отказ ClickHouse для Nullable(String) → String и сохранение аддитивного пути → accepted → `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-b43997f1aaa80cd4396947603fd72201bb0a86e50d447e69936b7d5c19fd4782.md`.
Steps: 19 → принятый шаг 18, `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee.md","sha256":"d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee"}
Steps: 19 → принятый шаг 18, `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1` → кредит: ручной backfill PostgreSQL → accepted → `2774c694effd20a9abe3c0dd342aa7c80abb682e`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb.md`.
Steps: 20 → принятый шаг 19, `2774c694effd20a9abe3c0dd342aa7c80abb682e` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8.md","sha256":"4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8"}
Steps: 20 → принятый шаг 19 `2774c694effd20a9abe3c0dd342aa7c80abb682e` → кредит: ручной переход PostgreSQL text NULL → text NOT NULL после backfill с продолжением истории goose → accepted → `f41781a79c389dcc174755bacfe24af55511bfa6`; §Step 20 / CHECK record.
Steps: 21 → принятый шаг 20, `f41781a79c389dcc174755bacfe24af55511bfa6` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab.md","sha256":"7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab"}
Steps: 21 → принятый шаг 20 `f41781a79c389dcc174755bacfe24af55511bfa6` → кредит: ручная перестройка SQLite, простой FK и продолжение истории → accepted → `f01865bec531dc0906a64d5e3de2363a1e273cbc`; §Step 21 / CHECK record.
Steps: 22 → принятый шаг 21 `f01865bec531dc0906a64d5e3de2363a1e273cbc` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505.md","sha256":"03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505"}
Steps: 22 → принятый шаг 21 → кредит: ручное добавление обязательной колонки PostgreSQL с заполнением и продолжением истории → accepted → `90516bad36ee5c8302039b8625613932788cf3ba`; §Step 22 / CHECK record.
Steps: 23 → принятый шаг 22, `90516bad36ee5c8302039b8625613932788cf3ba` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}
Steps: 23 → принятый шаг 22 → кредит: ручное добавление обязательной колонки SQLite с явным заполнением и продолжением истории → accepted → `6e00db8818127cb94394b89607667136c4857b36`; §Step 23 / CHECK record.
Steps: 24 → принятый шаг 23, `6e00db8818127cb94394b89607667136c4857b36` → без кредита → pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md","sha256":"12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f"}
Steps: 24 → принятый шаг 23 → кредит: ручное добавление обязательной колонки MySQL/InnoDB с заполнением и продолжением истории → accepted → `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`; §Step 24 / CHECK record и ACT record.
Steps: 25 → принятый шаг 24 (`6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`) → кредит: ручное добавление обязательной колонки MariaDB/InnoDB с продолжением истории → accepted (4/4) → `1670849760833086e2e0f16a050254fc696b6e28` → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7.md","sha256":"484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7"}
Step 26: basis 1670849760833086e2e0f16a050254fc696b6e28 → credit pending → verdict pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59.md","sha256":"0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59"}
Step 26 final: accepted (4/4) → credited I-07/I-08 SQL Server manual required-column scenario → `19e453280dd8c534d76d707a51c10dd19a5fac6d` → §Step 26 / CHECK record, ACT record.
Step 27: basis 19e453280dd8c534d76d707a51c10dd19a5fac6d → credit pending → verdict pending → {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md","sha256":"8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e"}
Step 27 final: accepted (4/4) → credited I-07/I-08 ClickHouse manual required-column scenario → `d6772f44d1245392bdef59b8d4b6ab6970efc7cf` → §Step 27 / CHECK record, ACT record.
Current step: 27   Phase: ACT   Cycle: 1   Plan revision: r1   Attempt: 1/3
Next-step seed (step 27): I-07 / I-08 — ручное добавление обязательной колонки ClickHouse; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md","sha256":"8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e"}
Next-step seed (step 24): I-07 / I-08 — MySQL/InnoDB; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md","sha256":"12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f"}
Next-step seed: шаг 23 — I-07 / I-08, ручное добавление обязательной колонки SQLite; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}
Accepted knowledge: Шаг 24 — проверен ручной переход с явным заполнением обязательной колонки и продолжением истории в одном сценарии MySQL 8.4.11/InnoDB, §Step 24 / CHECK record; `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`. Шаг 23 — ручное добавление обязательной колонки SQLite с явным заполнением и продолжением истории, одна пара обычных таблиц и один FK; §Step 23 / CHECK record, `6e00db8818127cb94394b89607667136c4857b36`. Шаг 22 подтвердил один сценарий PostgreSQL 17.12: пять исходных строк, обязательный integer без DEFAULT и продолжение истории; `90516bad36ee5c8302039b8625613932788cf3ba`, §Step 22 / CHECK record. Шаг 21 — проверена ручная перестройка SQLite и продолжение истории, только одна пара таблиц и один FK; §Step 21 / CHECK record.  Шаг 20 — ручной переход PostgreSQL text NULL → text NOT NULL после backfill с продолжением истории goose; `f41781a79c389dcc174755bacfe24af55511bfa6`, §Step 20 / CHECK record и ACT record. Шаг 19 — проверен ручной backfill PostgreSQL без изменения схемы и повтора миграции; `2774c694effd20a9abe3c0dd342aa7c80abb682e`, §Step 19 / CHECK record и ACT record. Шаг 18 — адресный отказ ClickHouse для Nullable(String) → String и сохранение аддитивного пути; `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`, §Step 18 / CHECK record и ACT record. Шаг 17 — адресный отказ SQL Server для nvarchar(max) NULL → NOT NULL и сохранение аддитивного пути; `0ca653ac49ec5a22a3075668237df3f72b699d42`, §Step 17 / CHECK record и ACT record. Шаг 16 — адресный отказ MariaDB для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MariaDB/InnoDB; `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`, §Step 16 / CHECK record и ACT record. Шаг 15 — адресный отказ MySQL для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MySQL/InnoDB; `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`; §Step 15 / CHECK record и ACT record. Шаг 14 — адресный отказ SQLite для nullable TEXT → NOT NULL; штатный goose применяет добавление nullable колонки; `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`, §Step 14 / CHECK record и ACT record. Шаг 13: адресный отказ PostgreSQL для nullable text → NOT NULL и сохранение аддитивного пути; §Step 13 / CHECK record и ACT record.  Шаг 12: адресный отказ ClickHouse String → Int32 и сохранение аддитивного пути; §Step 12 / CHECK record и ACT record. Шаг 11: адресный отказ SQL Server nvarchar(max) → int и сохранение аддитивного пути; §Step 11 / CHECK record и ACT record. Шаг 10: адресный отказ MariaDB TEXT → INT и сохранение аддитивного пути; §Step 10 / CHECK record и ACT record. Шаг 9 принят: адресный отказ MySQL TEXT → INT без правила преобразования; аддитивный путь подтверждён на MySQL 8.4.11/InnoDB; §Step 9 / CHECK record. Шаг 8: адресная диагностика SQLite TEXT → INTEGER; аддитивный путь сохранён; `29b9ac140264d016e4655d587f03021fbde6d10e`; §Step 8 / CHECK record и ACT record. Шаг 7: адресная диагностика PostgreSQL для text → integer без правила преобразования; аддитивный путь сохранён; `d68ef57891d8e583982562ce5bf22c9cdab62959`; §Step 7 / CHECK record и ACT record. Шаг 6: адресный отказ ClickHouse для физического FK и сохранение обычного пути миграций; `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`, §Step 6 / CHECK record и ACT record. Исторические приёмки сохранены по BASE-01; S16 принят на `7b868a0afea780799317b76b0d33250d2c8e5f16`; CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa.md","sha256":"d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa"}. Простой FK SQL Server принят на `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`; см. §Step 2 / CHECK record и ACT record. Шаг 3: принят простой FK MySQL/InnoDB на `c6f79338fe136d94f5ff3486215f935141b8e4ef`; §Step 3 / CHECK record и ACT record. Шаг 4: принят простой FK MariaDB/InnoDB на `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10`; §Step 4 / CHECK record и ACT record.
Assumptions and unknowns: Доступность разрешённой тестовой ClickHouse не установлена. Доступность разрешённой тестовой MariaDB не подтверждена. Прежний блокер MySQL снят итоговым CHECK шага 3; прежний блокер SQL Server снят итоговым CHECK шага 2.
Rejected approaches: см. историю прежней кампании; прежняя остановка по границам сохранена, её причина устранена уточнением в PLAN r1, строка 12.
Deferred: Остальные требования #423 за пределами текущего среза I-04.
Previous blockers: CHECK — недоступна разрешённая тестовая PostgreSQL для S16-01/02; см. повторный CHECK.
Protected/foreign: Scaffold, исходный checkout, чужие файлы, принятые шаги и их доказательства.
Decisions: На принятой базе шага 7 закреплён PLAN шага 8; DO не открыт. На принятой базе шага 6 открыт PLAN шага 7; DO не открыт. Открыт PLAN шага 6; DO не открыт. История: исходный PLAN и приёмки S16 и шага 2 сохранены. PLAN шага 3 закреплён без изменений; Итоговый CHECK принял только шаг 3; ACT завершён. На принятой базе шага 3 закреплён PLAN шага 4; DO не открыт. На принятой базе шага 8 закреплён PLAN шага 9; DO не открыт. На принятой базе шага 9 закреплён PLAN шага 10; DO не открыт. Шаг 10 принят, ACT завершён; на принятой базе закреплён PLAN шага 11, DO не открыт. Шаг 11 принят, ACT завершён; следующий шаг не открыт. На принятой базе шага 11 открыт PLAN шага 12; DO не открыт. Шаг 12 принят, ACT завершён; следующий шаг не открыт. На принятой базе шага 12 закреплён PLAN шага 13; DO не открыт. На принятой базе шага 13 закреплён PLAN шага 14; DO не открыт. На принятой базе шага 14 закреплён PLAN шага 15; DO не открыт. На принятой базе шага 15 закреплён PLAN шага 16; DO не открыт. На принятой базе шага 16 закреплён PLAN шага 17; DO шага 17 не открыт. На принятой базе шага 17 закреплён PLAN шага 18; DO шага 18 не открыт. На принятой базе шага 18 закреплён PLAN шага 19; DO не открыт. P-02 остаётся открытым; триггер возврата — сопоставимая пара либо фактический результат разрешённой пробы, см. PLAN шага 19.
Defect history: исторические записи остаются в `.pdca/status/sf-run_00mx4srknc_2774d23448ca.md`; шаг 4: MDB-SCAFFOLD-LINK-SECTION — см. §Step 4 / Defect history. Шаг 5: SQLITE-PUBLIC-API-RS0016 — §Step 5 / Defect history.
Checkpoint: см. §Checkpoint.
Stop verdict: `blocked` — исход граничного PLAN, ACT завершён; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820/rv1/report-94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f.md","sha256":"94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f"}

## Original task

Точный исходный текст возобновления: `.pdca/sf-run_00mx5zpqoi_25422be06820/preparation.md@r1`, §Original task. Неизменное исходное поручение кампании: `.pdca/sf-run_00mx4srknc_2774d23448ca/preparation.md@r1`, §Original task; исходные критерии и их точный источник — §Acceptance and completion той же хартии.

## Preparation record

Ready — `.pdca/sf-run_00mx5zpqoi_25422be06820/preparation.md@r1` (SHA-256 `e1685f8b593777f1348b4b69ad68f4ecd64e2477637676b99b08a009340a0f4a`).

## Baseline record

Baseline: accepted (ранее принятая база, не новый замер).
Исторический B-01: `.pdca/sf-run_00mx4srknc_2774d23448ca-step-1/rv1/current-state.md` (SHA-256 `b1d88980155e7dcd93ddd0b7f8e645476215ec90e7cd52273704e39301f2bd83`); запись приёмки — исторический статус, строки 74–80.
Текущий сопоставимый базис из PLAN r1, строки 4, 25, 29: принятые результаты шагов 1–15 (исторический статус, строки 18–49); принятый снимок `1134b822a3584be83f60731c9c633f45894bd4bd`, CHECK и ACT шага 15 — там же, строки 1233–1237. I-05: 6/6 по исходному PLAN S16, строка 27; это не приёмка S16 или всей #423. HEAD совпадает с принятым снимком. Новый замер не проводился. Подготовка: §Preparation record.

Принятая опорная версия для шага 13: `009681bda7806cd16c91d44c0ac3d9d80b629578`, §Step 12 / CHECK record и ACT record (5/5); HEAD совпал при записи PLAN. Сопоставимость по PLAN шага 13: одинаковые схема, история и запрос без гарантии или правила заполнения; для поддерживаемого пути — те же условия PostgreSQL. Новый замер не проводился; порог 6/6 относится только к I-05.

Принятая опорная версия для шага 14: `e9251f26711963508721d330b2299d38a4886198`, §Step 13 / CHECK record и ACT record (5/5); HEAD совпал при записи PLAN. Исходное поведение SQLite на этом снимке: `src/nextorm.sqlite/Migrations/SqliteAdditiveMigration.cs:83–99` — общий отказ для выбранного перехода; результат PostgreSQL не является доказательством SQLite. По §Step 14 / PLAN record r1 сравнение требует одинаковой схемы, истории и запроса; для поддерживаемого пути — одинаковых условий SQLite. Новый замер не проводился.

Принятая опорная версия для шага 15: `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`; §Step 14 / CHECK record и ACT record (5/5), HEAD совпал. PLAN r1 шага 15 фиксирует общий исходный отказ MySQL (`src/nextorm.mysql/Migrations/MySqlMigrationDiff.cs:52–72`); сравнение при одинаковых схеме, истории и запросе без гарантии или правила заполнения, для аддитивного пути — при одинаковых условиях MySQL/InnoDB. Новый замер не проводился; доступность MySQL не подтверждена.

Принятая опорная версия для шага 16: `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`, §Step 15 / CHECK record и ACT record (5/5); HEAD совпал. PLAN шага 16 фиксирует исходный общий отказ MariaDB (`src/nextorm.mysql/Migrations/MySqlMigrationDiff.cs:61–81`); сравнение на одинаковых схеме, истории и запросе без гарантии или правила заполнения, для аддитивного пути — при одинаковых условиях MariaDB/InnoDB. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7.md","sha256":"7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7"}. Новый замер не проводился; доступность MariaDB не подтверждена.

Принятая опорная версия для шага 17: `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`, §Step 16 / CHECK record и ACT record (5/5); HEAD совпал. Исходное поведение SQL Server по PLAN шага 17: общий отказ `cannot change or remove` (`src/nextorm.sqlserver/Migrations/SqlServerMigrationDiff.cs:74–92`). Сопоставимость: одинаковые схема, история и запрос без гарантии или правила заполнения; для аддитивного пути — те же условия SQL Server. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114.md","sha256":"3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114"}. Новый замер не проводился; live-доступность SQL Server не подтверждена.

Принятая опорная версия для шага 18: `0ca653ac49ec5a22a3075668237df3f72b699d42`, §Step 17 / CHECK record и ACT record (5/5); HEAD совпал. Исходное поведение по PLAN шага 18: общий отказ `cannot change or remove` (`src/nextorm.clickhouse/Migrations/ClickHouseMigrationDiff.cs:74–91`). Сопоставимость: одинаковые схема, история и запрос без гарантии или правила заполнения; для аддитивного пути — одинаковые условия ClickHouse. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077.md","sha256":"e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077"}. Новый замер не проводился.

Опорная версия шага 19: принятый шаг 18, `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`, §Step 18 / CHECK record и ACT record; HEAD совпал. Сопоставимость по PLAN: одна схема, одинаковые исходные данные и история, одно правило заполнения и одинаковые условия PostgreSQL. Новый замер не проводился. PLAN: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee.md","sha256":"d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee"}.

Опорная версия шага 20: принятый шаг 19 `2774c694effd20a9abe3c0dd342aa7c80abb682e`, §Step 19 / CHECK record и ACT record; HEAD совпал. Принятое исходное состояние после v2: пять строк, `text`, `is_nullable=YES`, NULL отсутствуют, до поздней вставки тестовой строки и v3; точный CHECK — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb.md:7–12`. Сопоставимость: та же схема PostgreSQL, исходные данные после backfill, история и целевая модель по PLAN {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8.md","sha256":"4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8"}. Новый замер не проводился.

## Checkpoint

Basis: accepted — шаг 27, `d6772f44d1245392bdef59b8d4b6ab6970efc7cf`, §Step 27 / CHECK record и ACT record.
Incoming basis (step 27): accepted — шаг 26, `19e453280dd8c534d76d707a51c10dd19a5fac6d`, §Step 26 / CHECK record и ACT record.
Incoming basis (step 26): accepted — шаг 25, `1670849760833086e2e0f16a050254fc696b6e28`, §Step 25 / CHECK record и ACT record.
Incoming basis (step 25): accepted — шаг 24, `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`, §Step 24 / CHECK record и ACT record.
Incoming basis (step 24): accepted — шаг 23, `6e00db8818127cb94394b89607667136c4857b36`, §Step 23 / CHECK record и ACT record.
Incoming basis (step 23): accepted — шаг 22, `90516bad36ee5c8302039b8625613932788cf3ba`, §Step 22 / CHECK record и ACT record.
Incoming basis (step 22): accepted — шаг 21, `f01865bec531dc0906a64d5e3de2363a1e273cbc`; §Step 21 / CHECK record и ACT record.
Incoming basis (step 21): accepted — шаг 20, `f41781a79c389dcc174755bacfe24af55511bfa6`; §Step 20 / CHECK record и ACT record.
Incoming basis (step 20): accepted — шаг 19, `2774c694effd20a9abe3c0dd342aa7c80abb682e`; §Step 19 / CHECK record и ACT record.
Incoming basis (step 19): accepted — шаг 18, `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`; §Step 18 / CHECK record и ACT record.
Previous basis: accepted — шаг 17, `0ca653ac49ec5a22a3075668237df3f72b699d42`; §Step 17 / CHECK record и ACT record. Исходная основа сохранена в §Baseline record.
Predecessor: шаг 17, change; ACT завершён, accepted (5/5). N=1, r=1, n=1/3. Прежняя ссылка на шаг 15 в этом поле не соответствовала итоговой записи шага 17; его действительная база — шаг 16.
Predecessor (step 19): 18, change; ACT завершён, accepted (5/5); N=1, r=1, n=1/3.
Predecessor (step 20): 19, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Predecessor (step 21): 20, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step: 21, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed: шаг 21 — ручная перестройка SQLite для простого FK; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab.md","sha256":"7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab"}
Accepted knowledge: Шаг 19 — проверен ручной backfill PostgreSQL без изменения схемы и повтора миграции; `2774c694effd20a9abe3c0dd342aa7c80abb682e`, §Step 19 / CHECK record и ACT record. Шаг 18 — адресный отказ ClickHouse для Nullable(String) → String и сохранение аддитивного пути; `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`, §Step 18 / CHECK record и ACT record. Шаг 17 — адресный отказ SQL Server для nvarchar(max) NULL → NOT NULL и сохранение аддитивного пути; `0ca653ac49ec5a22a3075668237df3f72b699d42`, §Step 17 / CHECK record и ACT record. Шаг 16 — адресный отказ MariaDB для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MariaDB/InnoDB; `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`, §Step 16 / CHECK record и ACT record. Шаг 15 — адресный отказ MySQL для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MySQL/InnoDB; `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`; §Step 15 / CHECK record и ACT record. Шаг 13: адресный отказ PostgreSQL и сохранение аддитивного пути; §Step 13 / CHECK record и ACT record. Шаг 12: адресный отказ ClickHouse String → Int32 и сохранение аддитивного пути; §Step 12 / CHECK record и ACT record. Шаг 11: адресный отказ SQL Server nvarchar(max) → int и сохранение аддитивного пути; §Step 11 / CHECK record и ACT record. Шаг 10: адресный отказ MariaDB TEXT → INT и сохранение аддитивного пути; §Step 10 / CHECK record и ACT record. Шаг 9: адресный отказ MySQL TEXT → INT; поддерживаемый аддитивный путь подтверждён; §Step 9 / CHECK record и ACT record. Шаг 8: адресная диагностика SQLite TEXT → INTEGER; аддитивный путь сохранён; `29b9ac140264d016e4655d587f03021fbde6d10e`; §Step 8 / CHECK record и ACT record. Шаг 7: адресная диагностика PostgreSQL для text → integer без правила преобразования; аддитивный путь сохранён; `d68ef57891d8e583982562ce5bf22c9cdab62959`, §Step 7 / CHECK record и ACT record. Шаг 6: адресный отказ ClickHouse для физического FK и сохранение обычного пути миграций; `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`, §Step 6 / CHECK record и ACT record. простой FK SQLite Initial принят; evidence — §Step 5 / CHECK record и ACT record. История владения и попыток сохранена в записях шагов и общем журнале.
Accounting: шаг 19 n1, досбор 0/1, Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/act-commit.log`. шаг 18 n1, досбор 0/1, Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/act-commit.log`. шаг 17 n1, досбор 1/1, Recovery завершён; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/act-commit.log`. Шаг 16 n1, досбор 1/1, Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/act-commit.log`; шаг 15 n1, досбор 1/1, Recovery завершён; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/act-commit.log`. шаг 14 n1, досбор 1/1, Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/act-commit.log`. шаг 13 n1, досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/act-commit.log`. шаг 12 n1, досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/act-commit.log`. шаг 11 n1, досбор 1/1, Recovery — §Step 11 / CHECK record; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/act-commit.log`. шаг 10 n1, досбор 1/1, Recovery — §Step 10 / CHECK record; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/act-commit.log`. шаг 9 n1 — §Step 9 / CHECK record; Git — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/act-commit.log`. шаг 8 n1 — §Step 8 / CHECK record; Git — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/act-commit.log`; предыдущие попытки сохранены; результаты n1 шага 7 — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/do-result.md`.
Disposition: open
Earlier owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i7f2c95c5874d686a3736723c` (шаг 12; manual).
Previous owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i77d29a89a603fd15caec6484` (шаг 13; manual).
Outgoing owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i537b6da1606f34a2a44b6a36` (шаг 14; manual).
Prior owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_ia48f70cfae8f7130c2e23250` (шаг 15; manual).
Completed step owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i68cdcc9eaf458986b1f77235` (шаг 16; manual).
Immediate predecessor owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_ib995b53bb36e8d9753e40bd3` (шаг 17; manual).
Outgoing owner (step 18): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i0381ce75c9e021efd1306d59` (шаг 18; manual).
Completed owner (step 19): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i64420ea88c8ee9eeba92dbca` (шаг 19; manual).
CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i68cdcc9eaf458986b1f77235` (шаг 16).
Disposition CHECK: accepted (5/5, только шаг 16); ACT завершён; досбор 1/1, счётчики без изменений.
CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ib995b53bb36e8d9753e40bd3` (шаг 17).
Disposition CHECK (step 17): accepted (5/5), только шаг 17; ACT завершён.
CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i0381ce75c9e021efd1306d59` (шаг 18).
Disposition CHECK (step 18): accepted (5/5), только шаг 18; ACT завершён.
CHECK session (step 19): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i64420ea88c8ee9eeba92dbca`.
Disposition CHECK (step 19): accepted (4/4), только шаг 19; ACT завершён.
Owner: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_icd4b91bfb835148019b48b14` (шаг 20; manual).
CHECK session (step 20): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_icd4b91bfb835148019b48b14`.
Accounting (step 20): n1, досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/act-commit.log`.
Predecessor (step 22): шаг 21, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (22): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed (step 22): I-07 / I-08; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505.md","sha256":"03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505"}
Owner (step 22): ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_if670899be0b15575db00b59f.
CHECK session (step 22): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_if670899be0b15575db00b59f`.
Accounting (step 22): n1, досбор 1/1, восстановление CHECK без новой попытки; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/act-commit.log`.
Predecessor (step 23): шаг 22, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (23): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed (step 23): I-07 / I-08, SQLite; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}
Owner (step 23): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_ic3774c6d3489c2b3e22a5544` (manual).
Accounting (step 23): n1, досбор 1/1 без новой попытки; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/act-commit.log`; предыдущий учёт сохранён.
Notice: поля Goal и Allowed surface содержат локальный срез шага 20, не ограничение кампании; ранняя строка Current step в Checkpoint относится к шагу 21, действительная входная граница — шаг 22. Сценарная база SQLite — шаг 21, CHECK `f4541e56…` и `regather-history.log`: v3, SQLite 3.53.4, FK включён, пять строк, версии 0–3. Между принятыми коммитами шагов 21 и 22 изменены только два руководства; §Baseline record оставлен без изменений.
CHECK session (step 23): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ic3774c6d3489c2b3e22a5544`.
Previous resume (step 23): решение planner на принятой базе шага 23; следующий шаг не открыт.
Predecessor (step 24): шаг 23, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (24): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed (step 24): I-07 / I-08, ручное добавление обязательной колонки MySQL/InnoDB; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md","sha256":"12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f"}
Owner (step 24): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i024784bd7a9dd188b733af04` (manual).
Accounting (step 24): n1, досбор 1/1 без новой попытки; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/act-commit.log`.
Сценарная база шага 24: принятый CHECK шага 3, §Step 3 / CHECK record; `attempts/n1/recovery-2b9f9f9f/existing/sql/2_manual.sql:1–2` и `live.log:11–26` в rv1 шага 3 подтверждают заполненные таблицы и только `manual_parent` после goose v2. Это историческое исходное состояние, не доказательство текущей доступности либо нового результата. HEAD совпал с принятой версией шага 23. §Baseline record не изменён.
CHECK session (step 24): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i024784bd7a9dd188b733af04`.
Предыдущий блокер доступа (шаг 24): снят после подтверждения через `wslc.exe`; исходный CHECK сохранён в записи шага.
Recovery (step 24): `wslc.exe` — доступ подтверждён, далее тот же CHECK; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1.md","sha256":"e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1"}
Previous resume (step 24): решение planner на принятой базе шага 24; следующий шаг не открыт.
Predecessor (step 25): шаг 24, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (25): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed (step 25): I-07 / I-08, одна обязательная колонка MariaDB/InnoDB; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7.md","sha256":"484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7"}
Owner (step 25): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_ib26a684549c53fd3e08c655a` (manual).
Accounting (step 25): n1, DO начат; прежний учёт сохранён.
Сценарная основа (шаг 25): принятый CHECK шага 4, `report-8000d974…md:1–15` и `attempts/n2/recovery-1f08e561/live.log:18–42` в rv1 шага 4 — MariaDB 11.4.13/InnoDB, заполненная пара таблиц после goose v2, только ручной `manual_parent`. Сопоставление по PLAN — те же исходные строки, таблицы, история и условия; меняется одна целевая колонка. Это историческая основа, не подтверждение доступности или нового перехода. HEAD совпал с принятым шагом 24; §Baseline record не изменён.
CHECK session (step 25): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ib26a684549c53fd3e08c655a`.
Previous disposition CHECK (step 25): not accepted; один ограниченный досбор запрошен, выполнен 1/1; n1 без изменений.
Disposition CHECK (step 25): accepted (4/4); ACT завершён.
Accounting (step 25 final): n1, досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/act-commit.log`.
Accepted knowledge (step 25): одна пара таблиц MariaDB 11.4.13/InnoDB; выбранное значение 10, без постоянного DEFAULT, история продолжена, ручной FK сохранён; §Step 25 / CHECK record.
Previous resume (step 25): решение planner на принятой базе шага 25; следующий шаг не открыт.
Predecessor (step 26): шаг 25, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (26): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.; N=1, r=1, n=1/3.
Seed (step 26): I-07 / I-08, SQL Server; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59.md","sha256":"0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59"}
Owner (step 26): ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i83a167660a63706ec2bb6348 (manual); evidence `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1`.
Accounting (step 26): DO n1 выполнен; прежний учёт сохранён.
Сценарная основа (шаг 26): принятый CHECK шага 2, `report-1955fdd6…md:1–15`, `attempts/n1/recovery-live/live.log:22–46` в rv1 шага 2 — SQL Server 17.0.5065.9, заполненная пара таблиц после goose v2, только ручной `manual_parent`. Сопоставление: те же таблицы, исходные строки, история и условия; меняется одна целевая колонка. Исторический прогон не подтверждает текущую доступность. HEAD совпал с принятой версией шага 25; §Baseline record не изменён.
Disposition (step 26): open.
CHECK session (step 26): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i83a167660a63706ec2bb6348`.
Disposition CHECK (step 26): not accepted; запрошен один совместный досбор по I07-SS-REQUIRED-FILL-01 и I07-SS-REQUIRED-FILL-02 (0/1 выполнено), без новой попытки; {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e.md", "sha256": "9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e"}
Disposition final CHECK (step 26): accepted (4/4); {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d.md", "sha256": "1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d"}
Accounting (step 26 final): n1 unchanged; досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/act-commit.log`.
Accepted knowledge (step 26): SQL Server 17.0.5065.9, одна заполненная пара; v2 → v3 → v4, ручное значение 10 без постоянного DEFAULT, исходные строки и FK сохранены.
Resume: решение planner на принятой базе шага 26; следующий шаг не открыт.

Predecessor (step 27): шаг 26, change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Current step (27): change; ACT завершён, accepted (4/4); N=1, r=1, n=1/3.
Seed (step 27): I-07 / I-08, ClickHouse; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md","sha256":"8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e"}
Owner (step 27): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i22b0464e1f74f14b6eb8a5e4` (manual); evidence `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1`.
Accounting (step 27): DO n1 завершён; досборов нет; прежний учёт сохранён.
Сценарная основа (шаг 27): исторический принятый шаг 10, CHECK `.pdca/sf-run_00mx4srknc_2774d23448ca-step-10/rv1/report-6a7e08e76c94a4fadefcfa4bed19d6e2d1795cecc68c8eeacdb0e52cdf582f0b.md`, `.pdca/sf-run_00mx4srknc_2774d23448ca-step-10/rv1/recovery-live.log:1–44` и `artifacts/` того же корня. ClickHouse 25.8.33.6, `stock` после v4, `stored_number Int64` со значением 37; `MergeTree ORDER BY ()`, снимок v4 и последовательность goose подтверждены. Исторический коммит входит в текущий HEAD; сопоставление требует тех же исходных условий, меняется одна целевая колонка. Доступность live не проверялась; §Baseline record не изменён.
Disposition (step 27): CHECK not accepted; открыт один совместный досбор (0/1 выполнено) для I07-CH-REQUIRED-FILL-01 и I07-CH-REQUIRED-FILL-02; продуктовый дефект не установлен.
CHECK session (step 27): `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i22b0464e1f74f14b6eb8a5e4`.
Досбор (step 27): 1/1 использован; автономная генерация exit 0, no-op v5 и единственная аддитивная команда v6, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-offline.log`. Live не начат: не найдено разрешённое подключение, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-live-diagnostic.log`. Кандидат и защищённые файлы сверены: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-identity.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-final-identity.log`. Оценка CHECK ожидается.
Disposition (step 27, recheck): not accepted; CHECK открыт в Recovery — разрешённое подключение к тестовой ClickHouse 25.8.33.6 не найдено. Досбор 1/1 использован; новый досбор не открыт.
Disposition (step 27, recovery recheck): not accepted; сервер обнаружен, отсутствует результат live-прогона v5/v6. CHECK открыт, досбор 1/1 использован.
Disposition final CHECK (step 27): accepted (4/4); CHECK → ACT, open; {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc.md","sha256":"c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc"}
Accounting (step 27 final): N=1, r=1, n=1/3; досбор 1/1; Git `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/act-commit.log`.
Accepted knowledge (step 27): ClickHouse 25.8.33.6, один нешардированный MergeTree; явное заполнение 10 без постоянного DEFAULT и история v1–v6 сохранены.
Resume (step 27): решение planner на принятой базе шага 27; следующий шаг не открыт. N=1, r=1, n=1/3 неизменны.

## Step records

### Step 1

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-1` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — S16-01–S16-04, PostgreSQL` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: явное управление одним представимым одноколоночным FK PostgreSQL — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted` (S16 only)
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_236642a28001knDL984HUzene0` · context refs: §Preparation record, §Baseline record.
- criteria: `S16-01–S16-04; BASE-01` — точные ссылки в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-2d049bc45ba74062f44a64d3b57908eb4c8608a50d3ae3c1c87a9af039404bb9.md","sha256":"2d049bc45ba74062f44a64d3b57908eb4c8608a50d3ae3c1c87a9af039404bb9"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Кандидат реализован и заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/candidate.sha256`. Статус: ожидается независимый CHECK. Backward-compatible; исключения для существующих тестов не предоставлялись.

DO report: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-d6640635aea832428764f157b917cb05312ed8bfa1eb1fbe84c1ee5dc3d5fd9e.md", "sha256": "d6640635aea832428764f157b917cb05312ed8bfa1eb1fbe84c1ee5dc3d5fd9e"}

DO source turn: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-cfadda9480998275048ee4c8cad7f94d9acedcac2937e5475c7d2ecd15573a64.md","sha256":"cfadda9480998275048ee4c8cad7f94d9acedcac2937e5475c7d2ecd15573a64"}

Ready CHECK packet: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/check-ca5efee8924b032855af0a1bcf932557c40b3e32ff2689307d2181ef790abdff.md", "sha256": "ca5efee8924b032855af0a1bcf932557c40b3e32ff2689307d2181ef790abdff"}

#### CHECK record

CHECK source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-83fd88c6af28e3f57d661d4d7b44463c451580b78330b22b8b13f349bb3a732e.md","sha256":"83fd88c6af28e3f57d661d4d7b44463c451580b78330b22b8b13f349bb3a732e"}

Disposition: `not accepted`; CHECK → DO только для одного досбора доказательств по S16-01–S16-04 и BASE-01; независимое наблюдение scout запрошено для S16-04. Новая попытка не открывается; CHECK остаётся открытым, кандидат неизменен.

Досбор на том же кандидате: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-87f61afc7415226adb2da4b150fe6755e252d71bf0c8ed6fc91a017ad40a16f1.md", "sha256": "87f61afc7415226adb2da4b150fe6755e252d71bf0c8ed6fc91a017ad40a16f1"}. Повторный пакет CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/check-d63f6982d1a4d3dc0224a6f28aee0f9b52740b262e0646d01b3afb8620a6372b.md", "sha256": "d63f6982d1a4d3dc0224a6f28aee0f9b52740b262e0646d01b3afb8620a6372b"}. Live PostgreSQL не запущен: WSL_E_DISTRO_NOT_FOUND для wslc; независимое решение ожидается.

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-c86e826d356b6bdbda016392bec9d2ba47c30686910a7ece0a3e7ceee64d560a.md","sha256":"c86e826d356b6bdbda016392bec9d2ba47c30686910a7ece0a3e7ceee64d560a"}

Disposition: `not accepted`; CHECK открыт в Recovery. S16-01 и S16-02 остаются `unverified`: разрешённая тестовая PostgreSQL недоступна (`WSL_E_DISTRO_NOT_FOUND`, подключение не настроено). Live-прогон не начинался. Перехода нет; повторный досбор и опрос не назначены.

Recovery: разрешённая проверка доступности wslc не выявила изменений: список WSL exit 0, wslc отсутствует; запуск в wslc exit 255 (WSL_E_DISTRO_NOT_FOUND). PostgreSQL и live-проверка не запускались. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/recovery-c7161ed8/availability.log`.

Recovery: доступность PostgreSQL подтверждена; goose live exit 0 после исправления запроса каталога проверки; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/recovery-5cd33a94/live-2.log`. Пакет для того же CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/check-d54166dea39c2254c7509da42f60be0db3411d8135d7ef8555d4580d4dea7510.md", "sha256": "d54166dea39c2254c7509da42f60be0db3411d8135d7ef8555d4580d4dea7510"}. Независимое решение ожидается.

Окончательный CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa.md", "sha256": "d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa"}

Disposition: `accepted` (S16 only); CHECK → ACT. Прежний блокер снят по CHECK.

#### ACT record

Record: completed; outcome: accepted (S16 only). Кредит: явное управление простым внешним ключом PostgreSQL, S16-01–S16-04; BASE-01 сохранён. Локальный коммит `7b868a0afea780799317b76b0d33250d2c8e5f16`, 7 путей, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/act-commit.log`. #423 остаётся открытой; whole-goal CHECK не проводился.

#### Lessons learned

Независимая ретроспектива завершена: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-0b22c42087ce8d0f34e262076901ac15d7051147782903bd090bacf968c2049b.md", "sha256": "0b22c42087ce8d0f34e262076901ac15d7051147782903bd090bacf968c2049b"}

#### Revision history

`none`

#### Defect history

Новых записей нет; см. исторический статус в §Campaign state.

#### Changed files

Создан этот статус; закреплён исходный отчёт PLAN по ссылке в §PLAN record. Изменения DO: семь путей по `.pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/candidate.sha256` (PostgreSQL migration API, тесты и гайды EN/RU); evidence и пакет по §DO result.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — created this cycle · untracked (durable on disk, not committed). Git baseline: `1134b822a3584be83f60731c9c633f45894bd4bd`. Семь путей кандидата закоммичены локально: `7b868a0afea780799317b76b0d33250d2c8e5f16`. Статус и чужие файлы не индексированы.

#### Progress log

См. [единый журнал](#progress-log-1), Step 1, N=1.

### Step 2

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-2` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-04, простой FK SQL Server` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: явное управление одним представимым одноколоночным FK SQL Server — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 2)
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_236935e19001ZcSTO8iE1hkEDi` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I04-SS-01–I04-SS-04; I04-SS-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-df462e23f1033cf446e53d23c371ec54bc3bb64fe92c86082baddc0dc9b3e9b2.md","sha256":"df462e23f1033cf446e53d23c371ec54bc3bb64fe92c86082baddc0dc9b3e9b2"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Кандидат реализован и заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/candidate.sha256`. Совместимость: backward-compatible, согласованных исключений для прежних тестов нет. База перед работой: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/pre-work-baseline.log`.

DO report: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-36a2e3b5f45c15c5a1b61ec5e5920cd059f8032195edc7713cc2439d86e50c3a.md","sha256":"36a2e3b5f45c15c5a1b61ec5e5920cd059f8032195edc7713cc2439d86e50c3a"}.

Ready CHECK packet: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-ecb98b2769f96ce1525af3ef6f0b79206cf7911a08ecd8cfb7e9d5c5a0added5.md", "sha256": "ecb98b2769f96ce1525af3ef6f0b79206cf7911a08ecd8cfb7e9d5c5a0added5"}

DO source turn: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-dd308b7443eeaa4a125dea949540134f49ffe4dc09cf4f744051d669cc9e4852.md","sha256":"dd308b7443eeaa4a125dea949540134f49ffe4dc09cf4f744051d669cc9e4852"}

#### CHECK record

CHECK source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-654d94f08aa1d740d474a592c61794d621a4c692b1fcd1f426f77031a0417fe1.md","sha256":"654d94f08aa1d740d474a592c61794d621a4c692b1fcd1f426f77031a0417fe1"}

Disposition: `not accepted`; CHECK → DO только для одного досбора доказательств I04-SS-01–I04-SS-04 без изменения кандидата. Для I04-SS-04 запрошен `pdca-scout`. CHECK остаётся открытым; новая попытка и продуктовый дефект не регистрируются.

Досбор I04-SS-01–04: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/regather-evidence.md`; SQL Server live 0/2, wslc exit 255 (WSL_E_DISTRO_NOT_FOUND), native xUnit 4/4, наблюдение EN/RU закреплено. Пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-fda0bb2392d7691df6d6cccd0f54088adfe6f9f929e3e3e36ac5a9944ea6ed80.md", "sha256": "fda0bb2392d7691df6d6cccd0f54088adfe6f9f929e3e3e36ac5a9944ea6ed80"}. Повторный CHECK ожидается.

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-2f1cfe40d3dcddb452bb355b63d2bc9ddd3b63edb98374b543b5343e22cc8a31.md","sha256":"2f1cfe40d3dcddb452bb355b63d2bc9ddd3b63edb98374b543b5343e22cc8a31"}

Disposition: `not accepted`; CHECK открыт в Recovery. I04-SS-01/02 — `unverified`: goose live 0/2, wslc exit 255 (`WSL_E_DISTRO_NOT_FOUND`), подключение не задано, goose не найден. I04-SS-03/04 и I04-SS-BASE — `met`. Досбор исчерпан; перехода, нового n или дефекта нет.

Recovery: live I04-SS-01/02, goose 2/2 сценария, exit 0; каталог и снимки совпали, две временные БД удалены. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/attempts/n1/recovery-live/live.log`. Тот же CHECK открыт; пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-a8b5ce7b45a13bc94ce233c713b3cb87bf6997c0f0c06b22e6219ad3e812f450.md", "sha256": "a8b5ce7b45a13bc94ce233c713b3cb87bf6997c0f0c06b22e6219ad3e812f450"}.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3.md","sha256":"1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3"}

Disposition: `accepted` (только шаг 2); CHECK → ACT. Ресурсный блокер снят.

#### ACT record

Record: completed; outcome: accepted (только шаг 2). Кредит: явное управление простым FK SQL Server; все пять критериев выполнены по итоговому CHECK. Локальный коммит `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`, 9 путей, exit 0. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/attempts/n1/act-commit.log`. #423 остаётся открытой.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-b46deac5e46bdaba590d81ddf7cd4ff6c30c0cc30118791b2a3ec25f15c3f424.md","sha256":"b46deac5e46bdaba590d81ddf7cd4ff6c30c0cc30118791b2a3ec25f15c3f424"}

#### Revision history

`none`

#### Defect history

Новых записей нет; прежняя история сохранена в §Campaign state.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — записан PLAN шага 2; исходный отчёт закреплён по ссылке в §PLAN record. Девять путей кандидата перечислены в `.pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/candidate.sha256`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline шага: `7b868a0afea780799317b76b0d33250d2c8e5f16`. Локальный коммит `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`, 9 путей, exit 0. Статус не включён в коммит.

#### Progress log

См. [единый журнал](#progress-log-2), Step 2, N=1.

### Step 3

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-3` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-04, простой FK MySQL/InnoDB` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: явное управление одним представимым одноколоночным FK MySQL/InnoDB — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 3)
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_236b566ef001q6FvL3B43eaP4q` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I04-MY-01–I04-MY-04; I04-MY-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-0df303e4d31a55d5bcc59d5d33a374e3f578df50f4ead302c0b14901b973317c.md","sha256":"0df303e4d31a55d5bcc59d5d33a374e3f578df50f4ead302c0b14901b973317c"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

DO started. Compatibility: backward-compatible; нет разрешения менять существующие тесты. База: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/pre-work-baseline.log`.

Кандидат реализован и заморожен на принятом HEAD; 10 путей: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/candidate.sha256`. Сборка: exit 0, 0 предупреждений/ошибок, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/build.log`; unit: exit 0, 1212/1212, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/unit.log`; xUnit scoped: exit 0, 4/4, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/history.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/history.xml`. Live MySQL/goose не запущен: `wslc` exit 255 и нет настроенного подключения/локального goose, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/live-prerequisites.log`. Доказательство I04-MY-01/02 ожидается. Сохранение базы: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/preservation.log`.

Пакет для независимого CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-408ba1ce7db08d35f49011e9f0de7b76e36de6e2e184cfffb3a4d1d897cfcf79.md","sha256":"408ba1ce7db08d35f49011e9f0de7b76e36de6e2e184cfffb3a4d1d897cfcf79"}

DO source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-dcf26aaf26ff1766d1e56e4ded50878190937ece33101e69bef9a591f9b5910d.md","sha256":"dcf26aaf26ff1766d1e56e4ded50878190937ece33101e69bef9a591f9b5910d"}

#### CHECK record

CHECK source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-c2f36fc7dba7862f12f4b63aaa4ada2bc58c1e18b8b46cb37a01486a3e38defc.md","sha256":"c2f36fc7dba7862f12f4b63aaa4ada2bc58c1e18b8b46cb37a01486a3e38defc"}

Disposition: `not accepted`; CHECK → DO только для одного досбора I04-MY-01–04 на замороженном кандидате. Для I04-MY-04 запрошено независимое наблюдение. CHECK открыт; новой попытки и продуктового дефекта нет.

Досбор I04-MY-01–04: live не запущен, wslc exit 255; офлайн-отказ 2/2 и неизменные хеши истории, наблюдение EN/RU закреплено. Тот же кандидат, повторный CHECK ожидается: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-3c58114e81ee13c909d3e11b65fbc66a8b88cde5deaaa612877a58fc7ba8d3f3.md","sha256":"3c58114e81ee13c909d3e11b65fbc66a8b88cde5deaaa612877a58fc7ba8d3f3"}

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-1ad01f15143b281914b1830a8d2ddfd4e970fd1b2004aecedd9bfd01e450210b.md","sha256":"1ad01f15143b281914b1830a8d2ddfd4e970fd1b2004aecedd9bfd01e450210b"}

Disposition: `not accepted`. CHECK остаётся открыт в Recovery: I04-MY-01/02 не подтверждены — `wslc` exit 255 (`WSL_E_DISTRO_NOT_FOUND`), goose не найден, разрешённое подключение MySQL не задано. Live-прогон не начинался. I04-MY-03/04 и I04-MY-BASE — `met`. Единственный досбор исчерпан; нового перехода, дефекта или попытки нет.

Recovery: MySQL и goose доступны, live 2/2, exit 0, две временные БД удалены. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/recovery-2b9f9f9f/live.log`. Тот же CHECK открыт: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-e3f07177c9533579ebc1efca9175ed31d4a57f4a2f8c4fb989cd3d50347b9503.md","sha256":"e3f07177c9533579ebc1efca9175ed31d4a57f4a2f8c4fb989cd3d50347b9503"}

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8.md","sha256":"9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8"}

Disposition: `accepted` (только шаг 3); CHECK → ACT. Все пять критериев выполнены; прежний ресурсный блокер снят.

#### ACT record

Record: completed; outcome: accepted (только шаг 3). Кредит: явное управление одноколоночным FK MySQL/InnoDB. Все пять критериев — `met` по итоговому CHECK. Локальный коммит `c6f79338fe136d94f5ff3486215f935141b8e4ef`, 10 путей, exit 0. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/act-commit.log`. #423 остаётся открытой; whole-goal CHECK не проводился.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-0631d64727ce61291f31ad17c2b3a0baca6151693d5e104964fe446d86b73776.md","sha256":"0631d64727ce61291f31ad17c2b3a0baca6151693d5e104964fe446d86b73776"}

#### Revision history

`none`

#### Defect history

Новых записей нет; прежняя история сохранена в §Campaign state.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — открыт PLAN шага 3; точный исходный отчёт закреплён по ссылке в §PLAN record. Изменения DO: десять путей в `.pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/candidate.sha256`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline шага: `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`. Локальный коммит `c6f79338fe136d94f5ff3486215f935141b8e4ef`, 10 путей, exit 0. Статус в коммит не включён.

#### Progress log

См. [единый журнал](#progress-log-3), Step 3, N=1.

### Step 4

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-4` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=2`
- scope: `change — I-04, MariaDB/InnoDB` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: явное управление одним одноколоночным FK MariaDB/InnoDB — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_236e197dc001JIxlIXKfDQRagz` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I04-MDB-01–I04-MDB-04; I04-MDB-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-e19f3507b1d563b2d1973b9549c338cc550c0e22b9518b513c057a73bd5e3c2a.md","sha256":"e19f3507b1d563b2d1973b9549c338cc550c0e22b9518b513c057a73bd5e3c2a"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Кандидат реализован и заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/candidate.sha256`. Build: 0 предупреждений и ошибок. Unit: MariaDB 1036/1036, MySQL 1212/1212. Live MariaDB не запускался; независимая проверка ожидается.

DO report: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-98c59f0fcdbf6c21c945a6668f4b8c5eb25539c7090b687695c6bcd17c3bef5d.md", "sha256": "98c59f0fcdbf6c21c945a6668f4b8c5eb25539c7090b687695c6bcd17c3bef5d"}

DO source turn: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-d0802d5a4899f56eca3bb92b969a392527cd5c0cfc0ad191a16103a3851eb1c1.md","sha256":"d0802d5a4899f56eca3bb92b969a392527cd5c0cfc0ad191a16103a3851eb1c1"}

Ready CHECK packet: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/check-f5811e4dc5400e33cde1ee060f73396654ee0a987483338292f94c8defcfb36c.md", "sha256": "f5811e4dc5400e33cde1ee060f73396654ee0a987483338292f94c8defcfb36c"}

Попытка n2: исправлены две ссылки I04-MDB-04; кандидат `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/candidate.sha256`.

DO report n2: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-91980fc02dbe5a797e5eb22f5f118e97dcde1bd8638a9d51dd47efb3dcd142b2.md", "sha256": "91980fc02dbe5a797e5eb22f5f118e97dcde1bd8638a9d51dd47efb3dcd142b2"}

DO source turn n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-5ab60dee0b80fc868a69e41a88d016881bcfc191034f5c5bb884158e925ed608.md","sha256":"5ab60dee0b80fc868a69e41a88d016881bcfc191034f5c5bb884158e925ed608"}

Ready CHECK packet n2: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/check-54fb26196b9cb036e16b64a8fbbb1b182832df4f55518ecd3d561a7a9414cc2d.md", "sha256": "54fb26196b9cb036e16b64a8fbbb1b182832df4f55518ecd3d561a7a9414cc2d"}

#### CHECK record

CHECK source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-1d6915a9008c6f263d08320fff40faf5e6fb3bcc1bea75d63de888dc1d641c35.md","sha256":"1d6915a9008c6f263d08320fff40faf5e6fb3bcc1bea75d63de888dc1d641c35"}

Disposition: `not accepted`; CHECK → DO только для первого объединённого досбора I04-MDB-01–I04-MDB-04 на неизменном кандидате. Для I04-MDB-04 запрошен `pdca-scout`. CHECK остаётся открытым; новой попытки и дефекта реализации нет.

Досбор: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n1/regather/summary.md`. Live MariaDB не запускался; офлайн 2/2, exit 0; наблюдение EN/RU закреплено. Пакет того же CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/check-c2ce196b287360a795247100bc4f9932bc41e2ed74a4f481674d768354118907.md", "sha256": "c2ce196b287360a795247100bc4f9932bc41e2ed74a4f481674d768354118907"}

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-73f8b0567c683a0848e4e07ff39bdeaca80d2de11eea37a29191d9d7881ea5af.md","sha256":"73f8b0567c683a0848e4e07ff39bdeaca80d2de11eea37a29191d9d7881ea5af"}

Disposition: `not accepted`; CHECK → DO для I04-MDB-04. Live I04-MDB-01/02 остаётся `unverified`; досбор исчерпан.

CHECK n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-c3c1ced20b884f19b7803b7d0608364f7cc1f5fc84d64cfc114d459019794403.md","sha256":"c3c1ced20b884f19b7803b7d0608364f7cc1f5fc84d64cfc114d459019794403"}

Disposition: `not accepted`; CHECK открыт в Recovery. I04-MDB-01/02 — `unverified`; wslc exit 255 (WSL_E_DISTRO_NOT_FOUND), разрешённое подключение не задано, goose lookup exit 1. Документация исправлена по CHECK. Второго досбора, опроса, перехода и коммита нет.

Recovery (msg_236f1b3dc001KiG87sMnAL7j0D): `wslc.exe ps` exit 0, MariaDB 11.4 запущена; 10 хешей кандидата совпали. Список контейнеров не подтверждает разрешённое подключение или доступность goose. Live не запускался; CHECK остаётся открытым. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-7e76c835/availability.log`.

Recovery: MariaDB 11.4.13/InnoDB — аутентифицированный запрос exit 0; goose v3.26.0 exit 0; кандидат неизменен. Live-миграции не выполнялись. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-bd66197b/availability.log`; пакет того же CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/check-d55b8e3506f088d7bc947d1a9bbed13246d1873537f23d5ae7f55405775ea23e.md", "sha256": "d55b8e3506f088d7bc947d1a9bbed13246d1873537f23d5ae7f55405775ea23e"}.

CHECK после Recovery: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-2c8c676229eaed5284d06ad706557ecaa51da9c65eceb3971997a716c0f8bee7.md","sha256":"2c8c676229eaed5284d06ad706557ecaa51da9c65eceb3971997a716c0f8bee7"}

Disposition: `not accepted`; тот же CHECK открыт в Recovery. MariaDB и goose доступны, но I04-MDB-01/02 остаются `unverified`: нет результатов применения миграций и сверки каталога и истории. Недоступность подключения исполнителя не установлена. Новый досбор, попытка или переход не открываются.

Recovery: goose/MariaDB, Initial и заполненные таблицы — 2/2, exit 0; временных БД не осталось. Кандидат неизменен. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-1f08e561/live.log`; повторный пакет того же CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/check-24178d499786b441fb0ca180f4ca3bf79b60ea9f55bc23dc37dd8687d7119a20.md", "sha256": "24178d499786b441fb0ca180f4ca3bf79b60ea9f55bc23dc37dd8687d7119a20"}.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-8000d974cc42d05ad0199f272778ad3bdcef40dfaa243be08cb84471d2a7194c.md","sha256":"8000d974cc42d05ad0199f272778ad3bdcef40dfaa243be08cb84471d2a7194c"}

Disposition: `accepted` (только шаг 4); CHECK → ACT.

#### ACT record

Record: completed; outcome: accepted (только шаг 4). Кредит: явное управление простым FK MariaDB/InnoDB; пять критериев met по итоговому CHECK. Локальный коммит `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10`: 10 путей, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/act-commit.log`. #423 остаётся открытой; whole-goal CHECK не проводился.

#### Lessons learned

Независимая ретроспектива: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-17f356e6f6eac96111c1d0d294f835e24a7e8eee6f692f518dd71db4624a7e61.md", "sha256": "17f356e6f6eac96111c1d0d294f835e24a7e8eee6f692f518dd71db4624a7e61"}

#### Revision history

`none`

#### Defect history

MDB-SCAFFOLD-LINK-SECTION | r1/n1 | 1 fix (r1/n2) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-73f8b0567c683a0848e4e07ff39bdeaca80d2de11eea37a29191d9d7881ea5af.md","sha256":"73f8b0567c683a0848e4e07ff39bdeaca80d2de11eea37a29191d9d7881ea5af"} | first confirmed finding; fix applied; r1/n2 recurrence refuted by CHECK {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-c3c1ced20b884f19b7803b7d0608364f7cc1f5fc84d64cfc114d459019794403.md","sha256":"c3c1ced20b884f19b7803b7d0608364f7cc1f5fc84d64cfc114d459019794403"}; no escalation

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — открыт PLAN шага 4; точный исходный отчёт закреплён по ссылке в §PLAN record. Изменения DO: 10 путей в `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/candidate.sha256`.

Попытка n2: только два документа, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/changed-paths.txt`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline шага: `c6f79338fe136d94f5ff3486215f935141b8e4ef`. Стадирования или коммита не было.

Локальный коммит `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10`; статус не включён.

#### Progress log

См. [единый журнал](#progress-log-4), Step 4, N=1.

### Step 5

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-5` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=2`
- scope: `I-04 — простой одноколоночный FK SQLite в Initial` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: явное управление простым FK в SQLite Initial — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_23719506a001fFWz13yqI6EPBs` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I04-SQLITE-01–I04-SQLITE-04; I04-SQLITE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-1ee8ab72133f15133c04d46d01b190c17e4cd9d1660d5e45afa4620a3c8ce4f9.md", "sha256": "1ee8ab72133f15133c04d46d01b190c17e4cd9d1660d5e45afa4620a3c8ce4f9"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

`running` — backward-compatible; принятый Git baseline и предрабочие хеши: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/pre-work-baseline.log`.

Кандидат готов к передаче; DO report: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-864b0fec8e2bc077f56fb703e6fa60f2844db9d067a05f60aba3e6af4b6e3c6b.md", "sha256": "864b0fec8e2bc077f56fb703e6fa60f2844db9d067a05f60aba3e6af4b6e3c6b"}

Пакет: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-22b28e21a5d92d1e285a0f951f960a0e8d600a58db8cec1fc906e75c4024bf7b.md` (SHA-256 `22b28e21a5d92d1e285a0f951f960a0e8d600a58db8cec1fc906e75c4024bf7b`).

Точный исходный отчёт DO: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-c0fd924162abe1c9871a2f3e7eba4a115d9ed100c55fb8e6c3d31e43d5f4aa3a.md", "sha256": "c0fd924162abe1c9871a2f3e7eba4a115d9ed100c55fb8e6c3d31e43d5f4aa3a"}

Попытка n2: исправление выполнено; 21 декларация в `src/nextorm.sqlite/PublicAPI.Unshipped.txt`. Кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/candidate.sha256`, восемь путей. Хеши и diff-check: exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/preservation.log`. Сборка не начата (2133392 кБ, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/preflight.log`); тесты и goose не запущены. CHECK packet: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-85052b1b06dc4f93eb03d0d60e5f4d96962adddcf37a6b5dd3307906f2570a37.md", "sha256": "85052b1b06dc4f93eb03d0d60e5f4d96962adddcf37a6b5dd3307906f2570a37"}.

Точный отчёт DO n2: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-e5546c69c9beb2d7ab322d3733cba099e38aec7839ab34315b0464aa1151fb7d.md", "sha256": "e5546c69c9beb2d7ab322d3733cba099e38aec7839ab34315b0464aa1151fb7d"}

#### CHECK record

Исходный CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-14e4d66fcfc392b5729d268b6dd8cc10246bbc69365b3ad5020e4dd5b3bcc86f.md", "sha256": "14e4d66fcfc392b5729d268b6dd8cc10246bbc69365b3ad5020e4dd5b3bcc86f"}

Disposition: `not accepted`; CHECK остаётся открытым до досбора. Запрошен один совместный досбор на том же кандидате без продуктовых правок и без новой попытки: I04-SQLITE-01–04 и I04-SQLITE-BASE; отдельное наблюдение EN/RU через pdca-scout. Досбор не начат. Дефект продукта не установлен.

Досбор выполнен: сборка exit 1 (21 RS0016, 0 предупреждений), тесты и goose не запускались. Хеши кандидата и защищённых записей совпали. Логи: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n1/regather`. Повторный CHECK на том же кандидате: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-2fcbe8d35882b4fd44f89f3ee56f79fd7b5cf8356845dd7ab009002d2a304fd9.md", "sha256": "2fcbe8d35882b4fd44f89f3ee56f79fd7b5cf8356845dd7ab009002d2a304fd9"}

Повторный CHECK r1/n1: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-7ca2b7332e43362cc835bce52efdc097055f6ead6a555c3dccc14c5b7094f033.md","sha256":"7ca2b7332e43362cc835bce52efdc097055f6ead6a555c3dccc14c5b7094f033"}

Disposition: `not accepted`; CHECK → DO на исправление SQLITE-PUBLIC-API-RS0016. Досбор на n1 исчерпан; это первое подтверждение дефекта, исправлений ещё нет.

CHECK r1/n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-c63b72f5c0863f857fab0014aa1dbbee4904949e535f791d4dd34bd97e5ec312.md","sha256":"c63b72f5c0863f857fab0014aa1dbbee4904949e535f791d4dd34bd97e5ec312"}

Disposition: `not accepted`; CHECK открыт в Recovery. Доступно 2133392 кБ при минимуме 2621440 кБ; сборка не начата, доказательства SQLite/goose отсутствуют. Досбор r1 исчерпан; новой попытки или перехода нет.

Recovery: порог памяти пройден; сборка exit 0 (0 ошибок, 0 предупреждений); SQLite Migration exit 0 (10/10). Goose не запускался. Логи: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/recovery-10f9f91c`. Пакет того же CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-a83868df5727ac391544665cf0d08319ec4a4be7ec719672b4d31d101ae351e5.md", "sha256": "a83868df5727ac391544665cf0d08319ec4a4be7ec719672b4d31d101ae351e5"}

CHECK после Recovery r1/n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-17638099350a2c76c6adcf34faea786d69abb94f5dbe938317c38ed69ffe8fd2.md","sha256":"17638099350a2c76c6adcf34faea786d69abb94f5dbe938317c38ed69ffe8fd2"}

Disposition: `not accepted`; CHECK остаётся открыт. Блокер памяти снят; повторение RS0016 опровергнуто. Открыты goose Up на файловой SQLite, сохранность ручного FK и истории и привязка выполненных тестов к native xUnit ID. Досбор r1 исчерпан; новой попытки или перехода нет.

Recovery того же CHECK: goose Initial 2/2, наблюдение FK и opt-out exit 0, native xUnit 10/10 exit 0. Логи: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/recovery-d5c8693`. Пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-467919de57359d684a8a5047c6c4cad0cbd49ff96a1ef7742738445e569917c5.md", "sha256": "467919de57359d684a8a5047c6c4cad0cbd49ff96a1ef7742738445e569917c5"}

CHECK после второго Recovery r1/n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-0a68f07a75bfb271788994c7f4cb98944cc4f52597d451b68f5bfde59bdb83a8.md","sha256":"0a68f07a75bfb271788994c7f4cb98944cc4f52597d451b68f5bfde59bdb83a8"}

Disposition: `not accepted`; CHECK остаётся открыт. I04-SQLITE-01, 02, 04 и BASE — met; I04-SQLITE-03 — unverified. Блокеры памяти и goose сняты; новый досбор, попытка или переход не назначены.

Recovery: привязка обоих native ID к выполненным утверждениям I04-SQLITE-03, включая пределы проверки; повторных запусков нет. Пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-84a5a3c8c4b2330d51c81d469f2d210acd455de7332ad8253a4cc8a689a9179d.md", "sha256": "84a5a3c8c4b2330d51c81d469f2d210acd455de7332ad8253a4cc8a689a9179d"}

CHECK после привязки native ID r1/n2: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-e337aa578f88f7fc5312731eafdc412d772d64510434fb89b8a24578e78f4919.md","sha256":"e337aa578f88f7fc5312731eafdc412d772d64510434fb89b8a24578e78f4919"}

Disposition: `not accepted`; тот же CHECK открыт в Recovery. Обе причины отказа подтверждены; у I04-SQLITE-03 не подтверждена сохранность истории снимков. Другие четыре критерия met. Досбор исчерпан; новой попытки или перехода нет.

Recovery I04-SQLITE-03: прямой offline-прогон exit 0; пустая история 0→0, заполненная 3→3 с совпадающими SHA-256. Лог: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/recovery-ef4016b/refusals.log`. Пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-b317261c8f09e73af2a7a47d43d881fbe9651e0279e35c17f526d3ce2b0d5617.md", "sha256": "b317261c8f09e73af2a7a47d43d881fbe9651e0279e35c17f526d3ce2b0d5617"}

Итоговый CHECK r1/n2: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-fa4291adbb341a980f4cf24b2b652bf134d3b2a9c6b12d6f60d3919efd760683.md", "sha256": "fa4291adbb341a980f4cf24b2b652bf134d3b2a9c6b12d6f60d3919efd760683"}

Disposition: `accepted` (только шаг 5), пять критериев met; CHECK → ACT.

#### ACT record

Record: completed; outcome: accepted (только шаг 5); 5/5 критериев met. Кредит: простой явный FK в SQLite Initial. Коммит `231ffc9db8fb8d11ab342377bf01abfbc73dc270`, восемь путей, exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/act-commit.log`). Whole-goal CHECK не проводился; #423 остаётся открытой.

#### Lessons learned

Независимая ретроспектива (completed): {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-111bff466f0c085af6f9945a2f33aa1e26e8083a7002f3828ad3042898330376.md", "sha256": "111bff466f0c085af6f9945a2f33aa1e26e8083a7002f3828ad3042898330376"}

#### Revision history

`none`

#### Defect history

SQLITE-PUBLIC-API-RS0016 | r1/n1, исправление в r1/n2 | исправлений: 1 | `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-7ca2b7332e43362cc835bce52efdc097055f6ead6a555c3dccc14c5b7094f033.md`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n1/regather/build.log` | впервые подтверждён на n1; повторение на n2 опровергнуто по `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-17638099350a2c76c6adcf34faea786d69abb94f5dbe938317c38ed69ffe8fd2.md`.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — открыт PLAN шага 5; исходный отчёт закреплён в §PLAN record. Семь путей кандидата: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/candidate.sha256`.

Попытка n2: только `src/nextorm.sqlite/PublicAPI.Unshipped.txt`; перечень добавлений: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/added-api-entries.txt`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline шага: `4e3b99e264fe76ef0a20f6cb815f19d32f1d1a10`. Стадирования или коммита не было.

Локальный коммит `231ffc9db8fb8d11ab342377bf01abfbc73dc270`; статус не включён.

#### Progress log

См. [единый журнал](#progress-log-5), Step 5, N=1.

### Step 6

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-6` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: I-04 — адресный отказ для физического FK ClickHouse · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ для явного запроса простого физического FK в ClickHouse Initial и для существующей колонки при сохранении обычного пути миграций — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_2375a3f80001hCQfczD8GG3Y37` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I04-CH-01–I04-CH-04; I04-CH-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. §Original task этого статуса: исходное поручение и критерии по точным ссылкам.

#### PLAN record

##### r1

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-20e48d4eeb3f7c0ce6a1e84ddb400cd880b1074b2b537e86d1fc5558924523c4.md", "sha256": "20e48d4eeb3f7c0ce6a1e84ddb400cd880b1074b2b537e86d1fc5558924523c4"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Точная ссылка на исходный dispatch DO: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-afcbff7d86c6c260dcc7f82070ee3ee5196bc1fb5f1a977e5c64ec2292db857f.md", "sha256": "afcbff7d86c6c260dcc7f82070ee3ee5196bc1fb5f1a977e5c64ec2292db857f"}

Исходный DO report: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-96864548dcbd26a635ab53a76c0ef86573a7686dd0e0ae773a63c1a09c586808.md", "sha256": "96864548dcbd26a635ab53a76c0ef86573a7686dd0e0ae773a63c1a09c586808"}

Кандидат реализован; live-подтверждение I04-CH-03 отсутствует. Пакет CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/check-e7abb5b456ba8166d748f165b6ad7266a2ca619d3f79140326eee6251dc14ba4.md", "sha256": "e7abb5b456ba8166d748f165b6ad7266a2ca619d3f79140326eee6251dc14ba4"}.

#### CHECK record

CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-6cd2b218179ff10e65d4e1d675f1e494dd7b8e256299c0d25732fe0df17e3ea4.md", "sha256": "6cd2b218179ff10e65d4e1d675f1e494dd7b8e256299c0d25732fe0df17e3ea4"}

Disposition: `not accepted` — только шаг 6. Разрешён один досбор на том же кандидате: I04-CH-01, I04-CH-02, I04-CH-03, I04-CH-04. Для I04-CH-04 запрошен `pdca-scout`. Продуктовая попытка, ACT и новая ревизия не открываются.

Досбор зафиксирован: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/check-regather-brief.md`; повторный пакет CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/check-47f5c616a72bfa7e07b11a18d8fa2a6a2e2129895ec574eee4b5c4a6568f6267.md", "sha256": "47f5c616a72bfa7e07b11a18d8fa2a6a2e2129895ec574eee4b5c4a6568f6267"}. Native xUnit: 2/2, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/regather/native.log`; live не запускался, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/regather/live.log`; наблюдение scout `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-872f40065457b36bd6f2fe3f3ad7c8f304aad7f2f6bb3c2956eb65a69306ab93.md`. Счётчики, кандидат и история дефектов сохранены.

Повторный CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-90edddb726b0ba957f59ebeffa89bd1ba6b38f0de3742f8273d5007c9e4c11b2.md", "sha256": "90edddb726b0ba957f59ebeffa89bd1ba6b38f0de3742f8273d5007c9e4c11b2"}

Disposition: `not accepted` (только шаг 6), 4/5 критериев met. I04-CH-03 остаётся unverified: разрешённый тестовый ClickHouse не подтверждён, goose недоступен; live-применение SQL кандидата и проверка схемы не выполнены. Досбор r1 исчерпан; CHECK открыт в Recovery до разрешённого сообщения об изменении доступности.

Recovery (разрешённая попытка доступа к wslc): `wsl.exe -d wslc -- true` exit 255, `WSL_E_DISTRO_NOT_FOUND`; `getent hosts wslc` exit 2; SSH с таймаутом exit 124. ClickHouse не создавался, goose не запускался; SHA-256 кандидата совпали (6/6). CHECK остаётся pending, без новой попытки. Лог: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/wslc-recovery.log`.

Recovery: `wslc.exe ps --no-trunc` exit 0, ClickHouse 25.8-alpine работает. Лог: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/wslc-ps.log`. Live не запускался, CHECK открыт. Пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/check-ff26cb7d7be592d8d76cf5c2a0f16c3c73ca325457fae1979dbfc47da65c508f.md", "sha256": "ff26cb7d7be592d8d76cf5c2a0f16c3c73ca325457fae1979dbfc47da65c508f"}.

CHECK после подтверждения видимости контейнера: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-a45347f99efa2428c83383280a52eb7ff82a69a9b4d0fe5cf626497435fe46d2.md", "sha256": "a45347f99efa2428c83383280a52eb7ff82a69a9b4d0fe5cf626497435fe46d2"}

Disposition: `not accepted` (только шаг 6); 4/5 критериев met. I04-CH-03 unverified: wslc.exe ps подтвердил запущенный контейнер ClickHouse, но live-применение SQL кандидата через goose и проверка итоговой схемы не выполнены. Досбор r1 исчерпан; тот же CHECK остаётся открыт в Recovery.

Recovery I04-CH-03: goose exit 0, версия 1; ожидаемая схема подтверждена сравнением, exit 0; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/live-wslc/live-final.log`. CHECK pending; пакет {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/check-55d3a5329dfbed1f469095890cad64ca04af83cd25756476921bb24f2cb981b4.md", "sha256": "55d3a5329dfbed1f469095890cad64ca04af83cd25756476921bb24f2cb981b4"}.

Итоговый CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-0cc6e40b8e42762ecb933b104075a6364e6660cc3f48584ff8b0e4e28a92ec9e.md", "sha256": "0cc6e40b8e42762ecb933b104075a6364e6660cc3f48584ff8b0e4e28a92ec9e"}

Disposition: `accepted` — только шаг 6, 5/5 met. CHECK → ACT.

#### ACT record

Record: completed; outcome: accepted (только шаг 6), 5/5 критериев met. Кредит: адресный отказ ClickHouse для физического FK и сохранение обычного пути миграций. Коммит `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`, шесть путей, exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/act-commit.log`). Whole-goal CHECK не проводился, #423 остаётся открытой.

#### Lessons learned

Независимая ретроспектива (completed): {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/report-57ed572aacbf287fdec6e83b5cced4a0317e3303dec78023b8dd25ce0a91e29f.md", "sha256": "57ed572aacbf287fdec6e83b5cced4a0317e3303dec78023b8dd25ce0a91e29f"}

#### Revision history

`none`

#### Defect history

`none` для шага 6; история кампании сохранена в §Campaign state и предыдущих шагах.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — открыт PLAN шага 6; исходный отчёт закреплён по §PLAN record. Шесть путей кандидата: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/candidate.sha256`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Принятая база и HEAD: `231ffc9db8fb8d11ab342377bf01abfbc73dc270`. Коммит `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`, шесть путей, exit 0; статус не индексировался.

#### Progress log

См. [единый журнал](#progress-log-6), Step 6, N=1.

### Step 7

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-7` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, I-08, PostgreSQL, одна существующая неключевая колонка обычной нешардированной таблицы, `text → integer` без правила преобразования · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — адресная диагностика перехода text → integer для существующей неключевой колонки PostgreSQL — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_2377ed3f5001WdLQ1OV38lCY31` · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1`.
- criteria: `I08-PG-TYPE-01–I08-PG-TYPE-04; I08-PG-TYPE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` §Original task — канонические ссылки на неизменные оригиналы.

#### PLAN record

##### r1

`{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-310e4c7b373c015b5a4c941404c2d18e3e4b6e5f42c8bf53e363128bc0c912ef.md","sha256":"310e4c7b373c015b5a4c941404c2d18e3e4b6e5f42c8bf53e363128bc0c912ef"}`

#### Approval record

`not applicable: autonomous mode`

#### DO result

Точный отчёт dispatch DO: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-61988e06a0930426e1c9f94b498d3a53dc25f6e7060421199bf2f16def117eb3.md","sha256":"61988e06a0930426e1c9f94b498d3a53dc25f6e7060421199bf2f16def117eb3"}`.

`{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-ef69403a659e71c5f5270851f36010e679d543f1cb693c5104750e24dde997b3.md","sha256":"ef69403a659e71c5f5270851f36010e679d543f1cb693c5104750e24dde997b3"}`

Замороженный кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/candidate.sha256`; n1; backward-compatible. Live proof I08-PG-TYPE-03 pending.

#### CHECK record

Точный отчёт CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-a50b3ad36014d1394ccdd0ad6d2ae826354b61b222ef30eb50f38cc9b1f37799.md","sha256":"a50b3ad36014d1394ccdd0ad6d2ae826354b61b222ef30eb50f38cc9b1f37799"}`.

`not accepted`: пять критериев `unverified`; разрешён один объединённый досбор доказательств на том же кандидате. Дефект не установлен, переход к продуктовой попытке не открыт. CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ib9b6431054b5aaa5360b773a`.

Досбор n1: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/regather-native.xml`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/regather-live.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/regather-observations.md`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/regather-history.log`; ожидается независимый recheck.

Повторный CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-10fd819beed37184a5cc3903844a931daf92e8883fae560b407e506337038804.md","sha256":"10fd819beed37184a5cc3903844a931daf92e8883fae560b407e506337038804"}`. `not accepted`, 4/5 met; I08-PG-TYPE-BASE `unverified`: сохранность записей шагов 1–6 не установлена, повреждение не доказано. CHECK остаётся открытым в Recovery; единственный досбор исчерпан.

CHECK Recovery: получено ранее подготовленное доказательство для I08-PG-TYPE-BASE: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/caller-verification.log`; независимый CHECK остаётся открытым.

Итоговый CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-a475692d02862513370c8c5489643e51bf59f28cb22fc4ee35662b2443a4531d.md","sha256":"a475692d02862513370c8c5489643e51bf59f28cb22fc4ee35662b2443a4531d"}`. Шаг 7 accepted, 5/5; whole-goal CHECK не проводился.

#### ACT record

Record: completed; outcome: accepted (только шаг 7), 5/5 критериев met. Кредит: адресная диагностика PostgreSQL для text → integer без правила преобразования; аддитивный путь сохранён. Локальный коммит `d68ef57891d8e583982562ce5bf22c9cdab62959`, 4 пути, exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/act-commit.log`). Whole-goal CHECK не проводился; #423 остаётся открытой.

#### Lessons learned

`{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-3f4f3a4cbe73f170c933e760361b6f836b54de58734bf26f0567f7eb8f5c5821.md","sha256":"3f4f3a4cbe73f170c933e760361b6f836b54de58734bf26f0567f7eb8f5c5821"}`

#### Revision history

`none`

#### Defect history

`none` — история кампании сохранена в §Campaign state и предыдущих записях.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — записан PLAN шага 7; исходный отчёт закреплён по ссылке в §PLAN record. Четыре пути кандидата: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/candidate.sha256`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline: `11f1e3ddb6930e4c5eb1367ff8f170c6a99b9759`. Локальный коммит `d68ef57891d8e583982562ce5bf22c9cdab62959`, 4 пути, exit 0; статус не включён в коммит.

#### Progress log

См. единственный общий `## Progress log`, Step 7, N=1.

### Step 8

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-8` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-08, SQLite, одна существующая неключевая колонка обычной нешардированной таблицы, TEXT → INTEGER без правила преобразования` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — адресная диагностика перехода TEXT → INTEGER для существующей неключевой колонки SQLite — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_2379d6a83001aGZrMmCnPPfVDc` · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1`.
- criteria: `I08-SQLITE-TYPE-01–I08-SQLITE-TYPE-04; I08-SQLITE-TYPE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

`{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-7aee4f572ad90265972c80383dba309490e4a965b4117abb4d21f61a93823b4f.md","sha256":"7aee4f572ad90265972c80383dba309490e4a965b4117abb4d21f61a93823b4f"}`

#### Approval record

`not applicable: autonomous mode`

#### DO result

Точный отчёт DO: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-633af62a7f656d4e2fb24587a048eb54b0e5dbd362ddb83a6285b1725feb712d.md", "sha256": "633af62a7f656d4e2fb24587a048eb54b0e5dbd362ddb83a6285b1725feb712d"}`. Кандидат заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/candidate.sha256`. Backward-compatible; существующие тесты не изменены. Обязательное исполненное доказательство ожидается: порог памяти не позволил начать сборку.

Точный исходный turn DO: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-000147594f0085f58472be63e4869e16f97618e3f97e2047a6fc065e00b09284.md","sha256":"000147594f0085f58472be63e4869e16f97618e3f97e2047a6fc065e00b09284"}`.

#### CHECK record

Исходный CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-6725120f27bdabcba0b7a71453495ef4dd26505389e1fa5639de65b5bc39d6a3.md","sha256":"6725120f27bdabcba0b7a71453495ef4dd26505389e1fa5639de65b5bc39d6a3"}`. `not accepted`: 5/5 критериев `unverified`; первый объединённый досбор на том же кандидате. CHECK остаётся открытым; дефект не установлен, попытка не меняется. Сборки только после подтверждения порога памяти. Исходный пакет: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/check-62006fb9130de1e3981c7a4a913dbe7bec9f3ba97c9bcd314d1c50f9b12b4947.md", "sha256": "62006fb9130de1e3981c7a4a913dbe7bec9f3ba97c9bcd314d1c50f9b12b4947"}`.

Один объединённый досбор: EN/RU — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/regather/docs.log`; идентичность и сохранность — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/regather/identity.log`; память — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/regather/memory.log` (exit 99, 1074896 kB; сборка, тесты и goose не запущены). CHECK pending, кандидат и счётчики неизменны. Пакет: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/check-d5e616ad5e876aff999bb71093e37ef775fdbdffed35076b3d2471003fd2341d.md", "sha256": "d5e616ad5e876aff999bb71093e37ef775fdbdffed35076b3d2471003fd2341d"}`.

Повторный CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-2e525c67f211d633e568b2644f7724d941625590dce59ed4d01268ece96fc814.md","sha256":"2e525c67f211d633e568b2644f7724d941625590dce59ed4d01268ece96fc814"}`. `not accepted`; 1/5 met (EN/RU), 4/5 unverified. CHECK открыт, ресурсный блокер: MemAvailable 1074896 kB при минимуме 2621440 kB. Единственный досбор исчерпан; дефект не установлен, перехода нет.

CHECK Recovery: порог памяти выполнен; сборка exit 0 (0 warnings/errors), SQLite tests exit 0 (12/12), goose live exit 0; baseline red не выполнен. Кандидат неизменен. Evidence: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/recovery-e78b731`; пакет: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/check-0b9452cc06730372344a8e34157c4b1a1e7e4c5f5896dc2d385c293f790e168f.md", "sha256": "0b9452cc06730372344a8e34157c4b1a1e7e4c5f5896dc2d385c293f790e168f"}`.

CHECK после восстановления: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-fd5e42e4743afdf5e78920a871cacd134a43bc2e6f4eb0803055f5781e760d57.md","sha256":"fd5e42e4743afdf5e78920a871cacd134a43bc2e6f4eb0803055f5781e760d57"}`. `not accepted`; 4/5 met, I08-SQLITE-TYPE-01 unverified: нет результата того же теста на принятой базе. Порог памяти был выполнен для состоявшейся сборки; дефект продукта не установлен. CHECK остаётся открыт; досбор исчерпан, перехода нет.

CHECK Recovery: базовый снимок d68ef578, изолированный архив, тот же тест. Сборка exit 0 (0 warnings/errors); baseline red exit 1, 1 выбран / 1 failed / 0 skipped: прежний общий отказ не совпал с ожидаемой диагностикой. Кандидат неизменен, зелёные прогоны не повторялись. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/recovery-4a85e4/red.log`; пакет: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/check-0391b1a01dbff0269623cda41e8f71f36ed6055c0f3c1a632ec74757b233d76c.md", "sha256": "0391b1a01dbff0269623cda41e8f71f36ed6055c0f3c1a632ec74757b233d76c"}`.

Итоговый CHECK: `{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-478c3014dea279af423636c014c5a62d1ef751c9394dd6a90e44be83c69d443d.md","sha256":"478c3014dea279af423636c014c5a62d1ef751c9394dd6a90e44be83c69d443d"}`. Accepted (5/5), только шаг 8.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 8). Кредит: адресная диагностика SQLite TEXT → INTEGER; аддитивный путь сохранён. Локальный коммит `29b9ac140264d016e4655d587f03021fbde6d10e`, 4 пути, exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/act-commit.log`). Whole-goal CHECK не проводился; #423 остаётся открытой.

#### Lessons learned

Независимая ретроспектива завершена: `{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-14e0a2560191d85152fe13c05713bf88b74800438877af527f03d57e7e2d1d86.md", "sha256": "14e0a2560191d85152fe13c05713bf88b74800438877af527f03d57e7e2d1d86"}`.

#### Revision history

`none`

#### Defect history

`none` — история кампании сохранена в §Campaign state и предыдущих записях.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — записаны PLAN и checkpoint; точный артефакт PLAN — §PLAN record r1. Четыре пути кандидата (provider/test/EN/RU) перечислены в `.pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/candidate.sha256`; Включены в локальный коммит `29b9ac140264d016e4655d587f03021fbde6d10e`; статус не включён.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline: `d68ef57891d8e583982562ce5bf22c9cdab62959` (принятый снимок шага 7); ACT tip `29b9ac140264d016e4655d587f03021fbde6d10e`.

#### Progress log

См. единственный общий `## Progress log`, Step 8, N=1.

### Step 9

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-9` · form: `cycle` внутри `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `I-08 — адресная диагностика смены типа TEXT → INT существующей неключевой колонки MySQL/InnoDB` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ и объяснение необходимого ручного перехода — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: §Original task кампании · context refs: §Preparation record и §Checkpoint; принятая база `29b9ac140264d016e4655d587f03021fbde6d10e`
- criteria: I08-MY-TYPE-01–I08-MY-TYPE-04; I08-MY-TYPE-BASE — точный текст в §PLAN record `r1`.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → `## Original task` (точные ссылки на неизменные поручения и критерии).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2.md","sha256":"3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Реализация завершена; независимая проверка ожидается. DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-10f97b413ed6313f12da4350ff7537e067b58e7aa6618fd8491d7848c7fa4492.md","sha256":"10f97b413ed6313f12da4350ff7537e067b58e7aa6618fd8491d7848c7fa4492"}. Замороженный кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/candidate.sha256`. Backward-compatible; исходные тесты не изменены.

Точный исходный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-23bedca0ac387a3f30d2cc2f9e4eff5c1e62e4221362a2aefba19e2d5069f092.md","sha256":"23bedca0ac387a3f30d2cc2f9e4eff5c1e62e4221362a2aefba19e2d5069f092"}.

#### CHECK record

`Первоначальный пакет CHECK` — {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/check-eaaa768c75486d5108e73a6465c3ea7c2709deb9fb8543a2b2823c63b291f1d0.md","sha256":"eaaa768c75486d5108e73a6465c3ea7c2709deb9fb8543a2b2823c63b291f1d0"}

Итог оригинального CHECK: not accepted; пять критериев unverified; CHECK → DO только для одного объединённого досбора (1/1 выделен, не выполнен), без исправления продукта или новой попытки. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-93e05eec5a33a44e297166a49902595e4f2596e40c553a2a4831c61a2a932e33.md","sha256":"93e05eec5a33a44e297166a49902595e4f2596e40c553a2a4831c61a2a932e33"}.

Досбор 1/1 записан; исходный вердикт не изменён. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/regather/result.md`; live MySQL не запускался, внешнее подключение не задано. Повторная оценка ожидается: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/regather/check-b15b9f55fdf782ab987e4fd1574b7c2d4f29a1365322901d54e0a409da0a337b.md","sha256":"b15b9f55fdf782ab987e4fd1574b7c2d4f29a1365322901d54e0a409da0a337b"}.

Повторный CHECK: not accepted, 3 met / 2 unverified. CHECK открыт и заблокирован: I08-MY-TYPE-03 — нет разрешённого подключения к существующей тестовой MySQL/InnoDB; I08-MY-TYPE-04 — нет независимого наблюдения EN/RU. Досбор 1/1 исчерпан. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-95fbf10adb89a188c4550d15e32759a2a35325d6be0d94f77039cc0cd581bc91.md","sha256":"95fbf10adb89a188c4550d15e32759a2a35325d6be0d94f77039cc0cd581bc91"}.

Recovery: независимое наблюдение EN/RU получено, live MySQL по-прежнему заблокирован. Пакет для того же CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-4df1a6d0/check-2c35d2d833e8791de5ec290fc45eb19c6d2549787675a8e4b8ebc1fc7fc0478d.md","sha256":"2c35d2d833e8791de5ec290fc45eb19c6d2549787675a8e4b8ebc1fc7fc0478d"}.

Повторный CHECK после восстановления: not accepted; 4 met / 1 unverified (I08-MY-TYPE-03); живой MySQL не проверен. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-415010dfa4d8fe134a01378f9517ff8d5e8e3f25aa69d53726b3b735ed6d5017.md","sha256":"415010dfa4d8fe134a01378f9517ff8d5e8e3f25aa69d53726b3b735ed6d5017"}.

Recovery: goose на MySQL 8.4.11 завершился с exit 0; каталог до/после и cleanup в `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-a56d94b9/live.log`. Вердикт ожидается от того же CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-a56d94b9/check-1c981edc992e4aff78c5a2131ce79b1eacd5322430a813fc4eb3a158e3639c73.md","sha256":"1c981edc992e4aff78c5a2131ce79b1eacd5322430a813fc4eb3a158e3639c73"}.

Итоговый CHECK: accepted (5/5), только шаг 9. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-8182019237e34472f9429e19cf0650f1d83a74eac06edac683301d58d9d9b601.md","sha256":"8182019237e34472f9429e19cf0650f1d83a74eac06edac683301d58d9d9b601"}.

#### ACT record

Record: completed; outcome: accepted (5/5). Принят только срез шага 9, не вся #423. Коммит `ff6296045b43029897d45fc1581a5b7de3aac9d0`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/act-commit.log` (exit 0). Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-0fba2276433acc303a407f50ae5df606bf5a7b29132955560b6802a05100d3ba.md","sha256":"0fba2276433acc303a407f50ae5df606bf5a7b29132955560b6802a05100d3ba"}.

Транспортные эскалации (без влияния на PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`; из ожидаемого пути выпал `attempts/n1/regather/`; исходный вложенный пакет сохранён.
- `f99515332c963f5ac8cc087d` — `pending`; ожидался файл в корне `rv1`, решение primary не записано.

#### Revision history

`none`

#### Defect history

`none` для шага 9; история кампании сохранена в §Campaign state.

#### Changed files

- `src/nextorm.mysql/Migrations/MySqlMigrationDiff.cs` — изменение шага 9, не индексировано.
- `docs/advanced/model-migrations.md` — изменение шага 9, не индексировано.
- `docs/ru/advanced/model-migrations.md` — изменение шага 9, не индексировано.
- `tests/nextorm.mysql.tests/Metadata/MySqlMigrationTypeChangeTests.cs` — изменение шага 9, не индексировано.

#### Git state

Status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline: `29b9ac140264d016e4655d587f03021fbde6d10e`. Четыре принятых пути закоммичены в `ff6296045b43029897d45fc1581a5b7de3aac9d0` после CHECK; статус не индексирован, push/merge не выполнялись. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/act-commit.log`.

#### Progress log

См. единственный общий `## Progress log`, Step 9, N=1.

### Step 10

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-10` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-08, MariaDB/InnoDB` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — адресная диагностика смены типа TEXT → INT существующей неключевой колонки MariaDB/InnoDB — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 10)
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_23a6770a2001vk2Y0JI7p25KHO` · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1`.
- criteria: `I08-MDB-TYPE-01–I08-MDB-TYPE-04; I08-MDB-TYPE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163.md","sha256":"ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Кандидат реализован и заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/candidate.sha256`; принятая база `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/pre-work-baseline.json`. Backward-compatible, существующие тесты не менялись. Исходный отказ: 1/1, exit 1 по ожидаемой причине; финальные MariaDB 1037/1037 и MySQL 1213/1213, exit 0.

DO report: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-e62ad9f4780514c24262e0e58c800329c9ed923a5ee505ea71b3ac640c43a413.md", "sha256": "e62ad9f4780514c24262e0e58c800329c9ed923a5ee505ea71b3ac640c43a413"}

DO source turn: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-9361a22b1e1cff126786eb0478a7dc0b42ce01b276b398feeb87da1a55feb18a.md", "sha256": "9361a22b1e1cff126786eb0478a7dc0b42ce01b276b398feeb87da1a55feb18a"}

#### CHECK record

Исходный пакет CHECK; I08-MDB-TYPE-03 live MariaDB/goose unverified, см. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/live-preflight.log`. Ready CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/check-17b04bd751cb15127383480741812c58bf2db12c8080dc97f7b17602a19de7b5.md", "sha256": "17b04bd751cb15127383480741812c58bf2db12c8080dc97f7b17602a19de7b5"}

CHECK source: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-a8a32545499b571a284d19a78101f263fdfb03720218a526adaf32b263f6baac.md", "sha256": "a8a32545499b571a284d19a78101f263fdfb03720218a526adaf32b263f6baac"}

Disposition: `not accepted` (3 met / 2 unverified). CHECK → DO только для одного объединённого досбора I08-MDB-TYPE-02 и I08-MDB-TYPE-03 на том же кандидате; CHECK остаётся открытым. Попытка не расходуется, дефект продукта не установлен.

Досбор 1/1: I08-MDB-TYPE-02, наблюдение scout {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/regather/report-247cabbf36ed433599895d59186c12ac6a43cc965d4fca1c91eaf2b41b57a220.md", "sha256": "247cabbf36ed433599895d59186c12ac6a43cc965d4fca1c91eaf2b41b57a220"}; I08-MDB-TYPE-03, live-прогон не начат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/regather/live-diagnostic.log`; идентичность `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/regather/identity.log`. Пакет повторного CHECK: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/regather/check-5e6177a133595056f844a4b54b3b03b2d98721912d23839c0431fd8a12362057.md", "sha256": "5e6177a133595056f844a4b54b3b03b2d98721912d23839c0431fd8a12362057"}.

Повторный CHECK source: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-22c694316dd870253d43cc8344447b2b1257facdbb45904ae49eaaeba800d814.md","sha256":"22c694316dd870253d43cc8344447b2b1257facdbb45904ae49eaaeba800d814"}

Disposition: `not accepted` (4 met / 1 unverified); CHECK открыт в Recovery. I08-MDB-TYPE-03: нет разрешённого тестового endpoint MariaDB/InnoDB, wslc exit 255 (WSL_E_DISTRO_NOT_FOUND), goose не найден в PATH (exit 1); live-прогон не начат. Досбор 1/1 исчерпан; дефект продукта не установлен. N=1, r=1, n=1/3 без изменений.

Recovery I08-MDB-TYPE-03: MariaDB 11.4.13/InnoDB, штатный goose v3.26.0, версии 1 и 2 exit 0; каталог до/после и cleanup: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/recovery-893ec54b/live.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/recovery-893ec54b/cleanup.log`. Кандидат неизменен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/recovery-893ec54b/identity.log`. Тот же CHECK, новый пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/recovery-893ec54b/check-c8bb86f1e8dd0f77c68ce6b050e0843afe5aea7a526024e58adb1f6b4f7de0cb.md", "sha256": "c8bb86f1e8dd0f77c68ce6b050e0843afe5aea7a526024e58adb1f6b4f7de0cb"}.

Итоговый CHECK source: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-b19e6e88d3cdf06528ca7ff5bff57cd408ed6f9167b516ef5487e669e163503c.md", "sha256": "b19e6e88d3cdf06528ca7ff5bff57cd408ed6f9167b516ef5487e669e163503c"}

Disposition: `accepted` (5/5); CHECK → ACT, только шаг 10. Ресурсный блокер снят; новая попытка не открыта.

#### ACT record

Record: completed; outcome: accepted (шаг 10, 5/5 по итоговому CHECK). Кредит: адресный отказ MariaDB TEXT → INT и сохранение аддитивного пути. Срез не подтверждает автоматическую конвертацию или завершение #423. Локальный коммит `49d5fcffa59160d7c3dc4b69c425036428081a4d` (exit 0, четыре файла), `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/act-commit.log`. Следующее решение — planner.

#### Lessons learned

Ретроспектива: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-5144c352e7212bce63ff7dc4887cb5dda494777b3b7bc2a124a97e42fa2f9e34.md", "sha256": "5144c352e7212bce63ff7dc4887cb5dda494777b3b7bc2a124a97e42fa2f9e34"}

Транспорт Soft Factory, шаг 9: `ed81f9f14821a19db30c8fc6` — `blocked`; `f99515332c963f5ac8cc087d` — `pending` (решение primary не записано). Операционные записи, вердикт PDCA не меняют.

#### Revision history

`none`

#### Defect history

`none` для шага 10; история кампании сохранена в §Campaign state и записях предыдущих шагов.

#### Changed files

- `docs/advanced/model-migrations.md`
- `docs/ru/advanced/model-migrations.md`
- `src/nextorm.mysql/Migrations/MySqlMigrationDiff.cs`
- `tests/nextorm.mariadb.tests/Metadata/MariaDbMigrationHistoryTests.cs`
- `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись хода шага 10. Доказательства: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1`.

#### Git state

`status path: .pdca/status/sf-run_00mx5zpqoi_25422be06820.md — modified this cycle · untracked (durable on disk, not committed)`; принятый Git baseline / HEAD: `ff6296045b43029897d45fc1581a5b7de3aac9d0`. Статус не индексировался и не коммитился; четыре принятых продуктовых файла в локальном коммите `49d5fcffa59160d7c3dc4b69c425036428081a4d`.

#### Progress log

См. [общий Progress log](#progress-log): Step=10, N=1.

### Step 11

#### Current state

- task: `#423` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `Step 11, change; I-08 — адресная диагностика смены типа nvarchar(max) → int существующей неключевой колонки SQL Server` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ SQL Server и объяснение ручного перехода при смене типа без правила преобразования.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 11)
- source: §Original task кампании · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1`
- criteria: `I08-SS-TYPE-01–04`, `I08-SS-TYPE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. §Original task кампании: точные ссылки на неизменное исходное поручение, поручение возобновления и критерии.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe.md","sha256":"84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Точный отчёт завершённого DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-bc2e03583baee82484d3037c4731b8ec538a7f65d6b25896e615e55d9519b38e.md","sha256":"bc2e03583baee82484d3037c4731b8ec538a7f65d6b25896e615e55d9519b38e"}

Candidate implemented; DO source: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-4b1171a50fe07cb56ee70a30700d4f9de6af86e8ced3b04a067acec08778ba1d.md", "sha256": "4b1171a50fe07cb56ee70a30700d4f9de6af86e8ced3b04a067acec08778ba1d"}

Baseline сохранён до изменений: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/pre-work-baseline.log`. Режим `backward-compatible`, разрешения менять существующие тесты нет.

#### CHECK record

Ready packet: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-aaa472808fa04e50c8f8d712cf965421ea4de668e716110ec5480bf11f05c649.md", "sha256": "aaa472808fa04e50c8f8d712cf965421ea4de668e716110ec5480bf11f05c649"}.

Исходный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-bd0afe26367b8ea02a04314cc3d1ae48926bc77f91a0319faa536018897de750.md","sha256":"bd0afe26367b8ea02a04314cc3d1ae48926bc77f91a0319faa536018897de750"}

Disposition: `not accepted` (1 met, 4 unverified). CHECK открыт; запрошен один объединённый досбор на том же кандидате для I08-SS-TYPE-02/03/04/BASE, включая независимое наблюдение. Досбор 0/1 выполнено; дефект реализации не установлен, счётчики неизменны.

Досбор 1/1: наблюдение {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-51e3c45213781d5de8f0928edf004ad7fe2e186e2487f486f4db2665ea0ee87f.md","sha256":"51e3c45213781d5de8f0928edf004ad7fe2e186e2487f486f4db2665ea0ee87f"}; проверка ссылок, кандидата и среды — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/attempts/n1/regather/`. Live не запускался: `wslc` не зарегистрирован, override не задан, goose не найден в PATH. CHECK остаётся открыт, кандидат и попытка прежние. Новый пакет: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-9dacd450a778cac63573dee0ce17553802d5c3efefd8b5aca454a70aa5a2b0a7.md", "sha256": "9dacd450a778cac63573dee0ce17553802d5c3efefd8b5aca454a70aa5a2b0a7"}

Повторный CHECK (точный исходный отчёт): {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-b29a393a3369832a7a662258d2909292b4c4d6f6a0d53cc1f101186193f44607.md","sha256":"b29a393a3369832a7a662258d2909292b4c4d6f6a0d53cc1f101186193f44607"}

Disposition: `not accepted` (4 met, 1 unverified); ресурсный блокер, не дефект продукта. I08-SS-TYPE-03: разрешённый тестовый SQL Server не подтверждён, штатный goose не найден в PATH; нет live-результата обеих миграций и сверки каталога. Досбор исчерпан (1/1); CHECK остаётся открыт на том же кандидате.

Recovery: разрешённая проверка доступности не сняла блокер I08-SS-TYPE-03; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/recovery-ef4366a1999851b5cc4d84383741a3925e93c487561953fb495ebef5b42078c6.log`. CHECK остаётся открыт, досбор 1/1.

Recovery: `wslc.exe ps` exit 0, два запущенных контейнера SQL Server; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/recovery-6edafd0f18b97d7605b4fc0bf017cd5458ac069478cd3c29465d40ea05810323.log`. Доступ на уровне SQL и применение миграций не проверялись. Тот же CHECK открыт; пакет {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-c4a9fa318833a814208d1896a81d5d7b3bf20078fbf4cf98832078eedf375e58.md", "sha256": "c4a9fa318833a814208d1896a81d5d7b3bf20078fbf4cf98832078eedf375e58"}.

CHECK после наблюдения доступности: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-83d1a8e4d0b1a94e00b057b01bd12560cc0d6bf1e98df2db92545f292cc7476c.md","sha256":"83d1a8e4d0b1a94e00b057b01bd12560cc0d6bf1e98df2db92545f292cc7476c"}

Disposition: `not accepted` (4 met, 1 unverified). I08-SS-TYPE-03: контейнеры видны, но SQL-подключение, применение обеих миграций штатным goose и сравнение каталога не подтверждены. CHECK открыт; досбор 1/1, дефекта продукта не установлено.

Recovery: обе миграции применены штатным goose на SQL Server; каталог совпал с ожидаемым; временная БД удалена. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/attempts/n1/recovery-842eb774/live-2.log` (exit 0); четыре хеша кандидата совпали. Тот же CHECK открыт, досбор 1/1; пакет {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-1e071cb33e5e41434b4aba5a3aa515661104843d59f57560f80c657405be5e69.md", "sha256": "1e071cb33e5e41434b4aba5a3aa515661104843d59f57560f80c657405be5e69"}.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-f3a3688437fde488afd35c3df560117ebc75bb29a225d7aa623d40f73f9edf93.md","sha256":"f3a3688437fde488afd35c3df560117ebc75bb29a225d7aa623d40f73f9edf93"}

Disposition: `accepted` (5/5), только шаг 11; CHECK → ACT.

#### ACT record

Record: completed; outcome: accepted (шаг 11, 5/5 по итоговому CHECK). Кредит: адресный отказ SQL Server nvarchar(max) → int и сохранение аддитивного пути. Локальный коммит `084e6899ea10b812911f7fb69e3ff2c72c5dbe7b` (exit 0, четыре файла): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/act-commit.log`. Кампания #423 остаётся открыта; следующее решение — planner.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-8b6397895972df50df446621725897d26adb1c66c1e7e8ffac9800bd5c9fab6d.md","sha256":"8b6397895972df50df446621725897d26adb1c66c1e7e8ffac9800bd5c9fab6d"}

Транспорт Soft Factory (шаг 9; операционные записи, без изменения исхода PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`: при доставке потерян сегмент `attempts/n1/regather/`; исходный вложенный пакет сохранён. Отчёт `ses_dcdf9a305ffeIBFWDE13eArGjP/msg_238036132001znYovUCgQQxty5`.
- `f99515332c963f5ac8cc087d` — `pending`: решение primary не записано.

#### Revision history

`none`

#### Defect history

`none` для шага 11; история кампании сохранена в §Campaign state и предыдущих записях.

#### Changed files

- `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN шага 11.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe.md` — закреплённый исходный PLAN; продуктовых изменений нет.

- `docs/advanced/model-migrations.md` — принятый путь шага 11 в локальном коммите.
- `docs/ru/advanced/model-migrations.md` — принятый путь шага 11 в локальном коммите.
- `src/nextorm.sqlserver/Migrations/SqlServerMigrationDiff.cs` — принятый путь шага 11 в локальном коммите.
- `tests/nextorm.sqlserver.tests/Metadata/SqlServerMigrationHistoryTests.cs` — принятый путь шага 11 в локальном коммите.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1` — доказательства DO и пакет CHECK.

#### Git state

`status path: .pdca/status/sf-run_00mx5zpqoi_25422be06820.md — modified this cycle · untracked (durable on disk, not committed)`; Git baseline / HEAD: `49d5fcffa59160d7c3dc4b69c425036428081a4d`. Четыре принятых пути записаны в локальном коммите `084e6899ea10b812911f7fb69e3ff2c72c5dbe7b`; статус не индексировался и не коммитился.

#### Progress log

См. [общий Progress log](#progress-log): Step=11, N=1.

### Step 12

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-12` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-08 — адресная диагностика смены типа String → Int32 в ClickHouse` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ с объяснением ручного перехода для существующей неключевой колонки ClickHouse — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 12)
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_23ab236b90014uxW2V3hW26w8z` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I08-CH-TYPE-01`, `I08-CH-TYPE-02`, `I08-CH-TYPE-03`, `I08-CH-TYPE-04`, `I08-CH-TYPE-BASE` — точный текст в §PLAN record `r1`.

#### Original task

См. [канонический Original task](#original-task) в этом файле.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1.md","sha256":"4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

DO начат; compatibility: backward-compatible, явного разрешения на изменение существующих тестов нет; исходный снимок и хеши: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/pre-work.json`.


Закреплённый DO: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-a7375a54cc657d6f252f0623f2710a1ab84fc2d7f19bac89c7387e2a4d5c1766.md", "sha256": "a7375a54cc657d6f252f0623f2710a1ab84fc2d7f19bac89c7387e2a4d5c1766"}. Кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/candidate.sha256`; локальные проверки и live выполнены, независимый вердикт pending.

Исходный ответ DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-58411bfd735fbdaa3f4bbc1ac07814315f666ee1b3f822ee6b1f5b200665da8a.md","sha256":"58411bfd735fbdaa3f4bbc1ac07814315f666ee1b3f822ee6b1f5b200665da8a"}

#### CHECK record

Проверка кандидата: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/check-2c3be8b280d69a969e475f661e858331c52de0867004ea8a4a5a5a7e168f6b76.md", "sha256": "2c3be8b280d69a969e475f661e858331c52de0867004ea8a4a5a5a7e168f6b76"}

Исходный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-9308e33bb6aa0db3dcecc11cf6b89ef85b0c0833cb5533c55b74c0449e2272c0.md","sha256":"9308e33bb6aa0db3dcecc11cf6b89ef85b0c0833cb5533c55b74c0449e2272c0"}

Disposition: not accepted (3 met, 2 unverified); один раунд досбора I08-CH-TYPE-04 и I08-CH-TYPE-BASE, без изменения кандидата; для 04 требуется независимое наблюдение scout. Досбор не является попыткой исправления; n=1/3, дефект не заведён.


Досбор 1/1 выполнен, тот же кандидат. I08-CH-TYPE-04: независимый scout {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-8db57098c7856e84233f1e752423160f48d54d6d29da981afc848a1668a875be.md","sha256":"8db57098c7856e84233f1e752423160f48d54d6d29da981afc848a1668a875be"}. I08-CH-TYPE-BASE: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/attempts/n1/regather/preservation.log` (exit 0; 26 шагов, 450 пар, 268 совпавших digest, 182 проверки наличия без digest, 0 пропущенных целей / несовпадений), пофайловый `targets.jsonl` рядом. Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/check-15bf9b35e865faa2dfee00f063160eac51d2a21298e575796f7240f7a95c4893.md","sha256":"15bf9b35e865faa2dfee00f063160eac51d2a21298e575796f7240f7a95c4893"}.


Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f.md","sha256":"4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f"}

Disposition: `accepted` (5/5), только шаг 12; CHECK → ACT (открыт).

#### ACT record

Record: completed; outcome: accepted (5/5 по итоговому CHECK, только шаг 12). Кредит: адресный отказ ClickHouse String → Int32 и сохранение аддитивного пути. Локальный коммит `009681bda7806cd16c91d44c0ac3d9d80b629578` (четыре файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/act-commit.log`. Кампания #423 остаётся открытой; следующее решение — planner.

#### Lessons learned

Независимая ретроспектива: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-1be49c730acea1709936dee47e322081b715a63d1d64d056a36be0d655268d30.md", "sha256": "1be49c730acea1709936dee47e322081b715a63d1d64d056a36be0d655268d30"}

Операционные записи Soft Factory шага 9 (без изменения исхода PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`; при доставке пропущен `attempts/n1/regather/`, вложенный пакет имеет ожидаемый SHA-256. Использовать исходный `packet.path`; досбор не повторять. Отчёт `ses_dcdf9a305ffeIBFWDE13eArGjP/msg_238036132001znYovUCgQQxty5`.
- `f99515332c963f5ac8cc087d` — `pending`; решения primary нет, доставка не подтверждена.

#### Revision history

`none`

#### Defect history

`none` для шага 12; история кампании сохранена.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → записан PLAN шага 12; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1.md` → закреплён исходный отчёт PLAN. Пути кандидата и хеши — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/candidate.sha256`; добавлен регрессионный тест, обновлены EN/RU. Остальные артефакты — по ссылке DO.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). База HEAD `084e6899ea10b812911f7fb69e3ff2c72c5dbe7b`; отчёт PLAN локальный (ignored). Четыре пути кандидата локально закоммичены в `009681bda7806cd16c91d44c0ac3d9d80b629578`. Статус и локальные доказательства не индексировались; без push/merge.

#### Progress log

См. [общий Progress log](#progress-log), `Step=12`, `N=1`.

### Step 13

#### Current state

- task: `issue-423` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1` (1/3)
- scope: `I-08 — диагностика PostgreSQL для `text NULL → text NOT NULL` без гарантии или правила заполнения` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ с объяснением ручного перехода; §PLAN record и §Original task — источники контракта.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: §Original task · context refs: §Preparation record (r1), §Baseline record, §Checkpoint; overlay `nextorm-pdca`; evidence root `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1`
- criteria: `I08-PG-NOTNULL-01–04, I08-PG-NOTNULL-BASE` — точный текст в §PLAN record r1.

#### Original task

См. канонический [Original task](#original-task) в этом статусе и указанные там неизменные тексты и критерии.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51.md","sha256":"2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Исходный отчёт исполнителя: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-62003950fe6be7628ce64355163a4a3cb9e9348492eca35a1d16e2bed2b7a763.md","sha256":"62003950fe6be7628ce64355163a4a3cb9e9348492eca35a1d16e2bed2b7a763"}

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-ebf5913ac9a6e1226e78aed6834ab682702df3d37aec0e494a14444839ddb004.md", "sha256": "ebf5913ac9a6e1226e78aed6834ab682702df3d37aec0e494a14444839ddb004"}

Кандидат реализован и закреплён: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/candidate.sha256`; proof gap: I08-PG-NOTNULL-03. Backward-compatible; база тестов — принятый HEAD, прежние тесты сохранены.

#### CHECK record

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2955aee2616e19b77b13ab867af0b3d0e7e4f289cf50db1d23bab0d5bf9465c9.md","sha256":"2955aee2616e19b77b13ab867af0b3d0e7e4f289cf50db1d23bab0d5bf9465c9"}

Disposition: not accepted; CHECK → DO только для досбора на том же кандидате, один объединённый досбор запрошен, пока не выполнен. Критерии: I08-PG-NOTNULL-02, I08-PG-NOTNULL-03, I08-PG-NOTNULL-04, I08-PG-NOTNULL-BASE. Продуктовый дефект не установлен; N=1, r=1, n=1/3 без изменений. CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i77d29a89a603fd15caec6484`.

Досбор 1/1: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/attempts/n1/regather/result.md`; независимое наблюдение {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-f638e0a11c6921a0b73adaebf4d13e2dddae7feaa3017bbfd5bd553e3be150df.md","sha256":"f638e0a11c6921a0b73adaebf4d13e2dddae7feaa3017bbfd5bd553e3be150df"}. Тот же кандидат, ожидается повторный CHECK.

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-8f50436f52b8f34bffa560b00501bf6cb3c412f2fb351fbd1e5272a1d7b936e8.md","sha256":"8f50436f52b8f34bffa560b00501bf6cb3c412f2fb351fbd1e5272a1d7b936e8"}

Disposition: `not accepted` (4/5 met); CHECK открыт, восстановимый блокер `I08-PG-NOTNULL-BASE`. Для доказательств без исходного digest подтверждено наличие, но граница записи шага 13 не подтверждена; запрос scout к истории отклонён (`Permission denied: shell`). Досбор 1/1 использован; без новой попытки, повторного досбора или перехода.

Доступность изменилась: разрешённый `opencode api get` вернул сохранённые операции. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/recovery-write-scope.log` (SHA-256 `9d7e5406305e6d98bf5e2c5c590e89c7ddf908f2d7a0f04b54e6070ea95528ea`) перечисляет журнал записи шага 13 по идентификаторам сессий, сообщений и инструментов; в просмотренной истории прежние evidence-каталоги фигурируют как входы чтения, не как назначения записи. Это не глобальный аудит или побайтовая проверка файлов без digest. Только I08-PG-NOTNULL-BASE; тот же CHECK `msg_23b01a5c6001vWMCivDGF8F8BR`; N=1/r1/n1, досбор 1/1 не повторялся.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242.md","sha256":"ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242"}

Disposition: `accepted` (5/5 met), только шаг 13; CHECK → ACT (open). Счётчики и история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 13). Кредит: адресный отказ PostgreSQL для nullable text → NOT NULL и сохранение аддитивного пути. Локальный коммит `e9251f26711963508721d330b2299d38a4886198` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/act-commit.log`. Кампания #423 открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-5530a4f4a91b7be84b9506a175ae6294aed60227141efdb4b42bf31969b381d9.md","sha256":"5530a4f4a91b7be84b9506a175ae6294aed60227141efdb4b42bf31969b381d9"}

Операционные события, без изменения исхода PDCA: `ed81f9f14821a19db30c8fc6` — `blocked`; `f99515332c963f5ac8cc087d` — `pending`; `12b3cd523d58553843e50a05` — `blocked`. Основания и ограничения — в закреплённой ретроспективе.

#### Revision history

`none`

#### Defect history

`none` для шага 13; история кампании сохранена.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → записан PLAN шага 13; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51.md` → закреплён исходный отчёт PLAN. Четыре файла кандидата — по манифесту; прежние тесты не изменены.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). База HEAD `009681bda7806cd16c91d44c0ac3d9d80b629578`. Четыре пути кандидата локально закоммичены в `e9251f26711963508721d330b2299d38a4886198`; статус и доказательства не индексировались. Без push и merge.

#### Progress log

См. [общий Progress log](#progress-log), `Step=13`, `N=1`.

### Step 14

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-14` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-08, SQLite` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — адресный отказ SQLite для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: §Original task кампании · context refs: §Preparation record, §Baseline record и §Checkpoint; `nextorm-pdca`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1`.
- criteria: `I08-SQLITE-NOTNULL-01–04`, `I08-SQLITE-NOTNULL-BASE` — точный текст в §PLAN record r1.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`, §Original task кампании — точные ссылки на неизменные исходные поручения и критерии.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b.md","sha256":"25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-b7fc72deedc0dad1c5b7fb1efe77d047e4a25274818817b1e53c239014a7b654.md", "sha256": "b7fc72deedc0dad1c5b7fb1efe77d047e4a25274818817b1e53c239014a7b654"}

Точный ответ исполнителя: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-9f234f31a63c65fd154bf50bef2f1050d686b7d1e237c8c5b0700dec90a43f60.md", "sha256": "9f234f31a63c65fd154bf50bef2f1050d686b7d1e237c8c5b0700dec90a43f60"}

#### CHECK record

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-de0d0b9d883892d341e0006a2ffec4bb7b5881ef6ab765c1aceb730d541f7728.md","sha256":"de0d0b9d883892d341e0006a2ffec4bb7b5881ef6ab765c1aceb730d541f7728"}

CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i537b6da1606f34a2a44b6a36`.

Disposition: not accepted; CHECK → DO только для одного совместного досбора baseline red по I08-SQLITE-NOTNULL-01/02; кандидат заморожен, продуктовый дефект не установлен, счётчики и история дефектов без изменений. Досбор пока не выполнен.

Досбор 1/1 по I08-SQLITE-NOTNULL-01/02: baseline e9251f26711963508721d330b2299d38a4886198, build exit 0, 0 warnings/errors, MemAvailable 4583088 kB (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/attempts/n1/regather/baseline-build.log`). Тот же тест (native ID `66fa522a-e90c-4312-a9c3-ddc8c62cabfc`): 1 selected, 1 failed, exit 1; утверждение различило прежний общий отказ SQLite и адресную диагностику (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/attempts/n1/regather/baseline-target.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/attempts/n1/regather/baseline-target.xml`). Хэш теста совпал до запуска, исходник базы совпал с Git при нормализации CRLF, все четыре хэша кандидата повторно совпали. Candidate green/live не повторялись; повторный CHECK ожидается, счётчики не изменены.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27.md","sha256":"c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27"}

Disposition: `accepted` (5/5 met), только шаг 14; CHECK → ACT (open). Счётчики и история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 14). Кредит: адресный отказ SQLite для nullable TEXT → NOT NULL и сохранение аддитивного пути. Локальный коммит `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/act-commit.log`. Кампания открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-54f0fc912411d91963f9890b7e6bbe234c582b5fa3b7fc28fbf52e13e5387946.md","sha256":"54f0fc912411d91963f9890b7e6bbe234c582b5fa3b7fc28fbf52e13e5387946"}

Операционные события без изменения исхода PDCA: `ed81f9f14821a19db30c8fc6` — `blocked` (потерян сегмент пути готового пакета); `f99515332c963f5ac8cc087d` — `pending` (решение не зафиксировано); `12b3cd523d58553843e50a05` — `blocked` (формат счётчиков — гипотеза, отклонённый пакет недоступен).

#### Revision history

`none`

#### Defect history

`none` для шага 14; предыдущие записи сохранены в кампании.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b.md` — точный отчёт PLAN. Кандидат: `src/nextorm.sqlite/Migrations/SqliteAdditiveMigration.cs`, `tests/nextorm.sqlite.tests/Migrations/SqliteNullabilityTransitionTests.cs`, `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md`; локально закоммичены в `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`.

#### Git state

`status path: .pdca/status/sf-run_00mx5zpqoi_25422be06820.md — modified this cycle · untracked (durable on disk, not committed)`; baseline `HEAD=e9251f26711963508721d330b2299d38a4886198`. Принятые четыре файла в `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`; статус не индексировался.

#### Progress log

См. общий §Progress log; Step 14, N=1.

### Step 15

#### Current state

- task: `#423` · form: `incremental` · specialized skill: `pdca-dotnet` (`nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, I-08 — адресный отказ MySQL/InnoDB для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ с объяснением необходимого ручного перехода — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: §Original task кампании · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1`
- criteria: I08-MY-NOTNULL-01–04 и I08-MY-NOTNULL-BASE — §PLAN record r1

#### Original task

Точная ссылка: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` §Original task (канонические источники и неизменные критерии по ссылкам в этом разделе).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e.md","sha256":"a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e"}

#### Approval record

not applicable: autonomous mode

#### DO result

Реализация завершена; кандидат заморожен, независимая проверка ожидается. Источник DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/do-result.md","sha256":"46580452ec956e08dfea1a0fb846c8117438eb89e9b9b22d1194428baa69900f"}

Точный исходный ответ DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-79a69d1474ddc285f2d71b1ddeb7f3795ca7e9b00a0e938aad0761be27dff26b.md","sha256":"79a69d1474ddc285f2d71b1ddeb7f3795ca7e9b00a0e938aad0761be27dff26b"}

#### CHECK record

Исходный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-ee5dba52237545a96a6c2f761326478bf9da3b40a033f5814eb7f27c4d47b8fa.md","sha256":"ee5dba52237545a96a6c2f761326478bf9da3b40a033f5814eb7f27c4d47b8fa"}

CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ia48f70cfae8f7130c2e23250`.

Disposition: `not accepted`, CHECK → DO только на досбор доказательств (первый раунд r1, запрошен, не выполнен); повторный CHECK ожидается. Кандидат не менять; дефект реализации не установлен, счётчики и история дефектов без изменений.

Досбор 1/1 выполнен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/regather/result.md` (SHA-256 `a3042c858d90446915dcefc737e1790ce7200e2b1e798230b6a048a8fd1b0caa`). Повторный CHECK ожидается; live MySQL не подтверждён.

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-4e73f631c58bbbb64e9eaec74bdadbd600f8ec95233862c5baafb1eb74b74625.md","sha256":"4e73f631c58bbbb64e9eaec74bdadbd600f8ec95233862c5baafb1eb74b74625"}

Disposition: `not accepted`, 4/5 met; `I08-MY-NOTNULL-03` unverified — не установлено разрешённое подключение к тестовой MySQL/InnoDB для goose и сравнения схемы. CHECK остаётся открытым (Recovery); досбор 1/1 исчерпан. Нет перехода в DO, PLAN или ACT, нет изменения счётчиков или истории дефектов.

Recovery: доступность не изменилась; `NEXTORM_MYSQL_CONNECTION` не задана, `wslc` вернул `WSL_E_DISTRO_NOT_FOUND` (exit 255), 4/4 хеша кандидата совпали. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-1c791cdf/availability.log`. Live-прогон не начат; CHECK открыт, досбор 1/1 исчерпан.

Смена доступности: `wslc.exe ps` (exit 0) нашёл работающий `ctxmysql-1795349518` (MySQL 8.4.11); `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-9f842226/availability.md`. Авторизован только список контейнеров: аутентификация, goose и сравнение схемы не выполнялись. CHECK открыт; счётчики и досбор 1/1 без изменений.

CHECK после Recovery: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-168103b1bdbad30b0db374f042c22af6d4f872ce9db4c9a9c722fc48c2078bb4.md","sha256":"168103b1bdbad30b0db374f042c22af6d4f872ce9db4c9a9c722fc48c2078bb4"}

Disposition: `not accepted`, 4/5 met. Контейнер обнаружен, но авторизованный доступ к изолированной схеме для goose и сравнения схемы не установлен; `I08-MY-NOTNULL-03` остаётся unverified. CHECK открыт, досбор 1/1 исчерпан, счётчики и история дефектов без изменений.

Recovery: live MySQL/InnoDB, goose и сравнение схемы выполнены на прежнем кандидате: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-aaa19c87/live-result.md` (SHA-256 `deeb0e805da4dc37edeff4f420aba5b9ccbf76d9041c33a8fd983245983f09b3`). CHECK открыт, независимое решение ожидается.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb.md","sha256":"79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb"}

Disposition: `accepted` (5/5, только шаг 15); CHECK → ACT (open); счётчики и история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 15). Кредит: адресный отказ MySQL для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MySQL/InnoDB. Локальный коммит `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/act-commit.log`. Кампания открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-4f03c3c41523cee84a79926eb2a6c4b37ea4d5385713b7bd815d897aecc12b80.md","sha256":"4f03c3c41523cee84a79926eb2a6c4b37ea4d5385713b7bd815d897aecc12b80"}

Операционные эскалации Soft Factory (не меняют исход PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`: потерян сегмент `attempts/n1/regather/`; вложенный пакет совпал по SHA-256.
- `f99515332c963f5ac8cc087d` — `pending`: решение Primary не зафиксировано.
- `12b3cd523d58553843e50a05` — `blocked`: формат счётчиков — гипотеза; отклонённый DO-handoff недоступен (HTTP 404).

#### Revision history

none

#### Defect history

none (для шага 15); история кампании сохранена в §Campaign state и записях прежних шагов.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN и контрольная точка; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e.md` — закреплённый PLAN. Четыре файла кандидата по `.pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/candidate.sha256` закоммичены в `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline: `0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef`. Четыре пути кандидата закоммичены в `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`; статус не индексирован, push/merge не выполнялись.

#### Progress log

См. общий §Progress log — #423 · Step 15 · N=1.

### Step 16

#### Current state

- task: `#423` · form: `incremental` · specialized skill: `pdca-dotnet` + `nextorm-pdca`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, MariaDB/InnoDB, I-08 · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — адресный отказ MariaDB/InnoDB для `TEXT NULL → TEXT NOT NULL` и сохранение аддитивного пути — §PLAN record и §Original task.
- phase: `ACT` · record: `completed` · outcome: `accepted` (CHECK, 5/5, только шаг 16)
- source: §Original task · context refs: §Preparation record, §Baseline record и §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1`
- criteria: I08-MDB-NOTNULL-01–04 и I08-MDB-NOTNULL-BASE — точный текст в §PLAN record `r1`.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → `## Original task` (обе точные ссылки на неизменные оригиналы и критерии).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7.md","sha256":"7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7"}

#### Approval record

not applicable: autonomous mode

#### DO result

Реализация завершена, кандидат зафиксирован; независимый CHECK ожидается. DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/do-result.md","sha256":"9aff553b10cf01173d2ab1b1f0836517ded93872d368e75d430b238ecb1b82ac"}. Identity: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/candidate.sha256`; pre-work: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/pre-work-baseline.json`. Backward-compatible; существующие тесты не изменены.

Точный исходный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-4cd8875ecf1f60bec6e9d5185c1426ca0831de28e2d2afa4b4b1fe63e210c067.md","sha256":"4cd8875ecf1f60bec6e9d5185c1426ca0831de28e2d2afa4b4b1fe63e210c067"}.

#### CHECK record

Первичный независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-c927d192af9c00f6bffbc4a26212b6d741960f2116fe6822f1e19c3889a1abae.md","sha256":"c927d192af9c00f6bffbc4a26212b6d741960f2116fe6822f1e19c3889a1abae"}.
Disposition: `not accepted`; 2 met, 3 unverified; продуктовый дефект не установлен. CHECK → DO только досбор evidence через драйвер и `pdca-scout`, CHECK остаётся открыт. Досбор 1/1, критерии I08-MDB-NOTNULL-01, I08-MDB-NOTNULL-02, I08-MDB-NOTNULL-04; N=1, r=1, n=1/3 без изменений. CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_i68cdcc9eaf458986b1f77235`.

Досбор 1/1: независимое наблюдение {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-1fa1a17417c2597abc4031bc1067faeb1ff426d71054a969dc0244c5e4563505.md","sha256":"1fa1a17417c2597abc4031bc1067faeb1ff426d71054a969dc0244c5e4563505"}. Тот же кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/attempts/n1/regather/identity.log`, exit 0, HEAD прежний, 4/4 хеша совпали. I08-MDB-NOTNULL-01: проверяемые фрагменты диагностики и ручной переход; 02: перечень и содержимое SQL, снимка и ручной истории, следующая версия; 04: содержание обоих руководств EN/RU. Условный запуск API не потребовался: scout указал проверки всех запрошенных аспектов 01/02. Сборки и прогоны не повторялись. Итог решает CHECK.

Итоговый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2.md","sha256":"1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2"}.

Disposition: `accepted` (5/5, только шаг 16); CHECK → ACT (open); досбор 1/1, счётчики и история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 16). Кредит: адресный отказ MariaDB для TEXT NULL → TEXT NOT NULL и сохранение аддитивного пути на MariaDB/InnoDB. Локальный коммит `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/act-commit.log`. Кампания открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-2b55d45b247dcb0e6d1f1d2568196baa0442b62253850bf386a32a4e3965efb7.md","sha256":"2b55d45b247dcb0e6d1f1d2568196baa0442b62253850bf386a32a4e3965efb7"}.

Операционные эскалации Soft Factory (не меняют исход PDCA): `ed81f9f14821a19db30c8fc6` — `blocked`; `f99515332c963f5ac8cc087d` — `pending`; `12b3cd523d58553843e50a05` — `blocked`. Подробности и ограничения — в точном отчёте выше.

#### Revision history

none

#### Defect history

none для шага 16; история кампании сохранена.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7.md` — закреплённый оригинал PLAN. Кандидат: `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md`, `src/nextorm.mysql/Migrations/MySqlMigrationDiff.cs`, `tests/nextorm.mariadb.tests/Metadata/MariaDbNullabilityTransitionTests.cs`. Материалы DO: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed); принятая база HEAD `b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66`. Принятые четыре пути локально закоммичены в `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`; статус и evidence не индексировались.

#### Progress log

См. общий `## Progress log`, #423 · Step 16 · N=1.

### Step 17

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-17` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `I-08 — адресный отказ SQL Server для nvarchar(max) NULL → nvarchar(max) NOT NULL и сохранение аддитивного пути` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресная диагностика и объяснение ручного перехода, без изменения истории и с сохранением штатного добавления nullable-колонки — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: закреплённый PLAN `msg_23b5d9fe6001kNiDrwMn68GS3t` · context refs: §Preparation record, §Baseline record; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1`
- criteria: I08-SS-NOTNULL-01–04, I08-SS-NOTNULL-BASE — точный текст в §PLAN record `r1`.
- compatibility: `backward-compatible`; история и тесты принятой базы защищены; отдельного разрешения на изменение существующих тестов нет.

#### Original task

См. неизменный полный источник в §Original task этой кампании.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114.md","sha256":"3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114"}

#### Approval record

not applicable: autonomous mode.

#### DO result

Implemented candidate frozen. DO result: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/do-result.md","sha256":"10fc1f6c2f1824c51fe700191d8857d04de661a7ba1b8cf1328597a5ccaf3ba2"}. CHECK packet: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-36a88576a1fd673f592bc969ab7c16f7195bcd9cea94f0b1f4e613ef59b68b42.md","sha256":"36a88576a1fd673f592bc969ab7c16f7195bcd9cea94f0b1f4e613ef59b68b42"}. Live SQL Server proof (I08-SS-NOTNULL-03) remains unverified.

Точный исходный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-0ca3dfb6747cf132c48097204992a6bc24fc68499a5fc722e6494c1b975f289c.md","sha256":"0ca3dfb6747cf132c48097204992a6bc24fc68499a5fc722e6494c1b975f289c"}.

#### CHECK record

Исходный независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-7a428ec66815600ff5dcdc363c5c73145622490c5b11a6b92502b1fe15a11228.md","sha256":"7a428ec66815600ff5dcdc363c5c73145622490c5b11a6b92502b1fe15a11228"}.

Disposition: `not accepted`; CHECK → DO только для досбора доказательств; CHECK остаётся открыт. Один объединённый досбор для I08-SS-NOTNULL-01/02/03/04 запрошен, не выполнен. Для 01/02/04 запрошено независимое наблюдение. Продуктовый дефект не установлен; N=1, r=1, n=1/3 и история дефектов без изменений. CHECK session: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_check_ib995b53bb36e8d9753e40bd3`.

Досбор 1/1: наблюдения 01/02/04 закреплены; для 03 локальный маршрут не дошёл до SQL Server (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/regather-live.log`, wslc exit 255); кандидат неизменен (4/4), защищённые файлы совпали (2/2), `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/regather-identity.log`. Пакет повторного CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-b7b9ba16e4bbf067d88f02a3e89748a2a0e1ebe985e1002fb45ecb7548194a7a.md","sha256":"b7b9ba16e4bbf067d88f02a3e89748a2a0e1ebe985e1002fb45ecb7548194a7a"}. Счётчики и история дефектов без изменений.

Повторный независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-2dcd56060ca2c6223b7dcbf54b5a3fe7acf45ae19dfed63c82d72700def9256d.md","sha256":"2dcd56060ca2c6223b7dcbf54b5a3fe7acf45ae19dfed63c82d72700def9256d"}.

Disposition: `not accepted` (4 met, 1 unverified); `I08-SS-NOTNULL-03` — ресурсный блокер CHECK, не продуктовый дефект. Досбор 1/1 исчерпан. Тот же CHECK открыт в Recovery; ожидать подтверждения изменения доступности разрешённого маршрута. N=1, r=1, n=1/3; история дефектов без изменений. Без перехода и коммита.

Recovery: goose применил версии 1 и 2 на разрешённой тестовой SQL Server, exit 0; каталог подтвердил обе nullable-колонки и удаление временной БД (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/recovery-91cd4216/live.log`). HEAD и четыре хеша совпали. Тот же CHECK открыт; счётчики, история дефектов и досбор 1/1 без изменений. Пакет: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-d2f4e5833bb32a6c3049d1bcef90ca7c5797169224fdf861752b3cde83ec5759.md","sha256":"d2f4e5833bb32a6c3049d1bcef90ca7c5797169224fdf861752b3cde83ec5759"}.

Итоговый независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345.md","sha256":"278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345"}.

Disposition: `accepted` (5/5, только шаг 17); CHECK → ACT (open). N=1, r=1, n=1/3, досбор 1/1; история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 17). Кредит: адресный отказ SQL Server для nvarchar(max) NULL → NOT NULL и сохранение аддитивного пути. Локальный коммит `0ca653ac49ec5a22a3075668237df3f72b699d42` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/act-commit.log`. Кампания открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-738325d692ac4dddf7d8655165860f6960e5ed8c8b169034ec8acfb29756d20e.md","sha256":"738325d692ac4dddf7d8655165860f6960e5ed8c8b169034ec8acfb29756d20e"}.

Операционные эскалации Soft Factory (не меняют результат PDCA): `ed81f9f14821a19db30c8fc6` — `blocked`; `f99515332c963f5ac8cc087d` — `pending`; `12b3cd523d58553843e50a05` — `blocked`.

#### Revision history

none.

#### Defect history

none для шага 17; история кампании сохранена.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114.md` — закреплённый оригинал PLAN. Candidate: `src/nextorm.sqlserver/Migrations/SqlServerMigrationDiff.cs`, `tests/nextorm.sqlserver.tests/Metadata/SqlServerNullabilityTransitionTests.cs`, `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md`; immutable identities in `.pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/final-identity.log`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed); база HEAD `0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a`. Четыре пути кандидата локально закоммичены в `0ca653ac49ec5a22a3075668237df3f72b699d42`. Статус и evidence не индексировались.

#### Progress log

См. общий §Progress log: Step 17, N=1.

### Step 18

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-18` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change` · I-08 — адресный отказ ClickHouse для `Nullable(String) → String` и сохранение аддитивного пути · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: адресный отказ для одной существующей неключевой колонки обычной нешардированной управляемой таблицы и сохранение штатного аддитивного пути.
- phase: `ACT` · record: `completed` · outcome: `accepted` (только шаг 18)
- source: §Original task кампании · context refs: §Preparation record, §Baseline record, §Checkpoint
- criteria: `I08-CH-NOTNULL-01`–`04`, `I08-CH-NOTNULL-BASE` — точный текст в §PLAN record r1.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`, §Original task (единый исходный текст и источники критериев).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077.md","sha256":"e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077"}

#### Approval record

not applicable: autonomous mode.

#### DO result

Реализация завершена. Исходное сообщение DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-0ec840bb9ec64df0883b1ba5b7e42cbefffbb198ce599ad4e1e1aabf268182a0.md","sha256":"0ec840bb9ec64df0883b1ba5b7e42cbefffbb198ce599ad4e1e1aabf268182a0"}. Подробный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-41e08994f3969e5a7c88c1bb4894b03d105a447b9d8d00199681cea873c9e3b4.md","sha256":"41e08994f3969e5a7c88c1bb4894b03d105a447b9d8d00199681cea873c9e3b4"}. Кандидат: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/candidate.log`. Backward-compatible: существующие тесты не изменены, база сравнения — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/pre-work.log`. Пакет для независимого CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/check-0fb5568ea5dc11cbb8b37af2d90ce32d5c1a2cbee79b56abcc1d1e9e140b520f.md","sha256":"0fb5568ea5dc11cbb8b37af2d90ce32d5c1a2cbee79b56abcc1d1e9e140b520f"}.

#### CHECK record

Независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-b43997f1aaa80cd4396947603fd72201bb0a86e50d447e69936b7d5c19fd4782.md","sha256":"b43997f1aaa80cd4396947603fd72201bb0a86e50d447e69936b7d5c19fd4782"}.

Disposition: `accepted` (5/5, только шаг 18); CHECK → ACT (open). N=1, r=1, n=1/3; история дефектов без изменений.

#### ACT record

Record: completed; outcome: accepted (5/5, только шаг 18). Кредит: адресный отказ ClickHouse для Nullable(String) → String и сохранение аддитивного пути. Локальный коммит `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1` (4 файла, exit 0): `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/act-commit.log`. Кампания открыта; следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-c34c1f84952687e92d7da6148d430d022c0eaa3a684a9b46018605a7f402e59d.md","sha256":"c34c1f84952687e92d7da6148d430d022c0eaa3a684a9b46018605a7f402e59d"}.

Операционные эскалации Soft Factory (не меняют исход PDCA): `ed81f9f14821a19db30c8fc6` — `blocked` (путь доставки без `attempts/n1/regather/`); `f99515332c963f5ac8cc087d` — `pending` (решение primary отсутствует); `12b3cd523d58553843e50a05` — `blocked` (расхождение handoff, гипотеза формата; оригинал HTTP 404).

#### Revision history

none.

#### Defect history

none для шага 18; сохранена история кампании.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077.md` — закреплённый оригинал PLAN.

Кандидат и четыре изменённых пути: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/candidate.log`; отчёт и пакет — §DO result.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed); база HEAD `0ca653ac49ec5a22a3075668237df3f72b699d42`. Четыре пути кандидата локально закоммичены в `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`; ledger: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/candidate.log`. Статус и evidence не индексировались.

#### Progress log

См. общий §Progress log, Step 18 / N=1.

### Step 19

#### Current state

- task: `#423` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: I-08 — ручной backfill одной неключевой колонки PostgreSQL `text NULL` через штатный goose без изменения схемы · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: заполнить только NULL выбранным текстовым значением, сохранив остальные строки и непрерывность истории миграций — §PLAN record и §Original task.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: точный dispatch `ses_aut_softfactory_run_00mx5zpqoi_25422be06820` / `msg_23b935c79001PHmxbIAfLYAoJ1` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I08-PG-BACKFILL-01`, `I08-PG-BACKFILL-02`, `I08-PG-BACKFILL-03`, `I08-PG-BACKFILL-BASE` — точный текст в §PLAN record r1.

#### Original task

См. неизменный `## Original task` в `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` (исходное поручение и критерии по точным ссылкам).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee.md","sha256":"d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee"}

#### Approval record

not applicable: autonomous mode

#### DO result

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/do-result.md","sha256":"469f920bb85b3bba0897c1364297f5b7c9f9b9ac6a6d05f0e070da4d13b45876"}

Кандидат реализован и заморожен. Точный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-f7e76bc4b6bf1fee51fef4c3d84d6d1d66f026f69157fb6624a16ada0f00db78.md","sha256":"f7e76bc4b6bf1fee51fef4c3d84d6d1d66f026f69157fb6624a16ada0f00db78"}.

#### CHECK record

Accepted (4/4), только шаг 19; CHECK → ACT (open). Точный отчёт CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb.md","sha256":"0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb"}.

#### ACT record

Record: completed; outcome: accepted (4/4), только шаг 19. Кредит: ручной backfill одной колонки PostgreSQL без изменения схемы или нарушения истории goose. Коммит `2774c694effd20a9abe3c0dd342aa7c80abb682e`; лог `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/act-commit.log`. I-08 целиком, P-02 и кампания остаются открыты.

#### Lessons learned

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-8fe7bd17c57e93462246da433bc9f851d1b81c23e0e0f362939316df36456192.md","sha256":"8fe7bd17c57e93462246da433bc9f851d1b81c23e0e0f362939316df36456192"}

Транспорт Soft Factory (операционный учёт, не исход PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`; в запрошенном пути пропущено `attempts/n1/regather/`, точный исходный пакет доступен по вложенному пути.
- `f99515332c963f5ac8cc087d` — `pending`; решение primary не записано.
- `12b3cd523d58553843e50a05` — `blocked`; сбой сравнения счётчиков, гипотеза о формате не подтверждена, исходящий DO-handoff недоступен (HTTP 404).

#### Revision history

none

#### Defect history

none — история кампании сохранена в §Campaign state.

#### Changed files

- `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md` — согласованные разделы ручного backfill PostgreSQL.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1` — ledger, логи и идентификаторы кандидата.

- `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN и checkpoint шага 19.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee.md` — точный закреплённый отчёт PLAN.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). База: `be4fa375faf460f6e0aed878b6f3ab79bd7a99c1`. Только два руководства включены в коммит `2774c694effd20a9abe3c0dd342aa7c80abb682e`; статус не индексирован. Push и merge не выполнялись.

#### Progress log

См. общий `## Progress log`, #423 · Step 19 · N=1.

### Step 20

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-20` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous` · kind: `change`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: одна существующая неключевая колонка обычной нешардированной управляемой таблицы PostgreSQL · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: I-08 — ручной переход PostgreSQL `text NULL` → `text NOT NULL` после backfill с продолжением истории миграций — §PLAN record и §Original task
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: точный dispatch PLAN · context refs: §Preparation record, §Baseline record, §Checkpoint · evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1`
- criteria: `I08-PG-MANUAL-NN-01`, `I08-PG-MANUAL-NN-02`, `I08-PG-MANUAL-NN-03`, `I08-PG-MANUAL-NN-BASE` — §PLAN record r1

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`, §Original task; неизменные исходные тексты и критерии по точным ссылкам в этом разделе.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8.md","sha256":"4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8"}

#### Approval record

not applicable: autonomous mode.

#### DO result

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-b0e39ecfe60b131e8a221b5c04656fa464d73231d8e0fc60cd446a89a61e5cd2.md","sha256":"b0e39ecfe60b131e8a221b5c04656fa464d73231d8e0fc60cd446a89a61e5cd2"}

Точный исходный ответ DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-8dffd992de4ad546e04e1b7c786a6fbfdee827729717b7f742ee3d1231d836ea.md","sha256":"8dffd992de4ad546e04e1b7c786a6fbfdee827729717b7f742ee3d1231d836ea"}

#### CHECK record

not accepted; CHECK открыт, один запрос досбора для I08-PG-MANUAL-NN-01, I08-PG-MANUAL-NN-02, I08-PG-MANUAL-NN-BASE на том же кандидате. Дефект продукта не установлен; N=1, r=1, n=1/3. Точный отчёт CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-6e1c5a616f7570782557468bfd870cc6524af5ba8dc34628ffc24bcb1699bd7e.md","sha256":"6e1c5a616f7570782557468bfd870cc6524af5ba8dc34628ffc24bcb1699bd7e"}

Досбор 1/1 на неизменном кандидате: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/attempts/n1/regather/result.md`. Повторный CHECK ожидается; счётчики без изменений.

Повторный CHECK: accepted (4/4), только шаг 20; CHECK → ACT (open). {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-ac73a1038c6591c9701ac1cc6da2f92a74f5e70c371daaedd8c39671e09297c6.md","sha256":"ac73a1038c6591c9701ac1cc6da2f92a74f5e70c371daaedd8c39671e09297c6"}

#### ACT record

Record: completed; outcome: accepted (4/4), только шаг 20. Кредит: ручной переход PostgreSQL text NULL → text NOT NULL после backfill с продолжением истории goose. Коммит `f41781a79c389dcc174755bacfe24af55511bfa6`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/act-commit.log`. I-08 целиком, P-02 и кампания остаются открыты.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-e8ac6fb1b028f69b3ce735d37c654ea92b50cd4c3180ce41a2961d0e595b8b25.md","sha256":"e8ac6fb1b028f69b3ce735d37c654ea92b50cd4c3180ce41a2961d0e595b8b25"}.

История транспорта Soft Factory (операционные результаты, не вердикты PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`: при доставке пакета шага 9 пропущен `attempts/n1/regather/`; SHA-256 вложенного пакета совпал. Повторный досбор не требовался. Отчёт `ses_dcdf9a305ffeIBFWDE13eArGjP/msg_238036132001znYovUCgQQxty5`.
- `f99515332c963f5ac8cc087d` — `pending`: ожидался артефакт восстановления CHECK шага 9; первичное решение не записано.
- `12b3cd523d58553843e50a05` — `blocked`: возможное расхождение формата счётчиков DO шага 13; отклонённый handoff недоступен (HTTP 404); изменение счётчиков не подтверждено. Отчёт `ses_dcdf9a305ffeIBFWDE13eArGjP/msg_23ad39c1e001wm3HG0As5GDUPm`.

#### Revision history

none.

#### Defect history

none for step 20; prior history retained.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN и checkpoint; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8.md` — закреплённый исходный PLAN. `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md` — ручной переход после backfill; evidence в корне шага.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked. Baseline `2774c694effd20a9abe3c0dd342aa7c80abb682e`. Принятые изменения только двух руководств закоммичены: `f41781a79c389dcc174755bacfe24af55511bfa6`; лог `.pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/act-commit.log`. Статус не добавлен в индекс; без push и merge.

#### Progress log

§Progress log — Step 20, N=1.

### Step 21

#### Current state

- task: `nextorm-423-step-21` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, одна пара таблиц SQLite, одна связь · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: добавить простой FK к существующей колонке ручной перестройкой SQLite и продолжить ту же историю NextORM.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: точный dispatch в §PLAN record · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I08-SQLITE-REBUILD-01`, `-02`, `-03`, `I08-SQLITE-REBUILD-BASE` — §PLAN record r1.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — §Original task.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab.md","sha256":"7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab"}

Диспетч, до открытия шага: исходный PLAN `ses_aut_softfactory_run_00mx5zpqoi_25422be06820/msg_23baf8fb5001xBUUqd5ocEsFN8` (`change`); конфликт `ses_aut_softfactory_run_00mx5zpqoi_25422be06820_executor_i3385c967657a60776fc85738/msg_23bb1484b001n59MNEsqT2sdF6` — не была установлена сопоставимая исходная SQLite-фикстура. Исправление `ses_aut_softfactory_run_00mx5zpqoi_25422be06820/msg_23c138572001LcOAm28ftXL20q` сохраняет `change` на подтверждённом сценарном основании, не меняя принятую базу кампании и не открывая попытку.

Сценарное основание: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/scenario-basis/report.md` (SHA-256 `ae7a6e775b84dc8bcd03b0aba642d4ee0b42888f51acd3a9dcb23fdab9a8d751`); исходные артефакты сверены с отпечатками отчёта. SQLite 3.53.4, FK=1, история 0/1, 2 родительские и 3 дочерние строки, 0 несовместимых; целевой preview не применялся. Сборка net10 — происхождение наблюдения, не CHECK. Принятый HEAD: `f41781a79c389dcc174755bacfe24af55511bfa6`.

#### Approval record

not applicable: autonomous mode.

#### DO result

Точный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-bcd5907c4c34ee590ca34b1ecee327688a5426a3bd00dd16e06b09074d609546.md","sha256":"bcd5907c4c34ee590ca34b1ecee327688a5426a3bd00dd16e06b09074d609546"}

Кандидат реализован: EN/RU `docs/{,ru/}advanced/model-migrations.md`, разделы со строки 146. Исполняемый пример ручной перестройки и порядок продолжения истории; продуктовый код, API и существующие тесты не изменялись. Идентичность и проверка пробелов: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/candidate.log`; снимок до работы: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/pre-work.log`.

Один live-сценарий, exit 0: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/live-rebuild.log`. Штатный goose применил v2, история 0/1/2, FK определён, обе схемы колонок и все 5 строк сохранены, `foreign_key_check` пуст. Наблюдение сделано на SQLite 3.53.4 с FK=1. Не проверены отрицательная вставка и NextORM no-op / последующий аддитивный переход. Сборка для дополнительных наблюдений не запускалась: `MemAvailable=2001604 kB` на последней проверке (<2621440), код не менялся. Самостоятельного вердикта нет.


#### CHECK record

Точный отчёт CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-d2632a8661f5132f526917c01d0f889254a1011f18d4536d1f231a65988224b1.md","sha256":"d2632a8661f5132f526917c01d0f889254a1011f18d4536d1f231a65988224b1"}

`not accepted`: один досбор запрошен (`-01`, `-02` — executor; `-03` — scout), досбор 1/1 записан ниже. Реализационный дефект не установлен; N=1, r=1, n=1/3 без изменений.

Досбор 1/1, тот же кандидат, N=1 r=1 n=1/3. Запрос: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-d2632a8661f5132f526917c01d0f889254a1011f18d4536d1f231a65988224b1.md` (SHA-256 из имени).
- `-01`: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-fk.log`, exit 0: SQLite 3.53.4, FK=1, ожидаемый отказ с extended code 787, строка не вставлена.
- `-02`: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-history.log`, exit 0: неизменённая модель возвращает null, сгенерирован один ADD COLUMN без FK DDL; goose применил v3, один FK и все пять строк сохранены, история 0–3. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-build.log`, exit 0, 0 предупреждений, 0 ошибок; проверочный net11 harness, `MemAvailable=8055028 kB` перед сборкой. Коды двух live-команд: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-exits.log`.
- `-03`: точное наблюдение scout `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-9c37c5253f828977cb0975b6b529777cf73be19cb640a33fab616ae38e2058f3.md` (SHA-256 `9c37c5253f828977cb0975b6b529777cf73be19cb640a33fab616ae38e2058f3`); адресные наблюдения EN/RU и соответствие ручного SQL. Отдельная сверка `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-identity.log`: хеши обоих руководств совпали с кандидатом, два защищённых статуса — с pre-work. CHECK не запрашивал новый аудит BASE, различий защищённых файлов не обнаружено.

Итоговый CHECK после досбора: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-f4541e56dab7e563cb5ed0c76eaf341c1681aeb818d2e4ba0f02ea4accc43987.md","sha256":"f4541e56dab7e563cb5ed0c76eaf341c1681aeb818d2e4ba0f02ea4accc43987"}

#### ACT record

Record: completed; outcome: accepted (4/4, только шаг 21). Кредит: действующий одноколоночный FK после ручной перестройки SQLite с сохранением строк и продолжением истории goose. Новый принятый снимок `f01865bec531dc0906a64d5e3de2363a1e273cbc`; Git exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/act-commit.log`. I-04/I-08 полностью, P-02 и #423 остаются открыты. Следующий шаг не открыт.

#### Lessons learned

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-419ecaaf0f40709f070e5aea632d0fb9017247c6203ea2aab8b41479f7003b73.md","sha256":"419ecaaf0f40709f070e5aea632d0fb9017247c6203ea2aab8b41479f7003b73"}

Транспортные события (операционные, без изменения исхода): `ed81f9f14821a19db30c8fc6` — blocked; `f99515332c963f5ac8cc087d` — pending; `12b3cd523d58553843e50a05` — blocked; `8f962b49db3f71bc9b2bfc35` — blocked; `a12bcd68e7841ec237e8cef9` — blocked. Обстоятельства и пределы — в закреплённой ретроспективе.

#### Revision history

none — предыдущий диспетч не открывал шаг.

#### Defect history

none — история кампании сохранена в §Campaign state.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab.md` — точный отчёт; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/scenario-basis/` — предоставленные сценарные доказательства. EN/RU руководства обновлены; продуктовый код не изменён.

#### Git state

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle; untracked. Baseline: `f41781a79c389dcc174755bacfe24af55511bfa6`. Закоммичены только два принятых руководства: `f01865bec531dc0906a64d5e3de2363a1e273cbc`. Статус не индексировался; без push и merge.

#### Progress log

§Progress log — Step 21, N=1.

### Step 22

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-22` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change` — I-07 / I-08, PostgreSQL · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление обязательной колонки `integer` в заполненную таблицу PostgreSQL с продолжением истории.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820` / `msg_23c1eebaf001E49LZdQlFBpnRx` · context refs: §Preparation record, §Baseline record, §Checkpoint.
- criteria: `I07-PG-REQUIRED-FILL-01/02/03/BASE` — точный текст в §PLAN record r1.
- Принятая основа: шаг 21, `f01865bec531dc0906a64d5e3de2363a1e273cbc`; после шага 20 изменены только руководства EN/RU. Сценарий сверён с §Step 20 / CHECK record и `attempts/n1/regather/live.log:33–50` шага 20: после v3 пять строк, `value text NOT NULL`, применены версии 1–3. Это не доказывает текущую live-доступность PostgreSQL.
- Notice: упоминание активного локального среза в Allowed surface относится к шагу 20; ограничения хартии и исходного PLAN неизменны.

#### Original task

См. §Original task кампании и указанные там неизменные источники.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505.md","sha256":"03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505"}

#### Approval record

not applicable: autonomous mode

#### DO result

Кандидат завершён; независимая проверка ожидается. DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-98e1c4ca896800ffbc560f36e92ee1ff095e9204ec72856c88e71b40261e2fc3.md","sha256":"98e1c4ca896800ffbc560f36e92ee1ff095e9204ec72856c88e71b40261e2fc3"}; идентичность: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/candidate.sha256`. Backward-compatible; тесты и API не менялись.

Исходный DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-63fe56c0a93d8c80bf6538027da001c4b606b75b1127ef870387b546c802aca2.md","sha256":"63fe56c0a93d8c80bf6538027da001c4b606b75b1127ef870387b546c802aca2"}

#### CHECK record

Независимый CHECK: `not accepted`; один ограниченный досбор для I07-PG-REQUIRED-FILL-01/02/03 запрошен, ещё не выполнен. Кандидат и счётчики неизменны; дефект не установлен. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-1e7aa9106b3173c44e93c85e05444ea50cb75f4be0cc8309b6701d51965e01fc.md","sha256":"1e7aa9106b3173c44e93c85e05444ea50cb75f4be0cc8309b6701d51965e01fc"}
Досбор 1/1: `03` — `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/regather/docs-observation.md`; `01/02` — live-прогон не начат, разрешённая изолированная среда не установлена, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/regather/environment.log`.
Повторный CHECK: `not accepted`, восстановимый блокер среды. `01/02` unverified, `03/BASE` met. Фаза CHECK остаётся открытой; второй досбор не назначен. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-b5482ffa2dda6752b22cd47f4f84cf2209a726910e1d9b0c2d35f893bca16c9a.md","sha256":"b5482ffa2dda6752b22cd47f4f84cf2209a726910e1d9b0c2d35f893bca16c9a"}
Окончательный CHECK шага: accepted (4/4); блокер снят. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-0f38f524d60aab0971526c753750515dd7a8bb4fc00812afec74feb1001f9dbc.md","sha256":"0f38f524d60aab0971526c753750515dd7a8bb4fc00812afec74feb1001f9dbc"}

#### ACT record

ACT завершён: принят только шаг 22 (4/4), §CHECK record. Ручной переход PostgreSQL для одной заполненной нешардированной таблицы и продолжение истории. I-07/I-08 в целом, P-02 и кампания остаются открыты. Коммит `90516bad36ee5c8302039b8625613932788cf3ba`, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/act-commit.log`. Следующий шаг не открыт.

#### Lessons learned

Ретроспектива завершена. Полный независимый отчёт, включая все шесть технических эскалаций и их исходы: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-d05fd6a14f041a05dff119145e566e110184d741cae1a8c04dd46c3ce38e95a0.md","sha256":"d05fd6a14f041a05dff119145e566e110184d741cae1a8c04dd46c3ce38e95a0"}

#### Revision history

none

#### Defect history

none

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → PLAN и checkpoint; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505.md` → закреплённый PLAN. `docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md` → симметричное руководство по ручному добавлению. Оба руководства закоммичены в `90516bad36ee5c8302039b8625613932788cf3ba`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). HEAD: `f01865bec531dc0906a64d5e3de2363a1e273cbc`; Итоговый HEAD: `90516bad36ee5c8302039b8625613932788cf3ba`. Коммит только двух руководств; статус и доказательства не включены. Push и merge не выполнялись.

#### Progress log

См. общий §Progress log — N=1, Step 22.

### Step 23

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-23` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, I-07 / I-08, одна заполненная дочерняя таблица SQLite · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление обязательной колонки с явным заполнением и продолжением истории NextORM — §PLAN record и §Original task являются источниками
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: точный диспетч PLAN `msg_23c387d10001CWFtBUTeZ90Uyd` · context refs: §Preparation record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1`
- criteria: §Step 23 / PLAN record r1; точный источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`, §Original task — неизменные оригиналы поручения и критериев по точным ссылкам этой секции.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}

#### Approval record

not applicable: autonomous mode

#### DO result

DO started; backward-compatible; baseline: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/pre-work.json`; изменения исходных тестов и API не разрешены.

Кандидат реализован; доказательства передаются на независимый CHECK. DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-935806637879a04a03d24b8a5ff27eec0de3a482c75a34516f0f88072adf0e1d.md","sha256":"935806637879a04a03d24b8a5ff27eec0de3a482c75a34516f0f88072adf0e1d"}; identity: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/candidate.sha256`.

Исходный DO (точный диспетч): {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-00c894f369d39f69eab6a45c1b6a56112474b4d1e8d52a5c1baabbe044769f8f.md","sha256":"00c894f369d39f69eab6a45c1b6a56112474b4d1e8d52a5c1baabbe044769f8f"}

#### CHECK record

Независимый CHECK: `not accepted`, 3/4 met; `I07-SQLITE-REQUIRED-FILL-03` unverified. Запрошен один досбор через `pdca-scout` (ещё не выполнен), без изменения кандидата, дефекта реализации или новой попытки. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-00785306d3b60c364e0373213feb6c0996c2b9762a717d49ad599ee8e427acb0.md","sha256":"00785306d3b60c364e0373213feb6c0996c2b9762a717d49ad599ee8e427acb0"}

Досбор 1/1 по `I07-SQLITE-REQUIRED-FILL-03`: независимое наблюдение {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-b43e25dcdca237020e7d3ef3eb401af412f830e1d37285f7317253afda82b16c.md","sha256":"b43e25dcdca237020e7d3ef3eb401af412f830e1d37285f7317253afda82b16c"}; идентичность HEAD и обеих страниц сверена executor, exit 0: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/attempts/n1/regather/identity.log`. Миграции не повторялись; ожидается CHECK.

Повторный независимый CHECK: accepted (4/4), только шаг 23; пробел закрыт, счётчики без изменений. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-75281bb2a3b51fd24b8cdc72dccba18e18c97ca4c69b716da0feb869ef10a638.md","sha256":"75281bb2a3b51fd24b8cdc72dccba18e18c97ca4c69b716da0feb869ef10a638"}

#### ACT record

ACT завершён: принят только шаг 23 (4/4), §CHECK record. Ручное добавление обязательной колонки sqlite с явным заполнением и продолжением истории. I-07/I-08 в целом, P-02 и кампания остаются открыты. Локальный коммит двух руководств `6e00db8818127cb94394b89607667136c4857b36`, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/act-commit.log`. Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-1e939aed83ece0a9225c7316f38f01d51c9a702f0f4272b0cfe32e57b262606d.md","sha256":"1e939aed83ece0a9225c7316f38f01d51c9a702f0f4272b0cfe32e57b262606d"}. Тот же полный отчёт фиксирует технические эскалации Soft Factory (без изменения исхода PDCA): `ed81f9f14821a19db30c8fc6` — blocked; `f99515332c963f5ac8cc087d` — pending; `12b3cd523d58553843e50a05` — blocked; `8f962b49db3f71bc9b2bfc35` — blocked; `a12bcd68e7841ec237e8cef9` — blocked; `86c10ff452c4337dec95a107` — blocked.

#### Revision history

none

#### Defect history

none

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → PLAN и checkpoint; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md` → закреплённый PLAN.

`docs/advanced/model-migrations.md`, `docs/ru/advanced/model-migrations.md` → парное руководство SQLite; оба файла доставлены в `6e00db8818127cb94394b89607667136c4857b36`.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Исходный HEAD: `90516bad36ee5c8302039b8625613932788cf3ba`. Итоговый HEAD: `6e00db8818127cb94394b89607667136c4857b36`. Коммит только двух руководств; статус и доказательства не включены. Push и merge не выполнялись.

#### Progress log

§Progress log — Step 23, N=1.

### Step 24

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-24` · form: `incremental` · specialized skill: `pdca-dotnet` + `nextorm-pdca`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change — I-07 / I-08, MySQL/InnoDB` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление обязательной колонки с явным заполнением и продолжением истории — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820 / msg_23c438d5e001PSfS63EZaMEk4S` · context refs: §Preparation record, §Baseline record, §Checkpoint; evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1`.
- criteria: `I07-MY-REQUIRED-FILL-01`, `I07-MY-REQUIRED-FILL-02`, `I07-MY-REQUIRED-FILL-03`, `I07-MY-REQUIRED-FILL-BASE` — точный текст в §PLAN record r1.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → §Original task (точные ссылки на неизменные исходные тексты и критерии).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md","sha256":"12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f"}

#### Approval record

not applicable: autonomous mode

#### DO result

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-46bca8513a35b7a57a2f7788498d5580cf202a92b4a63ba20c412a66396729fe.md","sha256":"46bca8513a35b7a57a2f7788498d5580cf202a92b4a63ba20c412a66396729fe"}

Candidate: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/candidate.sha256`; pre-work: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/pre-work.log`. Backward-compatible; исключений нет, исходные тесты не менялись.

Точный исходный отчёт DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-e59739ffad25ae9a143d13ab13141ccc1a8e5e6549605bb50849bc81ad99a622.md","sha256":"e59739ffad25ae9a143d13ab13141ccc1a8e5e6549605bb50849bc81ad99a622"}

#### CHECK record

Независимый CHECK: `not accepted`, 1/4 met, 3/4 unverified. Запрошен один совместный досбор по 01–03 на неизменном кандидате; дефект не установлен, счётчики без изменений. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-c81039304094ab73bdc94e826d4bc2e9c11d9050cc767e82bb0ef2dc14ab729e.md","sha256":"c81039304094ab73bdc94e826d4bc2e9c11d9050cc767e82bb0ef2dc14ab729e"}

Досбор 1/1: диагностирован недоступный авторизованный маршрут MySQL (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/attempts/n1/regather/mysql-diagnostic.log`); live-сценарий не выполнен. Отчёт scout и сверка неизменных хешей переданы в {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-089e16f397612cd33ea837d4f219c5579fb59ae237a45ae98f38c1e602beea36.md","sha256":"089e16f397612cd33ea837d4f219c5579fb59ae237a45ae98f38c1e602beea36"}. Счётчики и история дефектов без изменений.

Повторный независимый CHECK: not accepted, 2/4 met, 2/4 unverified. Блокер ресурса подтверждён; CHECK открыт, без новой попытки, дефекта или перехода. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-d7b13c912470c16c57869b908dadd0849bbb155c31a8e603e422c9b91d67975e.md","sha256":"d7b13c912470c16c57869b908dadd0849bbb155c31a8e603e422c9b91d67975e"}

Recovery: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/wslc-recovery.log` — exit 0, MySQL 8.4.11/InnoDB, аутентификация подтверждена; миграция не запускалась. Счётчики и досбор 1/1 без изменений. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1.md","sha256":"e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1"}

CHECK после восстановления доступа: not accepted, 2/4 met, 2/4 unverified. Прежний блокер подключения снят, обязательного live-результата по 01–02 нет. CHECK открыт, без новой попытки, дефекта или перехода. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-75fa6e37d063b83cda3f00af27e7f1f4132602cf428befda6962ded959b7e21d.md","sha256":"75fa6e37d063b83cda3f00af27e7f1f4132602cf428befda6962ded959b7e21d"}

Авторизованное продолжение CHECK: живой сценарий 1/1, exit 0, очистка exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/mysql-live-result.log`); генерация и no-op exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/generate-live.log`); ошибки подготовки сохранены (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/mysql-live.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/mysql-live-run.log`). Кандидат, счётчики, досбор 1/1 и история дефектов неизменны. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-43b9ef725cfcbc4d567a36349b00f2589dee02ea7c9ebf0dbf107d44782ccf79.md","sha256":"43b9ef725cfcbc4d567a36349b00f2589dee02ea7c9ebf0dbf107d44782ccf79"}

Итоговый независимый CHECK: accepted, 4/4; только шаг 24. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-3d042e309f93a63cca2473539dc0c7d8e56bdd1d89d1c24003a50984be76084b.md","sha256":"3d042e309f93a63cca2473539dc0c7d8e56bdd1d89d1c24003a50984be76084b"}

#### ACT record

ACT завершён: принят только шаг 24 (4/4), см. §CHECK record. Ручное добавление обязательной колонки MySQL/InnoDB с явным заполнением и продолжением истории. I-07/I-08 в целом, P-02 и кампания открыты. Локальный коммит двух руководств `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/act-commit.log`. Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-cce487313566adae3ca0a11a78f2f67c0b877f17b2ba0617f0f9fd56ae1cfbea.md","sha256":"cce487313566adae3ca0a11a78f2f67c0b877f17b2ba0617f0f9fd56ae1cfbea"}

Технические эскалации Soft Factory (операционные исходы, без изменения PDCA; детали в том же точном отчёте): `ed81f9f14821a19db30c8fc6` — blocked; `f99515332c963f5ac8cc087d` — pending; `12b3cd523d58553843e50a05` — blocked; `8f962b49db3f71bc9b2bfc35` — blocked; `a12bcd68e7841ec237e8cef9` — blocked; `86c10ff452c4337dec95a107` — blocked.

#### Revision history

none

#### Defect history

none — история кампании сохранена

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → запись PLAN; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md` → закреплённый оригинал PLAN. Документация: `docs/advanced/model-migrations.md` и `docs/ru/advanced/model-migrations.md` — ручная миграция MySQL и продолжение истории. Код и тесты не изменены.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed); исходный HEAD `6e00db8818127cb94394b89607667136c4857b36`. Локальный коммит только двух руководств: `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c` (exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/act-commit.log`); статус не индексирован, без push и merge.

#### Progress log

См. общий §Progress log; N=1, Step 24.

### Step 25

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-25` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, I-07 / I-08, одна обычная нешардированная дочерняя таблица MariaDB/InnoDB · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление `INT NOT NULL` с явным заполнением, без постоянного `DEFAULT`, с сохранением ручного FK и продолжением истории — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820` / `msg_23c62130c001j26F9WqM7c9tRZ` · context refs: §Preparation record, §Baseline record, §Checkpoint · evidence root: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1`
- criteria: `I07-MDB-REQUIRED-FILL-01`, `I07-MDB-REQUIRED-FILL-02`, `I07-MDB-REQUIRED-FILL-03`, `I07-MDB-REQUIRED-FILL-BASE` — точный текст в §PLAN record `r1`.

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → §Original task (единственная каноническая запись).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7.md","sha256":"484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

Исходный ответ DO: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-ecd11d81ae2e59344c1220ed16dd6b1159cbd952b47b23bc63a43cb76b77d7bf.md","sha256":"ecd11d81ae2e59344c1220ed16dd6b1159cbd952b47b23bc63a43cb76b77d7bf"}

Кандидат реализован и заморожен; независимая проверка ожидается. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-a8a9af49d6b12befdf20fe09d72370358b17bf84e597a9ab01baebc9f5c08fea.md","sha256":"a8a9af49d6b12befdf20fe09d72370358b17bf84e597a9ab01baebc9f5c08fea"}

Совместимость: backward-compatible, исключений нет. Исходные тесты и API не изменены. База `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c` и §Baseline record; идентичность кандидата: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/candidate.sha256`.

#### CHECK record

Независимый CHECK: `not accepted`; CHECK → DO только для ограниченного досбора, не новая попытка. `-01`, `-02`, `-03` unverified, `-BASE` met. Досбор 0/1 завершено; 1/1 запрошен. Кандидат и история дефектов неизменны. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0.md","sha256":"3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0"}

Досбор 1/1: live exit 0, 1/1 и cleanup exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/mariadb-live-retry.log`); исходный setup exit 1 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/mariadb-live.log`); генерация exit 0 (`.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/generate-live.log`); наблюдение -03 {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-aa0dfb70f82b4e9eb6aab9d390fc916e724a0713edc5b64ef618b48f3f45d4c0.md","sha256":"aa0dfb70f82b4e9eb6aab9d390fc916e724a0713edc5b64ef618b48f3f45d4c0"}; идентичность `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/regather-identity.log`. Повторный вердикт получен.

Итоговый независимый CHECK: `accepted`, 4/4; только шаг 25. {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-8bd669050b1dac192e628abbc447779d7e63f0b9576b29c923d8696428fc6824.md","sha256":"8bd669050b1dac192e628abbc447779d7e63f0b9576b29c923d8696428fc6824"}

#### ACT record

ACT завершён: принят только шаг 25 (4/4). Ручное добавление обязательной колонки MariaDB/InnoDB с явным заполнением и продолжением истории. Локальный коммит двух руководств `1670849760833086e2e0f16a050254fc696b6e28`, exit 0, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/act-commit.log`. I-07/I-08 в целом, P-02 и кампания открыты. Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-dcfaef953537f4f0024cde5338a002c06475ba257b1c5762d78be9b74867e402.md","sha256":"dcfaef953537f4f0024cde5338a002c06475ba257b1c5762d78be9b74867e402"}

Операционный учёт Soft Factory (исходы из той же ретроспективы; не меняют итог PDCA): `ed81f9f14821a19db30c8fc6` blocked; `f99515332c963f5ac8cc087d` pending; `12b3cd523d58553843e50a05` blocked; `8f962b49db3f71bc9b2bfc35` blocked; `a12bcd68e7841ec237e8cef9` blocked; `86c10ff452c4337dec95a107` blocked.

#### Revision history

`none`

#### Defect history

`none` для шага 25; прежняя история сохранена в записях предыдущих шагов и §Campaign state.

#### Changed files

- `docs/advanced/model-migrations.md` и `docs/ru/advanced/model-migrations.md` → согласованные инструкции MariaDB.

- `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → открыт PLAN шага 25 в общем статусе.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7.md` → закреплён исходный PLAN; продуктовые файлы не менялись.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked; baseline `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c`. Два руководства закоммичены в `1670849760833086e2e0f16a050254fc696b6e28`; статус не индексировался. Без push и merge.

#### Progress log

См. общий §Progress log — N=1, Step 25.

### Step 26

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-26` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change; I-07 / I-08, SQL Server` · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление одной обязательной `int NOT NULL` колонки с явным заполнением, без постоянного DEFAULT, с сохранением FK и продолжением истории — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: §Original task · context refs: §Preparation record, §Checkpoint, §Step 2 / CHECK record, §Step 25 / ACT record
- criteria: `I07-SS-REQUIRED-FILL-01`, `I07-SS-REQUIRED-FILL-02`, `I07-SS-REQUIRED-FILL-03`, `I07-SS-REQUIRED-FILL-BASE` — §PLAN record `r1`

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` §Original task (неизменный исходный текст по указанным там точным ссылкам).

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59.md","sha256":"0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-41640c955c82870373ed76cbde2216b9de2b0f5e3dc12811369be94a11ff4d8d.md", "sha256": "41640c955c82870373ed76cbde2216b9de2b0f5e3dc12811369be94a11ff4d8d"}

Исходный отчёт DO: {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-d825e95e86e96c87014a3f33e8e9ff3277e8c3da54599d60b6e79ae003bfdf83.md", "sha256": "d825e95e86e96c87014a3f33e8e9ff3277e8c3da54599d60b6e79ae003bfdf83"}

#### CHECK record

{"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e.md", "sha256": "9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e"}

`not accepted`; ограниченный досбор по I07-SS-REQUIRED-FILL-01 и I07-SS-REQUIRED-FILL-02 запрошен впервые в r1; N=1, r=1, n=1/3. Продуктовый дефект не установлен.

Досбор 1/1 выполнен, независимая оценка ожидается: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/regather-live.log` (exit 0), `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/regather-generation-explicit.log` (exit 0); исходный запуск scratch harness exit 134 сохранён. N=1, r=1, n=1/3 без изменений.

Итоговый CHECK: accepted (4/4), CHECK → ACT; {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d.md", "sha256": "1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d"}

#### ACT record

ACT завершён: `accepted` (4/4 по закреплённому итоговому CHECK). Ручная миграция SQL Server с явным заполнением, без постоянного DEFAULT, с сохранёнными данными/FK и продолжением истории; руководства EN/RU согласованы. Принятый результат ограничен сценарием шага 26; I-07/I-08 и кампания не закрыты. Локальный коммит `19e453280dd8c534d76d707a51c10dd19a5fac6d`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/act-commit.log` (exit 0, 2 файла). Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-326a743116b08eb1242c2eb58ed6059e375e72e60844d92a26384c0d847693ed.md","sha256":"326a743116b08eb1242c2eb58ed6059e375e72e60844d92a26384c0d847693ed"}

Операционные эскалации транспорта Soft Factory (вне вердикта PDCA):
- `ed81f9f14821a19db30c8fc6` — `blocked`: шаг 9, при доставке потерян `attempts/n1/regather/`; использовать исходный путь, не повторять досбор.
- `f99515332c963f5ac8cc087d` — `pending`: шаг 9, отсутствовал ожидаемый пакет восстановления; решение Primary не записано.
- `12b3cd523d58553843e50a05` — `blocked`: шаг 13, транспорт отклонил счётчики; формат — гипотеза, отклонённый handoff недоступен (HTTP 404).
- `8f962b49db3f71bc9b2bfc35` — `blocked`: шаг 21, сопоставимая база для change не установлена, повторное измерение baseline отклонено.
- `a12bcd68e7841ec237e8cef9` — `blocked`: шаг 21, транспорт ожидал квитанцию при штатном отрицательном исходе; сопоставимая база не подтверждена.
- `86c10ff452c4337dec95a107` — `blocked`: шаг 22, транспорт отклонил счётчики; суффикс `/3` — гипотеза, отклонённый handoff недоступен (HTTP 404).

#### Revision history

`none`

#### Defect history

`none` для шага 26; общая история сохранена в §Campaign state.

#### Changed files

- `docs/advanced/model-migrations.md` и `docs/ru/advanced/model-migrations.md` — ручная миграция SQL Server; закоммичены в ACT.
- `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — открыта запись PLAN шага 26.
- `.pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59.md` — закреплён исходный PLAN.

#### Git state

- status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed).
- baseline: `1670849760833086e2e0f16a050254fc696b6e28` (принятый шаг 25); локальный коммит `19e453280dd8c534d76d707a51c10dd19a5fac6d` включает только два руководства, статус не индексирован.

#### Progress log

§Progress log — Step 26 / N=1.

### Step 27

#### Current state

- task: `sf-run_00mx5zpqoi_25422be06820-step-27` · form: `incremental` · specialized skill: `pdca-dotnet` + `nextorm-pdca`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `change`, I-07 / I-08, один нешардированный сценарий ClickHouse · status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md`
- goal: ручное добавление обязательной колонки с явным заполнением и продолжением истории — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `ses_aut_softfactory_run_00mx5zpqoi_25422be06820` / `msg_23c8290620017kbC9gaxgkV5Oj` · context refs: §Preparation record, §Baseline record, §Checkpoint, §Step 26
- criteria: `I07-CH-REQUIRED-FILL-01`, `I07-CH-REQUIRED-FILL-02`, `I07-CH-REQUIRED-FILL-03`, `I07-CH-REQUIRED-FILL-BASE` — точный текст в §PLAN record r1

#### Original task

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` → §Original task; исходные критерии по §Preparation record и закреплённому PLAN r1.

#### PLAN record

##### r1

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md","sha256":"8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e"}

#### Approval record

`not applicable: autonomous mode`

#### DO result

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-5bc49bc32f0d2ba3e458c4fe90d9dfd2decc5a7b1a585d2c8d82c42ed0cd6011.md","sha256":"5bc49bc32f0d2ba3e458c4fe90d9dfd2decc5a7b1a585d2c8d82c42ed0cd6011"}

Кандидат заморожен: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/candidate.sha256`. Backward-compatible: исходные тесты и публичный контракт не менялись; сверка с `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/pre-work.log`. Доказательства live и продолжения истории ждут CHECK.

#### CHECK record

{"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-877c38afb12da310471d4cb21eb5686732a8bafc3c95e42e35f0ac64a17d150b.md","sha256":"877c38afb12da310471d4cb21eb5686732a8bafc3c95e42e35f0ac64a17d150b"}

`not accepted`: I07-CH-REQUIRED-FILL-01 и I07-CH-REQUIRED-FILL-02 — `unverified`; -03 и -BASE — `met`. CHECK запросил один совмещённый досбор по -01/-02, 0/1 выполнено, без внешнего наблюдателя. Кандидат и N=1, r=1, n=1/3 неизменны. Продуктовый дефект не установлен.

Досбор (step 27): 1/1 использован; автономная генерация exit 0, no-op v5 и единственная аддитивная команда v6, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-offline.log`. Live не начат: не найдено разрешённое подключение, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-live-diagnostic.log`. Кандидат и защищённые файлы сверены: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-identity.log`, `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-final-identity.log`. Оценка CHECK ожидается.

Повторный CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-6157e6a1daaeedb39eb14b0c3758589c163c68644f36c7e7145024fd4924be61.md","sha256":"6157e6a1daaeedb39eb14b0c3758589c163c68644f36c7e7145024fd4924be61"}

`not accepted`, CHECK открыт в Recovery. -01 и -02 `unverified` (live не запущен), -03 и -BASE `met`. Диагностика: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-live-diagnostic.log`. Досбор 1/1 исчерпан; дефект не установлен; перехода в DO, PLAN или ACT нет.

Попытка восстановления: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-66d4246b-availability.log` — доступность не изменилась; live-запуск не начат, CHECK остаётся открытым.

Восстановление CHECK: `wslc.exe ps` exit 0, контейнер `df1cfcc6878a` запущен; запрос версии внутри контейнера exit 0, ClickHouse 25.8.33.6. `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-cd5e56af-wslc.log`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-cd5e56af-version.log`. Это подтверждение доступности через wslc.exe, не результат миграций. CHECK открыт; досбор 1/1 и счётчики неизменны.

CHECK после восстановления: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-545d69d65a36d916a3fa82cbf7a9750baa52c358c54d8ec1cb9d5a93997af4ff.md","sha256":"545d69d65a36d916a3fa82cbf7a9750baa52c358c54d8ec1cb9d5a93997af4ff"}

`not accepted`: доступность ClickHouse 25.8.33.6 подтверждена, но -01 и -02 остаются `unverified` без live-прогона; -03 и -BASE `met`. Дефект не установлен, досбор 1/1 использован; перехода в DO, PLAN или ACT нет.

Разрешённый живой прогон на том же кандидате: `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-121163a8-live.log` — goose v4/v5/v6 exit 0, одна исходная строка `37` сохранена с `reorder_level=10`, `Int32` без объявленного DEFAULT; история v1–v6 сохранена, контрольное значение 99 не изменилось. Изолированная БД удалена (exit 0). `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-121163a8-identity.log` — кандидату соответствует. CHECK открыт, досбор 1/1 и счётчики сохранены.

Итоговый независимый CHECK: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc.md","sha256":"c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc"}

`accepted` (4/4); CHECK → ACT, open. N=1, r=1, n=1/3, досбор 1/1 — без изменений.

#### ACT record

Record: completed; outcome: accepted (4/4), по итоговому CHECK. Подтверждена ручная миграция ClickHouse с заполнением 10, без постоянного DEFAULT и с продолжением истории. Принят только сценарий шага 27; I-07, I-08 и кампания не закрыты. Локальный коммит `d6772f44d1245392bdef59b8d4b6ab6970efc7cf`; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/act-commit.log` (exit 0, два руководства). Следующий шаг не открыт.

#### Lessons learned

Независимая ретроспектива завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-266347fbcc3a6d3e1345f519f8ac0896a2e217c6fea109b864de4373128b3618.md","sha256":"266347fbcc3a6d3e1345f519f8ac0896a2e217c6fea109b864de4373128b3618"}

Soft Factory, операционные исходы (не меняют PDCA): `ed81f9f14821a19db30c8fc6` — blocked; `f99515332c963f5ac8cc087d` — pending; `12b3cd523d58553843e50a05` — blocked; `8f962b49db3f71bc9b2bfc35` — blocked; `a12bcd68e7841ec237e8cef9` — blocked; `86c10ff452c4337dec95a107` — blocked. Контекст и пределы по закреплённому отчёту.

#### Revision history

`none`

#### Defect history

`none` — история кампании сохранена.

#### Changed files

`.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — запись PLAN и checkpoint; `.pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md` — закреплённый отчёт. Изменены `docs/advanced/model-migrations.md` и `docs/ru/advanced/model-migrations.md`; код и тесты не менялись.

#### Git state

status path: `.pdca/status/sf-run_00mx5zpqoi_25422be06820.md` — modified this cycle · untracked (durable on disk, not committed). Git baseline: `19e453280dd8c534d76d707a51c10dd19a5fac6d`. Статус не индексирован. Локальный коммит `d6772f44d1245392bdef59b8d4b6ab6970efc7cf` содержит только два руководства; без push и merge.

#### Progress log

См. общий `## Progress log`: Step 27 / N=1.

## Campaign outcome

Исход граничного PLAN: `blocked`; ACT завершён после записи независимой ретроспективы. Источник: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820/rv1/report-94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f.md","sha256":"94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f"}.

На принятой основе шага 27 `d6772f44d1245392bdef59b8d4b6ab6970efc7cf` отсутствует сопоставимое наблюдение бакетного маппинга одной модели PostgreSQL с `[ShardKey]` при смене фактического владельца: нужны вариант, схема, таблица, колонки и ключи для обеих карт. Исполняемая проба на этой границе недоступна по исходному PLAN; новый шаг и DO не открывались. Наблюдение служит входом выбора следующего среза, а не доказательством I-09/P-03. Они не приняты по этому решению; обязательства кампании сохранены. Whole-goal CHECK не запускался; достижение или недостижимость #423 не установлены.

Принятый шаг 27 и предшествующие записи сохранены. N=1, r=1, n=1/3; досбор шага 27 1/1. Условие дальнейшего рассмотрения: получить указанное наблюдение по разрешённому каналу без замены базовой линии.

## Lessons learned

Независимая ретроспектива кампании завершена: {"path":".pdca/sf-run_00mx5zpqoi_25422be06820/rv1/report-8a92009dfaee8a38b46ac89db6b895102f92cc359ccdcac6432653392f59c07b.md","sha256":"8a92009dfaee8a38b46ac89db6b895102f92cc359ccdcac6432653392f59c07b"}

Операционные исходы Soft Factory (не меняют исход PDCA):

- `ed81f9f14821a19db30c8fc6` — `blocked`: неполный путь пакета.
- `f99515332c963f5ac8cc087d` — `pending`: пакет восстановления не найден; решения Primary нет.
- `12b3cd523d58553843e50a05` — `blocked`: заявленное расхождение счётчиков шага 13; причина разбора не доказана.
- `8f962b49db3f71bc9b2bfc35` — `blocked`: нет сопоставимой базы SQLite; переоткрытие baseline отклонено.
- `a12bcd68e7841ec237e8cef9` — `blocked`: требование квитанции противоречило назначению.
- `86c10ff452c4337dec95a107` — `blocked`: заявленное расхождение счётчиков шага 22; причина разбора не доказана.
- `ee561453d0c4b4f22af603d5` — `blocked`: неподдерживаемый needs-probe; проба не запускалась.

## Progress log

2026-12-02T11:00:11Z | PLAN | N=1 | Step=1 | revision 1 | attempt 1 | PLAN закреплён, DO не открыт | §Step 1 / PLAN record r1
2026-12-02T11:07:58Z | DO | N=1 | Step=1 | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/pre-work-baseline.log
2026-12-02T11:07:58Z | DO | N=1 | Step=1 | revision 1 | attempt 1 | Кандидат заморожен, CHECK ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/packet.json
2026-12-02T11:10:18Z | CHECK | N=1 | Step=1 | revision 1 | attempt 1 | not accepted; one evidence re-gather requested | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-83fd88c6af28e3f57d661d4d7b44463c451580b78330b22b8b13f349bb3a732e.md","sha256":"83fd88c6af28e3f57d661d4d7b44463c451580b78330b22b8b13f349bb3a732e"}
2026-12-02T11:13:14Z | CHECK | N=1 | Step=1 | revision 1 | attempt 1 | Досбор записан; ожидается повторный CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/regather/result-ref.json
2026-12-02T11:14:58Z | CHECK | N=1 | Step=1 | revision 1 | attempt 1 | not accepted; resource-blocked in Recovery | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-c86e826d356b6bdbda016392bec9d2ba47c30686910a7ece0a3e7ceee64d560a.md","sha256":"c86e826d356b6bdbda016392bec9d2ba47c30686910a7ece0a3e7ceee64d560a"}
2026-12-02T11:33:53Z | CHECK | N=1 | Step=1 | revision 1 | attempt 1 | Recovery: wslc unavailable; CHECK pending | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/recovery-c7161ed8/availability.log
2026-12-02T11:40:15Z | CHECK | N=1 | Step=1 | revision 1 | attempt 1 | Recovery: live evidence delivered; CHECK pending | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/recovery-5cd33a94/packet.json
2026-12-02T11:42:20Z | ACT | N=1 | Step=1 | revision 1 | attempt 1 | CHECK accepted S16; ACT open | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/report-d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa.md", "sha256": "d8ddba71ebcb64c3ad5fd639d66e5dbc85444b8873559b5ba2a57eaf6c3f18fa"}
2026-12-02T11:43:36Z | ACT | N=1 | Step=1 | revision 1 | attempt 1 | ACT closed; accepted S16; local commit 7b868a0afea780799317b76b0d33250d2c8e5f16 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-1/rv1/attempts/n1/act-commit.log
2026-12-02T11:50:00Z | PLAN | N=1 | Step=2 | revision 1 | attempt 1 | PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-df462e23f1033cf446e53d23c371ec54bc3bb64fe92c86082baddc0dc9b3e9b2.md","sha256":"df462e23f1033cf446e53d23c371ec54bc3bb64fe92c86082baddc0dc9b3e9b2"}
2026-12-02T11:57:04Z | DO | N=1 | Step=2 | revision 1 | attempt 1 | DO started (recorded after execution) | .pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/pre-work-baseline.log
2026-12-02T11:57:04Z | DO | N=1 | Step=2 | revision 1 | attempt 1 | Кандидат заморожен, CHECK ожидается | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-ecb98b2769f96ce1525af3ef6f0b79206cf7911a08ecd8cfb7e9d5c5a0added5.md", "sha256": "ecb98b2769f96ce1525af3ef6f0b79206cf7911a08ecd8cfb7e9d5c5a0added5"}
2026-12-02T11:59:53Z | CHECK | N=1 | Step=2 | revision 1 | attempt 1 | not accepted; one evidence re-gather requested, same candidate | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-654d94f08aa1d740d474a592c61794d621a4c692b1fcd1f426f77031a0417fe1.md","sha256":"654d94f08aa1d740d474a592c61794d621a4c692b1fcd1f426f77031a0417fe1"}
2026-12-02T12:05:24Z | CHECK | N=1 | Step=2 | revision 1 | attempt 1 | Досбор записан; live заблокирован, повторный CHECK ожидается | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-fda0bb2392d7691df6d6cccd0f54088adfe6f9f929e3e3e36ac5a9944ea6ed80.md", "sha256": "fda0bb2392d7691df6d6cccd0f54088adfe6f9f929e3e3e36ac5a9944ea6ed80"}
2026-12-02T12:07:45Z | CHECK | N=1 | Step=2 | revision 1 | attempt 1 | not accepted; resource-blocked in Recovery | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-2f1cfe40d3dcddb452bb355b63d2bc9ddd3b63edb98374b543b5343e22cc8a31.md","sha256":"2f1cfe40d3dcddb452bb355b63d2bc9ddd3b63edb98374b543b5343e22cc8a31"}
2026-12-02T12:16:17Z | CHECK | N=1 | Step=2 | revision 1 | attempt 1 | Recovery: live evidence delivered; independent verdict pending | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/check-a8b5ce7b45a13bc94ce233c713b3cb87bf6997c0f0c06b22e6219ad3e812f450.md", "sha256": "a8b5ce7b45a13bc94ce233c713b3cb87bf6997c0f0c06b22e6219ad3e812f450"}
2026-12-02T12:20:25Z | ACT | N=1 | Step=2 | revision 1 | attempt 1 | CHECK accepted Step 2; ACT open | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/report-1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3.md","sha256":"1955fdd6f1afc2ac1c7d1cc36222fd040d2c3265f787fbf2ff863ca9862c04a3"}
2026-12-02T12:21:49Z | ACT | N=1 | Step=2 | revision 1 | attempt 1 | ACT closed; Step 2 accepted; Локальный коммит `be0a6d59061cdbe19ec1d63c5c9c7617187bd564`, 9 путей, exit 0. | .pdca/sf-run_00mx5zpqoi_25422be06820-step-2/rv1/attempts/n1/act-commit.log
2026-12-02T12:25:39Z | PLAN | N=1 | Step=3 | revision 1 | attempt 1 | PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-0df303e4d31a55d5bcc59d5d33a374e3f578df50f4ead302c0b14901b973317c.md","sha256":"0df303e4d31a55d5bcc59d5d33a374e3f578df50f4ead302c0b14901b973317c"}
2026-12-02T12:30:25Z | DO | N=1 | Step=3 | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/pre-work-baseline.log
2026-12-02T12:32:57Z | DO | N=1 | Step=3 | revision 1 | attempt 1 | Кандидат заморожен; пакет готов; CHECK не запущен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-408ba1ce7db08d35f49011e9f0de7b76e36de6e2e184cfffb3a4d1d897cfcf79.md","sha256":"408ba1ce7db08d35f49011e9f0de7b76e36de6e2e184cfffb3a4d1d897cfcf79"}
2026-12-02T12:35:46Z | CHECK | N=1 | Step=3 | revision 1 | attempt 1 | not accepted; one evidence re-gather requested, same candidate | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-c2f36fc7dba7862f12f4b63aaa4ada2bc58c1e18b8b46cb37a01486a3e38defc.md","sha256":"c2f36fc7dba7862f12f4b63aaa4ada2bc58c1e18b8b46cb37a01486a3e38defc"}
2026-12-02T12:40:39Z | CHECK | N=1 | Step=3 | revision 1 | attempt 1 | Досбор записан; live не запущен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-3c58114e81ee13c909d3e11b65fbc66a8b88cde5deaaa612877a58fc7ba8d3f3.md","sha256":"3c58114e81ee13c909d3e11b65fbc66a8b88cde5deaaa612877a58fc7ba8d3f3"}
2026-12-02T12:42:33Z | CHECK | N=1 | Step=3 | revision 1 | attempt 1 | not accepted; resource-blocked in Recovery | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-1ad01f15143b281914b1830a8d2ddfd4e970fd1b2004aecedd9bfd01e450210b.md","sha256":"1ad01f15143b281914b1830a8d2ddfd4e970fd1b2004aecedd9bfd01e450210b"}
2026-12-02T13:02:45Z | CHECK | N=1 | Step=3 | revision 1 | attempt 1 | Recovery: live evidence recorded; CHECK pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/check-e3f07177c9533579ebc1efca9175ed31d4a57f4a2f8c4fb989cd3d50347b9503.md","sha256":"e3f07177c9533579ebc1efca9175ed31d4a57f4a2f8c4fb989cd3d50347b9503"}
2026-12-02T13:05:40Z | ACT | N=1 | Step=3 | revision 1 | attempt 1 | CHECK accepted Step 3; ACT open | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/report-9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8.md","sha256":"9b71063c70235c4ce2f77a535255e9d1c24aa5bc3336793fac91e5afe9fd3ea8"}
2026-12-02T13:07:21Z | ACT | N=1 | Step=3 | revision 1 | attempt 1 | ACT closed; Step 3 accepted; Локальный коммит `c6f79338fe136d94f5ff3486215f935141b8e4ef`, 10 путей, exit 0. | .pdca/sf-run_00mx5zpqoi_25422be06820-step-3/rv1/attempts/n1/act-commit.log
2026-12-02T13:14:08Z | PLAN | N=1 | Step=4 | revision 1 | attempt 1 | PLAN закреплён, DO не открыт | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-e19f3507b1d563b2d1973b9549c338cc550c0e22b9518b513c057a73bd5e3c2a.md
2026-12-02T13:15:21Z | DO | N=1 | Step=4 | revision 1 | attempt 1 | DO started | §Step 4 / DO result
2026-12-02T13:18:16Z | DO | N=1 | Step=4 | revision 1 | attempt 1 | Кандидат заморожен; пакет CHECK готов, live MariaDB не подтверждён | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/packet.json
2026-12-02T13:21:13Z | CHECK | N=1 | Step=4 | revision 1 | attempt 1 | not accepted; назначен первый досбор доказательств | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-1d6915a9008c6f263d08320fff40faf5e6fb3bcc1bea75d63de888dc1d641c35.md
2026-12-02T13:24:32Z | CHECK | N=1 | Step=4 | revision 1 | attempt 1 | Досбор записан; тот же кандидат | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/packet-regather.json
2026-12-02T13:26:26Z | DO | N=1 | Step=4 | revision 1 | attempt 2 | CHECK → DO: MDB-SCAFFOLD-LINK-SECTION; pending | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-73f8b0567c683a0848e4e07ff39bdeaca80d2de11eea37a29191d9d7881ea5af.md
2026-12-02T13:27:05Z | DO | N=1 | Step=4 | revision 1 | attempt 2 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/pre-work.log
2026-12-02T13:27:57Z | DO | N=1 | Step=4 | revision 1 | attempt 2 | Документация исправлена; пакет CHECK готов | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/packet.json
2026-12-02T13:30:01Z | CHECK | N=1 | Step=4 | revision 1 | attempt 2 | Recovery: live MariaDB blocked; documentation fix verified | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-c3c1ced20b884f19b7803b7d0608364f7cc1f5fc84d64cfc114d459019794403.md
2026-12-02T13:31:56Z | CHECK | N=1 | Step=4 | revision 1 | attempt 2 | Recovery: контейнер MariaDB виден; live-предпосылки подтверждены не полностью | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-7e76c835/availability.log
2026-12-02T13:33:56Z | CHECK | N=1 | Step=4 | revision 1 | attempt 2 | Recovery: MariaDB и goose доступны; live-миграции не выполнялись | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-bd66197b/availability.log
2026-12-02T13:35:46Z | CHECK | N=1 | Step=4 | revision 1 | attempt 2 | Recovery: доступность подтверждена; live-результаты отсутствуют | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-2c8c676229eaed5284d06ad706557ecaa51da9c65eceb3971997a716c0f8bee7.md
2026-12-02T14:04:26Z | CHECK | N=1 | Step=4 | revision 1 | attempt 2 | Recovery: живые доказательства переданы; вердикт ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/recovery-1f08e561/live.log
2026-12-02T14:06:50Z | ACT | N=1 | Step=4 | revision 1 | attempt 2 | CHECK → ACT, accepted (только шаг 4); ретроспектива ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/report-8000d974cc42d05ad0199f272778ad3bdcef40dfaa243be08cb84471d2a7194c.md
2026-12-02T14:08:13Z | ACT | N=1 | Step=4 | revision 1 | attempt 2 | ACT завершён; принят только шаг 4 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-4/rv1/attempts/n2/act-commit.log
2026-12-02T14:14:42Z | PLAN | N=1 | Step=5 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 4; DO не открыт | §Step 5 / PLAN record r1
2026-12-02T14:16:03Z | DO | N=1 | Step=5 | revision 1 | attempt 1 | DO started | §Step 5 / DO result
2026-12-02T14:20:23Z | DO | N=1 | Step=5 | revision 1 | attempt 1 | Кандидат заморожен, CHECK ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-22b28e21a5d92d1e285a0f951f960a0e8d600a58db8cec1fc906e75c4024bf7b.md
2026-12-02T14:22:35Z | CHECK | N=1 | Step=5 | revision 1 | attempt 1 | not accepted; запрошен досбор, продуктовая попытка не открыта | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-14e4d66fcfc392b5729d268b6dd8cc10246bbc69365b3ad5020e4dd5b3bcc86f.md
2026-12-02T14:24:46Z | CHECK | N=1 | Step=5 | revision 1 | attempt 1 | Досбор записан, повторный CHECK ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-2fcbe8d35882b4fd44f89f3ee56f79fd7b5cf8356845dd7ab009002d2a304fd9.md
2026-12-02T14:26:34Z | CHECK | N=1 | Step=5 | revision 1 | attempt 1 | not accepted: SQLITE-PUBLIC-API-RS0016 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-7ca2b7332e43362cc835bce52efdc097055f6ead6a555c3dccc14c5b7094f033.md
2026-12-02T14:26:34Z | DO | N=1 | Step=5 | revision 1 | attempt 2 | CHECK → DO открыт; исполнение ожидает dispatch | §Step 5 / Defect history
2026-12-02T14:27:03Z | DO | N=1 | Step=5 | revision 1 | attempt 2 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/pre-fix.log
2026-12-02T14:27:28Z | DO | N=1 | Step=5 | revision 1 | attempt 2 | SQLITE-PUBLIC-API-RS0016: fix 1; кандидат заморожен, CHECK ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-85052b1b06dc4f93eb03d0d60e5f4d96962adddcf37a6b5dd3307906f2570a37.md
2026-12-02T14:29:04Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | not accepted; CHECK открыт в Recovery, ресурсный блокер | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-c63b72f5c0863f857fab0014aa1dbbee4904949e535f791d4dd34bd97e5ec312.md
2026-12-02T14:48:32Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | Recovery: сборка и SQLite тесты выполнены | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-a83868df5727ac391544665cf0d08319ec4a4be7ec719672b4d31d101ae351e5.md
2026-12-02T14:50:26Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | not accepted; RS0016 опровергнут на n2, CHECK открыт в Recovery | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-17638099350a2c76c6adcf34faea786d69abb94f5dbe938317c38ed69ffe8fd2.md
2026-12-02T14:56:46Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | Recovery: goose, opt-out и native xUnit evidence | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-467919de57359d684a8a5047c6c4cad0cbd49ff96a1ef7742738445e569917c5.md
2026-12-02T14:58:56Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | not accepted; открыт только I04-SQLITE-03 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-0a68f07a75bfb271788994c7f4cb98944cc4f52597d451b68f5bfde59bdb83a8.md
2026-12-02T15:07:09Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | Recovery: привязка существующих результатов I04-SQLITE-03 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-84a5a3c8c4b2330d51c81d469f2d210acd455de7332ad8253a4cc8a689a9179d.md
2026-12-02T15:08:59Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | not accepted; не подтверждена сохранность истории снимков | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-e337aa578f88f7fc5312731eafdc412d772d64510434fb89b8a24578e78f4919.md
2026-12-02T15:18:31Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | Recovery: сравнение истории при двух отказах | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/check-b317261c8f09e73af2a7a47d43d881fbe9651e0279e35c17f526d3ce2b0d5617.md
2026-12-02T15:20:35Z | CHECK | N=1 | Step=5 | revision 1 | attempt 2 | accepted | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-fa4291adbb341a980f4cf24b2b652bf134d3b2a9c6b12d6f60d3919efd760683.md
2026-12-02T15:20:35Z | ACT | N=1 | Step=5 | revision 1 | attempt 2 | ACT открыт; ретроспектива ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/report-fa4291adbb341a980f4cf24b2b652bf134d3b2a9c6b12d6f60d3919efd760683.md
2026-12-02T15:21:56Z | ACT | N=1 | Step=5 | revision 1 | attempt 2 | ACT completed; accepted increment committed | .pdca/sf-run_00mx5zpqoi_25422be06820-step-5/rv1/attempts/n2/act-commit.log
2026-12-02T15:25:37Z | PLAN | N=1 | Step=6 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 5; DO не открыт | §Step 6 / PLAN record r1
2026-12-02T15:29:04Z | DO | N=1 | Step=6 | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/pre-work.json
2026-12-02T15:34:49Z | DO | N=1 | Step=6 | revision 1 | attempt 1 | Кандидат заморожен и подготовлен для CHECK; live proof pending | §Step 6 / DO result
2026-12-02T15:36:51Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | not accepted; разрешён один досбор на том же кандидате | §Step 6 / CHECK record
2026-12-02T15:39:09Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | Досбор на том же кандидате завершён; live ресурс не подтверждён, ожидается recheck | §Step 6 / CHECK record
2026-12-02T15:40:40Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | not accepted; Recovery, I04-CH-03 resource-blocked | §Step 6 / CHECK record
2026-12-02T15:45:23Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | Recovery: wslc недостижим; live-проверка не начата | .pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/wslc-recovery.log
2026-12-02T15:51:19Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | Recovery: контейнер ClickHouse виден через wslc.exe; live не запускался | .pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/wslc-ps.log
2026-12-02T15:52:25Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | not accepted; Recovery: контейнер виден, live-результат отсутствует | §Step 6 / CHECK record
2026-12-02T15:55:29Z | CHECK | N=1 | Step=6 | revision 1 | attempt 1 | Recovery: live evidence готово для того же CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/live-wslc/live-final.log
2026-12-02T15:57:18Z | ACT | N=1 | Step=6 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | §Step 6 / CHECK record
2026-12-02T15:58:31Z | ACT | N=1 | Step=6 | revision 1 | attempt 1 | ACT closed, accepted; Git exit 0 | §Step 6 / ACT record; .pdca/sf-run_00mx5zpqoi_25422be06820-step-6/rv1/attempts/n1/act-commit.log
2026-12-02T16:05:51Z | PLAN | N=1 | Step=7 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 6; DO не открыт | §Step 7 / PLAN record r1
2026-12-02T16:10:41Z | DO | N=1 | Step=7 | revision 1 | attempt 1 | DO started; принятая база подтверждена, снимок до правок | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/pre-work.log
2026-12-02T16:10:41Z | CHECK | N=1 | Step=7 | revision 1 | attempt 1 | Кандидат готов; независимый CHECK pending, live proof отсутствует | §Step 7 / DO result
2026-12-02T16:12:46Z | CHECK | N=1 | Step=7 | revision 1 | attempt 1 | not accepted; разрешён один объединённый досбор на том же кандидате | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-a50b3ad36014d1394ccdd0ad6d2ae826354b61b222ef30eb50f38cc9b1f37799.md
2026-12-02T16:16:18Z | CHECK | N=1 | Step=7 | revision 1 | attempt 1 | Досбор завершён; ожидается независимый recheck | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/regather-observations.md
2026-12-02T16:18:00Z | CHECK | N=1 | Step=7 | revision 1 | attempt 1 | not accepted; 4/5 met; Recovery, I08-PG-TYPE-BASE unverified; досбор исчерпан | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-10fd819beed37184a5cc3903844a931daf92e8883fae560b407e506337038804.md
2026-12-02T16:31:45Z | CHECK | N=1 | Step=7 | revision 1 | attempt 1 | Recovery: подтверждена доступность существующего доказательства | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/caller-verification.log
2026-12-02T16:33:04Z | ACT | N=1 | Step=7 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/report-a475692d02862513370c8c5489643e51bf59f28cb22fc4ee35662b2443a4531d.md
2026-12-02T16:34:19Z | ACT | N=1 | Step=7 | revision 1 | attempt 1 | ACT завершён; шаг 7 accepted; Git exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-7/rv1/act-commit.log
2026-12-02T17:03:13Z | PLAN | N=1 | Step=8 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 7; DO не открыт | §Step 8 / PLAN record r1
2026-12-02T17:08:23Z | DO | N=1 | Step=8 | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/pre-work.log
2026-12-02T17:09:41Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | Кандидат заморожен; независимый CHECK pending, сборка и live proof ожидаются | §Step 8 / DO result
2026-12-02T17:11:21Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | not accepted; запрошен один объединённый досбор на том же кандидате | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-6725120f27bdabcba0b7a71453495ef4dd26505389e1fa5639de65b5bc39d6a3.md
2026-12-02T17:12:05Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | Досбор записан; EN/RU проверены, исполняемые проверки не запущены | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/regather/packet.json
2026-12-02T17:13:17Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | not accepted; ресурсный блокер, CHECK открыт, досбор исчерпан | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-2e525c67f211d633e568b2644f7724d941625590dce59ed4d01268ece96fc814.md
2026-12-02T17:20:19Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | Recovery: память восстановлена, доказательства готовы для того же CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/recovery-e78b731/packet.json
2026-12-02T17:21:50Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | not accepted; 4/5 met; baseline red отсутствует, CHECK открыт | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-fd5e42e4743afdf5e78920a871cacd134a43bc2e6f4eb0803055f5781e760d57.md
2026-12-02T18:00:51Z | CHECK | N=1 | Step=8 | revision 1 | attempt 1 | Recovery: baseline red записан для того же CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/attempts/n1/recovery-4a85e4/packet.json
2026-12-02T18:02:23Z | ACT | N=1 | Step=8 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/report-478c3014dea279af423636c014c5a62d1ef751c9394dd6a90e44be83c69d443d.md
2026-12-02T18:03:42Z | ACT | N=1 | Step=8 | revision 1 | attempt 1 | ACT завершён; шаг 8 accepted; Git exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-8/rv1/act-commit.log
2026-12-02T18:07:59Z | PLAN | N=1 | Step=9 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 8; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2.md","sha256":"3f284a193226dd092231d3752b6a886735501138b2a60c87eb7f45382a8b93e2"}
2026-12-02T18:11:52Z | DO | N=1 | Step=9 | revision 1 | attempt 1 | DO started; якорь MySqlMigrationDiff.cs:52–62 подтверждён | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/pre-work-baseline.json
2026-12-02T18:18:31Z | DO | N=1 | Step=9 | revision 1 | attempt 1 | Исходный узкий тест: ожидаемый отказ, exit 1, 1/1 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/red.log
2026-12-02T18:18:31Z | DO | N=1 | Step=9 | revision 1 | attempt 1 | Кандидат собран: exit 0, 0 warnings/errors; MySQL 1213/1213, MariaDB 4/4 и целевой 1/1, exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-10f97b413ed6313f12da4350ff7537e067b58e7aa6618fd8491d7848c7fa4492.md
2026-12-02T18:18:31Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | Кандидат заморожен, CHECK pending; live MySQL/goose proof не получен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/check-eaaa768c75486d5108e73a6465c3ea7c2709deb9fb8543a2b2823c63b291f1d0.md
2026-12-02T18:20:41Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | not accepted; 5 unverified; дефект не установлен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-93e05eec5a33a44e297166a49902595e4f2596e40c553a2a4831c61a2a932e33.md
2026-12-02T18:20:41Z | DO | N=1 | Step=9 | revision 1 | attempt 1 | CHECK → DO: выделен один досбор на замороженном кандидате; новая попытка не открыта | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-93e05eec5a33a44e297166a49902595e4f2596e40c553a2a4831c61a2a932e33.md
2026-12-02T18:24:27Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | Досбор 1/1 передан; кандидат прежний, live MySQL не запускался | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/regather/packet.json
2026-12-03T04:52:39Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | not accepted; CHECK открыт, 3 met / 2 unverified, досбор исчерпан | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-95fbf10adb89a188c4550d15e32759a2a35325d6be0d94f77039cc0cd581bc91.md
2026-12-03T04:53:43Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | Recovery: разрешение получено, но тестовое подключение не настроено; CHECK остаётся открыт | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-4df1a6d0/availability.log
2026-12-03T04:54:16Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | Recovery: независимое наблюдение EN/RU закреплено; live MySQL не запускался | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-4df1a6d0/packet.json
2026-12-03T05:14:03Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | not accepted; 4 met / 1 unverified; CHECK открыт, блокер MySQL | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-415010dfa4d8fe134a01378f9517ff8d5e8e3f25aa69d53726b3b735ed6d5017.md
2026-12-03T05:32:11Z | CHECK | N=1 | Step=9 | revision 1 | attempt 1 | Recovery: live MySQL evidence на том же кандидате; exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/attempts/n1/recovery-a56d94b9/packet.json
2026-12-03T05:33:42Z | ACT | N=1 | Step=9 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/report-8182019237e34472f9429e19cf0650f1d83a74eac06edac683301d58d9d9b601.md
2026-12-03T05:35:10Z | ACT | N=1 | Step=9 | revision 1 | attempt 1 | ACT завершён; шаг 9 accepted; Git exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-9/rv1/act-commit.log
2026-12-03T05:38:29Z | PLAN | N=1 | Step=10 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 9; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163.md","sha256":"ba58d48e6849b0cecd70ef58626609f665e272a4f9361816710aaec534ab3163"}
2026-12-03T05:42:07Z | DO | N=1 | Step=10 | revision 1 | attempt 1 | DO started; принятая база и якоря подтверждены | .pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/pre-work-baseline.json
2026-12-03T05:45:31Z | DO | N=1 | Step=10 | revision 1 | attempt 1 | Кандидат заморожен; red exit 1, MariaDB 1037/1037, MySQL 1213/1213, exit 0 | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-e62ad9f4780514c24262e0e58c800329c9ed923a5ee505ea71b3ac640c43a413.md", "sha256": "e62ad9f4780514c24262e0e58c800329c9ed923a5ee505ea71b3ac640c43a413"}
2026-12-03T05:45:31Z | CHECK | N=1 | Step=10 | revision 1 | attempt 1 | Пакет готов; CHECK pending; live MariaDB не запускался | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/check-17b04bd751cb15127383480741812c58bf2db12c8080dc97f7b17602a19de7b5.md", "sha256": "17b04bd751cb15127383480741812c58bf2db12c8080dc97f7b17602a19de7b5"}
2026-12-03T05:47:34Z | CHECK | N=1 | Step=10 | revision 1 | attempt 1 | not accepted; 3 met / 2 unverified; один досбор, без новой попытки | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-a8a32545499b571a284d19a78101f263fdfb03720218a526adaf32b263f6baac.md", "sha256": "a8a32545499b571a284d19a78101f263fdfb03720218a526adaf32b263f6baac"}
2026-12-03T05:50:57Z | CHECK | N=1 | Step=10 | revision 1 | attempt 1 | Досбор 1/1; наблюдение закреплено; live MariaDB не запущен | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/regather/check-5e6177a133595056f844a4b54b3b03b2d98721912d23839c0431fd8a12362057.md", "sha256": "5e6177a133595056f844a4b54b3b03b2d98721912d23839c0431fd8a12362057"}
2026-12-03T05:52:14Z | CHECK | N=1 | Step=10 | revision 1 | attempt 1 | not accepted; 4 met / 1 unverified; ресурсный блокер, CHECK остаётся открыт в Recovery | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-22c694316dd870253d43cc8344447b2b1257facdbb45904ae49eaaeba800d814.md","sha256":"22c694316dd870253d43cc8344447b2b1257facdbb45904ae49eaaeba800d814"}
2026-12-03T05:55:27Z | CHECK | N=1 | Step=10 | revision 1 | attempt 1 | Recovery: live MariaDB/goose exit 0 на том же кандидате; CHECK ожидается | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/attempts/n1/recovery-893ec54b/check-c8bb86f1e8dd0f77c68ce6b050e0843afe5aea7a526024e58adb1f6b4f7de0cb.md", "sha256": "c8bb86f1e8dd0f77c68ce6b050e0843afe5aea7a526024e58adb1f6b4f7de0cb"}
2026-12-03T05:56:56Z | ACT | N=1 | Step=10 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/report-b19e6e88d3cdf06528ca7ff5bff57cd408ed6f9167b516ef5487e669e163503c.md", "sha256": "b19e6e88d3cdf06528ca7ff5bff57cd408ed6f9167b516ef5487e669e163503c"}
2026-12-03T05:58:19Z | ACT | N=1 | Step=10 | revision 1 | attempt 1 | ACT завершён; шаг 10 accepted; Git exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-10/rv1/act-commit.log
2026-12-03T06:01:54Z | PLAN | N=1 | Step=11 | revision 1 | attempt 1 | PLAN закреплён на принятой базе шага 10; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe.md","sha256":"84224f40bf7146d265007b7b926502def5ecd29ac0ba4242e26d456d42b6cdbe"}
2026-12-03T06:07:06Z | DO | N=1 | Step=11 | revision 1 | attempt 1 | DO started; baseline captured | .pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/pre-work-baseline.log
2026-12-03T06:08:34Z | DO | N=1 | Step=11 | revision 1 | attempt 1 | Кандидат заморожен; пакет готов, CHECK не запущен | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-aaa472808fa04e50c8f8d712cf965421ea4de668e716110ec5480bf11f05c649.md", "sha256": "aaa472808fa04e50c8f8d712cf965421ea4de668e716110ec5480bf11f05c649"}
2026-12-03T06:20:16Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | not accepted; 1 met / 4 unverified; запрошен досбор без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-bd0afe26367b8ea02a04314cc3d1ae48926bc77f91a0319faa536018897de750.md","sha256":"bd0afe26367b8ea02a04314cc3d1ae48926bc77f91a0319faa536018897de750"}
2026-12-03T06:25:27Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | Досбор 1/1, тот же кандидат; live не запущен | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-9dacd450a778cac63573dee0ce17553802d5c3efefd8b5aca454a70aa5a2b0a7.md", "sha256": "9dacd450a778cac63573dee0ce17553802d5c3efefd8b5aca454a70aa5a2b0a7"}
2026-12-03T06:26:46Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | not accepted; 4 met / 1 unverified; ресурсный блокер, CHECK открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-b29a393a3369832a7a662258d2909292b4c4d6f6a0d53cc1f101186193f44607.md","sha256":"b29a393a3369832a7a662258d2909292b4c4d6f6a0d53cc1f101186193f44607"}
2026-12-03T06:31:01Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | Recovery: live не запущен, ресурсный блокер сохраняется | .pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/recovery-ef4366a1999851b5cc4d84383741a3925e93c487561953fb495ebef5b42078c6.log
2026-12-03T06:38:11Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | Recovery: wslc.exe ps exit 0; SQL Server listed; pending live proof | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-c4a9fa318833a814208d1896a81d5d7b3bf20078fbf4cf98832078eedf375e58.md", "sha256": "c4a9fa318833a814208d1896a81d5d7b3bf20078fbf4cf98832078eedf375e58"}
2026-12-03T06:39:35Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | 4 met / 1 unverified; CHECK открыт, live proof отсутствует | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-83d1a8e4d0b1a94e00b057b01bd12560cc0d6bf1e98df2db92545f292cc7476c.md","sha256":"83d1a8e4d0b1a94e00b057b01bd12560cc0d6bf1e98df2db92545f292cc7476c"}
2026-12-03T06:46:54Z | CHECK | N=1 | Step=11 | revision 1 | attempt 1 | Recovery: live exit 0; две миграции, каталог и очистка; ожидается независимый CHECK | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/check-1e071cb33e5e41434b4aba5a3aa515661104843d59f57560f80c657405be5e69.md", "sha256": "1e071cb33e5e41434b4aba5a3aa515661104843d59f57560f80c657405be5e69"}
2026-12-03T06:48:24Z | ACT | N=1 | Step=11 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/report-f3a3688437fde488afd35c3df560117ebc75bb29a225d7aa623d40f73f9edf93.md","sha256":"f3a3688437fde488afd35c3df560117ebc75bb29a225d7aa623d40f73f9edf93"}
2026-12-03T06:49:44Z | ACT | N=1 | Step=11 | revision 1 | attempt 1 | ACT завершён; шаг 11 accepted; Git exit 0 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-11/rv1/act-commit.log
2026-12-03T07:00:24Z | PLAN | N=1 | Step=12 | revision 1 | attempt 1 | PLAN закреплён; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1.md","sha256":"4a29e6ccea543bb7b40d919d21b0c0b0a34b3631d12f72c978f5811276d69fb1"}
2026-12-03T07:05:31Z | DO | N=1 | Step=12 | revision 1 | attempt 1 | DO started; accepted basis 084e6899 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/pre-work.json
2026-12-03T07:08:37Z | DO | N=1 | Step=12 | revision 1 | attempt 1 | Кандидат заморожен; handoff к независимому CHECK | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/check-2c3be8b280d69a969e475f661e858331c52de0867004ea8a4a5a5a7e168f6b76.md", "sha256": "2c3be8b280d69a969e475f661e858331c52de0867004ea8a4a5a5a7e168f6b76"}
2026-12-03T07:10:57Z | CHECK | N=1 | Step=12 | revision 1 | attempt 1 | not accepted (3 met, 2 unverified); один раунд досбора I08-CH-TYPE-04 и I08-CH-TYPE-BASE, без изменения кандидата; для 04 требуется независимое наблюдение scout. | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-9308e33bb6aa0db3dcecc11cf6b89ef85b0c0833cb5533c55b74c0449e2272c0.md","sha256":"9308e33bb6aa0db3dcecc11cf6b89ef85b0c0833cb5533c55b74c0449e2272c0"}
2026-12-03T07:13:46Z | CHECK | N=1 | Step=12 | revision 1 | attempt 1 | Досбор 1/1; тот же кандидат передан на повторный CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/check-15bf9b35e865faa2dfee00f063160eac51d2a21298e575796f7240f7a95c4893.md","sha256":"15bf9b35e865faa2dfee00f063160eac51d2a21298e575796f7240f7a95c4893"}
2026-12-03T07:23:10Z | ACT | N=1 | Step=12 | revision 1 | attempt 1 | CHECK accepted (5/5); ACT открыт, ожидается ретроспектива | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/report-4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f.md","sha256":"4dea2aa93d725d5003656463e4da99e11b8943b5cda18aa4addf2e786fdb833f"}
2026-12-03T07:24:35Z | ACT | N=1 | Step=12 | revision 1 | attempt 1 | ACT завершён; шаг 12 accepted; Git exit 0, 4 файла | .pdca/sf-run_00mx5zpqoi_25422be06820-step-12/rv1/act-commit.log
2026-12-03T07:29:35Z | PLAN | N=1 | Step=13 | revision r1 | attempt n1 | PLAN закреплён на принятой базе шага 12; DO не открыт | .pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2f9f1ccb479f4d778a2cf5f74b8757f126e920dc2462b092231e141d35f95b51.md
2026-12-03T08:16:05Z | DO | N=1 | Step=13 | revision r1 | attempt n1 | Кандидат закреплён; независимый CHECK не запускался | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-ebf5913ac9a6e1226e78aed6834ab682702df3d37aec0e494a14444839ddb004.md", "sha256": "ebf5913ac9a6e1226e78aed6834ab682702df3d37aec0e494a14444839ddb004"}
2026-12-03T08:18:40Z | CHECK | N=1 | Step=13 | revision r1 | attempt n1 | not accepted; запрошен досбор без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-2955aee2616e19b77b13ab867af0b3d0e7e4f289cf50db1d23bab0d5bf9465c9.md","sha256":"2955aee2616e19b77b13ab867af0b3d0e7e4f289cf50db1d23bab0d5bf9465c9"}
2026-12-03T08:23:59Z | CHECK | N=1 | Step=13 | revision r1 | attempt n1 | Досбор 1/1, тот же кандидат | .pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/attempts/n1/regather/result.md
2026-12-03T08:25:57Z | CHECK | N=1 | Step=13 | revision r1 | attempt n1 | not accepted (4/5); CHECK открыт на восстановимом блокере | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-8f50436f52b8f34bffa560b00501bf6cb3c412f2fb351fbd1e5272a1d7b936e8.md","sha256":"8f50436f52b8f34bffa560b00501bf6cb3c412f2fb351fbd1e5272a1d7b936e8"}
2026-12-03T08:37:27Z | CHECK | N=1 | Step=13 | revision r1 | attempt n1 | Доступен существующий журнал; тот же CHECK открыт | .pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/recovery-write-scope.log
2026-12-03T08:39:38Z | ACT | N=1 | Step=13 | revision r1 | attempt n1 | CHECK accepted (5/5); ACT open, retrospective pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242.md","sha256":"ce750da0379e1c913460057a285cc9132f8b9cb9cac32d8aceb38d884ca24242"}
2026-12-03T08:41:17Z | ACT | N=1 | Step=13 | revision r1 | attempt n1 | ACT completed, accepted (5/5), local commit e9251f26711963508721d330b2299d38a4886198 | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-13/rv1/report-5530a4f4a91b7be84b9506a175ae6294aed60227141efdb4b42bf31969b381d9.md","sha256":"5530a4f4a91b7be84b9506a175ae6294aed60227141efdb4b42bf31969b381d9"}
2026-12-03T08:46:03Z | PLAN | revision 1 | attempt 1 | #423 · Step 14 · N=1 — PLAN закреплён; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b.md","sha256":"25841bd5e160e54b3257fa267c5bab5f34118adba4410d64e376f3e7176a0c0b"}
2026-12-03T08:49:42Z | DO | revision 1 | attempt 1 | #423 · Step 14 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/pre-work.log
2026-12-03T08:53:37Z | DO | revision 1 | attempt 1 | #423 · Step 14 · N=1 — кандидат заморожен; CHECK не запускался | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-b7fc72deedc0dad1c5b7fb1efe77d047e4a25274818817b1e53c239014a7b654.md", "sha256": "b7fc72deedc0dad1c5b7fb1efe77d047e4a25274818817b1e53c239014a7b654"}
2026-12-03T08:55:57Z | CHECK | revision 1 | attempt 1 | #423 · Step 14 · N=1 — not accepted; CHECK → DO только для одного совместного досбора baseline red по I08-SQLITE-NOTNULL-01/02; кандидат заморожен, продуктовый дефект не установлен, счётчики и история дефектов без изменений. | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-de0d0b9d883892d341e0006a2ffec4bb7b5881ef6ab765c1aceb730d541f7728.md","sha256":"de0d0b9d883892d341e0006a2ffec4bb7b5881ef6ab765c1aceb730d541f7728"}
2026-12-03T08:58:20Z | CHECK | revision 1 | attempt 1 | #423 · Step 14 · N=1 — досбор 1/1 выполнен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/attempts/n1/regather/result.md
2026-12-03T09:00:22Z | CHECK | revision 1 | attempt 1 | #423 · Step 14 · N=1 — accepted (5/5); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/report-c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27.md","sha256":"c0bd7dde529888afab165f928636d2c42dd288438c689b809c4a2a449fc7fd27"}
2026-12-03T09:01:57Z | ACT | revision 1 | attempt 1 | #423 · Step 14 · N=1 — completed, accepted (5/5), commit 0a6036af6e7bdec1d4a7bb5097a857b34f43a9ef | .pdca/sf-run_00mx5zpqoi_25422be06820-step-14/rv1/act-commit.log
2026-12-03T09:06:40Z | PLAN | revision 1 | attempt 1 | #423 · Step 15 · N=1 — PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e.md","sha256":"a0bbbec161794c7a900009221cb261aa5c533bd4a14dd5a32a7e0957549c4a1e"}
2026-12-03T09:08:20Z | DO | revision 1 | attempt 1 | #423 · Step 15 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/pre-work-baseline.json
2026-12-03T09:09:23Z | DO | revision 1 | attempt 1 | #423 · Step 15 · N=1 — кандидат заморожен; proof gaps переданы CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/do-result.md","sha256":"46580452ec956e08dfea1a0fb846c8117438eb89e9b9b22d1194428baa69900f"}
2026-12-03T09:12:24Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — not accepted; запрошен первый досбор r1, без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-ee5dba52237545a96a6c2f761326478bf9da3b40a033f5814eb7f27c4d47b8fa.md","sha256":"ee5dba52237545a96a6c2f761326478bf9da3b40a033f5814eb7f27c4d47b8fa"}
2026-12-03T09:19:04Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — досбор 1/1 выполнен; повторный CHECK ожидается | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/regather/result.md
2026-12-03T09:21:03Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — not accepted (4/5); Recovery: недоступно разрешённое подключение к MySQL/InnoDB | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-4e73f631c58bbbb64e9eaec74bdadbd600f8ec95233862c5baafb1eb74b74625.md","sha256":"4e73f631c58bbbb64e9eaec74bdadbd600f8ec95233862c5baafb1eb74b74625"}
2026-12-03T09:30:20Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — Recovery: доступность MySQL не изменилась | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-1c791cdf/availability.log
2026-12-03T09:35:14Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — wslc.exe обнаружил тестовый MySQL | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-9f842226/availability.md
2026-12-03T09:36:45Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — Recovery: требуется авторизованный доступ к тестовой схеме MySQL | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-168103b1bdbad30b0db374f042c22af6d4f872ce9db4c9a9c722fc48c2078bb4.md","sha256":"168103b1bdbad30b0db374f042c22af6d4f872ce9db4c9a9c722fc48c2078bb4"}
2026-12-03T09:38:13Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — получен live результат Recovery | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/attempts/n1/recovery-aaa19c87/live-result.md
2026-12-03T09:39:58Z | CHECK | revision 1 | attempt 1 | #423 · Step 15 · N=1 — accepted (5/5); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/report-79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb.md","sha256":"79f6cc2f2e73d7143b9802d457c50dd0142383bdee096a71c6045dda35e0d4cb"}
2026-12-03T09:41:43Z | ACT | revision 1 | attempt 1 | #423 · Step 15 · N=1 — completed, accepted (5/5), commit b9bbb35f2ccfb13c7346c26c2d122e5b5e3f9a66 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-15/rv1/act-commit.log
2026-12-03T09:45:22Z | PLAN | revision 1 | attempt 1 | #423 · Step 16 · N=1 — PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7.md","sha256":"7094a7d6c9aa9fb0c20dff176e9a16c04c7b3b2374715b08cbd1d61abe9352a7"}
2026-12-03T09:49:11.617244+00:00 | DO | revision 1 | attempt 1 | #423 · Step 16 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/pre-work-baseline.json
2026-12-03T09:51:56.678686+00:00 | DO | revision 1 | attempt 1 | #423 · Step 16 · N=1 — кандидат зафиксирован, независимый CHECK ожидается | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/do-result.md","sha256":"9aff553b10cf01173d2ab1b1f0836517ded93872d368e75d430b238ecb1b82ac"}
2026-12-03T09:54:58Z | CHECK | revision 1 | attempt 1 | #423 · Step 16 · N=1 — not accepted; запрошен объединённый досбор, кандидат неизменен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-c927d192af9c00f6bffbc4a26212b6d741960f2116fe6822f1e19c3889a1abae.md","sha256":"c927d192af9c00f6bffbc4a26212b6d741960f2116fe6822f1e19c3889a1abae"}
2026-12-03T10:00:36Z | CHECK | revision 1 | attempt 1 | #423 · Step 16 · N=1 — досбор 1/1, кандидат неизменен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-1fa1a17417c2597abc4031bc1067faeb1ff426d71054a969dc0244c5e4563505.md","sha256":"1fa1a17417c2597abc4031bc1067faeb1ff426d71054a969dc0244c5e4563505"}
2026-12-03T10:02:23Z | CHECK | revision 1 | attempt 1 | #423 · Step 16 · N=1 — accepted (5/5); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/report-1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2.md","sha256":"1a6ca2bc6c37afbdd9c3aaa640801d38b668787eeb257acf096bb99e19851dd2"}
2026-12-03T10:03:59Z | ACT | revision 1 | attempt 1 | #423 · Step 16 · N=1 — completed, accepted (5/5), commit 0e8d2c6b6cdc1170aef603bd16b7f44c54a09d0a | .pdca/sf-run_00mx5zpqoi_25422be06820-step-16/rv1/act-commit.log
2026-12-03T10:08:37Z | PLAN | revision 1 | attempt 1 | #423 · Step 17 · N=1 — PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114.md","sha256":"3db0e8ec935155d1fd7ba0dba11c25c181deddee7b1bcd4c2cac91188f952114"}
2026-12-03T10:14:19Z | DO | revision 1 | attempt 1 | #423 · Step 17 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/pre-work-baseline.log
2026-12-03T10:18:50Z | DO | revision 1 | attempt 1 | #423 · Step 17 · N=1 — candidate frozen, CHECK pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-36a88576a1fd673f592bc969ab7c16f7195bcd9cea94f0b1f4e613ef59b68b42.md","sha256":"36a88576a1fd673f592bc969ab7c16f7195bcd9cea94f0b1f4e613ef59b68b42"}
2026-12-03T10:20:59Z | CHECK | revision 1 | attempt 1 | #423 · Step 17 · N=1 — not accepted; запрошен объединённый досбор без изменения кандидата | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-7a428ec66815600ff5dcdc363c5c73145622490c5b11a6b92502b1fe15a11228.md","sha256":"7a428ec66815600ff5dcdc363c5c73145622490c5b11a6b92502b1fe15a11228"}
2026-12-03T10:25:46Z | CHECK | revision 1 | attempt 1 | #423 · Step 17 · N=1 — досбор 1/1 записан, кандидат неизменен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-b7b9ba16e4bbf067d88f02a3e89748a2a0e1ebe985e1002fb45ecb7548194a7a.md","sha256":"b7b9ba16e4bbf067d88f02a3e89748a2a0e1ebe985e1002fb45ecb7548194a7a"}
2026-12-03T10:27:10Z | CHECK | revision 1 | attempt 1 | #423 · Step 17 · N=1 — not accepted, 4/5; CHECK открыт в Recovery | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-2dcd56060ca2c6223b7dcbf54b5a3fe7acf45ae19dfed63c82d72700def9256d.md","sha256":"2dcd56060ca2c6223b7dcbf54b5a3fe7acf45ae19dfed63c82d72700def9256d"}
2026-12-03T10:29:59Z | CHECK | revision 1 | attempt 1 | #423 · Step 17 · N=1 — Recovery live evidence, CHECK pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/check-d2f4e5833bb32a6c3049d1bcef90ca7c5797169224fdf861752b3cde83ec5759.md","sha256":"d2f4e5833bb32a6c3049d1bcef90ca7c5797169224fdf861752b3cde83ec5759"}
2026-12-03T10:31:46Z | CHECK | revision 1 | attempt 1 | #423 · Step 17 · N=1 — accepted (5/5); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/report-278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345.md","sha256":"278c6117273f5f9fa730e11ccd6a039d3adc1729f1e319d30480200122a92345"}
2026-12-03T10:33:05Z | ACT | revision 1 | attempt 1 | #423 · Step 17 · N=1 — completed, accepted (5/5), commit 0ca653ac49ec5a22a3075668237df3f72b699d42 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-17/rv1/act-commit.log
2026-12-03T10:36:51Z | PLAN | revision 1 | attempt 1 | #423 · Step 18 · N=1 — PLAN закреплён; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077.md","sha256":"e5f57c46c0000c2836674cb1e52f0a064045fe8a4f1b913bde4e040567953077"}
2026-12-03T10:41:58Z | DO | revision 1 | attempt 1 | #423 · Step 18 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/pre-work.log
2026-12-03T10:47:10Z | DO | revision 1 | attempt 1 | #423 · Step 18 · N=1 — кандидат заморожен, готов к CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/check-0fb5568ea5dc11cbb8b37af2d90ce32d5c1a2cbee79b56abcc1d1e9e140b520f.md","sha256":"0fb5568ea5dc11cbb8b37af2d90ce32d5c1a2cbee79b56abcc1d1e9e140b520f"}
2026-12-03T10:49:18Z | CHECK | revision 1 | attempt 1 | #423 · Step 18 · N=1 — accepted (5/5); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/report-b43997f1aaa80cd4396947603fd72201bb0a86e50d447e69936b7d5c19fd4782.md","sha256":"b43997f1aaa80cd4396947603fd72201bb0a86e50d447e69936b7d5c19fd4782"}
2026-12-03T10:50:40Z | ACT | revision 1 | attempt 1 | #423 · Step 18 · N=1 — completed, accepted (5/5), commit be4fa375faf460f6e0aed878b6f3ab79bd7a99c1 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-18/rv1/act-commit.log
2026-12-03T11:08:53Z | PLAN | revision 1 | attempt 1 | #423 · Step 19 · N=1 — PLAN закреплён; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee.md","sha256":"d4743eb69dd7ce2f3010733d6b560ae5abc1370a5b0940af0820ffb5c95a30ee"}
2026-12-03T11:10:00Z | DO | revision 1 | attempt 1 | #423 · Step 19 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/pre-work.json
2026-12-03T11:13:18Z | DO | revision 1 | attempt 1 | #423 · Step 19 · N=1 — кандидат заморожен, готов к CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/do-result.md","sha256":"469f920bb85b3bba0897c1364297f5b7c9f9b9ac6a6d05f0e070da4d13b45876"}
2026-12-03T11:14:58Z | CHECK | revision 1 | attempt 1 | #423 · Step 19 · N=1 — accepted (4/4); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/report-0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb.md","sha256":"0dc5a798234eaa9f1b72a705dd43264e66c84ff5ba8443e947acbf7434fec8eb"}
2026-12-03T11:16:31Z | ACT | revision 1 | attempt 1 | #423 · Step 19 · N=1 — completed, accepted (4/4), commit 2774c694effd20a9abe3c0dd342aa7c80abb682e | .pdca/sf-run_00mx5zpqoi_25422be06820-step-19/rv1/act-commit.log
2026-12-03T11:21:08Z | PLAN | revision 1 | attempt 1 | #423 · Step 20 · N=1 — PLAN открыт на принятой базе шага 19; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8.md","sha256":"4fde77c6463f92d57c9982b01c0acc7d73b720cc60ea5e52ee7dbee16b87dab8"}
2026-12-03T11:22:22Z | DO | revision 1 | attempt 1 | #423 · Step 20 · N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/pre-work.json
2026-12-03T11:25:33Z | DO | revision 1 | attempt 1 | #423 · Step 20 · N=1 — кандидат заморожен; live и проверка префикса журнала ожидают CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-b0e39ecfe60b131e8a221b5c04656fa464d73231d8e0fc60cd446a89a61e5cd2.md","sha256":"b0e39ecfe60b131e8a221b5c04656fa464d73231d8e0fc60cd446a89a61e5cd2"}
2026-12-03T11:27:19Z | CHECK | revision 1 | attempt 1 | #423 · Step 20 · N=1 — not accepted; один досбор без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-6e1c5a616f7570782557468bfd870cc6524af5ba8dc34628ffc24bcb1699bd7e.md","sha256":"6e1c5a616f7570782557468bfd870cc6524af5ba8dc34628ffc24bcb1699bd7e"}
2026-12-03T11:30:45Z | CHECK | revision 1 | attempt 1 | #423 · Step 20 · N=1 — досбор 1/1 завершён; кандидат неизменен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/attempts/n1/regather/result.md
2026-12-03T11:32:11Z | CHECK | revision 1 | attempt 1 | #423 · Step 20 · N=1 — accepted (4/4); CHECK → ACT (open) | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/report-ac73a1038c6591c9701ac1cc6da2f92a74f5e70c371daaedd8c39671e09297c6.md","sha256":"ac73a1038c6591c9701ac1cc6da2f92a74f5e70c371daaedd8c39671e09297c6"}
2026-12-03T11:33:39Z | ACT | revision 1 | attempt 1 | #423 · Step 20 · N=1 — completed, accepted (4/4), commit f41781a79c389dcc174755bacfe24af55511bfa6 | .pdca/sf-run_00mx5zpqoi_25422be06820-step-20/rv1/act-commit.log
2026-12-03T13:26:28Z | PLAN | N=1 | Step 21 | r1 | n1 | PLAN закреплён; DO не начат | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab.md","sha256":"7260bf2e4d69f310e2453f922910c5b0d86211924be51c02ee4abc2aa96ef9ab"}
2026-12-03T13:28:21Z | DO | N=1 | Step 21 | r1 | n1 | DO started (записано при фиксации кандидата); кандидат заморожен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/candidate.log
2026-12-03T13:29:59Z | CHECK | N=1 | Step 21 | r1 | n1 | not accepted; один досбор, без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-d2632a8661f5132f526917c01d0f889254a1011f18d4536d1f231a65988224b1.md","sha256":"d2632a8661f5132f526917c01d0f889254a1011f18d4536d1f231a65988224b1"}
2026-12-03T13:32:26Z | CHECK | N=1 | Step 21 | r1 | n1 | досбор 1/1, возврат того же кандидата | .pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/regather-exits.log
2026-12-03T13:33:55Z | ACT | N=1 | Step 21 | r1 | n1 | CHECK accepted (4/4) → ACT открыт; ретроспектива pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-f4541e56dab7e563cb5ed0c76eaf341c1681aeb818d2e4ba0f02ea4accc43987.md","sha256":"f4541e56dab7e563cb5ed0c76eaf341c1681aeb818d2e4ba0f02ea4accc43987"}
2026-12-03T13:35:14Z | ACT | N=1 | Step 21 | r1 | n1 | ACT closed, accepted (4/4); `f01865bec531dc0906a64d5e3de2363a1e273cbc` | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-21/rv1/report-419ecaaf0f40709f070e5aea632d0fb9017247c6203ea2aab8b41479f7003b73.md","sha256":"419ecaaf0f40709f070e5aea632d0fb9017247c6203ea2aab8b41479f7003b73"}
2026-12-03T13:40:27Z | PLAN | N=1 | Step 22 | r1 | n1 | PLAN закреплён на принятой базе шага 21; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505.md","sha256":"03990408c2d3b6884198c93f2e2e93d17fe8a20bc1a317c892ca4f2dd0dba505"}
2026-12-03T13:47:39Z | DO | N=1 | Step 22 | r1 | n1 | DO started; pre-work baseline | .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/pre-work.json
2026-12-03T13:49:11Z | DO | N=1 | Step 22 | r1 | n1 | кандидат заморожен, ожидается CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-98e1c4ca896800ffbc560f36e92ee1ff095e9204ec72856c88e71b40261e2fc3.md","sha256":"98e1c4ca896800ffbc560f36e92ee1ff095e9204ec72856c88e71b40261e2fc3"}
2026-12-03T13:51:05Z | CHECK | N=1 | Step 22 | r1 | n1 | not accepted; запрошен досбор 01/02/03 без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-1e7aa9106b3173c44e93c85e05444ea50cb75f4be0cc8309b6701d51965e01fc.md","sha256":"1e7aa9106b3173c44e93c85e05444ea50cb75f4be0cc8309b6701d51965e01fc"}
2026-12-03T13:51:56Z | CHECK | N=1 | Step 22 | r1 | n1 | досбор 1/1: наблюдение 03, диагностика среды 01/02; кандидат неизменен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/regather/docs-observation.md; .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/regather/environment.log
2026-12-03T13:53:09Z | CHECK | N=1 | Step 22 | r1 | n1 | not accepted; CHECK открыт, блокер среды после досбора 1/1 | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-b5482ffa2dda6752b22cd47f4f84cf2209a726910e1d9b0c2d35f893bca16c9a.md","sha256":"b5482ffa2dda6752b22cd47f4f84cf2209a726910e1d9b0c2d35f893bca16c9a"}
2026-12-03T13:56:10Z | CHECK | N=1 | Step 22 | r1 | n1 | Recovery: wslc.exe ps exit 0; два PostgreSQL-контейнера видны, прежнего fixture нет; goose в PATH не найден (exit 1); доступность для прогона не подтверждена | .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/recovery-wslc-ps.log
2026-12-03T13:59:38Z | CHECK | N=1 | Step 22 | r1 | n1 | Recovery: проверка 01/02 выполнена на том же кандидате, ожидается независимый CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/recovery-live.log; .pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/attempts/n1/recovery-generate.log
2026-12-03T14:01:31Z | ACT | N=1 | Step 22 | r1 | n1 | CHECK accepted (4/4) → ACT открыт; ретроспектива pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-0f38f524d60aab0971526c753750515dd7a8bb4fc00812afec74feb1001f9dbc.md","sha256":"0f38f524d60aab0971526c753750515dd7a8bb4fc00812afec74feb1001f9dbc"}
2026-12-03T14:03:07Z | ACT | N=1 | Step 22 | r1 | n1 | ACT closed, accepted (4/4); `90516bad36ee5c8302039b8625613932788cf3ba` | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-22/rv1/report-d05fd6a14f041a05dff119145e566e110184d741cae1a8c04dd46c3ce38e95a0.md","sha256":"d05fd6a14f041a05dff119145e566e110184d741cae1a8c04dd46c3ce38e95a0"}
2026-12-03T14:06:52Z | PLAN | N=1 | Step 23 | r1 | n1 | PLAN закреплён на принятой базе шага 22; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86.md","sha256":"9ed2c10e692c0c4c549e92a60c96a7bd53bb5034f7a6b0b2ec83e65f52f0ea86"}
2026-12-03T14:08:04Z | DO | N=1 | Step 23 | r1 | n1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/pre-work.json
2026-12-03T14:09:47Z | DO | N=1 | Step 23 | r1 | n1 | кандидат заморожен, ожидается CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-935806637879a04a03d24b8a5ff27eec0de3a482c75a34516f0f88072adf0e1d.md","sha256":"935806637879a04a03d24b8a5ff27eec0de3a482c75a34516f0f88072adf0e1d"}
2026-12-03T14:11:23Z | CHECK | N=1 | Step 23 | r1 | n1 | not accepted; запрошено независимое наблюдение по I07-SQLITE-REQUIRED-FILL-03; счётчики без изменений | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-00785306d3b60c364e0373213feb6c0996c2b9762a717d49ad599ee8e427acb0.md","sha256":"00785306d3b60c364e0373213feb6c0996c2b9762a717d49ad599ee8e427acb0"}
2026-12-03T14:12:31Z | CHECK | N=1 | Step 23 | r1 | n1 | досбор 1/1 по I07-SQLITE-REQUIRED-FILL-03; кандидат неизменен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-b43e25dcdca237020e7d3ef3eb401af412f830e1d37285f7317253afda82b16c.md","sha256":"b43e25dcdca237020e7d3ef3eb401af412f830e1d37285f7317253afda82b16c"}
2026-12-03T14:13:46Z | ACT | N=1 | Step 23 | r1 | n1 | CHECK accepted (4/4) → ACT открыт; ретроспектива pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/report-75281bb2a3b51fd24b8cdc72dccba18e18c97ca4c69b716da0feb869ef10a638.md","sha256":"75281bb2a3b51fd24b8cdc72dccba18e18c97ca4c69b716da0feb869ef10a638"}
2026-12-03T14:15:20Z | ACT | N=1 | Step 23 | r1 | n1 | ACT closed, accepted (4/4); `6e00db8818127cb94394b89607667136c4857b36` | .pdca/sf-run_00mx5zpqoi_25422be06820-step-23/rv1/act-commit.log
2026-12-03T14:19:17Z | PLAN | N=1 | Step 24 | r1 | n1 | PLAN закреплён; DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f.md","sha256":"12df0d258910f159426885d551bfb1d9341da1a5ba5da89ddd4c247e0d72258f"}
2026-12-03T14:20:26Z | DO | N=1 | Step 24 | r1 | n1 | DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/pre-work.log
2026-12-03T14:22:06Z | DO | N=1 | Step 24 | r1 | n1 | кандидат заморожен, ожидается независимый CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-46bca8513a35b7a57a2f7788498d5580cf202a92b4a63ba20c412a66396729fe.md","sha256":"46bca8513a35b7a57a2f7788498d5580cf202a92b4a63ba20c412a66396729fe"}
2026-12-03T14:23:48Z | CHECK | N=1 | Step 24 | r1 | n1 | not accepted; запрошен совместный досбор по 01–03, без новой попытки | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-c81039304094ab73bdc94e826d4bc2e9c11d9050cc767e82bb0ef2dc14ab729e.md","sha256":"c81039304094ab73bdc94e826d4bc2e9c11d9050cc767e82bb0ef2dc14ab729e"}
2026-12-03T14:26:50Z | CHECK | N=1 | Step 24 | r1 | n1 | досбор 1/1: наблюдение EN/RU и диагностика MySQL, ожидается повторный CHECK | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-089e16f397612cd33ea837d4f219c5579fb59ae237a45ae98f38c1e602beea36.md","sha256":"089e16f397612cd33ea837d4f219c5579fb59ae237a45ae98f38c1e602beea36"}
2026-12-03T14:28:23Z | CHECK | N=1 | Step 24 | r1 | n1 | not accepted (2/4 met); ресурсный блокер 01–02, CHECK открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-d7b13c912470c16c57869b908dadd0849bbb155c31a8e603e422c9b91d67975e.md","sha256":"d7b13c912470c16c57869b908dadd0849bbb155c31a8e603e422c9b91d67975e"}
2026-12-03T14:29:52Z | CHECK | N=1 | Step 24 | r1 | n1 | подтверждён доступ через wslc.exe; CHECK открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1.md","sha256":"e1ff0c7c93245926f48f0cec7f2d0a0d701925207dae01baf7b93fc403173cc1"}
2026-12-03T14:31:06Z | CHECK | N=1 | Step 24 | r1 | n1 | not accepted (2/4 met); подключение восстановлено, ожидается авторизованный live-результат 01–02 | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-75fa6e37d063b83cda3f00af27e7f1f4132602cf428befda6962ded959b7e21d.md","sha256":"75fa6e37d063b83cda3f00af27e7f1f4132602cf428befda6962ded959b7e21d"}
2026-12-03T14:39:21Z | CHECK | N=1 | Step 24 | r1 | n1 | авторизованный live-прогон 1/1, ожидается независимая оценка | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/check-43b9ef725cfcbc4d567a36349b00f2589dee02ea7c9ebf0dbf107d44782ccf79.md","sha256":"43b9ef725cfcbc4d567a36349b00f2589dee02ea7c9ebf0dbf107d44782ccf79"}
2026-12-03T14:41:57Z | ACT | N=1 | Step 24 | r1 | n1 | CHECK accepted (4/4) → ACT открыт; ретроспектива pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/report-3d042e309f93a63cca2473539dc0c7d8e56bdd1d89d1c24003a50984be76084b.md","sha256":"3d042e309f93a63cca2473539dc0c7d8e56bdd1d89d1c24003a50984be76084b"}
2026-12-03T14:46:40Z | ACT | N=1 | Step 24 | r1 | n1 | ACT closed, accepted (4/4); `6e3f1a664f9ea27a46bad0f4d746ac05785bda9c` | .pdca/sf-run_00mx5zpqoi_25422be06820-step-24/rv1/act-commit.log
2026-12-03T14:54:41Z | PLAN | N=1 | Step 25 | r1 | n1 | PLAN recorded; open, outcome pending, DO not started | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7.md","sha256":"484d8ef778dc8f1a19b8b94857b062a87d8c55bb1cec520c0a9c2a2b96e9a2e7"}
2026-12-03T14:57:25Z | DO | N=1 | Step 25 | r1 | n1 | DO started; accepted basis unchanged | .pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/pre-work.log
2026-12-03T14:59:09Z | DO | N=1 | Step 25 | r1 | n1 | Candidate frozen; independent CHECK pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-a8a9af49d6b12befdf20fe09d72370358b17bf84e597a9ab01baebc9f5c08fea.md","sha256":"a8a9af49d6b12befdf20fe09d72370358b17bf84e597a9ab01baebc9f5c08fea"}
2026-12-03T15:02:28Z | CHECK | N=1 | Step 25 | r1 | n1 | not accepted; no implementation defect | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0.md","sha256":"3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0"}
2026-12-03T15:02:28Z | DO | N=1 | Step 25 | r1 | n1 | CHECK → DO evidence-only; bounded regather requested, not started | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0.md","sha256":"3fea6ca5185da988ce4e4efd95bd64de20358447bd755c775387e2ac3a277cb0"}
2026-12-03T15:06:04Z | CHECK | N=1 | Step 25 | r1 | n1 | Regather 1/1 complete; same candidate, recheck pending | .pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/check-regather-brief.md
2026-12-03T15:07:28Z | ACT | N=1 | Step 25 | r1 | n1 | CHECK accepted (4/4) → ACT open; retrospective pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-8bd669050b1dac192e628abbc447779d7e63f0b9576b29c923d8696428fc6824.md","sha256":"8bd669050b1dac192e628abbc447779d7e63f0b9576b29c923d8696428fc6824"}
2026-12-03T15:08:50Z | ACT | N=1 | Step 25 | r1 | n1 | ACT closed, accepted (4/4); `1670849760833086e2e0f16a050254fc696b6e28` | .pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/act-commit.log; retrospective {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-25/rv1/report-dcfaef953537f4f0024cde5338a002c06475ba257b1c5762d78be9b74867e402.md","sha256":"dcfaef953537f4f0024cde5338a002c06475ba257b1c5762d78be9b74867e402"}
2026-12-03T15:12:29Z | PLAN | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — PLAN закреплён, DO не открыт | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59.md","sha256":"0cbe878d73cdf0afb47a92e9677893fdbc695d7eaaf310526e4e7228447cca59"}
2026-12-03T15:14:12Z | DO | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/pre-work.log
2026-12-03T15:14:12Z | DO | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — DO candidate frozen; CHECK pending | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-41640c955c82870373ed76cbde2216b9de2b0f5e3dc12811369be94a11ff4d8d.md", "sha256": "41640c955c82870373ed76cbde2216b9de2b0f5e3dc12811369be94a11ff4d8d"}
2026-12-03T15:15:37Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — not accepted; досбор -01/-02 на том же кандидате | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e.md", "sha256": "9e3f4d04f76fcf585a12bb6f0bc1c83e33ac62cd632420c70aa9a54a5cac8d5e"}
2026-12-03T15:18:09Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — досбор 1/1 выполнен | .pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/regather-live.log; .pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/regather-generation-explicit.log
2026-12-03T15:19:44Z | ACT | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — CHECK accepted (4/4) → ACT open | {"path": ".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d.md", "sha256": "1ed280208b376c11623f03998dc1173101eacd77b6e1abeca1de0cf0aa1a269d"}
2026-12-03T15:21:15Z | ACT | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 26 / N=1 — ACT closed, accepted 4/4, 19e453280dd8c534d76d707a51c10dd19a5fac6d | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/report-326a743116b08eb1242c2eb58ed6059e375e72e60844d92a26384c0d847693ed.md","sha256":"326a743116b08eb1242c2eb58ed6059e375e72e60844d92a26384c0d847693ed"}; .pdca/sf-run_00mx5zpqoi_25422be06820-step-26/rv1/act-commit.log
2026-12-03T15:28:16Z | PLAN | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — PLAN закреплён на принятой базе шага 26; DO не начат | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e.md","sha256":"8669af1306d8877faff94e317b87329dbc7645447d730118a6b6b9bb846de96e"}
2026-12-03T15:29:16Z | DO | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — DO started | .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/pre-work.log
2026-12-03T15:31:53Z | DO | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — candidate frozen; CHECK pending | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-5bc49bc32f0d2ba3e458c4fe90d9dfd2decc5a7b1a585d2c8d82c42ed0cd6011.md","sha256":"5bc49bc32f0d2ba3e458c4fe90d9dfd2decc5a7b1a585d2c8d82c42ed0cd6011"}; .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/candidate.sha256
2026-12-03T15:33:29Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — not accepted; один совместный досбор, 0/1 выполнено; кандидат неизменен | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-877c38afb12da310471d4cb21eb5686732a8bafc3c95e42e35f0ac64a17d150b.md","sha256":"877c38afb12da310471d4cb21eb5686732a8bafc3c95e42e35f0ac64a17d150b"}
2026-12-03T15:40:29Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — досбор 1/1, offline exit 0, live не начат | .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-offline.log; .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/regather-live-diagnostic.log
2026-12-03T15:41:44Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — not accepted; Recovery, разрешённая ClickHouse недоступна в проверенных условиях; досбор 1/1 | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-6157e6a1daaeedb39eb14b0c3758589c163c68644f36c7e7145024fd4924be61.md","sha256":"6157e6a1daaeedb39eb14b0c3758589c163c68644f36c7e7145024fd4924be61"}
2026-12-03T15:42:37Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — Recovery: доступность не изменилась; CHECK остаётся открытым | .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-66d4246b-availability.log
2026-12-03T15:44:17Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — Recovery: ClickHouse 25.8.33.6 подтверждена через wslc.exe | .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-cd5e56af-wslc.log; .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-cd5e56af-version.log
2026-12-03T15:45:34Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — not accepted; доступность подтверждена, live-результат отсутствует | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-545d69d65a36d916a3fa82cbf7a9750baa52c358c54d8ec1cb9d5a93997af4ff.md","sha256":"545d69d65a36d916a3fa82cbf7a9750baa52c358c54d8ec1cb9d5a93997af4ff"}
2026-12-03T15:47:14Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — разрешённый live-прогон выполнен; ожидается CHECK | .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-121163a8-live.log; .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/recovery-121163a8-identity.log
2026-12-03T15:48:35Z | CHECK | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — accepted 4/4, CHECK → ACT open | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc.md","sha256":"c1bdf4ba6964c026335c4f94c9f0d743f0d699d6b83a68b6f1adfae3b765b4bc"}
2026-12-03T15:50:08Z | ACT | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — ACT closed, accepted 4/4, d6772f44d1245392bdef59b8d4b6ab6970efc7cf | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/report-266347fbcc3a6d3e1345f519f8ac0896a2e217c6fea109b864de4373128b3618.md","sha256":"266347fbcc3a6d3e1345f519f8ac0896a2e217c6fea109b864de4373128b3618"}; .pdca/sf-run_00mx5zpqoi_25422be06820-step-27/rv1/act-commit.log
2026-12-03T16:57:12Z | ACT | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — граница кампании: blocked, ACT открыт; ретроспектива ожидается | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820/rv1/report-94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f.md","sha256":"94a07e19a70588bff7fb5c2f2a8eaf629269d58ecdb4d9483ec2b6ec2a15782f"}
2026-12-03T16:58:21Z | ACT | revision r1 | attempt n1 | sf-run_00mx5zpqoi_25422be06820 / Step 27 / N=1 — ACT кампании завершён: blocked; история шагов и счётчики сохранены | {"path":".pdca/sf-run_00mx5zpqoi_25422be06820/rv1/report-8a92009dfaee8a38b46ac89db6b895102f92cc359ccdcac6432653392f59c07b.md","sha256":"8a92009dfaee8a38b46ac89db6b895102f92cc359ccdcac6432653392f59c07b"}
