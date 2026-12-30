#!/usr/bin/env python3
"""Classify one PgInline live-test CI run into exactly one outcome.

Modes:
  --check-glibc   Detect the actual glibc version (`ldd --version`), persist it,
                  and fail loudly (exit 1) when it is missing/unparseable or
                  below 2.39.  Run BEFORE any live PgInline test.
  (default)       Classify an executed run from its xUnit result XML, its
                  console log and its process exit code.

Outcomes (exactly one per run, machine token in classification.json/.txt):
  executed-passed             exit 0, passes > 0, no failures, and at least one
                              specifically identified embedded-live test (its own
                              method body or its same-class helper asserts
                              pg_backend_pid() == Environment.ProcessId in the
                              candidate sources) actually executed and passed in
                              this run's results, i.e. the embedded engine
                              demonstrably ran in-process. A pass in merely a
                              recognized class, or exit 0 alone, is NOT enough.
  skipped                     nothing passed and at least one test skipped.
  engine-open-refused         the PgInline engine-open refusal signature
                              ("PgInline requires glibc X or later (found Y)")
                              appears in this run's log/result messages with
                              executed results present, bound to the glibc
                              measured for this same run (coherent when
                              found == measured; a mismatch is named in the
                              reason instead of silently trusted).
  platform-glibc              the actual glibc measured for this run is
                              missing/unparseable/< 2.39 and no coherent
                              engine-open refusal from executed tests is
                              present (e.g. the precheck stopped the job);
                              never mislabelled as engine-open refusal, and
                              a coherent refusal is never relabelled as a
                              bare platform failure.
  test-failure                non-zero exit or failed tests without the
                              engine-open signature; never engine-open refusal.
  no-tests-executed           no executed/passed/skipped results at all.
  passed-no-embedded-evidence passes without any pg_backend_pid-asserting
                              test passing; a bare exit 0 is not PASS proof.

Exit status is 0 only for executed-passed (and for a passing --check-glibc).
"""
from __future__ import annotations

import argparse
import datetime
import json
import os
import pathlib
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

MIN_GLIBC = (2, 39)
ENGINE_OPEN_RE = re.compile(
    r"PgInline requires glibc ([0-9]+\.[0-9]+) or later \(found ([0-9]+\.[0-9]+)\)"
)
VERSION_RE = re.compile(r"([0-9]+)\.([0-9]+)")


def parse_version(text: str | None) -> tuple[int, int] | None:
    if not text:
        return None
    m = VERSION_RE.search(text)
    return (int(m.group(1)), int(m.group(2))) if m else None


def fmt(v: tuple[int, int] | None) -> str:
    return f"{v[0]}.{v[1]}" if v else "unknown"


def detect_glibc() -> tuple[tuple[int, int] | None, str]:
    try:
        r = subprocess.run(["ldd", "--version"], capture_output=True, text=True, timeout=30)
    except (OSError, subprocess.SubprocessError) as exc:
        return None, f"ldd --version failed: {exc}"
    first = (r.stdout or r.stderr or "").splitlines()[0] if (r.stdout or r.stderr) else ""
    return parse_version(first), first.strip()


METHOD_RE = re.compile(
    r"^\s*(?:public|private|protected|internal)\b[^;=]*?\b(\w+)\s*(?:<[^>]*>)?\s*\("
)
CLASS_RE = re.compile(r"\b(?:class|record)\s+(\w+)")
NAMESPACE_RE = re.compile(r"^\s*namespace\s+([\w.]+)\s*[;{]", re.MULTILINE)


def embedded_live_tests(source_dir: pathlib.Path) -> set[str]:
    """Fully-qualified names of tests whose OWN execution proves the embedded engine.

    A test qualifies only when its own method body (or a same-file helper it
    calls) contains a pg_backend_pid() assertion, per the candidate sources.
    Class-level presence of the string somewhere in the file is not enough:
    a non-pid-asserting method in a pid-asserting class does not qualify.
    """
    found: set[str] = set()
    if not source_dir.is_dir():
        return found
    for path in sorted(source_dir.rglob("*.cs")):
        try:
            text = path.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        if "pg_backend_pid()" not in text:
            continue
        ns_m = NAMESPACE_RE.search(text)
        namespace = ns_m.group(1) if ns_m else ""
        lines = text.splitlines()
        # Indent-scoped class stack: a non-empty line pops classes declared at
        # >= its indent, so nested entity classes declared between test
        # methods never become a following method's enclosing class.
        methods: list[dict] = []
        stack: list[tuple[int, str]] = []
        for idx, line in enumerate(lines):
            stripped = line.strip()
            if not stripped or stripped in ("{", "}"):
                continue
            indent = len(line) - len(line.lstrip())
            while stack and stack[-1][0] >= indent:
                stack.pop()
            cm = CLASS_RE.search(line)
            is_class_decl = bool(cm) and "class " in line
            if is_class_decl:
                stack.append((indent, cm.group(1)))
            mm = METHOD_RE.match(line)
            if mm and not is_class_decl and "namespace" not in line:
                # Test iff the contiguous attribute block directly above the
                # signature carries [Fact] or [Theory].
                is_test = False
                j = idx - 1
                while j >= 0 and (not lines[j].strip() or lines[j].strip().startswith("[")):
                    if "[Fact]" in lines[j] or "[Theory]" in lines[j]:
                        is_test = True
                    j -= 1
                enclosing = stack[-1][1] if stack else ""
                methods.append({
                    "name": mm.group(1), "line": idx, "cls": enclosing,
                    "is_test": is_test, "body": "",
                })
        for i, m in enumerate(methods):
            end = methods[i + 1]["line"] if i + 1 < len(methods) else len(lines)
            m["body"] = "\n".join(lines[m["line"]:end])
        helpers = {m["name"] for m in methods if "pg_backend_pid()" in m["body"]}
        for m in methods:
            if not m["is_test"] or not m["cls"] or not namespace:
                continue
            calls_helper = any(
                re.search(rf"\b{re.escape(h)}\s*\(", m["body"])
                for h in helpers if h != m["name"]
            )
            if "pg_backend_pid()" in m["body"] or calls_helper:
                found.add(f"{namespace}.{m['cls']}.{m['name']}")
    return found


