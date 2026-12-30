#!/usr/bin/env python3
"""Config assertion for the separate PgInline live CI route in build_test.yml (PGCI-*).

Run with either::

    python3 -m unittest discover -s tools/integration/tests -p 'test_pginline_ci_route.py' -v
    python3 tools/integration/tests/test_pginline_ci_route.py

Stdlib only: the workflow is parsed textually (job blocks), so the assertion
does not depend on PyYAML being installed on the runner.
"""
from __future__ import annotations

import pathlib
import re
import unittest

REPO_ROOT = pathlib.Path(__file__).resolve().parents[3]
WORKFLOW = REPO_ROOT / ".github" / "workflows" / "build_test.yml"
CLASSIFIER = REPO_ROOT / "tools" / "integration" / "classify_pginline_ci.py"


def job_block(text: str, job: str) -> str:
    """Return the raw block of `jobs.<job>` (2-space indented key under `jobs:`)."""
    lines = text.splitlines()
    start = None
    in_jobs = False
    for i, line in enumerate(lines):
        if line.rstrip() == "jobs:":
            in_jobs = True
            continue
        if in_jobs and re.match(rf"^  {re.escape(job)}:\s*$", line):
            start = i
            break
    if start is None:
        return ""
    end = len(lines)
    for j in range(start + 1, len(lines)):
        if re.match(r"^  [A-Za-z0-9_-]+:\s*$", lines[j]):
            end = j
            break
    return "\n".join(lines[start:end])


class PgInlineCiRouteConfigTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.text = WORKFLOW.read_text(encoding="utf-8")
        cls.job = job_block(cls.text, "pginline")

    def test_separate_visible_pginline_job_exists(self) -> None:
        self.assertTrue(
            self.job,
            "no separate visible PgInline job (`jobs.pginline`) in "
            ".github/workflows/build_test.yml: the PgInline live tests only run "
            "buried in the solution-wide build job, with no glibc check and no "
            "executed/skipped/engine-open classification",
        )

    def test_job_gated_like_other_heavy_jobs(self) -> None:
        self.assertIn("needs: changes", self.job)
        self.assertIn("needs.changes.outputs.build == 'true'", self.job)

    def test_job_runs_on_ubuntu_latest(self) -> None:
        self.assertRegex(self.job, r"runs-on:\s*ubuntu-latest")

    def test_job_bound_to_real_pginline_test_entry_point(self) -> None:
        self.assertIn("tests/nextorm.pginline.tests", self.job)
        self.assertTrue(
            "dotnet test" in self.job
            or "dotnet run --project tests/nextorm.pginline.tests" in self.job,
            "job must execute the real tests/nextorm.pginline.tests entry point "
            "(dotnet test, or the xUnit MTP `dotnet run --project` pattern used "
            "by the aot job)",
        )

    def test_glibc_assertion_before_live_tests(self) -> None:
        commands = "\n".join(
            line for line in self.job.splitlines() if not line.lstrip().startswith("#")
        )
        glibc_at = commands.find("classify_pginline_ci.py --check-glibc")
        test_at = commands.find("tests/nextorm.pginline.tests")
        self.assertNotEqual(glibc_at, -1, "classifier (with glibc check) is not referenced")
        self.assertNotEqual(test_at, -1, "PgInline test entry point is not referenced")
        self.assertLess(
            glibc_at, test_at,
            "the glibc/classification step must run before the live PgInline tests",
        )

    def test_classification_artifact_uploaded(self) -> None:
        self.assertIn("classify_pginline_ci.py", self.job)
        self.assertIn("actions/upload-artifact@", self.job)
        self.assertIn("pginline-classification", self.job)

    def test_triggers_and_permissions_unchanged(self) -> None:
        head = self.text.split("\njobs:")[0]
        for trigger in ("push:", "pull_request:", "workflow_dispatch:"):
            self.assertIn(trigger, head)
        non_comment = "\n".join(
            line for line in head.splitlines() if not line.lstrip().startswith("#")
        )
        self.assertNotRegex(
            non_comment, r"(?m)^\s+paths:\s*$",
            "workflow must keep its intentionally unfiltered triggers",
        )
        self.assertRegex(head, r"permissions:\s*\n\s+contents:\s*read")


