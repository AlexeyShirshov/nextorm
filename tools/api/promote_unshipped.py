#!/usr/bin/env python3
"""Promote every src/**/PublicAPI.Unshipped.txt entry into its paired Shipped file.

Used at release time so the shipped tracking files match the released packages
(the publish CI job fails while any non-removed Unshipped entry remains).
``*REMOVED*`` entries stay in Unshipped by design (RS0024: the shipped file
can't have removed members). Entries are deduplicated and sorted; both files
keep CRLF line endings and their ``#nullable enable`` header.
"""
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
HEADER = "#nullable enable"


def read_entries(path: pathlib.Path) -> list[str]:
    lines = path.read_text(encoding="utf-8").splitlines()
    return [line.strip() for line in lines if line.strip() and not line.startswith("#")]


def write_file(path: pathlib.Path, entries: list[str]) -> None:
    text = HEADER + "\r\n" + "".join(entry + "\r\n" for entry in entries)
    path.write_bytes(text.encode("utf-8"))


def main() -> int:
    promoted = 0
    for unshipped in sorted(ROOT.glob("src/**/PublicAPI.Unshipped.txt")):
        entries = read_entries(unshipped)
        removed = sorted(e for e in entries if e.startswith("*REMOVED*"))
        promote = [e for e in entries if not e.startswith("*REMOVED*")]
        if not promote:
            continue
        shipped = unshipped.with_name("PublicAPI.Shipped.txt")
        merged = sorted(set(read_entries(shipped)) | set(promote)) if shipped.exists() else sorted(set(promote))
        write_file(shipped, merged)
        write_file(unshipped, removed)
        promoted += len(promote)
        print(f"{unshipped.relative_to(ROOT)}: promoted {len(promote)} entries, kept {len(removed)} removed")
    print(f"total promoted: {promoted}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
