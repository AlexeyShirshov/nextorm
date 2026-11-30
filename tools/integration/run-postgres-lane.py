#!/usr/bin/env python3
"""Select an existing private PostgreSQL worker endpoint; never provision one.

Use --lane pg17, pg18, or pg19 with --describe to print the exact selection.
For an authorized live run, supply a frozen --assembly and its --sha256.
Supply the selected lane's NEXTORM_PG18_HOST, _PORT, _DATABASE, and _USER
variables (replace PG18 with PG17 or PG19 as appropriate). Inject the optional
lane-specific _PASSWORD privately, not via command-line arguments.
PG18 requires PostgreSQL 18.7 exactly. There is no generic endpoint fallback.
"""

import argparse
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess


PREFIX = "NextORM.Integration.Tests."
WINDOW = PREFIX + "PostgresWindowNullTreatmentLiveTests."
LANES = {
    "pg17": (17, None, (WINDOW + "WindowNullTreatment_OnPg17_RefusesExplicitRequests",)),
    "pg18": (
        18,
        180007,
        (
            PREFIX + "PostgresUuidV7LiveTests.UuidV7_OnPg18_ReturnsVersionSeven",
            PREFIX + "PostgresArraySortLiveTests.ArraySort_OnPg18_SortsIntegersAndPreservesDuplicates",
        ),
    ),
    "pg19": (19, None, (WINDOW + "WindowNullTreatment_OnPg19_DistinguishesModesAndReusesQueries",)),
}
SGR = re.compile(r"\x1b\[[0-9;]*m")


def version_matches(lane, version):
    major, pin, _ = LANES[lane]
    return version == pin if pin is not None else version // 10000 == major


def events(output):
    return [json.loads(line) for line in SGR.sub("", output).splitlines() if line.startswith("{")]


def reconcile(output, expected):
    rows = events(output)
    cases = [x["TestCaseUniqueID"] for x in rows if x["$type"] == "test-case-starting"]
    starts = [x["TestUniqueID"] for x in rows if x["$type"] == "test-starting"]
    terminal = [
        (x["$type"], x["TestCaseUniqueID"], x["TestUniqueID"])
        for x in rows if x["$type"] in {"test-passed", "test-failed", "test-skipped", "test-not-run"}
    ]
    if cases != [expected] or len(starts) != 1 or terminal != [("test-passed", expected, starts[0])]:
        raise ValueError("Native selected/executed/terminal IDs did not reconcile")
    return starts[0]


def worker_environment(lane):
    prefix = f"NEXTORM_{lane.upper()}_"
    values = {key: os.environ.get(prefix + key, "") for key in ("HOST", "PORT", "DATABASE", "USER")}
    if not re.fullmatch(r"[A-Za-z0-9_./:-]+", values["HOST"]):
        raise ValueError("Provide one private host or Unix socket directory")
    if not values["PORT"].isdigit() or not 1 <= int(values["PORT"]) <= 65535:
        raise ValueError("Provide a valid lane port")
    if not all(re.fullmatch(r"[A-Za-z0-9_-]+", values[key]) for key in ("DATABASE", "USER")):
        raise ValueError("Provide the authorized lane database and role")
    password = os.environ.get(prefix + "PASSWORD")
    if password is not None and (not password or any(ch in password for ch in "\r\n\0")):
        raise ValueError("Invalid private credential input")
    env = {key: os.environ[key] for key in ("PATH", "HOME", "DOTNET_ROOT", "LANG", "LC_ALL") if key in os.environ}
    env.update(DOTNET_PROCESSOR_COUNT="2", DOTNET_GCHeapHardLimit="0x40000000")
    libpq = {**env, **{"PG" + key: value for key, value in values.items()}, "PGCONNECT_TIMEOUT": "5"}
    route = ";".join(
        f"{name}={values[key]}"
        for key, name in (("HOST", "Host"), ("PORT", "Port"), ("DATABASE", "Database"), ("USER", "Username"))
    )
    if password is not None:
        libpq["PGPASSWORD"] = password
        route += ';Password="' + password.replace('"', '""') + '"'
    env["NEXTORM_POSTGRES_CONNECTION"] = route + ";Pooling=false;Timeout=5;Command Timeout=30"
    return env, libpq