class ClassifierOutcomeTests(unittest.TestCase):
    """Each outcome must have a distinct signal; a bare exit code proves nothing."""

    def run_classifier(self, *, glibc: str, exit_code: str, tests: list[tuple[str, str, str]], log: str = ""):
        import json
        import subprocess
        import sys
        import tempfile

        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        base = pathlib.Path(tmp.name)
        test_elems = "".join(
            f'<test name="{name}" result="{result}" type="T"><failure><message>{msg}</message></failure></test>'
            if result == "Fail" else
            f'<test name="{name}" result="{result}" type="T"></test>'
            for name, result, msg in tests
        )
        (base / "results.xml").write_text(
            f'<assemblies><assembly><collection>{test_elems}</collection></assembly></assemblies>',
            encoding="utf-8",
        )
        (base / "run.log").write_text(log, encoding="utf-8")
        (base / "glibc.txt").write_text(glibc + "\n", encoding="utf-8")
        (base / "exit.txt").write_text(exit_code + "\n", encoding="utf-8")
        out = base / "classification"
        r = subprocess.run(
            [
                sys.executable, str(CLASSIFIER),
                "--glibc-version-file", str(base / "glibc.txt"),
                "--log", str(base / "run.log"),
                "--results-xml", str(base / "results.xml"),
                "--exit-code-file", str(base / "exit.txt"),
                "--test-source-dir", str(REPO_ROOT / "tests" / "nextorm.pginline.tests"),
                "--output-dir", str(out),
            ],
            capture_output=True, text=True,
        )
        payload = json.loads((out / "pginline-classification.json").read_text(encoding="utf-8"))
        return r.returncode, payload

    def test_executed_passed_requires_pid_asserting_pass(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="0",
            tests=[
                ("NextORM.PgInline.Tests.StandaloneProviderTests.StandaloneProvider_ShouldRunParameterizedQueryAndMutationInTheConsumerProcess", "Pass", ""),
                ("NextORM.PgInline.Tests.PgInlineSharedEngineTests.Acquire_SameKeyTwice", "Pass", ""),
            ],
        )
        self.assertEqual(code, 0)
        self.assertEqual(p["outcome"], "executed-passed")
        self.assertTrue(p["embedded_evidence_tests"])

    def test_platform_glibc_beats_passes_and_is_not_engine_open(self) -> None:
        code, p = self.run_classifier(
            glibc="2.35", exit_code="0",
            tests=[("NextORM.PgInline.Tests.StandaloneProviderTests.X", "Pass", "")],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "platform-glibc")

    def test_engine_open_refused_signature(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="1",
            tests=[("NextORM.PgInline.Tests.StandaloneProviderTests.X", "Fail",
                    "System.PlatformNotSupportedException : PgInline requires glibc 2.39 or later (found 2.35).")],
            log="System.PlatformNotSupportedException : PgInline requires glibc 2.39 or later (found 2.35).",
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "engine-open-refused")
        self.assertIn("found 2.35", p["reason"])

    def test_ordinary_failure_is_not_engine_open(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="1",
            tests=[("NextORM.PgInline.Tests.StandaloneProviderTests.X", "Fail", "Expected 1, got 2")],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "test-failure")

    def test_all_skipped_is_skipped_not_passed(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="0",
            tests=[("NextORM.PgInline.Tests.StandaloneProviderTests.X", "Skip", "")],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "skipped")

    def test_pass_without_embedded_evidence_is_not_passed(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="0",
            tests=[("NextORM.PgInline.Tests.PgInlineSharedEngineTests.Acquire_SameKeyTwice", "Pass", "")],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "passed-no-embedded-evidence")

    def test_no_results_is_not_passed(self) -> None:
        code, p = self.run_classifier(glibc="2.39", exit_code="0", tests=[])
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "no-tests-executed")

    PID_METHOD = (
        "NextORM.PgInline.Tests.StandaloneProviderTests."
        "StandaloneProvider_ShouldRunParameterizedQueryAndMutationInTheConsumerProcess"
    )
    NONPID_SAME_CLASS = (
        "NextORM.PgInline.Tests.StandaloneProviderTests."
        "StandaloneProvider_ShouldCompareMappedTextAndBinaryArrays"
    )
    UNIT_METHOD = (
        "NextORM.PgInline.Tests.PgInlineSharedEngineTests."
        "Acquire_SameKeyTwice_ShouldOpenOnceAndReturnTheSameEngine"
    )

    def test_embedded_skipped_while_recognized_class_passes_is_not_executed_passed(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="0",
            tests=[
                (self.PID_METHOD, "Skip", ""),
                (self.NONPID_SAME_CLASS, "Pass", ""),
                (self.UNIT_METHOD, "Pass", ""),
            ],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "passed-no-embedded-evidence")
        self.assertEqual(p["embedded_evidence_tests"], [])

    def test_embedded_absent_nonpid_same_class_passes_is_not_executed_passed(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="0",
            tests=[
                (self.NONPID_SAME_CLASS, "Pass", ""),
                (self.UNIT_METHOD, "Pass", ""),
            ],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "passed-no-embedded-evidence")

    def test_embedded_failed_while_others_pass_is_test_failure(self) -> None:
        code, p = self.run_classifier(
            glibc="2.39", exit_code="1",
            tests=[
                (self.PID_METHOD, "Fail", "Expected pg_backend_pid == process id"),
                (self.NONPID_SAME_CLASS, "Pass", ""),
            ],
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "test-failure")

    def test_engine_open_refused_coherent_measured_glibc(self) -> None:
        code, p = self.run_classifier(
            glibc="2.35", exit_code="1",
            tests=[
                (self.PID_METHOD, "Fail",
                 "System.PlatformNotSupportedException : PgInline requires glibc 2.39 or later (found 2.35)."),
            ],
            log="System.PlatformNotSupportedException : PgInline requires glibc 2.39 or later (found 2.35).",
        )
        self.assertEqual(code, 1)
        self.assertEqual(p["outcome"], "engine-open-refused")
        self.assertEqual(p["glibc_actual"], "2.35")
        self.assertIn("found 2.35", p["reason"])

    def test_glibc_version_compare(self) -> None:
        import importlib.util
        spec = importlib.util.spec_from_file_location("classify_pginline_ci", CLASSIFIER)
        self.assertIsNotNone(spec)
        assert spec is not None and spec.loader is not None
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        self.assertLess(module.parse_version("2.38"), module.MIN_GLIBC)
        self.assertGreaterEqual(module.parse_version("2.39"), module.MIN_GLIBC)
        self.assertGreaterEqual(module.parse_version("3.0"), module.MIN_GLIBC)
        self.assertIsNone(module.parse_version("unknown"))

    def test_pid_assertion_linkage_still_present_in_sources(self) -> None:
        src = (REPO_ROOT / "tests" / "nextorm.pginline.tests" / "StandaloneProviderTests.cs").read_text(encoding="utf-8")
        self.assertIn("pg_backend_pid()", src)


if __name__ == "__main__":
    unittest.main()