def read_counts(xml_path: pathlib.Path | None):
    counts = {"total": 0, "passed": 0, "failed": 0, "skipped": 0, "not_run": 0}
    passed_names: list[str] = []
    passed_ids: list[str] = []
    failures: list[str] = []
    if xml_path is None or not xml_path.is_file():
        return counts, passed_names, passed_ids, failures
    try:
        root = ET.parse(xml_path).getroot()
    except ET.ParseError:
        return counts, passed_names, passed_ids, failures
    for t in root.iter("test"):
        counts["total"] += 1
        result = (t.get("result") or "").strip().lower()
        name = t.get("name") or ""
        if result == "pass":
            counts["passed"] += 1
            passed_names.append(name)
            passed_ids.append(t.get("id") or "")
        elif result == "fail":
            counts["failed"] += 1
            msg = t.findtext("./failure/message") or ""
            failures.append(f"{name}: {msg.strip()[:200]}")
        elif result == "skip":
            counts["skipped"] += 1
        else:
            counts["not_run"] += 1
    return counts, passed_names, passed_ids, failures


def engine_open_signatures(*texts: str) -> list[str]:
    found: list[str] = []
    for text in texts:
        for req, got in ENGINE_OPEN_RE.findall(text or ""):
            sig = f"PgInline requires glibc {req} or later (found {got})"
            if sig not in found:
                found.append(sig)
    return found