def invoke(argv, env, seconds, purpose):
    # Child streams can contain connection details. Return them only to the parser.
    try:
        result = subprocess.run(argv, env=env, capture_output=True, text=True, timeout=seconds)
    except subprocess.TimeoutExpired:
        raise ValueError(f"{purpose}: timed out") from None
    if result.returncode:
        raise ValueError(f"{purpose}: exit {result.returncode}")
    return result.stdout


def ensure_no_competing_host():
    hosts = {"nextorm.integration.tests", "nextorm.extensions.integration.tests"}
    for process in Path("/proc").iterdir():
        if not process.name.isdigit():
            continue
        try:
            argv = (process / "cmdline").read_bytes().split(b"\0")
        except FileNotFoundError:
            continue
        if any(Path(os.fsdecode(arg)).name.removesuffix(".dll") in hosts for arg in argv if arg):
            raise ValueError("Another integration host is running")


def run_lane(lane, assembly, digest):
    if assembly.name != "nextorm.integration.tests.dll" or hashlib.sha256(assembly.read_bytes()).hexdigest() != digest:
        raise ValueError("Frozen integration assembly identity mismatch")
    env, libpq = worker_environment(lane)
    lock = Path("/tmp/opencode/integration/run.lock")
    lock.parent.mkdir(parents=True, exist_ok=True)
    with lock.open("a") as guard:
        fcntl.flock(guard, fcntl.LOCK_EX | fcntl.LOCK_NB)
        ensure_no_competing_host()
        identity = invoke(
            ["psql", "-XwAt", "-F", "|", "-v", "ON_ERROR_STOP=1", "-c",
             "SELECT current_setting('server_version_num'), current_user, current_database()"],
            libpq, 15, "Authenticated version preflight",
        ).strip().split("|")
        if len(identity) != 3 or identity[1:] != [libpq["PGUSER"], libpq["PGDATABASE"]]:
            raise ValueError("Authenticated worker identity mismatch")
        version = int(identity[0])
        if not version_matches(lane, version):
            raise ValueError(f"{lane}: version gate rejected server_version_num={version}")
        for method in LANES[lane][2]:
            ensure_no_competing_host()
            command = ["dotnet", str(assembly.resolve()), "-method", method]
            output = invoke(command + ["-list", "full/json"], env, 45, "Native discovery")
            roster = next((json.loads(line) for line in SGR.sub("", output).splitlines()
                           if line.startswith("[{")), [])
            if len(roster) != 1 or roster[0]["DisplayName"] != method:
                raise ValueError("Native discovery did not return exactly the selected method")
            expected = roster[0]["ID"]
            if hashlib.sha256(assembly.read_bytes()).hexdigest() != digest:
                raise ValueError("Assembly changed after discovery")
            output = invoke(command + ["-noAutoReporters", "-reporter", "json"], env, 90, "Native execution")
            result = reconcile(output, expected)
            if hashlib.sha256(assembly.read_bytes()).hexdigest() != digest:
                raise ValueError("Assembly changed during execution")
            print(json.dumps({"lane": lane, "version": version, "case": expected, "result": result, "exit": 0}))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lane", required=True, choices=LANES)
    parser.add_argument("--describe", action="store_true", help="Print selection without reading endpoint settings")
    parser.add_argument("--assembly", type=Path, help="Existing frozen test DLL (no build)")
    parser.add_argument("--sha256", help="Expected SHA-256 of the frozen test DLL")
    args = parser.parse_args()
    if args.describe:
        major, pin, methods = LANES[args.lane]
        print(json.dumps({"lane": args.lane, "major": major, "server_version_num": pin, "methods": methods}))
        return
    if args.assembly is None or not re.fullmatch(r"[0-9a-f]{64}", args.sha256 or ""):
        parser.error("execution requires --assembly and its --sha256")
    try:
        run_lane(args.lane, args.assembly, args.sha256)
    except (OSError, ValueError, KeyError, TypeError):
        parser.exit(1, "Lane did not complete; check the private endpoint, shared lock, and frozen native selection.\n")


if __name__ == "__main__":
    main()
