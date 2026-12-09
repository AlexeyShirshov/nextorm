#!/usr/bin/env python3
"""Refresh the README Status test counts from one successful solution-wide CI run."""

import argparse
from collections import Counter
from pathlib import Path
import subprocess
from xml.etree import ElementTree


BUILTIN_INTEGRATION = "nextorm.integration.tests"
EXTENSIONS_INTEGRATION = "nextorm.extensions.integration.tests"
INTEGRATION_ASSEMBLIES = {BUILTIN_INTEGRATION, EXTENSIONS_INTEGRATION}
CORE_INTEGRATION_CLASSES = {
    "NextORM.Core.Tests.FileContextTests",
    "NextORM.Core.Tests.WebProvider.WebContextTests",
}
# The SelectGroup live tests run the same exact-row checks on each database engine.
DATABASES = {
    "ClickHouse": "ClickHouse",
    "MariaDb": "MariaDB",
    "MySql": "MySQL",
    "Postgres": "PostgreSQL",
    "Sqlite": "SQLite",
    "SqlServer": "SQL Server",
}
DATABASE_BY_CLASS = {
    f"NextORM.Integration.Tests.{provider}SelectGroupLiveTests": name
    for provider, name in DATABASES.items()
}
VERSIONED_SKIP_REASONS = {
    "pg18": ("Requires an external PostgreSQL 18 endpoint.", "Requires PostgreSQL 18."),
    "pg19": (
        "Requires an external PostgreSQL 19 endpoint.",
        "Requires PostgreSQL 19.",
        "Requires the separately authorized test-only PG19 stash instance.",
        "Requires the explicitly authorized external PG19 advice-module route.",
    ),
    "ch25.9": ("the native arrayExcept exists only from ClickHouse 25.9",),
}
SQL_SERVER_2022 = "NextORM.Integration.Tests.T348SqlServer2022FunctionsTests"


def read_assemblies(results: Path):
    for report in sorted(results.rglob("results.xml")):
        yield from ElementTree.parse(report).iter("assembly")


def test_identity(test: ElementTree.Element) -> tuple[str, str, str]:
    return test.attrib["type"], test.attrib["method"], test.attrib["name"]


def versioned_skips(results: Path) -> dict:
    # The default server still exercises its own test cases; rerun only cases whose
    # baseline result explicitly calls for a different server version.
    selected = {version: Counter() for version in VERSIONED_SKIP_REASONS}
    for assembly in read_assemblies(results / "baseline"):
        if Path(assembly.attrib["name"]).stem != BUILTIN_INTEGRATION:
            continue
        for test in assembly.findall("collection/test"):
            if test.attrib["result"] == "Skip":
                reason = test.findtext("reason", "")
                for version, markers in VERSIONED_SKIP_REASONS.items():
                    if any(marker in reason for marker in markers):
                        selected[version][test_identity(test)] += 1
    if missing := [version for version, tests in selected.items() if not tests]:
        raise ValueError(f"No baseline skips selected for required database versions: {missing}")
    return selected


def run_versioned_tests(results: Path, version: str) -> None:
    expected = versioned_skips(results)[version]
    methods = sorted({f"{class_name}.{method}" for class_name, method, _ in expected})
    subprocess.run(
        [
            "dotnet", "test", "--project", f"tests/{BUILTIN_INTEGRATION}", "--no-build",
            "--results-directory", str(results / version), "--report-xunit-xml",
            "--report-xunit-xml-filename", "results.xml", "--fail-skips", "on",
            "--filter-method", *methods,
        ],
        check=True,
    )


def count_versioned_passes(results: Path) -> int:
    passed = 0
    for version, expected in versioned_skips(results).items():
        assemblies = list(read_assemblies(results / version))
        if (
            len(assemblies) != 1
            or Path(assemblies[0].attrib["name"]).stem != BUILTIN_INTEGRATION
            or assemblies[0].attrib["errors"] != "0"
        ):
            raise ValueError(f"Missing or unsuccessful assembly report for {version}")
        tests = assemblies[0].findall("collection/test")
        actual = Counter(test_identity(test) for test in tests if test.attrib["result"] == "Pass")
        if actual != expected or len(tests) != actual.total():
            raise ValueError(
                f"Tests for {version} did not all pass: "
                f"missing {expected - actual}, extra {actual - expected}"
            )
        passed += actual.total()
    return passed