def check_glibc(args) -> int:
    version, raw = detect_glibc()
    ok = version is not None and version >= MIN_GLIBC
    payload = {
        "glibc_actual": fmt(version),
        "glibc_minimum": fmt(MIN_GLIBC),
        "glibc_raw": raw,
        "glibc_ok": ok,
        "checked_at_utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    if args.glibc_version_file:
        p = pathlib.Path(args.glibc_version_file)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(payload["glibc_actual"] + "\n", encoding="utf-8")
    if args.output_file:
        p = pathlib.Path(args.output_file)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    if ok:
        print(f"glibc OK: actual {fmt(version)} >= minimum {fmt(MIN_GLIBC)} ({raw})")
        return 0
    print(
        f"::error::PLATFORM-GLIBC: actual glibc {fmt(version)} is below required "
        f"{fmt(MIN_GLIBC)} (or could not be detected: {raw}); refusing to run live "
        f"PgInline tests on this runner",
        file=sys.stderr,
    )
    return 1


def classify(args) -> int:
    glibc_text = ""
    if args.glibc_version_file and pathlib.Path(args.glibc_version_file).is_file():
        glibc_text = pathlib.Path(args.glibc_version_file).read_text(encoding="utf-8", errors="replace")
    glibc = parse_version(args.glibc_version or glibc_text)
    log_text = ""
    if args.log and pathlib.Path(args.log).is_file():
        log_text = pathlib.Path(args.log).read_text(encoding="utf-8", errors="replace")
    xml_path = pathlib.Path(args.results_xml) if args.results_xml else None
    xml_text = ""
    if xml_path is not None and xml_path.is_file():
        xml_text = xml_path.read_text(encoding="utf-8", errors="replace")
    counts, passed_names, passed_ids, failures = read_counts(xml_path)
    exit_code: int | None = None
    if args.exit_code_file and pathlib.Path(args.exit_code_file).is_file():
        raw = pathlib.Path(args.exit_code_file).read_text(encoding="utf-8", errors="replace").strip()
        exit_code = int(raw) if re.fullmatch(r"-?[0-9]+", raw or "") else None
    signatures = engine_open_signatures(log_text, xml_text)
    live_tests = embedded_live_tests(pathlib.Path(args.test_source_dir)) if args.test_source_dir else set()
    passed_with_id = list(zip(passed_names, passed_ids))
    embedded_pairs = sorted(
        (name, tid) for name, tid in passed_with_id
        if any(name == live or name.startswith(live + "(") for live in live_tests)
    )
    embedded = [name for name, _ in embedded_pairs]
    embedded_ids = [tid for _, tid in embedded_pairs if tid]
    found_versions = sorted({got for _, got in ENGINE_OPEN_RE.findall(log_text + xml_text)})

    payload: dict = {
        "glibc_actual": fmt(glibc),
        "glibc_minimum": fmt(MIN_GLIBC),
        "exit_code": exit_code,
        "counts": counts,
        "embedded_evidence_tests": embedded[:10],
        "embedded_evidence_ids": embedded_ids[:10],
        "embedded_evidence_count": len(embedded),
        "embedded_live_tests_scanned": sorted(live_tests),
        "engine_open_signatures": signatures[:5],
        "engine_open_found_glibc": found_versions,
        "failures_sample": failures[:5],
        "test_entry_point": "tests/nextorm.pginline.tests",
    }
    if signatures and counts["total"] > 0 and glibc is not None:
        coherent = fmt(glibc) in found_versions
        payload["outcome"] = "engine-open-refused"
        payload["reason"] = (
            "embedded engine refused to open in this run: " + "; ".join(signatures)
            + f" (glibc measured for this run: {fmt(glibc)}; "
            + ("coherent: engine-reported found version equals measured glibc"
               if coherent else
               f"engine-reported found version differs from measured glibc {fmt(glibc)}, both recorded")
            + ")"
        )
        code = 1
    elif glibc is None or glibc < MIN_GLIBC:
        payload["outcome"] = "platform-glibc"
        payload["reason"] = (
            f"actual glibc {fmt(glibc)} does not satisfy >= {fmt(MIN_GLIBC)}; "
            "the platform gate failed before/independently of any test outcome"
        )
        code = 1
    elif (exit_code not in (0, None)) or counts["failed"] > 0:
        payload["outcome"] = "test-failure"
        payload["reason"] = (
            f"test run failed without the engine-open signature "
            f"(exit_code={exit_code}, failed={counts['failed']}, failures={failures[:2]})"
        )
        code = 1
    elif counts["passed"] == 0 and counts["skipped"] > 0:
        payload["outcome"] = "skipped"
        payload["reason"] = f"no test executed successfully; skipped={counts['skipped']}"
        code = 1
    elif counts["passed"] == 0:
        payload["outcome"] = "no-tests-executed"
        payload["reason"] = (
            f"no executed/passed results (total={counts['total']}, exit_code={exit_code}); "
            "a missing/empty result is never a pass"
        )
        code = 1
    elif exit_code == 0 and counts["failed"] == 0 and embedded:
        payload["outcome"] = "executed-passed"
        payload["reason"] = (
            f"{counts['passed']} passed (incl. {len(embedded)} specifically identified "
            f"embedded-live pg_backend_pid tests executed+passed in this run: {embedded[:3]}), "
            f"failed=0, skipped={counts['skipped']}, actual glibc {fmt(glibc)}"
        )
        code = 0
    else:
        payload["outcome"] = "passed-no-embedded-evidence"
        payload["reason"] = (
            "passes recorded but no pg_backend_pid-asserting embedded-engine test passed; "
            "exit 0 alone is not embedded-execution proof"
        )
        code = 1

    out_dir = pathlib.Path(args.output_dir) if args.output_dir else pathlib.Path(".")
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "pginline-classification.json").write_text(
        json.dumps(payload, indent=2) + "\n", encoding="utf-8"
    )
    lines = [
        "PgInline live CI classification",
        f"outcome: {payload['outcome']}",
        f"reason: {payload['reason']}",
        f"glibc_actual: {payload['glibc_actual']} (minimum {payload['glibc_minimum']})",
        f"exit_code: {exit_code}",
        f"total={counts['total']} passed={counts['passed']} failed={counts['failed']} "
        f"skipped={counts['skipped']} not_run={counts['not_run']}",
        f"embedded_evidence_tests: {'; '.join(embedded[:5]) or '(none)'}",
        f"embedded_evidence_ids: {'; '.join(embedded_ids[:5]) or '(none)'}",
    ]
    (out_dir / "pginline-classification.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a", encoding="utf-8") as fh:
            fh.write("\n".join(lines) + "\n")
    print("::error::" + lines[1] + " — " + lines[2] if code else lines[1] + " — " + lines[2])
    return code


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--check-glibc", action="store_true", help="detect glibc and fail loudly if < 2.39")
    ap.add_argument("--glibc-version", help="actual glibc version override (e.g. 2.39)")
    ap.add_argument("--glibc-version-file", help="file holding/ receiving the actual glibc version")
    ap.add_argument("--output-file", help="glibc check JSON output (--check-glibc mode)")
    ap.add_argument("--log", help="test console log file")
    ap.add_argument("--results-xml", help="xUnit v3 result XML file")
    ap.add_argument("--exit-code-file", help="file holding the test process exit code")
    ap.add_argument("--test-source-dir", default="tests/nextorm.pginline.tests")
    ap.add_argument("--output-dir", default="pginline-classification")
    args = ap.parse_args(argv)
    return check_glibc(args) if args.check_glibc else classify(args)


if __name__ == "__main__":
    raise SystemExit(main())
