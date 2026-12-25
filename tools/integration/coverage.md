# Coverage gates

Use this reference when a Nextorm acceptance or release plan requires coverage.
For a targeted fix, follow the declared scope in [AGENTS.md](../../AGENTS.md#coverage).

## Scope and thresholds

CI enforces these thresholds on `main` and reports warnings on other branches:

| Gate | Assemblies | Lines | Branches |
|---|---|---:|---:|
| Whole solution | Core, SQLite, PostgreSQL, and SQL Server in [coverage.settings.xml](../../coverage.settings.xml) | 85% | 75% |
| Integration | See [coverage.integration.settings.xml](../../coverage.integration.settings.xml) | 65% | 75% |

Compare results only within the same gate. Integration tests exclude the unit-only
`NextORM.Core.InMemory*` provider through the ReportGenerator class filter.
For shared classes, reserve `[ExcludeFromCodeCoverage]` for members with no SQL entry point,
such as `MergeBuilder.MergeInMemory` and `JunctionLinkSourceFactory.GetInMemorySource`.
Keep SQL-reachable members in the denominator even if a guard returns early.

## Reproduce the integration gate

Use the [Build & test workflow](../../.github/workflows/build_test.yml) as the source for commands,
provider versions, filters, and thresholds. For a local run, follow the
[integration workflow](../../.opencode/skills/running-integration-tests/SKILL.md) for endpoint
ownership and serialization. Use Podman only on explicit request.

1. Prepare the workflow prerequisites and restore the local tools. On Linux/WSL, build once
   from the repository root with `python3 tools/dotnet-capped.py build nextorm.slnx -c Debug`.
2. Run the four collection commands from **Integration coverage (dedicated gate)** sequentially
   against that build. Use the verified local endpoints in place of CI service addresses.
   Collect the built-in suite, extensions suite, File/Web tests, and supplemental PostgreSQL 19
   classes. Use the workflow's exact filters, including its diagnostic exclusions.
3. Use the workflow's ReportGenerator command to combine the four Cobertura files.
   `dotnet-coverage merge` drops branch data in this format.
4. Compare line and branch coverage in `tests/coverage/integration-report/Summary.txt` with the
   workflow thresholds. Report missing inputs as incomplete coverage.