def summarize(results: Path, solution: Path) -> tuple[int, int, list[str]]:
    expected = {
        Path(project.attrib["Path"]).stem
        for project in ElementTree.parse(solution).iter("Project")
        if project.attrib["Path"].endswith(".tests.csproj")
    }
    counts: Counter[str] = Counter()
    seen_assemblies = set()
    databases = set()
    sql_server_2022_passed = False
    for assembly in read_assemblies(results / "baseline"):
        name = Path(assembly.attrib["name"]).stem
        if name in seen_assemblies:
            raise ValueError(f"Duplicate results for {name}")
        seen_assemblies.add(name)
        tests = assembly.findall("collection/test")
        if (
            not tests
            or assembly.attrib["errors"] != "0"
            or any(test.get("result") not in {"Pass", "Skip", "NotRun"} for test in tests)
        ):
            raise ValueError(f"Missing or unsuccessful test results for {name}")
        for test in tests:
            if test.attrib["result"] != "Pass":
                continue
            test_class = test.get("type", "")
            if name in INTEGRATION_ASSEMBLIES or (
                name == "nextorm.core.tests" and test_class in CORE_INTEGRATION_CLASSES
            ):
                counts["integration"] += 1
            else:
                counts["unit"] += 1
            if name == EXTENSIONS_INTEGRATION and test_class in DATABASE_BY_CLASS:
                databases.add(DATABASE_BY_CLASS[test_class])
            if name == BUILTIN_INTEGRATION and test_class == SQL_SERVER_2022:
                sql_server_2022_passed = True

    if seen_assemblies != expected:
        raise ValueError(
            f"Test report mismatch: missing {sorted(expected - seen_assemblies)}, "
            f"unexpected {sorted(seen_assemblies - expected)}"
        )
    if missing := set(DATABASES.values()) - databases:
        raise ValueError(f"No passing integration tests for {sorted(missing)}")
    if not sql_server_2022_passed:
        raise ValueError("No passing integration tests for SQL Server 2022")
    counts["integration"] += count_versioned_passes(results)
    return counts["unit"], counts["integration"], sorted(databases)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("results", type=Path)
    parser.add_argument("commit", nargs="?")
    parser.add_argument("run_url", nargs="?")
    parser.add_argument("--run-version", choices=VERSIONED_SKIP_REASONS)
    args = parser.parse_args()
    if args.run_version:
        run_versioned_tests(args.results.resolve(), args.run_version)
        return
    if not args.commit or not args.run_url:
        parser.error("commit and run_url are required when generating the report")

    unit, integration, databases = summarize(args.results, Path("nextorm.slnx"))
    configurations = len(databases) + 1 + len(VERSIONED_SKIP_REASONS)  # SQL Server 2022 and the extra runs.
    summary = (
        f"[CI tests]({args.run_url}) for commit `{args.commit[:12]}`: "
        f"**{unit:,} unit and component tests** and **{integration:,} integration tests** passed.\n"
        f"Live integration tests passed on **{len(databases)} database engines** "
        f"across **{configurations} version configurations**: "
        "ClickHouse 25.8 and 25.9, MariaDB 11.4, MySQL 8.4, PostgreSQL 17, 18 and 19, "
        "SQLite, and SQL Server 2022 and 2025."
    )
    readme = Path("readme.md")
    with readme.open(encoding="utf-8", newline="") as file:
        text = file.read()
    start, end = "<!-- test-summary:start -->", "<!-- test-summary:end -->"
    if text.count(start) != 1 or text.count(end) != 1 or text.index(start) > text.index(end):
        raise ValueError("Expected one test-summary block in readme.md")
    newline = "\r\n" if "\r\n" in text else "\n"
    updated = text[:text.index(start) + len(start)] + newline
    updated += summary.replace("\n", newline) + newline + text[text.index(end):]
    with readme.open("w", encoding="utf-8", newline="") as file:
        file.write(updated)
    print("## Tests\n")
    print(summary)


if __name__ == "__main__":
    main()
