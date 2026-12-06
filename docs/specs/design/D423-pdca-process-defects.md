# D423 — процессные дефекты PDCA-цикла I-03.a–b

## 0. Метаданные

- **Дата:** 2026-12-05.
- **GitHub issue:** #423 — https://github.com/AlexeyShirshov/nextorm/issues/423 (не закрывать; остаётся в текущем milestone).
- **Цикл:** `.pdca/status/sf-run_00mxatk0t9_ccf9a5a149c2-1.md` (форма `cycle`, оверлей `pdca-dotnet`, autonomous).
- **Статус:** запись процессных дефектов цикла; не approved-спецификация. Принятый результат:
  I-03.a–b, 12/12 строк, `P-ALL` 9/9 после bounded re-gather; `#423` не закрыт.

## 1. Контекст

Цикл проверял 12 строк I-03.a–b на кандидате `41feda38462087ec35020184c3c845f0edf8b0cd`:
проверка переноса исторических доказательств и один сквозной прогон на провайдер
(SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse). Все 12 строк подтверждены новыми
прогонами; перенос не зачтён. CHECK сначала не принял `P-ALL` из-за неполной предсборочной записи;
bounded re-gather по истории OpenCode и архиву дерева закрыл вопрос. Ниже — только процессные
дефекты цикла, не продуктовые находки.

## 2. Дефекты

### `build-log-preservation` — журнал первой сборки перезаписан

- **Симптом:** первая probe-сборка завершилась exit 1 (неверные относительные ссылки), а её журнал
  `/tmp/opencode/i03/build.log` был перезаписан второй сборкой, писавшей в тот же путь.
- **Корень:** оба запуска использовали один и тот же файл журнала; первая сборка рассматривалась как
  черновая итерация, отдельного per-attempt имени не было; вывод неудачной сборки не сохранялся до
  повторного запуска.
- **Эффект:** CHECK подтвердил процессную находку; диагностика первой сборки была восстановлена из
  журнала сессии OpenCode, но факт перезаписи остаётся. Продуктовых последствий нет; шесть прогонов
  провайдеров не затронуты; попытки/счётчики не менялись.
- **Доказательство:** `.pdca/status/sf-run_00mxatk0t9_ccf9a5a149c2-1.md` → `## Defect history`;
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/do-result.md:99–101`;
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md:33`;
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/first-build-output.recovered.log`;
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/session-writes.tsv`.
- **Мера:** каждому запуску сборки — отдельное имя журнала (`build-1.log`, `build-2.log`), путь не
  переиспользуется; при потере журнала вывод восстанавливается из журнала сессии, но перезапись не
  считается допустимой. Счётчики попыток от этого не меняются.

### `prebuild-isolation-record` — запись не охватывала транзитивный проект

- **Симптом:** предсборочный `n1/build/isolation.log` перечислял только 7 прямых
  `ProjectReference` probe-проекта и не называл транзитивный build-only
  `nextorm.core.sourcegenerator`; CHECK не смог подтвердить `P-ALL` по этой записи.
- **Корень:** запись строилась как `grep ProjectReference` по probe-проекту, а не как перечень
  полного графа проекта; существовавший предсборочный whole-tree archive включал генератор, но не
  был указан в записи. Прямые ссылки первой сборки были к тому же неверными (`../nextorm.*`).
- **Эффект:** один bounded re-gather `P-ALL` (не продуктовая попытка; счётчики `N=1, r=1, n=1/3` не
  менялись); после re-gather CHECK принял `P-ALL` 9/9 по whole-tree archive. Продуктовых последствий
  нет.
- **Доказательство:** `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/build/isolation.log`
  (sha256 `1f152737f934e46b40fb37ec92bc959cad68300fe3780178c31bf1109a6cb152`);
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md` §4.2, §5;
  `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/dependency-coverage.tsv`;
  CHECK `report-9218…md:31–35`; recheck `report-2b79…md:3`.
- **Мера:** предсборочная запись изоляции перечисляет полный граф проекта, включая build-only
  транзитивные проекты, либо явно ссылается на whole-tree archive с его sha256 и listing; списка
  только прямых `ProjectReference` недостаточно. Проверка должна быть сделана до первого
  restore/build; успешный build log её не заменяет.

## 3. Ссылки

- Принятый CHECK (recheck): `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83.md`.
- Начальный CHECK: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md`.
- Re-gather: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md`.
- Публикация 12 статусов: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/act-ledger.md`.
- `#423` не закрыт; ссылки из публичных docs на эту спецификацию не добавляются.
